using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Integrations.Star;

namespace StarFleet.Api.Features.Devices;

public static class MonitoringAlertEvaluator
{
    private sealed record Condition(string Code, string Severity, string Summary, bool? Active);

    public static async Task ApplySnapshotAsync(StarFleetDbContext db, Guid organizationId,
        Guid managedDeviceId, AsbStatusSnapshot status, CancellationToken ct)
    {
        var observedAt = status.UpdatedAt.ToUniversalTime();
        var conditions = new[]
        {
            new Condition("PrinterDisconnected", "Warning", "Printer disconnected from SMCS", status.OnOffStatus is null ? null : !status.OnOffStatus.Value && status.AsbVersionNumber == "0000"),
            new Condition("PrinterOffline", "Warning", "Printer needs attention", status.OnOffStatus is null ? null : !status.OnOffStatus.Value && status.AsbVersionNumber != "0000"),
            new Condition("PaperOut", "Warning", "Paper out", status.PaperEnd),
            new Condition("PaperNearEnd", "Warning", "Paper near end", status.PaperNearEnd),
            new Condition("CoverOpen", "Warning", "Cover open", status.CoverStatus),
            new Condition("PaperJam", "Critical", "Paper jam", status.PaperJamError),
            new Condition("CutterError", "Warning", "Auto-cutter error", status.AutoCutterError),
            new Condition("HeadThermistorError", "Critical", "Head thermistor error", status.HeadThermistorError),
            new Condition("UnrecoverableError", "Critical", "Unrecoverable printer error", status.UnrecoverableError),
            new Condition("HighTemperatureStop", "Critical", "Printing suspended due to high head temperature", status.HighTempStopping),
            new Condition("HoldPrint", "Warning", "Hold Print is active", status.HoldPrintStatus),
            new Condition("CleaningRequired", "Maintenance", "Printer cleaning is required", status.CleaningNotification),
            new Condition("PartsReplacement", "Maintenance", "Printer parts replacement is due", status.PartsReplacementNotification)
        };

        var current = await db.MonitoringAlerts.Where(x => x.OrganizationId == organizationId &&
            x.ManagedDeviceId == managedDeviceId && x.State != "Resolved").ToListAsync(ct);
        var byCode = current.ToDictionary(x => x.ConditionCode, StringComparer.Ordinal);

        foreach (var condition in conditions)
        {
            byCode.TryGetValue(condition.Code, out var existing);
            if (condition.Active == true)
            {
                if (existing is null)
                {
                    db.MonitoringAlerts.Add(new MonitoringAlert
                    {
                        OrganizationId = organizationId,
                        ManagedDeviceId = managedDeviceId,
                        ConditionCode = condition.Code,
                        Severity = condition.Severity,
                        State = "Open",
                        Summary = condition.Summary,
                        FirstObservedAt = observedAt,
                        LastObservedAt = observedAt,
                        OccurrenceCount = 1
                    });
                }
                else if (observedAt > existing.LastObservedAt)
                {
                    existing.LastObservedAt = observedAt;
                    existing.OccurrenceCount++;
                }
            }
            else if (condition.Active == false && existing is not null && observedAt > existing.LastObservedAt)
            {
                existing.State = "Resolved";
                existing.ResolvedAt = observedAt;
                existing.LastObservedAt = observedAt;
            }
        }
    }
}
