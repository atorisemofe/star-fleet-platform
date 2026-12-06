using StarFleet.Api.Features.Organizations;
using StarFleet.Api.Integrations.Star;

namespace StarFleet.Api.Features.Platform;

public static class StarSmcsOAuthEndpoints
{
    public static void MapStarSmcsOAuthEndpoints(this WebApplication app)
    {
        app.MapGet("/callback", async (string? code, string? state, string? error,
            StarSmcsOAuthService oauth, IConfiguration configuration, CancellationToken ct) =>
        {
            var webOrigin = configuration["Web:Origin"] ?? "http://localhost:5173";
            var result = "error";
            if (string.IsNullOrWhiteSpace(error) && !string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(state))
            {
                try
                {
                    await oauth.CompleteAuthorizationAsync(state, code, ct);
                    result = "connected";
                }
                catch (StarOAuthStateException) { result = "error"; }
                catch (StarIntegrationNotConfiguredException) { result = "error"; }
                catch (HttpRequestException) { result = "error"; }
            }
            return Results.Redirect($"{webOrigin.TrimEnd('/')}/?smcs={result}");
        }).AllowAnonymous();
    }

    public static RouteGroupBuilder MapStarSmcsOAuthEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/platform/smcs");
        group.MapGet("/status", async (System.Security.Claims.ClaimsPrincipal principal,
            PlatformAdminAccess admin, StarSmcsOAuthService oauth, CancellationToken ct) =>
        {
            if (!admin.IsAdministrator(OrganizationAccessService.From(principal))) return Results.NotFound();
            return Results.Ok(await oauth.GetStatusAsync(ct));
        });

        group.MapPost("/connect", async (System.Security.Claims.ClaimsPrincipal principal,
            PlatformAdminAccess admin, StarSmcsOAuthService oauth, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (!admin.IsAdministrator(identity)) return Results.NotFound();
            try
            {
                var url = await oauth.CreateAuthorizationUrlAsync(identity!.Issuer, identity.Subject, ct);
                return Results.Ok(new { authorizationUrl = url });
            }
            catch (StarIntegrationNotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: 503); }
        });
        return api;
    }
}
