-- ====================================================================================================
-- Workflow Schema - The event relay name is reserved
-- Purpose:        A name restriction never allows the built-in event relay workflow, whose input chooses the instance that
--                 receives an event, as it never allows the entity call workflow. Replaces fn_name_allowed with an
--                 unchanged signature, so owner and grants stay.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 8 (script 00008-entity-cleanup-every-run.pgsql). Run it as a superuser, or as a role that is
--                 already a member of goldbull_owner. Deploy it before the store packages that require it.
-- Last Updated:   2026-12-26
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The workflow schema requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The workflow schema requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
			USING ERRCODE = 'SV002';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Order Verification
-- ====================================================================================================
-- The previous script, or this one again, must be the latest recorded.
DO $BODY$
BEGIN
	IF to_regprocedure('workflow.get_version()') IS NULL THEN
		RAISE EXCEPTION 'Script workflow/00009-event-relay-name.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (8, 9) THEN
		RAISE EXCEPTION 'Script workflow/00009-event-relay-name.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Function	:workflow.fn_name_allowed
-- Purpose	:Whether a list of patterns allows a workflow name. A list holding exactly '*' allows every name, the reserved
-- 			 'Workflow/EntityCall' and 'Workflow/EventRelay' included. Otherwise those two are never allowed, and any
-- 			 other name is allowed when one pattern matches all of it. A NULL or empty list allows nothing, a NULL element
-- 			 matches nothing and is skipped wherever it stands, an empty pattern matches only the empty name, and a NULL
-- 			 name is never allowed.
-- Parameters:
-- 		p_patterns	- The glob patterns
-- 		p_name		- The workflow name
-- Returns	:TRUE or FALSE, never NULL.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_name_allowed(
	p_patterns	TEXT[],
	p_name		TEXT
)
RETURNS BOOLEAN
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $BODY$
	SELECT CASE
		WHEN p_patterns IS NULL OR p_name IS NULL THEN FALSE
		WHEN '*' = ANY(p_patterns) THEN TRUE
		WHEN p_name IN ('Workflow/EntityCall', 'Workflow/EventRelay') THEN FALSE
		ELSE EXISTS (
			SELECT 1
			FROM unnest(p_patterns) AS t(pattern)
			WHERE t.pattern IS NOT NULL AND p_name LIKE workflow.fn_name_pattern_to_like(t.pattern)
		)
	END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_name_allowed(TEXT[], TEXT)
	IS 'Whether glob patterns allow a workflow name: exactly * allows all, Workflow/EntityCall and Workflow/EventRelay are allowed by nothing else, NULL and empty lists and NULL elements allow nothing. Mirrors WorkflowNamePatterns.IsAllowed.';

-- ====================================================================================================
-- Ownership and privileges	:the function this script replaces
-- Purpose	:Gives it to goldbull_owner. It is a pure invoker function, so it keeps the grants it had.
-- ====================================================================================================
ALTER FUNCTION workflow.fn_name_allowed(TEXT[], TEXT) OWNER TO goldbull_owner;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('workflow', 9, '00009-event-relay-name.pgsql')
ON CONFLICT DO NOTHING;
