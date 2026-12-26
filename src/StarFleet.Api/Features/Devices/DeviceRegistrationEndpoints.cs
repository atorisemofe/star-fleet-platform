using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Features.Organizations;
using StarFleet.Api.Integrations.Star;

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
            StarFleetDbContext db, AuditWriter audit, IStarEasyDeploymentClient star, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageLocations, ct);
            if (allowed is null) return Results.NotFound();
            var serialNumber = request.SerialNumber?.Trim();
            if (string.IsNullOrWhiteSpace(serialNumber) || serialNumber.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["serialNumber"] = ["Enter a printer serial number up to 100 characters."] });

            var oneTimeScf = request.StarConfiguration;
            if (oneTimeScf is not null)
            {
                if (request.ConfigurationId is not null)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["starConfiguration"] = ["Use either a saved station configuration or a one-time SCF, not both."] });
                if (!IsValidOneTimeScf(oneTimeScf.Value))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["starConfiguration"] = ["Provide a Star Configuration object with title 'star_configuration' and a version in x.y.z format. Keep the SCF under 1 MB."] });
                oneTimeScf = oneTimeScf.Value.Clone();
            }

            DeviceRegistrationSession session;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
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
                if (starConfigId is null && oneTimeScf is null)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["Upload a configuration for this station or build a one-time SCF before registering a printer to it."] });
                if (request.ConfigurationId is not null && !await db.OrganizationConfigurations.AnyAsync(x =>
                    x.OrganizationId == organizationId && x.StationId == selectedStation.Id && x.Id == request.ConfigurationId, ct))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["configurationId"] = ["Choose the configuration assigned to this station."] });
            }
            else if (locationId is not null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["stationId"] = ["Choose a station at the selected location."] });
            else if (request.ConfigurationId is not null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["configurationId"] = ["Select a location before choosing a configuration."] });

            var now = DateTimeOffset.UtcNow;
            session = new DeviceRegistrationSession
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
                UsesInlineConfiguration = oneTimeScf is not null,
                CreatedAt = now,
                UpdatedAt = now,
                ExpiresAt = now.AddSeconds(60),
                // Inline sessions stay parked until the direct upstream start call completes.
                NextPollAt = oneTimeScf is null ? now : now.AddSeconds(60)
            };
            db.DeviceRegistrationSessions.Add(session);
            audit.Add(organizationId, allowed.UserId, "device.registration_started", "device-registration", session.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            }

            if (oneTimeScf is not null)
            {
                try
                {
                    // Forward the one-time SCF directly. It is never persisted with the registration session.
                    using var startTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                    await star.StartRegistrationAsync(serialNumber, null, oneTimeScf, startTimeout.Token);
                }
                catch (StarEasyDeploymentNotConfiguredException)
                {
                    await MarkInlineStartFailedAsync(db, session, "Star Easy Deployment is not configured on the server.", ct);
                    return Results.Problem(statusCode: 503, title: "Printer registration could not start",
                        detail: "Star Easy Deployment is not configured on the server.");
                }
                catch (HttpRequestException)
                {
                    await MarkInlineStartFailedAsync(db, session, "Star Easy Deployment could not start this registration. Check the server credentials and try again.", ct);
                    return Results.Problem(statusCode: 502, title: "Printer registration could not start",
                        detail: "Star Easy Deployment could not start this registration. Check the server credentials and try again.");
                }
                catch (OperationCanceledException)
                {
                    await MarkInlineStartFailedAsync(db, session, "Star Easy Deployment took too long to start this registration. Try again.", ct);
                    return Results.Problem(statusCode: 504, title: "Printer registration timed out",
                        detail: "Star Easy Deployment took too long to start this registration. Try again.");
                }

                if (!await MarkInlineStartPendingAsync(db, session, ct))
                    return Results.Problem(statusCode: 504, title: "Printer registration timed out",
                        detail: "The registration session expired before Star Easy Deployment completed its start request. Start a new registration and retry.");
            }

            return Results.Accepted($"/api/v1/organizations/{organizationId}/device-registrations", new
            { session.Id, session.SerialNumber, status = session.Status.ToString(), session.StarConfigId, session.CreatedAt });
        });
        return api;
    }

    private static bool IsValidOneTimeScf(JsonElement configuration)
    {
        if (configuration.ValueKind != JsonValueKind.Object) return false;
        if (System.Text.Encoding.UTF8.GetByteCount(configuration.GetRawText()) > 1_048_576) return false;
        if (!configuration.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String
            || title.GetString() != "star_configuration") return false;
        if (!configuration.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.String)
            return false;
        var parts = version.GetString()?.Split('.');
        return parts is { Length: 3 } && parts.All(part => part.Length > 0 && part.All(char.IsAsciiDigit));
    }

    private static async Task<bool> MarkInlineStartPendingAsync(StarFleetDbContext db, DeviceRegistrationSession session,
        CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TenantSqlContext.SetPlatformAdminAsync(db, ct);
        var current = await db.DeviceRegistrationSessions.SingleOrDefaultAsync(x =>
            x.OrganizationId == session.OrganizationId && x.Id == session.Id, ct);
        if (current is null || current.Status != DeviceRegistrationStatus.Starting)
        { await tx.CommitAsync(ct); return false; }
        current.Status = DeviceRegistrationStatus.Pending;
        current.NextPollAt = DateTimeOffset.UtcNow.AddSeconds(2);
        current.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        session.Status = current.Status;
        session.NextPollAt = current.NextPollAt;
        session.UpdatedAt = current.UpdatedAt;
        return true;
    }

    private static async Task MarkInlineStartFailedAsync(StarFleetDbContext db, DeviceRegistrationSession session,
        string message, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TenantSqlContext.SetPlatformAdminAsync(db, ct);
        var current = await db.DeviceRegistrationSessions.SingleOrDefaultAsync(x =>
            x.OrganizationId == session.OrganizationId && x.Id == session.Id, ct);
        if (current is null || current.Status != DeviceRegistrationStatus.Starting)
        { await tx.CommitAsync(ct); return; }
        current.Status = DeviceRegistrationStatus.Failed;
        current.Error = message;
        current.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        session.Status = current.Status;
        session.Error = current.Error;
        session.UpdatedAt = current.UpdatedAt;
    }

    public sealed record StartRegistrationRequest(string? SerialNumber, Guid? LocationId, Guid? ConfigurationId,
        Guid? StationId = null, JsonElement? StarConfiguration = null);
}
