-- ====================================================================================================
-- Nettiller Schema - Configuration Archive
-- Purpose:        Keeps the versions of redacted device configurations, so that several workers share one archive.
--                 There is one history per device key and configuration source, and its versions are ordered by
--                 version_id, which is the order in which they were added. A version is added only when its hash or
--                 text differs from that of the latest version of its history. The table is append-only: versions are
--                 inserted and purged, never updated (docs/dev/sql.md). The functions that return a version record the
--                 access in core; the device list returns no version and records none.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later (schema core, role
--                 goldbull_owner, core.get_actor(), core.sp_record_row_access_set(...), core.get_version(),
--                 core.schema_versions), and nettiller/00001-baseline.pgsql. Run it as a superuser, or as a role that
--                 is already a member of goldbull_owner.
-- Last Updated:   2026-12-24
-- ====================================================================================================


-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF current_setting('server_version_num')::INTEGER < 160000 THEN
		RAISE EXCEPTION 'The nettiller schema requires PostgreSQL 16 or later.'
			USING ERRCODE = 'feature_not_supported';
	END IF;

	IF to_regnamespace('core') IS NULL
		OR to_regrole('goldbull_owner') IS NULL
		OR to_regprocedure('core.get_actor()') IS NULL
		OR to_regprocedure('core.sp_record_row_access_set(text,text,jsonb[],interval)') IS NULL THEN
		RAISE EXCEPTION 'The configuration archive requires the core schema, its owner role, core.get_actor() and core.sp_record_row_access_set(...). Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The configuration archive requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The configuration archive requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
			USING ERRCODE = 'SV002';
	END IF;
END
$BODY$;


-- ====================================================================================================
-- Order Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF to_regprocedure('nettiller.get_version()') IS NULL THEN
		RAISE EXCEPTION 'Script nettiller/00002-config-archive.pgsql is out of order: the nettiller schema does not exist. Run nettiller/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF nettiller.get_version() NOT IN (1, 2) THEN
		RAISE EXCEPTION 'Script nettiller/00002-config-archive.pgsql is out of order: the nettiller schema is at version %.', nettiller.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;


COMMENT ON SCHEMA nettiller
	IS 'Database objects of NetTiller: the device session leases and the configuration archive.';


-- ====================================================================================================
-- Table	:nettiller.config_versions
-- Purpose	:One row for each version of a device configuration. Append-only (docs/dev/sql.md): no updated_* columns
-- 			 and no audit trigger. A row is removed only by fn_purge_config_versions.
-- 			 The configuration text is redacted by the caller before it arrives; the database does not redact.
-- Columns:
-- 		version_id		- Primary key; ascends in the order in which the versions of a history were added (BIGINT)
-- 		device_key		- Key of the device, compared ordinally (TEXT, 1 to 512 characters)
-- 		source			- Which configuration was read: Running or Startup (TEXT)
-- 		name			- Name of the device (TEXT, optional)
-- 		device_type		- Device type the configuration came from (TEXT)
-- 		config_text		- Redacted and normalized configuration text (TEXT)
-- 		sha256			- Hash of the normalized, unredacted text (TEXT)
-- 		is_keyed_hash	- Whether sha256 is a keyed hash (BOOLEAN)
-- 		captured_at		- When the configuration was captured (TIMESTAMPTZ)
-- 		actor			- Whom the capture was made for (TEXT, optional)
-- 		created_at		- Creation timestamp (TIMESTAMPTZ)
-- 		created_by		- Created by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_config_versions						- Primary key on version_id
-- 		chk_config_versions_device_key			- device_key has 1 to 512 characters
-- 		chk_config_versions_source				- source is Running or Startup
-- 		chk_config_versions_created_by_length	- Limits created_by to 255 characters
-- Indexes:
-- 		idx_config_versions_history				- (device_key, source, version_id), the lookups of one history
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS nettiller.config_versions (
	version_id		BIGINT		GENERATED ALWAYS AS IDENTITY,				-- Version id
	device_key		TEXT		COLLATE "C" NOT NULL,						-- Device key
	source			TEXT		NOT NULL,									-- Running or Startup
	name			TEXT,													-- Device name
	device_type		TEXT		NOT NULL,									-- Device type
	config_text		TEXT		NOT NULL,									-- Redacted configuration
	sha256			TEXT		NOT NULL,									-- Hash of the unredacted text
	is_keyed_hash	BOOLEAN		NOT NULL,									-- Keyed hash
	captured_at		TIMESTAMPTZ	NOT NULL,									-- Capture time
	actor			TEXT,													-- Actor of the capture
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- Creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),			-- Created by (audit actor)

	CONSTRAINT pk_config_versions					PRIMARY KEY (version_id),
	CONSTRAINT chk_config_versions_device_key		CHECK (char_length(device_key) BETWEEN 1 AND 512),
	CONSTRAINT chk_config_versions_source			CHECK (source IN ('Running', 'Startup')),
	CONSTRAINT chk_config_versions_created_by_length	CHECK (char_length(created_by) <= 255)
);
ALTER TABLE nettiller.config_versions OWNER TO goldbull_owner;

COMMENT ON TABLE nettiller.config_versions
	IS 'Versions of redacted device configurations. Append-only: rows are inserted and purged, never updated.';
COMMENT ON COLUMN nettiller.config_versions.version_id IS 'Version id; ascends in the order in which the versions of a history were added.';
COMMENT ON COLUMN nettiller.config_versions.device_key IS 'Key of the device, compared ordinally.';
COMMENT ON COLUMN nettiller.config_versions.source IS 'Which configuration was read: Running or Startup.';
COMMENT ON COLUMN nettiller.config_versions.name IS 'Name of the device.';
COMMENT ON COLUMN nettiller.config_versions.device_type IS 'Device type the configuration came from.';
COMMENT ON COLUMN nettiller.config_versions.config_text IS 'Redacted and normalized configuration text.';
COMMENT ON COLUMN nettiller.config_versions.sha256 IS 'Hash of the normalized, unredacted text.';
COMMENT ON COLUMN nettiller.config_versions.is_keyed_hash IS 'Whether sha256 is a keyed hash.';
COMMENT ON COLUMN nettiller.config_versions.captured_at IS 'When the configuration was captured.';
COMMENT ON COLUMN nettiller.config_versions.actor IS 'Whom the capture was made for, as the caller names them.';
COMMENT ON COLUMN nettiller.config_versions.created_at IS 'Creation timestamp.';
COMMENT ON COLUMN nettiller.config_versions.created_by IS 'Audit actor that created the row.';

-- ====================================================================================================
-- Index	:idx_config_versions_history
-- Purpose	:The versions of one history, newest last, and the distinct device keys.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_config_versions_history
	ON nettiller.config_versions (device_key, source, version_id);
COMMENT ON INDEX nettiller.idx_config_versions_history
	IS 'The versions of one history, newest last, and the distinct device keys.';


-- ====================================================================================================
-- Function	:nettiller.fn_add_config_version
-- Purpose	:Adds a version as the newest one of its history, unless its hash and text equal those of the latest one.
-- 			 The advisory lock on the device key makes callers of one device run one after the other, so that the same
-- 			 content added by several workers at once is stored once.
-- Parameters:
-- 		p_device_key	- Device key, 1 to 512 characters
-- 		p_source		- Running or Startup
-- 		p_name			- Device name, or NULL
-- 		p_device_type	- Device type
-- 		p_config_text	- Redacted and normalized configuration text
-- 		p_sha256		- Hash of the normalized, unredacted text
-- 		p_is_keyed_hash	- Whether p_sha256 is a keyed hash
-- 		p_captured_at	- When the configuration was captured
-- 		p_actor			- Whom the capture was made for, or NULL
-- Returns	:One row: status (added or unchanged) and version_id, the id of the version that holds the content.
-- Errors	:22023 for an argument that is missing or out of range; 25000 when the transaction is not READ COMMITTED,
-- 			 because a snapshot taken before the lock was granted would miss the versions added meanwhile. No message
-- 			 quotes a value.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_add_config_version(
	p_device_key	TEXT,
	p_source		TEXT,
	p_name			TEXT,
	p_device_type	TEXT,
	p_config_text	TEXT,
	p_sha256		TEXT,
	p_is_keyed_hash	BOOLEAN,
	p_captured_at	TIMESTAMPTZ,
	p_actor			TEXT
)
RETURNS TABLE (
	status		TEXT,
	version_id	BIGINT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
DECLARE
	v_latest	RECORD;
	v_id		BIGINT;
BEGIN
	IF p_device_key IS NULL OR char_length(p_device_key) NOT BETWEEN 1 AND 512 THEN
		RAISE EXCEPTION 'p_device_key must have 1 to 512 characters.' USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF p_source IS NULL OR p_source NOT IN ('Running', 'Startup') THEN
		RAISE EXCEPTION 'p_source must be Running or Startup.' USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF p_device_type IS NULL OR p_config_text IS NULL OR p_sha256 IS NULL OR p_is_keyed_hash IS NULL OR p_captured_at IS NULL THEN
		RAISE EXCEPTION 'p_device_type, p_config_text, p_sha256, p_is_keyed_hash and p_captured_at are required.' USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF current_setting('transaction_isolation') <> 'read committed' THEN
		RAISE EXCEPTION 'nettiller.fn_add_config_version requires READ COMMITTED.' USING ERRCODE = 'invalid_transaction_state';
	END IF;

	-- Row-lock order (docs/dev/sql.md): the archive routines lock their one device key first. The seed keeps the lock apart
	-- from that of the lease routines, so an add and a lease claim of one device do not wait for each other.
	PERFORM pg_advisory_xact_lock(hashtextextended(p_device_key, 1));

	SELECT c.version_id, c.sha256, c.config_text
	INTO v_latest
	FROM nettiller.config_versions AS c
	WHERE c.device_key = p_device_key AND c.source = p_source
	ORDER BY c.version_id DESC
	LIMIT 1;

	IF FOUND AND v_latest.sha256 = p_sha256 AND v_latest.config_text = p_config_text THEN
		RETURN QUERY SELECT 'unchanged'::TEXT, v_latest.version_id;
		RETURN;
	END IF;

	INSERT INTO nettiller.config_versions AS c (device_key, source, name, device_type, config_text, sha256, is_keyed_hash, captured_at, actor)
	VALUES (p_device_key, p_source, p_name, p_device_type, p_config_text, p_sha256, p_is_keyed_hash, p_captured_at, p_actor)
	RETURNING c.version_id INTO v_id;

	RETURN QUERY SELECT 'added'::TEXT, v_id;
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_add_config_version(TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, BOOLEAN, TIMESTAMPTZ, TEXT)
	IS 'Adds a configuration version unless its hash and text equal those of the latest version of its history.';


-- ====================================================================================================
-- Function	:nettiller.fn_list_config_versions
-- Purpose	:The newest versions of one history, the last added first. Records the access of each version returned.
-- Parameters:
-- 		p_device_key	- Device key
-- 		p_source		- Running or Startup
-- 		p_max			- Largest number of versions to return, at least 1
-- Returns	:One row for each version; none when the history is empty.
-- Errors	:22023 when p_max is less than 1.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_list_config_versions(
	p_device_key	TEXT,
	p_source		TEXT,
	p_max			INTEGER
)
RETURNS TABLE (
	version_id		BIGINT,
	device_key		TEXT,
	source			TEXT,
	name			TEXT,
	device_type		TEXT,
	config_text		TEXT,
	sha256			TEXT,
	is_keyed_hash	BOOLEAN,
	captured_at		TIMESTAMPTZ,
	actor			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
DECLARE
	v_ids			BIGINT[];
	v_primary_keys	JSONB[];
BEGIN
	IF p_max IS NULL OR p_max < 1 THEN
		RAISE EXCEPTION 'p_max must be at least 1.' USING ERRCODE = 'invalid_parameter_value';
	END IF;

	SELECT array_agg(k.version_id), array_agg(jsonb_build_object('version_id', k.version_id))
	INTO v_ids, v_primary_keys
	FROM (
		SELECT c.version_id
		FROM nettiller.config_versions AS c
		WHERE c.device_key = p_device_key AND c.source = p_source
		ORDER BY c.version_id DESC
		LIMIT p_max
	) AS k;

	IF v_ids IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('nettiller', 'config_versions', v_primary_keys);

	RETURN QUERY
	SELECT c.version_id, c.device_key, c.source, c.name, c.device_type, c.config_text, c.sha256, c.is_keyed_hash, c.captured_at, c.actor
	FROM nettiller.config_versions AS c
	WHERE c.version_id = ANY (v_ids)
	ORDER BY c.version_id DESC;
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_list_config_versions(TEXT, TEXT, INTEGER)
	IS 'The newest versions of one configuration history, the last added first; records their access.';


-- ====================================================================================================
-- Function	:nettiller.fn_get_latest_config_version
-- Purpose	:The newest version of one history. Records its access.
-- Parameters:
-- 		p_device_key	- Device key
-- 		p_source		- Running or Startup
-- Returns	:One row, or none when the history is empty.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_get_latest_config_version(
	p_device_key	TEXT,
	p_source		TEXT
)
RETURNS TABLE (
	version_id		BIGINT,
	device_key		TEXT,
	source			TEXT,
	name			TEXT,
	device_type		TEXT,
	config_text		TEXT,
	sha256			TEXT,
	is_keyed_hash	BOOLEAN,
	captured_at		TIMESTAMPTZ,
	actor			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
BEGIN
	RETURN QUERY SELECT * FROM nettiller.fn_list_config_versions(p_device_key, p_source, 1);
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_get_latest_config_version(TEXT, TEXT)
	IS 'The newest version of one configuration history; records its access.';


-- ====================================================================================================
-- Function	:nettiller.fn_get_config_version
-- Purpose	:One version by its id. Records its access.
-- Parameters:
-- 		p_version_id	- Version id
-- Returns	:One row, or none when no version has the id.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_get_config_version(
	p_version_id	BIGINT
)
RETURNS TABLE (
	version_id		BIGINT,
	device_key		TEXT,
	source			TEXT,
	name			TEXT,
	device_type		TEXT,
	config_text		TEXT,
	sha256			TEXT,
	is_keyed_hash	BOOLEAN,
	captured_at		TIMESTAMPTZ,
	actor			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
BEGIN
	IF NOT EXISTS (SELECT 1 FROM nettiller.config_versions AS c WHERE c.version_id = p_version_id) THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('nettiller', 'config_versions', ARRAY[jsonb_build_object('version_id', p_version_id)]);

	RETURN QUERY
	SELECT c.version_id, c.device_key, c.source, c.name, c.device_type, c.config_text, c.sha256, c.is_keyed_hash, c.captured_at, c.actor
	FROM nettiller.config_versions AS c
	WHERE c.version_id = p_version_id;
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_get_config_version(BIGINT)
	IS 'One configuration version by its id; records its access.';


-- ====================================================================================================
-- Function	:nettiller.fn_list_config_devices
-- Purpose	:The device keys that have a version of any source, in ordinal order. Returns no version, so it records no
-- 			 access: an entry per device on every call would grow the audit table without bound.
-- Returns	:One row for each device key.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_list_config_devices()
RETURNS TABLE (
	device_key	TEXT
)
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
	SELECT DISTINCT c.device_key FROM nettiller.config_versions AS c ORDER BY c.device_key;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_list_config_devices()
	IS 'The device keys that have an archived configuration, in ordinal order.';


-- ====================================================================================================
-- Function	:nettiller.fn_purge_config_versions
-- Purpose	:Limits the history of one device: keeps the newest p_max_versions versions of each of its sources and
-- 			 removes the older ones.
-- Parameters:
-- 		p_device_key	- Device key
-- 		p_max_versions	- Versions to keep in each history; 0 keeps all
-- Returns	:The number of versions removed (INTEGER).
-- Errors	:22023 when p_max_versions is missing or negative.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_purge_config_versions(
	p_device_key	TEXT,
	p_max_versions	INTEGER
)
RETURNS INTEGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
DECLARE
	v_count	INTEGER;
BEGIN
	IF p_max_versions IS NULL OR p_max_versions < 0 THEN
		RAISE EXCEPTION 'p_max_versions must be 0 or more.' USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF p_max_versions = 0 THEN
		RETURN 0;
	END IF;

	PERFORM pg_advisory_xact_lock(hashtextextended(p_device_key, 1));

	DELETE FROM nettiller.config_versions AS d
	WHERE d.version_id IN (
		SELECT r.version_id
		FROM (
			SELECT c.version_id, row_number() OVER (PARTITION BY c.source ORDER BY c.version_id DESC) AS position
			FROM nettiller.config_versions AS c
			WHERE c.device_key = p_device_key
		) AS r
		WHERE r.position > p_max_versions);

	GET DIAGNOSTICS v_count = ROW_COUNT;
	RETURN v_count;
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_purge_config_versions(TEXT, INTEGER)
	IS 'Removes all but the newest versions of each configuration history of a device and returns how many.';


-- ====================================================================================================
-- Ownership and privileges	:the nettiller routines
-- Purpose	:Gives every routine of the nettiller schema to goldbull_owner and revokes EXECUTE from PUBLIC on each
-- 			 SECURITY DEFINER routine. It grants it to nobody: the deployer grants EXECUTE to the application role (see
-- 			 the database setup guide). The routine list comes from pg_proc, and re-running the script is harmless.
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
			pg_catalog.pg_proc p
			JOIN
			pg_catalog.pg_namespace n ON n.oid = p.pronamespace
		WHERE
			n.nspname = 'nettiller'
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
VALUES ('nettiller', 2, '00002-config-archive.pgsql')
ON CONFLICT DO NOTHING;
