using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Organizations;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Features.Platform;
using StarFleet.Api.Integrations.Star;

namespace StarFleet.Api.Features.Devices;

public static class DeviceEndpoints
{
    private static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web);

    public static RouteGroupBuilder MapDeviceEndpoints(this RouteGroupBuilder api)
    {
        var organizationGroup = api.MapGroup("/organizations/{organizationId:guid}/devices");
        organizationGroup.MapGet("", async (Guid organizationId, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, IConfiguration configuration, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var devices = await db.ManagedDevices.AsNoTracking().Where(x => x.OrganizationId == organizationId)
                .OrderBy(x => x.DeviceName ?? x.SerialNumber)
                .Select(x => new { x.Id, x.StarDeviceId, x.SerialNumber, x.DeviceName, x.ProductType, x.ProductName, x.LocationId, x.StationId, x.AssignedAt })
                .ToListAsync(ct);
            var statusCache = await db.DeviceStatusCache.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .ToDictionaryAsync(x => x.ManagedDeviceId, ct);
            await tx.CommitAsync(ct);
            var pollIntervalMinutes = Math.Clamp(configuration.GetValue("Star:Monitoring:PollIntervalMinutes", 15), 1, 60);
            var staleAfter = DateTimeOffset.UtcNow.AddMinutes(-(pollIntervalMinutes + 5));
            return Results.Ok(devices.Select(device =>
            {
                statusCache.TryGetValue(device.Id, out var cached);
                var lastChecked = cached?.LastSuccessfulCheckAt;
                var latestStatus = cached?.StatusJson is { } json ? JsonSerializer.Deserialize<AsbStatusSnapshot>(json, SnapshotJson) : null;
                return new
                {
                    device.Id, device.StarDeviceId, device.SerialNumber, device.DeviceName, device.ProductType,
                    device.ProductName, device.LocationId, device.StationId, device.AssignedAt,
                    latestStatus,
                    lastStatusCheckedAt = lastChecked,
                    // ASB history timestamps describe the most recent status change,
                    // not the time of the latest successful poll. An unchanged printer
                    // can legitimately have an old providerUpdatedAt value.
                    statusIsStale = !lastChecked.HasValue || lastChecked.Value < staleAfter || latestStatus is null
                };
            }));
        });

        organizationGroup.MapGet("/{deviceId:guid}/status/asb", async (Guid organizationId, Guid deviceId,
            DateTimeOffset? from, DateTimeOffset? to, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, IStarPrinterManagerClient star, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            var end = to?.ToUniversalTime() ?? DateTimeOffset.UtcNow;
            var start = from?.ToUniversalTime() ?? end.AddHours(-24);
            if (start >= end || end - start > TimeSpan.FromDays(31))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["range"] = ["Choose a valid time range of 31 days or less."] });

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var device = await db.ManagedDevices.AsNoTracking()
                .SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == deviceId, ct);
            if (device is null) return Results.NotFound();
            var starDeviceId = device.StarDeviceId;
            await tx.CommitAsync(ct);
            try
            {
                var history = await star.GetAsbHistoryAsync(starDeviceId, start, end, ct);
                return Results.Ok(new { from = start, to = end, history = history.Select(AsbStatusSnapshot.From) });
            }
            catch (StarIntegrationNotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: 503); }
            catch (StarOAuthReauthorizationRequiredException) { return Results.Problem("The platform owner must reconnect the shared SMCS account.", statusCode: 503); }
            catch (JsonException) { return Results.Problem("Star Printer Manager returned an invalid status history response.", statusCode: 502); }
            catch (HttpRequestException) { return Results.Problem("Star Printer Manager status history request failed.", statusCode: 502); }
        });

        organizationGroup.MapPost("/{deviceId:guid}/status/asb/refresh", async (Guid organizationId, Guid deviceId,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, IStarPrinterManagerClient star, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();

            var end = DateTimeOffset.UtcNow;
            var start = end.AddHours(-24);
            string starDeviceId;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                var device = await db.ManagedDevices.AsNoTracking()
                    .SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == deviceId, ct);
                if (device is null) return Results.NotFound();
                starDeviceId = device.StarDeviceId;
                await tx.CommitAsync(ct);
            }

            IReadOnlyList<StarAsbStatus> history;
            try { history = await star.GetAsbHistoryAsync(starDeviceId, start, end, ct); }
            catch (StarIntegrationNotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: 503); }
            catch (StarOAuthReauthorizationRequiredException) { return Results.Problem("The platform owner must reconnect the shared SMCS account.", statusCode: 503); }
            catch (JsonException) { return Results.Problem("Star Printer Manager returned an invalid status history response.", statusCode: 502); }
            catch (HttpRequestException) { return Results.Problem("Star Printer Manager status history request failed.", statusCode: 502); }

            var checkedAt = DateTimeOffset.UtcNow;
            var latest = history.Count > 0 ? AsbStatusSnapshot.From(history.MaxBy(x => x.UpdatedAt)!) : null;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetPlatformAdminAsync(db, ct);
                var cache = await db.DeviceStatusCache.SingleOrDefaultAsync(x =>
                    x.OrganizationId == organizationId && x.ManagedDeviceId == deviceId, ct);
                if (cache is null)
                {
                    cache = new DeviceStatusCache { OrganizationId = organizationId, ManagedDeviceId = deviceId };
                    db.DeviceStatusCache.Add(cache);
                }
                cache.LastAttemptedCheckAt = checkedAt;
                if (latest is not null)
                {
                    if (!cache.ProviderUpdatedAt.HasValue || latest.UpdatedAt >= cache.ProviderUpdatedAt.Value)
                    {
                        cache.StatusJson = JsonSerializer.Serialize(latest, SnapshotJson);
                        cache.ProviderUpdatedAt = latest.UpdatedAt;
                        await MonitoringAlertEvaluator.ApplySnapshotAsync(db, organizationId, deviceId, latest, ct);
                    }
                    cache.LastSuccessfulCheckAt = checkedAt;
                    cache.LastErrorCategory = null;
                }
                else cache.LastErrorCategory = "NoObservation";
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }

            return Results.Ok(new { from = start, to = end, history = history.Select(AsbStatusSnapshot.From) });
        });

        organizationGroup.MapDelete("/{deviceId:guid}", async (Guid organizationId, Guid deviceId,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var device = await db.ManagedDevices.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == deviceId, ct);
            if (device is null) return Results.NotFound();
            db.ManagedDevices.Remove(device);
            audit.Add(organizationId, allowed.UserId, "device.unassigned", "device", deviceId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });

        organizationGroup.MapPatch("/{deviceId:guid}/location", async (Guid organizationId, Guid deviceId,
            UpdateDeviceLocationRequest request, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var device = await db.ManagedDevices.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == deviceId, ct);
            if (device is null) return Results.NotFound();
            if (request.LocationId is not null && !await db.Locations.AnyAsync(x => x.OrganizationId == organizationId && x.Id == request.LocationId, ct))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["locationId"] = ["The location does not belong to this organization."] });
            if (device.LocationId != request.LocationId)
            {
                device.LocationId = request.LocationId;
                device.StationId = null;
                audit.Add(organizationId, allowed.UserId, "device.location_changed", "device", deviceId);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            return Results.Ok(new { device.Id, device.LocationId, device.StationId });
        });

        organizationGroup.MapPatch("/{deviceId:guid}/station", async (Guid organizationId, Guid deviceId,
            UpdateDeviceStationRequest request, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var device = await db.ManagedDevices.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == deviceId, ct);
            if (device is null) return Results.NotFound();
            PrinterStation? station = null;
            if (request.StationId is not null)
            {
                station = await db.PrinterStations.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == request.StationId, ct);
                if (station is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["Choose a station in this organization."] });
                if (!await db.OrganizationConfigurations.AnyAsync(x => x.OrganizationId == organizationId && x.StationId == station.Id, ct))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["Upload a configuration for this station before assigning printers."] });
            }
            if (device.StationId != station?.Id || (station is not null && device.LocationId != station.LocationId))
            {
                device.StationId = station?.Id;
                if (station is not null) device.LocationId = station.LocationId;
                audit.Add(organizationId, allowed.UserId, "device.station_changed", "device", deviceId);
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
            return Results.Ok(new { device.Id, device.LocationId, device.StationId });
        });

        var platform = api.MapGroup("/platform");
        platform.MapGet("/devices/upstream", async (System.Security.Claims.ClaimsPrincipal principal,
            PlatformAdminAccess admin, IStarPrinterManagerClient star, StarFleetDbContext db, CancellationToken ct) =>
        {
            if (!admin.IsAdministrator(OrganizationAccessService.From(principal))) return Results.NotFound();
            IReadOnlyList<StarDevice> upstream;
            try { upstream = await star.ListDevicesAsync(ct); }
            catch (StarIntegrationNotConfiguredException) { return Results.Problem("Star Printer Manager access token is not configured on the server.", statusCode: 503); }
            catch (StarOAuthReauthorizationRequiredException) { return Results.Problem("The platform owner must reconnect the shared SMCS account.", statusCode: 503); }
            catch (HttpRequestException) { return Results.Problem("Star Printer Manager inventory request failed.", statusCode: 502); }
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetPlatformAdminAsync(db, ct);
            var mapped = await (from device in db.ManagedDevices.AsNoTracking()
                                join organization in db.Organizations.AsNoTracking() on device.OrganizationId equals organization.Id
                                select new { device.StarDeviceId, device.OrganizationId, organizationName = organization.Name }).ToListAsync(ct);
            await tx.CommitAsync(ct);
            var assignments = mapped.ToDictionary(x => x.StarDeviceId, x => new { x.OrganizationId, x.organizationName }, StringComparer.Ordinal);
            var visible = upstream.Where(x => !string.IsNullOrWhiteSpace(x.DeviceId)).Select(x =>
            {
                assignments.TryGetValue(x.DeviceId!, out var assignment);
                return new
                {
                    x.DeviceId, x.DeviceName, x.SerialNumber, x.ProductType, x.ProductName, x.Owned, x.Active,
                    assignedOrganizationId = assignment?.OrganizationId,
                    assignedOrganizationName = assignment?.organizationName
                };
            });
            return Results.Ok(visible);
        });

        platform.MapPost("/organizations/{organizationId:guid}/devices", async (Guid organizationId,
            AssignDeviceRequest request, System.Security.Claims.ClaimsPrincipal principal, PlatformAdminAccess admin,
            IStarPrinterManagerClient star, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (!admin.IsAdministrator(identity)) return Results.NotFound();
            var starDeviceId = request.StarDeviceId?.Trim();
            if (string.IsNullOrWhiteSpace(starDeviceId) || starDeviceId.Length > 200)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["starDeviceId"] = ["A valid Star device ID is required."] });
            IReadOnlyList<StarDevice> upstream;
            try { upstream = await star.ListDevicesAsync(ct); }
            catch (StarIntegrationNotConfiguredException) { return Results.Problem("Star Printer Manager access token is not configured on the server.", statusCode: 503); }
            catch (StarOAuthReauthorizationRequiredException) { return Results.Problem("The platform owner must reconnect the shared SMCS account.", statusCode: 503); }
            catch (HttpRequestException) { return Results.Problem("Star Printer Manager inventory request failed.", statusCode: 502); }
            var matches = upstream.Where(x => string.Equals(x.DeviceId, starDeviceId, StringComparison.Ordinal)).Take(2).ToArray();
            if (matches.Length == 0) return Results.ValidationProblem(new Dictionary<string, string[]> { ["starDeviceId"] = ["The device ID was not returned by the configured Star account."] });
            if (matches.Length > 1) return Results.Conflict(new { error = "Star returned duplicate device IDs; assignment was not made." });
            var selected = matches[0];
            if (!await db.Organizations.AnyAsync(x => x.Id == organizationId, ct)) return Results.NotFound();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetPlatformAdminAsync(db, ct);
            if (await db.ManagedDevices.AnyAsync(x => x.StarDeviceId == starDeviceId, ct))
                return Results.Conflict(new { error = "This Star device is already assigned to an organization." });
            if (request.LocationId is not null)
            {
                await TenantSqlContext.SetAsync(db, organizationId, Guid.Empty, ct);
                await TenantSqlContext.SetPlatformAdminAsync(db, ct);
                if (!await db.Locations.AnyAsync(x => x.OrganizationId == organizationId && x.Id == request.LocationId, ct))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["locationId"] = ["The location does not belong to this organization."] });
            }
            var managed = new ManagedDevice
            {
                OrganizationId = organizationId, StarDeviceId = starDeviceId,
                SerialNumber = selected.SerialNumber, DeviceName = selected.DeviceName,
                ProductType = selected.ProductType, ProductName = selected.ProductName, LocationId = request.LocationId, StationId = null,
                AssignedByIssuer = identity!.Issuer, AssignedBySubject = identity.Subject
            };
            db.ManagedDevices.Add(managed);
            db.PlatformAuditEvents.Add(new PlatformAuditEvent
            {
                ActorIssuer = identity!.Issuer,
                ActorSubject = identity.Subject,
                OrganizationId = organizationId,
                Action = "device.assigned",
                TargetType = "device",
                TargetId = managed.Id,
                DetailsJson = System.Text.Json.JsonSerializer.Serialize(new { starDeviceId }),
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/devices/{managed.Id}", new
            { managed.Id, managed.StarDeviceId, managed.SerialNumber, managed.DeviceName, managed.ProductType, managed.ProductName, managed.LocationId, managed.StationId, managed.AssignedAt });
        });
        return api;
    }

    public sealed record AssignDeviceRequest(string? StarDeviceId, Guid? LocationId);
    public sealed record UpdateDeviceLocationRequest(Guid? LocationId);
    public sealed record UpdateDeviceStationRequest(Guid? StationId);
}
