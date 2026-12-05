using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace StarFleet.Api.Integrations.Star;

public interface IStarEasyDeploymentClient
{
    Task StartRegistrationAsync(string serialNumber, CancellationToken ct);
    Task<StarRegistrationPoll> PollRegistrationAsync(string serialNumber, CancellationToken ct);
}

public sealed class StarEasyDeploymentNotConfiguredException()
    : Exception("Star Easy Deployment access is not configured.");

public sealed class StarEasyDeploymentClient(HttpClient http, IConfiguration configuration) : IStarEasyDeploymentClient
{
    public async Task StartRegistrationAsync(string serialNumber, CancellationToken ct)
    {
        ConfigureClient();
        using var response = await http.PostAsJsonAsync("accounts/device-operation/start",
            new StartRegistrationRequest(serialNumber), ct);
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

    private sealed record StartRegistrationRequest(
        [property: JsonPropertyName("serial_number")] string SerialNumber);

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
