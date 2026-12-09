CREATE TABLE device_status_cache (
    organization_id uuid NOT NULL,
    managed_device_id uuid NOT NULL,
    status_json jsonb,
    provider_updated_at timestamptz,
    last_successful_check_at timestamptz,
    last_attempted_check_at timestamptz NOT NULL DEFAULT now(),
    last_error_category varchar(40),
    PRIMARY KEY (organization_id, managed_device_id),
    FOREIGN KEY (organization_id, managed_device_id)
        REFERENCES managed_devices(organization_id, id) ON DELETE CASCADE
);

ALTER TABLE device_status_cache ENABLE ROW LEVEL SECURITY;
ALTER TABLE device_status_cache FORCE ROW LEVEL SECURITY;
CREATE POLICY device_status_cache_tenant_read ON device_status_cache FOR SELECT
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = device_status_cache.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active'
            )
        )
    );
CREATE POLICY device_status_cache_platform_write ON device_status_cache FOR ALL
    USING (current_setting('app.is_platform_admin', true) = 'true')
    WITH CHECK (current_setting('app.is_platform_admin', true) = 'true');
GRANT SELECT, INSERT, UPDATE, DELETE ON device_status_cache TO starfleet_app;
