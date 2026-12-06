using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace StarFleet.Api.Integrations.Star;

public interface IStarPrinterManagerClient
{
    Task<IReadOnlyList<StarDevice>> ListDevicesAsync(CancellationToken ct);
}

public sealed class StarIntegrationNotConfiguredException() : Exception("Star Printer Manager access is not configured.");

public sealed class StarPrinterManagerClient(HttpClient http, IConfiguration configuration) : IStarPrinterManagerClient
{
    public async Task<IReadOnlyList<StarDevice>> ListDevicesAsync(CancellationToken ct)
    {
        var token = configuration["Star:PrinterManager:AccessToken"];
        if (string.IsNullOrWhiteSpace(token)) throw new StarIntegrationNotConfiguredException();
        var baseUrl = configuration["Star:PrinterManager:BaseUrl"] ?? "https://device-manager.smcs.io/printer/";
        http.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/", UriKind.Absolute);
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/devices");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Star Printer Manager returned HTTP {(int)response.StatusCode}.");
        var devices = await response.Content.ReadFromJsonAsync<List<StarDevice>>(cancellationToken: ct);
        return devices ?? [];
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
