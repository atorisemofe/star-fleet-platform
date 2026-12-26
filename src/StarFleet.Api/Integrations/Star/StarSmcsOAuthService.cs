using System.Net.Http.Json;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;

namespace StarFleet.Api.Integrations.Star;

public sealed class StarSmcsOAuthService(
    IDbContextFactory<StarFleetDbContext> dbFactory,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<StarSmcsOAuthService> logger)
{
    private const string DefaultAuthUrl = "https://account.starmicronicscloud.com/signin/oauth2/v2.0/authorize";
    private const string DefaultTokenUrl = "https://account.starmicronicscloud.com/signin/oauth2/v2.0/token";
    private const string DefaultScope = "https://starmicronicscloud.com/printer-manager/devices https://starmicronicscloud.com/printer-manager/configurations";
    private const long RefreshLockId = 573246811;
    private static readonly SemaphoreSlim RefreshGate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public sealed record ConnectionStatus(string Status, DateTimeOffset? ConnectedAt, DateTimeOffset? LastSuccessfulCallAt);

    public async Task<ConnectionStatus> GetStatusAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.StarSmcsConnections.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct);
        return row is null
            ? new("NotConfigured", null, null)
            : new(row.Status, row.ConnectedAt, row.LastSuccessfulCallAt);
    }

    public async Task<string> CreateAuthorizationUrlAsync(string issuer, string subject, CancellationToken ct)
    {
        var clientId = configuration["Star:PrinterManager:ClientId"];
        var redirectUri = configuration["Star:PrinterManager:RedirectUri"] ?? "https://localhost:8888/callback";
        if (string.IsNullOrWhiteSpace(clientId)) throw new StarIntegrationNotConfiguredException("Star Printer Manager client ID is not configured on the server.");
        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var callback) || callback.Scheme != Uri.UriSchemeHttps)
            throw new StarIntegrationNotConfiguredException("Star Printer Manager redirect URI must be an absolute HTTPS URL.");

        var stateBytes = RandomNumberGenerator.GetBytes(32);
        var verifierBytes = RandomNumberGenerator.GetBytes(32);
        var state = Base64Url(stateBytes);
        var verifier = Base64Url(verifierBytes);
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var connection = await db.StarSmcsConnections.SingleOrDefaultAsync(x => x.Id == 1, ct)
            ?? new StarSmcsConnection { Id = 1 };
        connection.PendingStateHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state))).ToLowerInvariant();
        connection.PendingVerifierCiphertext = Protect(verifier);
        connection.PendingInitiatorIssuer = issuer;
        connection.PendingInitiatorSubject = subject;
        connection.PendingExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10);
        connection.Status = "AuthorizationPending";
        connection.UpdatedAt = DateTimeOffset.UtcNow;
        if (db.Entry(connection).State == EntityState.Detached) db.StarSmcsConnections.Add(connection);
        await db.SaveChangesAsync(ct);

        var authUrl = configuration["Star:PrinterManager:AuthorizationUrl"] ?? DefaultAuthUrl;
        var scope = configuration["Star:PrinterManager:Scope"] ?? DefaultScope;
        return $"{authUrl}?response_type=code&client_id={E(clientId)}&redirect_uri={E(redirectUri)}&scope={E(scope)}&state={E(state)}&code_challenge={E(challenge)}&code_challenge_method=S256";
    }

    public async Task CompleteAuthorizationAsync(string state, string code, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var connection = await db.StarSmcsConnections.SingleOrDefaultAsync(x => x.Id == 1, ct);
        var stateHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state))).ToLowerInvariant();
        if (connection is null || connection.PendingExpiresAt <= DateTimeOffset.UtcNow || connection.PendingStateHash is null ||
            !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(stateHash), Encoding.ASCII.GetBytes(connection.PendingStateHash)))
            throw new StarOAuthStateException();

        var verifier = Unprotect(connection.PendingVerifierCiphertext ?? throw new StarOAuthStateException());
        connection.PendingStateHash = null;
        connection.PendingVerifierCiphertext = null;
        connection.PendingInitiatorIssuer = null;
        connection.PendingInitiatorSubject = null;
        connection.PendingExpiresAt = null;
        connection.Status = connection.RefreshTokenCiphertext is null ? "NotConfigured" : "Connected";
        connection.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        try
        {
            var tokens = await RequestTokensAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = Required("Star:PrinterManager:ClientId"),
                ["code"] = code,
                ["redirect_uri"] = configuration["Star:PrinterManager:RedirectUri"] ?? "https://localhost:8888/callback",
                ["code_verifier"] = verifier
            }, ct);
            await StoreTokensAsync(tokens, ct);
        }
        catch
        {
            logger.LogWarning("SMCS authorization code exchange failed; no credential details were logged.");
            throw;
        }
    }

    public async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.StarSmcsConnections.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (row?.AccessTokenCiphertext is null) throw new StarIntegrationNotConfiguredException("SMCS has not been connected by the platform owner.");
        if (row.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2)) return Unprotect(row.AccessTokenCiphertext);
        if (row.RefreshTokenCiphertext is null)
        {
            row.Status = "ReauthorizationRequired";
            await db.SaveChangesAsync(ct);
            throw new StarOAuthReauthorizationRequiredException();
        }

        await RefreshGate.WaitAsync(ct);
        var lockAcquired = false;
        var dbConnection = db.Database.GetDbConnection();
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            await using (var lockCommand = dbConnection.CreateCommand())
            {
                lockCommand.CommandText = "SELECT pg_advisory_lock(@lock_id)";
                AddParameter(lockCommand, "lock_id", RefreshLockId);
                await lockCommand.ExecuteScalarAsync(ct);
                lockAcquired = true;
            }
            await db.Entry(row).ReloadAsync(ct);
            if (row.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2)) return Unprotect(row.AccessTokenCiphertext!);
            var tokens = await RequestTokensAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = Required("Star:PrinterManager:ClientId"),
                ["refresh_token"] = Unprotect(row.RefreshTokenCiphertext)
            }, ct);
            return await StoreTokensAsync(tokens, ct);
        }
        catch (StarOAuthTokenException ex) when (ex.ProviderError == "invalid_grant")
        {
            await db.Entry(row).ReloadAsync(ct);
            row.Status = "ReauthorizationRequired";
            row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            throw new StarOAuthReauthorizationRequiredException();
        }
        finally
        {
            try
            {
                if (lockAcquired)
                {
                    await using var unlockCommand = dbConnection.CreateCommand();
                    unlockCommand.CommandText = "SELECT pg_advisory_unlock(@lock_id)";
                    AddParameter(unlockCommand, "lock_id", RefreshLockId);
                    await unlockCommand.ExecuteScalarAsync(CancellationToken.None);
                }
                if (dbConnection.State == System.Data.ConnectionState.Open)
                    await db.Database.CloseConnectionAsync();
            }
            finally { RefreshGate.Release(); }
        }
    }

    public async Task MarkSuccessfulCallAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.StarSmcsConnections.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (row is null) return;
        row.LastSuccessfulCallAt = DateTimeOffset.UtcNow;
        row.Status = "Connected";
        row.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> StoreTokensAsync(TokenResponse tokens, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(tokens.AccessToken) || tokens.ExpiresIn <= 0)
            throw new HttpRequestException("SMCS returned an invalid OAuth token response.");
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var row = await db.StarSmcsConnections.SingleOrDefaultAsync(x => x.Id == 1, ct)
            ?? new StarSmcsConnection { Id = 1 };
        row.AccessTokenCiphertext = Protect(tokens.AccessToken);
        if (!string.IsNullOrWhiteSpace(tokens.RefreshToken)) row.RefreshTokenCiphertext = Protect(tokens.RefreshToken);
        row.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(tokens.ExpiresIn);
        row.Status = "Connected";
        row.ConnectedAt ??= DateTimeOffset.UtcNow;
        row.PendingStateHash = null;
        row.PendingVerifierCiphertext = null;
        row.PendingInitiatorIssuer = null;
        row.PendingInitiatorSubject = null;
        row.PendingExpiresAt = null;
        row.UpdatedAt = DateTimeOffset.UtcNow;
        if (db.Entry(row).State == EntityState.Detached) db.StarSmcsConnections.Add(row);
        await db.SaveChangesAsync(ct);
        return tokens.AccessToken;
    }

    private async Task<TokenResponse> RequestTokensAsync(Dictionary<string, string> values, CancellationToken ct)
    {
        var tokenUrl = configuration["Star:PrinterManager:TokenUrl"] ?? DefaultTokenUrl;
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenUrl)
        { Content = new FormUrlEncodedContent(values) };
        using var response = await httpClientFactory.CreateClient("StarOAuth").SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            string? providerError = null;
            try { using var json = JsonDocument.Parse(body); providerError = json.RootElement.TryGetProperty("error", out var error) ? error.GetString() : null; }
            catch (JsonException) { }
            throw new StarOAuthTokenException(providerError, response.StatusCode);
        }
        return await response.Content.ReadFromJsonAsync<TokenResponse>(JsonOptions, ct)
            ?? throw new HttpRequestException("SMCS returned an empty OAuth token response.");
    }

    private string Required(string key) => configuration[key] is { Length: > 0 } value
        ? value : throw new StarIntegrationNotConfiguredException("SMCS OAuth client ID is not configured on the server.");

    private string Protect(string plaintext)
    {
        var key = EncryptionKey();
        var nonce = RandomNumberGenerator.GetBytes(12);
        var input = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[input.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(key, tag.Length);
        aes.Encrypt(nonce, input, cipher, tag, "star-fleet-smcs-v1"u8);
        return $"{Convert.ToBase64String(nonce)}.{Convert.ToBase64String(tag)}.{Convert.ToBase64String(cipher)}";
    }

    private string Unprotect(string protectedValue)
    {
        var parts = protectedValue.Split('.');
        if (parts.Length != 3) throw new CryptographicException("Stored SMCS credential is invalid.");
        var nonce = Convert.FromBase64String(parts[0]);
        var tag = Convert.FromBase64String(parts[1]);
        var cipher = Convert.FromBase64String(parts[2]);
        var plaintext = new byte[cipher.Length];
        using var aes = new AesGcm(EncryptionKey(), tag.Length);
        aes.Decrypt(nonce, cipher, tag, plaintext, "star-fleet-smcs-v1"u8);
        return Encoding.UTF8.GetString(plaintext);
    }

    private byte[] EncryptionKey()
    {
        var configured = configuration["Star:PrinterManager:TokenEncryptionKey"];
        if (string.IsNullOrWhiteSpace(configured))
            throw new StarIntegrationNotConfiguredException("SMCS token encryption key is not configured on the server.");
        try
        {
            var key = Convert.FromBase64String(configured);
            if (key.Length != 32) throw new FormatException();
            return key;
        }
        catch (FormatException) { throw new StarIntegrationNotConfiguredException("SMCS token encryption key must be a base64-encoded 32-byte key."); }
    }

    private static string Base64Url(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static string E(string value) => Uri.EscapeDataString(value);

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private sealed record TokenResponse(
        [property: System.Text.Json.Serialization.JsonPropertyName("access_token")] string? AccessToken,
        [property: System.Text.Json.Serialization.JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: System.Text.Json.Serialization.JsonPropertyName("expires_in")] int ExpiresIn,
        [property: System.Text.Json.Serialization.JsonPropertyName("token_type")] string? TokenType);
}

public sealed class StarOAuthStateException() : Exception("The SMCS authorization callback was invalid or expired.");
public sealed class StarOAuthReauthorizationRequiredException() : Exception("The shared SMCS authorization must be reconnected by the platform owner.");
public sealed class StarOAuthTokenException(string? providerError, System.Net.HttpStatusCode statusCode)
    : HttpRequestException($"SMCS OAuth token request returned HTTP {(int)statusCode}.", null, statusCode)
{
    public string? ProviderError { get; } = providerError;
}
