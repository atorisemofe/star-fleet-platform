using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarFleet.Api.Integrations.Star;

public interface IStarPrinterManagerClient
{
    Task<IReadOnlyList<StarDevice>> ListDevicesAsync(CancellationToken ct);
    Task<IReadOnlyList<StarAsbStatus>> GetAsbHistoryAsync(string deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
    Task<IReadOnlyList<StarConfigurationSubmission>> SubmitConfigurationAsync(string deviceId, JsonElement configuration, CancellationToken ct);
    Task<StarConfigurationSubmissionStatus> GetConfigurationSubmissionStatusAsync(string settingId, CancellationToken ct);
    Task DeleteConfigurationSubmissionAsync(string settingId, CancellationToken ct);
}

public sealed class StarIntegrationNotConfiguredException(string message = "Star Printer Manager access is not configured.") : Exception(message);

public sealed class StarPrinterManagerClient(HttpClient http, IConfiguration configuration, StarSmcsOAuthService oauth) : IStarPrinterManagerClient
{
    public async Task<IReadOnlyList<StarConfigurationSubmission>> SubmitConfigurationAsync(string deviceId, JsonElement starConfiguration, CancellationToken ct)
    {
        var token = await oauth.GetAccessTokenAsync(ct);
        var baseUrl = configuration["Star:PrinterManager:BaseUrl"] ?? "https://device-manager.smcs.io/printer/";
        var root = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/", UriKind.Absolute);
        var path = $"api/v1/star-configurations?device_id={Uri.EscapeDataString(deviceId)}&sticky=false&immediacy=true";
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(root, path))
        {
            Content = JsonContent.Create(starConfiguration)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Star Printer Manager configuration submission returned HTTP {(int)response.StatusCode}.");
        var result = await response.Content.ReadFromJsonAsync<List<StarConfigurationSubmission>>(cancellationToken: ct) ?? [];
        await oauth.MarkSuccessfulCallAsync(ct);
        return result;
    }

    public async Task<StarConfigurationSubmissionStatus> GetConfigurationSubmissionStatusAsync(string settingId, CancellationToken ct)
    {
        var token = await oauth.GetAccessTokenAsync(ct);
        var baseUrl = configuration["Star:PrinterManager:BaseUrl"] ?? "https://device-manager.smcs.io/printer/";
        var root = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/", UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            new Uri(root, $"api/v1/star-configurations/{Uri.EscapeDataString(settingId)}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Star Printer Manager configuration status returned HTTP {(int)response.StatusCode}.");
        var status = await response.Content.ReadFromJsonAsync<StarConfigurationSubmissionStatus>(cancellationToken: ct)
            ?? throw new JsonException("Star Printer Manager returned an empty configuration status.");
        await oauth.MarkSuccessfulCallAsync(ct);
        return status;
    }

    public async Task DeleteConfigurationSubmissionAsync(string settingId, CancellationToken ct)
    {
        var token = await oauth.GetAccessTokenAsync(ct);
        var baseUrl = configuration["Star:PrinterManager:BaseUrl"] ?? "https://device-manager.smcs.io/printer/";
        var root = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/", UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Delete,
            new Uri(root, $"api/v1/star-configurations/{Uri.EscapeDataString(settingId)}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Star Printer Manager configuration cancellation returned HTTP {(int)response.StatusCode}.");
        await oauth.MarkSuccessfulCallAsync(ct);
    }

    public async Task<IReadOnlyList<StarDevice>> ListDevicesAsync(CancellationToken ct)
    {
        var token = await oauth.GetAccessTokenAsync(ct);
        var baseUrl = configuration["Star:PrinterManager:BaseUrl"] ?? "https://device-manager.smcs.io/printer/";
        var root = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/", UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root, "api/v1/devices"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Star Printer Manager returned HTTP {(int)response.StatusCode}.");
        var devices = await response.Content.ReadFromJsonAsync<List<StarDevice>>(cancellationToken: ct);
        await oauth.MarkSuccessfulCallAsync(ct);
        return devices ?? [];
    }

    public async Task<IReadOnlyList<StarAsbStatus>> GetAsbHistoryAsync(string deviceId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var token = await oauth.GetAccessTokenAsync(ct);
        var baseUrl = configuration["Star:PrinterManager:BaseUrl"] ?? "https://device-manager.smcs.io/printer/";
        var root = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/", UriKind.Absolute);
        var path = $"api/v1/devices/{Uri.EscapeDataString(deviceId)}/status/asb?from={Uri.EscapeDataString(from.ToUniversalTime().ToString("O"))}&to={Uri.EscapeDataString(to.ToUniversalTime().ToString("O"))}";
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(root, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Star Printer Manager status history returned HTTP {(int)response.StatusCode}.");
        var history = await response.Content.ReadFromJsonAsync<List<StarAsbStatus>>(cancellationToken: ct) ?? [];
        await oauth.MarkSuccessfulCallAsync(ct);
        return history.OrderBy(x => x.UpdatedAt).ToArray();
    }
}

public sealed record StarConfigurationSubmission(
    [property: JsonPropertyName("device_id")] string? DeviceId,
    [property: JsonPropertyName("id")] string? Id);

public sealed record StarConfigurationSubmissionStatus(
    [property: JsonPropertyName("request_time")] DateTimeOffset? RequestTime,
    [property: JsonPropertyName("getting_time")] DateTimeOffset? GettingTime,
    [property: JsonPropertyName("completed_time")] DateTimeOffset? CompletedTime,
    [property: JsonPropertyName("is_sticky")] bool? IsSticky);

public sealed record StarAsbStatus(
    [property: JsonPropertyName("asb_version_number")] string? AsbVersionNumber,
    [property: JsonPropertyName("auto_cutter_error")] bool AutoCutterError,
    [property: JsonPropertyName("cover_status")] bool CoverStatus,
    [property: JsonPropertyName("eeprom_access_error")] bool EepromAccessError,
    [property: JsonPropertyName("etb_comand")] bool EtbComand,
    [property: JsonPropertyName("etb_counter")] string? EtbCounter,
    [property: JsonPropertyName("flash_access_error")] bool FlashAccessError,
    [property: JsonPropertyName("head_thermistor_error")] bool HeadThermistorError,
    [property: JsonPropertyName("black_mark_error")] bool BlackMarkError,
    [property: JsonPropertyName("paper_jam_error")] bool PaperJamError,
    [property: JsonPropertyName("high_temp_stopping")] bool HighTempStopping,
    [property: JsonPropertyName("if_communication")] string? IfCommunication,
    [property: JsonPropertyName("on_off_status")] bool OnOffStatus,
    [property: JsonPropertyName("paper_end")] bool PaperEnd,
    [property: JsonPropertyName("paper_near_end")] bool PaperNearEnd,
    [property: JsonPropertyName("hold_print_status")] bool HoldPrintStatus,
    [property: JsonPropertyName("printer_status_bytes")] string? PrinterStatusBytes,
    [property: JsonPropertyName("sensor_adjustment_error")] bool SensorAdjustmentError,
    [property: JsonPropertyName("sram_access_error")] bool SramAccessError,
    [property: JsonPropertyName("substrate_on_stopping")] bool SubstrateOnStopping,
    [property: JsonPropertyName("supply_voltge_error")] bool SupplyVoltgeError,
    [property: JsonPropertyName("roll_position_error")] bool RollPositionError,
    [property: JsonPropertyName("unrecoverable_error")] bool UnrecoverableError,
    [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt,
    [property: JsonPropertyName("cash_drawer_status")] bool CashDrawerStatus,
    [property: JsonPropertyName("cash_drawer_status11")] int CashDrawerStatus11,
    [property: JsonPropertyName("cash_drawer_status12")] int CashDrawerStatus12,
    [property: JsonPropertyName("cash_drawer_status21")] int CashDrawerStatus21,
    [property: JsonPropertyName("cash_drawer_status22")] int CashDrawerStatus22,
    [property: JsonPropertyName("parts_replacement_notification")] bool PartsReplacementNotification,
    [property: JsonPropertyName("cleaning_notification")] bool CleaningNotification,
    [property: JsonPropertyName("detected_paper_width")] string? DetectedPaperWidth);

public sealed record AsbStatusSnapshot(
    DateTimeOffset UpdatedAt,
    string? AsbVersionNumber,
    bool? OnOffStatus,
    bool? CoverStatus,
    bool? PaperEnd,
    bool? PaperNearEnd,
    bool? AutoCutterError,
    bool? PaperJamError,
    bool? HeadThermistorError,
    bool? UnrecoverableError,
    bool? HighTempStopping,
    bool? HoldPrintStatus,
    bool? CleaningNotification,
    bool? PartsReplacementNotification,
    string? DetectedPaperWidth)
{
    public static AsbStatusSnapshot From(StarAsbStatus status)
    {
        // PostgreSQL timestamptz stores at microsecond precision. Normalize provider
        // timestamps before persistence so rereading the same observation cannot look
        // newer merely because the source value carried sub-microsecond ticks.
        var utc = status.UpdatedAt.UtcDateTime;
        var normalized = new DateTimeOffset(utc.AddTicks(-(utc.Ticks % 10)), TimeSpan.Zero);
        return new AsbStatusSnapshot(
            normalized, status.AsbVersionNumber, status.OnOffStatus, status.CoverStatus, status.PaperEnd, status.PaperNearEnd,
            status.AutoCutterError, status.PaperJamError, status.HeadThermistorError, status.UnrecoverableError,
            status.HighTempStopping, status.HoldPrintStatus, status.CleaningNotification,
            status.PartsReplacementNotification, status.DetectedPaperWidth);
    }
}

public sealed record StarDevice(
    [property: JsonPropertyName("device_id")] string? DeviceId,
    [property: JsonPropertyName("device_name")] string? DeviceName,
    [property: JsonPropertyName("serial_number")] string? SerialNumber,
    [property: JsonPropertyName("mac_address")] string? MacAddress,
    [property: JsonPropertyName("product_type")] string? ProductType,
    [property: JsonPropertyName("product_name")] string? ProductName,
    [property: JsonPropertyName("owned")] bool Owned,
    [property: JsonPropertyName("active")] bool Active,
    [property: JsonPropertyName("connected_date")] DateTimeOffset? ConnectedAt);
