using Microsoft.EntityFrameworkCore;
using StarFleet.Api.Domain;

namespace StarFleet.Api.Data;

public sealed class StarFleetDbContext(DbContextOptions<StarFleetDbContext> options) : DbContext(options)
{
    public DbSet<ApplicationUser> Users => Set<ApplicationUser>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<OrganizationInvitation> OrganizationInvitations => Set<OrganizationInvitation>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<PrinterStation> PrinterStations => Set<PrinterStation>();
    public DbSet<ManagedDevice> ManagedDevices => Set<ManagedDevice>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<PlatformAuditEvent> PlatformAuditEvents => Set<PlatformAuditEvent>();
    public DbSet<DeviceRegistrationSession> DeviceRegistrationSessions => Set<DeviceRegistrationSession>();
    public DbSet<OrganizationConfiguration> OrganizationConfigurations => Set<OrganizationConfiguration>();
    public DbSet<StarSmcsConnection> StarSmcsConnections => Set<StarSmcsConnection>();
    public DbSet<DeviceStatusCache> DeviceStatusCache => Set<DeviceStatusCache>();
    public DbSet<StarConfigurationOperation> StarConfigurationOperations => Set<StarConfigurationOperation>();
    public DbSet<MonitoringAlert> MonitoringAlerts => Set<MonitoringAlert>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<ApplicationUser>(b =>
        {
            b.ToTable("application_users");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Issuer).HasColumnName("issuer").HasMaxLength(500).IsRequired();
            b.Property(x => x.Subject).HasColumnName("subject").HasMaxLength(300).IsRequired();
            b.Property(x => x.Email).HasColumnName("email").HasMaxLength(320);
            b.Property(x => x.EmailVerified).HasColumnName("email_verified");
            b.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(200);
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
        model.Entity<OrganizationInvitation>(b =>
        {
            b.ToTable("organization_invitations");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Email).HasColumnName("email").HasMaxLength(320).IsRequired();
            b.Property(x => x.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64).IsRequired();
            b.Property(x => x.InvitedByUserId).HasColumnName("invited_by_user_id");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            b.Property(x => x.AcceptedAt).HasColumnName("accepted_at");
            b.Property(x => x.RevokedAt).HasColumnName("revoked_at");
            b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.InvitedByUserId);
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
        model.Entity<PrinterStation>(b =>
        {
            b.ToTable("printer_stations");
            b.HasKey(x => new { x.OrganizationId, x.Id });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.LocationId).HasColumnName("location_id");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasOne<Location>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.LocationId });
            b.HasIndex(x => new { x.OrganizationId, x.LocationId, x.Id }).IsUnique();
            b.HasIndex(x => new { x.OrganizationId, x.LocationId, x.Name }).IsUnique();
        });
        model.Entity<ManagedDevice>(b =>
        {
            b.ToTable("managed_devices");
            b.HasKey(x => new { x.OrganizationId, x.Id });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.StarDeviceId).HasColumnName("star_device_id").HasMaxLength(200).IsRequired();
            b.Property(x => x.SerialNumber).HasColumnName("serial_number").HasMaxLength(200);
            b.Property(x => x.DeviceName).HasColumnName("device_name").HasMaxLength(200);
            b.Property(x => x.ProductType).HasColumnName("product_type").HasMaxLength(100);
            b.Property(x => x.ProductName).HasColumnName("product_name").HasMaxLength(200);
            b.Property(x => x.LocationId).HasColumnName("location_id");
            b.Property(x => x.StationId).HasColumnName("station_id");
            b.Property(x => x.AssignedByIssuer).HasColumnName("assigned_by_issuer").HasMaxLength(500).IsRequired();
            b.Property(x => x.AssignedBySubject).HasColumnName("assigned_by_subject").HasMaxLength(300).IsRequired();
            b.Property(x => x.AssignedAt).HasColumnName("assigned_at");
            b.HasIndex(x => x.StarDeviceId).IsUnique();
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            b.HasOne<Location>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.LocationId });
            b.HasOne<PrinterStation>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.StationId });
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
        model.Entity<PlatformAuditEvent>(b =>
        {
            b.ToTable("platform_audit_events");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ActorIssuer).HasColumnName("actor_issuer").HasMaxLength(500).IsRequired();
            b.Property(x => x.ActorSubject).HasColumnName("actor_subject").HasMaxLength(300).IsRequired();
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Action).HasColumnName("action").HasMaxLength(80).IsRequired();
            b.Property(x => x.TargetType).HasColumnName("target_type").HasMaxLength(80).IsRequired();
            b.Property(x => x.TargetId).HasColumnName("target_id");
            b.Property(x => x.DetailsJson).HasColumnName("details_json").HasColumnType("jsonb");
            b.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            b.HasIndex(x => new { x.OrganizationId, x.OccurredAt });
        });
        model.Entity<DeviceRegistrationSession>(b =>
        {
            b.ToTable("device_registration_sessions");
            b.HasKey(x => new { x.OrganizationId, x.Id });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.SerialNumber).HasColumnName("serial_number").HasMaxLength(100).IsRequired();
            b.Property(x => x.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
            b.Property(x => x.CreatedByIssuer).HasColumnName("created_by_issuer").HasMaxLength(500).IsRequired();
            b.Property(x => x.CreatedBySubject).HasColumnName("created_by_subject").HasMaxLength(300).IsRequired();
            b.Property(x => x.LocationId).HasColumnName("location_id");
            b.Property(x => x.StationId).HasColumnName("station_id");
            b.Property(x => x.StarConfigId).HasColumnName("star_config_id").HasMaxLength(200);
            b.Property(x => x.UsesInlineConfiguration).HasColumnName("uses_inline_configuration");
            b.Property(x => x.Step).HasColumnName("step");
            b.Property(x => x.Prompt).HasColumnName("prompt").HasMaxLength(200);
            b.Property(x => x.ManagedDeviceId).HasColumnName("managed_device_id");
            b.Property(x => x.Error).HasColumnName("error").HasMaxLength(300);
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            b.Property(x => x.NextPollAt).HasColumnName("next_poll_at");
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.CreatedByUserId);
            b.HasOne<Location>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.LocationId });
            b.HasOne<PrinterStation>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.StationId });
            b.HasIndex(x => new { x.Status, x.NextPollAt });
        });
        model.Entity<OrganizationConfiguration>(b =>
        {
            b.ToTable("organization_configurations");
            b.HasKey(x => new { x.OrganizationId, x.Id });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            b.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            b.Property(x => x.StarConfigId).HasColumnName("star_config_id").HasMaxLength(200).IsRequired();
            b.Property(x => x.StationId).HasColumnName("station_id");
            b.Property(x => x.CreatedByIssuer).HasColumnName("created_by_issuer").HasMaxLength(500).IsRequired();
            b.Property(x => x.CreatedBySubject).HasColumnName("created_by_subject").HasMaxLength(300).IsRequired();
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
            b.HasIndex(x => new { x.OrganizationId, x.Name });
            b.HasIndex(x => new { x.OrganizationId, x.StarConfigId }).IsUnique();
            b.HasIndex(x => new { x.OrganizationId, x.StationId }).IsUnique().HasFilter("station_id IS NOT NULL");
            b.HasOne<PrinterStation>().WithMany().HasForeignKey(x => new { x.OrganizationId, x.StationId });
        });
        model.Entity<StarSmcsConnection>(b =>
        {
            b.ToTable("star_smcs_connections");
            b.HasKey(x => x.Id);
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.AccessTokenCiphertext).HasColumnName("access_token_ciphertext");
            b.Property(x => x.RefreshTokenCiphertext).HasColumnName("refresh_token_ciphertext");
            b.Property(x => x.AccessTokenExpiresAt).HasColumnName("access_token_expires_at");
            b.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            b.Property(x => x.PendingStateHash).HasColumnName("pending_state_hash").HasMaxLength(64);
            b.Property(x => x.PendingVerifierCiphertext).HasColumnName("pending_verifier_ciphertext");
            b.Property(x => x.PendingInitiatorIssuer).HasColumnName("pending_initiator_issuer").HasMaxLength(500);
            b.Property(x => x.PendingInitiatorSubject).HasColumnName("pending_initiator_subject").HasMaxLength(300);
            b.Property(x => x.PendingExpiresAt).HasColumnName("pending_expires_at");
            b.Property(x => x.ConnectedAt).HasColumnName("connected_at");
            b.Property(x => x.LastSuccessfulCallAt).HasColumnName("last_successful_call_at");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });
        model.Entity<DeviceStatusCache>(b =>
        {
            b.ToTable("device_status_cache");
            b.HasKey(x => new { x.OrganizationId, x.ManagedDeviceId });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.ManagedDeviceId).HasColumnName("managed_device_id");
            b.Property(x => x.StatusJson).HasColumnName("status_json").HasColumnType("jsonb");
            b.Property(x => x.ProviderUpdatedAt).HasColumnName("provider_updated_at");
            b.Property(x => x.LastSuccessfulCheckAt).HasColumnName("last_successful_check_at");
            b.Property(x => x.LastAttemptedCheckAt).HasColumnName("last_attempted_check_at");
            b.Property(x => x.LastErrorCategory).HasColumnName("last_error_category").HasMaxLength(40);
            b.HasOne<ManagedDevice>().WithMany().HasForeignKey(x => new { x.OrganizationId, Id = x.ManagedDeviceId }).OnDelete(DeleteBehavior.Cascade);
        });
        model.Entity<MonitoringAlert>(b =>
        {
            b.ToTable("monitoring_alerts");
            b.HasKey(x => new { x.OrganizationId, x.Id });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ManagedDeviceId).HasColumnName("managed_device_id");
            b.Property(x => x.ConditionCode).HasColumnName("condition_code").HasMaxLength(60).IsRequired();
            b.Property(x => x.Severity).HasColumnName("severity").HasMaxLength(20).IsRequired();
            b.Property(x => x.State).HasColumnName("state").HasMaxLength(20).IsRequired();
            b.Property(x => x.Summary).HasColumnName("summary").HasMaxLength(240).IsRequired();
            b.Property(x => x.FirstObservedAt).HasColumnName("first_observed_at");
            b.Property(x => x.LastObservedAt).HasColumnName("last_observed_at");
            b.Property(x => x.OccurrenceCount).HasColumnName("occurrence_count");
            b.Property(x => x.AcknowledgedAt).HasColumnName("acknowledged_at");
            b.Property(x => x.AcknowledgedByUserId).HasColumnName("acknowledged_by_user_id");
            b.Property(x => x.ResolvedAt).HasColumnName("resolved_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasOne<ManagedDevice>().WithMany().HasForeignKey(x => new { x.OrganizationId, Id = x.ManagedDeviceId }).OnDelete(DeleteBehavior.Cascade);
            b.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.AcknowledgedByUserId).OnDelete(DeleteBehavior.SetNull);
            b.HasIndex(x => new { x.OrganizationId, x.State, x.FirstObservedAt });
            b.HasIndex(x => new { x.OrganizationId, x.ManagedDeviceId, x.ConditionCode }).IsUnique()
                .HasFilter("state <> 'Resolved'");
        });
        model.Entity<StarConfigurationOperation>(b =>
        {
            b.ToTable("star_configuration_operations");
            b.HasKey(x => new { x.OrganizationId, x.Id });
            b.Property(x => x.OrganizationId).HasColumnName("organization_id");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ManagedDeviceId).HasColumnName("managed_device_id");
            b.Property(x => x.StarSettingId).HasColumnName("star_setting_id").HasMaxLength(200).IsRequired();
            b.Property(x => x.IsSticky).HasColumnName("is_sticky");
            b.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.RequestedAt).HasColumnName("requested_at");
            b.Property(x => x.AcquiredAt).HasColumnName("acquired_at");
            b.Property(x => x.CompletedAt).HasColumnName("completed_at");
            b.Property(x => x.CancelledAt).HasColumnName("cancelled_at");
            b.HasOne<ManagedDevice>().WithMany().HasForeignKey(x => new { x.OrganizationId, Id = x.ManagedDeviceId }).OnDelete(DeleteBehavior.Cascade);
            b.HasIndex(x => new { x.OrganizationId, x.ManagedDeviceId, x.CreatedAt });
            b.HasIndex(x => x.StarSettingId);
        });
    }
}
