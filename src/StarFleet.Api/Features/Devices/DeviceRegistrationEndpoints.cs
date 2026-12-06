using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Features.Organizations;

namespace StarFleet.Api.Features.Devices;

public static class DeviceRegistrationEndpoints
{
    public static RouteGroupBuilder MapDeviceRegistrationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations/{organizationId:guid}/device-registrations");
        group.MapGet("", async (Guid organizationId, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var sessions = await db.DeviceRegistrationSessions.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .OrderByDescending(x => x.CreatedAt).Take(20)
                .Select(x => new { x.Id, x.SerialNumber, status = x.Status.ToString(), x.Step, x.Prompt, x.Error, x.ManagedDeviceId, x.LocationId, x.StationId, x.StarConfigId, x.CreatedAt, x.UpdatedAt })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(sessions);
        });

        group.MapPost("", async (Guid organizationId, StartRegistrationRequest request,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            var serialNumber = request.SerialNumber?.Trim();
            if (string.IsNullOrWhiteSpace(serialNumber) || serialNumber.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["serialNumber"] = ["Enter a printer serial number up to 100 characters."] });

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetPlatformAdminAsync(db, ct);
            if (await db.ManagedDevices.AnyAsync(x => x.SerialNumber == serialNumber, ct))
                return Results.Conflict(new { error = "This printer is already assigned to a Star Fleet workspace." });
            if (await db.DeviceRegistrationSessions.AnyAsync(x => x.SerialNumber == serialNumber &&
                (x.Status == DeviceRegistrationStatus.Starting || x.Status == DeviceRegistrationStatus.Pending), ct))
                return Results.Conflict(new { error = "A registration for this printer is already in progress." });
            await TenantSqlContext.SetPlatformAdminAsync(db, false, ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var locationId = request.LocationId;
            PrinterStation? selectedStation = null;
            if (request.StationId is not null)
            {
                selectedStation = await db.PrinterStations.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == request.StationId, ct);
                if (selectedStation is null)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["Choose a station in this organization."] });
                if (locationId is not null && locationId != selectedStation.LocationId)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["The selected station does not belong to the selected location."] });
                locationId = selectedStation.LocationId;
            }
            if (locationId is not null && !await db.Locations.AnyAsync(x =>
                x.OrganizationId == organizationId && x.Id == locationId, ct))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["locationId"] = ["The location does not belong to this organization."] });

            string? starConfigId = null;
            if (selectedStation is not null)
            {
                starConfigId = await db.OrganizationConfigurations.AsNoTracking()
                    .Where(x => x.OrganizationId == organizationId && x.StationId == selectedStation.Id)
                    .Select(x => x.StarConfigId).SingleOrDefaultAsync(ct);
                if (starConfigId is null)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["Upload a configuration for this station before registering a printer to it."] });
                if (request.ConfigurationId is not null && !await db.OrganizationConfigurations.AnyAsync(x =>
                    x.OrganizationId == organizationId && x.StationId == selectedStation.Id && x.Id == request.ConfigurationId, ct))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["configurationId"] = ["Choose the configuration assigned to this station."] });
            }
            else if (locationId is not null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["Choose a station at the selected location."] });
            else if (request.ConfigurationId is not null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["configurationId"] = ["Select a location before choosing a configuration."] });

            var now = DateTimeOffset.UtcNow;
            var session = new DeviceRegistrationSession
            {
                OrganizationId = organizationId,
                SerialNumber = serialNumber,
                Status = DeviceRegistrationStatus.Starting,
                CreatedByUserId = allowed.UserId,
                CreatedByIssuer = identity.Issuer,
                CreatedBySubject = identity.Subject,
                LocationId = locationId,
                StationId = selectedStation?.Id,
                StarConfigId = starConfigId,
                CreatedAt = now,
                UpdatedAt = now,
                ExpiresAt = now.AddSeconds(60),
                NextPollAt = now
            };
            db.DeviceRegistrationSessions.Add(session);
            audit.Add(organizationId, allowed.UserId, "device.registration_started", "device-registration", session.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Accepted($"/api/v1/organizations/{organizationId}/device-registrations", new
            { session.Id, session.SerialNumber, status = session.Status.ToString(), session.StarConfigId, session.CreatedAt });
        });
        return api;
    }

    public sealed record StartRegistrationRequest(string? SerialNumber, Guid? LocationId, Guid? ConfigurationId, Guid? StationId = null);
}
