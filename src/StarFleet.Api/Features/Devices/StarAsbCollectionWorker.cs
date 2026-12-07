using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Integrations.Star;

namespace StarFleet.Api.Features.Devices;

public sealed class StarAsbCollectionWorker(
    IDbContextFactory<StarFleetDbContext> dbFactory,
    IStarPrinterManagerClient star,
    IConfiguration configuration,
    ILogger<StarAsbCollectionWorker> logger) : BackgroundService
{
    private const long CollectionLockId = 573246810;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMinutes = Math.Clamp(configuration.GetValue("Star:Monitoring:PollIntervalMinutes", 15), 1, 60);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await CollectAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Star status collection cycle failed."); }
            try { await timer.WaitForNextTickAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private async Task CollectAsync(CancellationToken ct)
    {
        await using var lockDb = await dbFactory.CreateDbContextAsync(ct);
        await lockDb.Database.OpenConnectionAsync(ct);
        var connection = lockDb.Database.GetDbConnection();
        await using var lockCommand = connection.CreateCommand();
        lockCommand.CommandText = "SELECT pg_try_advisory_lock(@lock_id)";
        AddParameter(lockCommand, "lock_id", CollectionLockId);
        if (!Convert.ToBoolean(await lockCommand.ExecuteScalarAsync(ct))) return;

        try
        {
            List<(Guid OrganizationId, Guid DeviceId, string StarDeviceId)> devices;
            await using (var db = await dbFactory.CreateDbContextAsync(ct))
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetPlatformAdminAsync(db, ct);
                var rows = await db.ManagedDevices.AsNoTracking()
                    .Select(x => new { x.OrganizationId, x.Id, x.StarDeviceId })
                    .ToListAsync(ct);
                devices = rows.Select(x => (x.OrganizationId, x.Id, x.StarDeviceId)).ToList();
                await tx.CommitAsync(ct);
            }

            foreach (var device in devices)
            {
                ct.ThrowIfCancellationRequested();
                var attemptedAt = DateTimeOffset.UtcNow;
                IReadOnlyList<StarAsbStatus>? history = null;
                string? errorCategory = null;
                try { history = await star.GetAsbHistoryAsync(device.StarDeviceId, attemptedAt.AddHours(-24), attemptedAt, ct); }
                catch (StarIntegrationNotConfiguredException) { errorCategory = "NotConfigured"; }
                catch (StarOAuthReauthorizationRequiredException) { errorCategory = "ReauthorizationRequired"; }
                catch (HttpRequestException) { errorCategory = "ProviderRequestFailed"; }
                catch (JsonException) { errorCategory = "ProviderResponseInvalid"; }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested) { errorCategory = "ProviderTimeout"; }

                await using var db = await dbFactory.CreateDbContextAsync(ct);
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await TenantSqlContext.SetPlatformAdminAsync(db, ct);
                var cache = await db.DeviceStatusCache.SingleOrDefaultAsync(x =>
                    x.OrganizationId == device.OrganizationId && x.ManagedDeviceId == device.DeviceId, ct);
                if (cache is null)
                {
                    cache = new DeviceStatusCache { OrganizationId = device.OrganizationId, ManagedDeviceId = device.DeviceId };
                    db.DeviceStatusCache.Add(cache);
                }
                cache.LastAttemptedCheckAt = attemptedAt;
                if (errorCategory is null && history is { Count: > 0 })
                {
                    var newest = history.MaxBy(x => x.UpdatedAt)!;
                    var latest = AsbStatusSnapshot.From(newest);
                    if (!cache.ProviderUpdatedAt.HasValue || latest.UpdatedAt >= cache.ProviderUpdatedAt.Value)
                    {
                        cache.StatusJson = JsonSerializer.Serialize(latest, JsonOptions);
                        cache.ProviderUpdatedAt = latest.UpdatedAt;
                        await MonitoringAlertEvaluator.ApplySnapshotAsync(db, device.OrganizationId, device.DeviceId, latest, ct);
                    }
                    cache.LastSuccessfulCheckAt = attemptedAt;
                    cache.LastErrorCategory = null;
                }
                else cache.LastErrorCategory = errorCategory ?? "NoObservation";
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
        }
        finally
        {
            await using var unlockCommand = connection.CreateCommand();
            unlockCommand.CommandText = "SELECT pg_advisory_unlock(@lock_id)";
            AddParameter(unlockCommand, "lock_id", CollectionLockId);
            await unlockCommand.ExecuteScalarAsync(CancellationToken.None);
        }
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
