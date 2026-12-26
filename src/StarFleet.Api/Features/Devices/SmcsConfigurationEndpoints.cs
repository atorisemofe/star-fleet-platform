using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Features.Organizations;
using StarFleet.Api.Integrations.Star;

namespace StarFleet.Api.Features.Devices;

public static class SmcsConfigurationEndpoints
{
    public static RouteGroupBuilder MapSmcsConfigurationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations/{organizationId:guid}/devices/{deviceId:guid}/configuration-operations");

        group.MapGet("", async (Guid organizationId, Guid deviceId, ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            if (!await db.ManagedDevices.AnyAsync(x => x.OrganizationId == organizationId && x.Id == deviceId, ct))
                return Results.NotFound();
            var operations = await db.StarConfigurationOperations.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId && x.ManagedDeviceId == deviceId)
                .OrderByDescending(x => x.CreatedAt)
                .Take(20)
                .Select(x => new { x.Id, x.StarSettingId, x.IsSticky, x.Status, x.CreatedAt, x.UpdatedAt,
                    x.RequestedAt, x.AcquiredAt, x.CompletedAt, x.CancelledAt })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(operations);
        });

        group.MapPost("", async (Guid organizationId, Guid deviceId, SubmitStarConfigurationRequest request,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            IStarPrinterManagerClient star, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageConfigurations, ct);
            if (allowed is null) return Results.NotFound();
            var scf = request.StarConfiguration;
            if (scf.ValueKind != JsonValueKind.Object
                || !scf.TryGetProperty("title", out var title) || title.ValueKind != JsonValueKind.String || title.GetString() != "star_configuration"
                || !scf.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.String
                || (!scf.TryGetProperty("configurations", out var configurations) || configurations.ValueKind != JsonValueKind.Array || configurations.GetArrayLength() == 0)
                   && (!scf.TryGetProperty("firmwares", out var firmwares) || firmwares.ValueKind != JsonValueKind.Array || firmwares.GetArrayLength() == 0))
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["starConfiguration"] = ["Provide a Star Configuration object with title, version, and at least one configuration entry."]
                });

            string starDeviceId;
            string modelIdentity;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                var device = await db.ManagedDevices.AsNoTracking().SingleOrDefaultAsync(
                    x => x.OrganizationId == organizationId && x.Id == deviceId, ct);
                if (device is null) return Results.NotFound();
                starDeviceId = device.StarDeviceId;
                modelIdentity = $"{device.ProductName} {device.ProductType}".ToLowerInvariant();
                await tx.CommitAsync(ct);
            }
            var guidedModel = ResolveGuidedModel(modelIdentity, scf);
            if (guidedModel is null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["deviceId"] = ["The guided SMCS configuration profile is currently reviewed for mC-Label3 and mC-Print3."]
                });
            var unsupportedKey = FindUnsupportedKey(scf, guidedModel);
            if (unsupportedKey is not null)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["starConfiguration"] = [$"The mC-Label3 guided profile does not allow the SCF key '{unsupportedKey}'."]
                });

            IReadOnlyList<StarConfigurationSubmission> submissions;
            try { submissions = await star.SubmitConfigurationAsync(starDeviceId, scf, ct); }
            catch (StarIntegrationNotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: 503); }
            catch (StarOAuthReauthorizationRequiredException) { return Results.Problem("The platform owner must reconnect the shared SMCS account.", statusCode: 503); }
            catch (JsonException) { return Results.Problem("Star Printer Manager returned an invalid configuration response.", statusCode: 502); }
            catch (HttpRequestException) { return Results.Problem("Star Printer Manager configuration submission failed. Check the SMCS connection and configuration access privilege.", statusCode: 502); }

            var submission = submissions.FirstOrDefault(x => x.DeviceId == starDeviceId) ?? submissions.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(submission?.Id))
                return Results.Problem("Star accepted no correlated setting ID. Do not retry until the SMCS activity is checked.", title: "Configuration tracking unavailable", statusCode: 502);

            var now = DateTimeOffset.UtcNow;
            var operation = new StarConfigurationOperation
            {
                OrganizationId = organizationId,
                ManagedDeviceId = deviceId,
                StarSettingId = submission.Id,
                IsSticky = false,
                Status = "Submitted",
                CreatedAt = now,
                UpdatedAt = now
            };
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                db.StarConfigurationOperations.Add(operation);
                audit.Add(organizationId, allowed.UserId, "device.configuration_submitted", "device", deviceId);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }

            return Results.Created($"/api/v1/organizations/{organizationId}/devices/{deviceId}/configuration-operations/{operation.Id}",
                new { operation.Id, operation.StarSettingId, operation.IsSticky, operation.Status, operation.CreatedAt,
                    operation.UpdatedAt, operation.RequestedAt, operation.AcquiredAt, operation.CompletedAt, operation.CancelledAt });
        });

        group.MapPost("/{operationId:guid}/refresh", async (Guid organizationId, Guid deviceId, Guid operationId,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            IStarPrinterManagerClient star, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            StarConfigurationOperation? operation;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                operation = await db.StarConfigurationOperations.SingleOrDefaultAsync(x =>
                    x.OrganizationId == organizationId && x.ManagedDeviceId == deviceId && x.Id == operationId, ct);
                if (operation is null) return Results.NotFound();
                await tx.CommitAsync(ct);
            }

            try
            {
                var status = await star.GetConfigurationSubmissionStatusAsync(operation.StarSettingId, ct);
                operation.RequestedAt = status.RequestTime;
                operation.AcquiredAt = status.GettingTime;
                operation.CompletedAt = status.CompletedTime;
                operation.IsSticky = status.IsSticky ?? false;
                operation.Status = status.CompletedTime.HasValue ? "Completed" : status.GettingTime.HasValue ? "Received" : "Submitted";
                operation.UpdatedAt = DateTimeOffset.UtcNow;
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Ok(new { operation.Id, operation.StarSettingId, operation.IsSticky, operation.Status,
                    operation.CreatedAt, operation.UpdatedAt, operation.RequestedAt, operation.AcquiredAt, operation.CompletedAt,
                    note = "A completion timestamp reports transmission status; it does not independently verify every setting on the printer." });
            }
            catch (StarIntegrationNotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: 503); }
            catch (StarOAuthReauthorizationRequiredException) { return Results.Problem("The platform owner must reconnect the shared SMCS account.", statusCode: 503); }
            catch (JsonException) { return Results.Problem("Star Printer Manager returned an invalid configuration status.", statusCode: 502); }
            catch (HttpRequestException) { return Results.Problem("Star Printer Manager configuration status request failed.", statusCode: 502); }
        });

        group.MapDelete("/{operationId:guid}", async (Guid organizationId, Guid deviceId, Guid operationId,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            IStarPrinterManagerClient star, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageConfigurations, ct);
            if (allowed is null) return Results.NotFound();
            StarConfigurationOperation? operation;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                operation = await db.StarConfigurationOperations.SingleOrDefaultAsync(x =>
                    x.OrganizationId == organizationId && x.ManagedDeviceId == deviceId && x.Id == operationId, ct);
                if (operation is null) return Results.NotFound();
                if (operation.Status == "Completed")
                    return Results.Conflict(new { error = "This configuration has completed. Cancelling it cannot restore settings already applied to the printer." });
                if (operation.Status == "Cancelled")
                    return Results.Conflict(new { error = "This configuration request is already cancelled." });
                await tx.CommitAsync(ct);
            }

            try { await star.DeleteConfigurationSubmissionAsync(operation.StarSettingId, ct); }
            catch (StarIntegrationNotConfiguredException ex) { return Results.Problem(ex.Message, statusCode: 503); }
            catch (StarOAuthReauthorizationRequiredException) { return Results.Problem("The platform owner must reconnect the shared SMCS account.", statusCode: 503); }
            catch (HttpRequestException) { return Results.Problem("Star Printer Manager could not cancel the configuration request.", statusCode: 502); }

            operation.Status = "Cancelled";
            operation.CancelledAt = DateTimeOffset.UtcNow;
            operation.UpdatedAt = operation.CancelledAt.Value;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                await db.SaveChangesAsync(ct);
                audit.Add(organizationId, allowed.UserId, "device.configuration_cancelled", "device", deviceId);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
            }
            return Results.Ok(new { operation.Id, operation.StarSettingId, operation.IsSticky, operation.Status, operation.CreatedAt,
                operation.UpdatedAt, operation.RequestedAt, operation.AcquiredAt, operation.CompletedAt, operation.CancelledAt,
                note = "Cancellation does not restore settings that the printer has already applied." });
        });

        return api;
    }

    public sealed record SubmitStarConfigurationRequest(JsonElement StarConfiguration);

    private static string? ResolveGuidedModel(string modelIdentity, JsonElement scf)
    {
        if (modelIdentity.Contains("mclabel3") || modelIdentity.Contains("mc-label3") || modelIdentity.Contains("mcl32"))
            return "mC-Label3";

        if (modelIdentity.Contains("mcp31") || modelIdentity.Contains("2ndgen") || modelIdentity.Contains("2nd gen")
            || modelIdentity.Contains("second gen"))
            return "mC-Print3(2ndGen)";

        if (modelIdentity.Contains("mcp3") || modelIdentity.Contains("mc-print3"))
        {
            var requestedModel = scf.TryGetProperty("configurations", out var configurations)
                && configurations.ValueKind == JsonValueKind.Array && configurations.GetArrayLength() > 0
                && configurations[0].TryGetProperty("device_name", out var configName)
                    ? configName.GetString()
                    : null;
            requestedModel ??= scf.TryGetProperty("firmwares", out var firmwares)
                && firmwares.ValueKind == JsonValueKind.Array && firmwares.GetArrayLength() > 0
                && firmwares[0].TryGetProperty("device_name", out var firmwareName)
                    ? firmwareName.GetString()
                    : null;
            return requestedModel is "mC-Print3" or "mC-Print3(2ndGen)" ? requestedModel : "mC-Print3";
        }

        return null;
    }

    private static string? FindUnsupportedKey(JsonElement scf, string model)
    {
        var isPrint3 = model is "mC-Print3" or "mC-Print3(2ndGen)";
        var rootKeys = new HashSet<string>(["title", "version", "notification", "print_when_completed_type", "print_when_completed", "configurations", "firmwares"]);
        foreach (var property in scf.EnumerateObject())
        {
            if (!rootKeys.Contains(property.Name)) return property.Name;
            if (property.Name == "configurations" && property.Value.ValueKind == JsonValueKind.Array)
                foreach (var item in property.Value.EnumerateArray())
                {
                    var configurationKeys = new HashSet<string>([
                        "device_name", "print_type", "print_before_writing", "reset_settings_to_default",
                        "selftest_after_writing", "password_protected_settings", "printer_control", "printer_status"
                    ]);
                    if (isPrint3)
                        configurationKeys.UnionWith(["printer_button", "reduced_printing", "interface", "character", "sound"]);
                    var error = CheckObjectKeys(item, configurationKeys.ToArray());
                    if (error is not null) return $"configurations[].{error}";
                    if (!item.TryGetProperty("device_name", out var configModel)
                        || configModel.ValueKind != JsonValueKind.String || configModel.GetString() != model)
                        return "configurations[].device_name";

                    if (item.TryGetProperty("password_protected_settings", out var protectedSettings))
                    {
                        error = CheckObjectKeys(protectedSettings, ["current_password", "new_password", "cloudprnt", "interface"]);
                        if (error is not null) return $"configurations[].password_protected_settings.{error}";
                        if (protectedSettings.TryGetProperty("cloudprnt", out var cloud))
                        {
                            error = CheckObjectKeys(cloud, ["service", "server_url", "polling_time", "user_name", "password", "https_trust_level", "https_trust_level_path_type", "https_trust_level_path", "ntp_server", "ntp_server_option", "cipher_suites_encryption_level", "use_tls_13", "http_response_timeout"]);
                            if (error is not null) return $"configurations[].password_protected_settings.cloudprnt.{error}";
                        }
                        if (protectedSettings.TryGetProperty("interface", out var protectedInterface))
                        {
                            if (isPrint3) return "configurations[].password_protected_settings.interface";
                            error = CheckObjectKeys(protectedInterface, ["network"]);
                            if (error is not null) return $"configurations[].password_protected_settings.interface.{error}";
                            if (protectedInterface.TryGetProperty("network", out var network) && network.ValueKind == JsonValueKind.Array)
                                foreach (var entry in network.EnumerateArray())
                                {
                                    error = CheckObjectKeys(entry, ["target_device", "dns"]);
                                    if (error is not null) return $"configurations[].password_protected_settings.interface.network[].{error}";
                                    if (entry.TryGetProperty("dns", out var dns))
                                    {
                                        error = CheckObjectKeys(dns, ["dns1", "dns2"]);
                                        if (error is not null) return $"configurations[].password_protected_settings.interface.network[].dns.{error}";
                                    }
                                }
                        }
                    }
                    if (item.TryGetProperty("printer_control", out var printerControl))
                    {
                        var allowedKeys = isPrint3
                            ? new[] { "print_width", "reverse_printing", "print_startup_control", "print_speed", "print_density", "line_feed_amount", "processing_after_error_recovery", "cutter_operation", "top_margin", "automatic_external_device_drive" }
                            : new[] { "media_type", "print_width", "reverse_printing", "print_speed", "print_density", "cut_type", "top_margin" };
                        error = CheckObjectKeys(printerControl, allowedKeys);
                        if (error is not null) return $"configurations[].printer_control.{error}";
                    }
                    if (item.TryGetProperty("printer_status", out var printerStatus))
                    {
                        error = CheckObjectKeys(printerStatus, isPrint3 ? ["asb", "nsb"] : ["asb"]);
                        if (error is not null) return $"configurations[].printer_status.{error}";
                        if (printerStatus.TryGetProperty("asb", out var asb))
                        {
                            error = CheckObjectKeys(asb, isPrint3
                                ? ["ethernet", "bluetooth", "usb_a", "usb_b_c"]
                                : ["ethernet", "usb_a"]);
                            if (error is not null) return $"configurations[].printer_status.asb.{error}";
                        }
                        if (printerStatus.TryGetProperty("nsb", out var nsb))
                        {
                            if (!isPrint3) return "configurations[].printer_status.nsb";
                            error = CheckObjectKeys(nsb, ["ethernet", "usb_b_c"]);
                            if (error is not null) return $"configurations[].printer_status.nsb.{error}";
                        }
                    }
                    if (isPrint3 && item.TryGetProperty("printer_button", out var printerButton))
                    {
                        error = CheckObjectKeys(printerButton, ["feed_button", "power_button"]);
                        if (error is not null) return $"configurations[].printer_button.{error}";
                    }
                    if (isPrint3 && item.TryGetProperty("reduced_printing", out var reducedPrinting))
                    {
                        error = CheckObjectKeys(reducedPrinting, ["horizontal_reduced_printing", "barcode_reduced_printing", "horizontal_paper_saving", "vertical_paper_saving"]);
                        if (error is not null) return $"configurations[].reduced_printing.{error}";
                    }
                    if (isPrint3 && item.TryGetProperty("interface", out var interfaceSettings))
                    {
                        error = CheckObjectKeys(interfaceSettings, ["general", "usb"]);
                        if (error is not null) return $"configurations[].interface.{error}";
                        if (interfaceSettings.TryGetProperty("general", out var general))
                        {
                            error = CheckObjectKeys(general, ["interface_lock_timeout", "communication_detection"]);
                            if (error is not null) return $"configurations[].interface.general.{error}";
                        }
                        if (interfaceSettings.TryGetProperty("usb", out var usb))
                        {
                            error = CheckObjectKeys(usb, ["usb_c_function", "serial_number"]);
                            if (error is not null) return $"configurations[].interface.usb.{error}";
                        }
                    }
                    if (isPrint3 && item.TryGetProperty("character", out var character))
                    {
                        error = CheckObjectKeys(character, ["character_code", "special_region", "international_character", "large_font", "code_page", "zero_style", "kanji_character_pitch", "ank_character_pitch"]);
                        if (error is not null) return $"configurations[].character.{error}";
                    }
                    if (isPrint3 && item.TryGetProperty("sound", out var sound))
                    {
                        error = CheckObjectKeys(sound, ["error_sound_playback_function"]);
                        if (error is not null) return $"configurations[].sound.{error}";
                    }
                }
            if (property.Name == "firmwares" && property.Value.ValueKind == JsonValueKind.Array)
                foreach (var item in property.Value.EnumerateArray())
                {
                    var error = CheckObjectKeys(item, ["action", "device_name", "path_type", "path", "file_type", "print_type", "print_before_writing", "selftest_after_writing"]);
                    if (error is not null) return $"firmwares[].{error}";
                    if (!item.TryGetProperty("device_name", out var firmwareModel)
                        || firmwareModel.ValueKind != JsonValueKind.String || firmwareModel.GetString() != model)
                        return "firmwares[].device_name";
                }
        }
        return null;
    }

    private static string? CheckObjectKeys(JsonElement value, string[] allowedKeys)
    {
        if (value.ValueKind != JsonValueKind.Object) return "object";
        var allowed = new HashSet<string>(allowedKeys);
        foreach (var property in value.EnumerateObject())
            if (!allowed.Contains(property.Name)) return property.Name;
        return null;
    }
}
