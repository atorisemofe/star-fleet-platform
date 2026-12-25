using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarFleet.Api.Integrations.Star;

public interface IStarEasyDeploymentClient
{
    Task<string> UploadConfigurationAsync(string fileName, JsonElement configuration, CancellationToken ct);
    Task StartRegistrationAsync(string serialNumber, string? starConfigId, JsonElement? starConfiguration, CancellationToken ct);
    Task<StarRegistrationPoll> PollRegistrationAsync(string serialNumber, CancellationToken ct);
}

public sealed class StarEasyDeploymentNotConfiguredException()
    : Exception("Star Easy Deployment access is not configured.");

public sealed class StarEasyDeploymentUploadException(HttpStatusCode statusCode, string? providerDetail)
    : HttpRequestException("Star Easy Deployment configuration upload failed.", null, statusCode)
{
    public string? ProviderDetail { get; } = providerDetail;
}

public sealed class StarEasyDeploymentClient(HttpClient http, IConfiguration configuration) : IStarEasyDeploymentClient
{
    public async Task<string> UploadConfigurationAsync(string fileName, JsonElement configuration, CancellationToken ct)
    {
        ConfigureClient();
        using var response = await http.PostAsJsonAsync("configurations/upload",
            new UploadConfigurationRequest(fileName, configuration), ct);
        if (!response.IsSuccessStatusCode)
        {
            var providerDetail = await ReadSafeProviderDetailAsync(response, ct);
            throw new StarEasyDeploymentUploadException(response.StatusCode, providerDetail);
        }
        var payload = await response.Content.ReadFromJsonAsync<UploadConfigurationResponse>(cancellationToken: ct);
        if (string.IsNullOrWhiteSpace(payload?.Id))
            throw new HttpRequestException("Star Easy Deployment returned no configuration ID.");
        return payload.Id;
    }

    private static async Task<string?> ReadSafeProviderDetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        // Only surface the provider's short validation summary. Never return its raw body,
        // which could echo submitted configuration values or other sensitive data.
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (document.RootElement.TryGetProperty("errors", out var errors)
                && errors.ValueKind == JsonValueKind.Object)
            {
                var fields = errors.EnumerateObject()
                    .Select(property => property.Name)
                    .Where(name => name is "file_name" or "star_configuration_format")
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToArray();
                if (fields.Length > 0)
                {
                    var safeMessages = errors.EnumerateObject()
                        .Where(property => fields.Contains(property.Name, StringComparer.Ordinal))
                        .SelectMany(property => property.Value.ValueKind == JsonValueKind.Array
                            ? property.Value.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String)
                                .Select(value => (Field: property.Name, Message: value.GetString()))
                            : Enumerable.Empty<(string Field, string? Message)>())
                        .Where(item => (item.Field == "file_name" && item.Message == "The file_name is required.")
                            || (item.Field == "star_configuration_format"
                                && item.Message == "The star_configuration_format must contain the key 'title' with the value 'star_configuration'."))
                        .Select(item => $"{item.Field}: {item.Message}")
                        .ToArray();
                    return safeMessages.Length > 0
                        ? string.Join("; ", safeMessages)
                        : $"Validation failed for field(s): {string.Join(", ", fields)}";
                }
            }
            foreach (var propertyName in new[] { "detail", "title" })
            {
                if (document.RootElement.TryGetProperty(propertyName, out var property)
                    && property.ValueKind == JsonValueKind.String)
                {
                    var value = property.GetString()?.Trim();
                    if (value is "Validation failed" or "One or more validation errors occurred")
                        return value;
                }
            }
        }
        catch (JsonException) { }
        catch (IOException) { }
        return null;
    }

    public async Task StartRegistrationAsync(string serialNumber, string? starConfigId, JsonElement? starConfiguration, CancellationToken ct)
    {
        ConfigureClient();
        using var response = await http.PostAsJsonAsync("accounts/device-operation/start",
            new StartRegistrationRequest(serialNumber, starConfigId, starConfiguration), ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Star Easy Deployment could not start registration.", null, response.StatusCode);
    }

    public async Task<StarRegistrationPoll> PollRegistrationAsync(string serialNumber, CancellationToken ct)
    {
        ConfigureClient();
        using var response = await http.GetAsync($"accounts/device-operation/{Uri.EscapeDataString(serialNumber)}", ct);
        if (response.StatusCode == HttpStatusCode.ServiceUnavailable) return StarRegistrationPoll.Pending;
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Star Easy Deployment registration request failed.", null, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<RegistrationResponse>(cancellationToken: ct);
        if (payload is null) throw new HttpRequestException("Star Easy Deployment returned an empty registration response.");
        return new StarRegistrationPoll(payload.Authorize, payload.Step, payload.Prompt, payload.DeviceProfile);
    }

    private void ConfigureClient()
    {
        var key = configuration["Star:EasyDeployment:ApiKey"];
        if (string.IsNullOrWhiteSpace(key)) throw new StarEasyDeploymentNotConfiguredException();
        var baseUrl = configuration["Star:EasyDeployment:BaseUrl"] ?? "https://easy-deployment.smcs.io/api/v1/";
        http.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + '/', UriKind.Absolute);
        http.DefaultRequestHeaders.Remove("X-Api-Key");
        http.DefaultRequestHeaders.Add("X-Api-Key", key);
    }

    private sealed record UploadConfigurationRequest(
        [property: JsonPropertyName("file_name")] string FileName,
        [property: JsonPropertyName("star_configuration_format")] JsonElement StarConfigurationFormat);

    private sealed record UploadConfigurationResponse([property: JsonPropertyName("id")] string? Id);

    private sealed record StartRegistrationRequest(
        [property: JsonPropertyName("serial_number")] string SerialNumber,
        [property: JsonPropertyName("star_config_id")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StarConfigId,
        [property: JsonPropertyName("star_configuration")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? StarConfiguration);

    private sealed record RegistrationResponse(
        [property: JsonPropertyName("authorize")] bool Authorize,
        [property: JsonPropertyName("step")] int? Step,
        [property: JsonPropertyName("prompt")] string? Prompt,
        [property: JsonPropertyName("device_profile")] StarRegisteredDeviceProfile? DeviceProfile);
}

public sealed record StarRegistrationPoll(bool Authorized, int? Step, string? Prompt, StarRegisteredDeviceProfile? DeviceProfile)
{
    public static StarRegistrationPoll Pending { get; } = new(false, null, null, null);
}

public sealed record StarRegisteredDeviceProfile(
    [property: JsonPropertyName("device_id")] string? DeviceId,
    [property: JsonPropertyName("serial_number")] string? SerialNumber,
    [property: JsonPropertyName("product_type")] string? ProductType,
    [property: JsonPropertyName("product_name")] string? ProductName,
    [property: JsonPropertyName("model_name")] string? ModelName,
    [property: JsonPropertyName("model")] string? Model);
