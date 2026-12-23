-- ====================================================================================================
-- Workflow Schema - Signals After Commit
-- Purpose:        Lets the seven routines that signal inside their transaction return their change-feed payloads
--                 instead, so that a store can send its signals after the commit. fn_claim_step takes a trailing
--                 p_signal (default TRUE; FALSE sends nothing). The six procedures take a trailing INOUT
--                 p_change_payloads (default NULL). NULL keeps the behavior of script 00001: the routine signals
--                 inside the transaction. A non-NULL array makes it send nothing, the work channels included, and
--                 return the change payloads in it: for sp_create_workflow, sp_complete_step, sp_abandon_step and
--                 sp_resolve_approval at most one; for sp_checkpoint_workflow its own and one for each instance it
--                 created; for sp_send_messages one for each instance it created. The work-available channels carry
--                 only the instance a worker should look at, which the caller already knows.
--                 Each routine is created under its new signature, the EXECUTE grants of the old one are copied to it,
--                 and the old one is dropped, so a caller that stops at the old last parameter still binds.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 1 (script 00001-baseline.pgsql). Run it as a superuser, or as a role that is already a member
--                 of goldbull_owner. Deploy it before the store packages that require it.
-- Last Updated:   2026-12-22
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
		RAISE EXCEPTION 'Script workflow/00002-signals-after-commit.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (1, 2) THEN
		RAISE EXCEPTION 'Script workflow/00002-signals-after-commit.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Routines
-- ====================================================================================================
-- Each routine below is the one of script 00001 with its trailing parameter. The grants are copied and the old
-- signature is dropped after all seven exist.

-- ====================================================================================================
-- Function	:workflow.fn_claim_step
-- Purpose	:Claims one ready step message. The trailing p_signal (default TRUE) keeps the signal of script 00001; FALSE sends none.
-- Notes	:The body is the one of script 00001; only the signal is changed. NULL, or no argument, keeps script 00001's signaling.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_claim_step(
	p_hub				TEXT,
	p_locked_by			TEXT,
	p_lease_duration	INTERVAL,
	p_signal			BOOLEAN		DEFAULT TRUE
)
RETURNS TABLE (
	message_id		UUID,
	instance_id		TEXT,
	execution_id	TEXT,
	lock_token		UUID,
	locked_until	TIMESTAMPTZ,
	dequeue_count	INTEGER,
	payload			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_message_id	UUID;
	v_instance_id	TEXT;
	v_execution_id	TEXT;
	v_payload		TEXT;
	v_lock_token	UUID := public.uuid_generate_v4();
	v_locked_until	TIMESTAMPTZ := CURRENT_TIMESTAMP + p_lease_duration;
	v_dequeue_count	INTEGER;
BEGIN
	IF p_lease_duration IS NULL OR p_lease_duration <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_lease_duration must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	SELECT am.message_id INTO v_message_id
	FROM workflow.step_messages am
	WHERE am.hub = p_hub AND am.visible_at <= CURRENT_TIMESTAMP
	ORDER BY am.visible_at
	FOR UPDATE SKIP LOCKED
	LIMIT 1;

	IF v_message_id IS NULL THEN
		RETURN;
	END IF;

	UPDATE workflow.step_messages AS upd
	SET lock_token = v_lock_token,
		locked_by = p_locked_by,
		locked_until = v_locked_until,
		visible_at = v_locked_until,
		dequeue_count = upd.dequeue_count + 1
	WHERE upd.hub = p_hub AND upd.message_id = v_message_id
	RETURNING upd.instance_id, upd.execution_id, upd.payload, upd.dequeue_count
	INTO v_instance_id, v_execution_id, v_payload, v_dequeue_count;

	-- Signal the change feed: the step reads as running from here. The v_ variables, not the output columns of the
	-- same names, which are assigned below. A caller that sends its own signals after the commit passes FALSE.
	IF COALESCE(p_signal, TRUE) THEN
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_instance_id, v_execution_id, 'StepClaimed'));
	END IF;

	message_id := v_message_id;
	instance_id := v_instance_id;
	execution_id := v_execution_id;
	lock_token := v_lock_token;
	locked_until := v_locked_until;
	dequeue_count := v_dequeue_count;
	payload := v_payload;

	RETURN NEXT;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_claim_step(TEXT, TEXT, INTERVAL, BOOLEAN)
	IS 'Claim routine (see "Claim and Dequeue Routines" above): claims one ready step message atomically, writing only lease/ownership columns, and signals the hub''s change feed that the step is running. Signals inside the claim''s transaction unless p_signal is FALSE, for a caller that signals after the commit.';

-- ====================================================================================================
-- Procedure	:workflow.sp_checkpoint_workflow
-- Purpose	:Applies one workflow turn. The trailing INOUT p_change_payloads returns this instance's payload and one for each created instance.
-- Notes	:The body is the one of script 00001; only the signal is changed. NULL, or no argument, keeps script 00001's signaling.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_checkpoint_workflow(
	p_hub										TEXT,
	p_instance_id								TEXT,
	p_execution_id								TEXT,
	p_execution_created_at						TIMESTAMPTZ,
	p_lock_token								UUID,
	p_history_sequence_numbers					BIGINT[],
	p_history_payloads							TEXT[],
	p_consumed_message_ids						UUID[],
	p_workflow_target_instance_ids				TEXT[],
	p_workflow_payloads							TEXT[],
	p_workflow_available_ats					TIMESTAMPTZ[],
	p_workflow_bootstrap_execution_ids			TEXT[],
	p_workflow_bootstrap_execution_created_ats	TIMESTAMPTZ[],
	p_workflow_bootstrap_names					TEXT[],
	p_workflow_bootstrap_versions				TEXT[],
	p_workflow_revives_terminal_instance		BOOLEAN[],
	p_timer_target_instance_ids					TEXT[],
	p_timer_payloads							TEXT[],
	p_timer_available_ats						TIMESTAMPTZ[],
	p_step_payloads								TEXT[],
	p_step_available_ats						TIMESTAMPTZ[],
	p_name										TEXT,
	p_version									TEXT,
	p_run_status								TEXT,
	p_input										TEXT,
	p_output									TEXT,
	p_custom_status								TEXT,
	p_failure_details							TEXT,
	p_tags										JSONB,
	p_parent_instance_id						TEXT,
	p_parent_execution_id						TEXT,
	p_parent_task_scheduled_id					INTEGER,
	p_scheduled_start_time						TIMESTAMPTZ,
	p_completed_time							TIMESTAMPTZ,
	p_size_bytes								BIGINT,
	p_compressed_size_bytes						BIGINT,
	p_generation								INTEGER,
	p_previous_execution_id						TEXT			DEFAULT NULL,
	p_previous_execution_created_at				TIMESTAMPTZ		DEFAULT NULL,
	p_approval_ids								TEXT[]			DEFAULT NULL,
	p_approval_execution_ids					TEXT[]			DEFAULT NULL,
	p_approval_task_scheduled_ids				INTEGER[]		DEFAULT NULL,
	p_approval_group_names						TEXT[]			DEFAULT NULL,
	p_approval_descriptions						TEXT[]			DEFAULT NULL,
	p_approval_requested_ats					TIMESTAMPTZ[]	DEFAULT NULL,
	p_approval_expires_ats						TIMESTAMPTZ[]	DEFAULT NULL,
	p_approval_timeout_payloads					TEXT[]			DEFAULT NULL,
	p_approval_timeout_available_ats			TIMESTAMPTZ[]	DEFAULT NULL,
	p_closed_approval_ids						TEXT[]			DEFAULT NULL,
	p_workflow_revives_for_rerun				BOOLEAN[]		DEFAULT NULL,
	p_pending_events							TEXT[]			DEFAULT NULL,
	p_workflow_bootstrap_is_hidden				BOOLEAN[]		DEFAULT NULL,
	p_workflow_bootstrap_parent_instance_ids	TEXT[]			DEFAULT NULL,
	p_workflow_bootstrap_parent_execution_ids	TEXT[]			DEFAULT NULL,
	p_workflow_bootstrap_parent_task_ids		INTEGER[]		DEFAULT NULL,
	INOUT p_change_payloads						TEXT[]			DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_current_lock_token		UUID;
	v_previous_run_status		TEXT;
	v_new_run_status			TEXT;
	v_next_pending_at			TIMESTAMPTZ;
	v_next_revival_at			TIMESTAMPTZ;
	v_is_entity					BOOLEAN := (p_instance_id LIKE '@%@%');
	v_is_hidden					BOOLEAN;
	v_timed_out_approval_ids	TEXT[];
	v_consumed_count			BIGINT;
	v_opened_approval_ids		TEXT[];
	v_left_behind_approval_ids	TEXT[];
	v_created_payloads			TEXT[];
	v_created_instance_ids		TEXT[];
	v_created_payload			TEXT;
	v_bootstrap_targets			TEXT[];
	v_key						TEXT;
	v_key_count					INTEGER := 0;
	v_held						TEXT[] := ARRAY[]::TEXT[];
	v_attempt					INTEGER;
	v_new_execution_id			TEXT;
	v_created_keys				TEXT[] := ARRAY[]::TEXT[];
	v_created_execution_ids		TEXT[] := ARRAY[]::TEXT[];
	v_late						TEXT[];
	v_error						TEXT;
	v_failed_attempts			INTEGER := 0;
	v_max_attempts				CONSTANT INTEGER := 5;
BEGIN
	-- A claim always carries a token. Without one the fence below would accept any instance that nobody has claimed.
	IF p_lock_token IS NULL THEN
		RAISE EXCEPTION 'A lock token is required to checkpoint workflow instance % in hub %.', p_instance_id, p_hub
			USING ERRCODE = 'DT001';
	END IF;

	v_bootstrap_targets := ARRAY(
		SELECT u.target
		FROM unnest(p_workflow_target_instance_ids, p_workflow_bootstrap_execution_ids) AS u(target, bootstrap_execution_id)
		WHERE u.bootstrap_execution_id IS NOT NULL
	);

	-- The attempt. Everything from the fence to the last UPDATE runs in a block with an exception handler, which PostgreSQL
	-- runs in a subtransaction. A late key (the catch-up below, or the insert of the pass that keeps losing) ends the
	-- attempt with SQLSTATE 40001 and a message that begins 'late key'. The handler discards the attempt, which releases
	-- every row it wrote and every lock it took, this instance's row included, so the repeat starts holding nothing and
	-- waits for the keys in ascending order, as safely as the first attempt did; it finds the late key at its place and
	-- checks the fence again. At most five attempts are made, and the fifth that ends in a late key re-raises that error:
	-- the call applies nothing, and the store reports it as transient. Only a 40001 whose message begins 'late key' is
	-- repeated; every other error, a fence failure, another 40001 and a deadlock included, is re-raised unchanged.
	-- PL/pgSQL variables are not rolled back with a subtransaction, so every variable the attempt assigns is reset at its
	-- top. The NOTIFY calls are after the loop, so that only the attempt that succeeded signals.
	<<retry_loop>>
	LOOP
		BEGIN
			v_current_lock_token := NULL;
			v_previous_run_status := NULL;
			v_new_run_status := NULL;
			v_next_pending_at := NULL;
			v_next_revival_at := NULL;
			v_is_hidden := NULL;
			v_timed_out_approval_ids := NULL;
			v_consumed_count := NULL;
			v_opened_approval_ids := NULL;
			v_left_behind_approval_ids := NULL;
			v_created_payloads := NULL;
			v_created_instance_ids := NULL;
			v_key_count := 0;
			v_held := ARRAY[]::TEXT[];
			v_attempt := 0;
			v_new_execution_id := NULL;
			v_created_keys := ARRAY[]::TEXT[];
			v_created_execution_ids := ARRAY[]::TEXT[];
			v_late := NULL;

			-- Fence first: before any history/state/queue effect (see the header comment above). It is checked at this
			-- instance's own place in the pass below, which takes the instances row of this instance and of every instance a
			-- workflow or timer message targets, once each, in ascending instance_id order, before anything else is written
			-- (see the Notes of the header). The cursor's order IS the lock order, whatever plan the statements below take.
			-- At each key exactly one of three things happens: the row that exists is locked (this instance's own row FOR
			-- UPDATE, every other row FOR NO KEY UPDATE, the lock the visibility UPDATE below takes on it); or the key is
			-- absent, a message of this call starts it, and the row is inserted here, at its place in the order (a call that
			-- starts two instances inserts them in this order, which is what keeps two such calls from waiting for each other
			-- inside the unique index); or the key is absent and not this call's to create, and nothing is done. An insert
			-- that lost the race to another transaction's insert of the same key waited for that transaction, so it has
			-- finished: the loop then locks the row it left, still at this position. Where a key is sent twice, the first
			-- message that carries a bootstrap is the one that creates it. An entity target is locked like any other, so that
			-- a signal to an empty entity is serialized against sp_apply_entity_cleanup (its FOR UPDATE conflicts with this
			-- lock), which would otherwise be free to delete the entity under the message queued for it.
			<<key_loop>>
			FOR v_key IN
				SELECT s.key_id
				FROM (
					SELECT p_instance_id AS key_id
					UNION
					SELECT t.target FROM unnest(p_workflow_target_instance_ids) AS t(target) WHERE t.target IS NOT NULL
					UNION
					SELECT t.target FROM unnest(p_timer_target_instance_ids) AS t(target) WHERE t.target IS NOT NULL
				) AS s
				ORDER BY s.key_id
			LOOP
				v_key_count := v_key_count + 1;

				IF v_key = p_instance_id THEN
					SELECT lock_token, run_status, is_hidden INTO v_current_lock_token, v_previous_run_status, v_is_hidden
					FROM workflow.instances
					WHERE hub = p_hub AND instance_id = p_instance_id
					FOR UPDATE;

					IF NOT FOUND THEN
						RAISE EXCEPTION 'No workflow instance % found in hub %.', p_instance_id, p_hub
							USING ERRCODE = 'raise_exception';
					END IF;

					IF v_current_lock_token IS DISTINCT FROM p_lock_token THEN
						RAISE EXCEPTION 'Lock token mismatch for workflow instance % in hub %.', p_instance_id, p_hub
							USING ERRCODE = 'DT001';
					END IF;

					v_held := array_append(v_held, v_key);
					CONTINUE key_loop;
				END IF;

				v_attempt := 0;
				<<attempt_loop>>
				LOOP
					PERFORM 1 FROM workflow.instances i WHERE i.hub = p_hub AND i.instance_id = v_key FOR NO KEY UPDATE;

					IF FOUND THEN
						v_held := array_append(v_held, v_key);
						EXIT attempt_loop;
					END IF;

					-- Absent, and no message of this call starts it: its message is queued all the same, and there is nothing
					-- to lock.
					IF NOT (v_key = ANY(v_bootstrap_targets)) THEN
						EXIT attempt_loop;
					END IF;

					-- Absent and this call's to create, but the insert has lost three times to a row that was gone again when
					-- the loop looked for it: the key is neither held nor absent for good, and this call must not go on as if it
					-- were, so the attempt fails like a late key: it is repeated, and the fifth time the call is aborted.
					IF v_attempt >= 3 THEN
						RAISE EXCEPTION 'late key: an instance this call must create was created and removed by other transactions again and again; nothing was applied, repeat the call.'
							USING ERRCODE = '40001';
					END IF;

					-- pending_at/visible_at are left NULL here; the visibility recompute below (which runs for every
					-- workflow/timer target, bootstrapped or not) sets them from the message's own available_at.
					INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden)
					SELECT p_hub, b.target, b.bootstrap_execution_id, b.bootstrap_execution_created_at, 'Pending', COALESCE(b.bootstrap_is_hidden, FALSE)
					FROM (
						SELECT u.target, u.bootstrap_execution_id, u.bootstrap_execution_created_at, u.bootstrap_is_hidden
						FROM unnest(p_workflow_target_instance_ids, p_workflow_bootstrap_execution_ids, p_workflow_bootstrap_execution_created_ats, p_workflow_bootstrap_is_hidden)
							WITH ORDINALITY AS u(target, bootstrap_execution_id, bootstrap_execution_created_at, bootstrap_is_hidden, ord)
						WHERE u.target = v_key AND u.bootstrap_execution_id IS NOT NULL
						ORDER BY u.ord
						LIMIT 1
					) AS b
					WHERE TRUE
					ON CONFLICT (hub, instance_id) DO NOTHING
					RETURNING current_execution_id INTO v_new_execution_id;

					IF FOUND THEN
						v_held := array_append(v_held, v_key);
						v_created_keys := array_append(v_created_keys, v_key);
						v_created_execution_ids := array_append(v_created_execution_ids, v_new_execution_id);
						EXIT attempt_loop;
					END IF;

					v_attempt := v_attempt + 1;
				END LOOP attempt_loop;
			END LOOP key_loop;

			-- History append, idempotent on (instance_id, execution_id, sequence_number).
			INSERT INTO workflow.history (hub, instance_id, execution_id, sequence_number, execution_created_at, payload)
			SELECT p_hub, p_instance_id, p_execution_id, u.seq, p_execution_created_at, u.payload
			FROM unnest(p_history_sequence_numbers, p_history_payloads) AS u(seq, payload)
			ON CONFLICT (hub, instance_id, execution_id, sequence_number, execution_created_at) DO NOTHING;

			-- Execution state upsert — SKIPPED ENTIRELY when the caller published no state.
			--
			-- IWorkflowStore.CheckpointWorkflowAsync documents a NULL state as "consume and enqueue, but publish
			-- nothing": apply the message and history effects and leave the instance's visible state exactly as it
			-- was. It is not a rare case — the engine takes it whenever it discards a batch whose history is corrupt
			-- or whose instance has been purged, and the entity dispatcher takes it when it parks an instance it
			-- cannot resolve, unless a lock release in the batch ends the lock. All of those must still consume their
			-- messages, or the same batch is redelivered forever.
			--
			-- Without this gate the adapter's NULLs reach columns declared NOT NULL (executions.name,
			-- executions.run_status, instances.run_status) and the call raises 23502. That error is not retryable, so
			-- the dispatcher abandons; abandoning resets visible_at to the instance's oldest pending message, which
			-- fn_claim_workflow orders by — so the failing instance sorts FIRST on every subsequent claim and starves
			-- the pool it belongs to. The discard path exists to end a redelivery loop, and would instead have been
			-- one.
			--
			-- The row usually exists already, so the conflict branch is where an execution's first state lands: a client
			-- start (sp_create_workflow) creates it without input or the parent linkage, and a sub-workflow bootstrap
			-- (below) creates it without input and with the parent its message names, which the execution's own first
			-- checkpoint knows better. input is filled when still NULL and never overwritten: what an execution started
			-- with cannot change (an entity's state rotates into a NEW execution for that reason). The parent is replaced
			-- only while the execution is still 'Pending', that is by the first checkpoint, and only by a checkpoint that
			-- names a parent instance; the three columns follow that one test together, so they cannot come from two
			-- different parents. Otherwise a parent column that is NULL is filled and one that is set is kept, so a
			-- checkpoint that carries none (the poison-claim path) leaves the persisted values alone.
			IF p_run_status IS NOT NULL THEN
			INSERT INTO workflow.executions AS e (
				hub, instance_id, execution_id, execution_created_at, name, version, run_status,
				input, output, custom_status, failure_details, tags,
				parent_instance_id, parent_execution_id, parent_task_scheduled_id,
				scheduled_start_time, completed_time, size_bytes, compressed_size_bytes, generation,
				last_updated_at, updated_by, pending_events, is_hidden
			)
			VALUES (
				p_hub, p_instance_id, p_execution_id, p_execution_created_at, p_name, p_version, p_run_status,
				p_input, p_output, p_custom_status, p_failure_details, COALESCE(p_tags, '{}'::JSONB),
				p_parent_instance_id, p_parent_execution_id, p_parent_task_scheduled_id,
				p_scheduled_start_time, p_completed_time, p_size_bytes, p_compressed_size_bytes, p_generation,
				CURRENT_TIMESTAMP, core.get_actor(), p_pending_events, v_is_hidden
			)
			ON CONFLICT (hub, instance_id, execution_id, execution_created_at)
			DO UPDATE SET
				run_status = EXCLUDED.run_status,
				input = COALESCE(e.input, EXCLUDED.input),
				parent_instance_id = CASE WHEN e.run_status = 'Pending' AND EXCLUDED.parent_instance_id IS NOT NULL
					THEN EXCLUDED.parent_instance_id ELSE COALESCE(e.parent_instance_id, EXCLUDED.parent_instance_id) END,
				parent_execution_id = CASE WHEN e.run_status = 'Pending' AND EXCLUDED.parent_instance_id IS NOT NULL
					THEN EXCLUDED.parent_execution_id ELSE COALESCE(e.parent_execution_id, EXCLUDED.parent_execution_id) END,
				parent_task_scheduled_id = CASE WHEN e.run_status = 'Pending' AND EXCLUDED.parent_instance_id IS NOT NULL
					THEN EXCLUDED.parent_task_scheduled_id ELSE COALESCE(e.parent_task_scheduled_id, EXCLUDED.parent_task_scheduled_id) END,
				output = EXCLUDED.output,
				custom_status = EXCLUDED.custom_status,
				failure_details = EXCLUDED.failure_details,
				tags = EXCLUDED.tags,
				completed_time = EXCLUDED.completed_time,
				size_bytes = EXCLUDED.size_bytes,
				compressed_size_bytes = EXCLUDED.compressed_size_bytes,
				generation = EXCLUDED.generation,
				last_updated_at = CURRENT_TIMESTAMP,
				updated_by = core.get_actor(),
				pending_events = EXCLUDED.pending_events;
			END IF;

			-- Consumed inbox messages, of this instance only. One carrying an approval_id is an approval's timeout, and consuming
			-- it is what records that approval as timed out, and queues the Closed notice that tells the gate so — first, so that
			-- nothing below closes it instead. Every id passed must have been there: a turn that consumed a message this instance
			-- does not hold has nothing it can safely commit.
			WITH consumed AS (
				DELETE FROM workflow.messages
				WHERE hub = p_hub AND message_id = ANY(p_consumed_message_ids) AND target_instance_id = p_instance_id
				RETURNING approval_id
			)
			SELECT count(*), array_agg(c.approval_id) FILTER (WHERE c.approval_id IS NOT NULL)
			INTO v_consumed_count, v_timed_out_approval_ids
			FROM consumed c;

			IF v_consumed_count <> (SELECT count(DISTINCT u.message_id) FROM unnest(p_consumed_message_ids) AS u(message_id)) THEN
				RAISE EXCEPTION 'p_consumed_message_ids names a message that is not in the inbox of workflow instance % in hub %.', p_instance_id, p_hub
					USING ERRCODE = 'invalid_parameter_value';
			END IF;

			CALL workflow.sp_complete_approvals(p_hub, p_instance_id, v_timed_out_approval_ids, 'TimedOut');

			-- The executions rows and the change-feed payloads of the targets this call bootstrapped, whose instances rows the
			-- pass above inserted (see the header comment above; a no-op for a target that already existed, which the pass
			-- locked and did not insert). They are driven off what the instances inserts ACTUALLY created, not off the caller's
			-- array. executions' own ON CONFLICT cannot serve as the gate: the conflict target includes execution_id, and a
			-- bootstrap execution id is freshly minted per message, so it never collides. Signalling an ALREADY EXISTING
			-- instance, as every entity signal after the first does since the sender cannot know whether the target exists,
			-- would otherwise no-op on instances but still insert a run_status='Pending' executions row that nothing points at,
			-- nothing completes and nothing deletes. Beyond the junk row itself, that is a retention leak:
			-- fn_list_droppable_partitions refuses any partition holding a non-terminal execution, so one orphan pins its
			-- month's executions and history partitions for the life of the deployment. The execution id and time each row
			-- carries are those of the message whose bootstrap created the instance, and so is the parent: each of the three
			-- parent columns reads its own array at that message's position, so a shorter array gives NULL for the elements it
			-- lacks and never moves the others.
			IF cardinality(v_created_keys) > 0 THEN
				WITH created AS (
					INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, version, run_status, tags, is_hidden,
						parent_instance_id, parent_execution_id, parent_task_scheduled_id)
					SELECT DISTINCT p_hub, k.key_id, k.exec_id, u.bootstrap_execution_created_at, u.bootstrap_name, u.bootstrap_version, 'Pending', '{}'::JSONB, i.is_hidden,
						u.bootstrap_parent_instance_id, u.bootstrap_parent_execution_id, u.bootstrap_parent_task_id
					FROM unnest(v_created_keys, v_created_execution_ids) AS k(key_id, exec_id)
					JOIN workflow.instances AS i ON i.hub = p_hub AND i.instance_id = k.key_id
					JOIN unnest(p_workflow_target_instance_ids, p_workflow_bootstrap_execution_ids, p_workflow_bootstrap_execution_created_ats,
								p_workflow_bootstrap_names, p_workflow_bootstrap_versions,
								p_workflow_bootstrap_parent_instance_ids, p_workflow_bootstrap_parent_execution_ids, p_workflow_bootstrap_parent_task_ids)
						AS u(target, bootstrap_execution_id, bootstrap_execution_created_at, bootstrap_name, bootstrap_version,
							bootstrap_parent_instance_id, bootstrap_parent_execution_id, bootstrap_parent_task_id)
						ON u.target = k.key_id AND u.bootstrap_execution_id = k.exec_id
					ON CONFLICT (hub, instance_id, execution_id, execution_created_at) DO NOTHING
					RETURNING instance_id, execution_id
				)
				SELECT array_agg(workflow.fn_change_payload(c.instance_id, c.execution_id, 'Created')), array_agg(c.instance_id)
				INTO v_created_payloads, v_created_instance_ids
				FROM created c;
			END IF;

			-- Whatever was sent to an ID this call has just created, while no instance had it, is still in messages: a send to an
			-- id with no row queues all the same. v_created_instance_ids holds only the IDs whose instances row THIS call inserted
			-- (ON CONFLICT DO NOTHING suppresses the RETURNING row of one that already existed), so nothing is removed from an
			-- instance that was there before. A message due no later than this call's start message for the ID is older than
			-- it and would be claimed ahead of it. One that falls due later stays: it is delivered after the start message. The
			-- start message is due at GREATEST(its available_at, now), as sp_create_workflow's start message is; where one call
			-- starts the same ID more than once, the earliest decides, since that is the one the claim delivers first. An entity
			-- id loses nothing: its first message is a signal, not a start. This is a statement of its own, after the bootstrap
			-- and before the messages of this call are inserted below, so it can never remove one of them.
			IF v_created_instance_ids IS NOT NULL THEN
				DELETE FROM workflow.messages AS m
				USING (
					SELECT u.target, min(GREATEST(COALESCE(u.avail, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP)) AS start_at
					FROM unnest(p_workflow_target_instance_ids, p_workflow_available_ats, p_workflow_bootstrap_execution_ids)
						AS u(target, avail, bootstrap_execution_id)
					WHERE u.bootstrap_execution_id IS NOT NULL AND u.target NOT LIKE '@%@%' AND u.target = ANY(v_created_instance_ids)
					GROUP BY u.target
				) AS s
				WHERE m.hub = p_hub AND m.target_instance_id = s.target AND m.available_at <= s.start_at;
			END IF;

			-- Outbound workflow + timer messages (both land in the inbox table; a future available_at is a timer).
			--
			-- The workflow branch clamps available_at no earlier than the target's own scheduled_start_time — mirrors
			-- sp_send_messages's identical clamp and exists for the identical reason: without it, a workflow message this
			-- checkpoint sends to an OTHER, still-Pending scheduled instance (a sub-workflow creation, an entity signal)
			-- could sort ahead of that instance's own start message once its visible_at hold lifts, so that the instance
			-- would not open with its start message (WorkflowDispatcher.Reconcile copes, but the order is the store's to
			-- keep) — see that procedure's comment for the full mechanics. The timer branch is left unclamped: a durable timer always targets this
			-- checkpoint's own instance (see the later visibility recompute's own comment), which is necessarily already
			-- started to have reached a checkpoint at all, so its scheduled_start_time is always already in the past.
			--
			-- The messages are inserted in the order of the arrays, workflow messages first, so that message_sequence keeps
			-- the order the turn sent them in. The ORDER BY is on the outer query, and the identity value is taken per row
			-- from its sorted output.
			INSERT INTO workflow.messages (hub, target_instance_id, payload, available_at, revives_terminal_instance, revives_for_rerun)
			SELECT p_hub, q.target, q.payload, q.available_at, q.revives_failed, q.revives_rerun
			FROM (
				SELECT 1 AS list, u.ord, u.target, u.payload,
					GREATEST(COALESCE(u.avail, CURRENT_TIMESTAMP), COALESCE(e.scheduled_start_time, to_timestamp(0))) AS available_at,
					COALESCE(u.revives_failed, FALSE) AS revives_failed, COALESCE(u.revives_rerun, FALSE) AS revives_rerun
				FROM unnest(p_workflow_target_instance_ids, p_workflow_payloads, p_workflow_available_ats, p_workflow_revives_terminal_instance, p_workflow_revives_for_rerun)
					WITH ORDINALITY AS u(target, payload, avail, revives_failed, revives_rerun, ord)
				LEFT JOIN workflow.instances AS tgt ON tgt.hub = p_hub AND tgt.instance_id = u.target
				LEFT JOIN workflow.executions AS e ON e.hub = p_hub AND e.instance_id = tgt.instance_id
					AND e.execution_id = tgt.current_execution_id AND e.execution_created_at = tgt.current_execution_created_at
				UNION ALL
				SELECT 2, u.ord, u.target, u.payload, COALESCE(u.avail, CURRENT_TIMESTAMP), FALSE, FALSE
				FROM unnest(p_timer_target_instance_ids, p_timer_payloads, p_timer_available_ats)
					WITH ORDINALITY AS u(target, payload, avail, ord)
			) AS q
			ORDER BY q.list, q.ord;

			-- Scheduled steps (always target this checkpoint's own instance/execution).
			INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload, available_at, visible_at)
			SELECT p_hub, p_instance_id, p_execution_id, u.payload, COALESCE(u.avail, CURRENT_TIMESTAMP), COALESCE(u.avail, CURRENT_TIMESTAMP)
			FROM unnest(p_step_payloads, p_step_available_ats) AS u(payload, avail);

			-- Approvals this turn opens. Keyed on the approval ID, so one already held opens nothing; the timeout message and
			-- the notice follow only what was actually inserted. Both land before this instance's visibility is recomputed
			-- below, which is what makes the timeout claimable when it falls due.
			WITH opened AS (
				INSERT INTO workflow.approvals (hub, approval_id, instance_id, execution_id, task_scheduled_id, group_name, description, requested_at, expires_at)
				SELECT p_hub, u.opening_id, p_instance_id, u.asking_execution_id, u.task_id, u.group_name, u.description, u.requested_at, u.expires_at
				FROM unnest(p_approval_ids, p_approval_execution_ids, p_approval_task_scheduled_ids, p_approval_group_names,
						p_approval_descriptions, p_approval_requested_ats, p_approval_expires_ats)
					AS u(opening_id, asking_execution_id, task_id, group_name, description, requested_at, expires_at)
				ON CONFLICT (hub, approval_id) DO NOTHING
				RETURNING approval_id
			)
			SELECT array_agg(o.approval_id) INTO v_opened_approval_ids FROM opened o;

			INSERT INTO workflow.messages (hub, target_instance_id, payload, available_at, approval_id)
			SELECT p_hub, p_instance_id, u.payload, COALESCE(u.avail, CURRENT_TIMESTAMP), u.opening_id
			FROM unnest(p_approval_ids, p_approval_timeout_payloads, p_approval_timeout_available_ats)
				WITH ORDINALITY AS u(opening_id, payload, avail, ord)
			WHERE u.opening_id = ANY(v_opened_approval_ids)
			ORDER BY u.ord;

			INSERT INTO workflow.approval_notices (hub, approval_id, kind)
			SELECT p_hub, u.opened_id, 'Opened'
			FROM unnest(v_opened_approval_ids) AS u(opened_id);

			-- Approvals this turn withdraws.
			CALL workflow.sp_complete_approvals(p_hub, p_instance_id, p_closed_approval_ids, 'Closed');

			-- An execution that ends, by whatever route, leaves nothing pending but what this same checkpoint opens. The engine
			-- names those it can, but names none when it fails an instance whose history it cannot read. A suspended instance
			-- keeps its approvals.
			IF p_previous_execution_id IS NOT NULL OR p_run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated') THEN
				SELECT array_agg(a.approval_id) INTO v_left_behind_approval_ids
				FROM workflow.approvals a
				WHERE a.hub = p_hub AND a.instance_id = p_instance_id AND a.status = 'Pending'
					AND a.approval_id <> ALL(COALESCE(p_approval_ids, ARRAY[]::TEXT[]));

				CALL workflow.sp_complete_approvals(p_hub, p_instance_id, v_left_behind_approval_ids, 'Closed');
			END IF;

			-- A key that was absent at its place in the pass and exists now appeared while the pass waited for a larger key: a
			-- concurrent create or bootstrap committed it, after this checkpoint queued its message. The visibility recompute
			-- below is how an instance that exists learns of that message, so the key cannot be skipped; and waiting for its
			-- lock, in plan order, while this call holds larger keys, is the one thing that could still close a cycle. It is
			-- therefore locked NOWAIT. When another transaction holds it, the attempt fails with SQLSTATE 40001 and a message
			-- that begins 'late key': the procedure discards it and repeats itself (see the attempt above), which then finds the
			-- key at its place, and only the fifth failure aborts the call, applying nothing (a transient failure, which the
			-- store reports as such, and the engine runs the turn again). The block runs only when some key was not held, since
			-- an exception block costs a subtransaction.
			IF cardinality(v_held) < v_key_count THEN
				BEGIN
					SELECT COALESCE(array_agg(s.instance_id), ARRAY[]::TEXT[])
					INTO v_late
					FROM (
						SELECT i.instance_id
						FROM workflow.instances i
						WHERE i.hub = p_hub
							AND (i.instance_id = ANY(p_workflow_target_instance_ids) OR i.instance_id = ANY(p_timer_target_instance_ids))
							AND NOT (i.instance_id = ANY(v_held))
						FOR NO KEY UPDATE OF i NOWAIT
					) AS s;
				EXCEPTION
					WHEN lock_not_available THEN
						RAISE EXCEPTION 'late key: an instance this call addresses appeared while it waited for another one, and another transaction holds it; nothing was applied, repeat the call.'
							USING ERRCODE = '40001';
				END;

				v_held := v_held || v_late;
			END IF;

			-- Recompute visibility for every OTHER instance a workflow/timer message targeted this turn — mirrors
			-- sp_send_messages's own recompute, including its terminal-instance dead-letter guard and the bypasses of
			-- it (see that procedure's comment): a parent rewind's cascade to a FAILED child sub-workflow travels here as
			-- a p_workflow_* message that revives a failed instance — a timer message never targets a terminal instance
			-- meaningfully, so p_timer_* carries no revival arrays at all.
			-- Necessary both for a target this call just bootstrapped above (whose pending_at/visible_at are still NULL)
			-- and for an already-existing target that may currently have visible_at = NULL (for example, a parent
			-- workflow idled with an empty inbox, awaiting exactly this sub-workflow result or raised event). The
			-- checkpoint's own instance (p_instance_id) is excluded — its visibility is fully recomputed below, from a
			-- fresh scan of its own inbox.
			-- The ELSE branch is clamped no earlier than the target's own scheduled_start_time (via M.scheduled_start_time,
			-- read from its CURRENT execution) — see sp_send_messages's identical clamp for why: without it, any message
			-- arriving before a deferred instance's start time (a raised event, most plausibly, for a sub-workflow parent
			-- awaiting one) would pull visible_at back to that message's own available_at and make the instance claimable
			-- early. A finished target's branch is deliberately left unclamped: it targets an instance that already ran,
			-- so its scheduled_start_time (if any) is necessarily in the past already.
			UPDATE workflow.instances AS upd
			SET pending_at = LEAST(COALESCE(upd.pending_at, m.min_avail), m.min_avail),
				visible_at = CASE WHEN upd.lock_token IS NOT NULL THEN upd.locked_until
									WHEN upd.run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated')
									THEN LEAST(upd.visible_at,
										CASE WHEN upd.run_status = 'Failed' THEN m.min_rewind_avail END,
										CASE WHEN upd.run_status IN ('Completed', 'Failed', 'Terminated') THEN m.min_rerun_avail END)
									ELSE GREATEST(LEAST(COALESCE(upd.visible_at, m.min_avail), m.min_avail), COALESCE(m.scheduled_start_time, to_timestamp(0))) END,
				updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
			FROM (
				SELECT u.target, min(COALESCE(u.avail, CURRENT_TIMESTAMP)) AS min_avail,
					min(COALESCE(u.avail, CURRENT_TIMESTAMP)) FILTER (WHERE u.revives_failed) AS min_rewind_avail,
					min(COALESCE(u.avail, CURRENT_TIMESTAMP)) FILTER (WHERE u.revives_rerun) AS min_rerun_avail,
					e.scheduled_start_time
				FROM (
					SELECT target, avail, revives_failed, revives_rerun
					FROM unnest(p_workflow_target_instance_ids, p_workflow_available_ats, p_workflow_revives_terminal_instance, p_workflow_revives_for_rerun)
						AS t(target, avail, revives_failed, revives_rerun)
					UNION ALL
					SELECT target, avail, FALSE, FALSE
					FROM unnest(p_timer_target_instance_ids, p_timer_available_ats) AS t(target, avail)
				) AS u(target, avail, revives_failed, revives_rerun)
				LEFT JOIN workflow.instances AS tgt ON tgt.hub = p_hub AND tgt.instance_id = u.target
				LEFT JOIN workflow.executions AS e ON e.hub = p_hub AND e.instance_id = tgt.instance_id
					AND e.execution_id = tgt.current_execution_id AND e.execution_created_at = tgt.current_execution_created_at
				WHERE u.target IS DISTINCT FROM p_instance_id
				GROUP BY u.target, e.scheduled_start_time
			) AS m
			WHERE upd.hub = p_hub AND upd.instance_id = m.target AND upd.instance_id = ANY(v_held);

			-- ContinueAsNew: close out the superseded execution. p_execution_id above already carries the settled
			-- execution's full history/state — there is nothing further to write for the one it replaces, only a
			-- status flip to mark it no longer current. The row-count check below matters: unlike the lock_token
			-- fencing check above, nothing else in this procedure verifies that p_previous_execution_id actually
			-- names the instance's real current execution. Without it, a caller-supplied mismatch would repoint
			-- current_execution_id to the new execution below while silently leaving the old one's run_status
			-- exactly as it was (typically still 'Running') forever — an orphaned execution never marked
			-- ContinuedAsNew, discoverable only by a dashboard query that happened to look at it.
			IF p_previous_execution_id IS NOT NULL THEN
				UPDATE workflow.executions
				SET run_status = 'ContinuedAsNew',
					pending_events = '{}'::TEXT[],
					last_updated_at = CURRENT_TIMESTAMP,
					updated_by = core.get_actor()
				WHERE hub = p_hub AND instance_id = p_instance_id
					AND execution_id = p_previous_execution_id AND execution_created_at = p_previous_execution_created_at;

				IF NOT FOUND THEN
					RAISE EXCEPTION 'ContinueAsNew checkpoint for workflow instance % in hub % named a previous execution (%, %) that does not exist.',
						p_instance_id, p_hub, p_previous_execution_id, p_previous_execution_created_at
						USING ERRCODE = 'raise_exception';
				END IF;
			END IF;

			-- Repoint the instance's current-execution pointer (a no-op assignment outside a ContinueAsNew transition),
			-- release the lease, and recompute claimability from whatever inbox messages remain. A finished instance is
			-- claimable only for a revival, and only when it was already finished before this checkpoint — see the header.
			-- The consumed messages are gone by now, so only a revival that arrived during the claim is still here.
			v_new_run_status := COALESCE(p_run_status, v_previous_run_status);

			SELECT
				min(m.available_at),
				min(m.available_at) FILTER (WHERE (m.revives_terminal_instance AND v_new_run_status = 'Failed')
					OR (m.revives_for_rerun AND v_new_run_status IN ('Completed', 'Failed', 'Terminated')))
			INTO
				v_next_pending_at,
				v_next_revival_at
			FROM workflow.messages m
			WHERE m.hub = p_hub AND m.target_instance_id = p_instance_id;

			-- The pointer and status columns are held at their current values when the caller published no state, for
			-- the reason spelled out at the execution upsert above: a NULL state means "publish nothing", and both
			-- run_status columns are NOT NULL. Visibility is still recomputed either way — a discarded or parked batch
			-- has consumed its messages and must release its claim, which is the whole point of taking the path.
			-- dequeue_count resets to 0 unconditionally, including on that discard/park path: reaching this UPDATE at
			-- all means the claim this checkpoint fences on was genuinely processed and released, not abandoned, which
			-- is exactly the "this instance is not stuck in a retry loop" signal dequeue_count exists to track.
			UPDATE workflow.instances
			SET current_execution_id = CASE WHEN p_run_status IS NULL THEN current_execution_id ELSE p_execution_id END,
				current_execution_created_at = CASE WHEN p_run_status IS NULL THEN current_execution_created_at ELSE p_execution_created_at END,
				run_status = v_new_run_status,
				pending_at = v_next_pending_at,
				visible_at = CASE
					WHEN v_new_run_status NOT IN ('Completed', 'Failed', 'Canceled', 'Terminated') THEN v_next_pending_at
					WHEN v_previous_run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated') THEN v_next_revival_at
					ELSE NULL
				END,
				lock_token = NULL, locked_by = NULL, locked_until = NULL, dequeue_count = 0,
				updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
			WHERE hub = p_hub AND instance_id = p_instance_id;

			EXIT retry_loop;
		EXCEPTION
			WHEN SQLSTATE '40001' THEN
				GET STACKED DIAGNOSTICS v_error = message_text;
				v_failed_attempts := v_failed_attempts + 1;
				IF v_error NOT LIKE 'late key%' OR v_failed_attempts >= v_max_attempts THEN
					RAISE;
				END IF;
		END;
	END LOOP retry_loop;

	-- The change feed: this instance's turn, and each instance the turn started (the bootstrap above reports only what it
	-- actually created, so a signal to an existing entity is no creation). A call that passes an array gets these payloads
	-- back and sends nothing, work channel included: its caller sends both after the commit. Without an array both are
	-- sent here, last, inside the transaction, and delivered at COMMIT, so a woken listener never observes uncommitted
	-- work. A missed or spurious notify only costs latency, never correctness.
	IF p_change_payloads IS NULL THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, v_is_entity), p_instance_id);
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(p_instance_id, p_execution_id, 'Checkpointed'));
		FOREACH v_created_payload IN ARRAY COALESCE(v_created_payloads, ARRAY[]::TEXT[]) LOOP
			PERFORM pg_notify(workflow.fn_change_channel(p_hub), v_created_payload);
		END LOOP;
	ELSE
		p_change_payloads := ARRAY[workflow.fn_change_payload(p_instance_id, p_execution_id, 'Checkpointed')] || COALESCE(v_created_payloads, ARRAY[]::TEXT[]);
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_checkpoint_workflow(
	TEXT, TEXT, TEXT, TIMESTAMPTZ, UUID, BIGINT[], TEXT[], UUID[],
	TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], BOOLEAN[],
	TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TIMESTAMPTZ[],
	TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, JSONB,
	TEXT, TEXT, INTEGER, TIMESTAMPTZ, TIMESTAMPTZ, BIGINT, BIGINT, INTEGER,
	TEXT, TIMESTAMPTZ,
	TEXT[], TEXT[], INTEGER[], TEXT[], TEXT[], TIMESTAMPTZ[], TIMESTAMPTZ[],
	TEXT[], TIMESTAMPTZ[], TEXT[], BOOLEAN[], TEXT[], BOOLEAN[], TEXT[], TEXT[], INTEGER[],
	TEXT[]
)
	IS 'Realizes IWorkflowStore.CheckpointWorkflowAsync: the single atomic call applying one workflow turn''s complete effects, including sub-workflow target bootstrap (which removes the messages sent to a new non-entity target before it existed that are due no later than its start message), an optional ContinueAsNew transition, and the approvals the turn opens, closes or times out. The execution a bootstrap creates records the parent its message names, each parent array read on its own; the first checkpoint of an execution that is still Pending replaces the parent, all three columns together, when it names one, and a later checkpoint changes none. It locks the instance rows of this instance and of every target in one ascending pass, inserting at its place in it a target that a message of the call starts; a plain or entity key that appears after the pass and is held by another transaction makes the attempt fail with SQLSTATE 40001 and a message that begins ''late key''; the procedure repeats itself inside, at most five attempts, and the fifth aborts the call with that error, applying nothing. A workflow/timer message to another instance whose current execution has a future scheduled_start_time is held claimable no earlier than that instant. An instance that was already finished stays claimable for a revival that arrived while it was claimed. See the procedure header for the full parameter list. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction. The array holds this instance''s change payload first, then one for each instance the turn created.';

-- ====================================================================================================
-- Procedure	:workflow.sp_complete_step
-- Purpose	:Completes a claimed step. The trailing INOUT p_change_payloads returns the step's payload.
-- Notes	:The body is the one of script 00001; only the signal is changed. NULL, or no argument, keeps script 00001's signaling.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_complete_step(
	p_hub							TEXT,
	p_message_id					UUID,
	p_lock_token					UUID,
	p_response_target_instance_id	TEXT,
	p_response_payload				TEXT,
	p_response_available_at			TIMESTAMPTZ	DEFAULT NULL,
	INOUT p_change_payloads			TEXT[]		DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_current_lock_token	UUID;
	v_step_instance_id		TEXT;
	v_step_execution_id		TEXT;
	v_available_at			TIMESTAMPTZ := COALESCE(p_response_available_at, CURRENT_TIMESTAMP);
	v_key					TEXT;
BEGIN
	-- A claim always carries a token. Without one the fence below would accept any step that nobody has claimed.
	IF p_lock_token IS NULL THEN
		RAISE EXCEPTION 'A lock token is required to complete step message % in hub %.', p_message_id, p_hub
			USING ERRCODE = 'DT001';
	END IF;

	-- The instance rows come first, then the step row. The step's instance is read without a lock only to learn
	-- which row to take: a step message's instance_id never changes (the claim, renew and abandon routines write
	-- its lease and visibility columns, never the instance). The statement that locks the step row below reads it
	-- again under the instance lock, so a step that a replacement of its instance deleted while this call waited
	-- still raises 'No step message'.
	SELECT sm.instance_id INTO v_step_instance_id
	FROM workflow.step_messages sm
	WHERE sm.hub = p_hub AND sm.message_id = p_message_id;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'No step message % found in hub %.', p_message_id, p_hub
			USING ERRCODE = 'raise_exception';
	END IF;

	-- The step's instance and the response target are one instance in the engine, which sends a step's response back
	-- to the instance that scheduled it; nothing here enforces that, so the two keys are taken in ascending order
	-- (default collation, as every statement that orders instance ids), once each, in the mode of the UPDATE below.
	FOR v_key IN
		SELECT DISTINCT k.key_id
		FROM (VALUES (v_step_instance_id), (p_response_target_instance_id)) AS k(key_id)
		WHERE k.key_id IS NOT NULL
		ORDER BY k.key_id
	LOOP
		PERFORM 1 FROM workflow.instances i WHERE i.hub = p_hub AND i.instance_id = v_key FOR NO KEY UPDATE;
	END LOOP;

	SELECT lock_token, instance_id, execution_id INTO v_current_lock_token, v_step_instance_id, v_step_execution_id
	FROM workflow.step_messages
	WHERE hub = p_hub AND message_id = p_message_id
	FOR UPDATE;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'No step message % found in hub %.', p_message_id, p_hub
			USING ERRCODE = 'raise_exception';
	END IF;

	IF v_current_lock_token IS DISTINCT FROM p_lock_token THEN
		RAISE EXCEPTION 'Lock token mismatch for step message % in hub %.', p_message_id, p_hub
			USING ERRCODE = 'DT001';
	END IF;

	DELETE FROM workflow.step_messages WHERE hub = p_hub AND message_id = p_message_id;

	-- available_at is left unclamped by the target's own scheduled_start_time, unlike sp_send_messages's and
	-- sp_checkpoint_workflow's workflow-message branches: the response target here is always the instance that
	-- originally scheduled this step, which by definition already started to have scheduled it at all, so its
	-- scheduled_start_time is always already in the past. Safe only because of that invariant — a future change
	-- routing some other kind of response through this same procedure would need the same clamp those two carry.
	INSERT INTO workflow.messages (hub, target_instance_id, payload, available_at)
	VALUES (p_hub, p_response_target_instance_id, p_response_payload, v_available_at);

	-- A leased target keeps visible_at at locked_until, as in sp_send_messages. A late response never revives a finished
	-- instance, and leaves it whatever visibility it has: none, or that of a revival already waiting.
	UPDATE workflow.instances AS upd
	SET pending_at = LEAST(COALESCE(upd.pending_at, v_available_at), v_available_at),
		visible_at = CASE WHEN upd.lock_token IS NOT NULL THEN upd.locked_until
							WHEN upd.run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated') THEN upd.visible_at
							ELSE LEAST(COALESCE(upd.visible_at, v_available_at), v_available_at) END,
		updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
	WHERE upd.hub = p_hub AND upd.instance_id = p_response_target_instance_id;

	-- The change feed: the step is gone from the queue. Named by the step's own instance and execution, which the step message
	-- recorded when it was scheduled, not by where the response goes. A call that passes an array gets the payload back and
	-- sends nothing, the response target's work channel included.
	IF p_change_payloads IS NULL THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, p_response_target_instance_id LIKE '@%@%'), p_response_target_instance_id);
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_step_instance_id, v_step_execution_id, 'StepCompleted'));
	ELSE
		p_change_payloads := ARRAY[workflow.fn_change_payload(v_step_instance_id, v_step_execution_id, 'StepCompleted')];
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_complete_step(TEXT, UUID, UUID, TEXT, TEXT, TIMESTAMPTZ, TEXT[])
	IS 'Realizes IWorkflowStore.CompleteStepAsync: claimed-message delete and response-message enqueue, atomically. Takes the instance row (the step''s instance and the response target, ascending) before the step row, so it never holds a step row while it waits for an instance row. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction.';

-- ====================================================================================================
-- Procedure	:workflow.sp_create_workflow
-- Purpose	:Creates a workflow instance. The trailing INOUT p_change_payloads returns the created payload.
-- Notes	:The body is the one of script 00001; only the signal is changed. NULL, or no argument, keeps script 00001's signaling.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_create_workflow(
	p_hub					TEXT,
	p_instance_id			TEXT,
	p_execution_id			TEXT,
	p_execution_created_at	TIMESTAMPTZ,
	p_name					TEXT,
	p_version				TEXT,
	p_start_message_payload	TEXT,
	p_tags					JSONB,
	p_scheduled_start_time	TIMESTAMPTZ,
	p_dedupe_statuses		TEXT[],
	p_is_hidden				BOOLEAN	DEFAULT FALSE,
	INOUT p_change_payloads	TEXT[]	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_existing_status	TEXT;
	v_found				BOOLEAN := FALSE;
	v_non_terminal		TEXT;
	v_start				TIMESTAMPTZ := GREATEST(COALESCE(p_scheduled_start_time, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP);
BEGIN
	SELECT s INTO v_non_terminal
	FROM unnest(p_dedupe_statuses) AS s
	WHERE s NOT IN ('Completed', 'Failed', 'Canceled', 'Terminated')
	LIMIT 1;

	IF v_non_terminal IS NOT NULL THEN
		RAISE EXCEPTION 'p_dedupe_statuses must name only terminal statuses; % is not terminal.', v_non_terminal
			USING ERRCODE = 'DT005';
	END IF;

	-- The search above passes over a NULL element, which would make the replacement test below NULL and let the call
	-- replace a live instance.
	IF array_position(p_dedupe_statuses, NULL) IS NOT NULL THEN
		RAISE EXCEPTION 'p_dedupe_statuses must not contain a NULL element.'
			USING ERRCODE = 'DT005';
	END IF;

	-- The hub's own row first, so that sp_delete_hub waits for this call and then removes what it wrote, and this call
	-- fails if the deletion was there first.
	CALL workflow.sp_lock_hub(p_hub);

	SELECT run_status INTO v_existing_status
	FROM workflow.instances
	WHERE hub = p_hub AND instance_id = p_instance_id
	FOR UPDATE;

	v_found := FOUND;

	-- A NULL list names no status, so it permits no replacement: compared as it is, it would make the test NULL and let
	-- the call replace a live instance.
	IF v_found AND NOT (v_existing_status = ANY(COALESCE(p_dedupe_statuses, ARRAY[]::TEXT[]))) THEN
		RAISE EXCEPTION 'Workflow instance % already exists in hub % with status %.', p_instance_id, p_hub, v_existing_status
			USING ERRCODE = 'DT002';
	END IF;

	IF v_found THEN
		DELETE FROM workflow.history WHERE hub = p_hub AND instance_id = p_instance_id;
		DELETE FROM workflow.messages WHERE hub = p_hub AND target_instance_id = p_instance_id;

		-- The replaced instance's own scheduled steps, if any survived from its final, terminal turn: nothing
		-- else ever deletes a step_messages row by instance_id alone, so a step still outstanding when the old
		-- execution reached its terminal status would otherwise complete against — or simply outlive — an
		-- instance row that has moved on to a brand-new execution.
		DELETE FROM workflow.step_messages WHERE hub = p_hub AND instance_id = p_instance_id;

		-- The replaced instance's approvals go with its history, and their notices with them.
		DELETE FROM workflow.approvals WHERE hub = p_hub AND instance_id = p_instance_id;

		-- As do its logs, the entries following their streams.
		DELETE FROM workflow.log_streams WHERE hub = p_hub AND instance_id = p_instance_id;

		UPDATE workflow.instances
		SET current_execution_id = p_execution_id,
			current_execution_created_at = p_execution_created_at,
			run_status = 'Pending',
			is_hidden = COALESCE(p_is_hidden, FALSE),
			pending_at = v_start,
			visible_at = v_start,
			lock_token = NULL, locked_by = NULL, locked_until = NULL, dequeue_count = 0,
			updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
		WHERE hub = p_hub AND instance_id = p_instance_id;
	ELSE
		-- FOR UPDATE above takes no lock when no row exists yet, so two concurrent callers creating the same
		-- not-yet-existing instance can both reach here with v_found = FALSE. The primary key is the real arbiter:
		-- the second insert waits for the first, inserts nothing, and raises the same DT002 a pre-existing row would
		-- have raised above.
		INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden, pending_at, visible_at)
		VALUES (p_hub, p_instance_id, p_execution_id, p_execution_created_at, 'Pending', COALESCE(p_is_hidden, FALSE), v_start, v_start)
		ON CONFLICT (hub, instance_id) DO NOTHING;

		IF NOT FOUND THEN
			RAISE EXCEPTION 'Workflow instance % already exists in hub %.', p_instance_id, p_hub
				USING ERRCODE = 'DT002';
		END IF;

		-- Whatever was sent to this ID while no instance had it is still in messages: a send to an ID with no row
		-- queues all the same. Reached only by the call that inserted the row, since a concurrent creator of the
		-- same ID has already raised DT002 above, so it cannot remove the winner's messages. A message due no
		-- later than the start message is older than it and would be claimed ahead of it (see the header). One
		-- that falls due later stays: it is delivered after the start message. The start message is queued below,
		-- after this delete, so it is never among what is removed. The replacement branch above removes every
		-- message of the replaced instance.
		DELETE FROM workflow.messages
		WHERE hub = p_hub AND target_instance_id = p_instance_id AND available_at <= v_start;
	END IF;

	INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, version, run_status, tags, scheduled_start_time, is_hidden)
	VALUES (p_hub, p_instance_id, p_execution_id, p_execution_created_at, p_name, p_version, 'Pending', COALESCE(p_tags, '{}'::JSONB), p_scheduled_start_time, COALESCE(p_is_hidden, FALSE))
	ON CONFLICT (hub, instance_id, execution_id, execution_created_at) DO NOTHING;

	INSERT INTO workflow.messages (hub, target_instance_id, payload, available_at)
	VALUES (p_hub, p_instance_id, p_start_message_payload, v_start);

	-- The change feed: a created instance, or a finished one replaced by a new execution under the same id. A call that
	-- passes an array gets the payload back and sends nothing, the work channel included.
	IF p_change_payloads IS NULL THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, p_instance_id LIKE '@%@%'), p_instance_id);
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(p_instance_id, p_execution_id, 'Created'));
	ELSE
		p_change_payloads := ARRAY[workflow.fn_change_payload(p_instance_id, p_execution_id, 'Created')];
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_create_workflow(TEXT, TEXT, TEXT, TIMESTAMPTZ, TEXT, TEXT, TEXT, JSONB, TIMESTAMPTZ, TEXT[], BOOLEAN, TEXT[])
	IS 'Realizes IWorkflowStore.CreateWorkflowAsync: dedupe check, instance-row insert/replace (a replacement removes the old instance''s history, messages, approvals and logs; a new instance removes the messages sent to its ID before it existed that are due no later than its start message), execution-row insert, and start-message enqueue, atomically. Raises DT002 when an existing same-ID instance is not in a dedupe-permitted status, or DT005 when p_dedupe_statuses itself names a non-terminal status or holds a NULL element. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction.';

-- ====================================================================================================
-- Procedure	:workflow.sp_send_messages
-- Purpose	:Sends messages outside a checkpoint. The trailing INOUT p_change_payloads returns one payload for each created instance.
-- Notes	:The body is the one of script 00001; only the signal is changed. NULL, or no argument, keeps script 00001's signaling.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_send_messages(
	p_hub								TEXT,
	p_target_instance_ids				TEXT[],
	p_payloads							TEXT[],
	p_available_ats						TIMESTAMPTZ[],
	p_revives_terminal_instance			BOOLEAN[],
	p_bootstrap_execution_ids			TEXT[],
	p_bootstrap_execution_created_ats	TIMESTAMPTZ[],
	p_bootstrap_names					TEXT[],
	p_bootstrap_versions				TEXT[],
	p_revives_for_rerun					BOOLEAN[]	DEFAULT NULL,
	p_bootstrap_is_hidden				BOOLEAN[]	DEFAULT NULL,
	p_bootstrap_parent_instance_ids		TEXT[]		DEFAULT NULL,
	p_bootstrap_parent_execution_ids	TEXT[]		DEFAULT NULL,
	p_bootstrap_parent_task_ids			INTEGER[]	DEFAULT NULL,
	INOUT p_change_payloads				TEXT[]		DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_target				TEXT;
	v_bootstrap_targets		TEXT[];
	v_created_payloads		TEXT[];
	v_created_instance_ids	TEXT[];
	v_created_payload		TEXT;
	v_key					TEXT;
	v_key_count				INTEGER;
	v_passed				BOOLEAN;
	v_held					TEXT[] := ARRAY[]::TEXT[];
	v_attempt				INTEGER;
	v_new_execution_id		TEXT;
	v_created_keys			TEXT[] := ARRAY[]::TEXT[];
	v_created_execution_ids	TEXT[] := ARRAY[]::TEXT[];
	v_late					TEXT[];
	v_error					TEXT;
	v_failed_attempts		INTEGER := 0;
	v_max_attempts			CONSTANT INTEGER := 5;
BEGIN
	-- The hub's own row first, so that sp_delete_hub waits for this call and then removes what it wrote, and this call
	-- fails if the deletion was there first. Outside the attempt below: a repeat keeps it.
	CALL workflow.sp_lock_hub(p_hub);

	v_bootstrap_targets := ARRAY(
		SELECT u.target
		FROM unnest(p_target_instance_ids, p_bootstrap_execution_ids) AS u(target, bootstrap_execution_id)
		WHERE u.bootstrap_execution_id IS NOT NULL
	);

	v_key_count := (SELECT count(DISTINCT u.target) FROM unnest(p_target_instance_ids) AS u(target));

	-- A call whose only target is one plain instance, and that creates nothing, cannot take locks out of order: it
	-- skips the pass, and the visibility UPDATE below takes the one lock it always took, with no probe before it.
	v_passed := NOT (
		v_key_count = 1
		AND cardinality(v_bootstrap_targets) = 0
		AND NOT EXISTS (SELECT 1 FROM unnest(p_target_instance_ids) AS u(target) WHERE u.target LIKE '@%@%')
	);

	-- The attempt. Everything from the first lock to the visibility UPDATE runs in a block with an exception handler, which
	-- PostgreSQL runs in a subtransaction. A late key (the catch-up below, or the insert of the pass that keeps losing)
	-- ends the attempt with SQLSTATE 40001 and a message that begins 'late key'. The handler discards the attempt, which
	-- releases every row it wrote and every lock it took, so the repeat starts holding nothing and waits for the keys in
	-- ascending order, as safely as the first attempt did; it finds the late key at its place. At most five attempts are
	-- made, and the fifth that ends in a late key re-raises that error: the call applies nothing, and the store reports it
	-- as transient. Only a 40001 whose message begins 'late key' is repeated; every other error, another 40001 and a
	-- deadlock included, is re-raised unchanged. PL/pgSQL variables are not rolled back with a subtransaction, so every
	-- variable the attempt assigns is reset at its top. The NOTIFY calls are after the loop, so that only the attempt that
	-- succeeded signals. A send to one plain target cannot meet a late key and pays for the subtransaction all the same;
	-- sparing it would take a second copy of the body.
	<<retry_loop>>
	LOOP
		BEGIN
			v_held := ARRAY[]::TEXT[];
			v_created_keys := ARRAY[]::TEXT[];
			v_created_execution_ids := ARRAY[]::TEXT[];
			v_created_payloads := NULL;
			v_created_instance_ids := NULL;
			v_late := NULL;
			v_new_execution_id := NULL;
			v_attempt := 0;

			-- The pass: every target's instances row, once, in ascending instance_id order, before anything else is written
			-- (see the Notes of the header). The cursor's order IS the lock order, whatever plan the statements below take.
			-- At each key exactly one of three things happens: the row that exists is locked; or the key is absent, a message of
			-- this call starts it, and the row is inserted here, at its place in the order (a call that creates two instances
			-- inserts them in this order, which is what keeps two such calls from waiting for each other inside the unique
			-- index); or the key is absent and not this call's to create, and nothing is done. An insert that lost the race
			-- to another transaction's insert of the same key waited for that transaction, so it has finished: the loop then
			-- locks the row it left, still at this position. Where a key is sent twice, the first message that carries a
			-- bootstrap is the one that creates it.
			--
			-- Entity-shaped targets ('@%@%', the same pattern is_entity's own generated-column definition uses) are locked
			-- FOR UPDATE, which serializes this call against sp_apply_entity_cleanup's own FOR UPDATE OF I on the same
			-- candidate rows: without it, a message could be inserted for an entity cleanup deletes in the same instant,
			-- silently orphaning the row forever, since nothing ever scans messages for a target with no instances row (see
			-- fn_claim_workflow). A signal from outside a workflow always carries a bootstrap, since its sender cannot know
			-- whether the entity exists, and the insert's ON CONFLICT DO NOTHING takes no lock on a row that is already
			-- there: the lock comes first. One that loses to a cleanup returns no row, and the insert then creates the
			-- entity afresh. Every other target is locked FOR NO KEY UPDATE, the lock the visibility UPDATE takes on it, so
			-- a plain target sees no contention a send did not already have, and a concurrent log append (FOR KEY SHARE)
			-- still does not block it.
			IF v_passed THEN
				<<key_loop>>
				FOR v_key IN
					SELECT DISTINCT u.target
					FROM unnest(p_target_instance_ids) AS u(target)
					WHERE u.target IS NOT NULL
					ORDER BY u.target
				LOOP
					v_attempt := 0;
					<<attempt_loop>>
					LOOP
						IF v_key LIKE '@%@%' THEN
							PERFORM 1 FROM workflow.instances i WHERE i.hub = p_hub AND i.instance_id = v_key FOR UPDATE;
						ELSE
							PERFORM 1 FROM workflow.instances i WHERE i.hub = p_hub AND i.instance_id = v_key FOR NO KEY UPDATE;
						END IF;

						IF FOUND THEN
							v_held := array_append(v_held, v_key);
							EXIT attempt_loop;
						END IF;

						-- Absent, and no message of this call starts it: its message is queued all the same (or, for an
						-- entity, excluded below), and there is nothing to lock.
						IF NOT (v_key = ANY(v_bootstrap_targets)) THEN
							EXIT attempt_loop;
						END IF;

						-- Absent and this call's to create, but the insert has lost three times to a row that was gone again
						-- when the loop looked for it: the key is neither held nor absent for good, and this call must not go
						-- on as if it were, so the attempt fails like a late key: it is repeated, and the fifth time the call is aborted.
						IF v_attempt >= 3 THEN
							RAISE EXCEPTION 'late key: an instance this call must create was created and removed by other transactions again and again; nothing was applied, repeat the call.'
								USING ERRCODE = '40001';
						END IF;

						-- pending_at/visible_at are left NULL here; the visibility recompute below (which runs for every
						-- target held, bootstrapped or not) sets them from the message's own available_at.
						INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden)
						SELECT p_hub, b.target, b.bootstrap_execution_id, b.bootstrap_execution_created_at, 'Pending', COALESCE(b.bootstrap_is_hidden, FALSE)
						FROM (
							SELECT u.target, u.bootstrap_execution_id, u.bootstrap_execution_created_at, u.bootstrap_is_hidden
							FROM unnest(p_target_instance_ids, p_bootstrap_execution_ids, p_bootstrap_execution_created_ats, p_bootstrap_is_hidden)
								WITH ORDINALITY AS u(target, bootstrap_execution_id, bootstrap_execution_created_at, bootstrap_is_hidden, ord)
							WHERE u.target = v_key AND u.bootstrap_execution_id IS NOT NULL
							ORDER BY u.ord
							LIMIT 1
						) AS b
						WHERE TRUE
						ON CONFLICT (hub, instance_id) DO NOTHING
						RETURNING current_execution_id INTO v_new_execution_id;

						IF FOUND THEN
							v_held := array_append(v_held, v_key);
							v_created_keys := array_append(v_created_keys, v_key);
							v_created_execution_ids := array_append(v_created_execution_ids, v_new_execution_id);
							EXIT attempt_loop;
						END IF;

						v_attempt := v_attempt + 1;
					END LOOP attempt_loop;
				END LOOP key_loop;
			END IF;

			-- The executions rows and the change-feed payloads are driven off what the instances inserts above ACTUALLY created,
			-- not off the caller's arrays. executions' own ON CONFLICT cannot serve as the gate: the conflict target includes
			-- execution_id, and a bootstrap execution id is freshly minted per message, so it never collides. Signalling an
			-- ALREADY EXISTING instance, as every entity signal after the first does since the sender cannot know whether the
			-- target exists, would otherwise no-op on instances but still insert a run_status='Pending' executions row that
			-- nothing points at, nothing completes and nothing deletes. That is a retention leak: fn_list_droppable_partitions
			-- refuses any partition holding a non-terminal execution, so one orphan pins its month's executions and history
			-- partitions for the life of the deployment. The execution id and time each row carries are those of the message
			-- whose bootstrap created the instance, and so is the parent: each of the three parent columns reads its own array at
			-- that message's position, so a shorter array gives NULL for the elements it lacks and never moves the others.
			IF cardinality(v_created_keys) > 0 THEN
				WITH created AS (
					INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, version, run_status, tags, is_hidden,
						parent_instance_id, parent_execution_id, parent_task_scheduled_id)
					SELECT DISTINCT p_hub, k.key_id, k.exec_id, u.bootstrap_execution_created_at, u.bootstrap_name, u.bootstrap_version, 'Pending', '{}'::JSONB, i.is_hidden,
						u.bootstrap_parent_instance_id, u.bootstrap_parent_execution_id, u.bootstrap_parent_task_id
					FROM unnest(v_created_keys, v_created_execution_ids) AS k(key_id, exec_id)
					JOIN workflow.instances AS i ON i.hub = p_hub AND i.instance_id = k.key_id
					JOIN unnest(p_target_instance_ids, p_bootstrap_execution_ids, p_bootstrap_execution_created_ats, p_bootstrap_names, p_bootstrap_versions,
							p_bootstrap_parent_instance_ids, p_bootstrap_parent_execution_ids, p_bootstrap_parent_task_ids)
						AS u(target, bootstrap_execution_id, bootstrap_execution_created_at, bootstrap_name, bootstrap_version,
							bootstrap_parent_instance_id, bootstrap_parent_execution_id, bootstrap_parent_task_id)
						ON u.target = k.key_id AND u.bootstrap_execution_id = k.exec_id
					ON CONFLICT (hub, instance_id, execution_id, execution_created_at) DO NOTHING
					RETURNING instance_id, execution_id
				)
				SELECT array_agg(workflow.fn_change_payload(c.instance_id, c.execution_id, 'Created')), array_agg(c.instance_id)
				INTO v_created_payloads, v_created_instance_ids
				FROM created c;
			END IF;

			-- Whatever was sent to an ID this call has just created, while no instance had it, is still in messages: a send to an
			-- id with no row queues all the same. v_created_instance_ids holds only the IDs whose instances row THIS call inserted
			-- (ON CONFLICT DO NOTHING suppresses the RETURNING row of one that already existed), so nothing is removed from an
			-- instance that was there before. A message due no later than this call's start message for the ID is older than
			-- it and would be claimed ahead of it. One that falls due later stays: it is delivered after the start message. The
			-- start message is due at GREATEST(its available_at, now), as sp_create_workflow's start message is; where one call
			-- starts the same ID more than once, the earliest decides, since that is the one the claim delivers first. An entity
			-- id loses nothing: its first message is a signal, not a start. This is a statement of its own, after the bootstrap
			-- and before the messages of this call are inserted below, so it can never remove one of them.
			IF v_created_instance_ids IS NOT NULL THEN
				DELETE FROM workflow.messages AS m
				USING (
					SELECT u.target, min(GREATEST(COALESCE(u.avail, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP)) AS start_at
					FROM unnest(p_target_instance_ids, p_available_ats, p_bootstrap_execution_ids)
						AS u(target, avail, bootstrap_execution_id)
					WHERE u.bootstrap_execution_id IS NOT NULL AND u.target NOT LIKE '@%@%' AND u.target = ANY(v_created_instance_ids)
					GROUP BY u.target
				) AS s
				WHERE m.hub = p_hub AND m.target_instance_id = s.target AND m.available_at <= s.start_at;
			END IF;

			-- A non-bootstrap entity target the pass did not hold lost the lock race to a concurrent
			-- sp_apply_entity_cleanup call that has already deleted it, or never existed: silently excluded here, not an
			-- error. Sending to an absent, non-bootstrap target could only produce a permanently orphaned, never-claimed row
			-- (nothing ever scans for one), so the caller sees no exception and no delivery. A target this call bootstraps
			-- is always included.
			--
			-- available_at is clamped no earlier than the target's own scheduled_start_time — not just visible_at below.
			-- fn_claim_workflow delivers a claim's messages in (available_at, created_at, message_sequence) order; without this
			-- clamp, a message sent here before a deferred instance's start time (its own available_at effectively "now")
			-- would sort AHEAD of that instance's own start message (available_at = its scheduled start, later) once the
			-- visible_at hold lifts and both become deliverable together — landing a non-ExecutionStarted message first in
			-- a brand-new instance's very first batch. The store keeps a new instance's start message first so that this
			-- does not happen. WorkflowDispatcher.Reconcile also copes, by reading the start first, but a first message
			-- that isn't ExecutionStarted is otherwise a stale response to an already-purged instance (nothing but the
			-- just-added marker is there), which it discards with the whole batch. A freshly-bootstrapped target (whose
			-- executions row this call itself just inserted, with no scheduled_start_time) is unaffected: COALESCE falls
			-- through to the epoch, so GREATEST is a no-op.
			INSERT INTO workflow.messages (hub, target_instance_id, payload, available_at, revives_terminal_instance, revives_for_rerun)
			SELECT p_hub, u.target, u.payload, GREATEST(COALESCE(u.avail, CURRENT_TIMESTAMP), COALESCE(e.scheduled_start_time, to_timestamp(0))),
				COALESCE(u.revives_failed, FALSE), COALESCE(u.revives_rerun, FALSE)
			FROM unnest(p_target_instance_ids, p_payloads, p_available_ats, p_revives_terminal_instance, p_revives_for_rerun)
				WITH ORDINALITY AS u(target, payload, avail, revives_failed, revives_rerun, ord)
			LEFT JOIN workflow.instances AS tgt ON tgt.hub = p_hub AND tgt.instance_id = u.target
			LEFT JOIN workflow.executions AS e ON e.hub = p_hub AND e.instance_id = tgt.instance_id
				AND e.execution_id = tgt.current_execution_id AND e.execution_created_at = tgt.current_execution_created_at
			WHERE u.target NOT LIKE '@%@%'
				OR u.target = ANY(v_held)
				OR u.target = ANY(v_bootstrap_targets)
			ORDER BY u.ord;

			-- A plain key that was absent at its place in the pass and exists now appeared while the pass waited for a larger
			-- key: a concurrent create or bootstrap committed it, after this call queued its message. The visibility
			-- recompute below is how an instance that exists learns of that message, so the key cannot be skipped; and
			-- waiting for its lock, in plan order, while this call holds larger keys, is the one thing that could still close
			-- a cycle. It is therefore locked NOWAIT. When another transaction holds it, the attempt fails with SQLSTATE 40001
			-- and a message that begins 'late key': the procedure discards it and repeats itself (see the attempt above), which
			-- then finds the key at its place, and only the fifth failure aborts the call, applying nothing (a transient failure,
			-- which the store reports as such). An entity key absent at
			-- its place is not part of this: its message was excluded above, so there is nothing to tell it. The block runs
			-- only when some key was not held, since an exception block costs a subtransaction.
			IF v_passed AND cardinality(v_held) < v_key_count THEN
				BEGIN
					SELECT COALESCE(array_agg(s.instance_id), ARRAY[]::TEXT[])
					INTO v_late
					FROM (
						SELECT i.instance_id
						FROM workflow.instances i
						WHERE i.hub = p_hub
							AND i.instance_id = ANY(p_target_instance_ids)
							AND i.instance_id NOT LIKE '@%@%'
							AND NOT (i.instance_id = ANY(v_held))
						FOR NO KEY UPDATE OF i NOWAIT
					) AS s;
				EXCEPTION
					WHEN lock_not_available THEN
						RAISE EXCEPTION 'late key: an instance this call addresses appeared while it waited for another one, and another transaction holds it; nothing was applied, repeat the call.'
							USING ERRCODE = '40001';
				END;

				v_held := v_held || v_late;
			END IF;

			-- A leased target keeps visible_at at locked_until, whatever its status: the checkpoint, release or abandon that
			-- ends the lease computes the visibility from what is pending then, so pending_at is lowered all the same.
			--
			-- A finished instance's inbox is normally a dead letter — nobody is listening, and reviving it would resurrect
			-- work nothing asked for. The two exceptions are requests that ARE the revival (see the header): a rewind, for a
			-- 'Failed' target only, and a run again from a task, for a 'Completed', 'Failed' or 'Terminated' one. LEAST skips
			-- NULLs, so a finished target keeps the visibility it has (none, or a revival already waiting)
			-- unless this call carries a message that revives it. upd.visible_at is the row as it is once locked, so a send
			-- racing the checkpoint that finishes or claims the instance acts on what that left behind.
			-- The ELSE branch is clamped no earlier than the target's own scheduled_start_time (via M.scheduled_start_time,
			-- read from its CURRENT execution) — otherwise a message arriving before a deferred instance's start time (an
			-- externally raised event, most plausibly) would pull visible_at back to that message's own available_at and
			-- make the instance claimable early, defeating the whole point of a deferred start. This is also what holds a
			-- terminate/suspend/resume sent before the start time: it is queued and made visible, but not claimable, until
			-- the clamp lifts at the scheduled instant, at which point the workflow's very first turn observes it in
			-- history order same as any other early-arrived control message. The finished branch is deliberately left
			-- unclamped: it targets an instance that already ran, so its scheduled_start_time (if any) is necessarily in
			-- the past already. Mirrors sp_checkpoint_workflow's identical clamp on its own OTHER-instance recompute.
			UPDATE workflow.instances AS upd
			SET pending_at = LEAST(COALESCE(upd.pending_at, m.min_avail), m.min_avail),
				visible_at = CASE WHEN upd.lock_token IS NOT NULL THEN upd.locked_until
									WHEN upd.run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated')
									THEN LEAST(upd.visible_at,
										CASE WHEN upd.run_status = 'Failed' THEN m.min_rewind_avail END,
										CASE WHEN upd.run_status IN ('Completed', 'Failed', 'Terminated') THEN m.min_rerun_avail END)
									ELSE GREATEST(LEAST(COALESCE(upd.visible_at, m.min_avail), m.min_avail), COALESCE(m.scheduled_start_time, to_timestamp(0))) END,
				updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
			FROM (
				SELECT u.target, min(COALESCE(u.avail, CURRENT_TIMESTAMP)) AS min_avail,
					min(COALESCE(u.avail, CURRENT_TIMESTAMP)) FILTER (WHERE u.revives_failed) AS min_rewind_avail,
					min(COALESCE(u.avail, CURRENT_TIMESTAMP)) FILTER (WHERE u.revives_rerun) AS min_rerun_avail,
					e.scheduled_start_time
				FROM unnest(p_target_instance_ids, p_available_ats, p_revives_terminal_instance, p_revives_for_rerun)
					AS u(target, avail, revives_failed, revives_rerun)
				LEFT JOIN workflow.instances AS tgt ON tgt.hub = p_hub AND tgt.instance_id = u.target
				LEFT JOIN workflow.executions AS e ON e.hub = p_hub AND e.instance_id = tgt.instance_id
					AND e.execution_id = tgt.current_execution_id AND e.execution_created_at = tgt.current_execution_created_at
				GROUP BY u.target, e.scheduled_start_time
			) AS m
			WHERE upd.hub = p_hub AND upd.instance_id = m.target AND (NOT v_passed OR upd.instance_id = ANY(v_held));

			EXIT retry_loop;
		EXCEPTION
			WHEN SQLSTATE '40001' THEN
				GET STACKED DIAGNOSTICS v_error = message_text;
				v_failed_attempts := v_failed_attempts + 1;
				IF v_error NOT LIKE 'late key%' OR v_failed_attempts >= v_max_attempts THEN
					RAISE;
				END IF;
		END;
	END LOOP retry_loop;

	-- The change feed signals only the instances this call created, which the bootstrap above reports: a message that waits in
	-- an inbox changes nothing an instance shows until it checkpoints, and that checkpoint is signalled. A call that passes
	-- an array gets those payloads back and sends nothing, the work channels included: its caller sends them after the commit.
	IF p_change_payloads IS NULL THEN
		FOR v_target IN SELECT DISTINCT u.target FROM unnest(p_target_instance_ids) AS u(target) ORDER BY u.target LOOP
			PERFORM pg_notify(workflow.fn_notify_channel(p_hub, v_target LIKE '@%@%'), v_target);
		END LOOP;

		FOREACH v_created_payload IN ARRAY COALESCE(v_created_payloads, ARRAY[]::TEXT[]) LOOP
			PERFORM pg_notify(workflow.fn_change_channel(p_hub), v_created_payload);
		END LOOP;
	ELSE
		p_change_payloads := COALESCE(v_created_payloads, ARRAY[]::TEXT[]);
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_send_messages(TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], BOOLEAN[], BOOLEAN[], TEXT[], TEXT[], INTEGER[], TEXT[])
	IS 'Realizes IWorkflowMessageTransport.SendMessagesAsync: locks the instance row of every target in one ascending pass (an entity target FOR UPDATE), creating at its place in that pass a target that a message of the call starts (a bootstrap that creates a non-entity instance removes the messages sent to its ID before it existed that are due no later than its start message), bulk message insert, and instance visibility recomputation for the rows held, outside any checkpoint. The execution a bootstrap creates records the parent its message names, each parent array read on its own. A plain instance that appears after the pass and is held by another transaction makes the attempt fail with SQLSTATE 40001 and a message that begins ''late key''; the procedure repeats itself inside, at most five attempts, and the fifth aborts the call with that error, applying nothing. A target whose current execution has a future scheduled_start_time is held claimable no earlier than that instant. A finished target becomes claimable only for a message that revives it. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction. The array holds one payload for each instance the call created.';

-- ====================================================================================================
-- Procedure	:workflow.sp_abandon_step
-- Purpose	:Abandons a step claim. The trailing INOUT p_change_payloads returns the step's payload, or an empty array for a stale token.
-- Notes	:The body is the one of script 00001; only the signal is changed. NULL, or no argument, keeps script 00001's signaling.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_abandon_step(
	p_hub			TEXT,
	p_message_id	UUID,
	p_lock_token	UUID,
	p_retry_delay	INTERVAL DEFAULT NULL,
	INOUT p_change_payloads	TEXT[] DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_instance_id	TEXT;
	v_execution_id	TEXT;
BEGIN
	UPDATE workflow.step_messages
	SET lock_token = CASE WHEN p_retry_delay IS NULL THEN NULL ELSE public.uuid_generate_v4() END,
		locked_by = NULL,
		locked_until = CASE WHEN p_retry_delay IS NULL THEN NULL ELSE CURRENT_TIMESTAMP + p_retry_delay END,
		visible_at = CASE WHEN p_retry_delay IS NULL THEN available_at
							ELSE GREATEST(available_at, CURRENT_TIMESTAMP + p_retry_delay) END
	WHERE hub = p_hub AND message_id = p_message_id AND lock_token = p_lock_token
	RETURNING instance_id, execution_id INTO v_instance_id, v_execution_id;

	-- The change feed: the step reads as queued again. Only when the claim was still held: a stale token matched nothing,
	-- and a call that passes an array then gets it back empty.
	IF FOUND THEN
		IF p_change_payloads IS NULL THEN
			PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_instance_id, v_execution_id, 'StepAbandoned'));
		ELSE
			p_change_payloads := ARRAY[workflow.fn_change_payload(v_instance_id, v_execution_id, 'StepAbandoned')];
		END IF;
	ELSIF p_change_payloads IS NOT NULL THEN
		p_change_payloads := ARRAY[]::TEXT[];
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_abandon_step(TEXT, UUID, UUID, INTERVAL, TEXT[])
	IS 'Realizes IWorkflowMessageTransport.AbandonStepAsync. Best-effort no-op on a fencing mismatch — never raises. A non-NULL p_retry_delay holds the message unclaimable via a fresh fencing token instead of releasing it immediately — see this procedure''s own header for why. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction. A stale token returns an empty array.';

-- ====================================================================================================
-- Procedure	:workflow.sp_resolve_approval
-- Purpose	:Records an approval decision. The trailing INOUT p_change_payloads returns the decision's payload for an accepted one, otherwise an empty array.
-- Notes	:The body is the one of script 00001; only the signal is changed. NULL, or no argument, keeps script 00001's signaling.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_resolve_approval(
	p_hub					TEXT,
	p_approval_id			TEXT,
	p_decision				TEXT,
	p_reason				TEXT,
	p_decided_by			TEXT,
	p_target_instance_id	TEXT,
	p_payload				TEXT,
	p_available_at			TIMESTAMPTZ,
	INOUT p_result			TEXT	DEFAULT NULL,
	INOUT p_change_payloads	TEXT[]	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_instance_id			TEXT;
	v_current_execution_id	TEXT;
	v_run_status			TEXT;
	v_execution_id			TEXT;
	v_status				TEXT;
	v_expires_at			TIMESTAMPTZ;
	v_decided_status		TEXT;
	v_available_at			TIMESTAMPTZ := COALESCE(p_available_at, CURRENT_TIMESTAMP);
BEGIN
	-- A call that passes an array gets back only what this call decided: an empty array for every answer but Accepted.
	IF p_change_payloads IS NOT NULL THEN
		p_change_payloads := ARRAY[]::TEXT[];
	END IF;

	-- A NULL compares as neither equal nor different, so it would pass every test below and be recorded as a denial.
	IF p_decision IS NULL OR COALESCE(p_target_instance_id, '') = '' THEN
		p_result := 'NotAllowed';
		RETURN;
	END IF;

	-- The CASE below records every decision that is not 'Approve' as a denial, so an unknown name stops here.
	IF p_decision NOT IN ('TimeOut', 'Approve', 'Deny') THEN
		RAISE EXCEPTION 'p_decision is not an approval decision.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- Read without a lock only to learn which instance to lock: an approval never changes instance.
	SELECT a.instance_id INTO v_instance_id
	FROM workflow.approvals a
	WHERE a.hub = p_hub AND a.approval_id = p_approval_id;

	IF NOT FOUND THEN
		p_result := 'NotFound';
		RETURN;
	END IF;

	-- A decision is addressed to the instance that asked, whose row is the one locked below. Another target would be
	-- written without that lock, out of the order instance rows are taken in (see sp_complete_step).
	IF p_target_instance_id <> v_instance_id THEN
		p_result := 'NotAllowed';
		RETURN;
	END IF;

	-- The instance row first, the same order every checkpoint takes its locks in.
	SELECT i.current_execution_id, i.run_status INTO v_current_execution_id, v_run_status
	FROM workflow.instances i
	WHERE i.hub = p_hub AND i.instance_id = v_instance_id
	FOR NO KEY UPDATE;

	-- A fresh statement after the lock, so it sees whatever the previous holder committed.
	SELECT a.execution_id, a.status, a.expires_at
	INTO v_execution_id, v_status, v_expires_at
	FROM workflow.approvals a
	WHERE a.hub = p_hub AND a.approval_id = p_approval_id
	FOR NO KEY UPDATE;

	IF NOT FOUND THEN
		p_result := 'NotFound';
		RETURN;
	END IF;

	IF p_decision = 'TimeOut' THEN
		p_result := 'NotAllowed';
	ELSIF v_status IN ('Pending', 'TimedOut') AND clock_timestamp() >= v_expires_at THEN
		p_result := 'Expired';
	ELSIF v_status <> 'Pending'
		OR v_current_execution_id IS DISTINCT FROM v_execution_id
		OR v_run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated') THEN
		p_result := 'AlreadyResolved';
	ELSE
		p_result := 'Accepted';
	END IF;

	IF p_result <> 'Accepted' THEN
		RETURN;
	END IF;

	v_decided_status := CASE p_decision
		WHEN 'Approve' THEN 'Approved'
		ELSE 'Denied'
	END;

	-- Removes the timeout message too, so the workflow is answered once.
	CALL workflow.sp_complete_approvals(p_hub, v_instance_id, ARRAY[p_approval_id]::TEXT[], v_decided_status, p_reason, p_decided_by);

	INSERT INTO workflow.messages (hub, target_instance_id, payload, available_at)
	VALUES (p_hub, p_target_instance_id, p_payload, v_available_at);

	-- sp_complete_step's recompute: a leased target keeps its visibility at the lease expiry, and the target has started
	-- already, so there is no scheduled start to hold it to.
	UPDATE workflow.instances AS upd
	SET pending_at = LEAST(COALESCE(upd.pending_at, v_available_at), v_available_at),
		visible_at = CASE WHEN upd.lock_token IS NOT NULL THEN upd.locked_until
							WHEN upd.run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated') THEN upd.visible_at
							ELSE LEAST(COALESCE(upd.visible_at, v_available_at), v_available_at) END,
		updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
	WHERE upd.hub = p_hub AND upd.instance_id = p_target_instance_id;

	-- The change feed: the decision is part of what the asking instance shows, whether or not its workflow has turned on it yet.
	-- A call that passes an array gets the payload back and sends nothing, the work channel included.
	IF p_change_payloads IS NULL THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, p_target_instance_id LIKE '@%@%'), p_target_instance_id);
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_instance_id, v_execution_id, 'ApprovalResolved'));
	ELSE
		p_change_payloads := ARRAY[workflow.fn_change_payload(v_instance_id, v_execution_id, 'ApprovalResolved')];
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_resolve_approval(TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, TIMESTAMPTZ, TEXT, TEXT[])
	IS 'Realizes IWorkflowApprovalStore.ResolveApprovalAsync: an atomic compare-and-set on the instance''s row lock that records an accepted decision, removes the timeout message and enqueues the decision. A message addressed to another instance than the one that asked answers NotAllowed. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction. Only an accepted decision returns a payload.';


-- ====================================================================================================
-- Grants and old signatures
-- ====================================================================================================
-- Copies each EXECUTE grant of the old signature to the new one, then drops the old one. When the old signature is
-- gone, because the script ran before, there is nothing to copy and the new routine keeps its grants. Nothing is kept
-- in a temporary table: the deployment tool replays on one session. The only dynamic text is the catalog's own routine
-- signature and role name, quoted by format(), never caller input.
DO $BODY$
DECLARE
	v_pair		RECORD;
	v_grant		RECORD;
BEGIN
	FOR v_pair IN
		SELECT to_regprocedure(s.old_signature) AS old_routine, to_regprocedure(s.new_signature) AS new_routine
		FROM (VALUES
			('workflow.fn_claim_step(text,text,interval)',
				'workflow.fn_claim_step(text,text,interval,boolean)'),
			('workflow.sp_checkpoint_workflow(text,text,text,timestamptz,uuid,bigint[],text[],uuid[],text[],text[],timestamptz[],text[],timestamptz[],text[],text[],boolean[],text[],text[],timestamptz[],text[],timestamptz[],text,text,text,text,text,text,text,jsonb,text,text,integer,timestamptz,timestamptz,bigint,bigint,integer,text,timestamptz,text[],text[],integer[],text[],text[],timestamptz[],timestamptz[],text[],timestamptz[],text[],boolean[],text[],boolean[],text[],text[],integer[])',
				'workflow.sp_checkpoint_workflow(text,text,text,timestamptz,uuid,bigint[],text[],uuid[],text[],text[],timestamptz[],text[],timestamptz[],text[],text[],boolean[],text[],text[],timestamptz[],text[],timestamptz[],text,text,text,text,text,text,text,jsonb,text,text,integer,timestamptz,timestamptz,bigint,bigint,integer,text,timestamptz,text[],text[],integer[],text[],text[],timestamptz[],timestamptz[],text[],timestamptz[],text[],boolean[],text[],boolean[],text[],text[],integer[],text[])'),
			('workflow.sp_complete_step(text,uuid,uuid,text,text,timestamptz)',
				'workflow.sp_complete_step(text,uuid,uuid,text,text,timestamptz,text[])'),
			('workflow.sp_create_workflow(text,text,text,timestamptz,text,text,text,jsonb,timestamptz,text[],boolean)',
				'workflow.sp_create_workflow(text,text,text,timestamptz,text,text,text,jsonb,timestamptz,text[],boolean,text[])'),
			('workflow.sp_send_messages(text,text[],text[],timestamptz[],boolean[],text[],timestamptz[],text[],text[],boolean[],boolean[],text[],text[],integer[])',
				'workflow.sp_send_messages(text,text[],text[],timestamptz[],boolean[],text[],timestamptz[],text[],text[],boolean[],boolean[],text[],text[],integer[],text[])'),
			('workflow.sp_abandon_step(text,uuid,uuid,interval)',
				'workflow.sp_abandon_step(text,uuid,uuid,interval,text[])'),
			('workflow.sp_resolve_approval(text,text,text,text,text,text,text,timestamptz,text)',
				'workflow.sp_resolve_approval(text,text,text,text,text,text,text,timestamptz,text,text[])')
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
-- Ownership and privileges	:the recreated routines
-- Purpose	:Gives each recreated routine to goldbull_owner and revokes EXECUTE from PUBLIC, as the end of script 00001 does
-- 			 for every routine of the schema: that block does not run again. The routines are found in pg_proc, so a
-- 			 re-run is harmless. The only dynamic text is the catalog's own routine signature, never caller input.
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
			AND p.proname IN ('fn_claim_step', 'sp_checkpoint_workflow', 'sp_complete_step', 'sp_create_workflow', 'sp_send_messages', 'sp_abandon_step', 'sp_resolve_approval')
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
VALUES ('workflow', 2, '00002-signals-after-commit.pgsql')
ON CONFLICT DO NOTHING;
