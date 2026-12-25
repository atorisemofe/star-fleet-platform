CREATE TABLE monitoring_alerts (
    organization_id uuid NOT NULL,
    id uuid NOT NULL,
    managed_device_id uuid NOT NULL,
    condition_code varchar(60) NOT NULL,
    severity varchar(20) NOT NULL CHECK (severity IN ('Info', 'Warning', 'Critical', 'Maintenance')),
    state varchar(20) NOT NULL CHECK (state IN ('Open', 'Acknowledged', 'Resolved')),
    summary varchar(240) NOT NULL,
    first_observed_at timestamptz NOT NULL,
    last_observed_at timestamptz NOT NULL,
    occurrence_count integer NOT NULL DEFAULT 1 CHECK (occurrence_count > 0),
    acknowledged_at timestamptz,
    acknowledged_by_user_id uuid REFERENCES application_users(id) ON DELETE SET NULL,
    resolved_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (organization_id, id),
    FOREIGN KEY (organization_id, managed_device_id)
        REFERENCES managed_devices(organization_id, id) ON DELETE CASCADE,
    CHECK ((state = 'Resolved') = (resolved_at IS NOT NULL)),
    CHECK (state <> 'Acknowledged' OR (acknowledged_at IS NOT NULL AND acknowledged_by_user_id IS NOT NULL))
);

CREATE INDEX ix_monitoring_alerts_org_state_time
    ON monitoring_alerts(organization_id, state, first_observed_at DESC);
CREATE UNIQUE INDEX uq_monitoring_alerts_active_condition
    ON monitoring_alerts(organization_id, managed_device_id, condition_code)
    WHERE state <> 'Resolved';

ALTER TABLE monitoring_alerts ENABLE ROW LEVEL SECURITY;
ALTER TABLE monitoring_alerts FORCE ROW LEVEL SECURITY;
CREATE POLICY monitoring_alerts_tenant_read ON monitoring_alerts FOR SELECT
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = monitoring_alerts.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active'
            )
        )
    );
CREATE POLICY monitoring_alerts_platform_write ON monitoring_alerts FOR ALL
    USING (current_setting('app.is_platform_admin', true) = 'true')
    WITH CHECK (current_setting('app.is_platform_admin', true) = 'true');

GRANT SELECT, INSERT, UPDATE, DELETE ON monitoring_alerts TO starfleet_app;
