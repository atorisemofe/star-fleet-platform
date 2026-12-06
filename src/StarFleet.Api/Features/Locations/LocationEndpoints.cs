using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Organizations;

namespace StarFleet.Api.Features.Locations;

public static class LocationEndpoints
{
    public static RouteGroupBuilder MapLocationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations/{organizationId:guid}/locations");
        group.MapGet("/{locationId:guid}", async (Guid organizationId, Guid locationId, ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var location = await db.Locations.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.Id == locationId)
                .Select(x => new { x.Id, x.Name, x.TimeZone, x.CreatedAt }).SingleOrDefaultAsync(ct);
            await tx.CommitAsync(ct);
            return location is null ? Results.NotFound() : Results.Ok(location);
        });
        group.MapGet("", async (Guid organizationId, ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var locations = await db.Locations.AsNoTracking().Where(x => x.OrganizationId == organizationId)
                .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.TimeZone, x.CreatedAt }).ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(locations);
        });
        group.MapPost("", async (Guid organizationId, CreateLocationRequest request, ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required and must be 120 characters or fewer."] });
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            if (await db.Locations.AnyAsync(x => x.OrganizationId == organizationId && x.Name == name, ct))
                return Results.Conflict(new { error = "A location with this name already exists." });
            var location = new Location { OrganizationId = organizationId, Name = name, TimeZone = request.TimeZone?.Trim() };
            db.Locations.Add(location);
            audit.Add(organizationId, allowed.UserId, "location.created", "location", location.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/locations/{location.Id}",
                new { location.Id, location.Name, location.TimeZone, location.CreatedAt });
        });

        group.MapPatch("/{locationId:guid}", async (Guid organizationId, Guid locationId,
            UpdateLocationRequest request, ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required and must be 120 characters or fewer."] });
            var timeZone = request.TimeZone?.Trim();
            if (timeZone?.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["timeZone"] = ["Time zone must be 100 characters or fewer."] });
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var location = await db.Locations.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == locationId, ct);
            if (location is null) return Results.NotFound();
            if (await db.PrinterStations.AnyAsync(x => x.OrganizationId == organizationId && x.LocationId == locationId, ct))
                return Results.Conflict(new { error = "Delete the location's printer stations before deleting the location." });
            if (await db.Locations.AnyAsync(x => x.OrganizationId == organizationId && x.Id != locationId && x.Name == name, ct))
                return Results.Conflict(new { error = "A location with this name already exists." });
            if (location.Name != name || location.TimeZone != timeZone)
            {
                location.Name = name;
                location.TimeZone = string.IsNullOrWhiteSpace(timeZone) ? null : timeZone;
                audit.Add(organizationId, allowed.UserId, "location.updated", "location", locationId);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            return Results.Ok(new { location.Id, location.Name, location.TimeZone, location.CreatedAt });
        });

        group.MapDelete("/{locationId:guid}", async (Guid organizationId, Guid locationId,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var location = await db.Locations.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == locationId, ct);
            if (location is null) return Results.NotFound();
            if (await db.ManagedDevices.AnyAsync(x => x.OrganizationId == organizationId && x.LocationId == locationId, ct))
                return Results.Conflict(new { error = "Move or unassign devices from this location before deleting it." });
            if (await db.DeviceRegistrationSessions.AnyAsync(x => x.OrganizationId == organizationId && x.LocationId == locationId &&
                (x.Status == DeviceRegistrationStatus.Starting || x.Status == DeviceRegistrationStatus.Pending), ct))
                return Results.Conflict(new { error = "Wait for or restart the active printer registration before deleting this location." });
            await db.DeviceRegistrationSessions.Where(x => x.OrganizationId == organizationId && x.LocationId == locationId)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.LocationId, (Guid?)null), ct);
            db.Locations.Remove(location);
            audit.Add(organizationId, allowed.UserId, "location.deleted", "location", locationId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });
        return api;
    }

    public sealed record CreateLocationRequest(string? Name, string? TimeZone);
    public sealed record UpdateLocationRequest(string? Name, string? TimeZone);
}

public sealed class AuditWriter(StarFleetDbContext db)
{
    public void Add(Guid organizationId, Guid actorId, string action, string targetType, Guid? targetId) =>
        db.AuditEvents.Add(new AuditEvent { OrganizationId = organizationId, ActorUserId = actorId,
            Action = action, TargetType = targetType, TargetId = targetId });
}
