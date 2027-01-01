-- ====================================================================================================
-- Workflow Schema - Step limits
-- Purpose:        Stores the step limits, fairness settings and fairness keys of a task hub, adds what a queued step
--                 needs to wait for them, and keeps the fairness key of an instance and of a schedule.
--                 Added: the tables workflow.limits, workflow.limit_keys, workflow.fairness_keys and
--                 workflow.fair_clocks, columns of workflow.hubs, workflow.instances, workflow.step_messages and
--                 workflow.schedules, and the routines that manage limits and fairness.
--                 Recreated: the routines that create instances, checkpoint a turn, claim, abandon or complete a step, read
--                 an execution state, a schedule or the step queue, or delete instances or a hub, and sp_lock_hub. Added
--                 parameters are the last ones and have a default, added columns come last and grants are copied, so a caller of the old
--                 arguments still binds.
--                 Changed: the scopes of an API key may be 1000 characters long.
--                 Dropped: the index idx_step_messages_visible, which the index of the claim of each level replaces.
-- Lock order:    The step lock of the hub, its writer lock (both advisory, see "Hub locks"), the hub row, instance
--                 rows, fairness_keys rows by key, limit_keys rows by name and key, then step_messages rows
--                 (docs/dev/sql.md, Row-Lock Order). The index builds lock the step queue while the script applies.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 10 (script 00010-connector-definitions.pgsql). Run it as a superuser, or as a role that is
--                 already a member of goldbull_owner. Deploy it before the store packages that require it.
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
		RAISE EXCEPTION 'Script workflow/00011-step-limits.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (10, 11) THEN
		RAISE EXCEPTION 'Script workflow/00011-step-limits.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:workflow.hubs
-- Purpose	:Adds the fairness settings of a hub and two flags that tell the queue routines whether per key work is needed.
-- 			 The flags follow the limits and caps and are written by the routines that change them. default_weight is
-- 			 NULL until settings are stored, which is what "no stored settings" means.
-- ====================================================================================================
ALTER TABLE workflow.hubs
	ADD COLUMN IF NOT EXISTS has_rate_limits		BOOLEAN	NOT NULL DEFAULT FALSE,
	ADD COLUMN IF NOT EXISTS has_caps				BOOLEAN	NOT NULL DEFAULT FALSE,
	ADD COLUMN IF NOT EXISTS is_fairness_enabled	BOOLEAN	NOT NULL DEFAULT FALSE,
	ADD COLUMN IF NOT EXISTS default_weight			INTEGER	NULL,
	ADD COLUMN IF NOT EXISTS default_max_running	INTEGER	NULL;

COMMENT ON COLUMN workflow.hubs.has_rate_limits
	IS 'TRUE while a limit of the hub has a rate.';
COMMENT ON COLUMN workflow.hubs.has_caps
	IS 'TRUE while the hub has a default running cap or a fairness key with a cap.';
COMMENT ON COLUMN workflow.hubs.is_fairness_enabled
	IS 'TRUE while the hub takes its steps in weighted order.';
COMMENT ON COLUMN workflow.hubs.default_weight
	IS 'Weight of a fairness key without one of its own, 1 to 1000; NULL while no fairness settings are stored.';
COMMENT ON COLUMN workflow.hubs.default_max_running
	IS 'Running cap of a fairness key without one of its own, or NULL for none. It does not apply to the empty key.';

-- ====================================================================================================
-- Table	:workflow.instances
-- Purpose	:Adds the fairness key the instance was created with, which a snapshot returns.
-- ====================================================================================================
ALTER TABLE workflow.instances ADD COLUMN IF NOT EXISTS fairness_key TEXT NULL;
COMMENT ON COLUMN workflow.instances.fairness_key
	IS 'Tenant id the host set, in clear text also with payload encryption; NULL for none. Must hold no personal data.';

-- ====================================================================================================
-- Table	:workflow.schedules
-- Purpose	:Adds the fairness key every start of the schedule carries.
-- ====================================================================================================
ALTER TABLE workflow.schedules ADD COLUMN IF NOT EXISTS fairness_key TEXT NULL;
COMMENT ON COLUMN workflow.schedules.fairness_key
	IS 'Fairness key of every start, in clear text; NULL for none. Must hold no personal data.';

-- ====================================================================================================
-- Table	:workflow.step_messages
-- Purpose	:Adds what a queued step needs for limits, priority, caps and weighted order. Every new column has a default or
-- 			 allows NULL, so that a routine or a worker of the previous version keeps inserting: its steps are
-- 			 unlimited, Normal and without a fairness key. A step waits while visible_at is 'infinity'.
-- ====================================================================================================
ALTER TABLE workflow.step_messages
	ADD COLUMN IF NOT EXISTS limit_name		TEXT		NULL,
	ADD COLUMN IF NOT EXISTS limit_key		TEXT		NOT NULL DEFAULT '',
	ADD COLUMN IF NOT EXISTS priority		SMALLINT	NOT NULL DEFAULT 2,
	ADD COLUMN IF NOT EXISTS fairness_key	TEXT		NOT NULL DEFAULT '',
	ADD COLUMN IF NOT EXISTS fair_tag		BIGINT		NULL,
	ADD COLUMN IF NOT EXISTS fair_ready		BOOLEAN		NOT NULL DEFAULT FALSE,
	ADD COLUMN IF NOT EXISTS rate_start_at	TIMESTAMPTZ	NULL;

COMMENT ON COLUMN workflow.step_messages.limit_name
	IS 'Named limit of the step, or NULL for none.';
COMMENT ON COLUMN workflow.step_messages.limit_key
	IS 'Key within the limit; the empty string for a limit without a key or a step without a limit.';
COMMENT ON COLUMN workflow.step_messages.priority
	IS '1 High, 2 Normal, 3 Low.';
COMMENT ON COLUMN workflow.step_messages.fairness_key
	IS 'Tenant id the step runs for, in clear text; the empty string for none.';
COMMENT ON COLUMN workflow.step_messages.fair_tag
	IS 'Position in weighted order between fairness keys, smaller first; NULL while the step has none.';
COMMENT ON COLUMN workflow.step_messages.fair_ready
	IS 'TRUE while a tagged step is in the ready set of weighted order.';
COMMENT ON COLUMN workflow.step_messages.rate_start_at
	IS 'Start time the rate of the limit reserved for the step, or NULL for none.';

DO $BODY$
DECLARE
	v_check	RECORD;
BEGIN
	FOR v_check IN
		SELECT c.table_name, c.constraint_name, c.definition
		FROM (VALUES
			('hubs', 'chk_hubs_default_weight', 'CHECK (default_weight BETWEEN 1 AND 1000)'),
			('hubs', 'chk_hubs_default_max_running', 'CHECK (default_max_running >= 0)'),
			('instances', 'chk_instances_fairness_key_length', 'CHECK (char_length(fairness_key) <= 200)'),
			('schedules', 'chk_schedules_fairness_key_length', 'CHECK (char_length(fairness_key) <= 200)'),
			('step_messages', 'chk_step_messages_limit_name_length', 'CHECK (char_length(limit_name) <= 128)'),
			('step_messages', 'chk_step_messages_limit_key_length', 'CHECK (char_length(limit_key) <= 200)'),
			('step_messages', 'chk_step_messages_priority', 'CHECK (priority BETWEEN 1 AND 3)'),
			('step_messages', 'chk_step_messages_fairness_key_length', 'CHECK (char_length(fairness_key) <= 200)')
		) AS c(table_name, constraint_name, definition)
	LOOP
		IF NOT EXISTS (
			SELECT 1
			FROM pg_catalog.pg_constraint AS k
			WHERE k.conrelid = ('workflow.' || v_check.table_name)::REGCLASS AND k.conname = v_check.constraint_name
		) THEN
			-- The only dynamic text is from the fixed list above.
			EXECUTE format('ALTER TABLE workflow.%I ADD CONSTRAINT %I %s NOT VALID', v_check.table_name, v_check.constraint_name, v_check.definition);
		END IF;

		EXECUTE format('ALTER TABLE workflow.%I VALIDATE CONSTRAINT %I', v_check.table_name, v_check.constraint_name);
	END LOOP;
END;
$BODY$;

COMMENT ON CONSTRAINT chk_hubs_default_weight ON workflow.hubs
	IS 'default_weight is 1 to 1000.';
COMMENT ON CONSTRAINT chk_hubs_default_max_running ON workflow.hubs
	IS 'default_max_running is not negative.';
COMMENT ON CONSTRAINT chk_instances_fairness_key_length ON workflow.instances
	IS 'Limits fairness_key to 200 characters.';
COMMENT ON CONSTRAINT chk_schedules_fairness_key_length ON workflow.schedules
	IS 'Limits fairness_key to 200 characters.';
COMMENT ON CONSTRAINT chk_step_messages_limit_name_length ON workflow.step_messages
	IS 'Limits limit_name to 128 characters.';
COMMENT ON CONSTRAINT chk_step_messages_limit_key_length ON workflow.step_messages
	IS 'Limits limit_key to 200 characters.';
COMMENT ON CONSTRAINT chk_step_messages_priority ON workflow.step_messages
	IS 'priority is 1 (High), 2 (Normal) or 3 (Low).';
COMMENT ON CONSTRAINT chk_step_messages_fairness_key_length ON workflow.step_messages
	IS 'Limits fairness_key to 200 characters.';

-- ====================================================================================================
-- Table	:workflow.limits
-- Purpose	:One row for each named limit a hub defines: how many of its steps run at once under each key, and at what
-- 			 rate they start. Changed only by sp_set_limit and sp_delete_limit. Not hot-path.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.limits (
	hub				TEXT		NOT NULL,							-- Task hub
	name			TEXT		NOT NULL,							-- Limit name
	max_concurrent	INTEGER		NULL,								-- Steps admitted at once under each key
	rate_permits	INTEGER		NULL,								-- Starts per period
	rate_period		INTERVAL	NULL,								-- Period of the rate
	burst			INTEGER		NOT NULL DEFAULT 1,					-- Starts that may come together
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last update timestamp
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),	-- Last updated by (audit actor)

	CONSTRAINT pk_limits					PRIMARY KEY (hub, name),
	CONSTRAINT chk_limits_hub_length		CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_limits_name				CHECK (char_length(name) BETWEEN 1 AND 128),
	CONSTRAINT chk_limits_max_concurrent	CHECK (max_concurrent >= 0),
	CONSTRAINT chk_limits_rate				CHECK ((rate_permits IS NULL) = (rate_period IS NULL)),
	CONSTRAINT chk_limits_rate_permits		CHECK (rate_permits >= 1),
	CONSTRAINT chk_limits_rate_period		CHECK (rate_period > INTERVAL '0'),
	CONSTRAINT chk_limits_burst				CHECK (burst >= 1),
	CONSTRAINT chk_limits_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_limits_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.limits OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.limits
	IS 'Named step limits of each hub: concurrency and start rate under each key.';
COMMENT ON COLUMN workflow.limits.max_concurrent
	IS 'Most steps admitted at once under each key, or NULL for no such bound.';
COMMENT ON COLUMN workflow.limits.rate_permits
	IS 'Steps that start per rate_period under each key, or NULL for no rate.';
COMMENT ON COLUMN workflow.limits.burst
	IS 'Steps that may start together before the rate spaces them.';

-- ====================================================================================================
-- Trigger	:tr_limits_audit_columns
-- Purpose	:Keeps updated_at and updated_by of workflow.limits.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_limits_audit_columns
	BEFORE UPDATE ON workflow.limits
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_limits_audit_columns ON workflow.limits
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:workflow.fairness_keys
-- Purpose	:One row for each fairness key that is configured or has been used by a cap or weighted order: its weight and
-- 			 running cap, and the lock under which the steps of the key are admitted and tagged. A row without a
-- 			 configuration is removed once no step has had the key for a while. Not hot-path.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.fairness_keys (
	hub				TEXT		NOT NULL,							-- Task hub
	fairness_key	TEXT		NOT NULL,							-- Tenant id, empty for none
	weight			INTEGER		NULL,								-- Share in weighted order
	max_running		INTEGER		NULL,								-- Running cap
	is_configured	BOOLEAN		NOT NULL DEFAULT FALSE,				-- Set by the operator or the host
	idle_since		TIMESTAMPTZ	NULL,								-- First cleanup that found no step
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last update timestamp
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),	-- Last updated by (audit actor)

	CONSTRAINT pk_fairness_keys						PRIMARY KEY (hub, fairness_key),
	CONSTRAINT chk_fairness_keys_hub_length			CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_fairness_keys_key_length			CHECK (char_length(fairness_key) <= 200),
	CONSTRAINT chk_fairness_keys_weight				CHECK (weight BETWEEN 1 AND 1000),
	CONSTRAINT chk_fairness_keys_max_running		CHECK (max_running >= 0),
	CONSTRAINT chk_fairness_keys_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_fairness_keys_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.fairness_keys OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.fairness_keys
	IS 'Weight and running cap of fairness keys, and the lock row of each key.';
COMMENT ON COLUMN workflow.fairness_keys.fairness_key
	IS 'Tenant id in clear text, the empty string for work without one. Must hold no personal data.';
COMMENT ON COLUMN workflow.fairness_keys.weight
	IS 'Share of the key in weighted order, 1 to 1000; NULL takes the default of the hub.';
COMMENT ON COLUMN workflow.fairness_keys.max_running
	IS 'Most steps of the key admitted at once; NULL takes the default of the hub.';
COMMENT ON COLUMN workflow.fairness_keys.is_configured
	IS 'TRUE for a row an operator or the host set, which cleanup keeps.';
COMMENT ON COLUMN workflow.fairness_keys.idle_since
	IS 'When cleanup first found the unconfigured key without a queued step; NULL while it has one.';

-- ====================================================================================================
-- Trigger	:tr_fairness_keys_audit_columns
-- Purpose	:Keeps updated_at and updated_by of workflow.fairness_keys.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_fairness_keys_audit_columns
	BEFORE UPDATE ON workflow.fairness_keys
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_fairness_keys_audit_columns ON workflow.fairness_keys
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:workflow.limit_keys
-- Purpose	:One row for each limit name and key that has had a step: the lock under which its steps are admitted, the
-- 			 next time its rate allows a start and the clocks of its weighted order. Hot-path: no audit trigger.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.limit_keys (
	hub				TEXT		NOT NULL,							-- Task hub
	limit_name		TEXT		NOT NULL,							-- Limit name
	limit_key		TEXT		NOT NULL DEFAULT '',				-- Key within the limit, empty for none
	next_token_at	TIMESTAMPTZ	NULL,								-- Next time the rate allows a start
	wake_at			TIMESTAMPTZ	NULL,								-- When waiting steps are to be judged again
	served_high		BIGINT		NOT NULL DEFAULT 0,					-- Fairness clock of the High level
	served_normal	BIGINT		NOT NULL DEFAULT 0,					-- Fairness clock of the Normal level
	served_low		BIGINT		NOT NULL DEFAULT 0,					-- Fairness clock of the Low level
	idle_since		TIMESTAMPTZ	NULL,								-- First cleanup that found no step
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)

	CONSTRAINT pk_limit_keys					PRIMARY KEY (hub, limit_name, limit_key),
	CONSTRAINT chk_limit_keys_hub_length		CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_limit_keys_limit_name_length	CHECK (char_length(limit_name) BETWEEN 1 AND 128),
	CONSTRAINT chk_limit_keys_limit_key_length	CHECK (char_length(limit_key) <= 200),
	CONSTRAINT chk_limit_keys_created_by_length	CHECK (char_length(created_by) <= 255)
)
-- Admission rewrites these rows often (the settings of workflow.instances).
WITH (
	fillfactor = 80,
	autovacuum_vacuum_scale_factor = 0.02,
	autovacuum_vacuum_threshold = 25,
	autovacuum_analyze_scale_factor = 0.02
);
ALTER TABLE workflow.limit_keys OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.limit_keys
	IS 'Lock row, rate state and fairness clocks of each limit name and key. Hot-path (see schema header).';
COMMENT ON COLUMN workflow.limit_keys.next_token_at
	IS 'Earliest time the rate of the limit allows the next start, or NULL.';
COMMENT ON COLUMN workflow.limit_keys.wake_at
	IS 'When a claim judges the waiting steps of the key again, because its rate kept one waiting; NULL for none.';
COMMENT ON COLUMN workflow.limit_keys.idle_since
	IS 'When cleanup first found no queued step under the key; NULL while it has one.';

-- ====================================================================================================
-- Table	:workflow.fair_clocks
-- Purpose	:The stored clock of weighted order for the steps of a level that no limit queues, which a claim moves forward
-- 			 as it serves. Three rows for a hub that has had weighted order on. Hot-path: no audit trigger.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.fair_clocks (
	hub			TEXT		NOT NULL,							-- Task hub
	priority	SMALLINT	NOT NULL,							-- Level
	served_tag	BIGINT		NOT NULL DEFAULT 0,					-- Latest tag served
	created_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by	TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)

	CONSTRAINT pk_fair_clocks						PRIMARY KEY (hub, priority),
	CONSTRAINT chk_fair_clocks_hub_length			CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_fair_clocks_priority				CHECK (priority BETWEEN 1 AND 3),
	CONSTRAINT chk_fair_clocks_created_by_length	CHECK (char_length(created_by) <= 255)
)
-- Every claim that serves a later tag updates its row: free space keeps the updates on their page.
WITH (fillfactor = 50);
ALTER TABLE workflow.fair_clocks OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.fair_clocks
	IS 'Stored clock of weighted order for each hub and level. Hot-path (see schema header).';
COMMENT ON COLUMN workflow.fair_clocks.served_tag
	IS 'Largest tag served of the level; a key that fell behind rejoins one stride above it.';

-- ====================================================================================================
-- Table	:workflow.api_keys
-- Purpose	:Raises the bound of scopes. A key that holds every scope of the API except the store and admin ones, the
-- 			 limit ones included, is longer than the 500 characters of script 00001.
-- ====================================================================================================
ALTER TABLE workflow.api_keys
	DROP CONSTRAINT IF EXISTS chk_api_keys_scopes_length,
	ADD CONSTRAINT chk_api_keys_scopes_length CHECK (char_length(scopes) <= 1000);
COMMENT ON CONSTRAINT chk_api_keys_scopes_length ON workflow.api_keys
	IS 'Limits scopes to 1000 characters.';

-- ====================================================================================================
-- Index	:idx_step_messages_priority
-- Purpose	:The claim of each level. Building it and the indexes below locks the step queue. It takes the place of
-- 			 idx_step_messages_visible of script 00001, which only the claim used and every claim would keep writing.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_priority ON workflow.step_messages (hub, priority, visible_at);
COMMENT ON INDEX workflow.idx_step_messages_priority
	IS 'Claim of the oldest visible step of one level.';

DROP INDEX IF EXISTS workflow.idx_step_messages_visible;

-- ====================================================================================================
-- Index	:idx_step_messages_waiting
-- Purpose	:The waiting steps of a limit and key in the order they are admitted.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_waiting ON workflow.step_messages (hub, limit_name, limit_key, priority, fair_tag, created_at)
	WHERE visible_at = 'infinity';
COMMENT ON INDEX workflow.idx_step_messages_waiting
	IS 'Admission of the next waiting step of a limit and key, in order.';

-- ====================================================================================================
-- Index	:idx_step_messages_waiting_key
-- Purpose	:The waiting steps of one fairness key within a limit and key.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_waiting_key ON workflow.step_messages (hub, limit_name, limit_key, fairness_key, priority, fair_tag, created_at)
	WHERE visible_at = 'infinity';
COMMENT ON INDEX workflow.idx_step_messages_waiting_key
	IS 'The waiting steps of one fairness key within a limit and key.';

-- ====================================================================================================
-- Index	:idx_step_messages_waiting_fairness
-- Purpose	:The limit names and keys under which a fairness key waits, which a freed place of the key is offered to.
-- 			 The condition on limit_name, which a query has to say, keeps the planner from taking this index for the walk
-- 			 over the fairness keys of one limit.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_waiting_fairness ON workflow.step_messages (hub, fairness_key, limit_name, limit_key)
	WHERE visible_at = 'infinity' AND limit_name > '';
COMMENT ON INDEX workflow.idx_step_messages_waiting_fairness
	IS 'The limit names and keys under which the steps of a fairness key wait.';

-- ====================================================================================================
-- Index	:idx_step_messages_admitted_limit
-- Purpose	:The count of admitted steps under a limit and key.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_admitted_limit ON workflow.step_messages (hub, limit_name, limit_key)
	WHERE visible_at < 'infinity' AND limit_name IS NOT NULL;
COMMENT ON INDEX workflow.idx_step_messages_admitted_limit
	IS 'Counts the admitted steps of a limit and key.';

-- ====================================================================================================
-- Index	:idx_step_messages_admitted_key
-- Purpose	:The count of admitted steps of a fairness key. A query has to say fairness_key <> '' for the planner to
-- 			 use it.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_admitted_key ON workflow.step_messages (hub, fairness_key)
	WHERE visible_at < 'infinity' AND fairness_key <> '';
COMMENT ON INDEX workflow.idx_step_messages_admitted_key
	IS 'Counts the admitted steps of a fairness key. Steps without a key, the most common ones, are left out of it.';

-- ====================================================================================================
-- Index	:idx_limit_keys_wake
-- Purpose	:The limit keys a claim judges again.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_limit_keys_wake ON workflow.limit_keys (hub, wake_at) WHERE wake_at IS NOT NULL;
COMMENT ON INDEX workflow.idx_limit_keys_wake
	IS 'The limit keys whose waiting steps are due to be judged again.';

-- ====================================================================================================
-- Hub locks
-- ====================================================================================================
-- A row lock cannot keep traffic off a change: a new FOR KEY SHARE passes a waiting FOR UPDATE. So two advisory locks
-- of a hub come before its row, and PostgreSQL holds a new shared request back while an exclusive one waits. Both are
-- held to the end of the transaction, and no routine takes either while it holds a row lock, unless it holds that
-- advisory lock already.
--   Step lock   (2003200115, the bytes of wfhs): shared by the routines that queue, release or admit steps, exclusive
--               in the routines that change limits or fairness and in sp_delete_hub. A claim only tries it.
--   Writer lock (2003200119, the bytes of wfhw): shared by every caller of sp_lock_hub, exclusive in sp_delete_hub. A
--               change of limits does not take it, so a send or a heartbeat never waits for one.
-- The second key is (hashtextextended(hub, 0) % 2147483647)::INTEGER. Two hubs with the same value only wait for each
-- other more than they need to. The two-key form does not meet the one-key locks of other scripts.

-- ====================================================================================================
-- Procedure	:workflow.sp_lock_hub
-- Purpose		:As in script 00001, and it takes the writer lock of the hub shared before the row, so that sp_delete_hub is
-- 				 not held off for as long as calls overlap.
-- Parameters:
-- 		p_hub	- Hub name
-- Errors		:DT003 when the hub's row was deleted while this call waited
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_lock_hub(
	p_hub	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_existed	BOOLEAN;
BEGIN
	-- Looked at first, without waiting: this sees the row of a hub that is being deleted.
	v_existed := EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub);

	PERFORM pg_advisory_xact_lock_shared(2003200119, (hashtextextended(p_hub, 0) % 2147483647)::INTEGER);
	PERFORM 1 FROM workflow.hubs AS h WHERE h.name = p_hub FOR KEY SHARE;

	IF NOT FOUND AND v_existed THEN
		RAISE EXCEPTION 'Hub % was deleted while this call waited for it; nothing was written.', p_hub
			USING ERRCODE = 'DT003';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_lock_hub(TEXT)
	IS 'Takes a hub''s writer lock and its row FOR KEY SHARE for a routine that creates rows of the hub. Raises DT003 when the row was there and a deletion removed it while the call waited; a hub with no row is not refused.';

-- ====================================================================================================
-- Procedure	:workflow.sp_lock_step_hub
-- Purpose		:sp_lock_hub for a routine that queues, releases or admits steps: it takes the step lock of the hub shared
-- 				 first, so that a change of limits or fairness that waits goes ahead of this call.
-- Parameters:
-- 		p_hub	- Hub name
-- Errors		:DT003 when the hub's row was deleted while this call waited
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_lock_step_hub(
	p_hub	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_existed	BOOLEAN;
BEGIN
	v_existed := EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub);

	PERFORM pg_advisory_xact_lock_shared(2003200115, (hashtextextended(p_hub, 0) % 2147483647)::INTEGER);
	CALL workflow.sp_lock_hub(p_hub);

	-- The hub may have been deleted while the step lock was waited for, which sp_lock_hub cannot tell.
	IF v_existed AND NOT EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub) THEN
		RAISE EXCEPTION 'Hub % was deleted while this call waited for it; nothing was written.', p_hub
			USING ERRCODE = 'DT003';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_lock_step_hub(TEXT)
	IS 'Internal: takes a hub''s step lock shared and then sp_lock_hub, for a routine that queues, releases or admits steps. Raises DT003 as sp_lock_hub does.';

-- ====================================================================================================
-- Internal routines of limits and fairness
-- ====================================================================================================
-- Every routine that changes a limit, a setting or a fairness key runs the same steps in one transaction: take the step
-- lock exclusive and the hub row, take the key rows, return the admitted steps nobody holds to waiting, apply the
-- change, and judge the waiting steps again. The step lock keeps the queueing, release and admission routines out, and
-- those that arrive while the change waits queue behind it, so traffic cannot hold it off.

-- ====================================================================================================
-- Procedure	:workflow.sp_lock_limit_hub
-- Purpose		:Takes the step lock of the hub exclusive, registers the hub and takes its row, so that changes of one hub run
-- 				 one at a time and no step is queued, released or admitted beside one. FOR NO KEY UPDATE lets the FOR KEY
-- 				 SHARE of a call that touches no step pass.
-- Parameters:
-- 		p_hub	- Task hub
-- Errors		:DT003 when the hub was deleted while this call waited for it
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_lock_limit_hub(
	p_hub	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_existed	BOOLEAN;
BEGIN
	v_existed := EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub);

	-- Before the insert, whose uncommitted row another call could be waiting for.
	PERFORM pg_advisory_xact_lock(2003200115, (hashtextextended(p_hub, 0) % 2147483647)::INTEGER);

	-- A hub that was there and was deleted while this call waited is not registered again.
	IF NOT v_existed THEN
		CALL workflow.sp_ensure_hub(p_hub);
	END IF;

	PERFORM 1 FROM workflow.hubs AS h WHERE h.name = p_hub FOR NO KEY UPDATE;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'Hub % was deleted while this call waited for it; nothing was written.', p_hub
			USING ERRCODE = 'DT003';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_lock_limit_hub(TEXT)
	IS 'Internal: takes a hub''s step lock exclusive, registers the hub and locks its row FOR NO KEY UPDATE for a change of limits or fairness.';

-- ====================================================================================================
-- Procedure	:workflow.sp_lock_admission_keys
-- Purpose		:Takes the key rows a call admits under, in the one order: fairness keys ascending, then limit names and keys
-- 				 ascending. A row that is absent is inserted at its place. Waits for another holder, so it must be called
-- 				 before any step_messages row is locked.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_fairness_keys	- Fairness keys; NULL and repeated elements are ignored
-- 		p_limit_names	- Limit names; NULL elements are ignored
-- 		p_limit_keys	- The key of each limit name, at the same position; the empty string for none
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_lock_admission_keys(
	p_hub			TEXT,
	p_fairness_keys	TEXT[],
	p_limit_names	TEXT[],
	p_limit_keys	TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_fairness_key	TEXT;
	v_limit			RECORD;
BEGIN
	-- The cursor's order is the lock order. A row that lost the insert to another call is locked on the next turn.
	FOR v_fairness_key IN
		SELECT DISTINCT u.fairness_key
		FROM unnest(p_fairness_keys) AS u(fairness_key)
		WHERE u.fairness_key IS NOT NULL
		ORDER BY u.fairness_key
	LOOP
		LOOP
			PERFORM 1 FROM workflow.fairness_keys AS k WHERE k.hub = p_hub AND k.fairness_key = v_fairness_key FOR UPDATE;
			EXIT WHEN FOUND;

			INSERT INTO workflow.fairness_keys (hub, fairness_key)
			VALUES (p_hub, v_fairness_key)
			ON CONFLICT (hub, fairness_key) DO NOTHING;
			EXIT WHEN FOUND;
		END LOOP;
	END LOOP;

	FOR v_limit IN
		SELECT DISTINCT u.limit_name, u.limit_key
		FROM unnest(p_limit_names, p_limit_keys) AS u(limit_name, limit_key)
		WHERE u.limit_name IS NOT NULL
		ORDER BY u.limit_name, u.limit_key
	LOOP
		LOOP
			PERFORM 1 FROM workflow.limit_keys AS k
			WHERE k.hub = p_hub AND k.limit_name = v_limit.limit_name AND k.limit_key = v_limit.limit_key
			FOR UPDATE;
			EXIT WHEN FOUND;

			INSERT INTO workflow.limit_keys (hub, limit_name, limit_key)
			VALUES (p_hub, v_limit.limit_name, v_limit.limit_key)
			ON CONFLICT (hub, limit_name, limit_key) DO NOTHING;
			EXIT WHEN FOUND;
		END LOOP;
	END LOOP;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_lock_admission_keys(TEXT, TEXT[], TEXT[], TEXT[])
	IS 'Internal: locks fairness_keys rows and then limit_keys rows in ascending order, inserting the absent ones at their place.';

-- ====================================================================================================
-- Procedure	:workflow.sp_admit_steps
-- Purpose		:Admits the waiting steps of the given limit names and keys and of the given fairness keys that have room in
-- 				 their limit, its rate and the cap of their fairness key: the higher level first and then in the order they
-- 				 were queued. A key row another call holds is passed over, so it never waits. The next release or the backstop
-- 				 serves what was passed over.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_limit_names	- Limit names whose waiting steps are all judged
-- 		p_limit_keys	- The key of each limit name, at the same position; the empty string for none
-- 		p_fairness_keys	- Fairness keys whose waiting steps are judged, under whatever limit
-- 		p_admitted		- Returns the number of steps admitted
-- Notes			:A lane is the waiting steps that share every bound: one limit name and key and, where the hub counts by
-- 				 fairness key, one fairness key. A lane gives at most as many steps as it has room for, so only its head is
-- 				 read, and a long backlog of a capped key is never read through.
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
	v_has_caps			BOOLEAN;
	v_by_key			BOOLEAN;
	v_default_cap		INTEGER;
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
	v_skipped			UUID[] := ARRAY[]::UUID[];
	v_ids				UUID[];
	v_starts			TIMESTAMPTZ[];
	v_is_repeat			BOOLEAN;
BEGIN
	p_admitted := 0;

	SELECT h.has_caps, h.has_caps OR h.is_fairness_enabled, h.default_max_running
	INTO v_has_caps, v_by_key, v_default_cap
	FROM workflow.hubs AS h
	WHERE h.name = p_hub;

	v_by_key := COALESCE(v_by_key, FALSE);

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

	-- First the room of the keys given, so that a full one is not walked, then that of the keys the walk finds.
	FOR v_round IN 1 .. 2 LOOP
		FOR v_index IN cardinality(v_queue_rooms) + 1 .. cardinality(v_queue_names) LOOP
			v_room := 0;
			v_bound := NULL;
			v_interval := NULL;
			v_allowance := NULL;
			v_next_token := NULL;

			SELECT k.next_token_at INTO v_next_token
			FROM workflow.limit_keys AS k
			WHERE k.hub = p_hub AND k.limit_name = v_queue_names[v_index] AND k.limit_key = v_queue_keys[v_index]
			FOR UPDATE SKIP LOCKED;

			v_queue_locked := array_append(v_queue_locked, FOUND);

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
		limit_walk AS (
			SELECT j.limit_name, j.limit_key, f.fairness_key
			FROM judged AS j
			CROSS JOIN LATERAL (
				SELECT s.fairness_key
				FROM workflow.step_messages AS s
				WHERE s.hub = p_hub AND s.limit_name = j.limit_name AND s.limit_key = j.limit_key AND s.visible_at = 'infinity'
				ORDER BY s.fairness_key
				LIMIT 1
			) AS f
			WHERE v_by_key AND j.room IS DISTINCT FROM 0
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
		lanes AS (
			SELECT w.limit_name, w.limit_key, w.fairness_key
			FROM limit_walk AS w
			UNION ALL
			SELECT j.limit_name, j.limit_key, NULL
			FROM judged AS j
			WHERE NOT v_by_key AND j.room IS DISTINCT FROM 0
			UNION ALL
			SELECT w.limit_name, w.limit_key, w.fairness_key
			FROM tenant_walk AS w
			WHERE NOT EXISTS (SELECT 1 FROM judged AS j WHERE j.limit_name = w.limit_name AND j.limit_key = w.limit_key)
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

	-- A pass is repeated only when a delayed step under a rate was passed over, which may hide a step behind it.
	<<pass_loop>>
	LOOP
		v_is_repeat := FALSE;
		v_ids := ARRAY[]::UUID[];
		v_starts := ARRAY[]::TIMESTAMPTZ[];

		-- The heads of the lanes, a branch for each shape so that each is an ordered index scan.
		v_candidates := ARRAY(
			WITH lanes AS (
				SELECT l.limit_name, l.limit_key, l.fairness_key, LEAST(q.room, q.bound, t.room) AS fetch_count
				FROM unnest(v_lane_names, v_lane_keys, v_lane_tenants) AS l(limit_name, limit_key, fairness_key)
				LEFT JOIN unnest(v_queue_names, v_queue_keys, v_queue_rooms, v_queue_bounds) AS q(limit_name, limit_key, room, bound)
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
			WHERE l.limit_name IS NOT NULL AND l.fairness_key IS NULL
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

		FOR v_step IN
			SELECT s.message_id, s.available_at, s.rate_start_at, q.position AS queue_position, t.position AS tenant_position
			FROM workflow.step_messages AS s
			LEFT JOIN unnest(v_queue_names, v_queue_keys) WITH ORDINALITY AS q(limit_name, limit_key, position)
				ON q.limit_name = s.limit_name AND q.limit_key = s.limit_key
			LEFT JOIN unnest(v_tenants) WITH ORDINALITY AS t(fairness_key, position) ON t.fairness_key = s.fairness_key
			WHERE s.hub = p_hub AND s.message_id = ANY(v_candidates) AND s.visible_at = 'infinity'
			ORDER BY s.priority, s.fair_tag, s.created_at, s.message_id
			FOR UPDATE OF s SKIP LOCKED
		LOOP
			v_queue := v_step.queue_position;
			v_slot := v_step.tenant_position;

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

		p_admitted := p_admitted + cardinality(v_ids);
		EXIT pass_loop WHEN NOT v_is_repeat;
	END LOOP pass_loop;

	-- A limit judged as a whole gets the wake time found now; one seen through a fairness key keeps an earlier one.
	UPDATE workflow.limit_keys AS k
	SET next_token_at = q.next_token_at,
		wake_at = CASE WHEN q.is_judged THEN q.wake_at ELSE LEAST(k.wake_at, q.wake_at) END
	FROM unnest(v_queue_names, v_queue_keys, v_queue_judged, v_queue_locked, v_next_tokens, v_wake_ats)
		AS q(limit_name, limit_key, is_judged, is_locked, next_token_at, wake_at)
	WHERE q.is_locked AND k.hub = p_hub AND k.limit_name = q.limit_name AND k.limit_key = q.limit_key
		AND (k.next_token_at IS DISTINCT FROM q.next_token_at
			OR k.wake_at IS DISTINCT FROM CASE WHEN q.is_judged THEN q.wake_at ELSE LEAST(k.wake_at, q.wake_at) END);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_admit_steps(TEXT, TEXT[], TEXT[], TEXT[], INTEGER)
	IS 'Internal: admits the waiting steps of the given limit keys and fairness keys under their limits, rates and caps, passing over a key that another call holds.';

-- ====================================================================================================
-- Procedure	:workflow.sp_lock_release_hubs
-- Purpose		:Takes the step lock shared and then the row FOR KEY SHARE of each hub where removing a step can give a
-- 				 place away, one with a limit, a cap or weighted order, by name. A routine that deletes instances calls it
-- 				 before it locks an instance row, as the hub comes first in the lock order. A change of a limit or of the
-- 				 settings, and a deletion of the hub, wait for the caller. A hub that gets its first limit after this look is
-- 				 left to the backstop.
-- Parameters:
-- 		p_hub	- Task hub, or NULL for every hub
-- 		p_hubs	- Returns the names of the hubs taken
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_lock_release_hubs(
	p_hub			TEXT,
	INOUT p_hubs	TEXT[]	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_names	TEXT[];
	v_name	TEXT;
BEGIN
	v_names := ARRAY(
		SELECT h.name
		FROM workflow.hubs AS h
		WHERE (p_hub IS NULL OR h.name = p_hub)
			AND (h.has_caps OR h.is_fairness_enabled OR EXISTS (SELECT 1 FROM workflow.limits AS l WHERE l.hub = h.name))
		ORDER BY h.name
	);

	-- Every step lock before any row. Not sp_lock_step_hub: a caller that removes rows has nothing to refuse when a hub
	-- is deleted while it waits.
	FOREACH v_name IN ARRAY v_names LOOP
		PERFORM pg_advisory_xact_lock_shared(2003200115, (hashtextextended(v_name, 0) % 2147483647)::INTEGER);
	END LOOP;

	p_hubs := ARRAY(
		SELECT h.name
		FROM workflow.hubs AS h
		WHERE h.name = ANY(v_names)
		ORDER BY h.name
		FOR KEY SHARE OF h
	);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_lock_release_hubs(TEXT, TEXT[])
	IS 'Internal: takes the step lock shared and the row FOR KEY SHARE of the hubs where removing a step can give a place to a waiting one, and returns them.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_instance_steps
-- Purpose		:Deletes the steps of instances that are being removed and gives their places to the steps that wait: the
-- 				 key rows are locked before the step rows, and the waiting steps admitted after them, each hub in name
-- 				 order. The step workers of a hub are woken when a step was admitted. The wake-up is delivered at COMMIT.
-- 				 The caller holds the instance rows, which keeps new steps of the instances out.
-- Parameters:
-- 		p_hubs				- The hub of each instance
-- 		p_instance_ids		- The instances, at the same positions
-- 		p_release_hubs		- As returned by sp_lock_release_hubs
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_delete_instance_steps(
	p_hubs			TEXT[],
	p_instance_ids	TEXT[],
	p_release_hubs	TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	-- The distinct keys of the steps, one element of each array for each.
	v_key_hubs		TEXT[];
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_tenants		TEXT[];
	-- Those of one hub.
	v_hub			TEXT;
	v_hub_names		TEXT[];
	v_hub_keys		TEXT[];
	v_hub_tenants	TEXT[];
	v_admitted		INTEGER;
BEGIN
	-- A step is queued only under the lock of its instance and its keys never change, so these are the keys of the rows
	-- deleted below. A fairness key bounds nothing in a hub without a cap or weighted order.
	IF cardinality(p_release_hubs) > 0 THEN
		SELECT array_agg(k.hub), array_agg(k.limit_name), array_agg(k.limit_key), array_agg(k.fairness_key)
		INTO v_key_hubs, v_limit_names, v_limit_keys, v_tenants
		FROM (
			SELECT DISTINCT s.hub, s.limit_name, s.limit_key,
				CASE WHEN h.has_caps OR h.is_fairness_enabled THEN s.fairness_key END AS fairness_key
			FROM unnest(p_hubs, p_instance_ids) AS t(hub, instance_id)
			JOIN workflow.step_messages AS s ON s.hub = t.hub AND s.instance_id = t.instance_id
			JOIN workflow.hubs AS h ON h.name = s.hub
			WHERE s.hub = ANY(p_release_hubs) AND (s.limit_name IS NOT NULL OR h.has_caps OR h.is_fairness_enabled)
		) AS k;
	END IF;

	FOR v_hub IN SELECT DISTINCT u.hub FROM unnest(v_key_hubs) AS u(hub) ORDER BY u.hub LOOP
		SELECT array_agg(u.fairness_key), array_agg(u.limit_name), array_agg(u.limit_key)
		INTO v_hub_tenants, v_hub_names, v_hub_keys
		FROM unnest(v_key_hubs, v_tenants, v_limit_names, v_limit_keys) AS u(hub, fairness_key, limit_name, limit_key)
		WHERE u.hub = v_hub;

		CALL workflow.sp_lock_admission_keys(v_hub, v_hub_tenants, v_hub_names, v_hub_keys);
	END LOOP;

	DELETE FROM workflow.step_messages AS s
	WHERE (s.hub, s.instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(p_hubs, p_instance_ids) AS t(hub, instance_id));

	FOR v_hub IN SELECT DISTINCT u.hub FROM unnest(v_key_hubs) AS u(hub) ORDER BY u.hub LOOP
		SELECT array_agg(u.fairness_key), array_agg(u.limit_name), array_agg(u.limit_key)
		INTO v_hub_tenants, v_hub_names, v_hub_keys
		FROM unnest(v_key_hubs, v_tenants, v_limit_names, v_limit_keys) AS u(hub, fairness_key, limit_name, limit_key)
		WHERE u.hub = v_hub;

		CALL workflow.sp_admit_steps(v_hub, v_hub_names, v_hub_keys, v_hub_tenants, v_admitted);

		IF v_admitted > 0 THEN
			PERFORM pg_notify(workflow.fn_notify_channel(v_hub, FALSE), '');
		END IF;
	END LOOP;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_instance_steps(TEXT[], TEXT[], TEXT[])
	IS 'Internal: deletes the steps of removed instances under their key rows, admits waiting steps to the freed places and wakes the workers.';

-- ====================================================================================================
-- Procedure	:workflow.sp_queue_steps
-- Purpose		:Queues the steps of one turn. A step that names a limit, and every step of a hub with a cap or weighted
-- 				 order, is stored waiting under the lock rows of its keys and admitted in its turn, so it does not pass a
-- 				 step that already waits. The others are admitted as they are written. The caller took sp_lock_step_hub, and
-- 				 wakes the workers.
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
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_tenants		TEXT[];
	v_admitted		INTEGER;
BEGIN
	v_by_key := COALESCE((SELECT h.has_caps OR h.is_fairness_enabled FROM workflow.hubs AS h WHERE h.name = p_hub), FALSE);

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

	IF v_by_key OR v_limit_names IS NOT NULL THEN
		CALL workflow.sp_admit_steps(p_hub, v_limit_names, v_limit_keys, v_tenants, v_admitted);
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_queue_steps(TEXT, TEXT, TEXT, TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], SMALLINT[], TEXT[], UUID[])
	IS 'Internal: queues the steps of one turn, admitting under the lock rows of their keys those that a limit, a cap or weighted order applies to.';

-- ====================================================================================================
-- Procedure	:workflow.sp_tag_steps
-- Purpose		:Gives queued steps their place in weighted order. It does nothing yet: no step has a tag.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_message_ids	- The steps just queued
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_tag_steps(
	p_hub			TEXT,
	p_message_ids	UUID[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	NULL;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_tag_steps(TEXT, UUID[])
	IS 'Internal: tags the steps just queued for weighted order; empty while there is none.';

-- ====================================================================================================
-- Procedure	:workflow.sp_admit_waiting_steps
-- Purpose		:Admits whatever waits although it has room, which a release that passed over a held key or was lost leaves
-- 				 behind. Returns at once on a hub with no limit, cap or weighted order. It never waits for a key, so callers
-- 				 may run it at the same time.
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
BEGIN
	p_admitted := 0;
	CALL workflow.sp_lock_step_hub(p_hub);

	IF NOT EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND (h.has_caps OR h.is_fairness_enabled))
		AND NOT EXISTS (SELECT 1 FROM workflow.limits AS l WHERE l.hub = p_hub) THEN
		RETURN;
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
-- Purpose		:Claims one ready step message. p_turn picks the level looked at first, so that a backlog of High steps does
-- 				 not starve the others: of ten turns eight start at High, one at Normal and one at Low, and the other levels
-- 				 follow from High down. Within a level the step that has been visible longest is taken. In a hub with a rate,
-- 				 up to 20 limit keys whose wake time has passed are judged first, the longest due first. It never waits for a
-- 				 lock: a key or a step another call holds is passed over, and the keys are not judged while a change of limits
-- 				 or fairness or a deletion of the hub holds or waits for the step lock. p_signal works as in script 00002.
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
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_admitted		INTEGER;
BEGIN
	IF p_lease_duration IS NULL OR p_lease_duration <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_lease_duration must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND h.has_rate_limits) THEN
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

	-- One seek for each level: the index holds the visible steps of a level in order, so nothing is sorted or read past.
	FOREACH v_level IN ARRAY v_levels LOOP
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
COMMENT ON FUNCTION workflow.fn_claim_step(TEXT, TEXT, INTERVAL, BOOLEAN, INTEGER)
	IS 'Claim routine: claims one ready step message atomically, the level that p_turn picks first and the longest visible step of a level first, after judging the limit keys whose rate is due, which it leaves out while a change of limits holds or waits for the hub''s step lock. It waits for no lock. It signals the hub''s change feed that the step is running inside the claim''s transaction unless p_signal is FALSE, for a caller that signals after the commit.';

-- ====================================================================================================
-- Procedure	:workflow.sp_abandon_step
-- Purpose		:As in script 00002, and the step leaves the ready set of weighted order. It takes no key lock: the step
-- 				 stays admitted, so it keeps its place under its limit and cap.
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
							ELSE GREATEST(available_at, CURRENT_TIMESTAMP + p_retry_delay) END,
		fair_ready = FALSE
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
	IS 'Realizes IWorkflowMessageTransport.AbandonStepAsync. Best-effort no-op on a fencing mismatch — never raises. A non-NULL p_retry_delay holds the message unclaimable via a fresh fencing token instead of releasing it immediately — see the header of this procedure in script 00001 for why. The step keeps its place under its limit and cap. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction. A stale token returns an empty array.';

-- ====================================================================================================
-- Procedure	:workflow.sp_lock_judged_keys
-- Purpose		:Finds and locks the keys a change of one limit, one fairness key or the whole hub judges again, and returns
-- 				 them for sp_judge_waiting_steps. The caller holds the hub row.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_limit_name	- The changed limit, or NULL
-- 		p_fairness_key	- The changed fairness key, or NULL
-- 		p_limit_names	- Returns the limit names
-- 		p_limit_keys	- Returns the key of each limit name, at the same position
-- 		p_fairness_keys	- Returns the fairness keys
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_lock_judged_keys(
	p_hub				TEXT,
	p_limit_name		TEXT,
	p_fairness_key		TEXT,
	INOUT p_limit_names		TEXT[]	DEFAULT NULL,
	INOUT p_limit_keys		TEXT[]	DEFAULT NULL,
	INOUT p_fairness_keys	TEXT[]	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
BEGIN
	SELECT COALESCE(array_agg(q.limit_name), ARRAY[]::TEXT[]), COALESCE(array_agg(q.limit_key), ARRAY[]::TEXT[])
	INTO p_limit_names, p_limit_keys
	FROM (
		SELECT s.limit_name, s.limit_key
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.limit_name IS NOT NULL
			AND (p_limit_name IS NULL OR s.limit_name = p_limit_name)
			AND (p_fairness_key IS NULL OR s.fairness_key = p_fairness_key)
		UNION
		-- A key without a step still holds the rate state the change may shorten.
		SELECT k.limit_name, k.limit_key
		FROM workflow.limit_keys AS k
		WHERE k.hub = p_hub AND p_fairness_key IS NULL AND (p_limit_name IS NULL OR k.limit_name = p_limit_name)
	) AS q;

	p_fairness_keys := ARRAY(
		SELECT s.fairness_key
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub
			AND (p_limit_name IS NULL OR s.limit_name = p_limit_name)
			AND (p_fairness_key IS NULL OR s.fairness_key = p_fairness_key)
		UNION
		SELECT p_fairness_key WHERE p_fairness_key IS NOT NULL
	);

	CALL workflow.sp_lock_admission_keys(p_hub, p_fairness_keys, p_limit_names, p_limit_keys);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_lock_judged_keys(TEXT, TEXT, TEXT, TEXT[], TEXT[], TEXT[])
	IS 'Internal: locks and returns the keys that a change of a limit, a fairness key or the settings judges again.';

-- ====================================================================================================
-- Procedure	:workflow.sp_return_steps_to_waiting
-- Purpose		:Returns the admitted steps that no worker holds to waiting, before a change is applied. A start time a rate
-- 				 reserved and that is still ahead is given back to the rate, by the rate the limit has before the change; a
-- 				 step whose start was reached keeps its token. A step another call is claiming or removing is skipped. The
-- 				 caller holds the key rows of the steps.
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
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_return_steps_to_waiting(TEXT, TEXT, TEXT)
	IS 'Internal: returns the admitted steps that no worker holds to waiting and gives their reserved start times back.';

-- ====================================================================================================
-- Procedure	:workflow.sp_judge_waiting_steps
-- Purpose		:Ends a change: holds no key back longer than the rate it has now would, forgets the wake times that
-- 				 admission notes again, admits what has room and wakes the workers when a step was admitted. The wake-up is
-- 				 delivered at COMMIT.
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

	CALL workflow.sp_admit_steps(p_hub, p_limit_names, p_limit_keys, p_fairness_keys, v_admitted);

	IF v_admitted > 0 THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, FALSE), '');
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_judge_waiting_steps(TEXT, TEXT[], TEXT[], TEXT[])
	IS 'Internal: after a change of limits or caps, applies the rate bound, admits the waiting steps and wakes the workers.';

-- ====================================================================================================
-- Procedure	:workflow.sp_refresh_limit_flags
-- Purpose		:Writes the two flags of a hub from its limits, settings and keys. The caller holds the hub row.
-- Parameters:
-- 		p_hub	- Task hub
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_refresh_limit_flags(
	p_hub	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	UPDATE workflow.hubs AS h
	SET has_rate_limits = EXISTS (SELECT 1 FROM workflow.limits AS l WHERE l.hub = p_hub AND l.rate_permits IS NOT NULL),
		has_caps = h.default_max_running IS NOT NULL
			OR EXISTS (SELECT 1 FROM workflow.fairness_keys AS k WHERE k.hub = p_hub AND k.max_running IS NOT NULL)
	WHERE h.name = p_hub;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_refresh_limit_flags(TEXT)
	IS 'Internal: sets has_rate_limits and has_caps of a hub.';

-- ====================================================================================================
-- Limits
-- ====================================================================================================

-- ====================================================================================================
-- Procedure	:workflow.sp_set_limit
-- Purpose		:Adds a limit or replaces the one of the same name, and judges the steps of the name that no worker holds.
-- Parameters:
-- 		p_hub ... p_burst	- The definition; a NULL cap or rate leaves that part unbounded
-- 		p_only_if_absent	- TRUE to keep a limit of the name as it is
-- 		p_written			- Returns TRUE when the definition was written
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_set_limit(
	p_hub				TEXT,
	p_name				TEXT,
	p_max_concurrent	INTEGER,
	p_rate_permits		INTEGER,
	p_rate_period		INTERVAL,
	p_burst				INTEGER,
	p_only_if_absent	BOOLEAN	DEFAULT FALSE,
	INOUT p_written		BOOLEAN	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_fairness_keys	TEXT[];
BEGIN
	CALL workflow.sp_lock_limit_hub(p_hub);

	IF p_only_if_absent AND EXISTS (SELECT 1 FROM workflow.limits AS l WHERE l.hub = p_hub AND l.name = p_name) THEN
		p_written := FALSE;
		RETURN;
	END IF;

	CALL workflow.sp_lock_judged_keys(p_hub, p_name, NULL, v_limit_names, v_limit_keys, v_fairness_keys);
	CALL workflow.sp_return_steps_to_waiting(p_hub, p_name, NULL);

	INSERT INTO workflow.limits AS l (hub, name, max_concurrent, rate_permits, rate_period, burst)
	VALUES (p_hub, p_name, p_max_concurrent, p_rate_permits, p_rate_period, COALESCE(p_burst, 1))
	ON CONFLICT (hub, name) DO UPDATE
	SET max_concurrent = EXCLUDED.max_concurrent,
		rate_permits = EXCLUDED.rate_permits,
		rate_period = EXCLUDED.rate_period,
		burst = EXCLUDED.burst;

	CALL workflow.sp_refresh_limit_flags(p_hub);
	CALL workflow.sp_judge_waiting_steps(p_hub, v_limit_names, v_limit_keys, v_fairness_keys);
	p_written := TRUE;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_set_limit(TEXT, TEXT, INTEGER, INTEGER, INTERVAL, INTEGER, BOOLEAN, BOOLEAN)
	IS 'Realizes IWorkflowLimitStore.SetLimitAsync.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_limit
-- Purpose		:Removes the definition of a limit. Its steps that no worker holds wait until the name is defined again;
-- 				 nothing leaves the step queue.
-- Parameters:
-- 		p_hub		- Task hub
-- 		p_name		- Limit name
-- 		p_deleted	- Returns TRUE when the limit was removed
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_delete_limit(
	p_hub			TEXT,
	p_name			TEXT,
	INOUT p_deleted	BOOLEAN	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_fairness_keys	TEXT[];
BEGIN
	CALL workflow.sp_lock_limit_hub(p_hub);

	IF NOT EXISTS (SELECT 1 FROM workflow.limits AS l WHERE l.hub = p_hub AND l.name = p_name) THEN
		p_deleted := FALSE;
		RETURN;
	END IF;

	CALL workflow.sp_lock_judged_keys(p_hub, p_name, NULL, v_limit_names, v_limit_keys, v_fairness_keys);
	CALL workflow.sp_return_steps_to_waiting(p_hub, p_name, NULL);

	DELETE FROM workflow.limits AS l WHERE l.hub = p_hub AND l.name = p_name;

	CALL workflow.sp_refresh_limit_flags(p_hub);
	CALL workflow.sp_judge_waiting_steps(p_hub, v_limit_names, v_limit_keys, v_fairness_keys);
	p_deleted := TRUE;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_limit(TEXT, TEXT, BOOLEAN)
	IS 'Realizes IWorkflowLimitStore.DeleteLimitAsync.';

-- ====================================================================================================
-- Function		:workflow.fn_list_limits
-- Purpose		:The limits a hub defines, ordered by name (ordinal). Records the access of every row returned.
-- Parameters:
-- 		p_hub	- Task hub
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_limits(
	p_hub	TEXT
)
RETURNS TABLE (
	name			TEXT,
	max_concurrent	INTEGER,
	rate_permits	INTEGER,
	rate_period		INTERVAL,
	burst			INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_rows			workflow.limits[];
	v_primary_keys	JSONB[];
BEGIN
	v_rows := ARRAY(SELECT l FROM workflow.limits AS l WHERE l.hub = p_hub);

	IF cardinality(v_rows) = 0 THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('hub', r.hub, 'name', r.name)) INTO v_primary_keys FROM unnest(v_rows) AS r;
	CALL core.sp_record_row_access_set('workflow', 'limits', v_primary_keys);

	RETURN QUERY
	SELECT r.name, r.max_concurrent, r.rate_permits, r.rate_period, r.burst
	FROM unnest(v_rows) AS r
	ORDER BY r.name COLLATE "C";
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_limits(TEXT)
	IS 'Realizes IWorkflowLimitStore.ListLimitsAsync; records the row access.';

-- ====================================================================================================
-- Function		:workflow.fn_get_limit_usage
-- Purpose		:How many steps are admitted and how many wait under each name and key with a step in the queue, defined or
-- 				 not, ordered by name and key (ordinal). Records the access of the limits it reports on.
-- Parameters:
-- 		p_hub	- Task hub
-- 		p_name	- Only this limit name, or NULL for all
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_limit_usage(
	p_hub	TEXT,
	p_name	TEXT	DEFAULT NULL
)
RETURNS TABLE (
	name				TEXT,
	limit_key			TEXT,
	is_defined			BOOLEAN,
	running				INTEGER,
	waiting				INTEGER,
	oldest_waiting_at	TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys	JSONB[];
BEGIN
	v_primary_keys := ARRAY(
		SELECT jsonb_build_object('hub', l.hub, 'name', l.name)
		FROM workflow.limits AS l
		WHERE l.hub = p_hub AND (p_name IS NULL OR l.name = p_name)
			AND EXISTS (SELECT 1 FROM workflow.step_messages AS s WHERE s.hub = p_hub AND s.limit_name = l.name)
	);

	IF cardinality(v_primary_keys) > 0 THEN
		CALL core.sp_record_row_access_set('workflow', 'limits', v_primary_keys);
	END IF;

	RETURN QUERY
	SELECT
		q.limit_name,
		NULLIF(q.limit_key, ''),
		EXISTS (SELECT 1 FROM workflow.limits AS l WHERE l.hub = p_hub AND l.name = q.limit_name),
		q.running,
		q.waiting,
		q.oldest_waiting_at
	FROM (
		SELECT
			s.limit_name,
			s.limit_key,
			(count(*) FILTER (WHERE s.visible_at < 'infinity'))::INTEGER AS running,
			(count(*) FILTER (WHERE s.visible_at = 'infinity'))::INTEGER AS waiting,
			min(s.created_at) FILTER (WHERE s.visible_at = 'infinity') AS oldest_waiting_at
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.limit_name IS NOT NULL AND (p_name IS NULL OR s.limit_name = p_name)
		GROUP BY s.limit_name, s.limit_key
	) AS q
	ORDER BY q.limit_name COLLATE "C", q.limit_key COLLATE "C";
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_limit_usage(TEXT, TEXT)
	IS 'Realizes IWorkflowLimitStore.GetLimitUsageAsync; records the access of the limits it reports on.';

-- ====================================================================================================
-- Fairness settings and keys
-- ====================================================================================================

-- ====================================================================================================
-- Function		:workflow.fn_get_fairness_settings
-- Purpose		:The stored fairness settings of a hub. No row when none were ever stored. Records the access.
-- Parameters:
-- 		p_hub	- Task hub
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_fairness_settings(
	p_hub	TEXT
)
RETURNS TABLE (
	is_enabled			BOOLEAN,
	default_weight		INTEGER,
	default_max_running	INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_hub	workflow.hubs;
BEGIN
	SELECT h.* INTO v_hub FROM workflow.hubs AS h WHERE h.name = p_hub AND h.default_weight IS NOT NULL;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'hubs', ARRAY[jsonb_build_object('id', v_hub.id)]);

	is_enabled := v_hub.is_fairness_enabled;
	default_weight := v_hub.default_weight;
	default_max_running := v_hub.default_max_running;
	RETURN NEXT;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_fairness_settings(TEXT)
	IS 'Realizes IWorkflowLimitStore.GetFairnessSettingsAsync; no row means the defaults.';

-- ====================================================================================================
-- Procedure	:workflow.sp_set_fairness_settings
-- Purpose		:Stores the fairness settings of a hub and judges every step no worker holds. Weighted order that goes on
-- 				 gets the clock rows of the three levels, which stay when it goes off again.
-- Parameters:
-- 		p_hub					- Task hub
-- 		p_enabled				- Whether steps are taken in weighted order
-- 		p_default_weight		- Weight of a key without one of its own
-- 		p_default_max_running	- Running cap of a key without one of its own, or NULL for none
-- 		p_only_if_absent		- TRUE to keep settings that were stored before
-- 		p_written				- Returns TRUE when the settings were written
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_set_fairness_settings(
	p_hub					TEXT,
	p_enabled				BOOLEAN,
	p_default_weight		INTEGER,
	p_default_max_running	INTEGER,
	p_only_if_absent		BOOLEAN	DEFAULT FALSE,
	INOUT p_written			BOOLEAN	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_fairness_keys	TEXT[];
BEGIN
	CALL workflow.sp_lock_limit_hub(p_hub);

	IF p_only_if_absent AND EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND h.default_weight IS NOT NULL) THEN
		p_written := FALSE;
		RETURN;
	END IF;

	CALL workflow.sp_lock_judged_keys(p_hub, NULL, NULL, v_limit_names, v_limit_keys, v_fairness_keys);
	CALL workflow.sp_return_steps_to_waiting(p_hub, NULL, NULL);

	UPDATE workflow.hubs AS h
	SET is_fairness_enabled = p_enabled,
		default_weight = COALESCE(p_default_weight, 1),
		default_max_running = p_default_max_running
	WHERE h.name = p_hub;

	IF p_enabled THEN
		INSERT INTO workflow.fair_clocks (hub, priority)
		VALUES (p_hub, 1), (p_hub, 2), (p_hub, 3)
		ON CONFLICT (hub, priority) DO NOTHING;
	END IF;

	CALL workflow.sp_refresh_limit_flags(p_hub);
	CALL workflow.sp_judge_waiting_steps(p_hub, v_limit_names, v_limit_keys, v_fairness_keys);
	p_written := TRUE;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_set_fairness_settings(TEXT, BOOLEAN, INTEGER, INTEGER, BOOLEAN, BOOLEAN)
	IS 'Realizes IWorkflowLimitStore.SetFairnessSettingsAsync.';

-- ====================================================================================================
-- Function		:workflow.fn_get_fairness_key
-- Purpose		:The configuration of one fairness key. No row when the key has none. Records the access.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_fairness_key	- Fairness key, the empty string for work without one
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_fairness_key(
	p_hub			TEXT,
	p_fairness_key	TEXT
)
RETURNS TABLE (
	fairness_key	TEXT,
	weight			INTEGER,
	max_running		INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	RETURN QUERY
	SELECT k.fairness_key, k.weight, k.max_running
	FROM workflow.fairness_keys AS k
	WHERE k.hub = p_hub AND k.fairness_key = p_fairness_key AND k.is_configured;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'fairness_keys', ARRAY[jsonb_build_object('hub', p_hub, 'fairness_key', p_fairness_key)]);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_fairness_key(TEXT, TEXT)
	IS 'Realizes IWorkflowLimitStore.GetFairnessKeyAsync; records the row access.';

-- ====================================================================================================
-- Procedure	:workflow.sp_set_fairness_key
-- Purpose		:Stores the weight and cap of one fairness key and judges its steps that no worker holds.
-- Parameters:
-- 		p_hub				- Task hub
-- 		p_fairness_key		- Fairness key
-- 		p_weight			- Weight, or NULL for the default of the hub
-- 		p_max_running		- Running cap, or NULL for the default of the hub
-- 		p_only_if_absent	- TRUE to keep a configured key as it is
-- 		p_written			- Returns TRUE when the configuration was written
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_set_fairness_key(
	p_hub				TEXT,
	p_fairness_key		TEXT,
	p_weight			INTEGER,
	p_max_running		INTEGER,
	p_only_if_absent	BOOLEAN	DEFAULT FALSE,
	INOUT p_written		BOOLEAN	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_fairness_keys	TEXT[];
BEGIN
	CALL workflow.sp_lock_limit_hub(p_hub);

	IF p_only_if_absent AND EXISTS (
		SELECT 1 FROM workflow.fairness_keys AS k WHERE k.hub = p_hub AND k.fairness_key = p_fairness_key AND k.is_configured
	) THEN
		p_written := FALSE;
		RETURN;
	END IF;

	CALL workflow.sp_lock_judged_keys(p_hub, NULL, p_fairness_key, v_limit_names, v_limit_keys, v_fairness_keys);
	CALL workflow.sp_return_steps_to_waiting(p_hub, NULL, p_fairness_key);

	-- The row is there: the key pass above inserted it when it was absent.
	UPDATE workflow.fairness_keys AS k
	SET weight = p_weight, max_running = p_max_running, is_configured = TRUE, idle_since = NULL
	WHERE k.hub = p_hub AND k.fairness_key = p_fairness_key;

	CALL workflow.sp_refresh_limit_flags(p_hub);
	CALL workflow.sp_judge_waiting_steps(p_hub, v_limit_names, v_limit_keys, v_fairness_keys);
	p_written := TRUE;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_set_fairness_key(TEXT, TEXT, INTEGER, INTEGER, BOOLEAN, BOOLEAN)
	IS 'Realizes IWorkflowLimitStore.SetFairnessKeyAsync.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_fairness_key
-- Purpose		:Removes the configuration of a fairness key, which takes the defaults of the hub from then on. The row stays
-- 				 as the lock row of the key until cleanup removes it.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_fairness_key	- Fairness key
-- 		p_deleted		- Returns TRUE when a configuration was removed
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_delete_fairness_key(
	p_hub			TEXT,
	p_fairness_key	TEXT,
	INOUT p_deleted	BOOLEAN	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_limit_names	TEXT[];
	v_limit_keys	TEXT[];
	v_fairness_keys	TEXT[];
BEGIN
	CALL workflow.sp_lock_limit_hub(p_hub);

	IF NOT EXISTS (
		SELECT 1 FROM workflow.fairness_keys AS k WHERE k.hub = p_hub AND k.fairness_key = p_fairness_key AND k.is_configured
	) THEN
		p_deleted := FALSE;
		RETURN;
	END IF;

	CALL workflow.sp_lock_judged_keys(p_hub, NULL, p_fairness_key, v_limit_names, v_limit_keys, v_fairness_keys);
	CALL workflow.sp_return_steps_to_waiting(p_hub, NULL, p_fairness_key);

	UPDATE workflow.fairness_keys AS k
	SET weight = NULL, max_running = NULL, is_configured = FALSE
	WHERE k.hub = p_hub AND k.fairness_key = p_fairness_key;

	CALL workflow.sp_refresh_limit_flags(p_hub);
	CALL workflow.sp_judge_waiting_steps(p_hub, v_limit_names, v_limit_keys, v_fairness_keys);
	p_deleted := TRUE;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_fairness_key(TEXT, TEXT, BOOLEAN)
	IS 'Realizes IWorkflowLimitStore.DeleteFairnessKeyAsync.';

-- ====================================================================================================
-- Function		:workflow.fn_get_fairness_usage
-- Purpose		:How many steps are admitted and how many wait under each fairness key with a step in the queue, the keys
-- 				 with the most waiting first, then by key (ordinal), at most 100. Records the access of the configured keys
-- 				 among them.
-- Parameters:
-- 		p_hub	- Task hub
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_fairness_usage(
	p_hub	TEXT
)
RETURNS TABLE (
	fairness_key		TEXT,
	weight				INTEGER,
	max_running			INTEGER,
	running				INTEGER,
	waiting				INTEGER,
	oldest_waiting_at	TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_keys			TEXT[];
	v_primary_keys	JSONB[];
BEGIN
	-- The keys to report are chosen first, so that the access recorded is that of the keys returned.
	v_keys := ARRAY(
		SELECT s.fairness_key
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub
		GROUP BY s.fairness_key
		ORDER BY count(*) FILTER (WHERE s.visible_at = 'infinity') DESC, s.fairness_key COLLATE "C"
		LIMIT 100
	);

	v_primary_keys := ARRAY(
		SELECT jsonb_build_object('hub', k.hub, 'fairness_key', k.fairness_key)
		FROM workflow.fairness_keys AS k
		WHERE k.hub = p_hub AND k.fairness_key = ANY(v_keys) AND k.is_configured
	);

	IF cardinality(v_primary_keys) > 0 THEN
		CALL core.sp_record_row_access_set('workflow', 'fairness_keys', v_primary_keys);
	END IF;

	RETURN QUERY
	SELECT
		q.fairness_key,
		COALESCE(k.weight, h.default_weight, 1),
		COALESCE(k.max_running, CASE WHEN q.fairness_key <> '' THEN h.default_max_running END),
		q.running,
		q.waiting,
		q.oldest_waiting_at
	FROM (
		SELECT
			s.fairness_key,
			(count(*) FILTER (WHERE s.visible_at < 'infinity'))::INTEGER AS running,
			(count(*) FILTER (WHERE s.visible_at = 'infinity'))::INTEGER AS waiting,
			min(s.created_at) FILTER (WHERE s.visible_at = 'infinity') AS oldest_waiting_at
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.fairness_key = ANY(v_keys)
		GROUP BY s.fairness_key
	) AS q
	LEFT JOIN workflow.fairness_keys AS k ON k.hub = p_hub AND k.fairness_key = q.fairness_key
	LEFT JOIN workflow.hubs AS h ON h.name = p_hub
	ORDER BY q.waiting DESC, q.fairness_key COLLATE "C";
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_fairness_usage(TEXT)
	IS 'Realizes IWorkflowLimitStore.GetFairnessUsageAsync.';

-- ====================================================================================================
-- Maintenance
-- ====================================================================================================

-- ====================================================================================================
-- Procedure	:workflow.sp_remove_unused_limit_keys
-- Purpose		:Removes the key rows nothing needs any more: fairness keys without a configuration and limit keys without
-- 				 a rate still ahead, that have had no queued step for p_idle_for. The first call that finds a key unused
-- 				 marks it; a later one removes it. Key rows another call holds are left for later, so it never waits.
-- Parameters:
-- 		p_idle_for	- How long a key has to be unused
-- 		p_limit		- Most rows of each table to look at in one call
-- 		p_removed	- Returns the number of rows removed
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_remove_unused_limit_keys(
	p_idle_for			INTERVAL	DEFAULT INTERVAL '1 day',
	p_limit				INTEGER		DEFAULT 1000,
	INOUT p_removed		INTEGER		DEFAULT 0
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_fairness_keys	workflow.fairness_keys[];
	v_limit_keys	workflow.limit_keys[];
	v_count			INTEGER;
BEGIN
	-- The candidates are locked first and judged by a later statement: a checkpoint holds the row of a key it queues a
	-- step under, so a step committed before the lock is seen by the statements below.
	v_fairness_keys := ARRAY(
		SELECT k
		FROM workflow.fairness_keys AS k
		WHERE NOT k.is_configured
			AND (k.idle_since <= CURRENT_TIMESTAMP - p_idle_for
				OR (k.idle_since IS NULL)
					<> EXISTS (SELECT 1 FROM workflow.step_messages AS s WHERE s.hub = k.hub AND s.fairness_key = k.fairness_key))
		LIMIT p_limit
		FOR UPDATE SKIP LOCKED
	);

	WITH used AS (
		SELECT DISTINCT s.hub, s.fairness_key
		FROM workflow.step_messages AS s
		WHERE (s.hub, s.fairness_key) IN (SELECT c.hub, c.fairness_key FROM unnest(v_fairness_keys) AS c)
	),
	removed AS (
		DELETE FROM workflow.fairness_keys AS k
		USING unnest(v_fairness_keys) AS c
		WHERE k.hub = c.hub AND k.fairness_key = c.fairness_key
			AND c.idle_since <= CURRENT_TIMESTAMP - p_idle_for
			AND NOT EXISTS (SELECT 1 FROM used AS u WHERE u.hub = k.hub AND u.fairness_key = k.fairness_key)
		RETURNING k.hub
	),
	marked AS (
		UPDATE workflow.fairness_keys AS k
		SET idle_since = CASE WHEN u.hub IS NULL THEN CURRENT_TIMESTAMP END
		FROM unnest(v_fairness_keys) AS c
		LEFT JOIN used AS u ON u.hub = c.hub AND u.fairness_key = c.fairness_key
		WHERE k.hub = c.hub AND k.fairness_key = c.fairness_key AND (c.idle_since IS NULL) = (u.hub IS NULL)
	)
	SELECT count(*) INTO v_count FROM removed;
	p_removed := v_count;

	v_limit_keys := ARRAY(
		SELECT k
		FROM workflow.limit_keys AS k
		WHERE k.wake_at IS NULL
			AND (k.next_token_at IS NULL OR k.next_token_at <= CURRENT_TIMESTAMP)
			AND (k.idle_since <= CURRENT_TIMESTAMP - p_idle_for
				OR (k.idle_since IS NULL)
					<> EXISTS (SELECT 1 FROM workflow.step_messages AS s WHERE s.hub = k.hub AND s.limit_name = k.limit_name AND s.limit_key = k.limit_key))
		LIMIT p_limit
		FOR UPDATE SKIP LOCKED
	);

	WITH used AS (
		SELECT DISTINCT s.hub, s.limit_name, s.limit_key
		FROM workflow.step_messages AS s
		WHERE (s.hub, s.limit_name, s.limit_key) IN (SELECT c.hub, c.limit_name, c.limit_key FROM unnest(v_limit_keys) AS c)
	),
	removed AS (
		DELETE FROM workflow.limit_keys AS k
		USING unnest(v_limit_keys) AS c
		WHERE k.hub = c.hub AND k.limit_name = c.limit_name AND k.limit_key = c.limit_key
			AND c.idle_since <= CURRENT_TIMESTAMP - p_idle_for
			AND NOT EXISTS (SELECT 1 FROM used AS u WHERE u.hub = k.hub AND u.limit_name = k.limit_name AND u.limit_key = k.limit_key)
		RETURNING k.hub
	),
	marked AS (
		UPDATE workflow.limit_keys AS k
		SET idle_since = CASE WHEN u.hub IS NULL THEN CURRENT_TIMESTAMP END
		FROM unnest(v_limit_keys) AS c
		LEFT JOIN used AS u ON u.hub = c.hub AND u.limit_name = c.limit_name AND u.limit_key = c.limit_key
		WHERE k.hub = c.hub AND k.limit_name = c.limit_name AND k.limit_key = c.limit_key AND (c.idle_since IS NULL) = (u.hub IS NULL)
	)
	SELECT count(*) INTO v_count FROM removed;
	p_removed := p_removed + v_count;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_remove_unused_limit_keys(INTERVAL, INTEGER, INTEGER)
	IS 'Removes unconfigured fairness keys and idle limit keys that have had no queued step for a while.';

-- ====================================================================================================
-- Readers whose columns change
-- Purpose	:A function cannot be replaced with one that returns other columns, so each is renamed out of the way first. Its
-- 			 grants are copied to the new one and it is dropped further down. A run of this script after the first finds
-- 			 the new columns and renames nothing.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_function	RECORD;
BEGIN
	FOR v_function IN
		SELECT f.name, to_regprocedure('workflow.' || f.name || f.arguments) AS routine
		FROM (VALUES
			('fn_get_step_queue', '(text,text)'),
			('fn_get_workflow_state', '(text,text,text)'),
			('fn_get_all_execution_states', '(text,text,integer)'),
			('fn_get_schedule', '(text,text)'),
			('fn_query_schedules', '(text,text,text,text[],integer,text)'),
			('fn_claim_schedule', '(text,interval)')
		) AS f(name, arguments)
	LOOP
		IF v_function.routine IS NOT NULL AND pg_get_function_result(v_function.routine) NOT LIKE '%fairness_key%' THEN
			-- The only dynamic text is from the fixed list above and the catalog.
			EXECUTE format('ALTER FUNCTION %s RENAME TO %I', v_function.routine, v_function.name || '_v10');
		END IF;
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- Recreated routines
-- ====================================================================================================
-- Each routine below is the latest one of an earlier script with the change its header states. Grants are copied
-- and old signatures dropped after all of them exist.

-- ====================================================================================================
-- Procedure	:workflow.sp_create_workflow
-- Purpose	:As in script 00002, and the trailing p_fairness_key is kept on the instance, NULL for none or an empty string.
-- 			 The places of the steps a replacement discards go to the steps that wait, the keys locked before the step
-- 			 rows.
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
	INOUT p_change_payloads	TEXT[]	DEFAULT NULL,
	p_fairness_key			TEXT	DEFAULT NULL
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
	-- The keys of the steps a replacement discards.
	v_limit_names		TEXT[];
	v_limit_keys		TEXT[];
	v_tenants			TEXT[];
	v_admitted			INTEGER := 0;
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
	-- fails if the deletion was there first. Only a call that may replace an instance releases steps; the schedule
	-- routines, which hold rows when they call, name no status.
	IF cardinality(p_dedupe_statuses) > 0 THEN
		CALL workflow.sp_lock_step_hub(p_hub);
	ELSE
		CALL workflow.sp_lock_hub(p_hub);
	END IF;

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

		-- A step is queued only under the lock of its instance and its keys never change, so these are the keys of
		-- the rows the delete below removes. They are locked before the rows.
		SELECT array_agg(s.limit_name) FILTER (WHERE s.limit_name IS NOT NULL),
			array_agg(s.limit_key) FILTER (WHERE s.limit_name IS NOT NULL),
			array_agg(DISTINCT s.fairness_key)
		INTO v_limit_names, v_limit_keys, v_tenants
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.instance_id = p_instance_id;

		-- A fairness key bounds nothing in a hub without a cap or weighted order.
		IF NOT EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND (h.has_caps OR h.is_fairness_enabled)) THEN
			v_tenants := NULL;
		END IF;

		IF v_limit_names IS NOT NULL OR v_tenants IS NOT NULL THEN
			CALL workflow.sp_lock_admission_keys(p_hub, v_tenants, v_limit_names, v_limit_keys);
		END IF;

		-- The replaced instance's own scheduled steps, if any survived from its final, terminal turn: nothing
		-- else ever deletes a step_messages row by instance_id alone, so a step still outstanding when the old
		-- execution reached its terminal status would otherwise complete against — or simply outlive — an
		-- instance row that has moved on to a brand-new execution.
		DELETE FROM workflow.step_messages WHERE hub = p_hub AND instance_id = p_instance_id;

		IF v_limit_names IS NOT NULL OR v_tenants IS NOT NULL THEN
			CALL workflow.sp_admit_steps(p_hub, v_limit_names, v_limit_keys, v_tenants, v_admitted);
		END IF;

		-- The replaced instance's approvals go with its history, and their notices with them.
		DELETE FROM workflow.approvals WHERE hub = p_hub AND instance_id = p_instance_id;

		-- As do its logs, the entries following their streams.
		DELETE FROM workflow.log_streams WHERE hub = p_hub AND instance_id = p_instance_id;

		UPDATE workflow.instances
		SET current_execution_id = p_execution_id,
			current_execution_created_at = p_execution_created_at,
			run_status = 'Pending',
			is_hidden = COALESCE(p_is_hidden, FALSE),
			fairness_key = NULLIF(p_fairness_key, ''),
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
		INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden, fairness_key, pending_at, visible_at)
		VALUES (p_hub, p_instance_id, p_execution_id, p_execution_created_at, 'Pending', COALESCE(p_is_hidden, FALSE), NULLIF(p_fairness_key, ''), v_start, v_start)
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

	-- Step workers wait on the channel of the workflow pool, which the signal of an entity does not wake.
	IF v_admitted > 0 AND p_instance_id LIKE '@%@%' THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, FALSE), '');
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_create_workflow(TEXT, TEXT, TEXT, TIMESTAMPTZ, TEXT, TEXT, TEXT, JSONB, TIMESTAMPTZ, TEXT[], BOOLEAN, TEXT[], TEXT)
	IS 'Realizes IWorkflowStore.CreateWorkflowAsync, and keeps p_fairness_key on the instance (a replacement takes the key of its own call): dedupe check, instance-row insert/replace (a replacement removes the old instance''s history, messages, approvals, logs and steps, whose places go to waiting steps; a new instance removes the messages sent to its ID before it existed that are due no later than its start message), execution-row insert, and start-message enqueue, atomically. Raises DT002 when an existing same-ID instance is not in a dedupe-permitted status, or DT005 when p_dedupe_statuses itself names a non-terminal status or holds a NULL element. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction.';

-- ====================================================================================================
-- Procedure	:workflow.sp_complete_step
-- Purpose	:As in script 00002, and the place of the completed step goes to a step that waits. A step that names a
-- 			 limit, and every step of a hub with a cap or weighted order, takes the hub row before the instance rows and
-- 			 its key rows before the step row. Other steps take neither.
-- Notes	:A caller that sends the signals itself wakes the channel of the response target, which step workers wait on
-- 			 unless the target is an entity, so only then is their wake-up sent here.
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
	v_limit_name			TEXT;
	v_limit_key				TEXT;
	v_fairness_key			TEXT;
	v_is_by_key				BOOLEAN;
	v_has_keys				BOOLEAN;
	v_admitted				INTEGER := 0;
BEGIN
	-- A claim always carries a token. Without one the fence below would accept any step that nobody has claimed.
	IF p_lock_token IS NULL THEN
		RAISE EXCEPTION 'A lock token is required to complete step message % in hub %.', p_message_id, p_hub
			USING ERRCODE = 'DT001';
	END IF;

	-- The instance rows come before the step row. The step's instance and keys are read without a lock: a step
	-- message never changes them (the claim, renew and abandon routines write its lease and visibility columns only).
	-- The statement that locks the step row below reads it again under the instance lock, so a step that a
	-- replacement of its instance deleted while this call waited still raises 'No step message'.
	SELECT sm.instance_id, sm.limit_name, sm.limit_key, sm.fairness_key
	INTO v_step_instance_id, v_limit_name, v_limit_key, v_fairness_key
	FROM workflow.step_messages sm
	WHERE sm.hub = p_hub AND sm.message_id = p_message_id;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'No step message % found in hub %.', p_message_id, p_hub
			USING ERRCODE = 'raise_exception';
	END IF;

	v_is_by_key := EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND (h.has_caps OR h.is_fairness_enabled));
	v_has_keys := v_limit_name IS NOT NULL OR v_is_by_key;

	-- The hub is first in the lock order. Its step lock keeps a change of a limit, a cap or the settings out until this
	-- call commits, so the flags are read again under it.
	IF v_has_keys THEN
		CALL workflow.sp_lock_step_hub(p_hub);
		v_is_by_key := EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub AND (h.has_caps OR h.is_fairness_enabled));
		v_has_keys := v_limit_name IS NOT NULL OR v_is_by_key;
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

	IF v_has_keys THEN
		CALL workflow.sp_lock_admission_keys(p_hub, CASE WHEN v_is_by_key THEN ARRAY[v_fairness_key] END,
			ARRAY[v_limit_name], ARRAY[v_limit_key]);
	END IF;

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

	IF v_has_keys THEN
		CALL workflow.sp_admit_steps(p_hub, ARRAY[v_limit_name], ARRAY[v_limit_key],
			CASE WHEN v_is_by_key THEN ARRAY[v_fairness_key] END, v_admitted);
	END IF;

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

	IF v_admitted > 0 AND p_response_target_instance_id LIKE '@%@%' THEN
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, FALSE), '');
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_complete_step(TEXT, UUID, UUID, TEXT, TEXT, TIMESTAMPTZ, TEXT[])
	IS 'Realizes IWorkflowStore.CompleteStepAsync: claimed-message delete and response-message enqueue, atomically, and admits a waiting step to the place the completed one held. Takes the hub''s step lock and row (only where a limit, cap or weighted order applies), the instance rows (the step''s instance and the response target, ascending), the key rows and then the step row. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction.';

-- ====================================================================================================
-- Procedure	:workflow.sp_send_messages
-- Purpose	:As in script 00002, and each instance a message creates keeps the key of the same position of
-- 			 trailing p_bootstrap_fairness_keys.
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
	INOUT p_change_payloads				TEXT[]		DEFAULT NULL,
	p_bootstrap_fairness_keys			TEXT[]		DEFAULT NULL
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
						INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden, fairness_key)
						SELECT p_hub, b.target, b.bootstrap_execution_id, b.bootstrap_execution_created_at, 'Pending', COALESCE(b.bootstrap_is_hidden, FALSE), NULLIF(b.bootstrap_fairness_key, '')
						FROM (
							SELECT u.target, u.bootstrap_execution_id, u.bootstrap_execution_created_at, u.bootstrap_is_hidden, u.bootstrap_fairness_key
							FROM unnest(p_target_instance_ids, p_bootstrap_execution_ids, p_bootstrap_execution_created_ats, p_bootstrap_is_hidden, p_bootstrap_fairness_keys)
								WITH ORDINALITY AS u(target, bootstrap_execution_id, bootstrap_execution_created_at, bootstrap_is_hidden, bootstrap_fairness_key, ord)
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
COMMENT ON PROCEDURE workflow.sp_send_messages(TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], BOOLEAN[], BOOLEAN[], TEXT[], TEXT[], INTEGER[], TEXT[], TEXT[])
	IS 'Realizes IWorkflowMessageTransport.SendMessagesAsync: locks the instance row of every target in one ascending pass (an entity target FOR UPDATE), creating at its place in that pass a target that a message of the call starts (a bootstrap that creates a non-entity instance removes the messages sent to its ID before it existed that are due no later than its start message), bulk message insert, and instance visibility recomputation for the rows held, outside any checkpoint. The execution a bootstrap creates records the parent its message names, each parent array read on its own. A plain instance that appears after the pass and is held by another transaction makes the attempt fail with SQLSTATE 40001 and a message that begins ''late key''; the procedure repeats itself inside, at most five attempts, and the fifth aborts the call with that error, applying nothing. A target whose current execution has a future scheduled_start_time is held claimable no earlier than that instant. A finished target becomes claimable only for a message that revives it. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction. The array holds one payload for each instance the call created.';

-- ====================================================================================================
-- Procedure	:workflow.sp_checkpoint_workflow
-- Purpose	:As in script 00002, and each instance the turn creates keeps the key of the same position of
-- 			 trailing p_workflow_bootstrap_fairness_keys, and the steps are queued through sp_queue_steps with the limit,
-- 			 level and fairness key of the same position of the trailing step arrays. A turn that queues steps takes the
-- 			 hub row before the instance rows, so that it and a change of a limit run one at a time.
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
	INOUT p_change_payloads						TEXT[]			DEFAULT NULL,
	p_workflow_bootstrap_fairness_keys			TEXT[]			DEFAULT NULL,
	p_step_limit_names							TEXT[]			DEFAULT NULL,
	p_step_limit_keys							TEXT[]			DEFAULT NULL,
	p_step_priorities							SMALLINT[]		DEFAULT NULL,
	p_step_fairness_keys						TEXT[]			DEFAULT NULL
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
	v_step_ids					UUID[];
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

	-- The hub comes first in the lock order of the step limits. Outside the attempt below: a repeat keeps it.
	IF cardinality(p_step_payloads) > 0 THEN
		CALL workflow.sp_lock_step_hub(p_hub);
	END IF;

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
			v_step_ids := NULL;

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
					INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status, is_hidden, fairness_key)
					SELECT p_hub, b.target, b.bootstrap_execution_id, b.bootstrap_execution_created_at, 'Pending', COALESCE(b.bootstrap_is_hidden, FALSE), NULLIF(b.bootstrap_fairness_key, '')
					FROM (
						SELECT u.target, u.bootstrap_execution_id, u.bootstrap_execution_created_at, u.bootstrap_is_hidden, u.bootstrap_fairness_key
						FROM unnest(p_workflow_target_instance_ids, p_workflow_bootstrap_execution_ids, p_workflow_bootstrap_execution_created_ats, p_workflow_bootstrap_is_hidden, p_workflow_bootstrap_fairness_keys)
							WITH ORDINALITY AS u(target, bootstrap_execution_id, bootstrap_execution_created_at, bootstrap_is_hidden, bootstrap_fairness_key, ord)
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

			-- Scheduled steps (always target this checkpoint's own instance/execution). Last, so that the lock rows of
			-- their keys, which other turns wait for, are held as briefly as possible.
			IF cardinality(p_step_payloads) > 0 THEN
				CALL workflow.sp_queue_steps(p_hub, p_instance_id, p_execution_id, p_step_payloads, p_step_available_ats,
					p_step_limit_names, p_step_limit_keys, p_step_priorities, p_step_fairness_keys, v_step_ids);
				CALL workflow.sp_tag_steps(p_hub, v_step_ids);
			END IF;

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
	TEXT[], TEXT[], TEXT[], TEXT[], SMALLINT[], TEXT[]
)
	IS 'Realizes IWorkflowStore.CheckpointWorkflowAsync: the single atomic call applying one workflow turn''s complete effects, including sub-workflow target bootstrap (which removes the messages sent to a new non-entity target before it existed that are due no later than its start message), an optional ContinueAsNew transition, and the approvals the turn opens, closes or times out. The execution a bootstrap creates records the parent its message names, each parent array read on its own; the first checkpoint of an execution that is still Pending replaces the parent, all three columns together, when it names one, and a later checkpoint changes none. It locks the instance rows of this instance and of every target in one ascending pass, inserting at its place in it a target that a message of the call starts; a plain or entity key that appears after the pass and is held by another transaction makes the attempt fail with SQLSTATE 40001 and a message that begins ''late key''; the procedure repeats itself inside, at most five attempts, and the fifth aborts the call with that error, applying nothing. A workflow/timer message to another instance whose current execution has a future scheduled_start_time is held claimable no earlier than that instant. An instance that was already finished stays claimable for a revival that arrived while it was claimed. See the procedure header for the full parameter list. A non-NULL p_change_payloads array sends no change-feed signal inside the transaction and returns the change payloads instead, for the caller to send after the commit; NULL, the default, signals inside the transaction. The array holds this instance''s change payload first, then one for each instance the turn created.';

-- ====================================================================================================
-- Function	:workflow.fn_get_workflow_state
-- Purpose	:As in script 00001, and returns the fairness key of the instance.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_workflow_state(
	p_hub			TEXT,
	p_instance_id	TEXT,
	p_execution_id	TEXT DEFAULT NULL
)
RETURNS TABLE (
	instance_id					TEXT,
	execution_id				TEXT,
	execution_created_at		TIMESTAMPTZ,
	name						TEXT,
	version						TEXT,
	run_status					TEXT,
	input						TEXT,
	output						TEXT,
	custom_status				TEXT,
	failure_details				TEXT,
	tags						JSONB,
	parent_instance_id			TEXT,
	parent_execution_id			TEXT,
	parent_task_scheduled_id	INTEGER,
	scheduled_start_time		TIMESTAMPTZ,
	completed_time				TIMESTAMPTZ,
	size_bytes					BIGINT,
	compressed_size_bytes		BIGINT,
	generation					INTEGER,
	last_updated_at				TIMESTAMPTZ,
	pending_events				TEXT[],
	is_hidden					BOOLEAN,
	fairness_key				TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_execution_id	TEXT := p_execution_id;
	v_primary_keys	JSONB[];
BEGIN
	IF v_execution_id IS NULL THEN
		SELECT i.current_execution_id INTO v_execution_id
		FROM workflow.instances i
		WHERE i.hub = p_hub AND i.instance_id = p_instance_id;

		IF v_execution_id IS NULL THEN
			RETURN;
		END IF;
	END IF;

	RETURN QUERY
	SELECT
		e.instance_id, e.execution_id, e.execution_created_at, e.name, e.version, e.run_status,
		e.input, e.output, e.custom_status, e.failure_details, e.tags,
		e.parent_instance_id, e.parent_execution_id, e.parent_task_scheduled_id,
		e.scheduled_start_time, e.completed_time, e.size_bytes, e.compressed_size_bytes, e.generation, e.last_updated_at,
		e.pending_events,
		COALESCE((SELECT i.is_hidden FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = p_instance_id), FALSE),
		(SELECT i.fairness_key FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = p_instance_id)
	FROM workflow.executions e
	WHERE e.hub = p_hub AND e.instance_id = p_instance_id AND e.execution_id = v_execution_id;

	-- Only what was read is recorded: recording first would let any reader fill the audit table with ids it made up. The
	-- rows reach the caller only when this function returns, so a failing record still yields none.
	IF NOT FOUND THEN
		RETURN;
	END IF;

	v_primary_keys := ARRAY[jsonb_build_object('hub', p_hub, 'instance_id', p_instance_id, 'execution_id', v_execution_id)];
	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_workflow_state(TEXT, TEXT, TEXT)
	IS 'Realizes IWorkflowStateStore.GetWorkflowStateAsync. Cannot prune by partition for an arbitrary execution ID (execution_created_at unknown up front) — relies on the leading columns of pk_executions, probed once per live partition.';

-- ====================================================================================================
-- Function	:workflow.fn_get_all_execution_states
-- Purpose	:As in script 00001, and returns the fairness key of the instance with each execution.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_all_execution_states(
	p_hub			TEXT,
	p_instance_id	TEXT,
	p_limit			INTEGER	DEFAULT 1000
)
RETURNS TABLE (
	instance_id					TEXT,
	execution_id				TEXT,
	execution_created_at		TIMESTAMPTZ,
	name						TEXT,
	version						TEXT,
	run_status					TEXT,
	input						TEXT,
	output						TEXT,
	custom_status				TEXT,
	failure_details				TEXT,
	tags						JSONB,
	parent_instance_id			TEXT,
	parent_execution_id			TEXT,
	parent_task_scheduled_id	INTEGER,
	scheduled_start_time		TIMESTAMPTZ,
	completed_time				TIMESTAMPTZ,
	size_bytes					BIGINT,
	compressed_size_bytes		BIGINT,
	generation					INTEGER,
	last_updated_at				TIMESTAMPTZ,
	pending_events				TEXT[],
	is_hidden					BOOLEAN,
	fairness_key				TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_executions	workflow.executions[];
	v_primary_keys	JSONB[];
	v_limit			INTEGER := LEAST(GREATEST(COALESCE(p_limit, 1000), 1), 1000);
BEGIN
	-- One read: the rows recorded below are the rows returned, whatever is committed in between.
	v_executions := ARRAY(
		SELECT e
		FROM workflow.executions AS e
		WHERE e.hub = p_hub AND e.instance_id = p_instance_id
		ORDER BY e.execution_created_at DESC, e.execution_id DESC
		LIMIT v_limit
	);

	IF cardinality(v_executions) = 0 THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('hub', r.hub, 'instance_id', r.instance_id, 'execution_id', r.execution_id))
	INTO v_primary_keys
	FROM unnest(v_executions) AS r;
	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);

	RETURN QUERY
	SELECT
		r.instance_id, r.execution_id, r.execution_created_at, r.name, r.version, r.run_status,
		r.input, r.output, r.custom_status, r.failure_details, r.tags,
		r.parent_instance_id, r.parent_execution_id, r.parent_task_scheduled_id,
		r.scheduled_start_time, r.completed_time, r.size_bytes, r.compressed_size_bytes, r.generation, r.last_updated_at,
		r.pending_events,
		COALESCE((SELECT i.is_hidden FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = p_instance_id), FALSE),
		(SELECT i.fairness_key FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = p_instance_id)
	FROM unnest(v_executions) AS r
	ORDER BY r.execution_created_at DESC, r.execution_id DESC;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_all_execution_states(TEXT, TEXT, INTEGER)
	IS 'Realizes IWorkflowStateStore.GetAllExecutionStatesAsync: the executions of an instance, most recent first, the newest 1000 at most.';

-- ====================================================================================================
-- Function	:workflow.fn_get_step_queue
-- Purpose	:As in script 00001, and says whether each step waits, the limit it names and its fairness key.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_step_queue(
	p_hub			TEXT,
	p_instance_id	TEXT
)
RETURNS TABLE (
	execution_id	TEXT,
	is_running		BOOLEAN,
	payload			TEXT,
	is_waiting		BOOLEAN,
	limit_name		TEXT,
	fairness_key	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_steps			workflow.step_messages[];
	v_primary_keys	JSONB[];
BEGIN
	-- One read: the rows recorded below are the rows returned, whatever is committed in between.
	v_steps := ARRAY(
		SELECT s
		FROM workflow.step_messages AS s
		WHERE s.hub = p_hub AND s.instance_id = p_instance_id
	);

	IF cardinality(v_steps) = 0 THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('hub', r.hub, 'message_id', r.message_id))
	INTO v_primary_keys
	FROM unnest(v_steps) AS r;
	CALL core.sp_record_row_access_set('workflow', 'step_messages', v_primary_keys);

	RETURN QUERY
	SELECT
		r.execution_id,
		COALESCE(r.locked_by IS NOT NULL AND r.locked_until > CURRENT_TIMESTAMP, FALSE),
		r.payload,
		r.visible_at = 'infinity',
		r.limit_name,
		NULLIF(r.fairness_key, '')
	FROM unnest(v_steps) AS r
	ORDER BY r.created_at, r.message_id;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_step_queue(TEXT, TEXT)
	IS 'Realizes IWorkflowStepQueueStore.GetStepQueueAsync: the step messages queued for an instance, which a worker holds an unexpired lease on, and which wait under a limit or a cap. Locks and changes nothing.';

-- ====================================================================================================
-- Procedure	:workflow.sp_create_schedule
-- Purpose	:As in script 00005, and keeps the trailing p_fairness_key on the schedule.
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
	p_actor				TEXT,
	p_fairness_key		TEXT	DEFAULT NULL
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
		start_at, end_at, overlap, catch_up_window, note, next_due_at, next_action_at, fairness_key)
	VALUES (
		p_hub, p_schedule_id, p_workflow_name, p_workflow_version, p_input, p_tags, p_is_hidden, p_cron, p_interval, p_time_zone_id,
		p_start_at, p_end_at, p_overlap, p_catch_up_window, p_note, p_next_due_at, p_next_due_at, NULLIF(p_fairness_key, ''))
	ON CONFLICT (hub, schedule_id) DO NOTHING;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'Schedule % already exists.', p_schedule_id
			USING ERRCODE = 'DT006';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_create_schedule(TEXT, TEXT, TEXT, TEXT, TEXT, JSONB, BOOLEAN, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, TIMESTAMPTZ, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, TEXT, TEXT)
	IS 'Realizes IWorkflowScheduleStore.CreateScheduleAsync. Raises DT006 for a taken id and DT007 when the hub holds 1000 schedules.';

-- ====================================================================================================
-- Procedure	:workflow.sp_update_schedule
-- Purpose	:As in script 00005, and replaces the fairness key with the trailing p_fairness_key.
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
	p_actor				TEXT,
	p_fairness_key		TEXT	DEFAULT NULL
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
		fairness_key = NULLIF(p_fairness_key, ''),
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
COMMENT ON PROCEDURE workflow.sp_update_schedule(TEXT, TEXT, TEXT, TEXT, TEXT, JSONB, BOOLEAN, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, TIMESTAMPTZ, TEXT, INTERVAL, TEXT, TIMESTAMPTZ, BIGINT, TEXT, TEXT)
	IS 'Realizes IWorkflowScheduleStore.UpdateScheduleAsync. Raises DT008 for a stale revision; an unknown id changes nothing.';

-- ====================================================================================================
-- Function	:workflow.fn_get_schedule
-- Purpose	:As in script 00005, and returns the fairness key of the schedule.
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
	updated_by			TEXT,
	fairness_key		TEXT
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
		s.updated_at, s.updated_by, s.fairness_key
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
-- Function	:workflow.fn_query_schedules
-- Purpose	:As in script 00005, and returns the fairness key of the schedule.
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
	updated_by			TEXT,
	fairness_key		TEXT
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
		r.updated_at, r.updated_by, r.fairness_key
	FROM unnest(v_rows) AS r
	ORDER BY r.schedule_id COLLATE "C";
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_query_schedules(TEXT, TEXT, TEXT, TEXT[], INTEGER, TEXT)
	IS 'Realizes IWorkflowScheduleStore.QuerySchedulesAsync. Keyset-paginated on schedule_id, at most 1001 rows; records the row access.';

-- ====================================================================================================
-- Function	:workflow.fn_claim_schedule
-- Purpose	:As in script 00005, and returns the fairness key of the schedule.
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
	running_instance_ids	TEXT[],
	fairness_key			TEXT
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
		),
		s.fairness_key
	FROM workflow.schedules AS s
	WHERE s.hub = p_hub AND s.schedule_id = v_schedule_id;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_claim_schedule(TEXT, INTERVAL)
	IS 'Realizes IWorkflowScheduleStore.TryClaimDueScheduleAsync: leases one due schedule and returns it with the recent instances that run.';

-- ====================================================================================================
-- Procedure	:workflow.sp_start_schedule_instances
-- Purpose	:As in script 00005, and each instance it creates gets the key of its position in trailing p_fairness_keys.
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
	INOUT p_change_payloads		TEXT[],
	p_fairness_keys				TEXT[]	DEFAULT NULL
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
					p_scheduled_start_times[v_position], ARRAY[]::TEXT[], p_is_hidden[v_position], v_created, p_fairness_keys[v_position]);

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
COMMENT ON PROCEDURE workflow.sp_start_schedule_instances(TEXT, TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], TEXT[], JSONB[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TEXT[], TEXT[], TEXT[], TEXT[])
	IS 'Internal: locks and creates the instances of the starts of a schedule in one ascending pass and says what became of each.';

-- ====================================================================================================
-- Procedure	:workflow.sp_complete_schedule_round
-- Purpose	:As in script 00005, and passes the fairness keys of the starts on.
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
	INOUT p_change_payloads			TEXT[]	DEFAULT NULL,
	p_fairness_keys					TEXT[]	DEFAULT NULL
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
		p_statuses, v_held, p_change_payloads, p_fairness_keys);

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
COMMENT ON PROCEDURE workflow.sp_complete_schedule_round(TEXT, TEXT, UUID, TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], TEXT[], JSONB[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TEXT[], TIMESTAMPTZ[], TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ, BIGINT, BIGINT, TEXT, TEXT[], TEXT[], TEXT[])
	IS 'Realizes IWorkflowScheduleStore.CompleteScheduleRoundAsync: creates the instances, queues the terminations and advances the schedule under the claim''s token, all or nothing. p_statuses is NULL when the token no longer holds.';

-- ====================================================================================================
-- Procedure	:workflow.sp_start_scheduled
-- Purpose	:As in script 00006, and passes the fairness keys of the starts on.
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
	p_expected_revision			BIGINT	DEFAULT NULL,
	p_fairness_keys				TEXT[]	DEFAULT NULL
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
		p_names, p_versions, p_start_payloads, p_tags, p_scheduled_start_times, p_is_hidden, NULL, p_statuses, v_held, p_change_payloads, p_fairness_keys);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_start_scheduled(TEXT, TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], TEXT[], JSONB[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TEXT[], BIGINT, TEXT[])
	IS 'Realizes IWorkflowScheduleStore.StartScheduledAsync: creates the instances in one ascending pass and says for each whether it was created, had started or is taken. With an expected revision it raises DT008 for a stale one and returns no statuses for an unknown schedule.';

-- ====================================================================================================
-- Procedure	:workflow.sp_apply_entity_cleanup
-- Purpose	:As in script 00008, and the step queue is deleted by sp_delete_instance_steps, with the hub row taken before
-- 			 the instance rows where a limit, a cap or weighted order applies.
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
	v_release_hubs	TEXT[];
BEGIN
	CALL workflow.sp_lock_release_hubs(p_hub, v_release_hubs);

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

	-- The predicate leaves out an entity with a queued step, so no row is expected here.
	CALL workflow.sp_delete_instance_steps(array_fill(p_hub, ARRAY[cardinality(v_ids)]), v_ids, v_release_hubs);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_apply_entity_cleanup(TEXT, INTERVAL, INTEGER, TEXT[], TEXT[], TEXT[])
	IS 'Realizes IWorkflowEntityStore.ApplyEntityCleanupAsync: re-derives empty-entity candidates and deletes them, with everything they own, in one transaction. The predicate is that of fn_list_entities_for_cleanup''s empty branch, plus a lock_token IS NULL guard so that a claimed instance is never deleted. An entity another transaction holds is skipped, not waited for. p_instance_ids only narrows the candidates, and so does p_name_patterns: an entity with any execution that is not allowed is skipped, never deleted.';

-- ====================================================================================================
-- Procedure	:workflow.sp_purge_instances
-- Purpose	:As in script 00003, and the places of the purged steps go to steps that wait. The hub row is taken before
-- 			 the instance rows where a limit, a cap or weighted order applies.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_purge_instances(
	p_hub					TEXT,
	p_created_time_from		TIMESTAMPTZ,
	p_created_time_to		TIMESTAMPTZ	DEFAULT NULL,
	p_run_statuses			TEXT[]		DEFAULT NULL,
	p_limit					INTEGER		DEFAULT NULL,
	p_instance_ids			TEXT[]		DEFAULT NULL,
	p_completed_time_to		TIMESTAMPTZ	DEFAULT NULL,
	INOUT p_deleted_count	INTEGER		DEFAULT 0,
	p_name_patterns			TEXT[]		DEFAULT ARRAY['*']
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_ids			TEXT[];
	v_run_statuses	TEXT[];
	v_release_hubs	TEXT[];
BEGIN
	CALL workflow.sp_lock_release_hubs(p_hub, v_release_hubs);

	-- An unfinished instance is never purged, whatever is asked for.
	v_run_statuses := ARRAY(
		SELECT t.status
		FROM unnest(ARRAY['Completed', 'ContinuedAsNew', 'Failed', 'Canceled', 'Terminated']) AS t(status)
		WHERE p_run_statuses IS NULL OR t.status = ANY(p_run_statuses)
	);

	IF p_instance_ids IS NULL THEN
		SELECT COALESCE(array_agg(sub.instance_id), ARRAY[]::TEXT[])
		INTO v_ids
		FROM (
			SELECT i.instance_id
			FROM workflow.instances AS i
			WHERE i.hub = p_hub
				AND i.current_execution_created_at >= p_created_time_from
				AND (p_created_time_to IS NULL OR i.current_execution_created_at <= p_created_time_to)
				AND (p_completed_time_to IS NULL OR EXISTS (
					SELECT 1
					FROM workflow.executions AS e
					WHERE e.hub = i.hub
						AND e.instance_id = i.instance_id
						AND e.execution_id = i.current_execution_id
						AND e.execution_created_at = i.current_execution_created_at
						AND COALESCE(e.completed_time, e.last_updated_at) <= p_completed_time_to
				))
				AND i.run_status = ANY(v_run_statuses)
				AND i.visible_at IS NULL
				AND i.lock_token IS NULL
				AND ('*' = ANY(p_name_patterns) OR (
					EXISTS (SELECT 1 FROM workflow.executions AS n WHERE n.hub = i.hub AND n.instance_id = i.instance_id)
					AND NOT EXISTS (
						SELECT 1
						FROM workflow.executions AS n
						WHERE n.hub = i.hub
							AND n.instance_id = i.instance_id
							AND NOT workflow.fn_execution_allowed(p_name_patterns, n.name, n.instance_id)
					)
				))
			ORDER BY i.current_execution_created_at
			LIMIT p_limit
			FOR UPDATE OF i SKIP LOCKED
		) AS sub;
	ELSE
		SELECT COALESCE(array_agg(sub.instance_id), ARRAY[]::TEXT[])
		INTO v_ids
		FROM (
			SELECT i.instance_id
			FROM workflow.instances AS i
			WHERE i.hub = p_hub
				AND i.instance_id = ANY(p_instance_ids)
				AND i.current_execution_created_at >= p_created_time_from
				AND (p_created_time_to IS NULL OR i.current_execution_created_at <= p_created_time_to)
				AND (p_completed_time_to IS NULL OR EXISTS (
					SELECT 1
					FROM workflow.executions AS e
					WHERE e.hub = i.hub
						AND e.instance_id = i.instance_id
						AND e.execution_id = i.current_execution_id
						AND e.execution_created_at = i.current_execution_created_at
						AND COALESCE(e.completed_time, e.last_updated_at) <= p_completed_time_to
				))
				AND i.run_status = ANY(v_run_statuses)
				AND i.visible_at IS NULL
				AND i.lock_token IS NULL
				AND ('*' = ANY(p_name_patterns) OR (
					EXISTS (SELECT 1 FROM workflow.executions AS n WHERE n.hub = i.hub AND n.instance_id = i.instance_id)
					AND NOT EXISTS (
						SELECT 1
						FROM workflow.executions AS n
						WHERE n.hub = i.hub
							AND n.instance_id = i.instance_id
							AND NOT workflow.fn_execution_allowed(p_name_patterns, n.name, n.instance_id)
					)
				))
			ORDER BY i.instance_id
			LIMIT p_limit
			FOR UPDATE OF i
		) AS sub;
	END IF;

	WITH deleted_history AS (
		DELETE FROM workflow.history WHERE hub = p_hub AND instance_id = ANY(v_ids)
	),
	deleted_executions AS (
		DELETE FROM workflow.executions WHERE hub = p_hub AND instance_id = ANY(v_ids)
	),
	deleted_messages AS (
		DELETE FROM workflow.messages WHERE hub = p_hub AND target_instance_id = ANY(v_ids)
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
	SELECT count(*) INTO p_deleted_count FROM deleted_instances;

	-- Last, so that key rows are held briefly.
	CALL workflow.sp_delete_instance_steps(array_fill(p_hub, ARRAY[cardinality(v_ids)]), v_ids, v_release_hubs);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_purge_instances(TEXT, TIMESTAMPTZ, TIMESTAMPTZ, TEXT[], INTEGER, TEXT[], TIMESTAMPTZ, INTEGER, TEXT[])
	IS 'Realizes IWorkflowStateStore.PurgeInstancesAsync: bounded/batched row-wise delete across history, executions, messages, step_messages, approvals, log_streams and instances, approval notices and log entries following their parents. Only finished instances with no pending or claimed work are purged. A purge over a range skips instances in use; a purge naming instance ids waits for them. p_name_patterns restricts the purge to instances whose every execution is allowed, and adds no lock.';

-- ====================================================================================================
-- Procedure	:workflow.sp_purge_partition_instances
-- Purpose	:As in script 00001, and the places of the purged steps go to steps that wait. The rows of the hubs with a
-- 			 limit, a cap or weighted order are taken before the instance rows.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_purge_partition_instances(
	p_lower_bound			TIMESTAMPTZ,
	p_upper_bound			TIMESTAMPTZ,
	p_limit					INTEGER		DEFAULT NULL,
	INOUT p_deleted_count	INTEGER		DEFAULT 0,
	INOUT p_has_remaining	BOOLEAN		DEFAULT FALSE
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_hubs	TEXT[];
	v_ids	TEXT[];
	v_release_hubs	TEXT[];
BEGIN
	CALL workflow.sp_lock_release_hubs(NULL, v_release_hubs);

	SELECT
		COALESCE(array_agg(sub.hub ORDER BY sub.hub, sub.instance_id), ARRAY[]::TEXT[]),
		COALESCE(array_agg(sub.instance_id ORDER BY sub.hub, sub.instance_id), ARRAY[]::TEXT[])
	INTO v_hubs, v_ids
	FROM (
		SELECT i.hub, i.instance_id
		FROM workflow.instances AS i
		WHERE i.current_execution_created_at >= p_lower_bound
			AND i.current_execution_created_at < p_upper_bound
			AND i.run_status NOT IN ('Running', 'Pending', 'Suspended')
			AND i.visible_at IS NULL
			AND i.lock_token IS NULL
		ORDER BY i.current_execution_created_at
		LIMIT p_limit
		FOR UPDATE OF i SKIP LOCKED
	) AS sub;

	WITH deleted_messages AS (
		DELETE FROM workflow.messages
		WHERE (hub, target_instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
	),
	deleted_approvals AS (
		DELETE FROM workflow.approvals
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
	),
	deleted_log_streams AS (
		DELETE FROM workflow.log_streams
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
	),
	deleted_instances AS (
		DELETE FROM workflow.instances
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
		RETURNING instance_id
	)
	SELECT count(*) INTO p_deleted_count FROM deleted_instances;

	-- The earlier executions in the range of instances that live on (see the Notes of the header).
	DELETE FROM workflow.log_streams AS s
	WHERE s.execution_created_at >= p_lower_bound
		AND s.execution_created_at < p_upper_bound
		AND NOT EXISTS (
			SELECT 1 FROM workflow.instances AS i
			WHERE i.hub = s.hub
				AND i.instance_id = s.instance_id
				AND i.current_execution_created_at >= p_lower_bound
				AND i.current_execution_created_at < p_upper_bound
		);

	p_has_remaining := EXISTS (
		SELECT 1 FROM workflow.instances AS i
		WHERE i.current_execution_created_at >= p_lower_bound AND i.current_execution_created_at < p_upper_bound
	);

	-- Last, so that key rows are held briefly.
	CALL workflow.sp_delete_instance_steps(v_hubs, v_ids, v_release_hubs);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_purge_partition_instances(TIMESTAMPTZ, TIMESTAMPTZ, INTEGER, INTEGER, BOOLEAN)
	IS 'Cross-hub, bounded/batched row-wise delete of the finished, at-rest instances whose current execution falls in [p_lower_bound, p_upper_bound), with their messages, step_messages, approvals and log_streams, and of the log_streams of earlier executions in that range whose instance has moved on. Instances in use are skipped, and p_has_remaining says whether the range still holds any, in which case its partitions must not be dropped.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_headless_instances
-- Purpose	:As in script 00001, and the places of the deleted steps go to steps that wait. The rows of the hubs with a
-- 			 limit, a cap or weighted order are taken before the instance rows.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_delete_headless_instances(
	p_limit					INTEGER	DEFAULT NULL,
	INOUT p_deleted_count	INTEGER	DEFAULT 0,
	p_full					BOOLEAN	DEFAULT FALSE
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
SET datestyle = 'ISO'
AS $BODY$
DECLARE
	v_gaps			TSTZMULTIRANGE := tstzmultirange(tstzrange(NULL, NULL));
	v_gap			TSTZRANGE;
	v_found_hubs	TEXT[];
	v_found_ids		TEXT[];
	v_locked_hubs	TEXT[] := ARRAY[]::TEXT[];
	v_locked_ids	TEXT[] := ARRAY[]::TEXT[];
	v_hubs			TEXT[];
	v_ids			TEXT[];
	v_release_hubs	TEXT[];
BEGIN
	CALL workflow.sp_lock_release_hubs(NULL, v_release_hubs);

	-- The creation times no attached executions partition covers. A partition whose bound this cannot read, or whose
	-- detach is pending, covers nothing, so its range is searched.
	IF NOT COALESCE(p_full, FALSE) THEN
		SELECT v_gaps - COALESCE(range_agg(tstzrange(b.bound[1]::TIMESTAMPTZ, b.bound[2]::TIMESTAMPTZ)), '{}'::TSTZMULTIRANGE)
		INTO v_gaps
		FROM (
			SELECT regexp_match(pg_get_expr(c.relpartbound, c.oid),
				'^FOR VALUES FROM \((?:''([^'']+)''|MINVALUE)\) TO \((?:''([^'']+)''|MAXVALUE)\)$') AS bound
			FROM pg_inherits AS h
			JOIN pg_class AS c ON c.oid = h.inhrelid
			WHERE h.inhparent = 'workflow.executions'::REGCLASS AND NOT h.inhdetachpending
		) AS b
		WHERE b.bound IS NOT NULL;
	END IF;

	-- Statement 1: lock candidates whose current execution does not exist at all, one uncovered range at a time. No
	-- order between ranges matters: SKIP LOCKED never waits.
	FOR v_gap IN SELECT u.gap FROM unnest(v_gaps) AS u(gap) LOOP
		EXIT WHEN cardinality(v_locked_ids) >= p_limit;

		SELECT
			COALESCE(array_agg(sub.hub ORDER BY sub.hub, sub.instance_id), ARRAY[]::TEXT[]),
			COALESCE(array_agg(sub.instance_id ORDER BY sub.hub, sub.instance_id), ARRAY[]::TEXT[])
		INTO v_found_hubs, v_found_ids
		FROM (
			SELECT i.hub, i.instance_id
			FROM workflow.instances AS i
			WHERE i.current_execution_created_at >= COALESCE(lower(v_gap), '-infinity')
				AND i.current_execution_created_at < COALESCE(upper(v_gap), 'infinity')
				AND NOT EXISTS (
					SELECT 1 FROM workflow.executions AS e
					WHERE e.hub = i.hub
						AND e.instance_id = i.instance_id
						AND e.execution_id = i.current_execution_id
						AND e.execution_created_at = i.current_execution_created_at
				)
			ORDER BY i.hub, i.instance_id
			LIMIT p_limit - cardinality(v_locked_ids)
			FOR UPDATE OF i SKIP LOCKED
		) AS sub;

		v_locked_hubs := v_locked_hubs || v_found_hubs;
		v_locked_ids := v_locked_ids || v_found_ids;
	END LOOP;

	-- Statement 2: re-check under lock — a replacement or a continue-as-new committed since statement 1's snapshot may
	-- have pointed current_execution_id at a row that exists, and executions is another table than the one locked.
	SELECT
		COALESCE(array_agg(i.hub ORDER BY i.hub, i.instance_id), ARRAY[]::TEXT[]),
		COALESCE(array_agg(i.instance_id ORDER BY i.hub, i.instance_id), ARRAY[]::TEXT[])
	INTO v_hubs, v_ids
	FROM workflow.instances AS i
	WHERE (i.hub, i.instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_locked_hubs, v_locked_ids) AS t(hub, instance_id))
		AND NOT EXISTS (
			SELECT 1 FROM workflow.executions AS e
			WHERE e.hub = i.hub
				AND e.instance_id = i.instance_id
				AND e.execution_id = i.current_execution_id
				AND e.execution_created_at = i.current_execution_created_at
		);

	-- Statement 3: delete only the confirmed set, still under statement 1's row locks.
	WITH deleted_messages AS (
		DELETE FROM workflow.messages
		WHERE (hub, target_instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
	),
	deleted_approvals AS (
		DELETE FROM workflow.approvals
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
	),
	deleted_log_streams AS (
		DELETE FROM workflow.log_streams
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
	),
	deleted_instances AS (
		DELETE FROM workflow.instances
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
		RETURNING instance_id
	)
	SELECT count(*) INTO p_deleted_count FROM deleted_instances;

	-- Last, so that key rows are held briefly.
	CALL workflow.sp_delete_instance_steps(v_hubs, v_ids, v_release_hubs);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_headless_instances(INTEGER, INTEGER, BOOLEAN)
	IS 'Backstop, bounded/batched delete of instances (with their messages, step_messages, approvals and log_streams) whose current_execution_id and current_execution_created_at no longer match any executions row — orphaned by a partition drop. Unless p_full is true only the creation times that no attached executions partition covers are read; a full call reads every instance and also finds the orphans of a month that was dropped and created again. Instances in use are skipped. Safe to run unconditionally: such a row can never be dispatched again.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_hub
-- Purpose	:As in script 00010, and it deletes the limits, keys and clocks of the hub too. The settings of the hub go
-- 			 with its row. The step lock and the writer lock are taken exclusive before the row, so that calls that arrive
-- 			 while the deletion waits queue behind it and the ones it makes wait fail with DT003.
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
	-- The step lock first, as in every routine that takes both.
	PERFORM pg_advisory_xact_lock(2003200115, (hashtextextended(p_name, 0) % 2147483647)::INTEGER);
	PERFORM pg_advisory_xact_lock(2003200119, (hashtextextended(p_name, 0) % 2147483647)::INTEGER);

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
	-- Key rows before step rows, the lock order of the limit routines; the clock rows come last.
	DELETE FROM workflow.fairness_keys WHERE hub = p_name;
	DELETE FROM workflow.limit_keys WHERE hub = p_name;
	DELETE FROM workflow.step_messages WHERE hub = p_name;
	DELETE FROM workflow.fair_clocks WHERE hub = p_name;
	DELETE FROM workflow.limits WHERE hub = p_name;
	DELETE FROM workflow.instances WHERE hub = p_name;
	-- Notices go with their approvals, by the foreign key's cascade.
	DELETE FROM workflow.approvals WHERE hub = p_name;
	-- Entries go with their streams, by cascade.
	DELETE FROM workflow.log_streams WHERE hub = p_name;
	-- A worker still running registers again at its next heartbeat, and is reclaimed by maintenance once it stops.
	DELETE FROM workflow.workers WHERE hub = p_name;
	-- A round in flight holds the hub's row, so it has committed; an update or a claim of one schedule is waited for here.
	DELETE FROM workflow.schedules WHERE hub = p_name;
	-- A change of status in flight is waited for here.
	DELETE FROM workflow.connector_definitions WHERE hub = p_name;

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
	IS 'Deletes a hub''s storage and every instance it holds, approvals and logs included, removes its schedules, connectors, limits and fairness keys, forgets its workers, and, for a hub that has a row in hubs, deletes the row and deactivates every API key the hub issued; a name with no row keeps its keys. It takes the hub''s step and writer locks and then its own row first, which the routines that create rows of a hub share, so that it waits for the ones in flight; then the hub''s instance rows, one at a time in ascending instance_id order like the engine''s per-call routines, so that a checkpoint or any other call that holds an instance row and then writes the instance''s rows waits for it at that row instead of closing a cycle with it. Realizes IWorkflowStoreLifecycle.DeleteAsync.';

-- ====================================================================================================
-- Grants and old signatures
-- Purpose	:Copies each EXECUTE grant of an old signature to the recreated routine, then drops the old one, as script 00003
-- 			 does. When the old one is gone, because the script ran before, there is nothing to copy and the new routine
-- 			 keeps its grants. Nothing is kept in a temporary table: the deployment tool replays on one session. The only
-- 			 dynamic text is the catalog's own routine signature and role name, quoted by format(), never caller input.
-- ====================================================================================================
DO $BODY$
DECLARE
	v_pair		RECORD;
	v_grant		RECORD;
BEGIN
	FOR v_pair IN
		SELECT to_regprocedure(s.old_signature) AS old_routine, to_regprocedure(s.new_signature) AS new_routine
		FROM (VALUES
			('workflow.fn_claim_step(text,text,interval,boolean)',
				'workflow.fn_claim_step(text,text,interval,boolean,integer)'),
			('workflow.sp_create_workflow(text,text,text,timestamptz,text,text,text,jsonb,timestamptz,text[],boolean,text[])',
				'workflow.sp_create_workflow(text,text,text,timestamptz,text,text,text,jsonb,timestamptz,text[],boolean,text[],text)'),
			('workflow.sp_send_messages(text,text[],text[],timestamptz[],boolean[],text[],timestamptz[],text[],text[],boolean[],boolean[],text[],text[],integer[],text[])',
				'workflow.sp_send_messages(text,text[],text[],timestamptz[],boolean[],text[],timestamptz[],text[],text[],boolean[],boolean[],text[],text[],integer[],text[],text[])'),
			('workflow.sp_checkpoint_workflow(text,text,text,timestamptz,uuid,bigint[],text[],uuid[],text[],text[],timestamptz[],text[],timestamptz[],text[],text[],boolean[],text[],text[],timestamptz[],text[],timestamptz[],text,text,text,text,text,text,text,jsonb,text,text,integer,timestamptz,timestamptz,bigint,bigint,integer,text,timestamptz,text[],text[],integer[],text[],text[],timestamptz[],timestamptz[],text[],timestamptz[],text[],boolean[],text[],boolean[],text[],text[],integer[],text[])',
				'workflow.sp_checkpoint_workflow(text,text,text,timestamptz,uuid,bigint[],text[],uuid[],text[],text[],timestamptz[],text[],timestamptz[],text[],text[],boolean[],text[],text[],timestamptz[],text[],timestamptz[],text,text,text,text,text,text,text,jsonb,text,text,integer,timestamptz,timestamptz,bigint,bigint,integer,text,timestamptz,text[],text[],integer[],text[],text[],timestamptz[],timestamptz[],text[],timestamptz[],text[],boolean[],text[],boolean[],text[],text[],integer[],text[],text[],text[],text[],smallint[],text[])'),
			('workflow.sp_create_schedule(text,text,text,text,text,jsonb,boolean,text,interval,text,timestamptz,timestamptz,text,interval,text,timestamptz,text)',
				'workflow.sp_create_schedule(text,text,text,text,text,jsonb,boolean,text,interval,text,timestamptz,timestamptz,text,interval,text,timestamptz,text,text)'),
			('workflow.sp_update_schedule(text,text,text,text,text,jsonb,boolean,text,interval,text,timestamptz,timestamptz,text,interval,text,timestamptz,bigint,text)',
				'workflow.sp_update_schedule(text,text,text,text,text,jsonb,boolean,text,interval,text,timestamptz,timestamptz,text,interval,text,timestamptz,bigint,text,text)'),
			('workflow.sp_start_schedule_instances(text,text,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[],text[],text[])',
				'workflow.sp_start_schedule_instances(text,text,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[],text[],text[],text[])'),
			('workflow.sp_complete_schedule_round(text,text,uuid,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[],timestamptz[],timestamptz,timestamptz,timestamptz,timestamptz,bigint,bigint,text,text[],text[])',
				'workflow.sp_complete_schedule_round(text,text,uuid,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[],timestamptz[],timestamptz,timestamptz,timestamptz,timestamptz,bigint,bigint,text,text[],text[],text[])'),
			('workflow.sp_start_scheduled(text,text,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[],bigint)',
				'workflow.sp_start_scheduled(text,text,text[],text[],timestamptz[],text[],text[],text[],jsonb[],timestamptz[],boolean[],text[],text[],bigint,text[])'),
			('workflow.fn_get_step_queue_v10(text,text)',
				'workflow.fn_get_step_queue(text,text)'),
			('workflow.fn_get_workflow_state_v10(text,text,text)',
				'workflow.fn_get_workflow_state(text,text,text)'),
			('workflow.fn_get_all_execution_states_v10(text,text,integer)',
				'workflow.fn_get_all_execution_states(text,text,integer)'),
			('workflow.fn_get_schedule_v10(text,text)',
				'workflow.fn_get_schedule(text,text)'),
			('workflow.fn_query_schedules_v10(text,text,text,text[],integer,text)',
				'workflow.fn_query_schedules(text,text,text,text[],integer,text)'),
			('workflow.fn_claim_schedule_v10(text,interval)',
				'workflow.fn_claim_schedule(text,interval)')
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
			AND p.proname = ANY(ARRAY[
				'sp_queue_steps', 'sp_tag_steps', 'sp_admit_waiting_steps', 'fn_get_step_queue', 'fn_claim_step', 'sp_abandon_step',
				'sp_lock_hub', 'sp_lock_step_hub', 'sp_lock_limit_hub', 'sp_lock_admission_keys', 'sp_admit_steps', 'sp_lock_judged_keys', 'sp_return_steps_to_waiting',
				'sp_judge_waiting_steps', 'sp_refresh_limit_flags', 'sp_set_limit', 'sp_delete_limit', 'fn_list_limits',
				'fn_get_limit_usage', 'fn_get_fairness_settings', 'sp_set_fairness_settings', 'fn_get_fairness_key',
				'sp_set_fairness_key', 'sp_delete_fairness_key', 'fn_get_fairness_usage', 'sp_remove_unused_limit_keys',
				'sp_create_workflow', 'sp_complete_step', 'sp_send_messages', 'sp_checkpoint_workflow', 'fn_get_workflow_state',
				'fn_get_all_execution_states', 'sp_create_schedule', 'sp_update_schedule', 'fn_get_schedule',
				'fn_query_schedules', 'fn_claim_schedule', 'sp_start_schedule_instances', 'sp_complete_schedule_round',
				'sp_start_scheduled', 'sp_lock_release_hubs', 'sp_delete_instance_steps', 'sp_apply_entity_cleanup', 'sp_purge_instances',
				'sp_purge_partition_instances', 'sp_delete_headless_instances', 'sp_delete_hub'])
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
VALUES ('workflow', 11, '00011-step-limits.pgsql')
ON CONFLICT DO NOTHING;
