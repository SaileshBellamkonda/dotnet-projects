-- ====================================================================================================
-- Workflow Schema - Weighted order between fairness keys
-- Purpose:        Gives every queued step of a hub with weighted order its tag, the place it takes among the steps of the
--                 other fairness keys of its level. A step that is not due has no place yet, the tag
--                 9223372036854775807, and gets one when it comes due, as a step that arrives then does.
--                 Added: column fair_admission_tag and five indexes of the tagged steps of workflow.step_messages;
--                 sp_enter_ready_set.
--                 Recreated: fn_claim_step, which claims the smallest tag of a level; sp_admit_steps, which admits in
--                 weighted order; sp_tag_steps, which now tags; sp_queue_steps, which tags before it admits;
--                 sp_admit_waiting_steps, which tags what has no tag; sp_renew_step_lock, which takes a renewed step out
--                 of the ready set; and the two routines of a change of limits or fairness, which tag the steps no
--                 worker holds anew.
--                 The backlog of a hub that already has weighted order on is tagged. A hub without it keeps no tag.
-- Lock order:    That of script 00011. A step is tagged under the fairness_keys row of its key, which the routine that
--                 queues it holds, or under the step lock of the hub taken exclusive. The clock of the ready steps in
--                 workflow.fair_clocks is the last lock and a claim passes over it, as over every other one. The index
--                 builds lock the step queue while the script applies.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 11 (script 00011-step-limits.pgsql). Run it as a superuser, or as a role that is already a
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
		RAISE EXCEPTION 'Script workflow/00012-step-fairness.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (11, 12) THEN
		RAISE EXCEPTION 'Script workflow/00012-step-fairness.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Hub locks
-- Purpose	:When the script runs in one transaction, takes the step lock of every hub with weighted order before the
-- 			 index builds lock the step queue. The tagging of the backlog at the end takes these locks, and asking for
-- 			 them after the queue is locked would deadlock with a call that holds one and waits for the queue.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_hub	TEXT;
BEGIN
	FOR v_hub IN SELECT h.name FROM workflow.hubs AS h WHERE h.is_fairness_enabled ORDER BY h.name LOOP
		PERFORM pg_advisory_xact_lock(2003200115, (hashtextextended(v_hub, 0) % 2147483647)::INTEGER);
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- Column	:step_messages.fair_admission_tag
-- Purpose	:The place a step that fell behind was last compared at by its limit. Kept apart from fair_tag, which orders
-- 			 the steps of its own key: rewriting that would put the step behind its successors. Before the indexes, so
-- 			 that the strongest lock on the step queue is taken first.
-- ====================================================================================================
ALTER TABLE workflow.step_messages
	ADD COLUMN IF NOT EXISTS fair_admission_tag	BIGINT	NULL;
COMMENT ON COLUMN workflow.step_messages.fair_admission_tag
	IS 'The tag the step last competed with for its limit after it fell behind; NULL otherwise, and dropped when it is tagged anew.';

-- ====================================================================================================
-- Index	:idx_step_messages_fair_ready
-- Purpose	:The ready steps of each level in weighted order. Only a tagged step is in the ready set, so this and the
-- 			 three indexes below stay empty in a hub without weighted order.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_fair_ready ON workflow.step_messages (hub, priority, fair_tag, created_at)
	WHERE fair_ready;
COMMENT ON INDEX workflow.idx_step_messages_fair_ready
	IS 'The ready steps of one level in weighted order.';

-- ====================================================================================================
-- Index	:idx_step_messages_fair_ready_key
-- Purpose	:The last ready step of one fairness key, behind which its next one enters the ready set.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_fair_ready_key ON workflow.step_messages (hub, priority, fairness_key, fair_tag)
	WHERE fair_ready;
COMMENT ON INDEX workflow.idx_step_messages_fair_ready_key
	IS 'The ready steps of one fairness key of a level.';

-- ====================================================================================================
-- Index	:idx_step_messages_fair_chain
-- Purpose	:The last queued step of one fairness key, behind which its next one is tagged. A leased step is queued no
-- 			 more and is left out.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_fair_chain ON workflow.step_messages (hub, fairness_key, priority, limit_name, limit_key, fair_tag)
	WHERE fair_tag IS NOT NULL AND lock_token IS NULL;
COMMENT ON INDEX workflow.idx_step_messages_fair_chain
	IS 'The tags of the steps of one fairness key that no lease is on.';

-- ====================================================================================================
-- Index	:idx_step_messages_fair_due
-- Purpose	:The tagged steps outside the ready set by the time they become visible: delayed ones and expired leases.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_fair_due ON workflow.step_messages (hub, visible_at)
	WHERE NOT fair_ready AND fair_tag IS NOT NULL;
COMMENT ON INDEX workflow.idx_step_messages_fair_due
	IS 'Tagged steps that are not in the ready set, by the time they become visible.';

-- ====================================================================================================
-- Index	:idx_step_messages_fair_unplaced
-- Purpose	:The waiting steps without a place by the time they are due, so that admission finds those that came due
-- 			 without reading the others.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_fair_unplaced ON workflow.step_messages (hub, available_at)
	WHERE fair_tag = 9223372036854775807 AND visible_at = 'infinity';
COMMENT ON INDEX workflow.idx_step_messages_fair_unplaced
	IS 'Waiting steps that have no place in the weighted order yet, by the time they are due.';

-- ====================================================================================================
-- Procedure	:workflow.sp_tag_steps
-- Purpose		:Tags those of the given steps that have none, or no place, in a hub with weighted order: the clock of the
-- 				 queue, or the last tag the fairness key has queued there when that is later, plus 1000000 divided by the
-- 				 weight for each step in the order they arrived. A step that is not due gets no place, the tag
-- 				 9223372036854775807, and no step lines up behind it. A queue is a level and one limit name and key, or a
-- 				 level and no limit.
-- 				 The clock of a limit is on its key row, that of the steps without one in workflow.fair_clocks. The caller
-- 				 holds the fairness_keys rows of the steps or the step lock of the hub exclusive.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_message_ids	- The steps to tag
-- Notes			:A queue of a limit holds its waiting steps only. The other queue holds every step without a limit that
-- 				 no lease is on, waiting for a cap, delayed or ready.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_tag_steps(
	p_hub			TEXT,
	p_message_ids	UUID[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_tag_scale			CONSTANT INTEGER := 1000000;		-- WorkflowLimitConstants.TAG_SCALE
	v_unplaced			CONSTANT BIGINT := 9223372036854775807;		-- The tag of a step without a place
	v_now				TIMESTAMPTZ := clock_timestamp();
	v_default_weight	INTEGER;
BEGIN
	SELECT COALESCE(h.default_weight, 1) INTO v_default_weight
	FROM workflow.hubs AS h
	WHERE h.name = p_hub AND h.is_fairness_enabled;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	UPDATE workflow.step_messages AS u
	SET fair_tag = v_unplaced
	WHERE u.hub = p_hub AND u.message_id = ANY(p_message_ids) AND u.fair_tag IS NULL AND u.available_at > v_now;

	WITH queues AS (
		SELECT s.priority, s.limit_name, s.limit_key, s.fairness_key,
			array_agg(s.message_id ORDER BY s.lock_token IS NOT NULL, s.created_at, s.message_id) AS message_ids
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.message_id = ANY(p_message_ids) AND (s.fair_tag IS NULL OR s.fair_tag = v_unplaced)
			AND s.available_at <= v_now
		GROUP BY s.priority, s.limit_name, s.limit_key, s.fairness_key
	),
	-- Materialized, so that the chain of each queue is looked up once and not once for each of its steps.
	starts AS MATERIALIZED (
		SELECT q.message_ids,
			v_tag_scale / COALESCE(k.weight, v_default_weight) AS stride,
			-- GREATEST passes over NULL, so a queue without a clock or a tag starts at 0.
			COALESCE(GREATEST(
				CASE WHEN q.limit_name IS NULL
					THEN (SELECT c.served_tag FROM workflow.fair_clocks AS c WHERE c.hub = p_hub AND c.priority = q.priority)
					ELSE (
						SELECT CASE q.priority WHEN 1 THEN l.served_high WHEN 2 THEN l.served_normal ELSE l.served_low END
						FROM workflow.limit_keys AS l
						WHERE l.hub = p_hub AND l.limit_name = q.limit_name AND l.limit_key = q.limit_key
					)
				END,
				CASE WHEN q.limit_name IS NULL
					THEN (
						SELECT s.fair_tag
						FROM workflow.step_messages AS s
						WHERE s.hub = p_hub AND s.fairness_key = q.fairness_key AND s.priority = q.priority AND s.limit_name IS NULL
							AND s.limit_key = '' AND s.lock_token IS NULL AND s.fair_tag IS NOT NULL AND s.fair_tag < v_unplaced
						-- limit_name leads, or the planner sorts.
						ORDER BY s.limit_name DESC, s.fair_tag DESC
						LIMIT 1
					)
					ELSE (
						SELECT s.fair_tag
						FROM workflow.step_messages AS s
						WHERE s.hub = p_hub AND s.limit_name = q.limit_name AND s.limit_key = q.limit_key
							AND s.fairness_key = q.fairness_key AND s.priority = q.priority
							AND s.visible_at = 'infinity' AND s.fair_tag IS NOT NULL AND s.fair_tag < v_unplaced
						ORDER BY s.fair_tag DESC
						LIMIT 1
					)
				END
			), 0) AS start_tag
		FROM queues AS q
		LEFT JOIN workflow.fairness_keys AS k ON k.hub = p_hub AND k.fairness_key = q.fairness_key
	)
	UPDATE workflow.step_messages AS u
	SET fair_tag = b.start_tag + m.position * b.stride
	FROM starts AS b
	CROSS JOIN LATERAL unnest(b.message_ids) WITH ORDINALITY AS m(message_id, position)
	WHERE u.hub = p_hub AND u.message_id = m.message_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_tag_steps(TEXT, UUID[])
	IS 'Internal: tags the given due steps that have no place in a hub with weighted order, behind the clock and the last queued tag of their fairness key, and leaves those that are not due without one.';

-- ====================================================================================================
-- Procedure	:workflow.sp_enter_ready_set
-- Purpose		:Moves those of the given steps that are visible into the ready set of weighted order. A step that was never
-- 				 claimed takes the tag it competes with there: its own, or one stride after the clock of its level when it
-- 				 fell behind, and at least one stride after the ready steps of its fairness key, so that steps of one key
-- 				 that enter together do not start in a run. A step without a place takes it here, one stride after the
-- 				 clock or the ready steps of its key. A step claimed before keeps its tag. The caller holds the rows.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_message_ids	- Steps that may have come due
-- 		p_now			- The time a step has to be visible by
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_enter_ready_set(
	p_hub			TEXT,
	p_message_ids	UUID[],
	p_now			TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_tag_scale			CONSTANT INTEGER := 1000000;		-- WorkflowLimitConstants.TAG_SCALE
	v_unplaced			CONSTANT BIGINT := 9223372036854775807;		-- The tag of a step without a place
	v_default_weight	INTEGER;
	v_step				RECORD;
	-- Of the level and fairness key the loop is at.
	v_priority			SMALLINT;
	v_fairness_key		TEXT;
	v_stride			INTEGER;
	v_clock				BIGINT;
	v_last				BIGINT;
	v_tag				BIGINT;
	v_ids				UUID[] := ARRAY[]::UUID[];
	v_tags				BIGINT[] := ARRAY[]::BIGINT[];
BEGIN
	SELECT COALESCE(h.default_weight, 1) INTO v_default_weight FROM workflow.hubs AS h WHERE h.name = p_hub;

	-- The conditions are tested in the loop: in the query they would offer the planner the index of all due steps.
	FOR v_step IN
		SELECT s.message_id, s.priority, s.fairness_key, s.fair_tag, s.fair_ready, s.visible_at, s.dequeue_count
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.message_id = ANY(p_message_ids)
		ORDER BY s.priority, s.fairness_key, s.fair_tag, s.created_at, s.message_id
	LOOP
		CONTINUE WHEN v_step.fair_ready OR v_step.fair_tag IS NULL OR v_step.visible_at > p_now;

		IF v_step.priority IS DISTINCT FROM v_priority OR v_step.fairness_key IS DISTINCT FROM v_fairness_key THEN
			v_priority := v_step.priority;
			v_fairness_key := v_step.fairness_key;
			v_stride := v_tag_scale / COALESCE((
				SELECT k.weight FROM workflow.fairness_keys AS k WHERE k.hub = p_hub AND k.fairness_key = v_fairness_key
			), v_default_weight);
			v_clock := COALESCE((SELECT c.served_tag FROM workflow.fair_clocks AS c WHERE c.hub = p_hub AND c.priority = v_priority), 0);
			v_last := (
				SELECT s.fair_tag
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.priority = v_priority AND s.fairness_key = v_fairness_key AND s.fair_ready
				ORDER BY s.fair_tag DESC
				LIMIT 1
			);
		END IF;

		-- GREATEST passes over NULL, so a key without a ready step has no such bound.
		v_tag := v_step.fair_tag;
		IF v_tag = v_unplaced THEN
			v_tag := GREATEST(v_clock + v_stride, v_last + v_stride);
		ELSIF v_step.dequeue_count = 0 THEN
			v_tag := GREATEST(CASE WHEN v_tag < v_clock THEN v_clock + v_stride ELSE v_tag END, v_last + v_stride);
		END IF;

		v_last := GREATEST(v_last, v_tag);
		v_ids := array_append(v_ids, v_step.message_id);
		v_tags := array_append(v_tags, v_tag);
	END LOOP;

	UPDATE workflow.step_messages AS u
	SET fair_tag = e.tag,
		fair_ready = TRUE
	FROM unnest(v_ids, v_tags) AS e(message_id, tag)
	WHERE u.hub = p_hub AND u.message_id = e.message_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_enter_ready_set(TEXT, UUID[], TIMESTAMPTZ)
	IS 'Internal: moves the visible steps among the given ones into the ready set of weighted order, with the tags they compete with there.';

-- ====================================================================================================
-- Procedure	:workflow.sp_admit_steps
-- Purpose		:As in script 00011, and in a hub with weighted order a level is admitted by the tags the steps compete with
-- 				 instead of by arrival: the tag of a step, or one stride after the clock of its queue when it fell behind, so
-- 				 that a key that was held back takes turns again. The steps of different queues are compared by how far
-- 				 their tags lie from the clocks their queues had when the call began, as clocks of queues are not
-- 				 comparable. Waiting steps that came due take their place first; one that is not due has none, is admitted
-- 				 after every step of its level that has one and moves no clock. An admitted step of a limit moves the clock
-- 				 of that limit, and the admitted steps that are visible enter the ready set. A step of a limit that fell
-- 				 behind and is passed over keeps the tag it competed with, at most one of each lane in a call, so that the
-- 				 admissions of a heavier key cannot put it behind again each time. A limit with a rate that a given fairness
-- 				 key waits under is judged as a whole.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_limit_names	- Limit names whose waiting steps are all judged
-- 		p_limit_keys	- The key of each limit name, at the same position; the empty string for none
-- 		p_fairness_keys	- Fairness keys whose waiting steps are judged, under whatever limit
-- 		p_admitted		- Returns the number of steps admitted
-- Notes			:A lane is the waiting steps that share every bound: one limit name and key and, where the hub has a cap,
-- 				 one fairness key. A lane gives at most as many steps as it has room for, so only its head is read, and a
-- 				 long backlog of a capped key is never read through. Without a cap a weighted hub reads, of each level, the
-- 				 first steps behind the clock of a limit and the first from it on.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_admit_steps(
	p_hub			TEXT,
	p_limit_names	TEXT[],
	p_limit_keys	TEXT[],
	p_fairness_keys	TEXT[],
	INOUT p_admitted	INTEGER	DEFAULT 0
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_horizon			CONSTANT INTERVAL := INTERVAL '5 seconds';		-- WorkflowLimitConstants.RateHorizon
	v_century			CONSTANT DOUBLE PRECISION := 3153600000;		-- Seconds; keeps a long rate period inside a timestamp
	v_now				TIMESTAMPTZ := clock_timestamp();
	v_tag_scale			CONSTANT INTEGER := 1000000;		-- WorkflowLimitConstants.TAG_SCALE
	v_unplaced			CONSTANT BIGINT := 9223372036854775807;		-- The tag of a step without a place
	v_has_caps			BOOLEAN;
	v_is_weighted		BOOLEAN;
	v_default_cap		INTEGER;
	v_default_weight	INTEGER;
	-- Lanes; a NULL fairness key stands for every key.
	v_lane_names		TEXT[];
	v_lane_keys			TEXT[];
	v_lane_tenants		TEXT[];
	-- What each limit name and key has room for, by position. A NULL room is unbounded.
	v_queue_names		TEXT[];
	v_queue_keys		TEXT[];
	v_queue_judged		BOOLEAN[];
	v_queue_locked		BOOLEAN[] := ARRAY[]::BOOLEAN[];
	v_queue_rooms		INTEGER[] := ARRAY[]::INTEGER[];
	v_queue_bounds		INTEGER[] := ARRAY[]::INTEGER[];
	v_is_rate_closed	BOOLEAN[] := ARRAY[]::BOOLEAN[];
	v_intervals			INTERVAL[] := ARRAY[]::INTERVAL[];
	v_allowances		INTERVAL[] := ARRAY[]::INTERVAL[];
	v_next_tokens		TIMESTAMPTZ[] := ARRAY[]::TIMESTAMPTZ[];
	v_wake_ats			TIMESTAMPTZ[] := ARRAY[]::TIMESTAMPTZ[];
	-- The clocks of weighted order, three for each limit name and key: High, Normal and Low.
	v_served			BIGINT[] := ARRAY[]::BIGINT[];
	v_clocks			BIGINT[];
	v_slot_of_clock		INTEGER;
	-- The clocks when the call began: those above, and those of the ready steps, one for each level.
	v_served_at_start	BIGINT[];
	v_ready_at_start	BIGINT[];
	-- What each counted fairness key has room for.
	v_tenants			TEXT[] := ARRAY[]::TEXT[];
	v_tenant_rooms		INTEGER[] := ARRAY[]::INTEGER[];
	v_given				TEXT[];
	v_checked			TEXT[];
	v_capped			TEXT[];
	v_caps				INTEGER[];
	v_locked			TEXT[];
	v_room				INTEGER;
	v_bound				INTEGER;
	v_interval			INTERVAL;
	v_allowance			INTERVAL;
	v_next_token		TIMESTAMPTZ;
	v_seconds			DOUBLE PRECISION;
	v_limit				RECORD;
	v_step				RECORD;
	v_queue				INTEGER;
	v_slot				INTEGER;
	v_due				TIMESTAMPTZ;
	v_base				TIMESTAMPTZ;
	v_start				TIMESTAMPTZ;
	v_candidates		UUID[];
	v_tags				BIGINT[];
	v_ranks				BIGINT[];
	-- The steps of limits that fell behind, in the order they were compared, and the tags they competed with.
	v_passed			UUID[] := ARRAY[]::UUID[];
	v_passed_tags		BIGINT[] := ARRAY[]::BIGINT[];
	v_skipped			UUID[] := ARRAY[]::UUID[];
	v_ids				UUID[];
	v_starts			TIMESTAMPTZ[];
	v_came_due			UUID[];
	v_is_repeat			BOOLEAN;
BEGIN
	p_admitted := 0;

	SELECT h.has_caps, h.is_fairness_enabled, h.default_max_running, COALESCE(h.default_weight, 1)
	INTO v_has_caps, v_is_weighted, v_default_cap, v_default_weight
	FROM workflow.hubs AS h
	WHERE h.name = p_hub;

	v_has_caps := COALESCE(v_has_caps, FALSE);
	v_is_weighted := COALESCE(v_is_weighted, FALSE);

	SELECT COALESCE(array_agg(q.limit_name), ARRAY[]::TEXT[]), COALESCE(array_agg(q.limit_key), ARRAY[]::TEXT[]),
		COALESCE(array_agg(TRUE), ARRAY[]::BOOLEAN[])
	INTO v_queue_names, v_queue_keys, v_queue_judged
	FROM (
		SELECT DISTINCT u.limit_name, u.limit_key
		FROM unnest(p_limit_names, p_limit_keys) AS u(limit_name, limit_key)
		WHERE u.limit_name IS NOT NULL
	) AS q;

	v_given := ARRAY(SELECT DISTINCT u.fairness_key FROM unnest(p_fairness_keys) AS u(fairness_key) WHERE u.fairness_key IS NOT NULL);
	v_checked := v_given;

	IF v_is_weighted THEN
		-- A step that came due takes its place under the row of its key; one another call holds is left to a later call.
		-- The tag is written out, or the planner could not use the index of the steps without a place.
		v_came_due := ARRAY(
			SELECT s.message_id
			FROM workflow.step_messages AS s
			JOIN workflow.fairness_keys AS k ON k.hub = s.hub AND k.fairness_key = s.fairness_key
			WHERE s.hub = p_hub AND s.visible_at = 'infinity' AND s.fair_tag = 9223372036854775807 AND s.available_at <= v_now
			FOR UPDATE SKIP LOCKED
		);

		IF cardinality(v_came_due) > 0 THEN
			CALL workflow.sp_tag_steps(p_hub, v_came_due);
		END IF;
	END IF;

	-- First the room of the keys given, so that a full one is not walked, then that of the keys the walk finds.
	FOR v_round IN 1 .. 2 LOOP
		FOR v_index IN cardinality(v_queue_rooms) + 1 .. cardinality(v_queue_names) LOOP
			v_room := 0;
			v_bound := NULL;
			v_interval := NULL;
			v_allowance := NULL;
			v_next_token := NULL;
			v_clocks := ARRAY[0, 0, 0];

			SELECT k.next_token_at, ARRAY[k.served_high, k.served_normal, k.served_low] INTO v_next_token, v_clocks
			FROM workflow.limit_keys AS k
			WHERE k.hub = p_hub AND k.limit_name = v_queue_names[v_index] AND k.limit_key = v_queue_keys[v_index]
			FOR UPDATE SKIP LOCKED;

			v_queue_locked := array_append(v_queue_locked, FOUND);
			v_served := v_served || COALESCE(v_clocks, ARRAY[0, 0, 0]::BIGINT[]);

			IF v_queue_locked[v_index] THEN
				SELECT l.max_concurrent, l.rate_permits, l.rate_period, l.burst INTO v_limit
				FROM workflow.limits AS l
				WHERE l.hub = p_hub AND l.name = v_queue_names[v_index];

				-- A name the hub does not define keeps its steps waiting.
				IF FOUND THEN
					v_room := NULL;

					IF v_limit.max_concurrent IS NOT NULL THEN
						v_room := GREATEST(v_limit.max_concurrent - (
							SELECT count(*)
							FROM (
								SELECT 1
								FROM workflow.step_messages AS s
								WHERE s.hub = p_hub AND s.limit_name = v_queue_names[v_index] AND s.limit_key = v_queue_keys[v_index]
									AND s.visible_at < 'infinity'
								LIMIT v_limit.max_concurrent
							) AS a), 0);
					END IF;

					IF v_limit.rate_permits IS NOT NULL THEN
						v_seconds := LEAST(EXTRACT(EPOCH FROM v_limit.rate_period)::DOUBLE PRECISION / v_limit.rate_permits, v_century);
						v_interval := make_interval(secs => v_seconds);
						v_allowance := make_interval(secs => LEAST(v_seconds * (v_limit.burst - 1), v_century));
						-- No more than this can start within the horizon. One at least, so that a wake time is noted.
						v_bound := GREATEST(LEAST(floor((EXTRACT(EPOCH FROM v_horizon + v_allowance)::DOUBLE PRECISION
							- GREATEST(EXTRACT(EPOCH FROM v_next_token - v_now)::DOUBLE PRECISION, 0)) / v_seconds) + 2, 10000), 1);
					END IF;
				END IF;
			END IF;

			v_queue_rooms := array_append(v_queue_rooms, v_room);
			v_queue_bounds := array_append(v_queue_bounds, v_bound);
			v_intervals := array_append(v_intervals, v_interval);
			v_allowances := array_append(v_allowances, v_allowance);
			v_next_tokens := array_append(v_next_tokens, v_next_token);
			v_wake_ats := array_append(v_wake_ats, NULL);
			v_is_rate_closed := array_append(v_is_rate_closed, FALSE);
		END LOOP;

		-- Only a capped fairness key is counted, under the lock of its row.
		IF v_has_caps THEN
			SELECT COALESCE(array_agg(c.fairness_key), ARRAY[]::TEXT[]), array_agg(c.cap)
			INTO v_capped, v_caps
			FROM (
				SELECT u.fairness_key, COALESCE(k.max_running, CASE WHEN u.fairness_key <> '' THEN v_default_cap END) AS cap
				FROM unnest(v_checked) AS u(fairness_key)
				LEFT JOIN workflow.fairness_keys AS k ON k.hub = p_hub AND k.fairness_key = u.fairness_key
			) AS c
			WHERE c.cap IS NOT NULL;

			v_locked := ARRAY(
				SELECT k.fairness_key
				FROM workflow.fairness_keys AS k
				WHERE k.hub = p_hub AND k.fairness_key = ANY(v_capped)
				FOR UPDATE SKIP LOCKED
			);

			-- A statement of its own, so that it counts what the previous holders of the rows committed. The second
			-- condition on fairness_key lets the planner use the partial index of the admitted steps.
			v_tenants := v_tenants || v_capped;
			v_tenant_rooms := v_tenant_rooms || ARRAY(
				SELECT CASE
					WHEN c.fairness_key <> ALL(v_locked) THEN 0
					WHEN c.fairness_key = '' THEN GREATEST(c.cap - (
						SELECT count(*)
						FROM workflow.step_messages AS s
						WHERE s.hub = p_hub AND s.fairness_key = '' AND s.visible_at < 'infinity'), 0)
					ELSE GREATEST(c.cap - (
						SELECT count(*)
						FROM workflow.step_messages AS s
						WHERE s.hub = p_hub AND s.fairness_key = c.fairness_key AND s.fairness_key <> '' AND s.visible_at < 'infinity'), 0)
				END::INTEGER
				FROM unnest(v_capped, v_caps) WITH ORDINALITY AS c(fairness_key, cap, position)
				ORDER BY c.position
			);
		END IF;

		EXIT WHEN v_round = 2;

		-- The fairness keys of a judged limit and the limits of a judged fairness key are read one index seek each.
		WITH RECURSIVE judged AS (
			SELECT u.limit_name, u.limit_key, u.room
			FROM unnest(v_queue_names, v_queue_keys, v_queue_rooms) AS u(limit_name, limit_key, room)
		),
		tenants AS (
			SELECT u.fairness_key
			FROM unnest(v_given) AS u(fairness_key)
			LEFT JOIN unnest(v_tenants, v_tenant_rooms) AS r(fairness_key, room) ON r.fairness_key = u.fairness_key
			WHERE r.room IS DISTINCT FROM 0
		),
		tenant_walk AS (
			SELECT q.limit_name, q.limit_key, t.fairness_key
			FROM tenants AS t
			CROSS JOIN LATERAL (
				SELECT s.limit_name, s.limit_key
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.fairness_key = t.fairness_key AND s.limit_name > '' AND s.visible_at = 'infinity'
				ORDER BY s.limit_name, s.limit_key
				LIMIT 1
			) AS q
			WHERE v_has_caps
			UNION ALL
			SELECT q.limit_name, q.limit_key, w.fairness_key
			FROM tenant_walk AS w
			CROSS JOIN LATERAL (
				SELECT s.limit_name, s.limit_key
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.fairness_key = w.fairness_key AND s.limit_name > '' AND s.visible_at = 'infinity'
					AND (s.limit_name, s.limit_key) > (w.limit_name, w.limit_key)
				ORDER BY s.limit_name, s.limit_key
				LIMIT 1
			) AS q
		),
		-- The limits whose waiting steps are all compared. A limit with a rate is one also when only a fairness key led to
		-- it, or that key would take each new token ahead of the keys that wait longer.
		walked AS (
			SELECT j.limit_name, j.limit_key
			FROM judged AS j
			WHERE j.room IS DISTINCT FROM 0
			UNION
			SELECT w.limit_name, w.limit_key
			FROM tenant_walk AS w
			JOIN workflow.limits AS l ON l.hub = p_hub AND l.name = w.limit_name
			WHERE l.rate_permits IS NOT NULL
				AND NOT EXISTS (SELECT 1 FROM judged AS j WHERE j.limit_name = w.limit_name AND j.limit_key = w.limit_key)
		),
		limit_walk AS (
			SELECT j.limit_name, j.limit_key, f.fairness_key
			FROM walked AS j
			CROSS JOIN LATERAL (
				SELECT s.fairness_key
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.limit_name = j.limit_name AND s.limit_key = j.limit_key AND s.visible_at = 'infinity'
				ORDER BY s.fairness_key
				LIMIT 1
			) AS f
			WHERE v_has_caps
			UNION ALL
			SELECT w.limit_name, w.limit_key, f.fairness_key
			FROM limit_walk AS w
			CROSS JOIN LATERAL (
				SELECT s.fairness_key
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.limit_name = w.limit_name AND s.limit_key = w.limit_key AND s.visible_at = 'infinity'
					AND s.fairness_key > w.fairness_key
				ORDER BY s.fairness_key
				LIMIT 1
			) AS f
		),
		lanes AS (
			SELECT w.limit_name, w.limit_key, w.fairness_key
			FROM limit_walk AS w
			UNION ALL
			SELECT j.limit_name, j.limit_key, NULL
			FROM judged AS j
			WHERE NOT v_has_caps AND j.room IS DISTINCT FROM 0
			UNION ALL
			-- Not those compared above, or a step would be a candidate twice.
			SELECT w.limit_name, w.limit_key, w.fairness_key
			FROM tenant_walk AS w
			WHERE NOT EXISTS (SELECT 1 FROM judged AS j WHERE j.limit_name = w.limit_name AND j.limit_key = w.limit_key)
				AND NOT EXISTS (SELECT 1 FROM walked AS d WHERE d.limit_name = w.limit_name AND d.limit_key = w.limit_key)
			UNION ALL
			SELECT NULL, '', t.fairness_key
			FROM tenants AS t
			WHERE EXISTS (
				SELECT 1
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.limit_name IS NULL AND s.limit_key = '' AND s.fairness_key = t.fairness_key
					AND s.visible_at = 'infinity'
			)
		),
		queues AS (
			SELECT DISTINCT l.limit_name, l.limit_key
			FROM lanes AS l
			WHERE l.limit_name IS NOT NULL
				AND NOT EXISTS (SELECT 1 FROM judged AS j WHERE j.limit_name = l.limit_name AND j.limit_key = l.limit_key)
		)
		SELECT a.names, a.limit_keys, a.fairness_keys, a.found, v_queue_names || b.names, v_queue_keys || b.limit_keys,
			v_queue_judged || b.judged
		INTO v_lane_names, v_lane_keys, v_lane_tenants, v_checked, v_queue_names, v_queue_keys, v_queue_judged
		FROM (
			SELECT array_agg(l.limit_name) AS names, array_agg(l.limit_key) AS limit_keys, array_agg(l.fairness_key) AS fairness_keys,
				COALESCE(array_agg(DISTINCT l.fairness_key) FILTER (WHERE l.fairness_key <> ALL(v_given)), ARRAY[]::TEXT[]) AS found
			FROM lanes AS l
		) AS a
		CROSS JOIN (
			SELECT COALESCE(array_agg(q.limit_name), ARRAY[]::TEXT[]) AS names, COALESCE(array_agg(q.limit_key), ARRAY[]::TEXT[]) AS limit_keys,
				COALESCE(array_agg(FALSE), ARRAY[]::BOOLEAN[]) AS judged
			FROM queues AS q
		) AS b;
	END LOOP;

	IF v_is_weighted THEN
		v_served_at_start := v_served;
		SELECT array_agg(COALESCE(c.served_tag, 0) ORDER BY p.priority) INTO v_ready_at_start
		FROM (VALUES (1::SMALLINT), (2::SMALLINT), (3::SMALLINT)) AS p(priority)
		LEFT JOIN workflow.fair_clocks AS c ON c.hub = p_hub AND c.priority = p.priority;
	END IF;

	-- A pass is repeated only when a delayed step under a rate was passed over, which may hide a step behind it.
	<<pass_loop>>
	LOOP
		v_is_repeat := FALSE;
		v_ids := ARRAY[]::UUID[];
		v_starts := ARRAY[]::TIMESTAMPTZ[];

		-- The heads of the lanes, a branch for each shape so that each is an ordered index scan.
		v_candidates := ARRAY(
			WITH lanes AS (
				SELECT l.limit_name, l.limit_key, l.fairness_key, LEAST(q.room, q.bound, t.room) AS fetch_count,
					(q.position::INTEGER - 1) * 3 AS clock_base
				FROM unnest(v_lane_names, v_lane_keys, v_lane_tenants) AS l(limit_name, limit_key, fairness_key)
				LEFT JOIN unnest(v_queue_names, v_queue_keys, v_queue_rooms, v_queue_bounds) WITH ORDINALITY
					AS q(limit_name, limit_key, room, bound, position)
					ON q.limit_name = l.limit_name AND q.limit_key = l.limit_key
				LEFT JOIN unnest(v_tenants, v_tenant_rooms) AS t(fairness_key, room) ON t.fairness_key = l.fairness_key
			)
			SELECT c.message_id
			FROM lanes AS l
			CROSS JOIN LATERAL (
				SELECT s.message_id
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.limit_name = l.limit_name AND s.limit_key = l.limit_key AND s.visible_at = 'infinity'
					AND s.message_id <> ALL(v_skipped)
				ORDER BY s.priority, s.fair_tag, s.created_at
				LIMIT l.fetch_count
			) AS c
			WHERE NOT v_is_weighted AND l.limit_name IS NOT NULL AND l.fairness_key IS NULL
			UNION ALL
			SELECT c.message_id
			FROM lanes AS l
			CROSS JOIN LATERAL (VALUES (1::SMALLINT), (2::SMALLINT), (3::SMALLINT)) AS p(priority)
			CROSS JOIN LATERAL (
				(
					SELECT s.message_id
					FROM workflow.step_messages AS s
					WHERE s.hub = p_hub AND s.limit_name = l.limit_name AND s.limit_key = l.limit_key AND s.visible_at = 'infinity'
						AND s.priority = p.priority AND s.fair_tag < v_served[l.clock_base + p.priority]
						AND s.message_id <> ALL(v_skipped)
					ORDER BY s.fair_tag, s.created_at
					LIMIT l.fetch_count
				)
				UNION ALL
				(
					SELECT s.message_id
					FROM workflow.step_messages AS s
					WHERE s.hub = p_hub AND s.limit_name = l.limit_name AND s.limit_key = l.limit_key AND s.visible_at = 'infinity'
						AND s.priority = p.priority AND s.fair_tag >= v_served[l.clock_base + p.priority]
						AND s.message_id <> ALL(v_skipped)
					ORDER BY s.fair_tag, s.created_at
					LIMIT l.fetch_count
				)
			) AS c
			WHERE v_is_weighted AND l.limit_name IS NOT NULL AND l.fairness_key IS NULL
			UNION ALL
			SELECT c.message_id
			FROM lanes AS l
			CROSS JOIN LATERAL (
				SELECT s.message_id
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.limit_name = l.limit_name AND s.limit_key = l.limit_key AND s.fairness_key = l.fairness_key
					AND s.visible_at = 'infinity' AND s.message_id <> ALL(v_skipped)
				ORDER BY s.priority, s.fair_tag, s.created_at
				LIMIT l.fetch_count
			) AS c
			WHERE l.limit_name IS NOT NULL AND l.fairness_key IS NOT NULL
			UNION ALL
			SELECT c.message_id
			FROM lanes AS l
			CROSS JOIN LATERAL (
				SELECT s.message_id
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.limit_name IS NULL AND s.limit_key = '' AND s.fairness_key = l.fairness_key
					AND s.visible_at = 'infinity'
				-- limit_name leads, or the planner sorts.
				ORDER BY s.limit_name, s.priority, s.fair_tag, s.created_at
				LIMIT l.fetch_count
			) AS c
			WHERE l.limit_name IS NULL
		);

		-- An empty array would let the planner read a partial index of the tagged steps, also without weighted order.
		EXIT pass_loop WHEN cardinality(v_candidates) = 0;

		-- A lane is taken from its head, so a step competes no earlier than those before it. In a queue of a limit the
		-- clock moves with each admission, which puts the steps behind it one stride apart; only a claim moves the other.
		v_tags := NULL;
		v_ranks := NULL;
		IF v_is_weighted THEN
			SELECT array_agg(t.message_id), array_agg(t.tag), array_agg(t.tag - t.start_clock)
			INTO v_candidates, v_tags, v_ranks
			FROM (
				SELECT c.message_id, c.start_clock, max(c.competing) OVER (
						PARTITION BY c.priority, c.limit_name, c.limit_key, c.fairness_key
						ORDER BY c.fair_tag, c.created_at, c.message_id) AS tag
				FROM (
					SELECT s.message_id, s.priority, s.limit_name, s.limit_key, s.fairness_key, s.fair_tag, s.created_at,
						CASE WHEN s.limit_name IS NULL THEN v_ready_at_start[s.priority]
							ELSE v_served_at_start[(q.position::INTEGER - 1) * 3 + s.priority]
						END AS start_clock,
						CASE WHEN s.fair_tag >= v.clock THEN s.fair_tag
							-- Only a step of a limit has one.
							WHEN s.fair_admission_tag >= v.clock THEN s.fair_admission_tag
							ELSE v.clock + v_tag_scale / COALESCE(k.weight, v_default_weight)
								* CASE WHEN s.limit_name IS NULL THEN 1
									ELSE row_number() OVER (
										PARTITION BY s.priority, s.limit_name, s.limit_key, s.fairness_key
										ORDER BY s.fair_tag, s.created_at, s.message_id)
								END
						END AS competing
					FROM workflow.step_messages AS s
					LEFT JOIN unnest(v_queue_names, v_queue_keys) WITH ORDINALITY AS q(limit_name, limit_key, position)
						ON q.limit_name = s.limit_name AND q.limit_key = s.limit_key
					LEFT JOIN workflow.fair_clocks AS f ON s.limit_name IS NULL AND f.hub = p_hub AND f.priority = s.priority
					LEFT JOIN workflow.fairness_keys AS k ON k.hub = p_hub AND k.fairness_key = s.fairness_key
					CROSS JOIN LATERAL (
						SELECT COALESCE(
							CASE WHEN s.limit_name IS NULL THEN f.served_tag
								ELSE v_served[(q.position::INTEGER - 1) * 3 + s.priority]
							END, 0) AS clock
					) AS v
					WHERE s.hub = p_hub AND s.message_id = ANY(v_candidates)
				) AS c
			) AS t;
		END IF;

		FOR v_step IN
			SELECT s.message_id, s.available_at, s.rate_start_at, s.priority, s.fair_tag, c.tag, q.position AS queue_position,
				t.position AS tenant_position
			FROM unnest(v_candidates, v_tags, v_ranks) AS c(message_id, tag, rank)
			JOIN workflow.step_messages AS s ON s.hub = p_hub AND s.message_id = c.message_id
			LEFT JOIN unnest(v_queue_names, v_queue_keys) WITH ORDINALITY AS q(limit_name, limit_key, position)
				ON q.limit_name = s.limit_name AND q.limit_key = s.limit_key
			LEFT JOIN unnest(v_tenants) WITH ORDINALITY AS t(fairness_key, position) ON t.fairness_key = s.fairness_key
			WHERE s.visible_at = 'infinity'
			ORDER BY s.priority, c.rank, s.created_at, s.message_id
			FOR UPDATE OF s SKIP LOCKED
		LOOP
			v_queue := v_step.queue_position;
			v_slot := v_step.tenant_position;

			IF v_queue IS NOT NULL AND v_step.tag > v_step.fair_tag THEN
				v_passed := array_append(v_passed, v_step.message_id);
				v_passed_tags := array_append(v_passed_tags, v_step.tag);
			END IF;

			-- A NULL position or room is unbounded and does not continue.
			CONTINUE WHEN v_queue_rooms[v_queue] <= 0 OR v_tenant_rooms[v_slot] <= 0;

			v_start := v_step.rate_start_at;
			CONTINUE WHEN v_start IS NULL AND v_is_rate_closed[v_queue];

			-- Last, so that a step blocked for another reason takes no token. A step with a start time used its token.
			IF v_start IS NULL AND v_intervals[v_queue] IS NOT NULL THEN
				v_due := GREATEST(v_step.available_at, v_now);
				v_base := GREATEST(v_next_tokens[v_queue], v_due);
				v_start := GREATEST(v_due, v_base - v_allowances[v_queue]);

				IF v_start > v_now + v_horizon THEN
					v_wake_ats[v_queue] := LEAST(v_wake_ats[v_queue], v_start - v_horizon);

					IF v_step.available_at > v_now THEN
						v_skipped := array_append(v_skipped, v_step.message_id);
						v_is_repeat := TRUE;
					ELSE
						-- No step of the key that needs a token and is due now can start either.
						v_is_rate_closed[v_queue] := TRUE;
					END IF;

					CONTINUE;
				END IF;

				v_next_tokens[v_queue] := v_base + v_intervals[v_queue];
			END IF;

			IF v_queue IS NOT NULL THEN
				v_queue_rooms[v_queue] := v_queue_rooms[v_queue] - 1;

				IF v_is_weighted AND v_step.tag < v_unplaced THEN
					v_slot_of_clock := (v_queue - 1) * 3 + v_step.priority;
					v_served[v_slot_of_clock] := GREATEST(v_served[v_slot_of_clock], v_step.tag);
				END IF;
			END IF;

			IF v_slot IS NOT NULL THEN
				v_tenant_rooms[v_slot] := v_tenant_rooms[v_slot] - 1;
			END IF;

			v_ids := array_append(v_ids, v_step.message_id);
			v_starts := array_append(v_starts, v_start);
		END LOOP;

		-- The time the step was first due, so that claims keep arrival order, unless its rate lets it start only later.
		UPDATE workflow.step_messages AS u
		SET visible_at = GREATEST(u.available_at, a.start_at),
			rate_start_at = a.start_at
		FROM unnest(v_ids, v_starts) AS a(message_id, start_at)
		WHERE u.hub = p_hub AND u.message_id = a.message_id;

		IF v_is_weighted AND cardinality(v_ids) > 0 THEN
			CALL workflow.sp_enter_ready_set(p_hub, v_ids, v_now);
		END IF;

		p_admitted := p_admitted + cardinality(v_ids);
		EXIT pass_loop WHEN NOT v_is_repeat;
	END LOOP pass_loop;

	-- Of each lane the first of them that is still waiting keeps its tag. The loop above locked these rows.
	IF cardinality(v_passed) > 0 THEN
		UPDATE workflow.step_messages AS u
		SET fair_admission_tag = f.tag
		FROM (
			SELECT DISTINCT ON (s.limit_name, s.limit_key, CASE WHEN v_has_caps THEN s.fairness_key END) s.message_id, p.tag
			FROM unnest(v_passed, v_passed_tags) WITH ORDINALITY AS p(message_id, tag, position)
			JOIN workflow.step_messages AS s ON s.hub = p_hub AND s.message_id = p.message_id
			WHERE s.visible_at = 'infinity'
			ORDER BY s.limit_name, s.limit_key, CASE WHEN v_has_caps THEN s.fairness_key END, p.position
		) AS f
		WHERE u.hub = p_hub AND u.message_id = f.message_id AND u.fair_admission_tag IS DISTINCT FROM f.tag;
	END IF;

	-- A limit judged as a whole gets the wake time found now; one seen through a fairness key keeps an earlier one.
	UPDATE workflow.limit_keys AS k
	SET next_token_at = q.next_token_at,
		wake_at = CASE WHEN q.is_judged THEN q.wake_at ELSE LEAST(k.wake_at, q.wake_at) END,
		served_high = GREATEST(k.served_high, v_served[q.position::INTEGER * 3 - 2]),
		served_normal = GREATEST(k.served_normal, v_served[q.position::INTEGER * 3 - 1]),
		served_low = GREATEST(k.served_low, v_served[q.position::INTEGER * 3])
	FROM unnest(v_queue_names, v_queue_keys, v_queue_judged, v_queue_locked, v_next_tokens, v_wake_ats) WITH ORDINALITY
		AS q(limit_name, limit_key, is_judged, is_locked, next_token_at, wake_at, position)
	WHERE q.is_locked AND k.hub = p_hub AND k.limit_name = q.limit_name AND k.limit_key = q.limit_key
		AND (k.next_token_at IS DISTINCT FROM q.next_token_at
			OR k.wake_at IS DISTINCT FROM CASE WHEN q.is_judged THEN q.wake_at ELSE LEAST(k.wake_at, q.wake_at) END
			OR k.served_high < v_served[q.position::INTEGER * 3 - 2]
			OR k.served_normal < v_served[q.position::INTEGER * 3 - 1]
			OR k.served_low < v_served[q.position::INTEGER * 3]);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_admit_steps(TEXT, TEXT[], TEXT[], TEXT[], INTEGER)
	IS 'Internal: admits the waiting steps of the given limit keys and fairness keys under their limits, rates and caps, in a hub with weighted order by the tags they compete with, passing over a key that another call holds.';

-- ====================================================================================================
-- Procedure	:workflow.sp_queue_steps
-- Purpose		:As in script 00011, and in a hub with weighted order the steps are tagged before they are judged, so that
-- 				 admission takes the smallest tag.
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
BEGIN
	SELECT h.has_caps OR h.is_fairness_enabled, h.is_fairness_enabled
	INTO v_by_key, v_is_weighted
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

	WITH inserted AS (
		INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload, available_at, visible_at, created_at,
			limit_name, limit_key, priority, fairness_key)
		SELECT p_hub, p_instance_id, p_execution_id, u.payload, COALESCE(u.avail, CURRENT_TIMESTAMP),
			CASE WHEN v_by_key OR u.limit_name IS NOT NULL THEN 'infinity'::TIMESTAMPTZ ELSE COALESCE(u.avail, CURRENT_TIMESTAMP) END,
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

	IF v_by_key OR v_limit_names IS NOT NULL THEN
		CALL workflow.sp_admit_steps(p_hub, v_limit_names, v_limit_keys, v_tenants, v_admitted);
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_queue_steps(TEXT, TEXT, TEXT, TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], SMALLINT[], TEXT[], UUID[])
	IS 'Internal: queues the steps of one turn, tags them in a hub with weighted order, and admits under the lock rows of their keys those that a limit, a cap or weighted order applies to.';

-- ====================================================================================================
-- Procedure	:workflow.sp_admit_waiting_steps
-- Purpose		:As in script 00011, and in a hub with weighted order the admitted steps without a tag are tagged: those a
-- 				 lease was on when weighted order went on or the script ran. A step or a key another call holds is left to
-- 				 the next run.
-- Parameters:
-- 		p_hub		- Task hub
-- 		p_admitted	- Returns the number of steps admitted
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_admit_waiting_steps(
	p_hub				TEXT,
	INOUT p_admitted	INTEGER	DEFAULT 0
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_tenants		TEXT[];
	v_untagged		UUID[];
BEGIN
	p_admitted := 0;
	CALL workflow.sp_lock_step_hub(p_hub);

	IF NOT EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND (h.has_caps OR h.is_fairness_enabled))
		AND NOT EXISTS (SELECT 1 FROM workflow.limits AS l WHERE l.hub = p_hub) THEN
		RETURN;
	END IF;

	IF EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND h.is_fairness_enabled) THEN
		-- The key row is the lock a step is tagged under.
		v_untagged := ARRAY(
			SELECT s.message_id
			FROM workflow.step_messages AS s
			JOIN workflow.fairness_keys AS k ON k.hub = s.hub AND k.fairness_key = s.fairness_key
			WHERE s.hub = p_hub AND s.fair_tag IS NULL AND s.visible_at < 'infinity'
			FOR UPDATE SKIP LOCKED
		);

		IF cardinality(v_untagged) > 0 THEN
			CALL workflow.sp_tag_steps(p_hub, v_untagged);
		END IF;
	END IF;

	SELECT array_agg(k.limit_name), array_agg(k.limit_key)
	INTO v_limit_names, v_limit_keys
	FROM workflow.limits AS l
	JOIN workflow.limit_keys AS k ON k.hub = l.hub AND k.limit_name = l.name
	WHERE l.hub = p_hub AND EXISTS (
		SELECT 1
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.limit_name = k.limit_name AND s.limit_key = k.limit_key AND s.visible_at = 'infinity'
	);

	-- The steps under a limit are reached through it; these are the ones without one.
	v_tenants := ARRAY(
		SELECT k.fairness_key
		FROM workflow.fairness_keys AS k
		WHERE k.hub = p_hub AND EXISTS (
			SELECT 1
			FROM workflow.step_messages AS s
			WHERE s.hub = p_hub AND s.limit_name IS NULL AND s.limit_key = '' AND s.fairness_key = k.fairness_key
				AND s.visible_at = 'infinity'
		)
	);

	CALL workflow.sp_admit_steps(p_hub, v_limit_names, v_limit_keys, v_tenants, p_admitted);

	IF p_admitted > 0 THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, FALSE), '');
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_admit_waiting_steps(TEXT, INTEGER)
	IS 'Realizes IWorkflowLimitStore.AdmitWaitingStepsAsync.';

-- ====================================================================================================
-- Function		:workflow.fn_claim_step
-- Purpose		:As in script 00011, and in a hub with weighted order the step with the smallest tag of a level is taken from
-- 				 the ready set. First up to 20 due steps outside the set enter it: delayed ones, expired leases and given up
-- 				 ones. A level without a ready step falls back to the step visible longest. The claim moves the clock of its
-- 				 level to the tag it takes. It never waits: a clock row another claim holds is left as it is, and the due
-- 				 steps stay where they are while a change of limits or fairness holds or waits for the step lock.
-- Parameters:
-- 		p_hub				- Task hub
-- 		p_locked_by			- Worker that takes the lease
-- 		p_lease_duration	- Length of the lease
-- 		p_signal			- FALSE for a caller that signals the change feed after the commit
-- 		p_turn				- Claims the caller made before this one; NULL looks at High first
-- Errors		:22023 when p_lease_duration is not positive
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_claim_step(
	p_hub				TEXT,
	p_locked_by			TEXT,
	p_lease_duration	INTERVAL,
	p_signal			BOOLEAN		DEFAULT TRUE,
	p_turn				INTEGER		DEFAULT NULL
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
	-- abs, so that a counter that wrapped around still takes every turn.
	v_levels		CONSTANT SMALLINT[] := CASE abs(p_turn % 10) WHEN 8 THEN '{2,1,3}' WHEN 9 THEN '{3,1,2}' ELSE '{1,2,3}' END;
	v_level			SMALLINT;
	v_now			TIMESTAMPTZ := CURRENT_TIMESTAMP;
	v_has_rates		BOOLEAN;
	v_is_weighted	BOOLEAN;
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_admitted		INTEGER;
	v_due			UUID[];
	v_tag			BIGINT;
BEGIN
	IF p_lease_duration IS NULL OR p_lease_duration <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_lease_duration must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	SELECT h.has_rate_limits, h.is_fairness_enabled INTO v_has_rates, v_is_weighted
	FROM workflow.hubs AS h
	WHERE h.name = p_hub;

	IF v_has_rates THEN
		-- Only tried, as a claim never waits. A change judges the keys itself and a later claim refills them.
		IF pg_try_advisory_xact_lock_shared(2003200115, (hashtextextended(p_hub, 0) % 2147483647)::INTEGER) THEN
			-- Rows another claim is refilling are left to it, so that callers do not all take the same twenty.
			SELECT array_agg(d.limit_name), array_agg(d.limit_key)
			INTO v_limit_names, v_limit_keys
			FROM (
				SELECT k.limit_name, k.limit_key
				FROM workflow.limit_keys AS k
				WHERE k.hub = p_hub AND k.wake_at <= CURRENT_TIMESTAMP
				ORDER BY k.wake_at
				LIMIT 20
				FOR UPDATE SKIP LOCKED
			) AS d;

			IF v_limit_names IS NOT NULL THEN
				CALL workflow.sp_admit_steps(p_hub, v_limit_names, v_limit_keys, NULL, v_admitted);

				-- This call takes one of them; the other workers are not otherwise told of the rest.
				IF v_admitted > 1 THEN
					PERFORM pg_notify(workflow.fn_notify_channel(p_hub, FALSE), '');
				END IF;
			END IF;
		END IF;

		-- A step admitted above became visible after this transaction began.
		v_now := clock_timestamp();
	END IF;

	-- Only under the step lock, so that no change passes over a step this call holds for a moment.
	IF v_is_weighted AND pg_try_advisory_xact_lock_shared(2003200115, (hashtextextended(p_hub, 0) % 2147483647)::INTEGER) THEN
		v_due := ARRAY(
			SELECT s.message_id
			FROM workflow.step_messages AS s
			WHERE s.hub = p_hub AND NOT s.fair_ready AND s.fair_tag IS NOT NULL AND s.visible_at <= v_now
			ORDER BY s.visible_at
			LIMIT 20
			FOR UPDATE SKIP LOCKED
		);

		IF cardinality(v_due) > 0 THEN
			CALL workflow.sp_enter_ready_set(p_hub, v_due, v_now);
		END IF;
	END IF;

	-- One seek for each level and set: the indexes hold the steps of a level in order, so nothing is sorted or read past.
	FOREACH v_level IN ARRAY v_levels LOOP
		IF v_is_weighted THEN
			SELECT am.message_id INTO v_message_id
			FROM workflow.step_messages AS am
			WHERE am.hub = p_hub AND am.priority = v_level AND am.fair_ready
			ORDER BY am.fair_tag, am.created_at
			FOR UPDATE SKIP LOCKED
			LIMIT 1;

			EXIT WHEN v_message_id IS NOT NULL;
		END IF;

		SELECT am.message_id INTO v_message_id
		FROM workflow.step_messages AS am
		WHERE am.hub = p_hub AND am.priority = v_level AND am.visible_at <= v_now
		ORDER BY am.visible_at
		FOR UPDATE SKIP LOCKED
		LIMIT 1;

		EXIT WHEN v_message_id IS NOT NULL;
	END LOOP;

	IF v_message_id IS NULL THEN
		RETURN;
	END IF;

	UPDATE workflow.step_messages AS upd
	SET lock_token = v_lock_token,
		locked_by = p_locked_by,
		locked_until = v_locked_until,
		visible_at = v_locked_until,
		fair_ready = FALSE,
		dequeue_count = upd.dequeue_count + 1
	WHERE upd.hub = p_hub AND upd.message_id = v_message_id
	RETURNING upd.instance_id, upd.execution_id, upd.payload, upd.dequeue_count, upd.priority, upd.fair_tag
	INTO v_instance_id, v_execution_id, v_payload, v_dequeue_count, v_level, v_tag;

	-- The clock never goes back, and it is the last lock of the lock order. A step taken before it had a place moves
	-- none.
	IF v_is_weighted AND v_tag < 9223372036854775807 THEN
		PERFORM 1 FROM workflow.fair_clocks AS c
		WHERE c.hub = p_hub AND c.priority = v_level AND c.served_tag < v_tag
		FOR NO KEY UPDATE SKIP LOCKED;

		IF FOUND THEN
			UPDATE workflow.fair_clocks AS c SET served_tag = v_tag WHERE c.hub = p_hub AND c.priority = v_level;
		END IF;
	END IF;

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
COMMENT ON FUNCTION workflow.fn_claim_step(TEXT, TEXT, INTERVAL, BOOLEAN, INTEGER)
	IS 'Claim routine: claims one ready step message atomically, the level that p_turn picks first; within a level the step visible longest, or in a hub with weighted order the smallest tag of the ready set. It judges the limit keys whose rate is due first, which it leaves out while a change of limits holds or waits for the hub''s step lock. It waits for no lock. It signals the hub''s change feed that the step is running inside the claim''s transaction unless p_signal is FALSE, for a caller that signals after the commit.';

-- ====================================================================================================
-- Procedure	:workflow.sp_renew_step_lock
-- Purpose		:As in script 00001, and the step leaves the ready set of weighted order. A claim moves a step whose lease
-- 				 expired into that set, which it takes from without looking at the lease.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_message_id			- Claimed message's ID
-- 		p_lock_token			- Fencing token from the original claim
-- 		p_lease_duration		- How long the renewed lease lasts from now
-- 		p_new_locked_until		- OUT: the lease's new expiry time
-- Errors		:DT001 when p_lock_token is NULL or is not the token that holds the row; 22023 when p_lease_duration is NULL or
-- 				not positive
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_renew_step_lock(
	p_hub					TEXT,
	p_message_id			UUID,
	p_lock_token			UUID,
	p_lease_duration		INTERVAL,
	INOUT p_new_locked_until TIMESTAMPTZ DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_current_lock_token UUID;
BEGIN
	IF p_lease_duration IS NULL OR p_lease_duration <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_lease_duration must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	SELECT lock_token INTO v_current_lock_token
	FROM workflow.step_messages
	WHERE hub = p_hub AND message_id = p_message_id
	FOR NO KEY UPDATE;

	-- A row nobody holds has a NULL token of its own, which a NULL p_lock_token must not match.
	IF NOT FOUND OR p_lock_token IS NULL OR v_current_lock_token IS DISTINCT FROM p_lock_token THEN
		RAISE EXCEPTION 'Lock token mismatch for step message % in hub %.', p_message_id, p_hub
			USING ERRCODE = 'DT001';
	END IF;

	p_new_locked_until := CURRENT_TIMESTAMP + p_lease_duration;

	UPDATE workflow.step_messages
	SET locked_until = p_new_locked_until,
		visible_at = p_new_locked_until,
		fair_ready = FALSE
	WHERE hub = p_hub AND message_id = p_message_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_renew_step_lock(TEXT, UUID, UUID, INTERVAL, TIMESTAMPTZ)
	IS 'Realizes IWorkflowMessageTransport.RenewStepLockAsync. Raises DT001 on a fencing mismatch or a NULL token, and 22023 for a lease that is NULL or not positive.';

-- ====================================================================================================
-- Procedure	:workflow.sp_return_steps_to_waiting
-- Purpose		:As in script 00011, and the steps no worker holds lose their tag, waiting ones included, so that they are
-- 				 tagged anew after the change.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_limit_name	- Only the steps of this limit, or NULL
-- 		p_fairness_key	- Only the steps of this fairness key, or NULL
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_return_steps_to_waiting(
	p_hub			TEXT,
	p_limit_name	TEXT,
	p_fairness_key	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
BEGIN
	WITH picked AS (
		SELECT s.message_id, s.limit_name, s.limit_key, s.rate_start_at > CURRENT_TIMESTAMP AS is_reserved
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub
			AND s.lock_token IS NULL
			AND s.visible_at < 'infinity'
			AND (p_limit_name IS NULL OR s.limit_name = p_limit_name)
			AND (p_fairness_key IS NULL OR s.fairness_key = p_fairness_key)
		FOR UPDATE SKIP LOCKED
	),
	waiting AS (
		UPDATE workflow.step_messages AS u
		SET visible_at = 'infinity',
			fair_tag = NULL,
			fair_admission_tag = NULL,
			fair_ready = FALSE,
			rate_start_at = CASE WHEN picked.is_reserved THEN NULL ELSE u.rate_start_at END
		FROM picked
		WHERE u.hub = p_hub AND u.message_id = picked.message_id
	),
	returned AS (
		SELECT p.limit_name, p.limit_key, count(*) AS starts
		FROM picked AS p
		WHERE p.is_reserved
		GROUP BY p.limit_name, p.limit_key
	)
	UPDATE workflow.limit_keys AS k
	SET next_token_at = k.next_token_at - r.starts * (l.rate_period / l.rate_permits)
	FROM returned AS r
	JOIN workflow.limits AS l ON l.hub = p_hub AND l.name = r.limit_name
	WHERE k.hub = p_hub AND k.limit_name = r.limit_name AND k.limit_key = r.limit_key AND l.rate_permits IS NOT NULL;

	-- The flag still holds its value from before the change, so this covers weighted order going off.
	IF EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND h.is_fairness_enabled) THEN
		UPDATE workflow.step_messages AS u
		SET fair_tag = NULL,
			fair_admission_tag = NULL
		WHERE u.hub = p_hub AND u.visible_at = 'infinity' AND u.fair_tag IS NOT NULL
			AND (p_limit_name IS NULL OR u.limit_name = p_limit_name)
			AND (p_fairness_key IS NULL OR u.fairness_key = p_fairness_key);
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_return_steps_to_waiting(TEXT, TEXT, TEXT)
	IS 'Internal: returns the admitted steps that no worker holds to waiting, gives their reserved start times back and takes the tags of the steps no worker holds.';

-- ====================================================================================================
-- Procedure	:workflow.sp_judge_waiting_steps
-- Purpose		:As in script 00011, and in a hub with weighted order every step without a tag that no lease is on is tagged
-- 				 before the waiting steps are judged: those the change took the tag of, and the whole backlog when weighted
-- 				 order goes on.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_limit_names	- As returned by sp_lock_judged_keys
-- 		p_limit_keys	- As returned by sp_lock_judged_keys
-- 		p_fairness_keys	- As returned by sp_lock_judged_keys
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_judge_waiting_steps(
	p_hub			TEXT,
	p_limit_names	TEXT[],
	p_limit_keys	TEXT[],
	p_fairness_keys	TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_untagged	UUID[];
	v_admitted	INTEGER;
BEGIN
	-- The latest next start a rate allows is one interval after its burst. The bound of 100 years keeps a very long period
	-- inside the range of a timestamp.
	UPDATE workflow.limit_keys AS k
	SET wake_at = NULL,
		next_token_at = CASE
			WHEN k.next_token_at IS NULL OR l.rate_permits IS NULL THEN k.next_token_at
			ELSE LEAST(k.next_token_at, CURRENT_TIMESTAMP
				+ make_interval(secs => LEAST(EXTRACT(EPOCH FROM l.rate_period)::DOUBLE PRECISION / l.rate_permits * l.burst, 3153600000)))
		END
	FROM unnest(p_limit_names, p_limit_keys) AS u(limit_name, limit_key)
	LEFT JOIN workflow.limits AS l ON l.hub = p_hub AND l.name = u.limit_name
	WHERE k.hub = p_hub AND k.limit_name = u.limit_name AND k.limit_key = u.limit_key;

	IF EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND h.is_fairness_enabled) THEN
		v_untagged := ARRAY(
			SELECT s.message_id
			FROM workflow.step_messages AS s
			WHERE s.hub = p_hub AND s.lock_token IS NULL AND s.fair_tag IS NULL
		);
		CALL workflow.sp_tag_steps(p_hub, v_untagged);
	END IF;

	CALL workflow.sp_admit_steps(p_hub, p_limit_names, p_limit_keys, p_fairness_keys, v_admitted);

	IF v_admitted > 0 THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, FALSE), '');
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_judge_waiting_steps(TEXT, TEXT[], TEXT[], TEXT[])
	IS 'Internal: after a change of limits, caps or weighted order, applies the rate bound, tags the untagged steps, admits the waiting ones and wakes the workers.';

-- ====================================================================================================
-- Backlog
-- Purpose	:Tags the steps already queued in each hub that has weighted order on, as a change of its settings would.
-- 			 A second run finds them tagged. A leased step gets no tag.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_hub			TEXT;
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_fairness_keys	TEXT[];
	v_due			UUID[];
BEGIN
	FOR v_hub IN SELECT h.name FROM workflow.hubs AS h WHERE h.is_fairness_enabled ORDER BY h.name LOOP
		CALL workflow.sp_lock_limit_hub(v_hub);
		CALL workflow.sp_lock_judged_keys(v_hub, NULL, NULL, v_limit_names, v_limit_keys, v_fairness_keys);
		CALL workflow.sp_judge_waiting_steps(v_hub, v_limit_names, v_limit_keys, v_fairness_keys);

		-- The steps admitted before this script are claimed in weighted order from the ready set. Locked, so that a
		-- step a worker claims meanwhile does not enter it.
		v_due := ARRAY(
			SELECT s.message_id
			FROM workflow.step_messages AS s
			WHERE s.hub = v_hub AND NOT s.fair_ready AND s.fair_tag IS NOT NULL AND s.visible_at <= clock_timestamp()
			FOR UPDATE SKIP LOCKED
		);
		CALL workflow.sp_enter_ready_set(v_hub, v_due, clock_timestamp());
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- Ownership	:The recreated routines keep their owner and grants. The new one is internal: no role is granted it.
-- ====================================================================================================
ALTER PROCEDURE workflow.sp_enter_ready_set(TEXT, UUID[], TIMESTAMPTZ) OWNER TO goldbull_owner;
REVOKE ALL ON PROCEDURE workflow.sp_enter_ready_set(TEXT, UUID[], TIMESTAMPTZ) FROM PUBLIC;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('workflow', 12, '00012-step-fairness.pgsql')
ON CONFLICT DO NOTHING;
