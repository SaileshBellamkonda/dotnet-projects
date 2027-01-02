-- ====================================================================================================
-- OpsRotaPlus Schema - Overrides and Calendar Feeds
-- Purpose:        Time ranges in which another person takes over the on-call duty, which the on-call candidates of
--                 assignment and escalation then follow, and calendar feeds kept by the hash of their token.
-- Version:        3.x
-- Dependencies:   opsrotaplus/00003-acknowledge.pgsql and core version 1 or later (database/postgresql/core).
--                 Run it as a superuser, or as a role that is already a member of goldbull_owner.
-- Last Updated:   2026-12-31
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
		RAISE EXCEPTION 'Script opsrotaplus/00004-console.pgsql is out of order: the opsrotaplus schema records no version. Run opsrotaplus/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF opsrotaplus.get_version() NOT IN (3, 4) THEN
		RAISE EXCEPTION 'Script opsrotaplus/00004-console.pgsql is out of order: the opsrotaplus schema is at version %.', opsrotaplus.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:opsrotaplus.overrides
-- Purpose	:A time range in which user_id takes over in a group, from replaced_user_id or, when that is
--			 NULL, from everybody. A row is cancelled, never deleted.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.overrides (
	id						UUID			NOT NULL DEFAULT uuid_generate_v4(),
	assignment_group_id		UUID			NOT NULL,
	replaced_user_id		UUID			NULL,															-- Logical reference to core.users.id (NO FK - cross-schema)
	user_id					UUID			NOT NULL,															-- Logical reference to core.users.id (NO FK - cross-schema)
	start_time				TIMESTAMPTZ		NOT NULL,
	end_time				TIMESTAMPTZ		NOT NULL,
	reason					TEXT			NULL,
	notified_at				TIMESTAMPTZ		NULL,
	cancelled_at			TIMESTAMPTZ		NULL,
	cancelled_by			TEXT			NULL,
	created_at				TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by				TEXT			NOT NULL DEFAULT core.get_actor(),
	updated_at				TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by				TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_overrides						PRIMARY KEY (id),
	CONSTRAINT fk_overrides_group				FOREIGN KEY (assignment_group_id) REFERENCES opsrotaplus.assignment_groups (id),
	CONSTRAINT chk_overrides_user_id			CHECK (user_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_overrides_replaced_user_id	CHECK (replaced_user_id <> '00000000-0000-0000-0000-000000000000'::UUID AND replaced_user_id <> user_id),
	CONSTRAINT chk_overrides_time				CHECK (end_time > start_time),
	CONSTRAINT chk_overrides_reason_length		CHECK (char_length(reason) <= 1000),
	CONSTRAINT chk_overrides_cancelled			CHECK ((cancelled_at IS NULL) = (cancelled_by IS NULL)),
	CONSTRAINT chk_overrides_cancelled_by_length	CHECK (char_length(cancelled_by) <= 255),
	CONSTRAINT chk_overrides_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_overrides_updated_by_length	CHECK (char_length(updated_by) <= 255),

	-- A NULL never conflicts, so the whole group is compared as the zero UUID, which no user has.
	CONSTRAINT ex_overrides_no_overlap			EXCLUDE USING GIST (
		assignment_group_id WITH =,
		(COALESCE(replaced_user_id, '00000000-0000-0000-0000-000000000000'::UUID)) WITH =,
		tstzrange(start_time, end_time) WITH &&
	) WHERE (cancelled_at IS NULL)
);
ALTER TABLE opsrotaplus.overrides OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.overrides
	IS 'Time ranges in which another person takes over the on-call duty of a group.';
COMMENT ON COLUMN opsrotaplus.overrides.replaced_user_id
	IS 'Who is replaced, a core.users.id; NULL for the whole group.';
COMMENT ON COLUMN opsrotaplus.overrides.user_id
	IS 'Who takes over, a core.users.id without a foreign key.';
COMMENT ON COLUMN opsrotaplus.overrides.end_time
	IS 'First instant after the range; start_time is part of it.';
COMMENT ON COLUMN opsrotaplus.overrides.notified_at
	IS 'When a notice to the new person was first confirmed, NULL while none is.';
COMMENT ON COLUMN opsrotaplus.overrides.cancelled_at
	IS 'When the override was cancelled, NULL while it is in force.';

-- ====================================================================================================
-- Index	:idx_overrides_group
-- Purpose	:Supports the foreign key and lists the overrides of a group by time.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_overrides_group ON opsrotaplus.overrides (assignment_group_id, start_time);
COMMENT ON INDEX opsrotaplus.idx_overrides_group
	IS 'The overrides of a group by the time they start.';

-- ====================================================================================================
-- Trigger	:tr_overrides_audit_columns
-- Purpose	:Updates the audit columns before a row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_overrides_audit_columns
	BEFORE UPDATE ON opsrotaplus.overrides
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_overrides_audit_columns ON opsrotaplus.overrides
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:opsrotaplus.calendar_feeds
-- Purpose	:One row per calendar address handed out: the SHA-256 of its token, never the token.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.calendar_feeds (
	id				UUID			NOT NULL DEFAULT uuid_generate_v4(),
	token_hash		BYTEA			NOT NULL,
	subject_kind	TEXT			NOT NULL,
	subject_id		UUID			NOT NULL,
	revoked_at		TIMESTAMPTZ		NULL,
	created_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT			NOT NULL DEFAULT core.get_actor(),
	updated_at		TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by		TEXT			NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_calendar_feeds					PRIMARY KEY (id),
	CONSTRAINT uq_calendar_feeds_token_hash			UNIQUE (token_hash),
	CONSTRAINT chk_calendar_feeds_token_hash		CHECK (octet_length(token_hash) = 32),
	CONSTRAINT chk_calendar_feeds_subject_kind		CHECK (subject_kind IN ('user', 'group')),
	CONSTRAINT chk_calendar_feeds_subject_id		CHECK (subject_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_calendar_feeds_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_calendar_feeds_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.calendar_feeds OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.calendar_feeds
	IS 'Calendar feeds, kept by the hash of the token in their address.';
COMMENT ON COLUMN opsrotaplus.calendar_feeds.token_hash
	IS 'SHA-256 of the token; the token itself is stored nowhere.';
COMMENT ON COLUMN opsrotaplus.calendar_feeds.subject_id
	IS 'A core.users.id for subject_kind user, an assignment_groups.id for group; no foreign key.';
COMMENT ON COLUMN opsrotaplus.calendar_feeds.revoked_at
	IS 'When the feed was revoked, NULL while it answers.';

-- ====================================================================================================
-- Index	:idx_calendar_feeds_created_by
-- Purpose	:Lists the feeds of one creator.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_calendar_feeds_created_by ON opsrotaplus.calendar_feeds (created_by);
COMMENT ON INDEX opsrotaplus.idx_calendar_feeds_created_by
	IS 'The feeds of one creator.';

-- ====================================================================================================
-- Trigger	:tr_calendar_feeds_audit_columns
-- Purpose	:Updates the audit columns before a row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_calendar_feeds_audit_columns
	BEFORE UPDATE ON opsrotaplus.calendar_feeds
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_calendar_feeds_audit_columns ON opsrotaplus.calendar_feeds
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Function	:opsrotaplus.fn_on_call_candidates
-- Purpose	:Who is on call in a group at a time. A whole group override in force gives its user alone.
--			 Otherwise the active users on shift at the highest priority on shift then, each replaced by
--			 the user of an override of theirs. An override of an inactive user is ignored.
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
	WITH in_force AS (
		SELECT o.replaced_user_id, o.user_id
		FROM opsrotaplus.overrides AS o
		JOIN core.users AS u ON u.id = o.user_id AND u.is_active
		WHERE o.assignment_group_id = p_assignment_group_id
			AND o.cancelled_at IS NULL
			AND o.start_time <= p_at
			AND o.end_time > p_at
	),
	whole_group AS (
		SELECT f.user_id
		FROM in_force AS f
		WHERE f.replaced_user_id IS NULL
	),
	on_shift AS (
		SELECT r.user_id, r.priority
		FROM opsrotaplus.shift_roster AS r
		JOIN core.users AS u ON u.id = r.user_id AND u.is_active
		WHERE r.assignment_group_id = p_assignment_group_id
			AND r.start_time <= p_at
			AND r.end_time > p_at
	)
	SELECT w.user_id
	FROM whole_group AS w
	UNION
	SELECT COALESCE(f.user_id, s.user_id)
	FROM on_shift AS s
	LEFT JOIN in_force AS f ON f.replaced_user_id = s.user_id
	WHERE s.priority = (SELECT max(o.priority) FROM on_shift AS o)
		AND NOT EXISTS (SELECT 1 FROM whole_group)
	ORDER BY 1;
$BODY$;
COMMENT ON FUNCTION opsrotaplus.fn_on_call_candidates(UUID, TIMESTAMPTZ)
	IS 'Who is on call in a group at a time, with overrides applied, ordered by user id.';

-- ====================================================================================================
-- History
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('opsrotaplus', 4, '00004-console.pgsql')
ON CONFLICT DO NOTHING;
