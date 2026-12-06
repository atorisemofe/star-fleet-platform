using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Organizations;

namespace StarFleet.Api.Features.Platform;

public static class PlatformEndpoints
{
    public static RouteGroupBuilder MapPlatformEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/platform");
        group.MapGet("/access", (System.Security.Claims.ClaimsPrincipal principal, PlatformAdminAccess access) =>
            Results.Ok(new { isPlatformAdmin = access.IsAdministrator(OrganizationAccessService.From(principal)) }));

        group.MapGet("/overview", async (System.Security.Claims.ClaimsPrincipal principal, PlatformAdminAccess access,
            StarFleetDbContext db, CancellationToken ct) =>
        {
            if (!access.IsAdministrator(OrganizationAccessService.From(principal))) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetPlatformAdminAsync(db, ct);
            var organizations = await db.Organizations.AsNoTracking().OrderBy(x => x.Name)
                .Select(x => new
                {
                    x.Id, x.Name, x.CreatedAt,
                    memberCount = db.OrganizationMembers.Count(m => m.OrganizationId == x.Id && m.Status == MembershipStatus.Active),
                    locationCount = db.Locations.Count(l => l.OrganizationId == x.Id)
                }).ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { organizationCount = organizations.Count, organizations });
        });
        return api;
    }
}
