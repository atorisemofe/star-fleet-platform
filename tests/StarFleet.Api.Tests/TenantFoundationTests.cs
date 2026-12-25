using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

public sealed class TenantFoundationTests
{
    [Fact]
    public async Task Organization_owner_can_create_location_but_other_user_cannot_read_it()
    {
        var connection = Environment.GetEnvironmentVariable("STARFLEET_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set STARFLEET_TEST_CONNECTION to a migrated PostgreSQL test database.");
        using var factory = new ApiFactory(connection);
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("X-Dev-Subject", $"owner-{Guid.NewGuid():N}");
        var organizationResponse = await owner.PostAsJsonAsync("/api/v1/organizations", new { name = "Tenant test" });
        Assert.Equal(HttpStatusCode.Created, organizationResponse.StatusCode);
        var organization = await organizationResponse.Content.ReadFromJsonAsync<OrganizationResponse>();
        Assert.NotNull(organization);

        var locationResponse = await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/locations", new { name = "Store one", timeZone = "America/New_York" });
        Assert.Equal(HttpStatusCode.Created, locationResponse.StatusCode);
        var location = await locationResponse.Content.ReadFromJsonAsync<LocationResponse>();
        Assert.NotNull(location);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/locations/{location.Id}")).StatusCode);

        var updateResponse = await owner.PatchAsJsonAsync($"/api/v1/organizations/{organization.Id}/locations/{location.Id}",
            new { name = "Store renamed", timeZone = "America/Chicago" });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updatedLocation = await updateResponse.Content.ReadFromJsonAsync<LocationResponse>();
        Assert.NotNull(updatedLocation);
        Assert.Equal("Store renamed", updatedLocation.Name);
        Assert.Equal("America/Chicago", updatedLocation.TimeZone);
        var auditResponse = await owner.GetAsync($"/api/v1/organizations/{organization.Id}/audit-events");
        Assert.Equal(HttpStatusCode.OK, auditResponse.StatusCode);
        var auditEvents = await auditResponse.Content.ReadFromJsonAsync<AuditEventResponse[]>();
        Assert.Contains(auditEvents!, x => x.Action == "location.created");
        Assert.Contains(auditEvents!, x => x.Action == "location.updated");

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Add("X-Dev-Subject", $"outsider-{Guid.NewGuid():N}");
        var crossTenantRead = await otherUser.GetAsync($"/api/v1/organizations/{organization.Id}/locations");
        Assert.Equal(HttpStatusCode.NotFound, crossTenantRead.StatusCode);
        var crossTenantById = await otherUser.GetAsync($"/api/v1/organizations/{organization.Id}/locations/{location.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossTenantById.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherUser.GetAsync($"/api/v1/organizations/{organization.Id}/audit-events")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherUser.GetAsync($"/api/v1/organizations/{organization.Id}/device-registrations")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/v1/organizations/{organization.Id}/locations/{location.Id}")).StatusCode);
        var finalAudit = await (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/audit-events")).Content.ReadFromJsonAsync<AuditEventResponse[]>();
        Assert.Contains(finalAudit!, x => x.Action == "location.deleted");

        var registrationResponse = await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/device-registrations",
            new { serialNumber = "TEST-SERIAL-001", locationId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Accepted, registrationResponse.StatusCode);
        var registration = await registrationResponse.Content.ReadFromJsonAsync<RegistrationResponse>();
        Assert.NotNull(registration);
        var registrations = await (await owner.GetAsync($"/api/v1/organizations/{organization.Id}/device-registrations"))
            .Content.ReadFromJsonAsync<RegistrationResponse[]>();
        Assert.Contains(registrations!, x => x.Id == registration.Id && x.SerialNumber == "TEST-SERIAL-001");
    }

    [Fact]
    public async Task Verified_invitation_acceptance_adds_only_the_invited_identity_to_the_tenant()
    {
        var connection = Environment.GetEnvironmentVariable("STARFLEET_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set STARFLEET_TEST_CONNECTION to a migrated PostgreSQL test database.");
        using var factory = new ApiFactory(connection);
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("X-Dev-Subject", $"owner-{Guid.NewGuid():N}");
        var organizationResponse = await owner.PostAsJsonAsync("/api/v1/organizations", new { name = "Team tenant" });
        var organization = await organizationResponse.Content.ReadFromJsonAsync<OrganizationResponse>();
        Assert.Equal(HttpStatusCode.Created, organizationResponse.StatusCode);
        Assert.NotNull(organization);

        var invitationResponse = await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/invitations",
            new { email = "teammate@example.test", role = "OrgOperator" });
        Assert.Equal(HttpStatusCode.Created, invitationResponse.StatusCode);
        var invitation = await invitationResponse.Content.ReadFromJsonAsync<InvitationResponse>();
        Assert.NotNull(invitation);

        using var wrongEmail = factory.CreateClient();
        wrongEmail.DefaultRequestHeaders.Add("X-Dev-Subject", $"wrong-{Guid.NewGuid():N}");
        wrongEmail.DefaultRequestHeaders.Add("X-Dev-Email", "someone-else@example.test");
        wrongEmail.DefaultRequestHeaders.Add("X-Dev-Email-Verified", "true");
        var wrongAcceptance = await wrongEmail.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/invitations/accept", new { token = invitation!.InviteToken });
        Assert.Equal(HttpStatusCode.NotFound, wrongAcceptance.StatusCode);

        using var invitee = factory.CreateClient();
        invitee.DefaultRequestHeaders.Add("X-Dev-Subject", $"invitee-{Guid.NewGuid():N}");
        invitee.DefaultRequestHeaders.Add("X-Dev-Email", "teammate@example.test");
        invitee.DefaultRequestHeaders.Add("X-Dev-Email-Verified", "true");
        var acceptance = await invitee.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/invitations/accept", new { token = invitation.InviteToken });
        Assert.Equal(HttpStatusCode.OK, acceptance.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await invitee.GetAsync($"/api/v1/organizations/{organization.Id}/locations")).StatusCode);

        var membersResponse = await owner.GetAsync($"/api/v1/organizations/{organization.Id}/members");
        var members = await membersResponse.Content.ReadFromJsonAsync<MemberResponse[]>();
        Assert.Equal(HttpStatusCode.OK, membersResponse.StatusCode);
        Assert.Equal(2, members?.Length);
        Assert.Contains(members!, x => x.Email == "teammate@example.test" && x.Role == "OrgOperator");
        var ownerMember = Assert.Single(members!, x => x.Role == "OrgOwner");
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/v1/organizations/{organization.Id}/members/{ownerMember.UserId}")).StatusCode);
    }

    [Fact]
    public async Task Operator_can_create_named_stations_and_register_printers_with_station_specific_configurations()
    {
        var connection = Environment.GetEnvironmentVariable("STARFLEET_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Set STARFLEET_TEST_CONNECTION to a migrated PostgreSQL test database.");
        using var factory = new ApiFactory(connection);
        using var owner = factory.CreateClient();
        owner.DefaultRequestHeaders.Add("X-Dev-Subject", $"owner-{Guid.NewGuid():N}");
        var organizationResponse = await owner.PostAsJsonAsync("/api/v1/organizations", new { name = "Configuration tenant" });
        var organization = await organizationResponse.Content.ReadFromJsonAsync<OrganizationResponse>();
        Assert.Equal(HttpStatusCode.Created, organizationResponse.StatusCode);
        Assert.NotNull(organization);

        var firstLocation = await (await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/locations", new { name = "Store one" }))
            .Content.ReadFromJsonAsync<LocationResponse>();
        var secondLocation = await (await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/locations", new { name = "Store two" }))
            .Content.ReadFromJsonAsync<LocationResponse>();
        Assert.NotNull(firstLocation);
        Assert.NotNull(secondLocation);

        var invitation = await (await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/invitations",
            new { email = "operator@example.test", role = "OrgOperator" })).Content.ReadFromJsonAsync<InvitationResponse>();
        Assert.NotNull(invitation);
        using var operatorClient = factory.CreateClient();
        operatorClient.DefaultRequestHeaders.Add("X-Dev-Subject", $"operator-{Guid.NewGuid():N}");
        operatorClient.DefaultRequestHeaders.Add("X-Dev-Email", "operator@example.test");
        operatorClient.DefaultRequestHeaders.Add("X-Dev-Email-Verified", "true");
        Assert.Equal(HttpStatusCode.OK, (await operatorClient.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/invitations/accept",
            new { token = invitation!.InviteToken })).StatusCode);

        const string scf = """
            {
              "title": "star_configuration",
              "version": "1.4.0",
              "configurations": []
            }
            """;
        var kitchenStation = await (await operatorClient.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/locations/{firstLocation!.Id}/stations",
            new { name = "Kitchen" })).Content.ReadFromJsonAsync<StationResponse>();
        var kioskStation = await (await operatorClient.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/locations/{firstLocation.Id}/stations",
            new { name = "Kiosk" })).Content.ReadFromJsonAsync<StationResponse>();
        var otherLocationStation = await (await operatorClient.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/locations/{secondLocation!.Id}/stations",
            new { name = "Kitchen" })).Content.ReadFromJsonAsync<StationResponse>();
        Assert.NotNull(kitchenStation);
        Assert.NotNull(kioskStation);
        Assert.NotNull(otherLocationStation);
        Assert.Equal(HttpStatusCode.Conflict, (await operatorClient.PostAsJsonAsync(
            $"/api/v1/organizations/{organization.Id}/locations/{firstLocation.Id}/stations", new { name = "Kitchen" })).StatusCode);

        var configurationResponse = await operatorClient.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/configurations",
            new { name = "Kitchen setup", fileName = "kitchen.json", stationId = kitchenStation!.Id, starConfigurationFormat = scf });
        Assert.Equal(HttpStatusCode.Created, configurationResponse.StatusCode);
        var fakeStar = Assert.IsType<FakeStarEasyDeploymentClient>(factory.Services.GetRequiredService<IStarEasyDeploymentClient>());
        Assert.Equal(JsonValueKind.Object, fakeStar.LastUploadedConfiguration.ValueKind);
        Assert.Equal("star_configuration", fakeStar.LastUploadedConfiguration.GetProperty("title").GetString());
        var configuration = await configurationResponse.Content.ReadFromJsonAsync<ConfigurationResponse>();
        Assert.NotNull(configuration);

        var catalog = await (await operatorClient.GetAsync($"/api/v1/organizations/{organization.Id}/configurations"))
            .Content.ReadFromJsonAsync<ConfigurationResponse[]>();
        Assert.Equal(kitchenStation.Id, Assert.Single(catalog!).Station?.Id);

        var kioskConfigurationResponse = await operatorClient.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/configurations",
            new { name = "Kiosk setup", fileName = "kiosk.json", stationId = kioskStation!.Id, starConfigurationFormat = scf });
        Assert.Equal(HttpStatusCode.Created, kioskConfigurationResponse.StatusCode);
        var kioskConfiguration = await kioskConfigurationResponse.Content.ReadFromJsonAsync<ConfigurationResponse>();
        Assert.NotNull(kioskConfiguration);

        var otherLocationConfigurationResponse = await operatorClient.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/configurations",
            new { name = "Other store kitchen", fileName = "other-kitchen.json", stationId = otherLocationStation!.Id, starConfigurationFormat = scf });
        Assert.Equal(HttpStatusCode.Created, otherLocationConfigurationResponse.StatusCode);
        var otherLocationConfiguration = await otherLocationConfigurationResponse.Content.ReadFromJsonAsync<ConfigurationResponse>();
        Assert.NotNull(otherLocationConfiguration);
        var registration = await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/device-registrations",
            new { serialNumber = "CONFIGURED-KIOSK-1", locationId = firstLocation.Id, stationId = kioskStation.Id, configurationId = kioskConfiguration.Id });
        Assert.Equal(HttpStatusCode.Accepted, registration.StatusCode);
        var registrationBody = await registration.Content.ReadFromJsonAsync<RegistrationResponse>();
        Assert.Equal(kioskConfiguration.StarConfigId, registrationBody?.StarConfigId);

        var defaultRegistration = await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/device-registrations",
            new { serialNumber = "CONFIGURED-DEFAULT-1", locationId = secondLocation!.Id, stationId = otherLocationStation!.Id });
        Assert.Equal(HttpStatusCode.Accepted, defaultRegistration.StatusCode);
        var defaultRegistrationBody = await defaultRegistration.Content.ReadFromJsonAsync<RegistrationResponse>();
        Assert.Equal(otherLocationConfiguration.StarConfigId, defaultRegistrationBody?.StarConfigId);

        var wrongLocationRegistration = await owner.PostAsJsonAsync($"/api/v1/organizations/{organization.Id}/device-registrations",
            new { serialNumber = "CONFIGURED-WRONG-LOCATION-1", locationId = secondLocation.Id, stationId = kioskStation.Id, configurationId = kioskConfiguration.Id });
        Assert.Equal(HttpStatusCode.BadRequest, wrongLocationRegistration.StatusCode);

        var otherOrganizationResponse = await owner.PostAsJsonAsync("/api/v1/organizations", new { name = "Other tenant" });
        var otherOrganization = await otherOrganizationResponse.Content.ReadFromJsonAsync<OrganizationResponse>();
        Assert.NotNull(otherOrganization);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/v1/organizations/{otherOrganization.Id}/locations/{firstLocation.Id}/stations")).StatusCode);
    }

    private sealed class ApiFactory(string connection) : WebApplicationFactory<Program>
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
                services.RemoveAll<IStarEasyDeploymentClient>();
                services.AddSingleton<IStarEasyDeploymentClient, FakeStarEasyDeploymentClient>();
            });
        }
    }

    private sealed class FakeStarEasyDeploymentClient : IStarEasyDeploymentClient
    {
        public JsonElement LastUploadedConfiguration { get; private set; }
        public Task<string> UploadConfigurationAsync(string fileName, JsonElement configuration, CancellationToken ct)
        {
            LastUploadedConfiguration = configuration.Clone();
            return Task.FromResult(Guid.NewGuid().ToString("N"));
        }
        public Task StartRegistrationAsync(string serialNumber, string? starConfigId, JsonElement? starConfiguration, CancellationToken ct) => Task.CompletedTask;
        public Task<StarRegistrationPoll> PollRegistrationAsync(string serialNumber, CancellationToken ct) =>
            Task.FromResult(StarRegistrationPoll.Pending);
    }

    private sealed record OrganizationResponse(Guid Id, string Name, string Role);
    private sealed record LocationResponse(Guid Id, string Name, string? TimeZone, DateTimeOffset CreatedAt);
    private sealed record InvitationResponse(Guid Id, string Email, string Role, string InviteToken);
    private sealed record MemberResponse(Guid UserId, string? Name, string? Email, string Role, string Status);
    private sealed record AuditEventResponse(Guid Id, string Action, string TargetType, Guid? TargetId, DateTimeOffset OccurredAt);
    private sealed record RegistrationResponse(Guid Id, string SerialNumber, string Status, int? Step, string? Prompt,
        string? Error, Guid? ManagedDeviceId, string? StarConfigId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
    private sealed record StationResponse(Guid Id, Guid LocationId, string Name, DateTimeOffset CreatedAt);
    private sealed record ConfigurationResponse(Guid Id, string Name, string FileName, string StarConfigId,
        DateTimeOffset CreatedAt, ConfigurationStationResponse? Station);
    private sealed record ConfigurationStationResponse(Guid Id, string Name, Guid LocationId, string LocationName);
}
