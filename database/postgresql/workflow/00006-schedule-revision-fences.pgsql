-- ====================================================================================================
-- Workflow Schema - Schedule revision fences
-- Purpose:        Lets a delete and a scheduled start name the schedule revision they were decided on, so that neither
--                 acts on a definition that another caller has changed meanwhile.
--                 Recreated: sp_delete_schedule and sp_start_scheduled, each with the parameter p_expected_revision.
--                 The parameter comes last and has a default, so a call with the arguments of script 00005 works as it did.
-- Errors:         DT008 - Schedule revision conflict: the schedule is at another revision than the one the caller named.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 5 (script 00005-schedules.pgsql). Run it as a superuser, or as a role that is already a member of
--                 goldbull_owner. Deploy it before the store packages that require it.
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
		RAISE EXCEPTION 'Script workflow/00006-schedule-revision-fences.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (5, 6) THEN
		RAISE EXCEPTION 'Script workflow/00006-schedule-revision-fences.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_schedule
-- Purpose		:Deletes a schedule. The instances it started are left alone. Holds one row.
-- Parameters:
-- 		p_hub				- Task hub
-- 		p_schedule_id		- Id of the schedule
-- 		p_deleted			- Returns TRUE when the schedule was deleted, FALSE when the hub has none with the id
-- 		p_expected_revision	- The revision the caller read, or NULL to take the schedule as it is
-- Errors		:DT008 when p_expected_revision is given and the schedule is at another revision.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_delete_schedule(
	p_hub				TEXT,
	p_schedule_id		TEXT,
	INOUT p_deleted		BOOLEAN DEFAULT FALSE,
	p_expected_revision	BIGINT DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_revision	BIGINT;
BEGIN
	p_deleted := FALSE;

	-- The lock waits for a change in flight and then reads what it left.
	SELECT s.revision
	INTO v_revision
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id
	FOR UPDATE;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	IF p_expected_revision IS NOT NULL AND v_revision <> p_expected_revision THEN
		RAISE EXCEPTION 'Schedule % is at revision %, not %.', p_schedule_id, v_revision, p_expected_revision
			USING ERRCODE = 'DT008';
	END IF;

	DELETE FROM workflow.schedules AS s WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id;
	p_deleted := TRUE;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_schedule(TEXT, TEXT, BOOLEAN, BIGINT)
	IS 'Realizes IWorkflowScheduleStore.DeleteScheduleAsync. Raises DT008 for a stale revision.';

-- ====================================================================================================
-- Procedure	:workflow.sp_start_scheduled
-- Purpose		:Starts instances for a schedule outside a round, as a manual start and a backfill do. All starts of the
-- 				 call or none. The schedule is not changed. With an expected revision the schedule's row is read and held
-- 				 FOR SHARE, so that an update, a pause, a resume or a delete waits for the starts to commit while other
-- 				 starts pass. Row-lock order (docs/dev/sql.md): the hub's row, the schedule's row, then the instance rows.
-- Parameters:
-- 		p_hub					- Task hub
-- 		p_schedule_id			- Id of the schedule the starts are for
-- 		p_instance_ids ...		- The starts, as sp_start_schedule_instances takes them
-- 		p_statuses				- Returns the outcome of each start in the order given, or NULL when p_expected_revision is
-- 								  given and the hub has no schedule with the id (nothing is started)
-- 		p_change_payloads		- As for sp_complete_schedule_round
-- 		p_expected_revision		- The revision of the definition the starts were built from, or NULL to start without
-- 								  looking at the schedule
-- Errors		:DT008 when p_expected_revision is given and the schedule is at another revision.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_start_scheduled(
	p_hub						TEXT,
	p_schedule_id				TEXT,
	p_instance_ids				TEXT[],
	p_execution_ids				TEXT[],
	p_execution_created_ats		TIMESTAMPTZ[],
	p_names						TEXT[],
	p_versions					TEXT[],
	p_start_payloads			TEXT[],
	p_tags						JSONB[],
	p_scheduled_start_times		TIMESTAMPTZ[],
	p_is_hidden					BOOLEAN[],
	INOUT p_statuses			TEXT[]	DEFAULT NULL,
	INOUT p_change_payloads		TEXT[]	DEFAULT NULL,
	p_expected_revision			BIGINT	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_revision	BIGINT;
	v_held		TEXT[];
BEGIN
	CALL workflow.sp_lock_hub(p_hub);

	IF p_expected_revision IS NOT NULL THEN
		SELECT s.revision
		INTO v_revision
		FROM workflow.schedules AS s
		WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id
		FOR SHARE;

		IF NOT FOUND THEN
			p_statuses := NULL;
			RETURN;
		END IF;

		IF v_revision <> p_expected_revision THEN
			RAISE EXCEPTION 'Schedule % is at revision %, not %.', p_schedule_id, v_revision, p_expected_revision
				USING ERRCODE = 'DT008';
		END IF;
	END IF;

	CALL workflow.sp_start_schedule_instances(p_hub, p_schedule_id, p_instance_ids, p_execution_ids, p_execution_created_ats,
		p_names, p_versions, p_start_payloads, p_tags, p_scheduled_start_times, p_is_hidden, NULL, p_statuses, v_held, p_change_payloads);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_start_scheduled(TEXT, TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], TEXT[], JSONB[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TEXT[], BIGINT)
	IS 'Realizes IWorkflowScheduleStore.StartScheduledAsync: creates the instances in one ascending pass and says for each whether it was created, had started or is taken. With an expected revision it raises DT008 for a stale one and returns no statuses for an unknown schedule.';

-- ====================================================================================================
-- Grants and old signatures
-- ====================================================================================================
-- Copies each EXECUTE grant of an old signature to the recreated one, then drops the old one, as script 00003 does. When the
-- old signature is gone, because the script ran before, there is nothing to copy and the new routine keeps its grants.
-- Nothing is kept in a temporary table: the deployment tool replays on one session. The only dynamic text is the catalog's
-- own routine signature and role name, quoted by format(), never caller input.
DO $BODY$
DECLARE
	v_pair		RECORD;
	v_grant		RECORD;
BEGIN
	FOR v_pair IN
		SELECT to_regprocedure(s.old_signature) AS old_routine, to_regprocedure(s.new_signature) AS new_routine
		FROM (VALUES
			('workflow.sp_delete_schedule(text,text,boolean)',
				'workflow.sp_delete_schedule(text,text,boolean,bigint)'),
			('workflow.sp_start_scheduled(text,text,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[])',
				'workflow.sp_start_scheduled(text,text,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[],bigint)')
		) AS s(old_signature, new_signature)
	LOOP
		IF v_pair.old_routine IS NOT NULL THEN
			FOR v_grant IN
				SELECT r.rolname AS grantee, a.is_grantable
				FROM pg_catalog.pg_proc AS p
				CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) AS a
				JOIN pg_catalog.pg_roles AS r ON r.oid = a.grantee
				WHERE p.oid = v_pair.old_routine
					AND a.privilege_type = 'EXECUTE'
					AND a.grantee <> p.proowner
				ORDER BY r.rolname
			LOOP
				EXECUTE format('GRANT EXECUTE ON ROUTINE %s TO %I%s', v_pair.new_routine, v_grant.grantee,
					CASE WHEN v_grant.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END);
			END LOOP;

			EXECUTE format('DROP ROUTINE %s', v_pair.old_routine);
		END IF;
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- Ownership and privileges	:the routines this script creates
-- Purpose	:Gives each routine this script creates to goldbull_owner and revokes EXECUTE from PUBLIC, as the end of script
-- 			 00001 does for every routine of the schema: that block does not run again. The names are listed here, so a
-- 			 re-run is harmless and a routine of another script is left alone. The only dynamic text is the catalog's
-- 			 own routine signature, never caller input.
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
		WHERE
			p.pronamespace = 'workflow'::REGNAMESPACE
			AND p.proname = ANY(ARRAY['sp_delete_schedule', 'sp_start_scheduled'])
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
VALUES ('workflow', 6, '00006-schedule-revision-fences.pgsql')
ON CONFLICT DO NOTHING;
