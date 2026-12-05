using Microsoft.EntityFrameworkCore;

namespace StarFleet.Api.Data;

public static class TenantSqlContext
{
    public static Task SetAsync(DbContext db, Guid organizationId, Guid userId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.organization_id', {organizationId.ToString()}, true), set_config('app.user_id', {userId.ToString()}, true)", ct);

    public static Task SetInvitationAsync(DbContext db, Guid organizationId, Guid userId, string tokenHash, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.organization_id', {organizationId.ToString()}, true), set_config('app.user_id', {userId.ToString()}, true), set_config('app.invitation_token_hash', {tokenHash}, true)", ct);

    public static Task SetPlatformAdminAsync(DbContext db, CancellationToken ct) =>
        SetPlatformAdminAsync(db, true, ct);

    public static Task SetPlatformAdminAsync(DbContext db, bool enabled, CancellationToken ct)
    {
        var value = enabled ? "true" : "false";
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.is_platform_admin', {value}, true)", ct);
    }
}
