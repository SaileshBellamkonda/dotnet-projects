-- ====================================================================================================
-- Workflow Schema - Step Catalogue
-- Purpose:        Lets the worker registry keep the steps a worker can run.
--                 Added: the column workflow.workers.steps with its check.
--                 Recreated: sp_register_worker with a trailing p_steps parameter, whose 8 MB limit covers both payloads,
--                 and fn_list_workers with steps as the last result column.
--                 Each new routine takes the EXECUTE grants of the old one (the grant option included) and the old one is
--                 dropped, so a call with the previous argument list still binds, and registers no steps.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 3 (script 00003-workflow-name-filters.pgsql). Run it as a superuser, or as a role that is
--                 already a member of goldbull_owner. Deploy it before the store packages that require it.
-- Last Updated:   2026-12-25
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
-- The previous script, or this one again, must be the latest recorded: a newer schema is refused, because this script
-- would replace its routines with older ones.
DO $BODY$
BEGIN
	IF to_regprocedure('workflow.get_version()') IS NULL THEN
		RAISE EXCEPTION 'Script workflow/00004-step-catalog.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (3, 4) THEN
		RAISE EXCEPTION 'Script workflow/00004-step-catalog.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table		:workflow.workers
-- Purpose		:Adds steps. A constant default is added without rewriting the table, and every registered worker holds an
-- 				empty array. The check is added NOT VALID and then validated, so that the table is locked only briefly.
-- ====================================================================================================
ALTER TABLE workflow.workers ADD COLUMN IF NOT EXISTS steps JSONB NOT NULL DEFAULT '[]';
COMMENT ON COLUMN workflow.workers.steps
	IS 'The steps the worker can run, with their input and output schemas where known.';

DO $BODY$
BEGIN
	IF NOT EXISTS (
		SELECT 1
		FROM pg_catalog.pg_constraint AS k
		WHERE k.conrelid = 'workflow.workers'::REGCLASS AND k.conname = 'chk_workers_steps'
	) THEN
		ALTER TABLE workflow.workers ADD CONSTRAINT chk_workers_steps CHECK (jsonb_typeof(steps) = 'array') NOT VALID;
	END IF;

	ALTER TABLE workflow.workers VALIDATE CONSTRAINT chk_workers_steps;
END;
$BODY$;
COMMENT ON CONSTRAINT chk_workers_steps ON workflow.workers
	IS 'Ensures steps is a JSON array. The 8 MB limit on definitions and steps together is sp_register_worker''s.';
COMMENT ON CONSTRAINT chk_workers_definitions ON workflow.workers
	IS 'Ensures definitions is a JSON array. The 8 MB limit on definitions and steps together is sp_register_worker''s, so that a heartbeat does not render the payloads as text.';

-- ====================================================================================================
-- Procedure	:workflow.sp_register_worker
-- Purpose		:Records a worker, replacing whatever is kept under the same ID, and counts as hearing from it.
-- 				Realizes IWorkflowWorkerRegistry.RegisterWorkerAsync.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_worker_id				- Worker ID
-- 		p_heartbeat_interval	- How often the worker will send a heartbeat
-- 		p_definitions			- The workflows and entities it runs, as a JSON array
-- 		p_steps					- The steps it can run, as a JSON array; empty when omitted
-- Notes		:p_definitions and p_steps may be at most 8 MB as text together, an empty p_steps not counted; more raises
-- 				SQLSTATE 22023. Takes the hub row FOR KEY SHARE (see sp_lock_hub).
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_register_worker(
	p_hub					TEXT,
	p_worker_id				TEXT,
	p_heartbeat_interval	INTERVAL,
	p_definitions			JSONB,
	p_steps					JSONB		DEFAULT '[]'
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	-- An empty p_steps adds nothing, so that definitions accepted before steps existed still are.
	IF octet_length(p_definitions::TEXT) + (CASE WHEN p_steps = '[]'::JSONB THEN 0 ELSE octet_length(p_steps::TEXT) END) > 8388608 THEN
		RAISE EXCEPTION 'p_definitions and p_steps are larger than the 8 MB a worker may register.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- So that sp_delete_hub waits for this registration and then removes it, and this one fails if the deletion was
	-- there first.
	CALL workflow.sp_lock_hub(p_hub);

	INSERT INTO workflow.workers (hub, worker_id, heartbeat_interval, definitions, steps)
	VALUES (p_hub, p_worker_id, p_heartbeat_interval, p_definitions, p_steps)
	ON CONFLICT (hub, worker_id) DO UPDATE SET
		heartbeat_interval = EXCLUDED.heartbeat_interval,
		definitions = EXCLUDED.definitions,
		steps = EXCLUDED.steps,
		registered_at = CURRENT_TIMESTAMP,
		last_heartbeat_at = CURRENT_TIMESTAMP;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_register_worker(TEXT, TEXT, INTERVAL, JSONB, JSONB)
	IS 'Realizes IWorkflowWorkerRegistry.RegisterWorkerAsync: inserts or replaces the worker of that ID.';

-- Copies each EXECUTE grant of the old signature to the new one, then drops the old one. When the old signature is gone,
-- because the script ran before, there is nothing to copy. The only dynamic text is a role name quoted by format().
DO $BODY$
DECLARE
	v_old		REGPROCEDURE := to_regprocedure('workflow.sp_register_worker(text,text,interval,jsonb)');
	v_grant		RECORD;
BEGIN
	IF v_old IS NULL THEN
		RETURN;
	END IF;

	FOR v_grant IN
		SELECT r.rolname AS grantee, a.is_grantable
		FROM pg_catalog.pg_proc AS p
		CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) AS a
		JOIN pg_catalog.pg_roles AS r ON r.oid = a.grantee
		WHERE p.oid = v_old
			AND a.privilege_type = 'EXECUTE'
			AND a.grantee <> p.proowner
		ORDER BY r.rolname
	LOOP
		EXECUTE format('GRANT EXECUTE ON PROCEDURE workflow.sp_register_worker(TEXT, TEXT, INTERVAL, JSONB, JSONB) TO %I%s', v_grant.grantee,
			CASE WHEN v_grant.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END);
	END LOOP;

	DROP PROCEDURE workflow.sp_register_worker(TEXT, TEXT, INTERVAL, JSONB);
END;
$BODY$;

-- ====================================================================================================
-- Function		:workflow.fn_list_workers
-- Purpose		:Lists a hub's workers, and decides on this database's clock which are stale. Realizes
-- 				IWorkflowWorkerRegistry.ListWorkersAsync.
-- Parameters:
-- 		p_hub	- Hub name
-- Returns		:One row per worker, ordered by ID, the stale ones included, with the worker's steps as the last column.
-- ====================================================================================================
DO $MIGRATE$
DECLARE
	v_old		REGPROCEDURE := to_regprocedure('workflow.fn_list_workers(text)');
	v_roles		TEXT[] := ARRAY[]::TEXT[];
	v_options	TEXT[] := ARRAY[]::TEXT[];
	v_grant		RECORD;
	v_index		INTEGER;
BEGIN
	-- The result gains a column, which CREATE OR REPLACE cannot do: the old function is dropped, and the EXECUTE grants it held
	-- (the grant option included) are given to the new one. When the old function is already gone, it is replaced in place.
	IF v_old IS NOT NULL AND pg_get_function_result(v_old) NOT LIKE '%steps%' THEN
		FOR v_grant IN
			SELECT r.rolname AS grantee, a.is_grantable
			FROM pg_catalog.pg_proc AS p
			CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) AS a
			JOIN pg_catalog.pg_roles AS r ON r.oid = a.grantee
			WHERE p.oid = v_old
				AND a.privilege_type = 'EXECUTE'
				AND a.grantee <> p.proowner
			ORDER BY r.rolname
		LOOP
			v_roles := array_append(v_roles, v_grant.grantee);
			v_options := array_append(v_options, CASE WHEN v_grant.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END);
		END LOOP;

		DROP FUNCTION workflow.fn_list_workers(TEXT);
	END IF;

	EXECUTE $CREATE$
CREATE OR REPLACE FUNCTION workflow.fn_list_workers(
	p_hub	TEXT
)
RETURNS TABLE (
	worker_id			TEXT,
	heartbeat_interval	INTERVAL,
	registered_at		TIMESTAMPTZ,
	last_heartbeat_at	TIMESTAMPTZ,
	is_stale			BOOLEAN,
	definitions			TEXT,
	steps				TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_workers		workflow.workers[];
	v_primary_keys	JSONB[];
BEGIN
	-- One read: the rows recorded below are the rows returned, whatever is committed in between.
	v_workers := ARRAY(
		SELECT w
		FROM workflow.workers AS w
		WHERE w.hub = p_hub
	);

	IF cardinality(v_workers) = 0 THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('hub', r.hub, 'worker_id', r.worker_id))
	INTO v_primary_keys
	FROM unnest(v_workers) AS r;
	CALL core.sp_record_row_access_set('workflow', 'workers', v_primary_keys);

	RETURN QUERY
	SELECT
		r.worker_id,
		r.heartbeat_interval,
		r.registered_at,
		r.last_heartbeat_at,
		r.last_heartbeat_at < CURRENT_TIMESTAMP - r.heartbeat_interval * 3,
		r.definitions::TEXT,
		r.steps::TEXT
	FROM unnest(v_workers) AS r
	ORDER BY r.worker_id;
END;
$BODY$;
	$CREATE$;

	FOR v_index IN 1..cardinality(v_roles) LOOP
		EXECUTE format('GRANT EXECUTE ON FUNCTION workflow.fn_list_workers(TEXT) TO %I%s', v_roles[v_index], v_options[v_index]);
	END LOOP;
END;
$MIGRATE$;
COMMENT ON FUNCTION workflow.fn_list_workers(TEXT)
	IS 'Realizes IWorkflowWorkerRegistry.ListWorkersAsync: a hub''s workers ordered by ID, stale when silent for more than three heartbeat intervals.';

-- ====================================================================================================
-- Ownership and privileges	:the routines this script creates
-- Purpose	:Gives each routine this script creates to goldbull_owner and revokes EXECUTE from PUBLIC, as the end of script
-- 			 00001 does for every routine of the schema: that block does not run again. The only dynamic text is the
-- 			 catalog's own routine signature, never caller input.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_routine	RECORD;
BEGIN
	FOR v_routine IN
		SELECT p.oid::REGPROCEDURE AS signature
		FROM pg_catalog.pg_proc AS p
		WHERE p.pronamespace = 'workflow'::REGNAMESPACE
			AND p.proname = ANY(ARRAY['sp_register_worker', 'fn_list_workers'])
	LOOP
		EXECUTE format('ALTER ROUTINE %s OWNER TO goldbull_owner', v_routine.signature);
		EXECUTE format('REVOKE EXECUTE ON ROUTINE %s FROM PUBLIC', v_routine.signature);
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('workflow', 4, '00004-step-catalog.pgsql')
ON CONFLICT DO NOTHING;
