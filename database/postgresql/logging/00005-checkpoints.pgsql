-- ====================================================================================================
-- Logging Schema - Checkpoints
-- Purpose:        Adds the tables that keep the signed checkpoints and the records of exports, and an index of
--                 logging.logs on arrival time. A script cannot build an index concurrently, so it builds only where that
--                 is quick: on every partition when all of them together are below 32 MB, otherwise on the empty ones.
--                 Then the index on logging.logs stays invalid until goldbull-db index-logs has built the rest (see the
--                 database setup guide), and checkpoints are not sealed until it has.
-- Version:        3.x
-- Dependencies:   logging/00004 and the core scripts at core version 1 or later. Run it in one transaction
--                 (psql --single-transaction) as a superuser, or as a member of goldbull_owner.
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
		RAISE EXCEPTION 'Script logging/00005-checkpoints.pgsql is out of order: run logging/00004-retention.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF logging.get_version() NOT IN (4, 5) THEN
		RAISE EXCEPTION 'Script logging/00005-checkpoints.pgsql is out of order: the logging schema is at version %.', logging.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- Creating the index waits for running writes. Give up rather than queue every later write behind this script.
SET LOCAL lock_timeout = '5s';

-- ====================================================================================================
-- Table	:logging.checkpoints
-- Purpose	:The chain of signed checkpoints over the entries, by arrival time. Append-only. The signature covers
-- 			 every member; the key is never stored here. Not partitioned, so that retention never drops a checkpoint.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS logging.checkpoints (
	sequence		BIGINT			NOT NULL,
	kind			TEXT			NOT NULL,
	range_from		TIMESTAMPTZ		NULL,
	range_to		TIMESTAMPTZ		NOT NULL,
	partitions		JSONB			NOT NULL,
	previous_hash	TEXT			NULL,
	format_version	INTEGER			NOT NULL,
	key_id			TEXT			NOT NULL,
	signature		TEXT			NOT NULL,
	created_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_checkpoints					PRIMARY KEY (sequence),
	CONSTRAINT chk_checkpoints_sequence			CHECK (sequence >= 1),
	CONSTRAINT chk_checkpoints_kind				CHECK (kind IN ('Window', 'Retirement')),
	CONSTRAINT chk_checkpoints_partitions		CHECK (jsonb_typeof(partitions) = 'array'),
	CONSTRAINT chk_checkpoints_key_id			CHECK (char_length(key_id) BETWEEN 1 AND 128),
	CONSTRAINT chk_checkpoints_signature		CHECK (char_length(signature) BETWEEN 1 AND 1024),
	CONSTRAINT chk_checkpoints_created_by		CHECK (char_length(created_by) <= 255)
);
ALTER TABLE logging.checkpoints OWNER TO goldbull_owner;

COMMENT ON TABLE logging.checkpoints
	IS 'The chain of signed checkpoints. Append-only.';
COMMENT ON COLUMN logging.checkpoints.range_to
	IS 'The end of the arrival window, exclusive; for a retirement the time it was made.';

-- ====================================================================================================
-- Table	:logging.exports
-- Purpose	:What was sent to which destination, so that it stays known after a month is dropped. Append-only.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS logging.exports (
	id				UUID			NOT NULL DEFAULT uuid_generate_v4(),
	destination		TEXT			NOT NULL,
	received_from	TIMESTAMPTZ		NOT NULL,
	received_to		TIMESTAMPTZ		NOT NULL,
	entry_count		INTEGER			NOT NULL,
	rejected_count	INTEGER			NOT NULL DEFAULT 0,
	actor			TEXT			NOT NULL,
	created_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_exports						PRIMARY KEY (id),
	CONSTRAINT chk_exports_destination			CHECK (char_length(destination) BETWEEN 1 AND 255),
	CONSTRAINT chk_exports_range				CHECK (received_from <= received_to),
	CONSTRAINT chk_exports_entry_count			CHECK (entry_count >= 0),
	CONSTRAINT chk_exports_rejected_count		CHECK (rejected_count >= 0),
	CONSTRAINT chk_exports_actor				CHECK (char_length(actor) BETWEEN 1 AND 255),
	CONSTRAINT chk_exports_created_by			CHECK (char_length(created_by) <= 255)
);
ALTER TABLE logging.exports OWNER TO goldbull_owner;

COMMENT ON TABLE logging.exports
	IS 'One row for each batch of entries sent to an export destination. Append-only.';
COMMENT ON COLUMN logging.exports.actor
	IS 'The caller who exported, as the application names them; may be personal data.';

-- ====================================================================================================
-- Function	:reject_evidence_modification
-- Purpose	:Rejects a change of checkpoints and export records, whichever role runs it. It does not protect
-- 			 against the owner of a table or a superuser, who can disable or drop the triggers or the table.
-- Usage	:Trigger function of the triggers below. SECURITY INVOKER.
-- Errors:
-- 		42501 (insufficient_privilege)	:Always
-- ====================================================================================================
CREATE OR REPLACE FUNCTION logging.reject_evidence_modification()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $BODY$
BEGIN
	RAISE EXCEPTION 'logging.% is append-only: % is not allowed.', TG_TABLE_NAME, TG_OP
		USING ERRCODE = 'insufficient_privilege';
END;
$BODY$;
COMMENT ON FUNCTION logging.reject_evidence_modification()
	IS 'Rejects every UPDATE, DELETE and TRUNCATE of evidence tables. An owner or superuser can disable the triggers.';
ALTER FUNCTION logging.reject_evidence_modification() OWNER TO goldbull_owner;

-- ====================================================================================================
-- Trigger	:tr_checkpoints_reject_modification
-- Purpose	:Rejects UPDATE and DELETE: checkpoints are append-only.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_checkpoints_reject_modification
	BEFORE UPDATE OR DELETE ON logging.checkpoints
	FOR EACH ROW EXECUTE FUNCTION logging.reject_evidence_modification();
COMMENT ON TRIGGER tr_checkpoints_reject_modification
	ON logging.checkpoints
	IS 'Rejects UPDATE and DELETE: checkpoints are append-only.';

-- ====================================================================================================
-- Trigger	:tr_checkpoints_reject_truncate
-- Purpose	:Rejects TRUNCATE: checkpoints are append-only.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_checkpoints_reject_truncate
	BEFORE TRUNCATE ON logging.checkpoints
	FOR EACH STATEMENT EXECUTE FUNCTION logging.reject_evidence_modification();
COMMENT ON TRIGGER tr_checkpoints_reject_truncate
	ON logging.checkpoints
	IS 'Rejects TRUNCATE: checkpoints are append-only.';

-- ====================================================================================================
-- Trigger	:tr_exports_reject_modification
-- Purpose	:Rejects UPDATE and DELETE: exports are append-only.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_exports_reject_modification
	BEFORE UPDATE OR DELETE ON logging.exports
	FOR EACH ROW EXECUTE FUNCTION logging.reject_evidence_modification();
COMMENT ON TRIGGER tr_exports_reject_modification
	ON logging.exports
	IS 'Rejects UPDATE and DELETE: exports are append-only.';

-- ====================================================================================================
-- Trigger	:tr_exports_reject_truncate
-- Purpose	:Rejects TRUNCATE: exports are append-only.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_exports_reject_truncate
	BEFORE TRUNCATE ON logging.exports
	FOR EACH STATEMENT EXECUTE FUNCTION logging.reject_evidence_modification();
COMMENT ON TRIGGER tr_exports_reject_truncate
	ON logging.exports
	IS 'Rejects TRUNCATE: exports are append-only.';

-- ====================================================================================================
-- Index	:idx_logging_logs_created_at
-- Purpose	:Reads entries by arrival time, for checkpoints and export.
-- Note		:ON ONLY creates it on the partitioned table without reading any row.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_logging_logs_created_at ON ONLY logging.logs (created_at, id);
COMMENT ON INDEX logging.idx_logging_logs_created_at
	IS 'Entries by arrival time.';

-- ====================================================================================================
-- Partitions	:builds and attaches the index where that is quick
-- Purpose	:All partitions when together they are below 32 MB, otherwise the empty ones. The lock that the statement
-- 			 above holds on logging.logs keeps writers out, so an empty partition stays empty. An index of an earlier run
-- 			 that is invalid is left to goldbull-db index-logs. The only dynamic text is catalog names and fixed literals.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_small		BOOLEAN;
	v_empty		BOOLEAN;
	v_partition	RECORD;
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

		CONTINUE WHEN EXISTS (
			SELECT 1
			FROM
				pg_catalog.pg_inherits AS h
				JOIN
				pg_catalog.pg_index AS i ON i.indexrelid = h.inhrelid
			WHERE
				h.inhparent = to_regclass('logging.idx_logging_logs_created_at')
				AND i.indrelid = v_partition.oid);

		v_name := v_partition.relname || '_created_at';
		EXECUTE format('CREATE INDEX IF NOT EXISTS %I ON logging.%I (created_at, id)', v_name, v_partition.relname);

		IF (SELECT i.indisvalid FROM pg_catalog.pg_index AS i WHERE i.indexrelid = to_regclass(format('logging.%I', v_name))) THEN
			EXECUTE format('ALTER INDEX logging.idx_logging_logs_created_at ATTACH PARTITION logging.%I', v_name);
		END IF;
	END LOOP;
END
$BODY$;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('logging', 5, '00005-checkpoints.pgsql')
ON CONFLICT DO NOTHING;
