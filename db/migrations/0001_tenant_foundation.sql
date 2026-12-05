-- Star Fleet initial schema. Apply as the database owner, never as the API role.
CREATE ROLE starfleet_app LOGIN PASSWORD 'dev-only-change-me';

CREATE TABLE application_users (
    id uuid PRIMARY KEY,
    issuer varchar(500) NOT NULL,
    subject varchar(300) NOT NULL,
    created_at timestamptz NOT NULL,
    CONSTRAINT uq_application_users_issuer_subject UNIQUE (issuer, subject)
);

CREATE TABLE organizations (
    id uuid PRIMARY KEY,
    name varchar(120) NOT NULL,
    created_at timestamptz NOT NULL
);

CREATE TABLE organization_members (
    organization_id uuid NOT NULL REFERENCES organizations(id),
    user_id uuid NOT NULL REFERENCES application_users(id),
    role varchar(20) NOT NULL CHECK (role IN ('OrgOwner', 'OrgAdmin', 'OrgOperator', 'OrgViewer')),
    status varchar(20) NOT NULL CHECK (status IN ('Invited', 'Active', 'Suspended')),
    joined_at timestamptz NOT NULL,
    PRIMARY KEY (organization_id, user_id)
);
CREATE INDEX ix_organization_members_user_status ON organization_members(user_id, status);

CREATE TABLE locations (
    organization_id uuid NOT NULL REFERENCES organizations(id),
    id uuid NOT NULL,
    name varchar(120) NOT NULL,
    time_zone varchar(100),
    created_at timestamptz NOT NULL,
    PRIMARY KEY (organization_id, id),
    CONSTRAINT uq_locations_organization_name UNIQUE (organization_id, name)
);

CREATE TABLE audit_events (
    id uuid PRIMARY KEY,
    organization_id uuid NOT NULL REFERENCES organizations(id),
    actor_user_id uuid NOT NULL REFERENCES application_users(id),
    action varchar(80) NOT NULL,
    target_type varchar(80) NOT NULL,
    target_id uuid,
    details_json jsonb,
    occurred_at timestamptz NOT NULL
);
CREATE INDEX ix_audit_events_organization_time ON audit_events(organization_id, occurred_at);

ALTER TABLE locations ENABLE ROW LEVEL SECURITY;
ALTER TABLE locations FORCE ROW LEVEL SECURITY;
CREATE POLICY locations_tenant_policy ON locations
    USING (
        organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
        AND EXISTS (
            SELECT 1 FROM organization_members m
            WHERE m.organization_id = locations.organization_id
              AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
              AND m.status = 'Active'
        )
    )
    WITH CHECK (
        organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
        AND EXISTS (
            SELECT 1 FROM organization_members m
            WHERE m.organization_id = locations.organization_id
              AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
              AND m.status = 'Active'
        )
    );

ALTER TABLE audit_events ENABLE ROW LEVEL SECURITY;
ALTER TABLE audit_events FORCE ROW LEVEL SECURITY;
CREATE POLICY audit_events_tenant_read ON audit_events FOR SELECT
    USING (
        organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
        AND EXISTS (
            SELECT 1 FROM organization_members m
            WHERE m.organization_id = audit_events.organization_id
              AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
              AND m.status = 'Active'
        )
    );
CREATE POLICY audit_events_tenant_insert ON audit_events FOR INSERT
    WITH CHECK (
        organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
        AND actor_user_id = nullif(current_setting('app.user_id', true), '')::uuid
        AND EXISTS (
            SELECT 1 FROM organization_members m
            WHERE m.organization_id = audit_events.organization_id
              AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
              AND m.status = 'Active'
        )
    );

GRANT CONNECT ON DATABASE starfleet TO starfleet_app;
GRANT USAGE ON SCHEMA public TO starfleet_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON application_users, organizations, organization_members, locations TO starfleet_app;
GRANT SELECT, INSERT ON audit_events TO starfleet_app;
