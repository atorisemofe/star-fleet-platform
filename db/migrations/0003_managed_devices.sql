-- Customer-visible device mappings. Star IDs are unique across all customer organizations.
CREATE TABLE managed_devices (
    organization_id uuid NOT NULL REFERENCES organizations(id),
    id uuid NOT NULL,
    star_device_id varchar(200) NOT NULL UNIQUE,
    serial_number varchar(200),
    device_name varchar(200),
    product_type varchar(100),
    product_name varchar(200),
    location_id uuid,
    assigned_by_issuer varchar(500) NOT NULL,
    assigned_by_subject varchar(300) NOT NULL,
    assigned_at timestamptz NOT NULL,
    PRIMARY KEY (organization_id, id),
    CONSTRAINT fk_managed_device_location FOREIGN KEY (organization_id, location_id)
        REFERENCES locations(organization_id, id)
);
CREATE INDEX ix_managed_devices_organization ON managed_devices(organization_id, assigned_at);

ALTER TABLE managed_devices ENABLE ROW LEVEL SECURITY;
ALTER TABLE managed_devices FORCE ROW LEVEL SECURITY;
CREATE POLICY managed_devices_tenant_policy ON managed_devices
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = managed_devices.organization_id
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
                WHERE m.organization_id = managed_devices.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active'
            )
        )
    );

GRANT SELECT, INSERT, UPDATE, DELETE ON managed_devices TO starfleet_app;
