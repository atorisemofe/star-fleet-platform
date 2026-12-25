using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Integrations.Star;

namespace StarFleet.Api.Features.Devices;

public sealed class DeviceRegistrationProcessor(
    StarFleetDbContext db,
    IStarEasyDeploymentClient star,
    AuditWriter audit,
    ILogger<DeviceRegistrationProcessor> logger)
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    public async Task ProcessDueAsync(CancellationToken ct)
    {
        List<RegistrationWorkItem> due;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            await TenantSqlContext.SetPlatformAdminAsync(db, ct);
            due = await db.DeviceRegistrationSessions.AsNoTracking()
                .Where(x => (x.Status == DeviceRegistrationStatus.Starting || x.Status == DeviceRegistrationStatus.Pending)
                    && (!x.UsesInlineConfiguration || x.Status == DeviceRegistrationStatus.Pending || x.ExpiresAt <= DateTimeOffset.UtcNow)
                    && x.NextPollAt <= DateTimeOffset.UtcNow)
                .OrderBy(x => x.NextPollAt).Take(20)
                .Select(x => new RegistrationWorkItem(x.OrganizationId, x.Id, x.SerialNumber, x.Status,
                    x.CreatedByUserId, x.CreatedByIssuer, x.CreatedBySubject, x.LocationId, x.StationId, x.StarConfigId, x.UsesInlineConfiguration, x.ExpiresAt))
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
        }

        foreach (var item in due)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (item.ExpiresAt <= DateTimeOffset.UtcNow)
                {
                    await SetTerminalStateAsync(item, DeviceRegistrationStatus.TimedOut,
                        item.UsesInlineConfiguration
                            ? "The one-time configuration registration session expired before it could start. Start a new registration and retry."
                            : "The printer did not complete authorization within 30 seconds. Start a new registration and retry.", ct);
                    continue;
                }
                if (item.Status == DeviceRegistrationStatus.Starting)
                {
                    await star.StartRegistrationAsync(item.SerialNumber, item.StarConfigId, null, ct);
                    await SetPendingAsync(item, null, null, ct);
                    continue;
                }

                var result = await star.PollRegistrationAsync(item.SerialNumber, ct);
                if (!result.Authorized)
                {
                    await SetPendingAsync(item, result.Step, result.Prompt, ct);
                    continue;
                }
                if (result.DeviceProfile is null || string.IsNullOrWhiteSpace(result.DeviceProfile.DeviceId))
                {
                    await SetTerminalStateAsync(item, DeviceRegistrationStatus.Failed,
                        "Star authorized the printer but did not return a device ID. Contact support before retrying.", ct);
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(result.DeviceProfile.SerialNumber)
                    && !string.Equals(item.SerialNumber, result.DeviceProfile.SerialNumber, StringComparison.OrdinalIgnoreCase))
                {
                    await SetTerminalStateAsync(item, DeviceRegistrationStatus.Failed,
                        "Star returned a different serial number than the one submitted.", ct);
                    continue;
                }
                await CompleteAsync(item, result.DeviceProfile, ct);
            }
            catch (StarEasyDeploymentNotConfiguredException)
            {
                await SetTerminalStateAsync(item, DeviceRegistrationStatus.Failed,
                    "Star Easy Deployment is not configured on the server.", ct);
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning("Star Easy Deployment request failed for registration {RegistrationId}: {Message}", item.Id, ex.Message);
                await SetTerminalStateAsync(item, DeviceRegistrationStatus.Failed,
                    "Star Easy Deployment could not complete the request. Check server credentials and retry.", ct);
            }
            catch (DbUpdateException ex)
            {
                logger.LogWarning("Could not save Star device registration {RegistrationId}: {Message}", item.Id, ex.Message);
                db.ChangeTracker.Clear();
                await SetTerminalStateAsync(item, DeviceRegistrationStatus.Failed,
                    "The registered device could not be assigned. It may already belong to a workspace.", ct);
            }
        }
    }

    private async Task SetPendingAsync(RegistrationWorkItem item, int? step, string? prompt, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TenantSqlContext.SetPlatformAdminAsync(db, ct);
        var session = await db.DeviceRegistrationSessions.SingleOrDefaultAsync(x =>
            x.OrganizationId == item.OrganizationId && x.Id == item.Id, ct);
        if (session is null || session.Status is not (DeviceRegistrationStatus.Starting or DeviceRegistrationStatus.Pending))
        { await tx.CommitAsync(ct); return; }
        if (session.Status == DeviceRegistrationStatus.Starting)
            session.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(30);
        session.Status = DeviceRegistrationStatus.Pending;
        session.Step = step;
        session.Prompt = prompt?.Length > 200 ? prompt[..200] : prompt;
        session.NextPollAt = DateTimeOffset.UtcNow.Add(PollInterval);
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task SetTerminalStateAsync(RegistrationWorkItem item, DeviceRegistrationStatus status,
        string error, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TenantSqlContext.SetPlatformAdminAsync(db, ct);
        var session = await db.DeviceRegistrationSessions.SingleOrDefaultAsync(x =>
            x.OrganizationId == item.OrganizationId && x.Id == item.Id, ct);
        if (session is null || session.Status is not (DeviceRegistrationStatus.Starting or DeviceRegistrationStatus.Pending))
        { await tx.CommitAsync(ct); return; }
        session.Status = status;
        session.Error = error;
        session.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private async Task CompleteAsync(RegistrationWorkItem item, StarRegisteredDeviceProfile profile, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TenantSqlContext.SetPlatformAdminAsync(db, false, ct);
        await TenantSqlContext.SetAsync(db, item.OrganizationId, item.CreatedByUserId, ct);
        var session = await db.DeviceRegistrationSessions.SingleOrDefaultAsync(x =>
            x.OrganizationId == item.OrganizationId && x.Id == item.Id, ct);
        if (session is null || session.Status is not (DeviceRegistrationStatus.Starting or DeviceRegistrationStatus.Pending))
        { await tx.CommitAsync(ct); return; }
        var device = new ManagedDevice
        {
            OrganizationId = item.OrganizationId,
            StarDeviceId = profile.DeviceId!,
            SerialNumber = profile.SerialNumber ?? item.SerialNumber,
            DeviceName = profile.ModelName ?? profile.Model,
            ProductType = profile.ProductType,
            ProductName = profile.ProductName,
            LocationId = item.LocationId,
            StationId = item.StationId,
            AssignedByIssuer = item.CreatedByIssuer,
            AssignedBySubject = item.CreatedBySubject
        };
        db.ManagedDevices.Add(device);
        session.Status = DeviceRegistrationStatus.Completed;
        session.ManagedDeviceId = device.Id;
        session.Prompt = null;
        session.Error = null;
        session.UpdatedAt = DateTimeOffset.UtcNow;
        audit.Add(item.OrganizationId, item.CreatedByUserId, "device.registered", "device", device.Id);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private sealed record RegistrationWorkItem(Guid OrganizationId, Guid Id, string SerialNumber,
        DeviceRegistrationStatus Status, Guid CreatedByUserId, string CreatedByIssuer,
        string CreatedBySubject, Guid? LocationId, Guid? StationId, string? StarConfigId,
        bool UsesInlineConfiguration, DateTimeOffset ExpiresAt);
}
