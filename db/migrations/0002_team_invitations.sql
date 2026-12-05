-- Apply as the database owner after 0001. The token is stored only as a SHA-256 digest.
ALTER TABLE application_users ADD COLUMN email varchar(320);
ALTER TABLE application_users ADD COLUMN email_verified boolean NOT NULL DEFAULT false;
ALTER TABLE application_users ADD COLUMN display_name varchar(200);
CREATE UNIQUE INDEX uq_organization_single_active_owner ON organization_members(organization_id)
    WHERE role = 'OrgOwner' AND status = 'Active';

CREATE TABLE organization_invitations (
    id uuid PRIMARY KEY,
    organization_id uuid NOT NULL REFERENCES organizations(id),
    email varchar(320) NOT NULL,
    role varchar(20) NOT NULL CHECK (role IN ('OrgAdmin', 'OrgOperator', 'OrgViewer')),
    token_hash char(64) NOT NULL UNIQUE,
    invited_by_user_id uuid NOT NULL REFERENCES application_users(id),
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    accepted_at timestamptz,
    revoked_at timestamptz
);
CREATE INDEX ix_org_invites_tenant_pending ON organization_invitations(organization_id, email)
    WHERE accepted_at IS NULL AND revoked_at IS NULL;

ALTER TABLE organization_invitations ENABLE ROW LEVEL SECURITY;
ALTER TABLE organization_invitations FORCE ROW LEVEL SECURITY;
CREATE POLICY organization_invites_tenant_policy ON organization_invitations
    USING (
        organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
        AND (
            token_hash = nullif(current_setting('app.invitation_token_hash', true), '')
            OR EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = organization_invitations.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active' AND m.role IN ('OrgOwner', 'OrgAdmin')
            )
        )
    )
    WITH CHECK (
        organization_id = nullif(current_setting('app.organization_id', true), '')::uuid
        AND (
            token_hash = nullif(current_setting('app.invitation_token_hash', true), '')
            OR EXISTS (
                SELECT 1 FROM organization_members m
                WHERE m.organization_id = organization_invitations.organization_id
                  AND m.user_id = nullif(current_setting('app.user_id', true), '')::uuid
                  AND m.status = 'Active' AND m.role IN ('OrgOwner', 'OrgAdmin')
            )
        )
    );

CREATE POLICY locations_platform_admin_read ON locations FOR SELECT
    USING (current_setting('app.is_platform_admin', true) = 'true');

GRANT SELECT, INSERT, UPDATE ON organization_invitations TO starfleet_app;
GRANT UPDATE ON application_users TO starfleet_app;
