-- ====================================================================================================
-- Purpose: Throwaway numbered script of the schema version tests; the shape a real script 00002 and later follows.
--          The tests replace __SCHEMA__, __VERSION__ (this script's number), __SCRIPT__ (its file name) and
--          __REQUIRED_CORE__ (the lowest core version it needs).
-- ====================================================================================================

-- 1. Dependency guard. Existence is tested in its own IF, before the expression that reads the object.
DO $BODY$
BEGIN
	IF to_regprocedure('core.get_version()') IS NULL OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The core schema has no version history.' USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < __REQUIRED_CORE__ THEN
		RAISE EXCEPTION 'The core schema is too old.' USING ERRCODE = 'SV002';
	END IF;
END;
$BODY$;

-- 2. Order guard, before the first change: the previous number, or this script's own, is recorded.
DO $BODY$
BEGIN
	IF to_regprocedure('__SCHEMA__.get_version()') IS NULL THEN
		RAISE EXCEPTION 'The schema has no version history.' USING ERRCODE = 'SV001';
	END IF;

	IF __SCHEMA__.get_version() NOT IN (__VERSION__ - 1, __VERSION__) THEN
		RAISE EXCEPTION 'Script __SCRIPT__ is out of order.' USING ERRCODE = 'SV001';
	END IF;
END;
$BODY$;

-- 3. The change.
CREATE TABLE IF NOT EXISTS __SCHEMA__.order_probe___VERSION__ (id INTEGER);

-- 4. The history row, last, so that a run that fails partway records nothing.
INSERT INTO core.schema_versions (schema_name, version, script, applied_at, applied_by)
VALUES ('__SCHEMA__', __VERSION__, '__SCRIPT__', now(), core.get_actor())
ON CONFLICT DO NOTHING;

