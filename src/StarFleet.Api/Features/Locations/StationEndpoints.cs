using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Organizations;

namespace StarFleet.Api.Features.Locations;

public static class StationEndpoints
{
    public static RouteGroupBuilder MapStationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations/{organizationId:guid}/locations/{locationId:guid}/stations");
        group.MapGet("", async (Guid organizationId, Guid locationId, ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            if (!await db.Locations.AnyAsync(x => x.OrganizationId == organizationId && x.Id == locationId, ct))
                return Results.NotFound();
            var stations = await db.PrinterStations.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId && x.LocationId == locationId)
                .OrderBy(x => x.Name)
                .Select(x => new { x.Id, x.LocationId, x.Name, x.CreatedAt,
                    Configuration = db.OrganizationConfigurations.Where(c => c.OrganizationId == organizationId && c.StationId == x.Id)
                        .Select(c => new { c.Id, c.Name, c.FileName, c.StarConfigId }).SingleOrDefault() })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(stations);
        });

        group.MapPost("", async (Guid organizationId, Guid locationId, StationRequest request,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageStations, ct);
            if (allowed is null) return Results.NotFound();
            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Enter a station name up to 120 characters."] });
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            if (!await db.Locations.AnyAsync(x => x.OrganizationId == organizationId && x.Id == locationId, ct))
                return Results.NotFound();
            if (await db.PrinterStations.AnyAsync(x => x.OrganizationId == organizationId && x.LocationId == locationId && x.Name == name, ct))
                return Results.Conflict(new { error = "A station with this name already exists at this location." });
            var station = new PrinterStation { OrganizationId = organizationId, LocationId = locationId, Name = name };
            db.PrinterStations.Add(station);
            audit.Add(organizationId, allowed.UserId, "station.created", "station", station.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/locations/{locationId}/stations/{station.Id}",
                new { station.Id, station.LocationId, station.Name, station.CreatedAt, configuration = (object?)null });
        });

        group.MapPatch("/{stationId:guid}", async (Guid organizationId, Guid locationId, Guid stationId,
            StationRequest request, ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageStations, ct);
            if (allowed is null) return Results.NotFound();
            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Enter a station name up to 120 characters."] });
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var station = await db.PrinterStations.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.LocationId == locationId && x.Id == stationId, ct);
            if (station is null) return Results.NotFound();
            if (await db.PrinterStations.AnyAsync(x => x.OrganizationId == organizationId && x.LocationId == locationId && x.Id != stationId && x.Name == name, ct))
                return Results.Conflict(new { error = "A station with this name already exists at this location." });
            if (station.Name != name)
            {
                station.Name = name;
                audit.Add(organizationId, allowed.UserId, "station.renamed", "station", station.Id);
                await db.SaveChangesAsync(ct);
            }
            var configuration = await db.OrganizationConfigurations.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId && x.StationId == station.Id)
                .Select(x => new { x.Id, x.Name, x.FileName, x.StarConfigId }).SingleOrDefaultAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { station.Id, station.LocationId, station.Name, station.CreatedAt, configuration });
        });

        group.MapDelete("/{stationId:guid}", async (Guid organizationId, Guid locationId, Guid stationId,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageStations, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var station = await db.PrinterStations.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.LocationId == locationId && x.Id == stationId, ct);
            if (station is null) return Results.NotFound();
            if (await db.OrganizationConfigurations.AnyAsync(x => x.OrganizationId == organizationId && x.StationId == stationId, ct)
                || await db.ManagedDevices.AnyAsync(x => x.OrganizationId == organizationId && x.StationId == stationId, ct))
                return Results.Conflict(new { error = "Remove the station's configuration and move its devices before deleting it." });
            if (await db.DeviceRegistrationSessions.AnyAsync(x => x.OrganizationId == organizationId && x.StationId == stationId
                && (x.Status == DeviceRegistrationStatus.Starting || x.Status == DeviceRegistrationStatus.Pending), ct))
                return Results.Conflict(new { error = "Wait for or restart the active printer registration before deleting this station." });
            await db.DeviceRegistrationSessions.Where(x => x.OrganizationId == organizationId && x.StationId == stationId)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.StationId, (Guid?)null), ct);
            db.PrinterStations.Remove(station);
            audit.Add(organizationId, allowed.UserId, "station.deleted", "station", station.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });
        return api;
    }

    public sealed record StationRequest(string? Name);
}
