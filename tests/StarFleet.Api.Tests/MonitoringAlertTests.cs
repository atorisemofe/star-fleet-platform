using System.Net;
using System.Text.Json;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using StarFleet.Api.Integrations.Star;
using Xunit;

namespace StarFleet.Api.Tests;

public sealed class MonitoringAlertTests
{
    [Fact]
    public async Task Status_changes_create_one_tenant_alert_episode_that_members_can_acknowledge_and_resolve()
    {
        var connection = Environment.GetEnvironmentVariable("STARFLEET_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set STARFLEET_TEST_CONNECTION to a migrated PostgreSQL test database.");
        using var factory = new AlertApiFactory(connection);
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("X-Dev-Subject", "local-operator");

        var organizationResponse = await owner.PostAsJsonAsync("/api/v1/organizations", new { name = $"Alert tenant {Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.Created, organizationResponse.StatusCode);
        var organization = await organizationResponse.Content.ReadFromJsonAsync<OrganizationResponse>();
        Assert.NotNull(organization);

        var fakeStar = factory.Services.GetRequiredService<FakeStarPrinterManagerClient>();
        var firstObservation = DateTimeOffset.UtcNow.AddMinutes(-3);
        fakeStar.SetStatus(Status(firstObservation, online: true, paperEnd: true, coverOpen: true));
        var assignment = await owner.PostAsJsonAsync($"/api/v1/platform/organizations/{organization.Id}/devices",
            new { starDeviceId = fakeStar.DeviceId, locationId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Created, assignment.StatusCode);
        var device = await assignment.Content.ReadFromJsonAsync<DeviceResponse>();
        Assert.NotNull(device);

        var refreshPath = $"/api/v1/organizations/{organization.Id}/devices/{device.Id}/status/asb/refresh";
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync(refreshPath, content: null)).StatusCode);
        var firstAlerts = await (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/alerts?state=Open"))
            .Content.ReadFromJsonAsync<AlertResponse[]>();
        Assert.NotNull(firstAlerts);
        Assert.Equal(2, firstAlerts.Length);
        Assert.Contains(firstAlerts, x => x.ConditionCode == "PaperOut");
        Assert.Contains(firstAlerts, x => x.ConditionCode == "CoverOpen");

        // Re-reading the same provider observation must not create another episode or increment its count.
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync(refreshPath, content: null)).StatusCode);
        var repeatedAlerts = await (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/alerts?state=Open"))
            .Content.ReadFromJsonAsync<AlertResponse[]>();
        Assert.Equal(2, repeatedAlerts?.Length);
        Assert.All(repeatedAlerts!, x => Assert.Equal(1, x.OccurrenceCount));

        var paperAlert = Assert.Single(repeatedAlerts!, x => x.ConditionCode == "PaperOut");
        var acknowledge = await owner.PostAsync($"/api/v1/organizations/{organization.Id}/alerts/{paperAlert.Id}/acknowledge", content: null);
        Assert.Equal(HttpStatusCode.OK, acknowledge.StatusCode);
        var acknowledged = await acknowledge.Content.ReadFromJsonAsync<AlertResponse>();
        Assert.Equal("Acknowledged", acknowledged?.State);

        using var outsider = factory.CreateClient();
        outsider.DefaultRequestHeaders.Add("X-Dev-Subject", $"outsider-{Guid.NewGuid():N}");
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"/api/v1/organizations/{organization.Id}/alerts")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.PostAsync($"/api/v1/organizations/{organization.Id}/alerts/{paperAlert.Id}/acknowledge", content: null)).StatusCode);

        fakeStar.SetStatus(Status(firstObservation.AddSeconds(30), online: false, paperEnd: false, coverOpen: false, asbVersionNumber: "0000"));
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync(refreshPath, content: null)).StatusCode);
        var disconnectedAlerts = await (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/alerts?state=Open"))
            .Content.ReadFromJsonAsync<AlertResponse[]>();
        Assert.Single(disconnectedAlerts!);
        Assert.Equal("PrinterDisconnected", disconnectedAlerts![0].ConditionCode);
        var devicesResponse = await owner.GetAsync($"/api/v1/organizations/{organization.Id}/devices");
        using (var devicesJson = JsonDocument.Parse(await devicesResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal("0000", devicesJson.RootElement[0].GetProperty("latestStatus").GetProperty("asbVersionNumber").GetString());
        }

        fakeStar.SetStatus(Status(firstObservation.AddMinutes(1), online: false, paperEnd: false, coverOpen: true));
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync(refreshPath, content: null)).StatusCode);
        var offlineAlerts = await (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/alerts?state=Open"))
            .Content.ReadFromJsonAsync<AlertResponse[]>();
        var needsAttentionAlert = Assert.Single(offlineAlerts!, x => x.ConditionCode == "PrinterOffline");
        Assert.Equal("Printer needs attention", needsAttentionAlert.Summary);
        Assert.Contains(offlineAlerts!, x => x.ConditionCode == "CoverOpen");
        Assert.DoesNotContain(offlineAlerts!, x => x.ConditionCode == "PrinterDisconnected");

        fakeStar.SetStatus(Status(firstObservation.AddMinutes(2), online: true, paperEnd: false, coverOpen: false));
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync(refreshPath, content: null)).StatusCode);
        var resolvedAlerts = await (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/alerts?state=Resolved"))
            .Content.ReadFromJsonAsync<AlertResponse[]>();
        Assert.Equal(5, resolvedAlerts?.Length);
        Assert.Contains(resolvedAlerts!, x => x.ConditionCode == "PrinterDisconnected");
        Assert.All(resolvedAlerts!, x => Assert.NotNull(x.ResolvedAt));
    }

    private static StarAsbStatus Status(DateTimeOffset updatedAt, bool online, bool paperEnd, bool coverOpen, string asbVersionNumber = "0842") => new(
        AsbVersionNumber: asbVersionNumber, AutoCutterError: false, CoverStatus: coverOpen,
        EepromAccessError: false, EtbComand: false, EtbCounter: "00000", FlashAccessError: false,
        HeadThermistorError: false, BlackMarkError: false, PaperJamError: false, HighTempStopping: false,
        IfCommunication: "0042", OnOffStatus: online, PaperEnd: paperEnd, PaperNearEnd: false,
        HoldPrintStatus: false, PrinterStatusBytes: "64640000", SensorAdjustmentError: false,
        SramAccessError: false, SubstrateOnStopping: false, SupplyVoltgeError: false,
        RollPositionError: false, UnrecoverableError: false, UpdatedAt: updatedAt,
        CashDrawerStatus: false, CashDrawerStatus11: 0, CashDrawerStatus12: 0,
        CashDrawerStatus21: 0, CashDrawerStatus22: 0, PartsReplacementNotification: false,
        CleaningNotification: false, DetectedPaperWidth: "000");

    private sealed class AlertApiFactory(string connection) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(Environments.Development);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:StarFleet"] = connection,
                ["Web:Origin"] = "http://localhost:5173"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IStarPrinterManagerClient>();
                services.AddSingleton<FakeStarPrinterManagerClient>();
                services.AddSingleton<IStarPrinterManagerClient>(sp => sp.GetRequiredService<FakeStarPrinterManagerClient>());
            });
        }
    }

    public sealed class FakeStarPrinterManagerClient : IStarPrinterManagerClient
    {
        public string DeviceId { get; } = $"test-star-{Guid.NewGuid():N}";
        private StarAsbStatus _status = Status(DateTimeOffset.UtcNow, online: true, paperEnd: false, coverOpen: false);
        public void SetStatus(StarAsbStatus status) => _status = status;

        public Task<IReadOnlyList<StarDevice>> ListDevicesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StarDevice>>([new StarDevice(DeviceId, "Alert test printer", "TEST-ALERT-1",
                "00:00:00:00:00:01", "mC-Label3", "mC-Label3", true, true, DateTimeOffset.UtcNow)]);

        public Task<IReadOnlyList<StarAsbStatus>> GetAsbHistoryAsync(string deviceId, DateTimeOffset from,
            DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<StarAsbStatus>>([_status]);
        public Task<IReadOnlyList<StarConfigurationSubmission>> SubmitConfigurationAsync(string deviceId,
            System.Text.Json.JsonElement configuration, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StarConfigurationSubmission>>([]);

        public Task<StarConfigurationSubmissionStatus> GetConfigurationSubmissionStatusAsync(string settingId,
            CancellationToken ct) => Task.FromResult(new StarConfigurationSubmissionStatus(null, null, null, null));

        public Task DeleteConfigurationSubmissionAsync(string settingId, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed record OrganizationResponse(Guid Id, string Name, string Role);
    private sealed record DeviceResponse(Guid Id, string StarDeviceId, string? SerialNumber);
    private sealed record AlertResponse(Guid Id, Guid ManagedDeviceId, string ConditionCode, string Severity,
        string State, string Summary, DateTimeOffset FirstObservedAt, DateTimeOffset LastObservedAt,
        int OccurrenceCount, DateTimeOffset? AcknowledgedAt, Guid? AcknowledgedByUserId, DateTimeOffset? ResolvedAt);
}
