-- ====================================================================================================
-- Workflow Schema - Queuing under weighted order without a second write
-- Purpose:        Shortens the time a checkpoint holds the lock rows of its fairness keys, which the other checkpoints
--                 of those keys wait for. In a hub with weighted order and no cap, steps that name no limit are stored
--                 admitted at once instead of waiting and then being admitted in the same call. The rows end the same.
--                 Recreated: sp_queue_steps.
-- Lock order:    That of script 00011, unchanged.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 12 (script 00012-step-fairness.pgsql). Run it as a superuser, or as a role that is already a
--                 member of goldbull_owner. Deploy it before the store packages that require it.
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
		RAISE EXCEPTION 'Script workflow/00013-step-queue-direct.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (12, 13) THEN
		RAISE EXCEPTION 'Script workflow/00013-step-queue-direct.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Procedure	:workflow.sp_queue_steps
-- Purpose		:As in script 00012, and in a hub with weighted order and no cap, steps that name no limit are stored admitted
-- 				 and enter the ready set without a walk of admission, unless a step that waits may have to be admitted first.
-- Parameters:
-- 		p_hub, p_instance_id, p_execution_id	- The scheduling execution
-- 		p_payloads								- One serialized step each
-- 		p_available_ats							- When each is due; NULL for now
-- 		p_limit_names, p_limit_keys				- The limit of each and its key; NULL for none
-- 		p_priorities							- 1 High, 2 Normal, 3 Low; NULL for Normal
-- 		p_fairness_keys							- The fairness key of each; NULL for none
-- 		p_message_ids							- Returns the ids of the queued steps
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_queue_steps(
	p_hub				TEXT,
	p_instance_id		TEXT,
	p_execution_id		TEXT,
	p_payloads			TEXT[],
	p_available_ats		TIMESTAMPTZ[],
	p_limit_names		TEXT[],
	p_limit_keys		TEXT[],
	p_priorities		SMALLINT[],
	p_fairness_keys		TEXT[],
	INOUT p_message_ids	UUID[]	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_by_key		BOOLEAN;
	v_is_weighted	BOOLEAN;
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_tenants		TEXT[];
	v_admitted		INTEGER;
	v_has_caps		BOOLEAN;
	v_is_direct		BOOLEAN := FALSE;
	v_now			TIMESTAMPTZ;
BEGIN
	SELECT h.has_caps OR h.is_fairness_enabled, h.is_fairness_enabled, h.has_caps
	INTO v_by_key, v_is_weighted, v_has_caps
	FROM workflow.hubs AS h
	WHERE h.name = p_hub;

	v_by_key := COALESCE(v_by_key, FALSE);

	SELECT array_agg(u.limit_name), array_agg(COALESCE(u.limit_key, ''))
	INTO v_limit_names, v_limit_keys
	FROM unnest(p_limit_names, p_limit_keys) AS u(limit_name, limit_key)
	WHERE u.limit_name IS NOT NULL;

	IF v_by_key THEN
		v_tenants := ARRAY(
			SELECT DISTINCT COALESCE(u.fairness_key, '')
			FROM unnest(p_payloads, p_fairness_keys) AS u(payload, fairness_key)
			WHERE u.payload IS NOT NULL
		);
	END IF;

	-- Every key of the call in one ordered pass, before any step row.
	CALL workflow.sp_lock_admission_keys(p_hub, v_tenants, v_limit_names, v_limit_keys);

	-- Without a cap or a named limit nothing can hold a step of this call back, so admission has only these two things
	-- left to do: place a waiting step that came due and admit a waiting step of these keys. With neither, the steps are
	-- stored admitted, which spares the rows a second write and the call the walk of admission.
	IF v_is_weighted AND NOT v_has_caps AND v_limit_names IS NULL THEN
		v_now := clock_timestamp();
		-- The tag and 'infinity' are written out, or the planner could not use the partial indexes.
		v_is_direct := NOT EXISTS (
			SELECT 1
			FROM workflow.step_messages AS s
			WHERE s.hub = p_hub AND s.visible_at = 'infinity' AND s.fair_tag = 9223372036854775807 AND s.available_at <= v_now
		) AND NOT EXISTS (
			SELECT 1
			FROM workflow.step_messages AS s
			WHERE s.hub = p_hub AND s.limit_name IS NULL AND s.limit_key = '' AND s.fairness_key = ANY(v_tenants)
				AND s.visible_at = 'infinity'
		);
	END IF;

	WITH inserted AS (
		INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload, available_at, visible_at, created_at,
			limit_name, limit_key, priority, fairness_key)
		SELECT p_hub, p_instance_id, p_execution_id, u.payload, COALESCE(u.avail, CURRENT_TIMESTAMP),
			CASE WHEN (v_by_key AND NOT v_is_direct) OR u.limit_name IS NOT NULL THEN 'infinity'::TIMESTAMPTZ ELSE COALESCE(u.avail, CURRENT_TIMESTAMP) END,
			-- The steps of one call arrive in the order given.
			CURRENT_TIMESTAMP + (u.ord - 1) * INTERVAL '1 microsecond',
			u.limit_name, CASE WHEN u.limit_name IS NULL THEN '' ELSE COALESCE(u.limit_key, '') END,
			COALESCE(u.priority, 2), COALESCE(u.fairness_key, '')
		FROM unnest(p_payloads, p_available_ats, p_limit_names, p_limit_keys, p_priorities, p_fairness_keys)
			WITH ORDINALITY AS u(payload, avail, limit_name, limit_key, priority, fairness_key, ord)
		ORDER BY u.ord
		RETURNING message_id
	)
	SELECT COALESCE(array_agg(i.message_id), ARRAY[]::UUID[]) INTO p_message_ids FROM inserted AS i;

	IF v_is_weighted THEN
		CALL workflow.sp_tag_steps(p_hub, p_message_ids);
	END IF;

	IF v_is_direct THEN
		CALL workflow.sp_enter_ready_set(p_hub, p_message_ids, clock_timestamp());
	ELSIF v_by_key OR v_limit_names IS NOT NULL THEN
		CALL workflow.sp_admit_steps(p_hub, v_limit_names, v_limit_keys, v_tenants, v_admitted);
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_queue_steps(TEXT, TEXT, TEXT, TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], SMALLINT[], TEXT[], UUID[])
	IS 'Internal: queues the steps of one turn, tags them in a hub with weighted order, and admits under the lock rows of their keys those that a limit, a cap or weighted order applies to. In a hub with weighted order and no cap, steps of a call that names no limit are stored admitted, unless a waiting step may have to be placed or admitted first.';

-- ====================================================================================================
-- Ownership	:The recreated routine keeps its owner and grants.
-- ====================================================================================================

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('workflow', 13, '00013-step-queue-direct.pgsql')
ON CONFLICT DO NOTHING;
