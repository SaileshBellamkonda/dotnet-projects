-- ====================================================================================================
-- Nettiller Schema - Device Session Leases
-- Purpose:        Keeps the leases of the management sessions of network devices, so that the session limit of a device
--                 holds across every worker that shares the database. Each routine takes a transaction-level advisory
--                 lock on its one device key, so claims on one key run one after the other and claims on different keys
--                 do not wait for each other. All times are the clock of the database (clock_timestamp()).
--                 Hot-path table, exempt from the audit trigger: nettiller.device_leases (docs/dev/sql.md).
-- Version:        3.0.0
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later (schema core, role
--                 goldbull_owner, core.get_actor(), core.get_version(), core.schema_versions). Run it as a superuser,
--                 or as a role that is already a member of goldbull_owner and may create schemas in the database.
-- Last Updated:   2026-12-18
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
		OR to_regprocedure('core.get_actor()') IS NULL THEN
		RAISE EXCEPTION 'The nettiller schema requires the core schema, its owner role and core.get_actor(). Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The nettiller schema requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The nettiller schema requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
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
	IF to_regprocedure('nettiller.get_version()') IS NOT NULL THEN
		IF nettiller.get_version() NOT IN (0, 1) THEN
			RAISE EXCEPTION 'Script nettiller/00001-baseline.pgsql is out of order: the nettiller schema is at version %.', nettiller.get_version()
				USING ERRCODE = 'SV001';
		END IF;
	END IF;
END
$BODY$;


-- ====================================================================================================
-- Schema	:nettiller
-- Purpose	:Namespace of the database objects of NetTiller.
-- ====================================================================================================
CREATE SCHEMA IF NOT EXISTS nettiller AUTHORIZATION goldbull_owner;
-- IF NOT EXISTS leaves the owner of an existing schema as it is.
ALTER SCHEMA nettiller OWNER TO goldbull_owner;
COMMENT ON SCHEMA nettiller
	IS 'Database objects of NetTiller: the device session leases.';


-- ====================================================================================================
-- Function	:nettiller.get_version
-- Purpose	:The version of the nettiller schema: the highest script number recorded for it in core.schema_versions.
-- Usage	:Checked by the order guard of each nettiller script and by a client that needs a version. SECURITY DEFINER, so
-- 			 that a caller needs no right on core.
-- Returns	:The version (INTEGER), 0 when no script is recorded.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.get_version()
RETURNS INTEGER
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
	SELECT COALESCE(max(sv.version), 0) FROM core.schema_versions AS sv WHERE sv.schema_name = 'nettiller';
$BODY$;

COMMENT ON FUNCTION nettiller.get_version()
	IS 'The highest nettiller script number recorded in core.schema_versions, 0 when none is.';


-- ====================================================================================================
-- Sequence	:nettiller.lease_fence_seq
-- Purpose	:Fencing tokens of the leases: one counter for every key, so a later grant always has a larger token.
-- ====================================================================================================
CREATE SEQUENCE IF NOT EXISTS nettiller.lease_fence_seq AS BIGINT;
ALTER SEQUENCE nettiller.lease_fence_seq OWNER TO goldbull_owner;
COMMENT ON SEQUENCE nettiller.lease_fence_seq
	IS 'Fencing tokens of the device leases.';


-- ====================================================================================================
-- Table	:nettiller.device_leases
-- Purpose	:One row for each lease that was granted and not yet released or removed. A row whose expires_at has passed
-- 			 holds nothing: the routines of its key and the purge remove it.
-- 			 Hot-path (docs/dev/sql.md): every held lease writes its row at each heartbeat, and the table holds no
-- 			 personal data and nothing a person reads. It has no audit trigger and records no row access; fn_renew_lease
-- 			 sets updated_at and updated_by itself.
-- Columns:
-- 		lease_key	- Canonical key of the device (TEXT, at most 512 characters)
-- 		fence_token	- Primary key and fencing token of the grant (BIGINT, from lease_fence_seq)
-- 		slots		- Sessions the grant holds (INTEGER, at least 1)
-- 		capacity	- Sessions the device may have in all while a grant of the key is live (INTEGER, at least 1)
-- 		ttl			- Time-to-live that each renewal adds from the time of the renewal (INTERVAL, positive)
-- 		expires_at	- When the grant lapses (TIMESTAMPTZ)
-- 		created_at	- Creation timestamp (TIMESTAMPTZ)
-- 		created_by	- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at	- Time of the last renewal, or of the grant (TIMESTAMPTZ)
-- 		updated_by	- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_device_leases						- Primary key on fence_token
-- 		chk_device_leases_lease_key				- lease_key has 1 to 512 characters
-- 		chk_device_leases_slots					- slots is at least 1 and at most capacity
-- 		chk_device_leases_ttl					- ttl is positive
-- 		chk_device_leases_created_by_length		- Limits created_by to 255 characters
-- 		chk_device_leases_updated_by_length		- Limits updated_by to 255 characters
-- Indexes:
-- 		idx_device_leases_lease_key				- (lease_key, expires_at), the lookups of one key
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS nettiller.device_leases (
	lease_key	TEXT		NOT NULL,													-- Device key
	fence_token	BIGINT		NOT NULL DEFAULT nextval('nettiller.lease_fence_seq'),		-- Fencing token
	slots		INTEGER		NOT NULL,													-- Sessions held
	capacity	INTEGER		NOT NULL,													-- Sessions allowed in all
	ttl			INTERVAL	NOT NULL,													-- Time-to-live
	expires_at	TIMESTAMPTZ	NOT NULL,													-- Lapse time
	created_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,							-- Creation timestamp
	created_by	TEXT		NOT NULL DEFAULT core.get_actor(),							-- Created by (audit actor)
	updated_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,							-- Last update timestamp
	updated_by	TEXT		NOT NULL DEFAULT core.get_actor(),							-- Last updated by (audit actor)

	CONSTRAINT pk_device_leases						PRIMARY KEY (fence_token),
	CONSTRAINT chk_device_leases_lease_key			CHECK (char_length(lease_key) BETWEEN 1 AND 512),
	CONSTRAINT chk_device_leases_slots				CHECK (slots >= 1 AND slots <= capacity),
	CONSTRAINT chk_device_leases_ttl				CHECK (ttl > INTERVAL '0'),
	CONSTRAINT chk_device_leases_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_device_leases_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE nettiller.device_leases OWNER TO goldbull_owner;
ALTER SEQUENCE nettiller.lease_fence_seq OWNED BY nettiller.device_leases.fence_token;

COMMENT ON TABLE nettiller.device_leases
	IS 'Leases of device management sessions. Hot-path: no audit trigger and no row-access records (docs/dev/sql.md).';
COMMENT ON COLUMN nettiller.device_leases.lease_key IS 'Canonical key of the device.';
COMMENT ON COLUMN nettiller.device_leases.fence_token IS 'Fencing token of the grant.';
COMMENT ON COLUMN nettiller.device_leases.slots IS 'Sessions the grant holds.';
COMMENT ON COLUMN nettiller.device_leases.capacity IS 'Sessions the device may have in all while a grant of the key is live.';
COMMENT ON COLUMN nettiller.device_leases.ttl IS 'Time-to-live that each renewal adds from the time of the renewal.';
COMMENT ON COLUMN nettiller.device_leases.expires_at IS 'When the grant lapses.';
COMMENT ON COLUMN nettiller.device_leases.created_at IS 'Creation timestamp.';
COMMENT ON COLUMN nettiller.device_leases.created_by IS 'Audit actor that created the row.';
COMMENT ON COLUMN nettiller.device_leases.updated_at IS 'Time of the last renewal, or of the grant.';
COMMENT ON COLUMN nettiller.device_leases.updated_by IS 'Audit actor of the last update.';

-- ====================================================================================================
-- Index	:idx_device_leases_lease_key
-- Purpose	:The leases of one key, which every claim counts.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_device_leases_lease_key
	ON nettiller.device_leases (lease_key, expires_at);
COMMENT ON INDEX nettiller.idx_device_leases_lease_key
	IS 'The leases of one key, which every claim counts.';


-- ====================================================================================================
-- Function	:nettiller.fn_try_acquire_lease
-- Purpose	:Asks for sessions of a device without waiting for them. The slots are granted together or not at all.
-- 			 While a lease of the key is live, the capacity of those leases is used and p_capacity is ignored; a claim
-- 			 that finds the key free fixes the capacity. A claim for more slots than the capacity asks for all of it.
-- Parameters:
-- 		p_key		- Canonical device key, 1 to 512 characters
-- 		p_slots		- Sessions wanted, at least 1
-- 		p_capacity	- Sessions the device may have in all, at least 1
-- 		p_ttl_ms	- Time-to-live in milliseconds, at least 1; capped at 922337203685477, the longest .NET TimeSpan
-- Returns	:One row: status (granted or busy), fence_token and slots when granted, retry_after_ms (the time to the
-- 			 earliest expiry of the key, at least 1) when busy.
-- Errors	:22023 for an argument out of range; 25000 when the transaction is not READ COMMITTED, because a snapshot
-- 			 taken before the lock was granted would miss the leases that were granted meanwhile.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_try_acquire_lease(
	p_key		TEXT,
	p_slots		INTEGER,
	p_capacity	INTEGER,
	p_ttl_ms	BIGINT
)
RETURNS TABLE (
	status			TEXT,
	fence_token		BIGINT,
	slots			INTEGER,
	retry_after_ms	BIGINT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
DECLARE
	v_now		TIMESTAMPTZ;
	v_capacity	INTEGER;
	v_used		BIGINT;
	v_earliest	TIMESTAMPTZ;
	v_wanted	INTEGER;
	v_ttl		INTERVAL;
	v_fence		BIGINT;
BEGIN
	IF p_key IS NULL OR char_length(p_key) NOT BETWEEN 1 AND 512 THEN
		RAISE EXCEPTION 'p_key must have 1 to 512 characters.' USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF p_slots IS NULL OR p_slots < 1 OR p_capacity IS NULL OR p_capacity < 1 OR p_ttl_ms IS NULL OR p_ttl_ms < 1 THEN
		RAISE EXCEPTION 'p_slots, p_capacity and p_ttl_ms must be at least 1.' USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF current_setting('transaction_isolation') <> 'read committed' THEN
		RAISE EXCEPTION 'nettiller.fn_try_acquire_lease requires READ COMMITTED.' USING ERRCODE = 'invalid_transaction_state';
	END IF;

	-- Row-lock order (docs/dev/sql.md): every lease routine locks its one key first and then touches rows of that key only,
	-- so no two of them can wait for each other. A claim locks a key, not rows, because the rows it counts may not exist yet.
	PERFORM pg_advisory_xact_lock(hashtextextended(p_key, 0));
	v_now := clock_timestamp();

	DELETE FROM nettiller.device_leases AS d WHERE d.lease_key = p_key AND d.expires_at <= v_now;

	SELECT max(d.capacity), COALESCE(sum(d.slots), 0), min(d.expires_at)
	INTO v_capacity, v_used, v_earliest
	FROM nettiller.device_leases AS d
	WHERE d.lease_key = p_key;

	v_capacity := COALESCE(v_capacity, p_capacity);
	v_wanted := LEAST(p_slots, v_capacity);

	IF v_capacity - v_used < v_wanted THEN
		RETURN QUERY SELECT 'busy'::TEXT, NULL::BIGINT, NULL::INTEGER,
			GREATEST(ceil(EXTRACT(EPOCH FROM v_earliest - v_now) * 1000)::BIGINT, 1);
		RETURN;
	END IF;

	v_ttl := LEAST(p_ttl_ms, 922337203685477) * INTERVAL '1 millisecond';

	INSERT INTO nettiller.device_leases AS d (lease_key, slots, capacity, ttl, expires_at, created_at, updated_at)
	VALUES (p_key, v_wanted, v_capacity, v_ttl, v_now + v_ttl, v_now, v_now)
	RETURNING d.fence_token INTO v_fence;

	RETURN QUERY SELECT 'granted'::TEXT, v_fence, v_wanted, NULL::BIGINT;
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_try_acquire_lease(TEXT, INTEGER, INTEGER, BIGINT)
	IS 'Grants sessions of a device when they fit within its capacity, else answers busy with the time to the earliest expiry.';


-- ====================================================================================================
-- Function	:nettiller.fn_renew_lease
-- Purpose	:Extends a live lease by its time-to-live, counted from now. A lapsed lease is removed.
-- Parameters:
-- 		p_key	- Device key of the lease
-- 		p_fence	- Fencing token of the lease
-- Returns	:TRUE when the lease was extended; FALSE when it lapsed, was released or is not of this key.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_renew_lease(
	p_key	TEXT,
	p_fence	BIGINT
)
RETURNS BOOLEAN
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
DECLARE
	v_now	TIMESTAMPTZ;
BEGIN
	PERFORM pg_advisory_xact_lock(hashtextextended(p_key, 0));
	v_now := clock_timestamp();

	UPDATE nettiller.device_leases AS d
	SET expires_at = v_now + d.ttl, updated_at = v_now, updated_by = core.get_actor()
	WHERE d.fence_token = p_fence AND d.lease_key = p_key AND d.expires_at > v_now;

	IF FOUND THEN
		RETURN TRUE;
	END IF;

	DELETE FROM nettiller.device_leases AS d WHERE d.fence_token = p_fence AND d.lease_key = p_key;

	RETURN FALSE;
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_renew_lease(TEXT, BIGINT)
	IS 'Extends a live device lease by its time-to-live; FALSE when the lease is gone.';


-- ====================================================================================================
-- Procedure	:nettiller.sp_release_lease
-- Purpose	:Gives the sessions of a lease back. Releasing a lease that is not held changes nothing.
-- Parameters:
-- 		p_key	- Device key of the lease
-- 		p_fence	- Fencing token of the lease
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE nettiller.sp_release_lease(
	p_key	TEXT,
	p_fence	BIGINT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
BEGIN
	PERFORM pg_advisory_xact_lock(hashtextextended(p_key, 0));

	DELETE FROM nettiller.device_leases AS d WHERE d.fence_token = p_fence AND d.lease_key = p_key;
END;
$BODY$;
COMMENT ON PROCEDURE nettiller.sp_release_lease(TEXT, BIGINT)
	IS 'Releases a device lease; a lease that is not held is ignored.';


-- ====================================================================================================
-- Function	:nettiller.fn_purge_expired_leases
-- Purpose	:Housekeeping: removes the lapsed rows of keys that are not claimed again. No routine depends on it. It takes
-- 			 no advisory lock and skips a row that another transaction holds, so it never waits.
-- Returns	:The number of rows removed (INTEGER).
-- ====================================================================================================
CREATE OR REPLACE FUNCTION nettiller.fn_purge_expired_leases()
RETURNS INTEGER
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = nettiller, pg_temp
AS $BODY$
DECLARE
	v_count	INTEGER;
BEGIN
	DELETE FROM nettiller.device_leases AS d
	WHERE d.fence_token IN (
		SELECT e.fence_token
		FROM nettiller.device_leases AS e
		WHERE e.expires_at <= clock_timestamp()
		FOR UPDATE SKIP LOCKED);

	GET DIAGNOSTICS v_count = ROW_COUNT;
	RETURN v_count;
END;
$BODY$;
COMMENT ON FUNCTION nettiller.fn_purge_expired_leases()
	IS 'Removes lapsed device leases and returns how many.';


-- ====================================================================================================
-- Ownership and privileges	:the nettiller routines
-- Purpose	:Gives every routine of the nettiller schema to goldbull_owner and revokes EXECUTE from PUBLIC on each SECURITY DEFINER routine. It grants it to nobody: the
-- 			 deployer grants EXECUTE to the application role (see the database setup guide). The routine list comes from
-- 			 pg_proc, so a routine added above is covered, and re-running the script is harmless.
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
VALUES ('nettiller', 1, '00001-baseline.pgsql')
ON CONFLICT DO NOTHING;
