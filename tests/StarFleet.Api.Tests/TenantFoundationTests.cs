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

        using var otherUser = factory.CreateClient();
        otherUser.DefaultRequestHeaders.Add("X-Dev-Subject", $"outsider-{Guid.NewGuid():N}");
        var crossTenantRead = await otherUser.GetAsync($"/api/v1/organizations/{organization.Id}/locations");
        Assert.Equal(HttpStatusCode.NotFound, crossTenantRead.StatusCode);
        var crossTenantById = await otherUser.GetAsync($"/api/v1/organizations/{organization.Id}/locations/{location.Id}");
        Assert.Equal(HttpStatusCode.NotFound, crossTenantById.StatusCode);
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
}
