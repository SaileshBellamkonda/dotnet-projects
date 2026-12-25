-- ====================================================================================================
-- Workflow Schema - Entity cleanup judges every run
-- Purpose:        Under a name restriction, the entity cleanup reports and deletes an entity only when EVERY execution
--                 of its instance is allowed, as a purge does, because removing an entity removes all of them. Before,
--                 only the current execution was judged. Recreates fn_list_entities_for_cleanup and
--                 sp_apply_entity_cleanup with unchanged signatures, so owners and grants stay.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 7 (script 00007-schedule-revision-floors.pgsql). Run it as a superuser, or as a role that is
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
		RAISE EXCEPTION 'Script workflow/00008-entity-cleanup-every-run.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (7, 8) THEN
		RAISE EXCEPTION 'Script workflow/00008-entity-cleanup-every-run.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Function		:workflow.fn_list_entities_for_cleanup
-- Purpose		:Reports durable entities that are cleanup candidates, a page at a time. Realizes
-- 				IWorkflowEntityStore.ListEntitiesForCleanupAsync. Reports only -- releasing a lock or deleting an entity is
-- 				a workflow-level act with ordering requirements a store cannot see, so nothing is cleaned up as a side
-- 				effect of asking.
-- Parameters:
-- 		p_hub						- Hub name
-- 		p_release_orphaned_locks	- Reports entities holding a lock when TRUE
-- 		p_remove_empty_entities		- Reports entities with no state, no lock, no backlog and empty queues when TRUE.
-- 									The queue is consulted directly rather than trusted to the backlog field, because
-- 									that field is the dispatcher's count as of its last checkpoint and a message that
-- 									arrived after it is invisible to it -- which is exactly the window between an
-- 									entity emptying itself and a new signal for it landing. An entity whose status
-- 									cannot be read is not reported as empty.
-- 		p_empty_idle_window			- Minimum idle time before an empty entity is reported, or NULL for none
-- 		p_limit						- Maximum rows to return, held to 1..1000; NULL means 100
-- 		p_after_instance_id			- The last instance_id of the previous page, or NULL for the first page
-- 		p_name_patterns				- Glob patterns of the names the caller may see (see fn_execution_allowed): an entity is reported only when
-- 									EVERY execution of its instance is allowed, by its name and the entity name of the instance id,
-- 									since removing an entity removes all of them. The default ARRAY['*'] is unrestricted and adds no
-- 									predicate to the plan. NULL or an empty array selects nothing. The filter runs before the page
-- 									limit, so a page is filled from allowed rows.
-- Returns		:One row per candidate, ordered by instance_id, with category 'orphaned_lock' or 'empty'. Fewer than
-- 				p_limit rows means there are no more.
-- Notes		:Each current execution is fetched as fn_query_entities fetches it.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_entities_for_cleanup(
	p_hub						TEXT,
	p_release_orphaned_locks	BOOLEAN		DEFAULT FALSE,
	p_remove_empty_entities		BOOLEAN		DEFAULT FALSE,
	p_empty_idle_window			INTERVAL	DEFAULT NULL,
	p_limit						INTEGER		DEFAULT 100,
	p_after_instance_id			TEXT		DEFAULT NULL,
	p_name_patterns				TEXT[]		DEFAULT ARRAY['*']
)
RETURNS TABLE (
	instance_id	TEXT,
	category	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_row RECORD;
	v_limit INTEGER := LEAST(GREATEST(COALESCE(p_limit, 100), 1), 1000);
BEGIN
	-- A single materializing pass: see fn_query_workflows for why buffering via RETURN NEXT keeps the
	-- audit-before-visible guarantee.
	FOR v_row IN
		SELECT
			i.instance_id, e.execution_id,
			CASE WHEN jsonb_typeof(parsed.status -> 'lockedBy') = 'string' THEN 'orphaned_lock' ELSE 'empty' END AS category
		FROM workflow.instances AS i
		CROSS JOIN LATERAL (
			SELECT x.execution_id, x.last_updated_at, x.custom_status
			FROM workflow.executions AS x
			WHERE x.hub = i.hub
				AND x.instance_id = i.instance_id
				AND x.execution_id = i.current_execution_id
				AND x.execution_created_at = i.current_execution_created_at
			OFFSET 0
		) AS e
		CROSS JOIN LATERAL (SELECT workflow.fn_try_jsonb(e.custom_status) AS status OFFSET 0) AS parsed
		WHERE i.hub = p_hub
			AND i.is_entity = TRUE
			AND (p_after_instance_id IS NULL OR i.instance_id > p_after_instance_id)
			AND ('*' = ANY(p_name_patterns) OR NOT EXISTS (
				SELECT 1
				FROM workflow.executions AS n
				WHERE n.hub = i.hub
					AND n.instance_id = i.instance_id
					AND workflow.fn_execution_allowed(p_name_patterns, n.name, n.instance_id) IS NOT TRUE
			))
			AND (
				(p_release_orphaned_locks AND jsonb_typeof(parsed.status -> 'lockedBy') = 'string')
				OR (
					p_remove_empty_entities
					AND (NULLIF(e.custom_status, '') IS NULL OR parsed.status IS NOT NULL)
					AND (parsed.status -> 'entityExists' = 'true'::JSONB) IS NOT TRUE
					AND (jsonb_typeof(parsed.status -> 'lockedBy') = 'string') IS NOT TRUE
					AND parsed.status -> 'backlogQueueSize' IS NULL
					AND NOT EXISTS (
						SELECT 1
						FROM workflow.messages AS m
						WHERE m.hub = i.hub
							AND m.target_instance_id = i.instance_id
					)
					AND NOT EXISTS (
						SELECT 1
						FROM workflow.step_messages AS q
						WHERE q.hub = i.hub
							AND q.instance_id = i.instance_id
					)
					AND (p_empty_idle_window IS NULL OR e.last_updated_at <= CURRENT_TIMESTAMP - p_empty_idle_window)
				)
			)
		ORDER BY i.hub, i.instance_id
		LIMIT v_limit
	LOOP
		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', p_hub, 'instance_id', v_row.instance_id, 'execution_id', v_row.execution_id));

		instance_id := v_row.instance_id;
		category := v_row.category;

		RETURN NEXT;
	END LOOP;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_entities_for_cleanup(TEXT, BOOLEAN, BOOLEAN, INTERVAL, INTEGER, TEXT, TEXT[])
	IS 'Realizes IWorkflowEntityStore.ListEntitiesForCleanupAsync, at most 1000 candidates a page. Two independent predicates: a lock holder present (reported unconditionally, since whether the owner is really gone is a question only the caller can answer), and none of the three fields plus an empty queue plus an idle window (empty; the queue is checked in SQL because the backlog field predates any message that arrived since the last checkpoint). p_name_patterns limits the report to entities of which every execution is allowed, entity name and execution name both. Advisory: nothing is deleted here.';

-- ====================================================================================================
-- Procedure	:workflow.sp_apply_entity_cleanup
-- Purpose		:Deletes durable entities that currently match the empty-entity cleanup predicate, with everything they own.
-- 				Realizes IWorkflowEntityStore.ApplyEntityCleanupAsync. The one write IWorkflowEntityStore exposes,
-- 				alongside fn_list_entities_for_cleanup's read-only report: re-derives candidates and deletes them in the
-- 				same transaction, so a stale instance id list from an earlier, separate scan call is never trusted.
-- 				p_instance_ids narrows the candidates to the entities a caller reviewed; every predicate is still checked
-- 				for them.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_empty_idle_window		- Minimum idle time before an empty entity is deleted, or NULL for none
-- 		p_limit					- Maximum entities to delete in this call, or NULL for unbounded
-- 		p_deleted_instance_ids	- OUT: the entities actually deleted, which may be fewer than a prior scan reported if a
-- 								  message arrived for one of them, or one was in use, in the meantime
-- 		p_instance_ids			- The only entities that may be deleted, or NULL for every one that qualifies; an empty
-- 								  array deletes nothing
-- 		p_name_patterns			- Glob patterns of the names the caller may see (see fn_execution_allowed): an entity is a candidate only
-- 								  when EVERY execution of its instance is allowed, the same test fn_list_entities_for_cleanup applies,
-- 								  so what is reported is what is deleted. The default ARRAY['*'] is unrestricted and adds no predicate
-- 								  to the plan. NULL or an empty array deletes nothing.
-- Notes		:Three statements, so that the messages correlation is never trusted to PostgreSQL's re-check of a row
-- 				changed under it: (1) lock candidates, FOR UPDATE SKIP LOCKED in ascending instance_id order, so that an
-- 				entity in use is left for a later call rather than waited for; (2) a separate statement, with its own
-- 				snapshot, checks messages, step_messages and the name patterns for exactly those candidates, so that a run
-- 				committed before the lock is judged too; (3) delete the confirmed set.
-- 				Statement 1 filters on both queues and the patterns too, so that entities with work waiting take no place in p_limit, but it
-- 				does not decide: a send that committed between its snapshot and its row lock is invisible to it, and was
-- 				verified empirically not to be seen by PostgreSQL's re-check, which covers the locked row only.
-- 				sp_send_messages locks an entity target's instances row before it inserts, which is what statement 1's
-- 				lock serializes against.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_apply_entity_cleanup(
	p_hub							TEXT,
	p_empty_idle_window				INTERVAL	DEFAULT NULL,
	p_limit							INTEGER		DEFAULT NULL,
	INOUT p_deleted_instance_ids	TEXT[]		DEFAULT NULL,
	p_instance_ids					TEXT[]		DEFAULT NULL,
	p_name_patterns					TEXT[]		DEFAULT ARRAY['*']
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_locked_ids	TEXT[];
	v_ids			TEXT[];
BEGIN
	-- Statement 1: lock candidates. The row lock persists for the rest of this transaction, so nothing else can change
	-- the entity before the delete below.
	SELECT COALESCE(array_agg(sub.instance_id), ARRAY[]::TEXT[])
	INTO v_locked_ids
	FROM (
		SELECT i.instance_id
		FROM workflow.instances AS i
		JOIN workflow.executions AS e ON e.hub = i.hub AND e.instance_id = i.instance_id AND e.execution_id = i.current_execution_id
			AND e.execution_created_at = i.current_execution_created_at
		CROSS JOIN LATERAL (SELECT workflow.fn_try_jsonb(e.custom_status) AS status OFFSET 0) AS parsed
		WHERE i.hub = p_hub
			AND (p_instance_ids IS NULL OR i.instance_id = ANY(p_instance_ids))
			AND ('*' = ANY(p_name_patterns) OR NOT EXISTS (
				SELECT 1
				FROM workflow.executions AS n
				WHERE n.hub = i.hub
					AND n.instance_id = i.instance_id
					AND workflow.fn_execution_allowed(p_name_patterns, n.name, n.instance_id) IS NOT TRUE
			))
			AND i.is_entity = TRUE
			AND i.lock_token IS NULL
			AND (NULLIF(e.custom_status, '') IS NULL OR parsed.status IS NOT NULL)
			AND (parsed.status -> 'entityExists' = 'true'::JSONB) IS NOT TRUE
			AND (jsonb_typeof(parsed.status -> 'lockedBy') = 'string') IS NOT TRUE
			AND parsed.status -> 'backlogQueueSize' IS NULL
			AND (p_empty_idle_window IS NULL OR e.last_updated_at <= CURRENT_TIMESTAMP - p_empty_idle_window)
			AND NOT EXISTS (SELECT 1 FROM workflow.messages AS m WHERE m.hub = i.hub AND m.target_instance_id = i.instance_id)
			AND NOT EXISTS (SELECT 1 FROM workflow.step_messages AS q WHERE q.hub = i.hub AND q.instance_id = i.instance_id)
		ORDER BY i.instance_id
		LIMIT p_limit
		FOR UPDATE OF i SKIP LOCKED
	) AS sub;

	-- Statement 2: the queues and the names again, with a snapshot taken after the locks (see the Notes of the header).
	SELECT COALESCE(array_agg(i.instance_id ORDER BY i.instance_id), ARRAY[]::TEXT[])
	INTO v_ids
	FROM workflow.instances AS i
	WHERE i.hub = p_hub
		AND i.instance_id = ANY(v_locked_ids)
		AND ('*' = ANY(p_name_patterns) OR NOT EXISTS (
			SELECT 1
			FROM workflow.executions AS n
			WHERE n.hub = i.hub
				AND n.instance_id = i.instance_id
				AND workflow.fn_execution_allowed(p_name_patterns, n.name, n.instance_id) IS NOT TRUE
		))
		AND NOT EXISTS (SELECT 1 FROM workflow.messages AS m WHERE m.hub = i.hub AND m.target_instance_id = i.instance_id)
		AND NOT EXISTS (SELECT 1 FROM workflow.step_messages AS q WHERE q.hub = i.hub AND q.instance_id = i.instance_id);

	-- Statement 3: delete only the confirmed set, still under statement 1's row locks.
	WITH deleted_history AS (
		DELETE FROM workflow.history WHERE hub = p_hub AND instance_id = ANY(v_ids)
	),
	deleted_executions AS (
		DELETE FROM workflow.executions WHERE hub = p_hub AND instance_id = ANY(v_ids)
	),
	deleted_messages AS (
		DELETE FROM workflow.messages WHERE hub = p_hub AND target_instance_id = ANY(v_ids)
	),
	deleted_step_messages AS (
		DELETE FROM workflow.step_messages WHERE hub = p_hub AND instance_id = ANY(v_ids)
	),
	deleted_approvals AS (
		DELETE FROM workflow.approvals WHERE hub = p_hub AND instance_id = ANY(v_ids)
	),
	deleted_log_streams AS (
		DELETE FROM workflow.log_streams WHERE hub = p_hub AND instance_id = ANY(v_ids)
	),
	deleted_instances AS (
		DELETE FROM workflow.instances WHERE hub = p_hub AND instance_id = ANY(v_ids)
		RETURNING instance_id
	)
	SELECT COALESCE(array_agg(d.instance_id ORDER BY d.instance_id), ARRAY[]::TEXT[])
	INTO p_deleted_instance_ids
	FROM deleted_instances AS d;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_apply_entity_cleanup(TEXT, INTERVAL, INTEGER, TEXT[], TEXT[], TEXT[])
	IS 'Realizes IWorkflowEntityStore.ApplyEntityCleanupAsync: re-derives empty-entity candidates and deletes them, with everything they own, in one transaction. The predicate is that of fn_list_entities_for_cleanup''s empty branch, plus a lock_token IS NULL guard so that a claimed instance is never deleted. An entity another transaction holds is skipped, not waited for. p_instance_ids only narrows the candidates, and so does p_name_patterns: an entity with any execution that is not allowed is skipped, never deleted.';

-- ====================================================================================================
-- Ownership and privileges	:the routines this script creates
-- Purpose	:Gives each routine to goldbull_owner and revokes EXECUTE from PUBLIC. A recreated routine of the same
-- 			 signature keeps the grants it had.
-- ====================================================================================================
ALTER FUNCTION workflow.fn_list_entities_for_cleanup(TEXT, BOOLEAN, BOOLEAN, INTERVAL, INTEGER, TEXT, TEXT[]) OWNER TO goldbull_owner;
ALTER PROCEDURE workflow.sp_apply_entity_cleanup(TEXT, INTERVAL, INTEGER, TEXT[], TEXT[], TEXT[]) OWNER TO goldbull_owner;
REVOKE ALL ON FUNCTION workflow.fn_list_entities_for_cleanup(TEXT, BOOLEAN, BOOLEAN, INTERVAL, INTEGER, TEXT, TEXT[]) FROM PUBLIC;
REVOKE ALL ON PROCEDURE workflow.sp_apply_entity_cleanup(TEXT, INTERVAL, INTEGER, TEXT[], TEXT[], TEXT[]) FROM PUBLIC;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('workflow', 8, '00008-entity-cleanup-every-run.pgsql')
ON CONFLICT DO NOTHING;
