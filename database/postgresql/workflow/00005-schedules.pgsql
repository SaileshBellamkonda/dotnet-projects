-- ====================================================================================================
-- Workflow Schema - Schedules
-- Purpose:        Stores the workflow schedules of a task hub.
--                 Added: the table workflow.schedules and the routines sp_create_schedule, sp_update_schedule,
--                 sp_set_schedule_paused, sp_delete_schedule, fn_get_schedule, fn_query_schedules, fn_claim_schedule,
--                 sp_complete_schedule_round and sp_start_scheduled, with the helpers fn_schedule_instance_runs and
--                 sp_start_schedule_instances.
--                 Recreated: sp_delete_hub, which now deletes the schedules of the hub.
--                 The write routines return no row: a caller reads the result with fn_get_schedule in the same
--                 transaction, which sees it because the written row stays locked until the commit.
-- Errors:         DT006 - Schedule already exists: sp_create_schedule was given an id the hub already has.
--                 DT007 - Schedule limit reached: the hub already holds 1000 schedules.
--                 DT008 - Schedule revision conflict: the schedule is at another revision than the one the caller named.
--                 40001 - With a message that begins 'late key': a start met an instance that others kept creating and
--                         removing; nothing is applied and the caller repeats the call.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 4 (script 00004-step-catalog.pgsql). Run it as a superuser, or as a role that is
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
		RAISE EXCEPTION 'Script workflow/00005-schedules.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (4, 5) THEN
		RAISE EXCEPTION 'Script workflow/00005-schedules.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:workflow.schedules
-- Purpose	:One row for each schedule of a hub: the definition, where the schedule stands and the lease of the scheduler
-- 			 that works on it. A schedule is due when next_action_at is not after the clock of the database.
-- 			 revision rises with every update, pause and resume, and with nothing else.
-- 			 The audit trigger fires only when the revision changes, so updated_at and updated_by name the last change a
-- 			 caller made and not the lease and round writes of the scheduler (docs/dev/sql.md).
-- Columns:
-- 		hub					- Task hub (TEXT, 1 to 255 characters)
-- 		schedule_id			- Id of the schedule, compared and ordered ordinally (TEXT, 1 to 200 characters)
-- 		workflow_name		- Workflow that is started (TEXT, 1 to 255 characters)
-- 		workflow_version	- Version of the workflow (TEXT, optional)
-- 		input				- Input of every start, as given (TEXT, optional, at most 65536 bytes)
-- 		tags				- Tags of every start (JSONB, optional)
-- 		is_hidden			- Whether the started instances are hidden (BOOLEAN)
-- 		cron				- Cron expression; this or run_interval is set (TEXT, optional)
-- 		run_interval		- Time between two starts; this or cron is set (INTERVAL, optional)
-- 		time_zone_id		- IANA time zone the cron expression is read in (TEXT)
-- 		start_at			- No start before it (TIMESTAMPTZ, optional)
-- 		end_at				- No start after it (TIMESTAMPTZ, optional)
-- 		overlap				- Skip, BufferOne, AllowAll or TerminateRunning (TEXT)
-- 		catch_up_window		- How far back a late due time is still acted on (INTERVAL)
-- 		note				- Free text of whoever set the schedule up (TEXT, optional)
-- 		paused				- Whether nothing is due (BOOLEAN)
-- 		revision			- Rises with every change a caller makes (BIGINT)
-- 		next_due_at			- Next due time (TIMESTAMPTZ, NULL when nothing is due)
-- 		next_action_at		- When the schedule can next be claimed (TIMESTAMPTZ, NULL for never)
-- 		last_due_at			- Latest due time acted on (TIMESTAMPTZ, optional)
-- 		buffered_due_at		- Due time that waits for the running instance (TIMESTAMPTZ, optional)
-- 		recent_instance_ids	- Instances started most recently, oldest first (TEXT[])
-- 		missed_count		- Due times missed (BIGINT)
-- 		skipped_count		- Due times left out (BIGINT)
-- 		last_error			- What went wrong in the last round (TEXT, optional)
-- 		lock_token			- Lease of the scheduler that claimed the schedule (UUID, optional)
-- 		locked_until		- When the lease ends (TIMESTAMPTZ, set with lock_token)
-- 		created_at			- Creation timestamp (TIMESTAMPTZ)
-- 		created_by			- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at			- Time of the last change a caller made (TIMESTAMPTZ)
-- 		updated_by			- Who made it, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_schedules							- Primary key on (hub, schedule_id)
-- 		chk_schedules_hub						- hub has 1 to 255 characters
-- 		chk_schedules_schedule_id				- schedule_id has 1 to 200 characters, none of / \ % . or a control character
-- 		chk_schedules_workflow_name				- workflow_name has 1 to 255 characters
-- 		chk_schedules_workflow_version_length	- Limits workflow_version to 255 characters
-- 		chk_schedules_input_size				- Limits input to 65536 bytes
-- 		chk_schedules_timing					- Exactly one of cron and run_interval is set
-- 		chk_schedules_time_zone_id_length		- Limits time_zone_id to 255 characters
-- 		chk_schedules_overlap					- overlap is one of the four policies
-- 		chk_schedules_revision					- revision is at least 1
-- 		chk_schedules_counts					- The counts are not negative
-- 		chk_schedules_lease						- lock_token and locked_until are set together
-- 		chk_schedules_created_by_length			- Limits created_by to 255 characters
-- 		chk_schedules_updated_by_length			- Limits updated_by to 255 characters
-- Indexes:
-- 		idx_schedules_next_action_at			- (hub, next_action_at) of the schedules that can be claimed
-- 		idx_schedules_workflow_name				- (hub, workflow_name)
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.schedules (
	hub					TEXT		NOT NULL,									-- Task hub
	schedule_id			TEXT		COLLATE "C" NOT NULL,						-- Schedule id
	workflow_name		TEXT		NOT NULL,									-- Workflow name
	workflow_version	TEXT,													-- Workflow version
	input				TEXT,													-- Input of every start
	tags				JSONB,													-- Tags of every start
	is_hidden			BOOLEAN		NOT NULL DEFAULT FALSE,						-- Hidden instances
	cron				TEXT,													-- Cron expression
	run_interval		INTERVAL,												-- Interval
	time_zone_id		TEXT		NOT NULL,									-- Time zone of the cron expression
	start_at			TIMESTAMPTZ,											-- First allowed start
	end_at				TIMESTAMPTZ,											-- Last allowed start
	overlap				TEXT		NOT NULL,									-- Overlap policy
	catch_up_window		INTERVAL	NOT NULL,									-- Catch-up window
	note				TEXT,													-- Note
	paused				BOOLEAN		NOT NULL DEFAULT FALSE,						-- Paused
	revision			BIGINT		NOT NULL DEFAULT 1,							-- Revision
	next_due_at			TIMESTAMPTZ,											-- Next due time
	next_action_at		TIMESTAMPTZ,											-- Next claim
	last_due_at			TIMESTAMPTZ,											-- Last due time
	buffered_due_at		TIMESTAMPTZ,											-- Waiting due time
	recent_instance_ids	TEXT[]		NOT NULL DEFAULT '{}',						-- Recent instances
	missed_count		BIGINT		NOT NULL DEFAULT 0,							-- Missed due times
	skipped_count		BIGINT		NOT NULL DEFAULT 0,							-- Skipped due times
	last_error			TEXT,													-- Last error
	lock_token			UUID,													-- Lease token
	locked_until		TIMESTAMPTZ,											-- Lease end
	created_at			TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- Creation timestamp
	created_by			TEXT		NOT NULL DEFAULT core.get_actor(),			-- Created by (audit actor)
	updated_at			TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- Last change timestamp
	updated_by			TEXT		NOT NULL DEFAULT core.get_actor(),			-- Last changed by (audit actor)

	CONSTRAINT pk_schedules							PRIMARY KEY (hub, schedule_id),
	CONSTRAINT chk_schedules_hub					CHECK (char_length(hub) BETWEEN 1 AND 255),
	CONSTRAINT chk_schedules_schedule_id			CHECK (char_length(schedule_id) BETWEEN 1 AND 200 AND schedule_id !~ '[/\\%.\u0001-\u001f\u007f-\u009f]'),
	CONSTRAINT chk_schedules_workflow_name			CHECK (char_length(workflow_name) BETWEEN 1 AND 255),
	CONSTRAINT chk_schedules_workflow_version_length	CHECK (char_length(workflow_version) <= 255),
	CONSTRAINT chk_schedules_input_size				CHECK (octet_length(input) <= 65536),
	CONSTRAINT chk_schedules_timing					CHECK (num_nonnulls(cron, run_interval) = 1),
	CONSTRAINT chk_schedules_time_zone_id_length	CHECK (char_length(time_zone_id) <= 255),
	CONSTRAINT chk_schedules_overlap				CHECK (overlap IN ('Skip', 'BufferOne', 'AllowAll', 'TerminateRunning')),
	CONSTRAINT chk_schedules_revision				CHECK (revision >= 1),
	CONSTRAINT chk_schedules_counts					CHECK (missed_count >= 0 AND skipped_count >= 0),
	CONSTRAINT chk_schedules_lease					CHECK ((lock_token IS NULL) = (locked_until IS NULL)),
	CONSTRAINT chk_schedules_created_by_length		CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_schedules_updated_by_length		CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.schedules OWNER TO goldbull_owner;

COMMENT ON TABLE workflow.schedules
	IS 'Workflow schedules of the task hubs. updated_at and updated_by name the last change a caller made, not a write of the scheduler.';
COMMENT ON COLUMN workflow.schedules.hub IS 'Task hub.';
COMMENT ON COLUMN workflow.schedules.schedule_id IS 'Id of the schedule, compared and ordered ordinally.';
COMMENT ON COLUMN workflow.schedules.workflow_name IS 'Workflow that is started.';
COMMENT ON COLUMN workflow.schedules.workflow_version IS 'Version of the workflow.';
COMMENT ON COLUMN workflow.schedules.input IS 'Input of every start, as given.';
COMMENT ON COLUMN workflow.schedules.tags IS 'Tags of every start.';
COMMENT ON COLUMN workflow.schedules.is_hidden IS 'Whether the started instances are hidden.';
COMMENT ON COLUMN workflow.schedules.cron IS 'Cron expression; this or run_interval is set.';
COMMENT ON COLUMN workflow.schedules.run_interval IS 'Time between two starts; this or cron is set.';
COMMENT ON COLUMN workflow.schedules.time_zone_id IS 'IANA time zone the cron expression is read in.';
COMMENT ON COLUMN workflow.schedules.start_at IS 'No start before it.';
COMMENT ON COLUMN workflow.schedules.end_at IS 'No start after it.';
COMMENT ON COLUMN workflow.schedules.overlap IS 'Overlap policy: Skip, BufferOne, AllowAll or TerminateRunning.';
COMMENT ON COLUMN workflow.schedules.catch_up_window IS 'How far back a late due time is still acted on.';
COMMENT ON COLUMN workflow.schedules.note IS 'Free text of whoever set the schedule up.';
COMMENT ON COLUMN workflow.schedules.paused IS 'Whether nothing is due.';
COMMENT ON COLUMN workflow.schedules.revision IS 'Rises with every update, pause and resume.';
COMMENT ON COLUMN workflow.schedules.next_due_at IS 'Next due time; NULL when nothing is due.';
COMMENT ON COLUMN workflow.schedules.next_action_at IS 'When the schedule can next be claimed; NULL for never.';
COMMENT ON COLUMN workflow.schedules.last_due_at IS 'Latest due time acted on.';
COMMENT ON COLUMN workflow.schedules.buffered_due_at IS 'Due time that waits for the running instance to end.';
COMMENT ON COLUMN workflow.schedules.recent_instance_ids IS 'Instances started most recently, oldest first.';
COMMENT ON COLUMN workflow.schedules.missed_count IS 'Due times missed.';
COMMENT ON COLUMN workflow.schedules.skipped_count IS 'Due times left out.';
COMMENT ON COLUMN workflow.schedules.last_error IS 'What went wrong in the last round.';
COMMENT ON COLUMN workflow.schedules.lock_token IS 'Lease of the scheduler that claimed the schedule.';
COMMENT ON COLUMN workflow.schedules.locked_until IS 'When the lease ends.';
COMMENT ON COLUMN workflow.schedules.created_at IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.schedules.created_by IS 'Audit actor that created the row.';
COMMENT ON COLUMN workflow.schedules.updated_at IS 'Time of the last change a caller made.';
COMMENT ON COLUMN workflow.schedules.updated_by IS 'Audit actor of that change.';

-- ====================================================================================================
-- Index	:idx_schedules_next_action_at
-- Purpose	:The schedules of a hub that can be claimed, the longest due first.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_schedules_next_action_at
	ON workflow.schedules (hub, next_action_at)
	WHERE next_action_at IS NOT NULL;
COMMENT ON INDEX workflow.idx_schedules_next_action_at
	IS 'The schedules of a hub that can be claimed, the longest due first.';

-- ====================================================================================================
-- Index	:idx_schedules_workflow_name
-- Purpose	:The schedules of one workflow.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_schedules_workflow_name
	ON workflow.schedules (hub, workflow_name);
COMMENT ON INDEX workflow.idx_schedules_workflow_name
	IS 'The schedules of one workflow.';

-- ====================================================================================================
-- Trigger	:tr_schedules_audit_columns
-- Purpose	:Sets updated_at and updated_by when a caller changes the schedule, which raises the revision.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_schedules_audit_columns
	BEFORE UPDATE ON workflow.schedules
	FOR EACH ROW
	WHEN (OLD.revision IS DISTINCT FROM NEW.revision)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_schedules_audit_columns ON workflow.schedules
	IS 'Sets the audit columns when the revision changes.';

-- ====================================================================================================
-- Procedure	:workflow.sp_create_schedule
-- Purpose		:Stores a new schedule with revision 1. Takes the hub's row first, as every routine that creates rows of a
-- 				 hub does. The limit of 1000 schedules is counted without a lock on the other creates, so concurrent ones
-- 				 can pass it by a few.
-- Parameters:
-- 		p_hub				- Task hub
-- 		p_schedule_id		- Id of the schedule
-- 		p_workflow_name		- Workflow that is started
-- 		p_workflow_version	- Version of the workflow, or NULL
-- 		p_input				- Input of every start, or NULL
-- 		p_tags				- Tags of every start, or NULL
-- 		p_is_hidden			- Whether the started instances are hidden
-- 		p_cron				- Cron expression, or NULL
-- 		p_interval			- Interval, or NULL
-- 		p_time_zone_id		- IANA time zone id
-- 		p_start_at			- First allowed start, or NULL
-- 		p_end_at			- Last allowed start, or NULL
-- 		p_overlap			- Skip, BufferOne, AllowAll or TerminateRunning
-- 		p_catch_up_window	- Catch-up window
-- 		p_note				- Note, or NULL
-- 		p_next_due_at		- First due time, when the schedule can first be claimed, or NULL
-- 		p_actor				- Who creates it, or NULL or empty when nobody is named
-- Errors		:DT006 when the hub has the id, DT007 when the hub is full, DT003 when the hub is deleted while the call
-- 				 waits, and the SQLSTATE of the constraint for a value the table refuses.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_create_schedule(
	p_hub				TEXT,
	p_schedule_id		TEXT,
	p_workflow_name		TEXT,
	p_workflow_version	TEXT,
	p_input				TEXT,
	p_tags				JSONB,
	p_is_hidden			BOOLEAN,
	p_cron				TEXT,
	p_interval			INTERVAL,
	p_time_zone_id		TEXT,
	p_start_at			TIMESTAMPTZ,
	p_end_at			TIMESTAMPTZ,
	p_overlap			TEXT,
	p_catch_up_window	INTERVAL,
	p_note				TEXT,
	p_next_due_at		TIMESTAMPTZ,
	p_actor				TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	CALL workflow.sp_lock_hub(p_hub);

	IF (SELECT count(*) FROM workflow.schedules AS s WHERE s.hub = p_hub) >= 1000 THEN
		RAISE EXCEPTION 'Hub % already holds 1000 schedules.', p_hub
			USING ERRCODE = 'DT007';
	END IF;

	-- The audit actor of this transaction (core.get_actor()).
	IF p_actor <> '' THEN
		PERFORM set_config('app.user', p_actor, TRUE);
	END IF;

	INSERT INTO workflow.schedules (
		hub, schedule_id, workflow_name, workflow_version, input, tags, is_hidden, cron, run_interval, time_zone_id,
		start_at, end_at, overlap, catch_up_window, note, next_due_at, next_action_at)
	VALUES (
		p_hub, p_schedule_id, p_workflow_name, p_workflow_version, p_input, p_tags, p_is_hidden, p_cron, p_interval, p_time_zone_id,
		p_start_at, p_end_at, p_overlap, p_catch_up_window, p_note, p_next_due_at, p_next_due_at)
	ON CONFLICT (hub, schedule_id) DO NOTHING;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'Schedule % already exists.', p_schedule_id
			USING ERRCODE = 'DT006';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_create_schedule(TEXT, TEXT, TEXT, TEXT, TEXT, JSONB, BOOLEAN, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, TIMESTAMPTZ, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, TEXT)
	IS 'Realizes IWorkflowScheduleStore.CreateScheduleAsync. Raises DT006 for a taken id and DT007 when the hub holds 1000 schedules.';

-- ====================================================================================================
-- Procedure	:workflow.sp_update_schedule
-- Purpose		:Replaces the definition of a schedule, raises its revision, ends a lease on it and clears a buffered due
-- 				 time. A paused schedule stays paused and gets no due time. The recent instance ids, the counts and the
-- 				 last error are kept. A schedule the hub does not have changes nothing.
-- 				 Holds one row, so it is outside the row-lock order (docs/dev/sql.md).
-- Parameters:
-- 		p_hub ... p_note		- As sp_create_schedule
-- 		p_next_due_at			- Next due time under the new definition, or NULL
-- 		p_expected_revision		- The revision the caller read
-- 		p_actor					- Who changes it, or NULL or empty when nobody is named
-- Errors		:DT008 when the schedule is at another revision.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_update_schedule(
	p_hub				TEXT,
	p_schedule_id		TEXT,
	p_workflow_name		TEXT,
	p_workflow_version	TEXT,
	p_input				TEXT,
	p_tags				JSONB,
	p_is_hidden			BOOLEAN,
	p_cron				TEXT,
	p_interval			INTERVAL,
	p_time_zone_id		TEXT,
	p_start_at			TIMESTAMPTZ,
	p_end_at			TIMESTAMPTZ,
	p_overlap			TEXT,
	p_catch_up_window	INTERVAL,
	p_note				TEXT,
	p_next_due_at		TIMESTAMPTZ,
	p_expected_revision	BIGINT,
	p_actor				TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_revision	BIGINT;
BEGIN
	SELECT s.revision
	INTO v_revision
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id
	FOR NO KEY UPDATE;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	IF v_revision IS DISTINCT FROM p_expected_revision THEN
		RAISE EXCEPTION 'Schedule % is at revision %, not %.', p_schedule_id, v_revision, p_expected_revision
			USING ERRCODE = 'DT008';
	END IF;

	IF p_actor <> '' THEN
		PERFORM set_config('app.user', p_actor, TRUE);
	END IF;

	UPDATE workflow.schedules AS s
	SET
		workflow_name = p_workflow_name,
		workflow_version = p_workflow_version,
		input = p_input,
		tags = p_tags,
		is_hidden = p_is_hidden,
		cron = p_cron,
		run_interval = p_interval,
		time_zone_id = p_time_zone_id,
		start_at = p_start_at,
		end_at = p_end_at,
		overlap = p_overlap,
		catch_up_window = p_catch_up_window,
		note = p_note,
		revision = s.revision + 1,
		next_due_at = CASE WHEN s.paused THEN NULL ELSE p_next_due_at END,
		next_action_at = CASE WHEN s.paused THEN NULL ELSE p_next_due_at END,
		buffered_due_at = NULL,
		lock_token = NULL,
		locked_until = NULL
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_update_schedule(TEXT, TEXT, TEXT, TEXT, TEXT, JSONB, BOOLEAN, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, TIMESTAMPTZ, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, BIGINT, TEXT)
	IS 'Realizes IWorkflowScheduleStore.UpdateScheduleAsync. Raises DT008 for a stale revision; an unknown id changes nothing.';

-- ====================================================================================================
-- Procedure	:workflow.sp_set_schedule_paused
-- Purpose		:Pauses or resumes a schedule, raises its revision, ends a lease on it and clears a buffered due time. A
-- 				 paused schedule has no due time, so it is never claimed. A resume sets the due time it is given. A
-- 				 schedule the hub does not have changes nothing. Holds one row.
-- Parameters:
-- 		p_hub				- Task hub
-- 		p_schedule_id		- Id of the schedule
-- 		p_paused			- TRUE to pause, FALSE to resume
-- 		p_next_due_at		- Next due time of a resume; a pause ignores it
-- 		p_expected_revision	- The revision the caller read, or NULL to take the schedule as it is
-- 		p_actor				- Who changes it, or NULL or empty when nobody is named
-- Errors		:DT008 when p_expected_revision is given and the schedule is at another revision.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_set_schedule_paused(
	p_hub				TEXT,
	p_schedule_id		TEXT,
	p_paused			BOOLEAN,
	p_next_due_at		TIMESTAMPTZ,
	p_expected_revision	BIGINT,
	p_actor				TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_revision	BIGINT;
BEGIN
	SELECT s.revision
	INTO v_revision
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id
	FOR NO KEY UPDATE;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	IF p_expected_revision IS NOT NULL AND v_revision <> p_expected_revision THEN
		RAISE EXCEPTION 'Schedule % is at revision %, not %.', p_schedule_id, v_revision, p_expected_revision
			USING ERRCODE = 'DT008';
	END IF;

	IF p_actor <> '' THEN
		PERFORM set_config('app.user', p_actor, TRUE);
	END IF;

	UPDATE workflow.schedules AS s
	SET
		paused = p_paused,
		revision = s.revision + 1,
		next_due_at = CASE WHEN p_paused THEN NULL ELSE p_next_due_at END,
		next_action_at = CASE WHEN p_paused THEN NULL ELSE p_next_due_at END,
		buffered_due_at = NULL,
		lock_token = NULL,
		locked_until = NULL
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_set_schedule_paused(TEXT, TEXT, BOOLEAN, TIMESTAMPTZ, BIGINT, TEXT)
	IS 'Realizes IWorkflowScheduleStore.SetSchedulePausedAsync. Raises DT008 for a stale revision; an unknown id changes nothing.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_schedule
-- Purpose		:Deletes a schedule. The instances it started are left alone.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_schedule_id	- Id of the schedule
-- 		p_deleted		- Returns TRUE when the schedule was deleted, FALSE when the hub has none with the id
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_delete_schedule(
	p_hub			TEXT,
	p_schedule_id	TEXT,
	INOUT p_deleted	BOOLEAN DEFAULT FALSE
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	DELETE FROM workflow.schedules AS s WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id;
	p_deleted := FOUND;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_schedule(TEXT, TEXT, BOOLEAN)
	IS 'Realizes IWorkflowScheduleStore.DeleteScheduleAsync.';

-- ====================================================================================================
-- Function		:workflow.fn_get_schedule
-- Purpose		:One schedule of a hub. Records the row access.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_schedule_id	- Id of the schedule
-- Returns		:One row, or none when the hub has no schedule with the id.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_schedule(
	p_hub			TEXT,
	p_schedule_id	TEXT
)
RETURNS TABLE (
	schedule_id			TEXT,
	workflow_name		TEXT,
	workflow_version	TEXT,
	input				TEXT,
	tags				JSONB,
	is_hidden			BOOLEAN,
	cron				TEXT,
	run_interval		INTERVAL,
	time_zone_id		TEXT,
	start_at			TIMESTAMPTZ,
	end_at				TIMESTAMPTZ,
	overlap				TEXT,
	catch_up_window		INTERVAL,
	note				TEXT,
	paused				BOOLEAN,
	revision			BIGINT,
	next_due_at			TIMESTAMPTZ,
	last_due_at			TIMESTAMPTZ,
	recent_instance_ids	TEXT[],
	buffered_due_at		TIMESTAMPTZ,
	missed_count		BIGINT,
	skipped_count		BIGINT,
	last_error			TEXT,
	created_at			TIMESTAMPTZ,
	created_by			TEXT,
	updated_at			TIMESTAMPTZ,
	updated_by			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	RETURN QUERY
	SELECT
		s.schedule_id, s.workflow_name, s.workflow_version, s.input, s.tags, s.is_hidden, s.cron, s.run_interval, s.time_zone_id,
		s.start_at, s.end_at, s.overlap, s.catch_up_window, s.note, s.paused, s.revision, s.next_due_at, s.last_due_at,
		s.recent_instance_ids, s.buffered_due_at, s.missed_count, s.skipped_count, s.last_error, s.created_at, s.created_by,
		s.updated_at, s.updated_by
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'schedules', ARRAY[jsonb_build_object('hub', p_hub, 'schedule_id', p_schedule_id)]);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_schedule(TEXT, TEXT)
	IS 'Realizes IWorkflowScheduleStore.GetScheduleAsync; records the row access.';

-- ====================================================================================================
-- Function		:workflow.fn_query_schedules
-- Purpose		:The schedules of a hub that pass the filters, ordered by id (ordinal). Records the access of every row
-- 				 returned.
-- Parameters:
-- 		p_hub					- Task hub
-- 		p_id_pattern			- Glob pattern the id has to match (fn_name_pattern_to_like), or NULL
-- 		p_workflow_name_pattern	- Glob pattern the workflow name has to match, or NULL
-- 		p_name_patterns			- Workflow names the caller may see (fn_name_allowed), or NULL for no restriction
-- 		p_page_size				- Largest number of rows, 100 when NULL, held between 1 and 1001, so that a caller can ask for one
-- 								  row beyond a page of 1000 to learn whether more follow
-- 		p_after_id				- Only ids after this one, the last id of the previous page, or NULL
-- Returns		:The columns of fn_get_schedule.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_query_schedules(
	p_hub					TEXT,
	p_id_pattern			TEXT,
	p_workflow_name_pattern	TEXT,
	p_name_patterns			TEXT[],
	p_page_size				INTEGER,
	p_after_id				TEXT
)
RETURNS TABLE (
	schedule_id			TEXT,
	workflow_name		TEXT,
	workflow_version	TEXT,
	input				TEXT,
	tags				JSONB,
	is_hidden			BOOLEAN,
	cron				TEXT,
	run_interval		INTERVAL,
	time_zone_id		TEXT,
	start_at			TIMESTAMPTZ,
	end_at				TIMESTAMPTZ,
	overlap				TEXT,
	catch_up_window		INTERVAL,
	note				TEXT,
	paused				BOOLEAN,
	revision			BIGINT,
	next_due_at			TIMESTAMPTZ,
	last_due_at			TIMESTAMPTZ,
	recent_instance_ids	TEXT[],
	buffered_due_at		TIMESTAMPTZ,
	missed_count		BIGINT,
	skipped_count		BIGINT,
	last_error			TEXT,
	created_at			TIMESTAMPTZ,
	created_by			TEXT,
	updated_at			TIMESTAMPTZ,
	updated_by			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_rows			workflow.schedules[];
	v_primary_keys	JSONB[];
BEGIN
	-- One read, so the rows returned are the rows that passed the filters.
	SELECT array_agg(page ORDER BY page.schedule_id)
	INTO v_rows
	FROM (
		SELECT s.*
		FROM workflow.schedules AS s
		WHERE s.hub = p_hub
			AND (p_after_id IS NULL OR s.schedule_id > p_after_id)
			AND (p_id_pattern IS NULL OR s.schedule_id LIKE workflow.fn_name_pattern_to_like(p_id_pattern))
			AND (p_workflow_name_pattern IS NULL OR s.workflow_name LIKE workflow.fn_name_pattern_to_like(p_workflow_name_pattern))
			AND (p_name_patterns IS NULL OR workflow.fn_name_allowed(p_name_patterns, s.workflow_name))
		ORDER BY s.schedule_id
		LIMIT LEAST(GREATEST(COALESCE(p_page_size, 100), 1), 1001)
	) AS page;

	IF v_rows IS NULL THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('hub', p_hub, 'schedule_id', r.schedule_id))
	INTO v_primary_keys
	FROM unnest(v_rows) AS r;

	CALL core.sp_record_row_access_set('workflow', 'schedules', v_primary_keys);

	RETURN QUERY
	SELECT
		r.schedule_id, r.workflow_name, r.workflow_version, r.input, r.tags, r.is_hidden, r.cron, r.run_interval, r.time_zone_id,
		r.start_at, r.end_at, r.overlap, r.catch_up_window, r.note, r.paused, r.revision, r.next_due_at, r.last_due_at,
		r.recent_instance_ids, r.buffered_due_at, r.missed_count, r.skipped_count, r.last_error, r.created_at, r.created_by,
		r.updated_at, r.updated_by
	FROM unnest(v_rows) AS r
	ORDER BY r.schedule_id COLLATE "C";
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_query_schedules(TEXT, TEXT, TEXT, TEXT[], INTEGER, TEXT)
	IS 'Realizes IWorkflowScheduleStore.QuerySchedulesAsync. Keyset-paginated on schedule_id, at most 1001 rows; records the row access.';

-- ====================================================================================================
-- Function		:workflow.fn_schedule_instance_runs
-- Purpose		:Whether an instance is a running instance of a schedule: it exists, is not in a terminal status and the
-- 				 tags of its current execution name the schedule. A pending or suspended instance counts.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_schedule_id	- Id of the schedule
-- 		p_instance_id	- Instance id
-- Returns		:TRUE or FALSE.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_schedule_instance_runs(
	p_hub			TEXT,
	p_schedule_id	TEXT,
	p_instance_id	TEXT
)
RETURNS BOOLEAN
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
	SELECT EXISTS (
		SELECT 1
		FROM workflow.instances AS i
		JOIN workflow.executions AS e ON e.hub = i.hub AND e.instance_id = i.instance_id
			AND e.execution_id = i.current_execution_id AND e.execution_created_at = i.current_execution_created_at
		WHERE i.hub = p_hub AND i.instance_id = p_instance_id
			AND i.run_status NOT IN ('Completed', 'Failed', 'Canceled', 'Terminated')
			AND e.tags ->> 'schedule.id' = p_schedule_id
	);
$BODY$;
COMMENT ON FUNCTION workflow.fn_schedule_instance_runs(TEXT, TEXT, TEXT)
	IS 'Whether an instance exists, is not finished and carries the schedule''s id in its schedule.id tag.';

-- ====================================================================================================
-- Function		:workflow.fn_claim_schedule
-- Purpose		:Leases one schedule of the hub that is due, the longest due first, and records the row access. A schedule
-- 				 is due when next_action_at is not after the clock of the database; a paused one and one with a live lease
-- 				 are left alone. FOR UPDATE SKIP LOCKED, so two claims never wait for each other or take the same row.
-- Parameters:
-- 		p_hub				- Task hub
-- 		p_lease_duration	- How long no other claim gets the schedule
-- Returns		:No row when nothing is due, else one row: the columns of fn_get_schedule, lock_token, claimed_at (the clock
-- 				 of the database at the claim) and running_instance_ids, those of the recent ids whose instance runs
-- 				 (fn_schedule_instance_runs), oldest first.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_claim_schedule(
	p_hub				TEXT,
	p_lease_duration	INTERVAL
)
RETURNS TABLE (
	schedule_id				TEXT,
	workflow_name			TEXT,
	workflow_version		TEXT,
	input					TEXT,
	tags					JSONB,
	is_hidden				BOOLEAN,
	cron					TEXT,
	run_interval			INTERVAL,
	time_zone_id			TEXT,
	start_at				TIMESTAMPTZ,
	end_at					TIMESTAMPTZ,
	overlap					TEXT,
	catch_up_window			INTERVAL,
	note					TEXT,
	paused					BOOLEAN,
	revision				BIGINT,
	next_due_at				TIMESTAMPTZ,
	last_due_at				TIMESTAMPTZ,
	recent_instance_ids		TEXT[],
	buffered_due_at			TIMESTAMPTZ,
	missed_count			BIGINT,
	skipped_count			BIGINT,
	last_error				TEXT,
	created_at				TIMESTAMPTZ,
	created_by				TEXT,
	updated_at				TIMESTAMPTZ,
	updated_by				TEXT,
	lock_token				UUID,
	claimed_at				TIMESTAMPTZ,
	running_instance_ids	TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_now			TIMESTAMPTZ := clock_timestamp();
	v_schedule_id	TEXT;
	v_token			UUID := public.uuid_generate_v4();
BEGIN
	SELECT s.schedule_id
	INTO v_schedule_id
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub
		AND s.next_action_at <= v_now
		AND NOT s.paused
		AND (s.locked_until IS NULL OR s.locked_until <= v_now)
	ORDER BY s.next_action_at, s.schedule_id
	LIMIT 1
	FOR UPDATE SKIP LOCKED;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	-- The revision stays, so the audit trigger does not fire: a claim is not a change of a caller.
	UPDATE workflow.schedules AS s
	SET lock_token = v_token, locked_until = v_now + p_lease_duration
	WHERE s.hub = p_hub AND s.schedule_id = v_schedule_id;

	CALL core.sp_record_row_access_set('workflow', 'schedules', ARRAY[jsonb_build_object('hub', p_hub, 'schedule_id', v_schedule_id)]);

	RETURN QUERY
	SELECT
		s.schedule_id, s.workflow_name, s.workflow_version, s.input, s.tags, s.is_hidden, s.cron, s.run_interval, s.time_zone_id,
		s.start_at, s.end_at, s.overlap, s.catch_up_window, s.note, s.paused, s.revision, s.next_due_at, s.last_due_at,
		s.recent_instance_ids, s.buffered_due_at, s.missed_count, s.skipped_count, s.last_error, s.created_at, s.created_by,
		s.updated_at, s.updated_by, s.lock_token, v_now,
		ARRAY(
			SELECT u.id
			FROM unnest(s.recent_instance_ids) WITH ORDINALITY AS u(id, ord)
			WHERE workflow.fn_schedule_instance_runs(p_hub, v_schedule_id, u.id)
			ORDER BY u.ord
		)
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub AND s.schedule_id = v_schedule_id;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_claim_schedule(TEXT, INTERVAL)
	IS 'Realizes IWorkflowScheduleStore.TryClaimDueScheduleAsync: leases one due schedule and returns it with the recent instances that run.';

-- ====================================================================================================
-- Procedure	:workflow.sp_start_schedule_instances
-- Purpose		:The starts of a schedule, for sp_complete_schedule_round and sp_start_scheduled only.
-- 				 One pass over the distinct instance ids of the starts and of p_other_ids, in ascending instance_id order
-- 				 (docs/dev/sql.md, Row-Lock Order). At each id an instance that exists is locked FOR NO KEY UPDATE; one of a
-- 				 start is then judged, and an absent one of a start is created here, at its place in the order, by sp_create_workflow. When another transaction created it
-- 				 first (DT002), the attempt is discarded and the instance that transaction left is judged. An instance
-- 				 counts as already started when the name of its current execution is that of the start and its
-- 				 schedule.id tag is p_schedule_id, and as taken by another otherwise. It is never replaced.
-- 				 The caller holds the hub's row (sp_lock_hub).
-- Parameters:
-- 		p_hub						- Task hub
-- 		p_schedule_id				- Id of the schedule
-- 		p_instance_ids ...			- One element for each start, as the parameters of sp_create_workflow; an id given twice
-- 									  is started once and both get its outcome
-- 		p_other_ids					- Instance ids to lock in the same pass, or NULL
-- 		p_statuses					- Returns Created, AlreadyStarted or TakenByAnother for each start, in the order given
-- 		p_held_ids					- Returns the ids whose instance row the call now holds
-- 		p_change_payloads			- NULL signals inside the transaction; an array gets the change payloads appended
-- Errors		:40001 with a message that begins 'late key' when an instance is created and removed by others again and
-- 				 again; nothing is applied and the caller repeats the call.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_start_schedule_instances(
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
	p_other_ids					TEXT[],
	INOUT p_statuses			TEXT[],
	INOUT p_held_ids			TEXT[],
	INOUT p_change_payloads		TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_key		TEXT;
	v_position	INTEGER;
	v_attempt	INTEGER;
	v_execution	RECORD;
	v_created	TEXT[];
BEGIN
	p_statuses := array_fill(NULL::TEXT, ARRAY[COALESCE(cardinality(p_instance_ids), 0)]);
	p_held_ids := ARRAY[]::TEXT[];

	<<key_loop>>
	FOR v_key IN
		SELECT DISTINCT u.id
		FROM unnest(COALESCE(p_instance_ids, ARRAY[]::TEXT[]) || COALESCE(p_other_ids, ARRAY[]::TEXT[])) AS u(id)
		WHERE u.id IS NOT NULL
		ORDER BY u.id
	LOOP
		v_position := array_position(p_instance_ids, v_key);

		IF v_position IS NULL THEN
			PERFORM 1 FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = v_key FOR NO KEY UPDATE;

			IF FOUND THEN
				p_held_ids := array_append(p_held_ids, v_key);
			END IF;

			CONTINUE key_loop;
		END IF;

		v_attempt := 0;

		<<attempt_loop>>
		LOOP
			PERFORM 1 FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = v_key FOR NO KEY UPDATE;

			IF FOUND THEN
				-- A statement of its own, so that it sees what the holder of the row committed.
				SELECT e.name, e.tags ->> 'schedule.id' AS schedule_id
				INTO v_execution
				FROM workflow.instances AS i
				JOIN workflow.executions AS e ON e.hub = i.hub AND e.instance_id = i.instance_id
					AND e.execution_id = i.current_execution_id AND e.execution_created_at = i.current_execution_created_at
				WHERE i.hub = p_hub AND i.instance_id = v_key;

				p_statuses[v_position] := CASE
					WHEN v_execution.name = p_names[v_position] AND v_execution.schedule_id = p_schedule_id THEN 'AlreadyStarted'
					ELSE 'TakenByAnother'
				END;
				EXIT attempt_loop;
			END IF;

			BEGIN
				v_created := CASE WHEN p_change_payloads IS NULL THEN NULL ELSE ARRAY[]::TEXT[] END;

				-- No dedupe status, so an instance that exists is never replaced.
				CALL workflow.sp_create_workflow(p_hub, v_key, p_execution_ids[v_position], p_execution_created_ats[v_position],
					p_names[v_position], p_versions[v_position], p_start_payloads[v_position], p_tags[v_position],
					p_scheduled_start_times[v_position], ARRAY[]::TEXT[], p_is_hidden[v_position], v_created);

				p_statuses[v_position] := 'Created';
				p_change_payloads := p_change_payloads || v_created;
				EXIT attempt_loop;
			EXCEPTION
				WHEN SQLSTATE 'DT002' THEN
					v_attempt := v_attempt + 1;

					IF v_attempt >= 3 THEN
						RAISE EXCEPTION 'late key: an instance this call must create was created and removed by other transactions again and again; nothing was applied, repeat the call.'
							USING ERRCODE = '40001';
					END IF;
			END;
		END LOOP attempt_loop;

		p_held_ids := array_append(p_held_ids, v_key);
	END LOOP key_loop;

	-- The outcome was written at the first position of an id.
	p_statuses := ARRAY(
		SELECT p_statuses[array_position(p_instance_ids, u.id)]
		FROM unnest(p_instance_ids) WITH ORDINALITY AS u(id, ord)
		ORDER BY u.ord
	);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_start_schedule_instances(TEXT, TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], TEXT[], JSONB[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TEXT[], TEXT[], TEXT[])
	IS 'Internal: locks and creates the instances of the starts of a schedule in one ascending pass and says what became of each.';

-- ====================================================================================================
-- Procedure	:workflow.sp_complete_schedule_round
-- Purpose		:Applies a round to a claimed schedule and ends the lease, all in one transaction. Row-lock order
-- 				 (docs/dev/sql.md): the hub's row, the schedule's row, then every instance row of the starts and the
-- 				 terminations in one ascending pass. The terminations are queued only when at least one start was created,
-- 				 and only to instances that exist. The ids of the starts that were created or had already started join the
-- 				 recent ids; past 32, those whose instance does not run leave first, oldest first. A start taken by another
-- 				 instance is not tracked and replaces p_last_error with a message that says so. The revision stays.
-- Parameters:
-- 		p_hub								- Task hub
-- 		p_schedule_id						- Id of the claimed schedule
-- 		p_lock_token						- Token of the claim
-- 		p_instance_ids ...					- The starts, as sp_start_schedule_instances takes them
-- 		p_termination_instance_ids ...		- The termination messages: target, payload, available at (or NULL for now)
-- 		p_next_due_at ... p_last_error		- The state after the round; NULL clears, the increments are added
-- 		p_statuses							- Returns NULL when the token no longer holds (nothing is changed), else the
-- 											  outcome of each start in the order given, empty for a round without one
-- 		p_change_payloads					- As for sp_send_messages: NULL signals inside the transaction; a non-NULL
-- 											  array returns the change payloads for the caller to send after the commit
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_complete_schedule_round(
	p_hub							TEXT,
	p_schedule_id					TEXT,
	p_lock_token					UUID,
	p_instance_ids					TEXT[],
	p_execution_ids					TEXT[],
	p_execution_created_ats			TIMESTAMPTZ[],
	p_names							TEXT[],
	p_versions						TEXT[],
	p_start_payloads				TEXT[],
	p_tags							JSONB[],
	p_scheduled_start_times			TIMESTAMPTZ[],
	p_is_hidden						BOOLEAN[],
	p_termination_instance_ids		TEXT[],
	p_termination_payloads			TEXT[],
	p_termination_available_ats		TIMESTAMPTZ[],
	p_next_due_at					TIMESTAMPTZ,
	p_next_action_at				TIMESTAMPTZ,
	p_last_due_at					TIMESTAMPTZ,
	p_buffered_due_at				TIMESTAMPTZ,
	p_missed_increment				BIGINT,
	p_skipped_increment				BIGINT,
	p_last_error					TEXT,
	INOUT p_statuses				TEXT[]	DEFAULT NULL,
	INOUT p_change_payloads			TEXT[]	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_token			UUID;
	v_recent		TEXT[];
	v_held			TEXT[];
	v_targets		TEXT[];
	v_payloads		TEXT[];
	v_available_ats	TIMESTAMPTZ[];
	v_sent			TEXT[];
	v_taken			TEXT;
BEGIN
	p_statuses := NULL;

	-- The hub's row first, so that sp_delete_hub waits for this round or this round fails.
	CALL workflow.sp_lock_hub(p_hub);

	SELECT s.lock_token, s.recent_instance_ids
	INTO v_token, v_recent
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id
	FOR NO KEY UPDATE;

	IF NOT FOUND OR v_token IS DISTINCT FROM p_lock_token OR p_lock_token IS NULL THEN
		RETURN;
	END IF;

	CALL workflow.sp_start_schedule_instances(p_hub, p_schedule_id, p_instance_ids, p_execution_ids, p_execution_created_ats,
		p_names, p_versions, p_start_payloads, p_tags, p_scheduled_start_times, p_is_hidden, p_termination_instance_ids,
		p_statuses, v_held, p_change_payloads);

	IF 'Created' = ANY(p_statuses) THEN
		SELECT array_agg(u.id ORDER BY u.ord), array_agg(u.payload ORDER BY u.ord), array_agg(u.available_at ORDER BY u.ord)
		INTO v_targets, v_payloads, v_available_ats
		FROM unnest(p_termination_instance_ids, p_termination_payloads, p_termination_available_ats)
			WITH ORDINALITY AS u(id, payload, available_at, ord)
		WHERE u.id = ANY(v_held);

		IF v_targets IS NOT NULL THEN
			v_sent := CASE WHEN p_change_payloads IS NULL THEN NULL ELSE ARRAY[]::TEXT[] END;

			-- Every target is held already, so the pass of the send waits for nothing.
			CALL workflow.sp_send_messages(p_hub, v_targets, v_payloads, v_available_ats, array_fill(FALSE, ARRAY[cardinality(v_targets)]),
				ARRAY[]::TEXT[], ARRAY[]::TIMESTAMPTZ[], ARRAY[]::TEXT[], ARRAY[]::TEXT[], p_change_payloads => v_sent);

			p_change_payloads := p_change_payloads || v_sent;
		END IF;
	END IF;

	v_recent := v_recent || ARRAY(
		SELECT u.id
		FROM unnest(p_instance_ids, p_statuses) WITH ORDINALITY AS u(id, status, ord)
		WHERE u.status IN ('Created', 'AlreadyStarted') AND NOT (u.id = ANY(v_recent))
		GROUP BY u.id
		ORDER BY min(u.ord)
	);

	IF cardinality(v_recent) > 32 THEN
		v_recent := ARRAY(
			SELECT k.id
			FROM (
				SELECT u.id, u.ord
				FROM unnest(v_recent) WITH ORDINALITY AS u(id, ord)
				ORDER BY workflow.fn_schedule_instance_runs(p_hub, p_schedule_id, u.id) DESC, u.ord DESC
				LIMIT 32
			) AS k
			ORDER BY k.ord
		);
	END IF;

	SELECT u.id
	INTO v_taken
	FROM unnest(p_instance_ids, p_statuses) WITH ORDINALITY AS u(id, status, ord)
	WHERE u.status = 'TakenByAnother'
	ORDER BY u.ord
	LIMIT 1;

	UPDATE workflow.schedules AS s
	SET
		next_due_at = p_next_due_at,
		next_action_at = p_next_action_at,
		last_due_at = p_last_due_at,
		buffered_due_at = p_buffered_due_at,
		missed_count = s.missed_count + p_missed_increment,
		skipped_count = s.skipped_count + p_skipped_increment,
		last_error = CASE
			WHEN v_taken IS NULL THEN p_last_error
			ELSE format('Instance %s is held by an instance that is not of this schedule, so nothing was started under it.', v_taken)
		END,
		recent_instance_ids = v_recent,
		lock_token = NULL,
		locked_until = NULL
	WHERE s.hub = p_hub AND s.schedule_id = p_schedule_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_complete_schedule_round(TEXT, TEXT, UUID, TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], TEXT[], JSONB[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TEXT[], TIMESTAMPTZ[], TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ, BIGINT, BIGINT, TEXT, TEXT[], TEXT[])
	IS 'Realizes IWorkflowScheduleStore.CompleteScheduleRoundAsync: creates the instances, queues the terminations and advances the schedule under the claim''s token, all or nothing. p_statuses is NULL when the token no longer holds.';

-- ====================================================================================================
-- Procedure	:workflow.sp_start_scheduled
-- Purpose		:Starts instances for a schedule outside a round, as a manual start and a backfill do. The schedule is
-- 				 neither read nor changed. All starts of the call or none.
-- Parameters:
-- 		p_hub					- Task hub
-- 		p_schedule_id			- Id of the schedule the starts are for
-- 		p_instance_ids ...		- The starts, as sp_start_schedule_instances takes them
-- 		p_statuses				- Returns the outcome of each start in the order given
-- 		p_change_payloads		- As for sp_complete_schedule_round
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
	INOUT p_change_payloads		TEXT[]	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_held	TEXT[];
BEGIN
	CALL workflow.sp_lock_hub(p_hub);

	CALL workflow.sp_start_schedule_instances(p_hub, p_schedule_id, p_instance_ids, p_execution_ids, p_execution_created_ats,
		p_names, p_versions, p_start_payloads, p_tags, p_scheduled_start_times, p_is_hidden, NULL, p_statuses, v_held, p_change_payloads);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_start_scheduled(TEXT, TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], TEXT[], JSONB[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TEXT[])
	IS 'Realizes IWorkflowScheduleStore.StartScheduledAsync: creates the instances in one ascending pass and says for each whether it was created, had started or is taken.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_hub
-- Purpose		:As in script 00001, and it deletes the schedules of the hub too. The body is that of script 00001 with
-- 				 the one DELETE added; see that script for the lock order it relies on. The schedules are deleted after the
-- 				 pass over the instance rows: a schedule round takes the hub's row before its schedule's row, so it waits
-- 				 at the barrier or has been waited for.
-- Parameters:
-- 		p_name	- Hub name
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_delete_hub(
	p_name	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_key		TEXT;
	v_has_row	BOOLEAN;
BEGIN
	-- The barrier (see the Notes of the header). FOR UPDATE, the strength the delete of the row at the end needs.
	PERFORM 1 FROM workflow.hubs AS h WHERE h.name = p_name FOR UPDATE;
	v_has_row := FOUND;

	-- The pass (see the Notes of the header), before any other table is touched. The cursor's order IS the lock order,
	-- whatever plan the statements below take. FOR UPDATE is the strength the delete of the row needs, so the pass takes
	-- nothing the delete would not take later, and it conflicts with the FOR KEY SHARE of a log append in flight, which
	-- is therefore waited for. A key another transaction deleted since the cursor read it is not found, and is skipped.
	FOR v_key IN
		SELECT i.instance_id
		FROM workflow.instances i
		WHERE i.hub = p_name
		ORDER BY i.instance_id
	LOOP
		PERFORM 1 FROM workflow.instances i WHERE i.hub = p_name AND i.instance_id = v_key FOR UPDATE;
	END LOOP;

	-- What an instance owns, then the instance rows, under the locks above.
	DELETE FROM workflow.history WHERE hub = p_name;
	DELETE FROM workflow.executions WHERE hub = p_name;
	DELETE FROM workflow.messages WHERE hub = p_name;
	DELETE FROM workflow.step_messages WHERE hub = p_name;
	DELETE FROM workflow.instances WHERE hub = p_name;
	-- Notices go with their approvals, by the foreign key's cascade.
	DELETE FROM workflow.approvals WHERE hub = p_name;
	-- Entries go with their streams, by cascade.
	DELETE FROM workflow.log_streams WHERE hub = p_name;
	-- A worker still running registers again at its next heartbeat, and is reclaimed by maintenance once it stops.
	DELETE FROM workflow.workers WHERE hub = p_name;
	-- A round in flight holds the hub's row, so it has committed; an update or a claim of one schedule is waited for here.
	DELETE FROM workflow.schedules WHERE hub = p_name;

	IF v_has_row THEN
		-- Deactivated rather than deleted, matching sp_revoke_api_key's soft-delete convention -- a re-created
		-- hub of the same name must not silently inherit a still-active key issued to the deleted one, but the
		-- audit trail of what was issued and when is kept.
		UPDATE workflow.api_keys
		SET is_active = FALSE
		WHERE hub_name = p_name AND is_active = TRUE;

		DELETE FROM workflow.hubs WHERE name = p_name;
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_hub(TEXT)
	IS 'Deletes a hub''s storage and every instance it holds, approvals and logs included, removes its schedules, forgets its workers, and, for a hub that has a row in hubs, deletes the row and deactivates every API key the hub issued; a name with no row keeps its keys. It locks the hub''s own row first, which the routines that create rows of a hub share, so that it waits for the ones in flight; then the hub''s instance rows, one at a time in ascending instance_id order like the engine''s per-call routines, so that a checkpoint or any other call that holds an instance row and then writes the instance''s rows waits for it at that row instead of closing a cycle with it. Realizes IWorkflowStoreLifecycle.DeleteAsync.';

-- ====================================================================================================
-- Ownership and privileges	:the routines this script creates; sp_delete_hub, replaced, keeps its owner and grants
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
			AND p.proname = ANY(ARRAY['sp_create_schedule', 'sp_update_schedule', 'sp_set_schedule_paused', 'sp_delete_schedule', 'fn_get_schedule', 'fn_query_schedules', 'fn_schedule_instance_runs', 'fn_claim_schedule', 'sp_start_schedule_instances', 'sp_complete_schedule_round', 'sp_start_scheduled'])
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
VALUES ('workflow', 5, '00005-schedules.pgsql')
ON CONFLICT DO NOTHING;
