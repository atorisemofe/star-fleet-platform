using StarFleet.Api.Features.Organizations;

namespace StarFleet.Api.Features.Platform;

public sealed class PlatformAdminAccess(IConfiguration configuration, IHostEnvironment environment)
{
    public bool IsAdministrator(CurrentIdentity? identity)
    {
        if (identity is null) return false;
        var expectedIssuer = configuration["PlatformAdmin:Issuer"];
        var expectedSubject = configuration["PlatformAdmin:Subject"];
        if (environment.IsDevelopment())
        {
            expectedIssuer ??= "https://local.star-fleet.test";
            expectedSubject ??= "local-operator";
        }
        return !string.IsNullOrWhiteSpace(expectedIssuer) && !string.IsNullOrWhiteSpace(expectedSubject)
            && string.Equals(identity.Issuer, expectedIssuer, StringComparison.Ordinal)
            && string.Equals(identity.Subject, expectedSubject, StringComparison.Ordinal);
    }
}
