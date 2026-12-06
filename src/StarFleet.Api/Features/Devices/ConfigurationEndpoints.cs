using System.Security.Claims;
using System.Text.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Locations;
using StarFleet.Api.Features.Organizations;
using StarFleet.Api.Integrations.Star;

namespace StarFleet.Api.Features.Devices;

public static class ConfigurationEndpoints
{
    public static RouteGroupBuilder MapConfigurationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations/{organizationId:guid}/configurations");
        group.MapGet("", async (Guid organizationId, ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var configurations = await db.OrganizationConfigurations.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .OrderBy(x => x.Name)
                .Select(x => new { x.Id, x.Name, x.FileName, x.CreatedAt, x.StarConfigId, x.StationId })
                .ToListAsync(ct);
            var stationAssignments = await db.PrinterStations.AsNoTracking()
                .Where(station => station.OrganizationId == organizationId)
                .Join(db.Locations.AsNoTracking(), station => new { station.OrganizationId, LocationId = station.LocationId },
                    location => new { location.OrganizationId, LocationId = location.Id },
                    (station, location) => new { station.Id, station.Name, station.LocationId, locationName = location.Name })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(configurations.Select(config => new
            {
                config.Id, config.Name, config.FileName, config.CreatedAt, config.StarConfigId,
                station = stationAssignments.Where(x => x.Id == config.StationId)
                    .Select(x => new { x.Id, x.Name, x.LocationId, x.locationName }).SingleOrDefault()
            }));
        });

        group.MapPost("", async (Guid organizationId, CreateConfigurationRequest request, ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, IStarEasyDeploymentClient star,
            AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageConfigurations, ct);
            if (allowed is null) return Results.NotFound();
            var name = request.Name?.Trim();
            var fileName = Path.GetFileName(request.FileName?.Trim() ?? "");
            var configurationJson = request.StarConfigurationFormat;
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Validation("name", "Name is required and must be 120 characters or fewer.");
            if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255)
                return Validation("fileName", "A file name up to 255 characters is required.");
            if (request.StationId is null)
                return Validation("stationId", "Choose a station before uploading a configuration.");
            if (string.IsNullOrWhiteSpace(configurationJson) || Encoding.UTF8.GetByteCount(configurationJson) > 1_000_000)
                return Validation("starConfigurationFormat", "Configuration JSON is required and must be at most 1 MB.");
            JsonElement starConfiguration;
            try
            {
                using var document = JsonDocument.Parse(configurationJson);
                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("title", out var title)
                    || title.ValueKind != JsonValueKind.String || title.GetString() != "star_configuration"
                    || !document.RootElement.TryGetProperty("version", out var version)
                    || version.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(version.GetString()))
                    return Validation("starConfigurationFormat", "The JSON must include title: \"star_configuration\" and a version string.");
                starConfiguration = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return Validation("starConfigurationFormat", "Enter valid Star Configuration JSON.");
            }

            Guid? stationConfigurationToReplace = null;
            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                if (request.StationId is not null)
                {
                    if (!await db.PrinterStations.AnyAsync(x => x.OrganizationId == organizationId && x.Id == request.StationId, ct))
                        return Validation("stationId", "Choose a station in this organization.");
                    stationConfigurationToReplace = await db.OrganizationConfigurations
                        .Where(x => x.OrganizationId == organizationId && x.StationId == request.StationId)
                        .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
                }
                await tx.CommitAsync(ct);
            }

            string starConfigId;
            try { starConfigId = await star.UploadConfigurationAsync(fileName, starConfiguration, ct); }
            catch (StarEasyDeploymentNotConfiguredException)
            { return Results.Problem("Star Easy Deployment is not configured on the server.", statusCode: 503); }
            catch (StarEasyDeploymentUploadException ex)
            {
                var detail = ex.StatusCode switch
                {
                    System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden =>
                        "The Star Easy Deployment server credential was rejected or lacks permission.",
                    System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity =>
                        "Star Easy Deployment rejected the configuration. Check the SCF fields and format.",
                    _ => "Star Easy Deployment could not accept the configuration."
                };
                if (!string.IsNullOrWhiteSpace(ex.ProviderDetail)) detail += $" Provider: {ex.ProviderDetail}";
                return Results.Problem(
                    detail: $"{detail} (HTTP {(int?)ex.StatusCode ?? 502}).",
                    title: "Configuration upload failed", statusCode: 502);
            }
            catch (HttpRequestException)
            { return Results.Problem("Star Easy Deployment upload failed before a response was received. Check the API server logs and network connection.", statusCode: 502); }

            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                if (stationConfigurationToReplace is not null)
                {
                    var existing = await db.OrganizationConfigurations.SingleOrDefaultAsync(x =>
                        x.OrganizationId == organizationId && x.Id == stationConfigurationToReplace && x.StationId == request.StationId, ct);
                    if (existing is null)
                        return Results.Conflict(new { error = "The station configuration changed during upload. The uploaded Star configuration may need cleanup." });
                    existing.Name = name;
                    existing.FileName = fileName;
                    existing.StarConfigId = starConfigId;
                    audit.Add(organizationId, allowed.UserId, "configuration.replaced", "configuration", existing.Id);
                    await db.SaveChangesAsync(ct);
                    await tx.CommitAsync(ct);
                    return Results.Ok(new { existing.Id, existing.Name, existing.FileName, existing.CreatedAt,
                        existing.StarConfigId, existing.StationId, station = (object?)null });
                }
                var config = new OrganizationConfiguration
                {
                    OrganizationId = organizationId, Name = name, FileName = fileName, StarConfigId = starConfigId,
                    StationId = request.StationId,
                    CreatedByIssuer = identity.Issuer, CreatedBySubject = identity.Subject
                };
                db.OrganizationConfigurations.Add(config);
                audit.Add(organizationId, allowed.UserId, "configuration.created", "configuration", config.Id);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Created($"/api/v1/organizations/{organizationId}/configurations/{config.Id}",
                    new { config.Id, config.Name, config.FileName, config.CreatedAt, config.StarConfigId, config.StationId,
                        station = (object?)null });
            }
        });

        group.MapDelete("/{configurationId:guid}", async (Guid organizationId, Guid configurationId,
            ClaimsPrincipal principal, OrganizationAccessService access, StarFleetDbContext db,
            AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageConfigurations, ct);
            if (allowed is null) return Results.NotFound();

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var configuration = await db.OrganizationConfigurations.SingleOrDefaultAsync(x =>
                x.OrganizationId == organizationId && x.Id == configurationId, ct);
            if (configuration is null) return Results.NotFound();

            // Easy Deployment does not expose a delete API. This removes only the
            // Star Fleet catalog/assignment record; the provider-side SCF remains.
            db.OrganizationConfigurations.Remove(configuration);
            audit.Add(organizationId, allowed.UserId, "configuration.removed_locally", "configuration", configuration.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });

        return api;
    }

    private static IResult Validation(string key, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [key] = [message] });

    public sealed record CreateConfigurationRequest(string? Name, string? FileName, string? StarConfigurationFormat, Guid? StationId = null);
}
