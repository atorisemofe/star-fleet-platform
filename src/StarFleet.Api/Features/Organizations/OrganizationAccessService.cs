using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;

namespace StarFleet.Api.Features.Organizations;

public sealed record CurrentIdentity(string Issuer, string Subject, string? Email = null, bool EmailVerified = false, string? DisplayName = null);
public sealed record OrganizationAccess(Guid UserId, OrganizationRole Role);

public sealed class OrganizationAccessService(StarFleetDbContext db)
{
    public static CurrentIdentity? From(ClaimsPrincipal principal)
    {
        var subject = principal.FindFirst("sub")?.Value;
        var issuer = principal.FindFirst("iss")?.Value;
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(issuer)) return null;
        var emailVerified = string.Equals(principal.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase);
        var email = emailVerified ? principal.FindFirst("email")?.Value?.Trim().ToLowerInvariant() : null;
        return new CurrentIdentity(issuer, subject, email, emailVerified, principal.FindFirst("name")?.Value ?? principal.Identity?.Name);
    }

    public async Task<Guid> EnsureUserAsync(CurrentIdentity identity, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.Issuer == identity.Issuer && x.Subject == identity.Subject, ct);
        if (user is not null)
        {
            var changed = false;
            if (identity.EmailVerified && !string.IsNullOrWhiteSpace(identity.Email) && (user.Email != identity.Email || !user.EmailVerified))
            { user.Email = identity.Email; user.EmailVerified = true; changed = true; }
            if (!string.IsNullOrWhiteSpace(identity.DisplayName) && user.DisplayName != identity.DisplayName)
            { user.DisplayName = identity.DisplayName; changed = true; }
            if (changed) await db.SaveChangesAsync(ct);
            return user.Id;
        }
        user = new ApplicationUser
        {
            Issuer = identity.Issuer, Subject = identity.Subject,
            Email = identity.EmailVerified ? identity.Email : null, EmailVerified = identity.EmailVerified,
            DisplayName = identity.DisplayName
        };
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
            return user.Id;
        }
        catch (DbUpdateException)
        {
            db.Entry(user).State = EntityState.Detached;
            var concurrentlyCreated = await db.Users.SingleOrDefaultAsync(
                x => x.Issuer == identity.Issuer && x.Subject == identity.Subject, ct);
            if (concurrentlyCreated is not null) return concurrentlyCreated.Id;
            throw;
        }
    }

    public async Task<OrganizationAccess?> CheckAsync(CurrentIdentity identity, Guid organizationId,
        OrganizationPermission permission, CancellationToken ct)
    {
        var userId = await db.Users.Where(x => x.Issuer == identity.Issuer && x.Subject == identity.Subject)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (userId is null) return null;
        var membership = await db.OrganizationMembers.AsNoTracking()
            .SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.UserId == userId && x.Status == MembershipStatus.Active, ct);
        if (membership is null || !Allowed(membership.Role, permission)) return null;
        return new OrganizationAccess(userId.Value, membership.Role);
    }

    public async Task<List<object>> ListForUserAsync(CurrentIdentity identity, CancellationToken ct)
    {
        var userId = await db.Users.Where(x => x.Issuer == identity.Issuer && x.Subject == identity.Subject)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (userId is null) return [];
        var rows = await db.OrganizationMembers.AsNoTracking().Where(x => x.UserId == userId && x.Status == MembershipStatus.Active)
            .OrderBy(x => x.Organization.Name)
            .Select(x => new { x.Organization.Id, x.Organization.Name, Role = x.Role.ToString() }).ToListAsync(ct);
        return rows.Select(x => (object)x).ToList();
    }

    private static bool Allowed(OrganizationRole role, OrganizationPermission permission) => permission switch
    {
        OrganizationPermission.Read => true,
        OrganizationPermission.ManageLocations => role is OrganizationRole.OrgOwner or OrganizationRole.OrgAdmin,
        OrganizationPermission.ManageStations => role is OrganizationRole.OrgOwner or OrganizationRole.OrgAdmin or OrganizationRole.OrgOperator,
        OrganizationPermission.ManageMembers => role is OrganizationRole.OrgOwner or OrganizationRole.OrgAdmin,
        OrganizationPermission.ManageConfigurations => role is OrganizationRole.OrgOwner or OrganizationRole.OrgAdmin or OrganizationRole.OrgOperator,
        OrganizationPermission.ManageBilling => role is OrganizationRole.OrgOwner,
        _ => false
    };
}
