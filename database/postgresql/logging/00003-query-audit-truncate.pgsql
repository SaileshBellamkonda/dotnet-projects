-- ====================================================================================================
-- Logging Schema - Query Audit Truncation
-- Purpose:        Rejects TRUNCATE of logging.query_audit. The row trigger of script 00002 rejects UPDATE and DELETE,
--                 and TRUNCATE fires no row trigger. Together they stop a statement that changes or removes audits,
--                 whoever runs it. They do not stop the owner of the table or a superuser from disabling or dropping
--                 the triggers or the table.
-- Version:        3.x
-- Dependencies:   logging/00002 and the core scripts at core version 1 or later. Run it as a superuser, or as a member
--                 of goldbull_owner.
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
	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('logging.get_version()') IS NULL
		OR to_regclass('logging.query_audit') IS NULL THEN
		RAISE EXCEPTION 'Script logging/00003-query-audit-truncate.pgsql is out of order: run logging/00002-search.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF logging.get_version() NOT IN (2, 3) THEN
		RAISE EXCEPTION 'Script logging/00003-query-audit-truncate.pgsql is out of order: the logging schema is at version %.', logging.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- Creating the trigger waits for running audit writes. Give up rather than queue every later read behind this script.
SET lock_timeout = '5s';

-- ====================================================================================================
-- Trigger	:tr_query_audit_reject_truncate
-- Purpose	:Rejects TRUNCATE of a query audit with 42501, through the function of the row trigger.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_query_audit_reject_truncate
	BEFORE TRUNCATE ON logging.query_audit
	FOR EACH STATEMENT EXECUTE FUNCTION logging.reject_query_audit_modification();
COMMENT ON TRIGGER tr_query_audit_reject_truncate
	ON logging.query_audit
	IS 'Rejects TRUNCATE: query audits are append-only.';
COMMENT ON FUNCTION logging.reject_query_audit_modification()
	IS 'Rejects every UPDATE, DELETE and TRUNCATE of a query audit. An owner or superuser can still disable the triggers.';

RESET lock_timeout;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('logging', 3, '00003-query-audit-truncate.pgsql')
ON CONFLICT DO NOTHING;
