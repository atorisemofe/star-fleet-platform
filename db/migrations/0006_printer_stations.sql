CREATE TABLE printer_stations (
    organization_id uuid NOT NULL REFERENCES organizations(id) ON DELETE CASCADE,
    location_id uuid NOT NULL,
    id uuid NOT NULL DEFAULT gen_random_uuid(),
    name varchar(120) NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (organization_id, id),
    CONSTRAINT fk_printer_stations_location FOREIGN KEY (organization_id, location_id)
        REFERENCES locations(organization_id, id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_printer_stations_location_name ON printer_stations(organization_id, location_id, name);
CREATE UNIQUE INDEX ux_printer_stations_location_id ON printer_stations(organization_id, location_id, id);

ALTER TABLE organization_configurations ADD COLUMN station_id uuid;
ALTER TABLE organization_configurations DROP CONSTRAINT uq_org_configuration_name;
CREATE INDEX ix_org_configuration_name ON organization_configurations(organization_id, name);

-- Preserve the old single-location assignments as stations. If a configuration
-- was assigned to several locations, only its first location keeps that Star
-- configuration; the other locations receive an empty station and need an
-- explicit SCF upload to avoid sharing the provider file across sites.
WITH assignments AS (
    SELECT lc.organization_id, lc.location_id, lc.configuration_id, c.name,
           row_number() OVER (PARTITION BY lc.organization_id, lc.configuration_id ORDER BY lc.location_id) AS configuration_rank
    FROM location_configurations lc
    JOIN organization_configurations c
      ON c.organization_id = lc.organization_id AND c.id = lc.configuration_id
), inserted_stations AS (
    INSERT INTO printer_stations(organization_id, location_id, id, name)
    SELECT organization_id, location_id, gen_random_uuid(), name FROM assignments
    RETURNING organization_id, location_id, id, name
)
UPDATE organization_configurations c
SET station_id = s.id
FROM assignments a
JOIN inserted_stations s
  ON s.organization_id = a.organization_id AND s.location_id = a.location_id AND s.name = a.name
WHERE a.configuration_rank = 1
  AND c.organization_id = a.organization_id AND c.id = a.configuration_id;

DELETE FROM location_configurations;

ALTER TABLE organization_configurations ADD CONSTRAINT fk_organization_configurations_station
    FOREIGN KEY (organization_id, station_id) REFERENCES printer_stations(organization_id, id) ON DELETE RESTRICT;
CREATE UNIQUE INDEX ux_organization_configurations_station
    ON organization_configurations(organization_id, station_id) WHERE station_id IS NOT NULL;

ALTER TABLE managed_devices ADD COLUMN station_id uuid;
ALTER TABLE managed_devices ADD CONSTRAINT fk_managed_devices_station
    FOREIGN KEY (organization_id, station_id) REFERENCES printer_stations(organization_id, id) ON DELETE RESTRICT;
ALTER TABLE device_registration_sessions ADD COLUMN station_id uuid;
ALTER TABLE device_registration_sessions ADD CONSTRAINT fk_device_registration_sessions_station
    FOREIGN KEY (organization_id, station_id) REFERENCES printer_stations(organization_id, id) ON DELETE RESTRICT;

ALTER TABLE printer_stations ENABLE ROW LEVEL SECURITY;
ALTER TABLE printer_stations FORCE ROW LEVEL SECURITY;
CREATE POLICY printer_stations_tenant_policy ON printer_stations
    USING (
        current_setting('app.is_platform_admin', true) = 'true'
        OR (
            organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
            AND EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = printer_stations.organization_id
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
                WHERE m.organization_id = printer_stations.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active' AND m.role IN ('OrgOwner', 'OrgAdmin', 'OrgOperator')
            )
        )
    );
GRANT SELECT, INSERT, UPDATE, DELETE ON printer_stations TO starfleet_app;
