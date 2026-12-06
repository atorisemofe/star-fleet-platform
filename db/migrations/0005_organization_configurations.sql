-- Organization-owned Star Configuration catalog and reusable location assignments.
ALTER TABLE device_registration_sessions ADD COLUMN star_config_id varchar(200);

CREATE TABLE organization_configurations (
    organization_id uuid NOT NULL REFERENCES organizations(id),
    id uuid NOT NULL,
    name varchar(120) NOT NULL,
    file_name varchar(255) NOT NULL,
    star_config_id varchar(200) NOT NULL,
    created_by_issuer varchar(500) NOT NULL,
    created_by_subject varchar(300) NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (organization_id, id),
    CONSTRAINT uq_org_configuration_name UNIQUE (organization_id, name),
    CONSTRAINT uq_org_configuration_star_id UNIQUE (organization_id, star_config_id)
);

CREATE TABLE location_configurations (
    organization_id uuid NOT NULL,
    location_id uuid NOT NULL,
    configuration_id uuid NOT NULL,
    is_default boolean NOT NULL DEFAULT false,
    assigned_at timestamptz NOT NULL,
    PRIMARY KEY (organization_id, location_id, configuration_id),
    CONSTRAINT fk_location_configuration_location FOREIGN KEY (organization_id, location_id)
        REFERENCES locations(organization_id, id) ON DELETE CASCADE,
    CONSTRAINT fk_location_configuration_config FOREIGN KEY (organization_id, configuration_id)
        REFERENCES organization_configurations(organization_id, id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX uq_location_default_configuration
    ON location_configurations(organization_id, location_id) WHERE is_default;

ALTER TABLE organization_configurations ENABLE ROW LEVEL SECURITY;
ALTER TABLE organization_configurations FORCE ROW LEVEL SECURITY;
CREATE POLICY organization_configurations_tenant_policy ON organization_configurations
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = organization_configurations.organization_id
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
                WHERE m.organization_id = organization_configurations.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active' AND m.role IN ('OrgOwner', 'OrgAdmin', 'OrgOperator')
            )
        )
    );
GRANT SELECT, INSERT, UPDATE, DELETE ON organization_configurations TO starfleet_app;

ALTER TABLE location_configurations ENABLE ROW LEVEL SECURITY;
ALTER TABLE location_configurations FORCE ROW LEVEL SECURITY;
CREATE POLICY location_configurations_tenant_policy ON location_configurations
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = location_configurations.organization_id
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
                WHERE m.organization_id = location_configurations.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active' AND m.role IN ('OrgOwner', 'OrgAdmin', 'OrgOperator')
            )
        )
    );
GRANT SELECT, INSERT, UPDATE, DELETE ON location_configurations TO starfleet_app;
