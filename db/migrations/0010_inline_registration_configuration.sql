-- Record only the registration mode so the worker cannot start an inline request
-- without its one-time SCF. The SCF and its credentials are never stored.
ALTER TABLE device_registration_sessions
    ADD COLUMN uses_inline_configuration boolean NOT NULL DEFAULT false;
