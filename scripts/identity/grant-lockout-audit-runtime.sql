-- Run with the Identity migration/owner connection, after AddLockoutAuditOutbox.
-- psql "$IDENTITY_MIGRATION_CONNECTION_STRING" -v runtime_role=existing_identity_runtime -f scripts/identity/grant-lockout-audit-runtime.sql
-- Adds only outbox rights; existing account/credential rights are managed by Identity deployment.
\set ON_ERROR_STOP on
BEGIN;
GRANT USAGE ON SCHEMA identity TO :"runtime_role";
GRANT SELECT, INSERT ON identity.lockout_audit_outbox TO :"runtime_role";
GRANT SELECT, INSERT, UPDATE ON identity.lockout_audit_deliveries TO :"runtime_role";
COMMIT;
-- No UPDATE/DELETE/TRUNCATE/DDL on immutable facts; no DELETE on delivery history.
-- Audit writer rights belong to the separate Audit runtime setup.
