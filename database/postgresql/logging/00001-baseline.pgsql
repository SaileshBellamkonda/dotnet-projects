-- ====================================================================================================
-- Logging Schema - Centralized Application Logging System
-- Purpose:        Stores structured log entries from applications with distributed tracing support. Optimized for
--                 high-throughput writes and time-series queries. Append-only design.
--                 logging.logs is partitioned by month on timestamp; logging.sp_ensure_partitions() creates the
--                 partitions ahead of need, and the script calls it. Retention removes whole months: run
--                 ALTER TABLE logging.logs DETACH PARTITION logging.logs_yyyy_mm CONCURRENTLY and then DROP TABLE as
--                 top-level statements (PostgreSQL does not allow the detach inside a transaction block or a routine).
--                 A stored entry cannot be updated or deleted: a trigger rejects both for every role, the owner
--                 included. The application role needs INSERT and SELECT on logging.logs only. Detaching or dropping a
--                 partition is not a row operation, so the trigger does not stand in the way of retention.
-- Version:        2.4.0
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later (schema core, role
--                 goldbull_owner, core.get_actor(), core.get_version(), core.schema_versions). Run it as a superuser,
--                 or as a role that is already a member of goldbull_owner and may create schemas in the database and
--                 extensions.
-- Last Updated:   2026-12-16
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
-- Verify required dependencies exist before creating tables
DO $BODY$
BEGIN
	IF current_setting('server_version_num')::INTEGER < 160000 THEN
		RAISE EXCEPTION 'The logging schema requires PostgreSQL 16 or later.'
			USING ERRCODE = 'feature_not_supported';
	END IF;

	IF to_regnamespace('core') IS NULL
		OR to_regrole('goldbull_owner') IS NULL
		OR to_regprocedure('core.get_actor()') IS NULL THEN
		RAISE EXCEPTION 'The logging schema requires the core schema, its owner role and core.get_actor(). Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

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
-- A newer schema is refused, because this script would replace its routines with older ones
DO $BODY$
BEGIN
	IF to_regprocedure('logging.get_version()') IS NOT NULL THEN
		IF logging.get_version() NOT IN (0, 1) THEN
			RAISE EXCEPTION 'Script logging/00001-baseline.pgsql is out of order: the logging schema is at version %.', logging.get_version()
				USING ERRCODE = 'SV001';
		END IF;
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Schema	:logging
-- Purpose	:Namespace for centralized application logging tables.
-- ====================================================================================================
CREATE SCHEMA IF NOT EXISTS logging AUTHORIZATION goldbull_owner;
-- IF NOT EXISTS leaves the owner of an existing schema as it is.
ALTER SCHEMA logging OWNER TO goldbull_owner;
COMMENT ON SCHEMA logging
	IS 'Centralized structured application logging.';

-- ====================================================================================================
-- Function	:logging.get_version
-- Purpose	:The version of the logging schema: the highest script number recorded for it in core.schema_versions.
-- Usage	:Checked by the order guard of each logging script and by a client that needs a version. SECURITY DEFINER, so
-- 			 that a caller needs no right on core.
-- Returns	:The version (INTEGER), 0 when no script is recorded.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.get_version()
RETURNS INTEGER
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
	SELECT COALESCE(max(sv.version), 0) FROM core.schema_versions AS sv WHERE sv.schema_name = 'logging';
$BODY$;

COMMENT ON FUNCTION logging.get_version()
	IS 'The highest logging script number recorded in core.schema_versions, 0 when none is.';

-- ====================================================================================================
-- Extension	:uuid-ossp
-- Purpose		:Provides functions to generate UUIDs, used for primary keys.
-- ====================================================================================================
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- ====================================================================================================
-- Extension	:hstore
-- Purpose		:Enables key-value pair storage
-- ====================================================================================================
CREATE EXTENSION IF NOT EXISTS "hstore";

-- ====================================================================================================
-- Table	:logging.logs
-- Purpose	:Stores structured log entries from applications. Optimized for write performance and
-- 			time-series queries. Log entries are immutable once created (append-only).
-- 			Partitioned by RANGE (timestamp), one partition per month, named logs_yyyy_mm with UTC bounds. There is no
-- 			DEFAULT partition: an entry of a month without a partition is rejected (SQLSTATE 23514).
-- Columns:
-- 		id				:Primary key (UUID, auto-generated)
-- 		application_id	:Logical reference to core.applications.id (UUID, no FK: cross-schema)
-- 		timestamp		:Log entry time (TIMESTAMPTZ, indexed for time-series queries)
-- 		level			:Log severity (TEXT: Trace, Debug, Information, Warning, Error, Critical)
-- 		trace_id		:Distributed tracing trace ID (TEXT, at most 127 characters, nullable)
-- 		span_id			:Distributed tracing span ID (TEXT, at most 63 characters, nullable)
-- 		exception		:Exception details: stack trace, message (TEXT, nullable)
-- 		message			:Primary log message content (TEXT, required)
-- 		properties		:Structured log properties as key-value pairs (HSTORE, default '')
-- 		created_at		:Record creation time (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by		:Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())
-- Constraints:
-- 		pk_logs							:Primary key on (id, timestamp); a partitioned key includes the partition key
-- 		chk_logs_application_id			:Rejects the zero UUID
-- 		chk_logs_level					:Restricts level to supported severity values
-- 		chk_logs_message				:Rejects an empty message
-- 		chk_logs_level_length			:Limits level to 31 characters
-- 		chk_logs_trace_id_length		:Limits trace_id to 127 characters
-- 		chk_logs_span_id_length			:Limits span_id to 63 characters
-- 		chk_logs_created_by_length		:Limits created_by to 255 characters
-- Design notes:
-- 		- application_id references core.applications(id) logically (no FK: cross-schema)
-- 		- Append-only: no updated_* columns, no audit trigger; tr_logs_reject_modification rejects UPDATE and DELETE
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS logging.logs (
	id				UUID			NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	application_id	UUID			NOT NULL,												-- Logical reference to core.applications.id (no FK: cross-schema)
	timestamp		TIMESTAMPTZ		NOT NULL,												-- Log entry time (indexed for time-series)
	level			TEXT			NOT NULL,												-- Log severity
	trace_id		TEXT			NULL,													-- Distributed tracing trace ID
	span_id			TEXT			NULL,													-- Distributed tracing span ID
	exception		TEXT			NULL,													-- Exception details (stack trace, message)
	message			TEXT			NOT NULL,												-- Primary log message content
	properties		HSTORE			NOT NULL DEFAULT ''::HSTORE,							-- Structured log properties (key-value pairs)
	created_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Record creation time
	created_by		TEXT			NOT NULL DEFAULT core.get_actor(),						-- Created by (audit actor)

	CONSTRAINT pk_logs						PRIMARY KEY (id, timestamp),

	CONSTRAINT chk_logs_application_id		CHECK (application_id <> '00000000-0000-0000-0000-000000000000'::UUID),				-- Reject the zero UUID
	CONSTRAINT chk_logs_level				CHECK (level IN ('Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical')),	-- Supported severity values only
	CONSTRAINT chk_logs_message				CHECK (length(message) > 0),														-- Reject an empty message
	CONSTRAINT chk_logs_level_length		CHECK (char_length(level) <= 31),
	CONSTRAINT chk_logs_trace_id_length		CHECK (char_length(trace_id) <= 127),
	CONSTRAINT chk_logs_span_id_length		CHECK (char_length(span_id) <= 63),
	CONSTRAINT chk_logs_created_by_length	CHECK (char_length(created_by) <= 255)
) PARTITION BY RANGE (timestamp);
ALTER TABLE logging.logs OWNER TO goldbull_owner;

COMMENT ON TABLE logging.logs
	IS 'Stores structured log entries from applications. Append-only (immutable once created). Partitioned by month on timestamp.';

COMMENT ON COLUMN logging.logs.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN logging.logs.application_id
	IS 'Logical reference to core.applications.id (no FK: cross-schema)';
COMMENT ON COLUMN logging.logs.timestamp
	IS 'Log entry time (indexed for time-series queries)';
COMMENT ON COLUMN logging.logs.level
	IS 'Log severity (Trace, Debug, Information, Warning, Error, Critical)';
COMMENT ON COLUMN logging.logs.trace_id
	IS 'Distributed tracing trace ID';
COMMENT ON COLUMN logging.logs.span_id
	IS 'Distributed tracing span ID';
COMMENT ON COLUMN logging.logs.exception
	IS 'Exception details: stack trace, message';
COMMENT ON COLUMN logging.logs.message
	IS 'Primary log message content';
COMMENT ON COLUMN logging.logs.properties
	IS 'Structured log properties as key-value pairs (HSTORE)';
COMMENT ON COLUMN logging.logs.created_at
	IS 'Record creation time (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN logging.logs.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';

COMMENT ON CONSTRAINT pk_logs
	ON logging.logs
	IS 'Primary key on (id, timestamp); timestamp is the partition key.';
COMMENT ON CONSTRAINT chk_logs_application_id
	ON logging.logs
	IS 'Rejects the zero UUID, which references no application.';
COMMENT ON CONSTRAINT chk_logs_level
	ON logging.logs
	IS 'Restricts level to supported severity values (Trace, Debug, Information, Warning, Error, Critical).';
COMMENT ON CONSTRAINT chk_logs_message
	ON logging.logs
	IS 'Rejects an empty message.';
COMMENT ON CONSTRAINT chk_logs_level_length
	ON logging.logs
	IS 'Limits level to 31 characters.';
COMMENT ON CONSTRAINT chk_logs_trace_id_length
	ON logging.logs
	IS 'Limits trace_id to 127 characters.';
COMMENT ON CONSTRAINT chk_logs_span_id_length
	ON logging.logs
	IS 'Limits span_id to 63 characters.';
COMMENT ON CONSTRAINT chk_logs_created_by_length
	ON logging.logs
	IS 'Limits created_by to 255 characters.';

-- ====================================================================================================
-- Index	:idx_logging_logs_application_timestamp
-- Purpose	:Optimized for time-series queries by application (most common query pattern).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_application_timestamp ON logging.logs (application_id, timestamp DESC);
COMMENT ON INDEX logging.idx_logging_logs_application_timestamp
	IS 'Optimized for time-series queries by application (most common query pattern).';

-- ====================================================================================================
-- Index	:idx_logging_logs_timestamp
-- Purpose	:Efficient time-series queries across all applications (e.g., for global log analysis).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_timestamp ON logging.logs (timestamp DESC);
COMMENT ON INDEX logging.idx_logging_logs_timestamp
	IS 'Efficient time-series queries across all applications.';

-- ====================================================================================================
-- Index	:idx_logging_logs_level_timestamp
-- Purpose	:Finds recent errors by level. Partial: only Error and Critical entries are indexed, so the common levels cost
-- 			nothing to write; a level alone has six values and narrows a search too little to index.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_level_timestamp ON logging.logs (level, timestamp DESC)
WHERE
	level IN ('Error', 'Critical');
COMMENT ON INDEX logging.idx_logging_logs_level_timestamp
	IS 'Finds recent Error and Critical entries by level.';

-- ====================================================================================================
-- Index	:idx_logging_logs_trace_id
-- Purpose	:Optimized for distributed tracing queries (only indexes non-null trace_id values).
-- Note		:Partial index to save space and improve performance since many log entries may not have a trace_id.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_trace_id ON logging.logs (trace_id)
WHERE
	trace_id IS NOT NULL;
COMMENT ON INDEX logging.idx_logging_logs_trace_id
	IS 'Partial index for distributed tracing queries (only indexes non-null trace_id values).';

-- ====================================================================================================
-- Index	:idx_logging_logs_properties
-- Purpose	:Fast search/filtering on structured log properties (HSTORE).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_properties ON logging.logs USING gin (properties);
COMMENT ON INDEX logging.idx_logging_logs_properties
	IS 'Fast search/filtering on structured log properties (HSTORE).';

-- ====================================================================================================
-- Function	:reject_logs_modification
-- Purpose	:Keeps logging.logs append-only. A trigger rather than only withheld privileges, because the owner and a
-- 			superuser are not bound by privileges.
-- Usage	:Trigger function of tr_logs_reject_modification. SECURITY INVOKER.
-- Returns	:Never returns a row.
-- Errors:
-- 		42501 (insufficient_privilege)	:Always
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.reject_logs_modification()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $BODY$
BEGIN
	RAISE EXCEPTION 'logging.logs is append-only: % is not allowed.', TG_OP
		USING ERRCODE = 'insufficient_privilege';
END;
$BODY$;
COMMENT ON FUNCTION logging.reject_logs_modification()
	IS 'Rejects every UPDATE and DELETE of a log entry.';

-- ====================================================================================================
-- Trigger	:tr_logs_reject_modification
-- Purpose	:Rejects UPDATE and DELETE of a log entry. A row trigger on the partitioned table is cloned to every partition,
-- 			also to those created later, so a statement against a partition is rejected too. A row trigger does not fire on
-- 			TRUNCATE: the owner, and so a login that is a member of goldbull_owner, can still empty the table or a
-- 			partition of it.
-- Usage	:BEFORE UPDATE OR DELETE trigger on logging.logs, calls logging.reject_logs_modification().
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_logs_reject_modification
	BEFORE UPDATE OR DELETE ON logging.logs
	FOR EACH ROW EXECUTE FUNCTION logging.reject_logs_modification();
COMMENT ON TRIGGER tr_logs_reject_modification
	ON logging.logs
	IS 'Rejects UPDATE and DELETE: log entries are append-only.';

-- ====================================================================================================
-- Procedure	:sp_ensure_partitions
-- Purpose		:Creates the monthly partitions of logging.logs that are missing from a window around the current UTC month.
-- 				Safe to call repeatedly and concurrently: callers wait for each other on an advisory lock. Creating a
-- 				partition takes an ACCESS EXCLUSIVE lock on logging.logs until the call's transaction ends; a call that
-- 				finds every month present takes none.
-- Usage		:Called by this script, on a monthly schedule, and by a writer whose entry found no partition. The deployer
-- 				grants EXECUTE to the application role.
-- Parameters:
-- 		p_months_back	:Months before the current one to ensure (0 to 60, default 1)
-- 		p_months_ahead	:Months after the current one to ensure (0 to 60, default 3)
-- Errors:
-- 		22023 (invalid_parameter_value)	:An argument is NULL or outside 0 to 60
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE logging.sp_ensure_partitions(
	p_months_back	INTEGER	DEFAULT 1,
	p_months_ahead	INTEGER	DEFAULT 3
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = logging, pg_temp
AS $BODY$
DECLARE
	v_current_month	DATE := date_trunc('month', now() AT TIME ZONE 'UTC')::DATE;
	v_month_start	DATE;
	v_month_end		DATE;
BEGIN
	IF p_months_back IS NULL OR p_months_ahead IS NULL
		OR p_months_back NOT BETWEEN 0 AND 60
		OR p_months_ahead NOT BETWEEN 0 AND 60 THEN
		RAISE EXCEPTION 'p_months_back and p_months_ahead must be between 0 and 60.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- One caller at a time: two that create the same missing month would otherwise collide. The key is fixed
	-- (the ASCII codes of 'logs', then 1 for this routine) and is released when the transaction ends.
	PERFORM pg_advisory_xact_lock(1819240307, 1);

	FOR v_offset IN -p_months_back..p_months_ahead LOOP
		v_month_start := (v_current_month + make_interval(months => v_offset))::DATE;
		v_month_end := (v_month_start + INTERVAL '1 month')::DATE;

		-- The bounds carry an explicit UTC offset, so the session time zone cannot move them.
		EXECUTE format(
			'CREATE TABLE IF NOT EXISTS logging.%I PARTITION OF logging.logs FOR VALUES FROM (%L) TO (%L)',
			'logs_' || to_char(v_month_start, 'YYYY_MM'),
			to_char(v_month_start, 'YYYY-MM-DD') || 'T00:00:00+00',
			to_char(v_month_end, 'YYYY-MM-DD') || 'T00:00:00+00');
	END LOOP;
END;
$BODY$;
COMMENT ON PROCEDURE logging.sp_ensure_partitions(INTEGER, INTEGER)
	IS 'Creates the missing monthly partitions of logging.logs from p_months_back before to p_months_ahead after the current UTC month.';

-- ====================================================================================================
-- Ownership and privileges	:the logging routines
-- Purpose	:Gives every routine of the logging schema to goldbull_owner, which then creates the partitions as the owner of
-- 			 logging.logs, and revokes EXECUTE from PUBLIC on each SECURITY DEFINER routine. It grants it to nobody: the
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
-- The partitions of the previous month, the current one and the next three, so that the table can be written at once.
-- ====================================================================================================
CALL logging.sp_ensure_partitions();

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('logging', 1, '00001-baseline.pgsql')
ON CONFLICT DO NOTHING;
