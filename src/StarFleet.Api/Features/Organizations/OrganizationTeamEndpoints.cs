using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Data;
using StarFleet.Api.Domain;
using StarFleet.Api.Features.Locations;

namespace StarFleet.Api.Features.Organizations;

public static class OrganizationTeamEndpoints
{
    public static RouteGroupBuilder MapOrganizationTeamEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/organizations/{organizationId:guid}");

        group.MapGet("/members", async (Guid organizationId, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.Read, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var members = await db.OrganizationMembers.AsNoTracking().Where(x => x.OrganizationId == organizationId)
                .OrderBy(x => x.JoinedAt)
                .Select(x => new { userId = x.UserId, isCurrentUser = x.UserId == allowed.UserId, name = x.User.DisplayName, email = x.User.EmailVerified ? x.User.Email : null,
                    role = x.Role.ToString(), status = x.Status.ToString(), x.JoinedAt })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(members);
        });

        group.MapGet("/invitations", async (Guid organizationId, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageMembers, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var invitations = await db.OrganizationInvitations.AsNoTracking()
                .Where(x => x.OrganizationId == organizationId && x.AcceptedAt == null && x.RevokedAt == null)
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new { x.Id, x.Email, role = x.Role.ToString(), x.CreatedAt, x.ExpiresAt })
                .ToListAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(invitations);
        });

        group.MapPost("/invitations", async (Guid organizationId, CreateInvitationRequest request,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageMembers, ct);
            if (allowed is null) return Results.NotFound();
            var email = request.Email?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(email) || email.Length > 320 || !new EmailAddressAttribute().IsValid(email))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });
            if (!Enum.TryParse<OrganizationRole>(request.Role, true, out var role) || role == OrganizationRole.OrgOwner)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["role"] = ["Invitations may assign OrgAdmin, OrgOperator, or OrgViewer."] });
            if (allowed.Role == OrganizationRole.OrgAdmin && role != OrganizationRole.OrgOperator && role != OrganizationRole.OrgViewer)
                return Results.Forbid();

            var rawToken = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken))).ToLowerInvariant();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var alreadyMember = await db.OrganizationMembers.AnyAsync(x => x.OrganizationId == organizationId &&
                x.User.Email == email && x.Status == MembershipStatus.Active, ct);
            if (alreadyMember) return Results.Conflict(new { error = "This email already belongs to the organization." });
            if (await db.OrganizationInvitations.AnyAsync(x => x.OrganizationId == organizationId && x.Email == email &&
                x.AcceptedAt == null && x.RevokedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow, ct))
                return Results.Conflict(new { error = "A pending invitation already exists for this email." });

            var invitation = new OrganizationInvitation
            {
                OrganizationId = organizationId, Email = email, Role = role, TokenHash = tokenHash,
                InvitedByUserId = allowed.UserId, ExpiresAt = DateTimeOffset.UtcNow.AddDays(7)
            };
            db.OrganizationInvitations.Add(invitation);
            audit.Add(organizationId, allowed.UserId, "organization.member.invited", "invitation", invitation.Id);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/invitations/{invitation.Id}", new
            {
                invitation.Id, invitation.Email, role = role.ToString(), invitation.CreatedAt, invitation.ExpiresAt,
                inviteToken = rawToken
            });
        });

        group.MapPost("/invitations/accept", async (Guid organizationId, AcceptInvitationRequest request,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            if (!identity.EmailVerified || string.IsNullOrWhiteSpace(identity.Email))
                return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.Token) || request.Token.Length > 200)
                return Results.BadRequest(new { error = "A valid invitation token is required." });
            var tokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Token)))
                .ToLowerInvariant();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetInvitationAsync(db, organizationId, Guid.Empty, tokenHash, ct);
            var invitation = await db.OrganizationInvitations.SingleOrDefaultAsync(x =>
                x.OrganizationId == organizationId && x.TokenHash == tokenHash && x.AcceptedAt == null &&
                x.RevokedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
            if (invitation is null || !string.Equals(invitation.Email, identity.Email, StringComparison.OrdinalIgnoreCase))
                return Results.NotFound();
            var userId = await access.EnsureUserAsync(identity, ct);
            await TenantSqlContext.SetInvitationAsync(db, organizationId, userId, tokenHash, ct);
            var existingMembership = await db.OrganizationMembers.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.UserId == userId, ct);
            if (existingMembership is { Status: MembershipStatus.Active })
                return Results.Conflict(new { error = "This account already has an organization membership." });

            invitation.AcceptedAt = DateTimeOffset.UtcNow;
            if (existingMembership is not null)
            {
                existingMembership.Role = invitation.Role;
                existingMembership.Status = MembershipStatus.Active;
                existingMembership.JoinedAt = DateTimeOffset.UtcNow;
            }
            else db.OrganizationMembers.Add(new OrganizationMember
                { OrganizationId = organizationId, UserId = userId, Role = invitation.Role, Status = MembershipStatus.Active });
            await db.SaveChangesAsync(ct);
            audit.Add(organizationId, userId, "organization.member.joined", "membership", userId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { organizationId, role = invitation.Role.ToString() });
        });

        group.MapDelete("/invitations/{invitationId:guid}", async (Guid organizationId, Guid invitationId,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageMembers, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var invitation = await db.OrganizationInvitations.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.Id == invitationId, ct);
            if (invitation is null) return Results.NotFound();
            if (invitation.AcceptedAt is not null || invitation.RevokedAt is not null) return Results.NoContent();
            invitation.RevokedAt = DateTimeOffset.UtcNow;
            audit.Add(organizationId, allowed.UserId, "organization.invitation.revoked", "invitation", invitationId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });

        group.MapPatch("/members/{memberId:guid}/role", async (Guid organizationId, Guid memberId,
            UpdateMemberRoleRequest request, System.Security.Claims.ClaimsPrincipal principal,
            OrganizationAccessService access, StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageMembers, ct);
            if (allowed is null) return Results.NotFound();
            if (!Enum.TryParse<OrganizationRole>(request.Role, true, out var role) || role == OrganizationRole.OrgOwner)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["role"] = ["Role must be OrgAdmin, OrgOperator, or OrgViewer."] });
            if (allowed.Role == OrganizationRole.OrgAdmin && role == OrganizationRole.OrgAdmin) return Results.Forbid();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var member = await db.OrganizationMembers.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.UserId == memberId, ct);
            if (member is null) return Results.NotFound();
            if (member.Role == OrganizationRole.OrgOwner) return Results.Conflict(new { error = "Transfer organization ownership before changing the owner's access." });
            if (allowed.Role == OrganizationRole.OrgAdmin && member.Role == OrganizationRole.OrgAdmin) return Results.Forbid();
            member.Role = role;
            audit.Add(organizationId, allowed.UserId, "organization.member.role_changed", "membership", memberId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { userId = memberId, role = role.ToString() });
        });

        group.MapDelete("/members/{memberId:guid}", async (Guid organizationId, Guid memberId,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageMembers, ct);
            if (allowed is null) return Results.NotFound();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var member = await db.OrganizationMembers.SingleOrDefaultAsync(x => x.OrganizationId == organizationId && x.UserId == memberId, ct);
            if (member is null) return Results.NotFound();
            if (member.Role == OrganizationRole.OrgOwner) return Results.Conflict(new { error = "Transfer organization ownership before removing the owner." });
            if (allowed.Role == OrganizationRole.OrgAdmin && member.Role == OrganizationRole.OrgAdmin) return Results.Forbid();
            member.Status = MembershipStatus.Suspended;
            audit.Add(organizationId, allowed.UserId, "organization.member.suspended", "membership", memberId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/ownership/transfer", async (Guid organizationId, TransferOwnershipRequest request,
            System.Security.Claims.ClaimsPrincipal principal, OrganizationAccessService access,
            StarFleetDbContext db, AuditWriter audit, CancellationToken ct) =>
        {
            var identity = OrganizationAccessService.From(principal);
            if (identity is null) return Results.Unauthorized();
            var allowed = await access.CheckAsync(identity, organizationId, OrganizationPermission.ManageMembers, ct);
            if (allowed is null) return Results.NotFound();
            if (allowed.Role != OrganizationRole.OrgOwner) return Results.Forbid();
            if (request.NewOwnerUserId == allowed.UserId) return Results.BadRequest(new { error = "Choose another active organization member." });
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TenantSqlContext.SetAsync(db, organizationId, allowed.UserId, ct);
            var currentOwner = await db.OrganizationMembers.SingleAsync(x => x.OrganizationId == organizationId && x.UserId == allowed.UserId, ct);
            var newOwner = await db.OrganizationMembers.SingleOrDefaultAsync(x => x.OrganizationId == organizationId &&
                x.UserId == request.NewOwnerUserId && x.Status == MembershipStatus.Active, ct);
            if (newOwner is null) return Results.NotFound();
            currentOwner.Role = OrganizationRole.OrgAdmin;
            await db.SaveChangesAsync(ct);
            newOwner.Role = OrganizationRole.OrgOwner;
            audit.Add(organizationId, allowed.UserId, "organization.ownership.transferred", "membership", newOwner.UserId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { previousOwnerUserId = allowed.UserId, newOwnerUserId = newOwner.UserId });
        });

        return api;
    }

    public sealed record CreateInvitationRequest(string? Email, string? Role);
    public sealed record AcceptInvitationRequest(string? Token);
    public sealed record UpdateMemberRoleRequest(string? Role);
    public sealed record TransferOwnershipRequest(Guid NewOwnerUserId);
}
