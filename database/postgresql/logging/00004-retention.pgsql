-- ====================================================================================================
-- Logging Schema - Retention and Legal Holds
-- Purpose:        Adds legal holds, the history of partition removals and the routines that list monthly partitions.
--                 The routines do not detach or drop anything: PostgreSQL does not allow a concurrent detach in a
--                 routine, so the retention service issues it, as a member of goldbull_owner. A hold and that service
--                 take the advisory lock (1819240307, 2), so that a hold is never placed while a month is being removed.
-- Version:        3.x
-- Dependencies:   logging/00003 and the core scripts at core version 1 or later. Run it as a superuser, or as a member
--                 of goldbull_owner.
-- Last Updated:   2027-01-01
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The logging schema requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The logging schema requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
			USING ERRCODE = 'SV002';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Order Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF to_regprocedure('logging.get_version()') IS NULL THEN
		RAISE EXCEPTION 'Script logging/00004-retention.pgsql is out of order: run logging/00003-query-audit-truncate.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF logging.get_version() NOT IN (3, 4) THEN
		RAISE EXCEPTION 'Script logging/00004-retention.pgsql is out of order: the logging schema is at version %.', logging.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:logging.legal_holds
-- Purpose	:A hold forbids removing the months that its range overlaps, for all applications of those months, because
-- 			 rows cannot be deleted. A hold is released, never deleted: a trigger rejects every other change.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS logging.legal_holds (
	id				UUID			NOT NULL DEFAULT uuid_generate_v4(),
	application_id	UUID			NULL,
	range_from		TIMESTAMPTZ		NOT NULL,
	range_to		TIMESTAMPTZ		NOT NULL,
	reason			TEXT			NOT NULL,
	created_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT			NOT NULL,
	released_at		TIMESTAMPTZ		NULL,
	released_by		TEXT			NULL,
	release_reason	TEXT			NULL,
	created_by_login	TEXT		NOT NULL DEFAULT session_user,
	released_by_login	TEXT		NULL,

	CONSTRAINT pk_legal_holds					PRIMARY KEY (id),
	CONSTRAINT chk_legal_holds_application_id	CHECK (application_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_legal_holds_range			CHECK (range_from < range_to),
	CONSTRAINT chk_legal_holds_reason			CHECK (char_length(reason) BETWEEN 1 AND 1000),
	CONSTRAINT chk_legal_holds_created_by		CHECK (char_length(created_by) BETWEEN 1 AND 255),
	CONSTRAINT chk_legal_holds_released_by		CHECK (char_length(released_by) BETWEEN 1 AND 255),
	CONSTRAINT chk_legal_holds_release_reason	CHECK (char_length(release_reason) BETWEEN 1 AND 1000),
	CONSTRAINT chk_legal_holds_release			CHECK (num_nulls(released_at, released_by, release_reason, released_by_login) IN (0, 4))
);
ALTER TABLE logging.legal_holds OWNER TO goldbull_owner;

COMMENT ON TABLE logging.legal_holds
	IS 'Holds that forbid removing the months their range overlaps. Released, never deleted.';
COMMENT ON COLUMN logging.legal_holds.application_id
	IS 'The application the hold is for, NULL for all. Either way the whole month is kept.';
COMMENT ON COLUMN logging.legal_holds.range_to
	IS 'The end of the held range, exclusive.';
COMMENT ON COLUMN logging.legal_holds.created_by
	IS 'The caller who placed the hold, as the application names them; may be personal data.';
COMMENT ON COLUMN logging.legal_holds.created_by_login
	IS 'The database login that placed the hold, which no caller can choose.';
COMMENT ON COLUMN logging.legal_holds.released_by_login
	IS 'The database login that released the hold, set by the trigger.';

-- ====================================================================================================
-- Table	:logging.partition_history
-- Purpose	:What the retention service did with the monthly partitions. A DetachStarted entry without a later one of the
-- 			 same partition marks a removal that the next run finishes. Append-only.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS logging.partition_history (
	id				BIGINT			GENERATED ALWAYS AS IDENTITY,
	partition_name	TEXT			NOT NULL,
	range_from		TIMESTAMPTZ		NOT NULL,
	range_to		TIMESTAMPTZ		NOT NULL,
	action			TEXT			NOT NULL,
	created_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT			NOT NULL,

	CONSTRAINT pk_partition_history					PRIMARY KEY (id),
	CONSTRAINT chk_partition_history_partition_name	CHECK (partition_name ~ '^logs_[0-9]{4}_(0[1-9]|1[0-2])$'),
	CONSTRAINT chk_partition_history_action			CHECK (action IN ('DetachStarted', 'DetachAbandoned', 'Dropped', 'Reattached')),
	CONSTRAINT chk_partition_history_created_by		CHECK (char_length(created_by) BETWEEN 1 AND 255)
);
ALTER TABLE logging.partition_history OWNER TO goldbull_owner;

COMMENT ON TABLE logging.partition_history
	IS 'Detaches, drops and reattaches of monthly partitions by retention. Append-only.';
COMMENT ON COLUMN logging.partition_history.created_by
	IS 'The retention service or login that did it.';

-- ====================================================================================================
-- Index	:idx_logging_partition_history_partition_name
-- Purpose	:The latest step of a partition.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_partition_history_partition_name ON logging.partition_history (partition_name, id DESC);
COMMENT ON INDEX logging.idx_logging_partition_history_partition_name
	IS 'The latest step of a partition.';

-- ====================================================================================================
-- Function	:reject_retention_modification
-- Purpose	:Rejects statements that change the history, or a hold other than by its release, whichever role runs them.
-- 			 It does not protect against the owner of a table or a superuser, who can disable or drop the triggers or the
-- 			 table.
-- Usage	:Trigger function of the triggers below. SECURITY INVOKER.
-- Errors:
-- 		42501 (insufficient_privilege)	:Any other change
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.reject_retention_modification()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $BODY$
BEGIN
	IF TG_TABLE_NAME = 'legal_holds' AND TG_OP = 'UPDATE' THEN
		IF OLD.released_at IS NULL
			AND NEW.released_at IS NOT NULL
			AND (NEW.id, NEW.application_id, NEW.range_from, NEW.range_to, NEW.reason, NEW.created_at, NEW.created_by)
				IS NOT DISTINCT FROM (OLD.id, OLD.application_id, OLD.range_from, OLD.range_to, OLD.reason, OLD.created_at, OLD.created_by) THEN
			NEW.released_by_login := session_user;
			RETURN NEW;
		END IF;
	END IF;

	RAISE EXCEPTION 'logging.%: % is not allowed.', TG_TABLE_NAME, TG_OP
		USING ERRCODE = 'insufficient_privilege';
END;
$BODY$;
COMMENT ON FUNCTION logging.reject_retention_modification()
	IS 'Rejects changes of retention records, apart from the release of a hold. An owner or superuser can disable it.';

-- ====================================================================================================
-- Trigger	:tr_legal_holds_reject_modification
-- Purpose	:Rejects DELETE and every UPDATE of a hold except its release.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_legal_holds_reject_modification
	BEFORE UPDATE OR DELETE ON logging.legal_holds
	FOR EACH ROW EXECUTE FUNCTION logging.reject_retention_modification();
COMMENT ON TRIGGER tr_legal_holds_reject_modification
	ON logging.legal_holds
	IS 'Rejects DELETE and every UPDATE of a hold except its release.';
-- ====================================================================================================
-- Trigger	:tr_legal_holds_reject_truncate
-- Purpose	:Rejects TRUNCATE of the holds.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_legal_holds_reject_truncate
	BEFORE TRUNCATE ON logging.legal_holds
	FOR EACH STATEMENT EXECUTE FUNCTION logging.reject_retention_modification();
COMMENT ON TRIGGER tr_legal_holds_reject_truncate
	ON logging.legal_holds
	IS 'Rejects TRUNCATE of the holds.';
-- ====================================================================================================
-- Trigger	:tr_partition_history_reject_modification
-- Purpose	:Rejects UPDATE and DELETE: the history is append-only.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_partition_history_reject_modification
	BEFORE UPDATE OR DELETE ON logging.partition_history
	FOR EACH ROW EXECUTE FUNCTION logging.reject_retention_modification();
COMMENT ON TRIGGER tr_partition_history_reject_modification
	ON logging.partition_history
	IS 'Rejects UPDATE and DELETE: the history is append-only.';
-- ====================================================================================================
-- Trigger	:tr_partition_history_reject_truncate
-- Purpose	:Rejects TRUNCATE: the history is append-only.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_partition_history_reject_truncate
	BEFORE TRUNCATE ON logging.partition_history
	FOR EACH STATEMENT EXECUTE FUNCTION logging.reject_retention_modification();
COMMENT ON TRIGGER tr_partition_history_reject_truncate
	ON logging.partition_history
	IS 'Rejects TRUNCATE: the history is append-only.';

-- ====================================================================================================
-- Function	:logging.fn_list_partitions
-- Purpose	:The monthly tables logs_yyyy_mm, attached to logging.logs or detached from it. An attached table whose bounds
-- 			 are not the month of its name is left out, so that retention never removes it.
-- Parameters:
-- 		p_partition	:One table, or NULL for all
-- Returns	:Per table its month (UTC, range_to exclusive), size with indexes, whether an unreleased hold overlaps it,
-- 			 whether it is detached or its detach is pending, whether both search indexes are attached and whether a
-- 			 removal that retention started is open.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.fn_list_partitions(
	p_partition	TEXT	DEFAULT NULL
)
RETURNS TABLE (
	partition_name		TEXT,
	range_from			TIMESTAMPTZ,
	range_to			TIMESTAMPTZ,
	size_bytes			BIGINT,
	is_held				BOOLEAN,
	is_detached			BOOLEAN,
	is_detach_pending	BOOLEAN,
	is_indexed			BOOLEAN,
	is_removal_open		BOOLEAN
)
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = logging, pg_temp
SET timezone = 'UTC'
SET datestyle = 'ISO, YMD'
AS $BODY$
	SELECT
		c.relname::TEXT,
		m.range_from,
		m.range_to,
		pg_total_relation_size(c.oid),
		EXISTS (
			SELECT 1
			FROM logging.legal_holds AS l
			WHERE l.released_at IS NULL AND l.range_from < m.range_to AND l.range_to > m.range_from),
		h.inhrelid IS NULL,
		COALESCE(h.inhdetachpending, FALSE),
		h.inhrelid IS NOT NULL AND 2 = (
			SELECT count(*)
			FROM
				pg_catalog.pg_index AS i
				JOIN
				pg_catalog.pg_inherits AS ih ON ih.inhrelid = i.indexrelid
			WHERE
				i.indrelid = c.oid
				AND i.indisvalid
				AND ih.inhparent IN (
					to_regclass('logging.idx_logging_logs_message_search'),
					to_regclass('logging.idx_logging_logs_exception_search'))),
		COALESCE((
			SELECT ph.action = 'DetachStarted'
			FROM logging.partition_history AS ph
			WHERE ph.partition_name = c.relname
			ORDER BY ph.id DESC
			LIMIT 1), FALSE)
	FROM
		pg_catalog.pg_class AS c
		JOIN
		pg_catalog.pg_namespace AS n ON n.oid = c.relnamespace
		CROSS JOIN LATERAL (
			-- The CASE keeps make_date from a name that is not a month, whatever order the conditions run in.
			SELECT CASE WHEN c.relname ~ '^logs_[0-9]{4}_(0[1-9]|1[0-2])$'
				THEN make_date(substr(c.relname, 6, 4)::INTEGER, substr(c.relname, 11, 2)::INTEGER, 1)
			END AS month_start
		) AS d
		CROSS JOIN LATERAL (
			SELECT
				d.month_start::TIMESTAMP AT TIME ZONE 'UTC' AS range_from,
				(d.month_start + INTERVAL '1 month') AT TIME ZONE 'UTC' AS range_to
		) AS m
		LEFT JOIN
		pg_catalog.pg_inherits AS h ON h.inhrelid = c.oid AND h.inhparent = to_regclass('logging.logs')
	WHERE
		n.nspname = 'logging'
		AND c.relkind = 'r'
		AND d.month_start IS NOT NULL
		AND (p_partition IS NULL OR c.relname = p_partition)
		AND (h.inhrelid IS NULL
			OR pg_get_expr(c.relpartbound, c.oid) = format('FOR VALUES FROM (%L) TO (%L)', m.range_from, m.range_to))
	ORDER BY c.relname;
$BODY$;
COMMENT ON FUNCTION logging.fn_list_partitions(TEXT)
	IS 'The monthly log tables with size, hold, detach and index state.';

-- ====================================================================================================
-- Function	:logging.fn_list_expired_partitions
-- Purpose	:The monthly tables older than the months that are kept: the month of p_now and p_keep_months before it.
-- 			 Holds are not considered.
-- Errors:
-- 		22023 (invalid_parameter_value)	:p_keep_months is NULL or below 1, or p_now is NULL
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.fn_list_expired_partitions(
	p_keep_months	INTEGER,
	p_now			TIMESTAMPTZ	DEFAULT now()
)
RETURNS SETOF TEXT
LANGUAGE plpgsql
STABLE
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
BEGIN
	IF p_keep_months IS NULL OR p_keep_months < 1 OR p_now IS NULL THEN
		RAISE EXCEPTION 'p_keep_months must be at least 1 and p_now set.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	RETURN QUERY
	SELECT p.partition_name
	FROM logging.fn_list_partitions() AS p
	WHERE p.range_from < (date_trunc('month', p_now AT TIME ZONE 'UTC') - make_interval(months => p_keep_months)) AT TIME ZONE 'UTC'
	ORDER BY p.partition_name;
END;
$BODY$;
COMMENT ON FUNCTION logging.fn_list_expired_partitions(INTEGER, TIMESTAMPTZ)
	IS 'The monthly log tables older than the kept months, held ones included.';

-- ====================================================================================================
-- Function	:logging.fn_place_legal_hold
-- Purpose	:Places a hold. It waits for the retention lock first, so that the months it names as dropped or detached
-- 			 are the state that the hold meets. The caller bounds the wait with lock_timeout.
-- Returns	:The id and time of the hold, the first day of each month of the range that retention has dropped and of each
-- 			 month of the range whose table is detached.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.fn_place_legal_hold(
	p_application_id	UUID,
	p_from				TIMESTAMPTZ,
	p_to				TIMESTAMPTZ,
	p_reason			TEXT,
	p_actor				TEXT
)
RETURNS TABLE (
	id				UUID,
	created_at		TIMESTAMPTZ,
	dropped_months	DATE[],
	detached_months	DATE[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
BEGIN
	PERFORM pg_advisory_xact_lock(1819240307, 2);

	RETURN QUERY
	WITH placed AS (
		INSERT INTO logging.legal_holds AS l (application_id, range_from, range_to, reason, created_by)
		VALUES (p_application_id, p_from, p_to, p_reason, p_actor)
		RETURNING l.id, l.created_at
	)
	SELECT
		placed.id,
		placed.created_at,
		ARRAY(
			SELECT DISTINCT (ph.range_from AT TIME ZONE 'UTC')::DATE
			FROM logging.partition_history AS ph
			WHERE ph.action = 'Dropped'
				AND p_from < ph.range_to
				AND p_to > ph.range_from
				AND to_regclass(format('logging.%I', ph.partition_name)) IS NULL
			ORDER BY 1),
		ARRAY(
			SELECT (p.range_from AT TIME ZONE 'UTC')::DATE
			FROM logging.fn_list_partitions() AS p
			WHERE (p.is_detached OR p.is_detach_pending) AND p_from < p.range_to AND p_to > p.range_from
			ORDER BY 1)
	FROM placed;
END;
$BODY$;
COMMENT ON FUNCTION logging.fn_place_legal_hold(UUID, TIMESTAMPTZ, TIMESTAMPTZ, TEXT, TEXT)
	IS 'Places a legal hold under the retention lock and names the months it can no longer or not yet cover.';

-- ====================================================================================================
-- Function	:logging.fn_release_legal_hold
-- Purpose	:Releases a hold. FALSE when there is no unreleased hold of that id.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.fn_release_legal_hold(
	p_id		UUID,
	p_reason	TEXT,
	p_actor		TEXT
)
RETURNS BOOLEAN
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
BEGIN
	-- All three are set, or the check of the table rejects the release.
	UPDATE logging.legal_holds
	SET released_at = CURRENT_TIMESTAMP, released_by = p_actor, release_reason = p_reason
	WHERE id = p_id AND released_at IS NULL;

	RETURN FOUND;
END;
$BODY$;
COMMENT ON FUNCTION logging.fn_release_legal_hold(UUID, TEXT, TEXT)
	IS 'Releases a legal hold once.';

-- ====================================================================================================
-- Function	:logging.fn_list_legal_holds
-- Purpose	:The holds, newest first.
-- Parameters:
-- 		p_include_released	:Also the released ones
-- 		p_id				:One hold, or NULL for all
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.fn_list_legal_holds(
	p_include_released	BOOLEAN	DEFAULT FALSE,
	p_id				UUID	DEFAULT NULL
)
RETURNS SETOF logging.legal_holds
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
	SELECT l.*
	FROM logging.legal_holds AS l
	WHERE (p_include_released OR l.released_at IS NULL) AND (p_id IS NULL OR l.id = p_id)
	ORDER BY l.created_at DESC, l.id;
$BODY$;
COMMENT ON FUNCTION logging.fn_list_legal_holds(BOOLEAN, UUID)
	IS 'The legal holds, newest first.';

-- ====================================================================================================
-- Function	:logging.fn_list_partition_history
-- Purpose	:What retention did with the partitions, oldest first.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.fn_list_partition_history()
RETURNS SETOF logging.partition_history
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
	SELECT h.* FROM logging.partition_history AS h ORDER BY h.id;
$BODY$;
COMMENT ON FUNCTION logging.fn_list_partition_history()
	IS 'The retention history of the partitions, oldest first.';

-- ====================================================================================================
-- Function	:logging.fn_record_partition_history
-- Purpose	:Records a step of retention. For the retention service only.
-- Errors:
-- 		23514 (check_violation)	:The name is not logs_yyyy_mm or the action is unknown
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.fn_record_partition_history(
	p_partition	TEXT,
	p_action	TEXT,
	p_actor		TEXT
)
RETURNS VOID
LANGUAGE sql
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
	INSERT INTO logging.partition_history (partition_name, range_from, range_to, action, created_by)
	SELECT
		p_partition,
		d.month_start::TIMESTAMP AT TIME ZONE 'UTC',
		(d.month_start + INTERVAL '1 month') AT TIME ZONE 'UTC',
		p_action,
		p_actor
	FROM (SELECT make_date(substr(p_partition, 6, 4)::INTEGER, substr(p_partition, 11, 2)::INTEGER, 1) AS month_start) AS d;
$BODY$;
COMMENT ON FUNCTION logging.fn_record_partition_history(TEXT, TEXT, TEXT)
	IS 'Records a detach, drop or reattach of a monthly partition.';

-- ====================================================================================================
-- Ownership and privileges	:the routines of this script
-- Purpose	:Gives every routine of the logging schema to goldbull_owner and revokes EXECUTE from PUBLIC on each
-- 			 SECURITY DEFINER one. The deployer grants EXECUTE to the application role (see the database setup guide).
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
			n.nspname = 'logging'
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
VALUES ('logging', 4, '00004-retention.pgsql')
ON CONFLICT DO NOTHING;
