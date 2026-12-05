-- Durable sessions for Star Easy Deployment's physical printer authorization flow.
CREATE TABLE device_registration_sessions (
    organization_id uuid NOT NULL REFERENCES organizations(id),
    id uuid NOT NULL,
    serial_number varchar(100) NOT NULL,
    status varchar(20) NOT NULL CHECK (status IN ('Starting', 'Pending', 'Completed', 'Failed', 'TimedOut')),
    created_by_user_id uuid NOT NULL REFERENCES application_users(id),
    created_by_issuer varchar(500) NOT NULL,
    created_by_subject varchar(300) NOT NULL,
    location_id uuid,
    step integer,
    prompt varchar(200),
    managed_device_id uuid,
    error varchar(300),
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    next_poll_at timestamptz NOT NULL,
    PRIMARY KEY (organization_id, id),
    CONSTRAINT fk_registration_location FOREIGN KEY (organization_id, location_id)
        REFERENCES locations(organization_id, id)
);
CREATE INDEX ix_device_registration_due ON device_registration_sessions(status, next_poll_at)
    WHERE status IN ('Starting', 'Pending');
CREATE UNIQUE INDEX uq_device_registration_active_serial ON device_registration_sessions(serial_number)
    WHERE status IN ('Starting', 'Pending');

-- One physical serial must never be mapped to multiple customer organizations.
CREATE UNIQUE INDEX uq_managed_devices_serial_number ON managed_devices(serial_number)
    WHERE serial_number IS NOT NULL;

ALTER TABLE device_registration_sessions ENABLE ROW LEVEL SECURITY;
ALTER TABLE device_registration_sessions FORCE ROW LEVEL SECURITY;
CREATE POLICY device_registration_tenant_policy ON device_registration_sessions
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = device_registration_sessions.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active'
            )
        )
    )
    WITH CHECK (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = device_registration_sessions.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active' AND m.role IN ('OrgOwner', 'OrgAdmin')
            )
        )
    );
GRANT SELECT, INSERT, UPDATE ON device_registration_sessions TO starfleet_app;
