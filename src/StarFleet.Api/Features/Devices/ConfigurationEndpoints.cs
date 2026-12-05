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
                .Select(x => new { x.Id, x.Name, x.FileName, x.CreatedAt, x.StarConfigId })
                .ToListAsync(ct);
            var assignments = await db.LocationConfigurations.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .Join(db.Locations.AsNoTracking(), assignment => new { assignment.OrganizationId, assignment.LocationId },
                    location => new { location.OrganizationId, LocationId = location.Id },
                    (assignment, location) => new { assignment.ConfigurationId, location.Id, location.Name, assignment.IsDefault })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(configurations.Select(config => new
            {
                config.Id, config.Name, config.FileName, config.CreatedAt, config.StarConfigId,
                locations = assignments.Where(x => x.ConfigurationId == config.Id)
                    .Select(x => new { x.Id, x.Name, x.IsDefault }).ToArray()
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
            if (string.IsNullOrWhiteSpace(configurationJson) || Encoding.UTF8.GetByteCount(configurationJson) > 1_000_000)
                return Validation("starConfigurationFormat", "Configuration JSON is required and must be at most 1 MB.");
            string compactConfigurationJson;
            try
            {
                using var document = JsonDocument.Parse(configurationJson);
                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("title", out var title)
                    || title.ValueKind != JsonValueKind.String || title.GetString() != "star_configuration"
                    || !document.RootElement.TryGetProperty("version", out var version)
                    || version.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(version.GetString()))
                    return Validation("starConfigurationFormat", "The JSON must include title: \"star_configuration\" and a version string.");
                // Easy Deployment reports a missing title for otherwise valid pretty-printed
                // SCF. Send canonical compact JSON so its string validator sees the title token.
                compactConfigurationJson = JsonSerializer.Serialize(document.RootElement);
            }
            catch (JsonException)
            {
                return Validation("starConfigurationFormat", "Enter valid Star Configuration JSON.");
            }

            await using (var tx = await db.Database.BeginTransactionAsync(ct))
            {
                await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
                if (await db.OrganizationConfigurations.AnyAsync(x => x.OrganizationId == organizationId && x.Name == name, ct))
                    return Results.Conflict(new { error = "A configuration with this name already exists in the organization." });
                await tx.CommitAsync(ct);
            }

            string starConfigId;
            try { starConfigId = await star.UploadConfigurationAsync(fileName, compactConfigurationJson, ct); }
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
                if (await db.OrganizationConfigurations.AnyAsync(x => x.OrganizationId == organizationId && x.Name == name, ct))
                    return Results.Conflict(new { error = "A configuration with this name was just created. The uploaded Star configuration may need cleanup." });
                var config = new OrganizationConfiguration
                {
                    OrganizationId = organizationId, Name = name, FileName = fileName, StarConfigId = starConfigId,
                    CreatedByIssuer = identity.Issuer, CreatedBySubject = identity.Subject
                };
                db.OrganizationConfigurations.Add(config);
                audit.Add(organizationId, allowed.UserId, "configuration.created", "configuration", config.Id);
                await db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);
                return Results.Created($"/api/v1/organizations/{organizationId}/configurations/{config.Id}",
                    new { config.Id, config.Name, config.FileName, config.CreatedAt, config.StarConfigId, locations = Array.Empty<object>() });
            }
        });

        group.MapPut("/{configurationId:guid}/locations", async (Guid organizationId, Guid configurationId,
            SetConfigurationLocationsRequest request, ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageConfigurations, ct);
            if (allowed is null) return Results.NotFound();
            var locationIds = request.LocationIds?.Distinct().ToArray() ?? [];
            if (request.LocationIds is not null && request.LocationIds.Count != locationIds.Length)
                return Validation("locationIds", "Each location can be listed only once.");
            var defaultLocationIds = request.DefaultLocationIds?.Distinct().ToArray() ?? [];
            if (request.DefaultLocationIds is not null && request.DefaultLocationIds.Count != defaultLocationIds.Length)
                return Validation("defaultLocationIds", "Each default location can be listed only once.");
            if (defaultLocationIds.Except(locationIds).Any())
                return Validation("defaultLocationIds", "Every default location must also be assigned to this configuration.");

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            if (!await db.OrganizationConfigurations.AnyAsync(x => x.OrganizationId == organizationId && x.Id == configurationId, ct))
                return Results.NotFound();
            var validLocations = await db.Locations.CountAsync(x => x.OrganizationId == organizationId && locationIds.Contains(x.Id), ct);
            if (validLocations != locationIds.Length)
                return Validation("locationIds", "All selected locations must belong to this organization.");
            if (defaultLocationIds.Length > 0)
            {
                var otherDefaults = await db.LocationConfigurations.Where(x => x.OrganizationId == organizationId
                    && defaultLocationIds.Contains(x.LocationId) && x.ConfigurationId != configurationId && x.IsDefault).ToListAsync(ct);
                foreach (var assignment in otherDefaults) assignment.IsDefault = false;
            }
            var previous = await db.LocationConfigurations.Where(x => x.OrganizationId == organizationId && x.ConfigurationId == configurationId).ToListAsync(ct);
            db.LocationConfigurations.RemoveRange(previous);
            await db.SaveChangesAsync(ct);
            foreach (var locationId in locationIds)
                db.LocationConfigurations.Add(new LocationConfiguration
                {
                    OrganizationId = organizationId, LocationId = locationId, ConfigurationId = configurationId,
                    IsDefault = defaultLocationIds.Contains(locationId)
                });
            audit.Add(organizationId, allowed.UserId, "configuration.locations_updated", "configuration", configurationId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { configurationId, locationIds, defaultLocationIds });
        });
        return api;
    }

    private static IResult Validation(string key, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [key] = [message] });

    public sealed record CreateConfigurationRequest(string? Name, string? FileName, string? StarConfigurationFormat);
    public sealed record SetConfigurationLocationsRequest(List<Guid>? LocationIds, List<Guid>? DefaultLocationIds);
}
