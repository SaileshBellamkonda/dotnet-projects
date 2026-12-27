-- ====================================================================================================
-- OpsRotaPlus Schema - Alerts, SLA Targets and On-Call Levels
-- Purpose:        Alerts with their history, notifications and automation runs, SLA targets per assignment group and
--                 severity, round robin assignment of the person on call, and escalation levels that page that person.
-- Version:        3.x
-- Dependencies:   opsrotaplus/00001-baseline.pgsql and core version 1 or later (database/postgresql/core).
--                 Run it as a superuser, or as a role that is already a member of goldbull_owner.
-- Last Updated:   2026-12-27
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
			USING ERRCODE = 'SV002';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Order Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF to_regprocedure('opsrotaplus.get_version()') IS NULL THEN
		RAISE EXCEPTION 'Script opsrotaplus/00002-alerts.pgsql is out of order: the opsrotaplus schema records no version. Run opsrotaplus/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF opsrotaplus.get_version() NOT IN (1, 2) THEN
		RAISE EXCEPTION 'Script opsrotaplus/00002-alerts.pgsql is out of order: the opsrotaplus schema is at version %.', opsrotaplus.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:opsrotaplus.escalation_matrix (column target_on_call)
-- Purpose	:A level names exactly one target: a user, a group or the person on call of the level's group.
--			 A reassign level still needs target_group_id (chk_escalation_action), so it is never on-call.
-- ====================================================================================================
ALTER TABLE opsrotaplus.escalation_matrix
	ADD COLUMN IF NOT EXISTS target_on_call BOOLEAN NOT NULL DEFAULT FALSE;

COMMENT ON COLUMN opsrotaplus.escalation_matrix.target_on_call
	IS 'Whether the level pages the person on call of its assignment group; then no user or group target is set.';

DO $BODY$
BEGIN
	IF NOT EXISTS (
		SELECT 1
		FROM pg_catalog.pg_constraint
		WHERE conrelid = 'opsrotaplus.escalation_matrix'::REGCLASS
			AND conname = 'chk_escalation_target'
			AND pg_catalog.pg_get_constraintdef(oid) LIKE '%target_on_call%'
	) THEN
		ALTER TABLE opsrotaplus.escalation_matrix DROP CONSTRAINT IF EXISTS chk_escalation_target;
		ALTER TABLE opsrotaplus.escalation_matrix
			ADD CONSTRAINT chk_escalation_target
			CHECK (num_nonnulls(target_user_id, target_group_id) + target_on_call::INTEGER = 1) NOT VALID;
		ALTER TABLE opsrotaplus.escalation_matrix VALIDATE CONSTRAINT chk_escalation_target;
	END IF;
END
$BODY$;

COMMENT ON CONSTRAINT chk_escalation_target ON opsrotaplus.escalation_matrix
	IS 'Exactly one of target_user_id, target_group_id and target_on_call.';

-- ====================================================================================================
-- Table	:opsrotaplus.alerts
-- Purpose	:One row per alert, with its escalation run, acknowledgement, resolution and deadline state.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.alerts (
	id							UUID			NOT NULL DEFAULT uuid_generate_v4(),
	assignment_group_id			UUID			NOT NULL,
	dedup_key					TEXT			NOT NULL,
	status						TEXT			NOT NULL DEFAULT 'open',
	run_number					INTEGER			NOT NULL DEFAULT 1,
	severity					TEXT			NOT NULL,
	data						JSONB			NOT NULL DEFAULT '{}',
	ticket_reference			TEXT			NULL,
	assignee_user_id			UUID			NULL,													-- Logical reference to core.users.id (NO FK - cross-schema)
	acknowledged_at				TIMESTAMPTZ		NULL,
	acknowledged_by_user_id		UUID			NULL,
	acknowledged_by_name		TEXT			NULL,
	resolved_at					TIMESTAMPTZ		NULL,
	resolved_by_user_id			UUID			NULL,
	resolved_by_name			TEXT			NULL,
	resolve_by					TIMESTAMPTZ		NULL,
	resolve_by_source			TEXT			NULL,
	on_hold_since				TIMESTAMPTZ		NULL,
	held_seconds				BIGINT			NOT NULL DEFAULT 0,
	source_answered_at			TIMESTAMPTZ		NULL,
	sla_warned_for				TIMESTAMPTZ		NULL,
	sla_breached_for			TIMESTAMPTZ		NULL,
	created_at					TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by					TEXT			NOT NULL DEFAULT core.get_actor(),
	updated_at					TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by					TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_alerts						PRIMARY KEY (id),
	CONSTRAINT fk_alerts_assignment_group		FOREIGN KEY (assignment_group_id) REFERENCES opsrotaplus.assignment_groups (id),
	CONSTRAINT chk_alerts_dedup_key				CHECK (char_length(dedup_key) BETWEEN 1 AND 512),
	CONSTRAINT chk_alerts_status				CHECK (status IN ('open', 'acknowledged', 'unacknowledged', 'resolved')),
	CONSTRAINT chk_alerts_run_number			CHECK (run_number > 0),
	CONSTRAINT chk_alerts_severity				CHECK (severity IN ('low', 'medium', 'high', 'critical')),
	CONSTRAINT chk_alerts_ticket_reference		CHECK (char_length(ticket_reference) BETWEEN 1 AND 255),
	CONSTRAINT chk_alerts_assignee_user_id		CHECK (assignee_user_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	-- A resolved alert keeps the acknowledgement it had.
	CONSTRAINT chk_alerts_acknowledged			CHECK (
		(status = 'resolved' OR (status = 'acknowledged') = (acknowledged_at IS NOT NULL))
		AND (acknowledged_at IS NULL) = (acknowledged_by_name IS NULL)
		AND (acknowledged_by_user_id IS NULL OR acknowledged_at IS NOT NULL)
	),
	CONSTRAINT chk_alerts_resolved				CHECK (
		(status = 'resolved') = (resolved_at IS NOT NULL)
		AND (resolved_at IS NULL) = (resolved_by_name IS NULL)
		AND (resolved_by_user_id IS NULL OR resolved_at IS NOT NULL)
	),
	CONSTRAINT chk_alerts_actor_name_length		CHECK (char_length(acknowledged_by_name) <= 255 AND char_length(resolved_by_name) <= 255),
	CONSTRAINT chk_alerts_resolve_by_source		CHECK (resolve_by_source IN ('ticket', 'sla_target')),
	CONSTRAINT chk_alerts_held_seconds			CHECK (held_seconds >= 0),
	CONSTRAINT chk_alerts_created_by_length		CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_alerts_updated_by_length		CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.alerts OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.alerts
	IS 'Alerts and the state of their escalation and deadline. created_at is the time the alert opened.';
COMMENT ON COLUMN opsrotaplus.alerts.dedup_key
	IS 'Unique among alerts that are not resolved, whatever their group.';
COMMENT ON COLUMN opsrotaplus.alerts.run_number
	IS 'The current escalation run; raised by compare and set to start another.';
COMMENT ON COLUMN opsrotaplus.alerts.data
	IS 'Caller supplied data of the alert; may hold personal data and must hold no secrets.';
COMMENT ON COLUMN opsrotaplus.alerts.assignee_user_id
	IS 'The person on call assigned to the alert, a core.users.id without a foreign key.';
COMMENT ON COLUMN opsrotaplus.alerts.acknowledged_by_name
	IS 'Name of who acknowledged (personal data).';
COMMENT ON COLUMN opsrotaplus.alerts.resolved_by_name
	IS 'Name of who resolved (personal data).';
COMMENT ON COLUMN opsrotaplus.alerts.resolve_by
	IS 'The last computed deadline, NULL when none is known.';
COMMENT ON COLUMN opsrotaplus.alerts.resolve_by_source
	IS 'Where resolve_by came from: the ticket or the SLA target.';
COMMENT ON COLUMN opsrotaplus.alerts.held_seconds
	IS 'Seconds the alert was on hold before the current hold.';
COMMENT ON COLUMN opsrotaplus.alerts.source_answered_at
	IS 'When the deadline source last answered, NULL when it never did.';
COMMENT ON COLUMN opsrotaplus.alerts.sla_warned_for
	IS 'The deadline the warning was sent for.';
COMMENT ON COLUMN opsrotaplus.alerts.sla_breached_for
	IS 'The deadline that already returned the alert to open; never cleared.';

-- ====================================================================================================
-- Index	:idx_alerts_dedup_key
-- Purpose	:Enforces one unresolved alert per dedup key.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_alerts_dedup_key ON opsrotaplus.alerts (dedup_key)
WHERE
	status <> 'resolved';
COMMENT ON INDEX opsrotaplus.idx_alerts_dedup_key
	IS 'One unresolved alert per dedup key.';

-- ====================================================================================================
-- Index	:idx_alerts_assignment_group
-- Purpose	:Supports the foreign key to assignment_groups.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_alerts_assignment_group ON opsrotaplus.alerts (assignment_group_id);
COMMENT ON INDEX opsrotaplus.idx_alerts_assignment_group
	IS 'Supports the foreign key to assignment_groups.';

-- ====================================================================================================
-- Trigger	:tr_alerts_audit_columns
-- Purpose	:Updates the audit columns before a row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_alerts_audit_columns
	BEFORE UPDATE ON opsrotaplus.alerts
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_alerts_audit_columns ON opsrotaplus.alerts
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:opsrotaplus.alert_events
-- Purpose	:History of an alert. Append only. The actor is a user id and never a name, so there is no
--			 created_by column: the audit actor can be a person's name.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.alert_events (
	id					UUID			NOT NULL DEFAULT uuid_generate_v4(),
	alert_id			UUID			NOT NULL,
	run_number			INTEGER			NOT NULL,
	kind				TEXT			NOT NULL,
	actor_user_id		UUID			NULL,
	detail				TEXT			NULL,
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,

	CONSTRAINT pk_alert_events				PRIMARY KEY (id),
	CONSTRAINT fk_alert_events_alert		FOREIGN KEY (alert_id) REFERENCES opsrotaplus.alerts (id) ON DELETE CASCADE,
	-- No list of values: a new kind of event must not need a schema script.
	CONSTRAINT chk_alert_events_kind		CHECK (char_length(kind) BETWEEN 1 AND 63),
	CONSTRAINT chk_alert_events_detail		CHECK (char_length(detail) <= 4000)
);
ALTER TABLE opsrotaplus.alert_events OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.alert_events
	IS 'Append-only history of alerts.';
COMMENT ON COLUMN opsrotaplus.alert_events.detail
	IS 'Fixed text and ids; no contact details.';

-- ====================================================================================================
-- Index	:idx_alert_events_alert
-- Purpose	:Reads the history of one alert in order and supports the foreign key.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_alert_events_alert ON opsrotaplus.alert_events (alert_id, created_at);
COMMENT ON INDEX opsrotaplus.idx_alert_events_alert
	IS 'History of one alert in order; supports the foreign key.';

-- ====================================================================================================
-- Table	:opsrotaplus.notifications
-- Purpose	:One row per notification of an alert: claimed before the send, then marked sent. The
--			 occurrence (run, plan, repeat, level, purpose and deadline) lets a later run page again.
--			 The recipient is a person or a group; a group row is one post to the channel of the group.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.notifications (
	id					UUID			NOT NULL DEFAULT uuid_generate_v4(),
	alert_id			UUID			NOT NULL,
	run_number			INTEGER			NOT NULL,
	plan_number			INTEGER			NOT NULL,
	repeat_number		INTEGER			NOT NULL,
	level_number		INTEGER			NOT NULL,
	purpose				TEXT			NOT NULL,
	deadline			TIMESTAMPTZ		NULL,
	user_id				UUID			NULL,														-- Logical reference to core.users.id (NO FK - cross-schema)
	group_id			UUID			NULL,														-- Logical reference to core.groups.id (NO FK - cross-schema)
	channel				TEXT			NOT NULL,
	sent_at				TIMESTAMPTZ		NULL,
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),
	updated_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by			TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_notifications				PRIMARY KEY (id),
	CONSTRAINT uq_notifications_key			UNIQUE NULLS NOT DISTINCT
		(alert_id, run_number, plan_number, repeat_number, level_number, purpose, deadline, user_id, group_id, channel),
	CONSTRAINT fk_notifications_alert		FOREIGN KEY (alert_id) REFERENCES opsrotaplus.alerts (id) ON DELETE CASCADE,
	CONSTRAINT chk_notifications_numbers	CHECK (run_number > 0 AND plan_number >= 0 AND repeat_number >= 0 AND level_number >= 0),
	CONSTRAINT chk_notifications_purpose	CHECK (purpose IN ('page', 'reminder', 'fallback', 'notice')),
	CONSTRAINT chk_notifications_recipient	CHECK (num_nonnulls(user_id, group_id) = 1),
	CONSTRAINT chk_notifications_user_id	CHECK (user_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_notifications_group_id	CHECK (group_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_notifications_channel	CHECK (channel IN ('email', 'sms', 'phone_call', 'push_notification', 'webhook', 'slack', 'microsoft_teams')),
	CONSTRAINT chk_notifications_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_notifications_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.notifications OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.notifications
	IS 'Claimed and sent notifications of alerts.';
COMMENT ON COLUMN opsrotaplus.notifications.user_id
	IS 'The person notified, a core.users.id without a foreign key; NULL for a post to a group.';
COMMENT ON COLUMN opsrotaplus.notifications.group_id
	IS 'The group posted to, a core.groups.id without a foreign key; NULL for a notification of a person.';
COMMENT ON COLUMN opsrotaplus.notifications.sent_at
	IS 'When the provider accepted the send, NULL while the notification is only claimed.';

-- ====================================================================================================
-- Trigger	:tr_notifications_audit_columns
-- Purpose	:Updates the audit columns before a row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_notifications_audit_columns
	BEFORE UPDATE ON opsrotaplus.notifications
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_notifications_audit_columns ON opsrotaplus.notifications
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:opsrotaplus.alert_automations
-- Purpose	:Which automation rules ran for an alert, and in which run. Append only.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.alert_automations (
	alert_id			UUID			NOT NULL,
	rule_id				UUID			NOT NULL,													-- No FK: a deleted rule must not fail a claim
	run_number			INTEGER			NOT NULL,
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_alert_automations				PRIMARY KEY (alert_id, rule_id),
	CONSTRAINT fk_alert_automations_alert		FOREIGN KEY (alert_id) REFERENCES opsrotaplus.alerts (id) ON DELETE CASCADE,
	CONSTRAINT chk_alert_automations_run_number	CHECK (run_number > 0),
	CONSTRAINT chk_alert_automations_created_by_length	CHECK (char_length(created_by) <= 255)
);
ALTER TABLE opsrotaplus.alert_automations OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.alert_automations
	IS 'Append-only: a rule runs once for an alert, in the run that claimed it.';

-- ====================================================================================================
-- Table	:opsrotaplus.sla_targets
-- Purpose	:Time to resolve an alert of a group and severity.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.sla_targets (
	id						UUID			NOT NULL DEFAULT uuid_generate_v4(),
	assignment_group_id		UUID			NOT NULL,
	severity				TEXT			NOT NULL,
	resolve_minutes			INTEGER			NOT NULL,
	warn_percent			INTEGER			NULL,
	is_active				BOOLEAN			NOT NULL DEFAULT TRUE,
	created_at				TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by				TEXT			NOT NULL DEFAULT core.get_actor(),
	updated_at				TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by				TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_sla_targets					PRIMARY KEY (id),
	CONSTRAINT fk_sla_targets_assignment_group	FOREIGN KEY (assignment_group_id) REFERENCES opsrotaplus.assignment_groups (id),
	CONSTRAINT chk_sla_targets_severity			CHECK (severity IN ('low', 'medium', 'high', 'critical')),
	CONSTRAINT chk_sla_targets_resolve_minutes	CHECK (resolve_minutes > 0),
	CONSTRAINT chk_sla_targets_warn_percent		CHECK (warn_percent BETWEEN 1 AND 99),
	CONSTRAINT chk_sla_targets_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_sla_targets_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.sla_targets OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.sla_targets
	IS 'SLA targets per assignment group and severity.';
COMMENT ON COLUMN opsrotaplus.sla_targets.warn_percent
	IS 'Warning point in percent of the time to the deadline; NULL uses the configured default.';

-- ====================================================================================================
-- Index	:idx_sla_targets_group_severity
-- Purpose	:Enforces one active target per group and severity.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_sla_targets_group_severity ON opsrotaplus.sla_targets (assignment_group_id, severity)
WHERE
	is_active;
COMMENT ON INDEX opsrotaplus.idx_sla_targets_group_severity
	IS 'One active target per group and severity.';

-- ====================================================================================================
-- Index	:idx_sla_targets_assignment_group
-- Purpose	:Supports the foreign key to assignment_groups.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_sla_targets_assignment_group ON opsrotaplus.sla_targets (assignment_group_id);
COMMENT ON INDEX opsrotaplus.idx_sla_targets_assignment_group
	IS 'Supports the foreign key to assignment_groups.';

-- ====================================================================================================
-- Trigger	:tr_sla_targets_audit_columns
-- Purpose	:Updates the audit columns before a row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_sla_targets_audit_columns
	BEFORE UPDATE ON opsrotaplus.sla_targets
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_sla_targets_audit_columns ON opsrotaplus.sla_targets
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Function	:opsrotaplus.fn_on_call_candidates
-- Purpose	:The active users on shift in a group at a time, at the highest priority on shift then.
-- Returns	:One row per user, ordered by user id.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION opsrotaplus.fn_on_call_candidates(
	p_assignment_group_id	UUID,
	p_at					TIMESTAMPTZ
)
RETURNS TABLE (user_id UUID)
LANGUAGE sql
STABLE
AS $BODY$
	WITH on_shift AS (
		SELECT r.user_id, r.priority
		FROM opsrotaplus.shift_roster AS r
		JOIN core.users AS u ON u.id = r.user_id AND u.is_active
		WHERE r.assignment_group_id = p_assignment_group_id
			AND r.start_time <= p_at
			AND r.end_time > p_at
	)
	SELECT DISTINCT s.user_id
	FROM on_shift AS s
	WHERE s.priority = (SELECT max(o.priority) FROM on_shift AS o)
	ORDER BY s.user_id;
$BODY$;
COMMENT ON FUNCTION opsrotaplus.fn_on_call_candidates(UUID, TIMESTAMPTZ)
	IS 'Active users on shift at the highest priority tier of a group, ordered by user id.';

-- ====================================================================================================
-- Function	:opsrotaplus.fn_take_on_call_turn
-- Purpose	:The next candidate of a group in turn. One UPDATE moves assignment_groups.last_rr_index, so
--			 concurrent callers queue on the group row and get different people.
-- Returns	:The user id, or NULL when nobody qualifies; then the turn does not move.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION opsrotaplus.fn_take_on_call_turn(
	p_assignment_group_id	UUID,
	p_at					TIMESTAMPTZ,
	p_excluded_user_ids		UUID[]		DEFAULT NULL
)
RETURNS UUID
LANGUAGE sql
VOLATILE
AS $BODY$
	UPDATE opsrotaplus.assignment_groups AS g
	SET last_rr_index = CASE WHEN g.last_rr_index BETWEEN 0 AND 2147483646 THEN g.last_rr_index + 1 ELSE 1 END
	FROM (
		SELECT array_agg(c.user_id ORDER BY c.user_id) AS user_ids
		FROM opsrotaplus.fn_on_call_candidates(p_assignment_group_id, p_at) AS c
		WHERE c.user_id <> ALL (COALESCE(p_excluded_user_ids, '{}'::UUID[]))
	) AS candidates
	WHERE g.id = p_assignment_group_id
		AND candidates.user_ids IS NOT NULL
	RETURNING candidates.user_ids[1 + (g.last_rr_index % cardinality(candidates.user_ids))];
$BODY$;
COMMENT ON FUNCTION opsrotaplus.fn_take_on_call_turn(UUID, TIMESTAMPTZ, UUID[])
	IS 'Takes the next on-call candidate of a group in round robin order.';

-- ====================================================================================================
-- Procedure	:opsrotaplus.sp_assign_alert
-- Purpose		:Assigns the person on call of a group to an unresolved alert. An assignee who is still a
--				 candidate is kept, so a retry gets the same person. The run number is checked under the row
--				 lock, so a superseded run cannot set the assignee of the run that replaced it.
-- Returns		:p_user_id, NULL when the alert is unknown or resolved or holds another run number or nobody
--				 is on shift.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE opsrotaplus.sp_assign_alert(
	p_alert_id				UUID,
	p_assignment_group_id	UUID,
	p_run_number			INTEGER,
	INOUT p_user_id			UUID DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = opsrotaplus, pg_temp
AS $BODY$
DECLARE
	v_status		TEXT;
	v_run_number	INTEGER;
	v_assignee		UUID;
BEGIN
	p_user_id := NULL;

	SELECT a.status, a.run_number, a.assignee_user_id
	INTO v_status, v_run_number, v_assignee
	FROM opsrotaplus.alerts AS a
	WHERE a.id = p_alert_id
	FOR UPDATE;

	IF NOT FOUND OR v_status = 'resolved' OR v_run_number IS DISTINCT FROM p_run_number THEN
		RETURN;
	END IF;

	IF EXISTS (
		SELECT 1
		FROM opsrotaplus.fn_on_call_candidates(p_assignment_group_id, CURRENT_TIMESTAMP) AS c
		WHERE c.user_id = v_assignee
	) THEN
		p_user_id := v_assignee;
		RETURN;
	END IF;

	p_user_id := opsrotaplus.fn_take_on_call_turn(p_assignment_group_id, CURRENT_TIMESTAMP);

	IF p_user_id IS NOT NULL THEN
		UPDATE opsrotaplus.alerts AS a
		SET assignee_user_id = p_user_id
		WHERE a.id = p_alert_id;
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE opsrotaplus.sp_assign_alert(UUID, UUID, INTEGER, UUID)
	IS 'Keeps or assigns the person on call of a group for an unresolved alert.';

-- ====================================================================================================
-- Ownership and privileges
-- Purpose	:The new routines belong to goldbull_owner, and PUBLIC may not execute the definer ones.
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
			JOIN
			pg_catalog.pg_namespace n ON n.oid = p.pronamespace
		WHERE
			n.nspname = 'opsrotaplus'
	LOOP
		EXECUTE format('ALTER ROUTINE %s OWNER TO goldbull_owner', v_routine.signature);

		IF v_routine.is_definer THEN
			EXECUTE format('REVOKE EXECUTE ON ROUTINE %s FROM PUBLIC', v_routine.signature);
		END IF;
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- History
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('opsrotaplus', 2, '00002-alerts.pgsql')
ON CONFLICT DO NOTHING;
