using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Domain;

namespace StarFleet.Api.Data;

public sealed class StarFleetDbContext(DbContextOptions<StarFleetDbContext> options) : DbContext(options)
{
    public DbSet<ApplicationUser> Users => Set<ApplicationUser>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<ApplicationUser>(b =>
        {
            b.ToTable("application_users");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Issuer).HasColumnName("issuer").HasMaxLength(500).IsRequired();
            b.Property(x => x.Subject).HasColumnName("subject").HasMaxLength(300).IsRequired();
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasIndex(x => new { x.Issuer, x.Subject }).IsUnique();
        });
        model.Entity<Organization>(b =>
        {
            b.ToTable("organizations");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
        });
        model.Entity<OrganizationMember>(b =>
        {
            b.ToTable("organization_members");
            b.HasKey(x => new { x.OrganizationId, x.UserId });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.UserId).HasColumnName("user_id");
            b.Property(x => x.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.JoinedAt).HasColumnName("joined_at");
            b.HasOne(x => x.Organization).WithMany(x => x.Members).HasForeignKey(x => x.OrganizationId);
            b.HasOne(x => x.User).WithMany(x => x.Memberships).HasForeignKey(x => x.UserId);
            b.HasIndex(x => new { x.UserId, x.Status });
        });
        model.Entity<Location>(b =>
        {
            b.ToTable("locations");
            b.HasKey(x => new { x.OrganizationId, x.Id });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            b.Property(x => x.TimeZone).HasColumnName("time_zone").HasMaxLength(100);
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            b.HasIndex(x => new { x.OrganizationId, x.Name }).IsUnique();
        });
        model.Entity<AuditEvent>(b =>
        {
            b.ToTable("audit_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.ActorUserId).HasColumnName("actor_user_id");
            b.Property(x => x.Action).HasColumnName("action").HasMaxLength(80).IsRequired();
            b.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(80).IsRequired();
            b.Property(x => x.TargetId).HasColumnName("target_id");
            b.Property(x => x.DetailsJson).HasColumnType("jsonb");
            b.Property(x => x.DetailsJson).HasColumnName("details_json");
            b.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            b.HasIndex(x => new { x.OrganizationId, x.OccurredAt });
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorUserId);
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
        });
    }
}
