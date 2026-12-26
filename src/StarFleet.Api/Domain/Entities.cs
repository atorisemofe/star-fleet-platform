namespace StarFleet.Api.Domain;

public sealed class ApplicationUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Issuer { get; set; }
    public required string Subject { get; set; }
    public string? Email { get; set; }
    public bool EmailVerified { get; set; }
    public string? DisplayName { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<OrganizationMember> Memberships { get; set; } = [];
}

public sealed class Organization
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<OrganizationMember> Members { get; set; } = [];
}

public sealed class OrganizationMember
{
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public OrganizationRole Role { get; set; }
    public MembershipStatus Status { get; set; } = MembershipStatus.Active;
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;
    public Organization Organization { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
}

public sealed class OrganizationInvitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public required string Email { get; set; }
    public OrganizationRole Role { get; set; }
    public required string TokenHash { get; set; }
    public Guid InvitedByUserId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AcceptedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class Location
{
    public Guid OrganizationId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public string? TimeZone { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PrinterStation
{
    public Guid OrganizationId { get; set; }
    public Guid LocationId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ManagedDevice
{
    public Guid OrganizationId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string StarDeviceId { get; set; }
    public string? SerialNumber { get; set; }
    public string? DeviceName { get; set; }
    public string? ProductType { get; set; }
    public string? ProductName { get; set; }
    public Guid? LocationId { get; set; }
    public Guid? StationId { get; set; }
    public required string AssignedByIssuer { get; set; }
    public required string AssignedBySubject { get; set; }
    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid ActorUserId { get; set; }
    public required string Action { get; set; }
    public required string TargetType { get; set; }
    public Guid? TargetId { get; set; }
    public string? DetailsJson { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PlatformAuditEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string ActorIssuer { get; set; }
    public required string ActorSubject { get; set; }
    public Guid OrganizationId { get; set; }
    public required string Action { get; set; }
    public required string TargetType { get; set; }
    public Guid? TargetId { get; set; }
    public string? DetailsJson { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class DeviceRegistrationSession
{
    public Guid OrganizationId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string SerialNumber { get; set; }
    public DeviceRegistrationStatus Status { get; set; } = DeviceRegistrationStatus.Starting;
    public Guid CreatedByUserId { get; set; }
    public required string CreatedByIssuer { get; set; }
    public required string CreatedBySubject { get; set; }
    public Guid? LocationId { get; set; }
    public Guid? StationId { get; set; }
    public string? StarConfigId { get; set; }
    public bool UsesInlineConfiguration { get; set; }
    public int? Step { get; set; }
    public string? Prompt { get; set; }
    public Guid? ManagedDeviceId { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset NextPollAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OrganizationConfiguration
{
    public Guid OrganizationId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public required string FileName { get; set; }
    public required string StarConfigId { get; set; }
    public Guid? StationId { get; set; }
    public required string CreatedByIssuer { get; set; }
    public required string CreatedBySubject { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StarSmcsConnection
{
    public int Id { get; set; } = 1;
    public string? AccessTokenCiphertext { get; set; }
    public string? RefreshTokenCiphertext { get; set; }
    public DateTimeOffset? AccessTokenExpiresAt { get; set; }
    public string Status { get; set; } = "NotConfigured";
    public string? PendingStateHash { get; set; }
    public string? PendingVerifierCiphertext { get; set; }
    public string? PendingInitiatorIssuer { get; set; }
    public string? PendingInitiatorSubject { get; set; }
    public DateTimeOffset? PendingExpiresAt { get; set; }
    public DateTimeOffset? ConnectedAt { get; set; }
    public DateTimeOffset? LastSuccessfulCallAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class DeviceStatusCache
{
    public Guid OrganizationId { get; set; }
    public Guid ManagedDeviceId { get; set; }
    public string? StatusJson { get; set; }
    public DateTimeOffset? ProviderUpdatedAt { get; set; }
    public DateTimeOffset? LastSuccessfulCheckAt { get; set; }
    public DateTimeOffset LastAttemptedCheckAt { get; set; } = DateTimeOffset.UtcNow;
    public string? LastErrorCategory { get; set; }
}

public sealed class MonitoringAlert
{
    public Guid OrganizationId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ManagedDeviceId { get; set; }
    public required string ConditionCode { get; set; }
    public required string Severity { get; set; }
    public required string State { get; set; } = "Open";
    public required string Summary { get; set; }
    public DateTimeOffset FirstObservedAt { get; set; }
    public DateTimeOffset LastObservedAt { get; set; }
    public int OccurrenceCount { get; set; } = 1;
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public Guid? AcknowledgedByUserId { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StarConfigurationOperation
{
    public Guid OrganizationId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ManagedDeviceId { get; set; }
    public required string StarSettingId { get; set; }
    public bool IsSticky { get; set; }
    public string Status { get; set; } = "Submitted";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RequestedAt { get; set; }
    public DateTimeOffset? AcquiredAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
}

public enum OrganizationRole { OrgOwner, OrgAdmin, OrgOperator, OrgViewer }
public enum MembershipStatus { Invited, Active, Suspended }
public enum DeviceRegistrationStatus { Starting, Pending, Completed, Failed, TimedOut }

public enum OrganizationPermission { Read, ManageLocations, ManageStations, ManageMembers, ManageConfigurations, ManageBilling }
