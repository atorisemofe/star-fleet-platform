-- Platform-level SMCS OAuth connection. Secrets are AES-GCM encrypted by the API;
-- this table is deliberately not tenant-scoped and is never returned to customers.
CREATE TABLE star_smcs_connections (
    id integer PRIMARY KEY CHECK (id = 1),
    access_token_ciphertext text,
    refresh_token_ciphertext text,
    access_token_expires_at timestamptz,
    status varchar(30) NOT NULL DEFAULT 'NotConfigured'
        CHECK (status IN ('NotConfigured', 'AuthorizationPending', 'Connected', 'ReauthorizationRequired')),
    pending_state_hash varchar(64),
    pending_verifier_ciphertext text,
    pending_initiator_issuer varchar(500),
    pending_initiator_subject varchar(300),
    pending_expires_at timestamptz,
    connected_at timestamptz,
    last_successful_call_at timestamptz,
    updated_at timestamptz NOT NULL DEFAULT now(),
    CHECK ((pending_state_hash IS NULL) = (pending_verifier_ciphertext IS NULL))
);
INSERT INTO star_smcs_connections(id) VALUES (1);
REVOKE ALL ON star_smcs_connections FROM PUBLIC;
GRANT SELECT, INSERT, UPDATE, DELETE ON star_smcs_connections TO starfleet_app;
