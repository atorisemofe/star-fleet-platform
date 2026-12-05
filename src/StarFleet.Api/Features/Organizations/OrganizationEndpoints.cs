using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;

namespace StarFleet.Api.Features.Organizations;

public static class OrganizationEndpoints
{
    public static RouteGroupBuilder MapOrganizationEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations");
        group.MapGet("", async (ClaimsPrincipal principal, OrganizationAccessService access, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            return identity is null ? Results.Unauthorized() : Results.Ok(await access.ListForUserAsync(identity, ct));
        });
        group.MapPost("", async (CreateOrganizationRequest request, ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, CancellationToken ct) =>
        {
            var name = request.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Name is required and must be 120 characters or fewer."] });
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var userId = await access.EnsureUserAsync(identity, ct);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var organization = new Organization { Name = name };
            await TenantSqlContext.SetAsync(db, organization.Id, userId, ct);
            db.Organizations.Add(organization);
            db.OrganizationMembers.Add(new OrganizationMember { OrganizationId = organization.Id, UserId = userId, Role = OrganizationRole.OrgOwner });
            await db.SaveChangesAsync(ct);
            db.AuditEvents.Add(new AuditEvent { OrganizationId = organization.Id, ActorUserId = userId, Action = "organization.created", TargetType = "organization", TargetId = organization.Id });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/v1/organizations/{organization.Id}", new { organization.Id, organization.Name, role = OrganizationRole.OrgOwner.ToString() });
        });
        return api;
    }

    public sealed record CreateOrganizationRequest(string? Name);
}
