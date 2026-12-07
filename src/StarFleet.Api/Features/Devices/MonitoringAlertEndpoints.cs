using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Features.Organizations;

namespace StarFleet.Api.Features.Devices;

public static class MonitoringAlertEndpoints
{
    public static RouteGroupBuilder MapMonitoringAlertEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations/{organizationId:guid}/alerts");

        group.MapGet("", async (Guid organizationId, string? state, Guid? deviceId, ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            if (state is not null && state is not ("Open" or "Acknowledged" or "Resolved"))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["state"] = ["State must be Open, Acknowledged, or Resolved."] });

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var query = db.MonitoringAlerts.AsNoTracking().Where(x => x.OrganizationId == organizationId);
            if (state is not null) query = query.Where(x => x.State == state);
            if (deviceId.HasValue) query = query.Where(x => x.ManagedDeviceId == deviceId.Value);
            var alerts = await query
                .OrderBy(x => x.State == "Open" ? 0 : x.State == "Acknowledged" ? 1 : 2)
                .ThenByDescending(x => x.FirstObservedAt)
                .Take(100)
                .Select(x => new MonitoringAlertResponse(x.Id, x.ManagedDeviceId, x.ConditionCode,
                    x.Severity, x.State, x.Summary, x.FirstObservedAt, x.LastObservedAt,
                    x.OccurrenceCount, x.AcknowledgedAt, x.AcknowledgedByUserId, x.ResolvedAt))
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(alerts);
        });

        group.MapPost("/{alertId:guid}/acknowledge", async (Guid organizationId, Guid alertId,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            if (allowed.Role is OrganizationRole.OrgViewer) return Results.Forbid();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            // Alert mutations are performed only after the organization membership and role
            // check above. The current RLS policy permits platform collector writes only.
            await TenantSqlContext.SetPlatformAdminAsync(db, ct);
            var alert = await db.MonitoringAlerts.SingleOrDefaultAsync(x =>
                x.OrganizationId == organizationId && x.Id == alertId, ct);
            if (alert is null) return Results.NotFound();
            if (alert.State == "Resolved") return Results.Conflict(new { error = "Resolved alerts cannot be acknowledged." });
            if (alert.State == "Open")
            {
                alert.State = "Acknowledged";
                alert.AcknowledgedAt = DateTimeOffset.UtcNow;
                alert.AcknowledgedByUserId = allowed.UserId;
                audit.Add(organizationId, allowed.UserId, "monitoring.alert.acknowledged", "monitoring_alert", alert.Id);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            return Results.Ok(new MonitoringAlertResponse(alert.Id, alert.ManagedDeviceId, alert.ConditionCode,
                alert.Severity, alert.State, alert.Summary, alert.FirstObservedAt, alert.LastObservedAt,
                alert.OccurrenceCount, alert.AcknowledgedAt, alert.AcknowledgedByUserId, alert.ResolvedAt));
        });

        return api;
    }

    public sealed record MonitoringAlertResponse(Guid Id, Guid ManagedDeviceId, string ConditionCode,
        string Severity, string State, string Summary, DateTimeOffset FirstObservedAt,
        DateTimeOffset LastObservedAt, int OccurrenceCount, DateTimeOffset? AcknowledgedAt,
        Guid? AcknowledgedByUserId, DateTimeOffset? ResolvedAt);
}
