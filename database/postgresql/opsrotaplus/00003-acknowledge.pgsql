-- ====================================================================================================
-- OpsRotaPlus Schema - Acknowledge Tokens
-- Purpose:        Hashed single use tokens of acknowledge links, and the indexes that find the alert of a dedup key
--                 that was resolved last and list alerts by the time they opened.
-- Version:        3.x
-- Dependencies:   opsrotaplus/00002-alerts.pgsql and core version 1 or later (database/postgresql/core).
--                 Run it as a superuser, or as a role that is already a member of goldbull_owner.
-- Last Updated:   2026-12-29
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
			USING ERRCODE = 'SV002';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Order Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF to_regprocedure('opsrotaplus.get_version()') IS NULL THEN
		RAISE EXCEPTION 'Script opsrotaplus/00003-acknowledge.pgsql is out of order: the opsrotaplus schema records no version. Run opsrotaplus/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF opsrotaplus.get_version() NOT IN (2, 3) THEN
		RAISE EXCEPTION 'Script opsrotaplus/00003-acknowledge.pgsql is out of order: the opsrotaplus schema is at version %.', opsrotaplus.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:opsrotaplus.ack_tokens
-- Purpose	:One row per acknowledge link sent: the SHA-256 of its token, never the token, scoped to one
--			 alert and one user.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.ack_tokens (
	token_hash			BYTEA			NOT NULL,
	alert_id			UUID			NOT NULL,
	user_id				UUID			NOT NULL,															-- Logical reference to core.users.id (NO FK - cross-schema)
	expires_at			TIMESTAMPTZ		NOT NULL,
	used_at				TIMESTAMPTZ		NULL,
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),
	updated_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by			TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_ack_tokens					PRIMARY KEY (token_hash),
	CONSTRAINT fk_ack_tokens_alert				FOREIGN KEY (alert_id) REFERENCES opsrotaplus.alerts (id) ON DELETE CASCADE,
	CONSTRAINT chk_ack_tokens_token_hash		CHECK (octet_length(token_hash) = 32),
	CONSTRAINT chk_ack_tokens_user_id			CHECK (user_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_ack_tokens_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_ack_tokens_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.ack_tokens OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.ack_tokens
	IS 'Single use tokens of acknowledge links, kept as hashes.';
COMMENT ON COLUMN opsrotaplus.ack_tokens.token_hash
	IS 'SHA-256 of the token; the token itself is stored nowhere.';
COMMENT ON COLUMN opsrotaplus.ack_tokens.user_id
	IS 'Who the link acknowledges as, a core.users.id without a foreign key.';
COMMENT ON COLUMN opsrotaplus.ack_tokens.used_at
	IS 'When the token was used, NULL while it was not.';

-- ====================================================================================================
-- Index	:idx_ack_tokens_alert
-- Purpose	:Supports the foreign key to alerts.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_ack_tokens_alert ON opsrotaplus.ack_tokens (alert_id);
COMMENT ON INDEX opsrotaplus.idx_ack_tokens_alert
	IS 'Supports the foreign key to alerts.';

-- ====================================================================================================
-- Trigger	:tr_ack_tokens_audit_columns
-- Purpose	:Updates the audit columns before a row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_ack_tokens_audit_columns
	BEFORE UPDATE ON opsrotaplus.ack_tokens
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_ack_tokens_audit_columns ON opsrotaplus.ack_tokens
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Index	:idx_alerts_dedup_key_resolved
-- Purpose	:Finds the alert of a dedup key that was resolved last.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_alerts_dedup_key_resolved ON opsrotaplus.alerts (dedup_key, resolved_at DESC, id DESC)
WHERE
	status = 'resolved';
COMMENT ON INDEX opsrotaplus.idx_alerts_dedup_key_resolved
	IS 'The resolved alerts of a dedup key, the latest first.';

-- ====================================================================================================
-- Index	:idx_alerts_opened
-- Purpose	:Lists alerts page by page, the newest first.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_alerts_opened ON opsrotaplus.alerts (created_at DESC, id DESC);
COMMENT ON INDEX opsrotaplus.idx_alerts_opened
	IS 'Alerts by the time they opened, the newest first.';

-- ====================================================================================================
-- History
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('opsrotaplus', 3, '00003-acknowledge.pgsql')
ON CONFLICT DO NOTHING;
