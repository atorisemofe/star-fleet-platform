using Microsoft.EntityFrameworkCore;

namespace StarFleet.Api.Data;

public static class TenantSqlContext
{
    public static Task SetAsync(DbContext db, Guid organizationId, Guid userId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.organization_id', {organizationId.ToString()}, true), set_config('app.user_id', {userId.ToString()}, true)", ct);
}
