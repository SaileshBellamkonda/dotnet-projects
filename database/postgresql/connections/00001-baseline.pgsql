-- ====================================================================================================
-- Connections Schema - OAuth2 Token Store
-- Purpose:        Keeps the tokens of OAuth2 clients that several worker processes share, so that one worker at a time
--                 refreshes them and a replaced refresh token is kept. A token is stored only as the encrypted payload that
--                 the application builds; the encryption key is never in the database.
--                 The workers take a transaction-level advisory lock for a token in the application, not here.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later (schema core, role
--                 goldbull_owner, core.get_actor(), core.update_audit_columns(), core.sp_record_row_access_set,
--                 core.get_version(), core.schema_versions). Run it as a superuser, or as a role that is already a member
--                 of goldbull_owner and may create schemas in the database.
-- Last Updated:   2026-12-25
-- ====================================================================================================


-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF current_setting('server_version_num')::INTEGER < 160000 THEN
		RAISE EXCEPTION 'The connections schema requires PostgreSQL 16 or later.'
			USING ERRCODE = 'feature_not_supported';
	END IF;

	IF to_regnamespace('core') IS NULL
		OR to_regrole('goldbull_owner') IS NULL
		OR to_regprocedure('core.get_actor()') IS NULL
		OR to_regprocedure('core.update_audit_columns()') IS NULL
		OR to_regprocedure('core.sp_record_row_access_set(text,text,jsonb[],interval)') IS NULL THEN
		RAISE EXCEPTION 'The connections schema requires the core schema, its owner role and its audit routines. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The connections schema requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The connections schema requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
			USING ERRCODE = 'SV002';
	END IF;
END
$BODY$;


-- ====================================================================================================
-- Order Verification
-- ====================================================================================================
-- A newer schema is refused, because this script would replace its routines with older ones
DO $BODY$
BEGIN
	IF to_regprocedure('connections.get_version()') IS NOT NULL THEN
		IF connections.get_version() NOT IN (0, 1) THEN
			RAISE EXCEPTION 'Script connections/00001-baseline.pgsql is out of order: the connections schema is at version %.', connections.get_version()
				USING ERRCODE = 'SV001';
		END IF;
	END IF;
END
$BODY$;


-- ====================================================================================================
-- Schema	:connections
-- Purpose	:Namespace of the database objects of the connection libraries.
-- ====================================================================================================
CREATE SCHEMA IF NOT EXISTS connections AUTHORIZATION goldbull_owner;
-- IF NOT EXISTS leaves the owner of an existing schema as it is.
ALTER SCHEMA connections OWNER TO goldbull_owner;
COMMENT ON SCHEMA connections
	IS 'Database objects of the connection libraries: the shared OAuth2 token store.';


-- ====================================================================================================
-- Function	:connections.get_version
-- Purpose	:The version of the connections schema: the highest script number recorded for it in core.schema_versions.
-- Usage	:Checked by the order guard of each connections script and by the store at host start. SECURITY DEFINER, so
-- 			 that a caller needs no right on core.
-- Returns	:The version (INTEGER), 0 when no script is recorded.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION connections.get_version()
RETURNS INTEGER
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = connections, pg_temp
AS $BODY$
	SELECT COALESCE(max(sv.version), 0) FROM core.schema_versions AS sv WHERE sv.schema_name = 'connections';
$BODY$;

COMMENT ON FUNCTION connections.get_version()
	IS 'The highest connections script number recorded in core.schema_versions, 0 when none is.';


-- ====================================================================================================
-- Table	:connections.oauth2_tokens
-- Purpose	:The tokens of one OAuth2 client in one namespace. Written once for each refresh of a token, so not hot-path:
-- 			 full audit conformance.
-- Columns:
-- 		namespace	- Keeps the hosts and environments that share the database apart (TEXT, 1 to 128 characters)
-- 		token_key	- The key of the client, built by the application (TEXT, 1 to 1024 characters)
-- 		payload		- The encrypted tokens: a format byte, a 12 byte nonce, the AES-256-GCM ciphertext and its 16 byte
-- 					  tag, with namespace and token_key as associated data (BYTEA, 29 bytes to 1 MB)
-- 		created_at	- Creation timestamp (TIMESTAMPTZ)
-- 		created_by	- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at	- Last update timestamp (TIMESTAMPTZ)
-- 		updated_by	- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_oauth2_tokens					- Primary key on (namespace, token_key)
-- 		chk_oauth2_tokens_namespace			- namespace has 1 to 128 characters
-- 		chk_oauth2_tokens_token_key			- token_key has 1 to 1024 characters
-- 		chk_oauth2_tokens_payload			- payload has 29 bytes to 1 MB
-- 		chk_oauth2_tokens_created_by_length	- Limits created_by to 255 characters
-- 		chk_oauth2_tokens_updated_by_length	- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS connections.oauth2_tokens (
	namespace	TEXT		NOT NULL,								-- Store namespace
	token_key	TEXT		NOT NULL,								-- Client key
	payload		BYTEA		NOT NULL,								-- Encrypted tokens
	created_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Creation timestamp
	created_by	TEXT		NOT NULL DEFAULT core.get_actor(),		-- Created by (audit actor)
	updated_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Last update timestamp
	updated_by	TEXT		NOT NULL DEFAULT core.get_actor(),		-- Last updated by (audit actor)

	CONSTRAINT pk_oauth2_tokens						PRIMARY KEY (namespace, token_key),
	CONSTRAINT chk_oauth2_tokens_namespace			CHECK (char_length(namespace) BETWEEN 1 AND 128),
	CONSTRAINT chk_oauth2_tokens_token_key			CHECK (char_length(token_key) BETWEEN 1 AND 1024),
	CONSTRAINT chk_oauth2_tokens_payload			CHECK (octet_length(payload) BETWEEN 29 AND 1048576),
	CONSTRAINT chk_oauth2_tokens_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_oauth2_tokens_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE connections.oauth2_tokens OWNER TO goldbull_owner;
COMMENT ON TABLE connections.oauth2_tokens
	IS 'Encrypted OAuth2 tokens shared by worker processes, one row for each client of a namespace. Not hot-path.';
COMMENT ON COLUMN connections.oauth2_tokens.namespace
	IS 'Keeps the hosts and environments that share the database apart.';
COMMENT ON COLUMN connections.oauth2_tokens.token_key
	IS 'Key of the client: the name of the handler section or connection and a hash of the client settings.';
COMMENT ON COLUMN connections.oauth2_tokens.payload
	IS 'Secret, encrypted by the application: format byte, 12 byte nonce, AES-256-GCM ciphertext, 16 byte tag.';
COMMENT ON COLUMN connections.oauth2_tokens.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN connections.oauth2_tokens.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN connections.oauth2_tokens.updated_at
	IS 'Last update timestamp.';
COMMENT ON COLUMN connections.oauth2_tokens.updated_by
	IS 'Audit actor that last updated this row.';
COMMENT ON CONSTRAINT pk_oauth2_tokens ON connections.oauth2_tokens
	IS 'Primary key on (namespace, token_key); its prefix serves the listing of a namespace.';
COMMENT ON CONSTRAINT chk_oauth2_tokens_namespace ON connections.oauth2_tokens
	IS 'Limits namespace to 1 to 128 characters.';
COMMENT ON CONSTRAINT chk_oauth2_tokens_token_key ON connections.oauth2_tokens
	IS 'Limits token_key to 1 to 1024 characters.';
COMMENT ON CONSTRAINT chk_oauth2_tokens_payload ON connections.oauth2_tokens
	IS 'Ensures payload holds at least a format byte, nonce and tag, and at most 1 MB.';
COMMENT ON CONSTRAINT chk_oauth2_tokens_created_by_length ON connections.oauth2_tokens
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_oauth2_tokens_updated_by_length ON connections.oauth2_tokens
	IS 'Limits updated_by to 255 characters.';


-- ====================================================================================================
-- Trigger	:tr_oauth2_tokens_audit_columns
-- Purpose	:Updates updated_at and updated_by before a row is updated.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_oauth2_tokens_audit_columns
	BEFORE UPDATE ON connections.oauth2_tokens
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_oauth2_tokens_audit_columns ON connections.oauth2_tokens
	IS 'Updates updated_at and updated_by before a row is updated.';


-- ====================================================================================================
-- Procedure	:connections.sp_record_token_access
-- Purpose		:Records that a token was read by sp_claim_token. Called at the end of the transaction that read it, so that
-- 				the access row is locked only until the commit and not while a token endpoint is asked.
-- Parameters:
-- 		p_namespace		- Store namespace
-- 		p_token_key		- Client key
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE connections.sp_record_token_access(
	p_namespace		TEXT,
	p_token_key		TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = connections, pg_temp
AS $BODY$
BEGIN
	IF EXISTS (SELECT 1 FROM connections.oauth2_tokens AS t WHERE t.namespace = p_namespace AND t.token_key = p_token_key) THEN
		CALL core.sp_record_row_access_set('connections', 'oauth2_tokens',
			ARRAY[jsonb_build_object('namespace', p_namespace, 'token_key', p_token_key)]);
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE connections.sp_record_token_access(TEXT, TEXT)
	IS 'Records the row access of a token that fn_claim_token returned.';


-- ====================================================================================================
-- Function	:connections.fn_claim_token
-- Purpose		:Reads a token inside an update. The caller holds the advisory lock of the token and calls
-- 				sp_record_token_access before it commits: this function records nothing.
-- Parameters:
-- 		p_namespace		- Store namespace
-- 		p_token_key		- Client key
-- Returns		:The encrypted payload (BYTEA), NULL when none is kept.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION connections.fn_claim_token(
	p_namespace		TEXT,
	p_token_key		TEXT
)
RETURNS BYTEA
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = connections, pg_temp
AS $BODY$
	SELECT t.payload FROM connections.oauth2_tokens AS t WHERE t.namespace = p_namespace AND t.token_key = p_token_key;
$BODY$;
COMMENT ON FUNCTION connections.fn_claim_token(TEXT, TEXT)
	IS 'Reads the encrypted tokens of a client for an update under its advisory lock. The caller records the access.';


-- ====================================================================================================
-- Function	:connections.fn_get_token
-- Purpose		:Reads a token and records the access. Realizes IOAuth2TokenStore.GetAsync.
-- Parameters:
-- 		p_namespace		- Store namespace
-- 		p_token_key		- Client key
-- Returns		:The encrypted payload (BYTEA), NULL when none is kept.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION connections.fn_get_token(
	p_namespace		TEXT,
	p_token_key		TEXT
)
RETURNS BYTEA
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = connections, pg_temp
AS $BODY$
DECLARE
	v_payload	BYTEA;
BEGIN
	v_payload := connections.fn_claim_token(p_namespace, p_token_key);

	IF v_payload IS NOT NULL THEN
		CALL connections.sp_record_token_access(p_namespace, p_token_key);
	END IF;

	RETURN v_payload;
END;
$BODY$;
COMMENT ON FUNCTION connections.fn_get_token(TEXT, TEXT)
	IS 'Realizes IOAuth2TokenStore.GetAsync: the encrypted tokens of a client, with the row access recorded.';


-- ====================================================================================================
-- Function	:connections.fn_list_tokens
-- Purpose		:Lists the tokens of a namespace and records the access, so that a store can check at host start that it
-- 				can decrypt each of them.
-- Parameters:
-- 		p_namespace		- Store namespace
-- Returns		:One row per token, ordered by key.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION connections.fn_list_tokens(
	p_namespace		TEXT
)
RETURNS TABLE (
	token_key	TEXT,
	payload		BYTEA
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = connections, pg_temp
AS $BODY$
DECLARE
	v_tokens		connections.oauth2_tokens[];
	v_primary_keys	JSONB[];
BEGIN
	-- One read: the rows recorded below are the rows returned, whatever is committed in between.
	v_tokens := ARRAY(
		SELECT t
		FROM connections.oauth2_tokens AS t
		WHERE t.namespace = p_namespace
	);

	IF cardinality(v_tokens) = 0 THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('namespace', k.namespace, 'token_key', k.token_key))
	INTO v_primary_keys
	FROM unnest(v_tokens) AS k;
	CALL core.sp_record_row_access_set('connections', 'oauth2_tokens', v_primary_keys);

	RETURN QUERY
	SELECT k.token_key, k.payload
	FROM unnest(v_tokens) AS k
	ORDER BY k.token_key;
END;
$BODY$;
COMMENT ON FUNCTION connections.fn_list_tokens(TEXT)
	IS 'The encrypted tokens of a namespace ordered by key, with the row access recorded.';


-- ====================================================================================================
-- Procedure	:connections.sp_save_token
-- Purpose		:Keeps the tokens of a client, replacing what is kept. Realizes IOAuth2TokenStore.UpdateAsync, under the
-- 				advisory lock of the token.
-- Parameters:
-- 		p_namespace		- Store namespace
-- 		p_token_key		- Client key
-- 		p_payload		- Encrypted tokens
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE connections.sp_save_token(
	p_namespace		TEXT,
	p_token_key		TEXT,
	p_payload		BYTEA
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = connections, pg_temp
AS $BODY$
BEGIN
	INSERT INTO connections.oauth2_tokens (namespace, token_key, payload)
	VALUES (p_namespace, p_token_key, p_payload)
	ON CONFLICT (namespace, token_key) DO UPDATE SET
		payload = EXCLUDED.payload;
END;
$BODY$;
COMMENT ON PROCEDURE connections.sp_save_token(TEXT, TEXT, BYTEA)
	IS 'Realizes IOAuth2TokenStore.UpdateAsync: inserts or replaces the encrypted tokens of a client.';


-- ====================================================================================================
-- Ownership and privileges	:the connections routines
-- Purpose	:Gives every routine of the connections schema to goldbull_owner and revokes EXECUTE from PUBLIC on each
-- 			 SECURITY DEFINER routine. It grants it to nobody: the deployer grants EXECUTE to the application role. The
-- 			 routine list comes from pg_proc, so a routine added above is covered, and re-running the script is harmless.
-- 			 The only dynamic text is the catalog's own routine signature, never caller input.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_routine	RECORD;
BEGIN
	FOR v_routine IN
		SELECT
			p.oid::REGPROCEDURE AS signature,
			p.prosecdef AS is_definer
		FROM
			pg_catalog.pg_proc AS p
		WHERE
			p.pronamespace = 'connections'::REGNAMESPACE
	LOOP
		EXECUTE format('ALTER ROUTINE %s OWNER TO goldbull_owner', v_routine.signature);

		IF v_routine.is_definer THEN
			EXECUTE format('REVOKE EXECUTE ON ROUTINE %s FROM PUBLIC', v_routine.signature);
		END IF;
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('connections', 1, '00001-baseline.pgsql')
ON CONFLICT DO NOTHING;
