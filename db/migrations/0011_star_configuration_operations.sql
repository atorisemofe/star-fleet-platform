CREATE TABLE star_configuration_operations (
    organization_id uuid NOT NULL,
    id uuid NOT NULL,
    managed_device_id uuid NOT NULL,
    star_setting_id varchar(200) NOT NULL,
    is_sticky boolean NOT NULL DEFAULT false,
    status varchar(30) NOT NULL DEFAULT 'Submitted',
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    requested_at timestamptz,
    acquired_at timestamptz,
    completed_at timestamptz,
    cancelled_at timestamptz,
    PRIMARY KEY (organization_id, id),
    FOREIGN KEY (organization_id, managed_device_id)
        REFERENCES managed_devices(organization_id, id) ON DELETE CASCADE
);

CREATE INDEX ix_star_configuration_operations_device_created
    ON star_configuration_operations(organization_id, managed_device_id, created_at DESC);
CREATE INDEX ix_star_configuration_operations_setting_id
    ON star_configuration_operations(star_setting_id);

ALTER TABLE star_configuration_operations ENABLE ROW LEVEL SECURITY;
ALTER TABLE star_configuration_operations FORCE ROW LEVEL SECURITY;
CREATE POLICY star_configuration_operations_tenant_access ON star_configuration_operations FOR ALL
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = star_configuration_operations.organization_id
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
                WHERE m.organization_id = star_configuration_operations.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active'
            )
        )
    );
GRANT SELECT, INSERT, UPDATE, DELETE ON star_configuration_operations TO starfleet_app;
