-- ====================================================================================================
-- Logging Schema - Search
-- Purpose:        Adds the query audit table and the two full-text indexes of logging.logs, one on the message and one
--                 on the exception. A script cannot build an index concurrently, so it builds only where that is quick:
--                 on every partition when all of them together are below 32 MB, otherwise on the empty ones. Then the
--                 indexes on logging.logs stay invalid until goldbull-db index-logs has built the rest while entries are
--                 written (see the database setup guide). A partition created afterwards gets both indexes.
-- Version:        3.x
-- Dependencies:   logging/00001 and the core scripts at core version 1 or later. Run it in one transaction
--                 (psql --single-transaction) as a superuser, or as a member of goldbull_owner.
-- Last Updated:   2026-12-31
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
		RAISE EXCEPTION 'Script logging/00002-search.pgsql is out of order: run logging/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF logging.get_version() NOT IN (1, 2) THEN
		RAISE EXCEPTION 'Script logging/00002-search.pgsql is out of order: the logging schema is at version %.', logging.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- Creating the indexes waits for running writes. Give up rather than queue every later write behind this script.
SET LOCAL lock_timeout = '5s';

-- ====================================================================================================
-- Table	:logging.query_audit
-- Purpose	:Who read log entries, with which filter and how many. Append-only: a trigger rejects UPDATE and DELETE.
-- 			 It has no retention and grows with use.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS logging.query_audit (
	id				UUID			NOT NULL DEFAULT uuid_generate_v4(),
	actor			TEXT			NOT NULL,
	filter			JSONB			NOT NULL,
	row_count		INTEGER			NOT NULL,
	created_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_query_audit						PRIMARY KEY (id),
	CONSTRAINT chk_query_audit_actor				CHECK (char_length(actor) BETWEEN 1 AND 255),
	CONSTRAINT chk_query_audit_row_count			CHECK (row_count >= 0),
	CONSTRAINT chk_query_audit_created_by_length	CHECK (char_length(created_by) <= 255)
);
ALTER TABLE logging.query_audit OWNER TO goldbull_owner;

COMMENT ON TABLE logging.query_audit
	IS 'Reads of log entries: caller, filter and row count. Append-only.';
COMMENT ON COLUMN logging.query_audit.actor
	IS 'The caller as the application identifies it; may be personal data.';
COMMENT ON COLUMN logging.query_audit.filter
	IS 'The search filter or the id of the entry read; a search text may hold personal data.';
COMMENT ON COLUMN logging.query_audit.row_count
	IS 'The number of entries given to the caller.';

-- ====================================================================================================
-- Function	:reject_query_audit_modification
-- Purpose	:Keeps logging.query_audit append-only, also for the owner and a superuser.
-- Usage	:Trigger function of tr_query_audit_reject_modification. SECURITY INVOKER.
-- Returns	:Never returns a row.
-- Errors:
-- 		42501 (insufficient_privilege)	:Always
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.reject_query_audit_modification()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $BODY$
BEGIN
	RAISE EXCEPTION 'logging.query_audit is append-only: % is not allowed.', TG_OP
		USING ERRCODE = 'insufficient_privilege';
END;
$BODY$;
COMMENT ON FUNCTION logging.reject_query_audit_modification()
	IS 'Rejects every UPDATE and DELETE of a query audit.';
ALTER FUNCTION logging.reject_query_audit_modification() OWNER TO goldbull_owner;

-- ====================================================================================================
-- Trigger	:tr_query_audit_reject_modification
-- Purpose	:Rejects UPDATE and DELETE of a query audit.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_query_audit_reject_modification
	BEFORE UPDATE OR DELETE ON logging.query_audit
	FOR EACH ROW EXECUTE FUNCTION logging.reject_query_audit_modification();
COMMENT ON TRIGGER tr_query_audit_reject_modification
	ON logging.query_audit
	IS 'Rejects UPDATE and DELETE: query audits are append-only.';

-- ====================================================================================================
-- Index	:idx_logging_logs_message_search
-- Purpose	:Full-text search. Two indexes, so that a caller who may not read exceptions cannot search them. The
-- 			 configuration is simple, because logs hold identifiers that stemming would change. Only the first 100000
-- 			 characters are indexed, so that no length of text exceeds the size limit of a tsvector and fails a write.
-- Note		:ON ONLY creates them on the partitioned table without reading any row.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_message_search ON ONLY logging.logs
	USING gin (to_tsvector('simple', left(message, 100000)));
COMMENT ON INDEX logging.idx_logging_logs_message_search
	IS 'Full-text search of the first 100000 characters of the message.';

-- ====================================================================================================
-- Index	:idx_logging_logs_exception_search
-- Purpose	:Full-text search of exceptions, for a caller who may read them. Partial: most entries have none.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_exception_search ON ONLY logging.logs
	USING gin (to_tsvector('simple', left(exception, 100000)))
WHERE
	exception IS NOT NULL;
COMMENT ON INDEX logging.idx_logging_logs_exception_search
	IS 'Full-text search of the first 100000 characters of the exception.';

-- ====================================================================================================
-- Partitions	:builds and attaches the two indexes where that is quick
-- Purpose	:All partitions when together they are below 32 MB, otherwise the empty ones. The lock that the statements
-- 			 above hold on logging.logs keeps writers out, so an empty partition stays empty. An index of an earlier run
-- 			 that is invalid is left to goldbull-db index-logs. The only dynamic text is catalog names and fixed literals.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_small		BOOLEAN;
	v_empty		BOOLEAN;
	v_partition	RECORD;
	v_index		RECORD;
	v_name		TEXT;
BEGIN
	SELECT COALESCE(sum(pg_table_size(t.relid)), 0) < 32 * 1024 * 1024
	INTO v_small
	FROM pg_partition_tree('logging.logs') AS t
	WHERE t.isleaf;

	FOR v_partition IN
		SELECT c.oid, c.relname
		FROM
			pg_partition_tree('logging.logs') AS t
			JOIN
			pg_catalog.pg_class AS c ON c.oid = t.relid
		WHERE t.isleaf
		ORDER BY c.relname
	LOOP
		IF NOT v_small THEN
			EXECUTE format('SELECT NOT EXISTS (SELECT 1 FROM logging.%I)', v_partition.relname) INTO v_empty;
			CONTINUE WHEN NOT v_empty;
		END IF;

		FOR v_index IN
			SELECT *
			FROM (VALUES
				('idx_logging_logs_message_search', 'message_search',
					'USING gin (to_tsvector(''simple'', left(message, 100000)))'),
				('idx_logging_logs_exception_search', 'exception_search',
					'USING gin (to_tsvector(''simple'', left(exception, 100000))) WHERE exception IS NOT NULL')
			) AS d(parent_name, suffix, definition)
		LOOP
			CONTINUE WHEN EXISTS (
				SELECT 1
				FROM
					pg_catalog.pg_inherits AS h
					JOIN
					pg_catalog.pg_index AS i ON i.indexrelid = h.inhrelid
				WHERE
					h.inhparent = to_regclass('logging.' || v_index.parent_name)
					AND i.indrelid = v_partition.oid);

			v_name := v_partition.relname || '_' || v_index.suffix;
			EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON logging.%I %s', v_name, v_partition.relname, v_index.definition);

			IF (SELECT i.indisvalid FROM pg_catalog.pg_index AS i WHERE i.indexrelid = to_regclass(format('logging.%I', v_name))) THEN
				EXECUTE format('ALTER INDEX logging.%I ATTACH PARTITION logging.%I', v_index.parent_name, v_name);
			END IF;
		END LOOP;
	END LOOP;
END
$BODY$;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('logging', 2, '00002-search.pgsql')
ON CONFLICT DO NOTHING;
