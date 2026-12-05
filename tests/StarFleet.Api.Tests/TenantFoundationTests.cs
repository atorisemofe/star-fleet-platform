using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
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
        }
    }

    private sealed record OrganizationResponse(Guid Id, string Name, string Role);
    private sealed record LocationResponse(Guid Id, string Name, string? TimeZone, DateTimeOffset CreatedAt);
    private sealed record InvitationResponse(Guid Id, string Email, string Role, string InviteToken);
    private sealed record MemberResponse(Guid UserId, string? Name, string? Email, string Role, string Status);
    private sealed record AuditEventResponse(Guid Id, string Action, string TargetType, Guid? TargetId, DateTimeOffset OccurredAt);
    private sealed record RegistrationResponse(Guid Id, string SerialNumber, string Status, int? Step, string? Prompt,
        string? Error, Guid? ManagedDeviceId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
}
