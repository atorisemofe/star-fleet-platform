using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Organizations;

namespace StarFleet.Api.Features.Platform;

public static class AuditEndpoints
{
    public static RouteGroupBuilder MapAuditEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/organizations/{organizationId:guid}/audit-events", async (Guid organizationId,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var events = await db.AuditEvents.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .OrderByDescending(x => x.OccurredAt)
                .Take(100)
                .Select(x => new { x.Id, x.ActorUserId, x.Action, x.TargetType, x.TargetId, x.DetailsJson, x.OccurredAt })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(events);
        });

        api.MapGet("/platform/audit-events", async (Guid? organizationId,
            System.Security.Claims.ClaimsPrincipal principal, PlatformAdminAccess admin,
            StarFleetDbContext db, CancellationToken ct) =>
        {
            if (!admin.IsAdministrator(OrganizationAccessService.From(principal))) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetPlatformAdminAsync(db, ct);
            var query = db.PlatformAuditEvents.AsNoTracking().AsQueryable();
            if (organizationId is not null) query = query.Where(x => x.OrganizationId == organizationId.Value);
            var events = await query.OrderByDescending(x => x.OccurredAt).Take(100)
                .Select(x => new { x.Id, x.ActorIssuer, x.ActorSubject, x.OrganizationId, x.Action, x.TargetType, x.TargetId, x.DetailsJson, x.OccurredAt })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(events);
        });
        return api;
    }
}
