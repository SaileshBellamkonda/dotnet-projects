-- ====================================================================================================
-- OpsRotaPlus Schema - On-Call Rotation, Escalation and Automation System
-- Purpose:        Assignment groups, shift rosters, escalation matrices and automation rules for on-call rotation and
--                 incident management.
-- Version:        3.0.0
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later (schema core, role
--                 goldbull_owner, core.get_actor(), core.update_audit_columns(), core.get_version(),
--                 core.schema_versions, core.users, core.groups). It creates the
--                 uuid-ossp (uuid_generate_v4() keys) and btree_gist (shift overlap exclusion) extensions.
--                 Run it as a superuser, or as a role that is already a member of goldbull_owner and may create schemas
--                 in the database and extensions.
-- Last Updated:   2026-12-17
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
-- Verify required dependencies exist before creating tables
DO $BODY$
BEGIN
	IF current_setting('server_version_num')::INTEGER < 160000 THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires PostgreSQL 16 or later.'
			USING ERRCODE = 'feature_not_supported';
	END IF;

	IF to_regnamespace('core') IS NULL
		OR to_regrole('goldbull_owner') IS NULL THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires the core schema and its owner role. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF to_regprocedure('core.get_actor()') IS NULL
		OR to_regprocedure('core.update_audit_columns()') IS NULL THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires core.get_actor() and core.update_audit_columns(). Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF to_regclass('core.users') IS NULL
		OR to_regclass('core.groups') IS NULL THEN
		RAISE EXCEPTION 'The opsrotaplus schema requires the tables core.users and core.groups. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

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
-- A newer schema is refused, because this script would replace its routines with older ones
DO $BODY$
BEGIN
	IF to_regprocedure('opsrotaplus.get_version()') IS NOT NULL THEN
		IF opsrotaplus.get_version() NOT IN (0, 1) THEN
			RAISE EXCEPTION 'Script opsrotaplus/00001-baseline.pgsql is out of order: the opsrotaplus schema is at version %.', opsrotaplus.get_version()
				USING ERRCODE = 'SV001';
		END IF;
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Schema	:opsrotaplus
-- Purpose	:Namespace for the OpsRotaPlus domain-specific objects for on-call rotation, escalation, and automation
-- ====================================================================================================
CREATE SCHEMA IF NOT EXISTS opsrotaplus AUTHORIZATION goldbull_owner;
-- IF NOT EXISTS leaves the owner of an existing schema as it is.
ALTER SCHEMA opsrotaplus OWNER TO goldbull_owner;
COMMENT ON SCHEMA opsrotaplus
	IS 'OpsRotaPlus: assignment groups, shift rosters, escalation matrices and automation rules.';

-- ====================================================================================================
-- Function	:opsrotaplus.get_version
-- Purpose	:The version of the opsrotaplus schema: the highest script number recorded for it in core.schema_versions.
-- Usage	:Checked by the order guard of each opsrotaplus script and by a client that needs a version. SECURITY DEFINER,
-- 			 so that a caller needs no right on core.
-- Returns	:The version (INTEGER), 0 when no script is recorded.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION opsrotaplus.get_version()
RETURNS INTEGER
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = opsrotaplus, pg_temp
AS $BODY$
	SELECT COALESCE(max(sv.version), 0) FROM core.schema_versions AS sv WHERE sv.schema_name = 'opsrotaplus';
$BODY$;

COMMENT ON FUNCTION opsrotaplus.get_version()
	IS 'The highest opsrotaplus script number recorded in core.schema_versions, 0 when none is.';

-- ====================================================================================================
-- Extension	:uuid-ossp
-- Purpose		:Provides functions to generate UUIDs, used for primary keys.
-- ====================================================================================================
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- ====================================================================================================
-- Extension	:btree_gist
-- Purpose		:Provides GiST index operator classes for B-tree equivalent behavior, used by exclusion constraints.
-- ====================================================================================================
CREATE EXTENSION IF NOT EXISTS "btree_gist";

-- ====================================================================================================
-- Table	:opsrotaplus.assignment_groups
-- Purpose	:Defines assignment groups for shift rosters, escalations, and automation rules.
--          Represents teams, on-call groups, or escalation targets in the rotation system.
-- Columns:
-- 		id				- Primary key (UUID, auto-generated)
-- 		group_id		- External system group identifier (TEXT, at most 63 characters, unique)
-- 		group_name		- Human-readable group name (TEXT, at most 127 characters, unique)
-- 		description		- Group purpose and notes (TEXT, optional)
-- 		metadata		- Group attributes and custom data (JSONB)
-- 		is_active		- Active status flag supporting soft deletes (BOOLEAN, default TRUE)
-- 		last_rr_index	- Round-robin index for shift rotation (INTEGER, internal counter)
-- 		created_at		- Creation timestamp (TIMESTAMPTZ, UTC)
-- 		created_by		- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at		- Last update timestamp (TIMESTAMPTZ, UTC)
-- 		updated_by		- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_assignment_groups	:Primary key on id
-- 		chk_assignment_groups_group_id			:group_id is not empty
-- 		chk_assignment_groups_group_name		:group_name is not empty
-- 		chk_assignment_groups_group_id_length	:Limits group_id to 63 characters
-- 		chk_assignment_groups_group_name_length	:Limits group_name to 127 characters
-- 		chk_assignment_groups_created_by_length	:Limits created_by to 255 characters
-- 		chk_assignment_groups_updated_by_length	:Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.assignment_groups (
	id					UUID			NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	group_id			TEXT			NOT NULL,												-- External group identifier
	group_name			TEXT			NOT NULL,												-- Human-readable name
	description			TEXT			NULL,													-- Optional description
	metadata			JSONB			NOT NULL DEFAULT '{}',									-- Arbitrary metadata
	is_active			BOOLEAN			NOT NULL DEFAULT TRUE,									-- Active status
	last_rr_index		INTEGER			NOT NULL DEFAULT 0,										-- Last round robin index
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Creation timestamp
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),						-- Created by (audit actor)
	updated_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Last update timestamp
	updated_by			TEXT			NOT NULL DEFAULT core.get_actor(),						-- Last updated by (audit actor)

	CONSTRAINT pk_assignment_groups	PRIMARY KEY (id),

	CONSTRAINT chk_assignment_groups_group_id			CHECK (char_length(group_id) > 0),
	CONSTRAINT chk_assignment_groups_group_name			CHECK (char_length(group_name) > 0),
	CONSTRAINT chk_assignment_groups_group_id_length	CHECK (char_length(group_id) <= 63),
	CONSTRAINT chk_assignment_groups_group_name_length	CHECK (char_length(group_name) <= 127),
	CONSTRAINT chk_assignment_groups_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_assignment_groups_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.assignment_groups OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.assignment_groups
	IS 'Stores assignment group definitions for shift rosters, escalations, and automation rules.';

COMMENT ON COLUMN opsrotaplus.assignment_groups.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.group_id
	IS 'Unique group identifier (external system, TEXT, at most 63 characters)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.group_name
	IS 'Human-readable group name (TEXT, at most 127 characters)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.description
	IS 'Optional group description (TEXT)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.metadata
	IS 'Arbitrary group metadata (JSONB, default ''{}'')';
COMMENT ON COLUMN opsrotaplus.assignment_groups.is_active
	IS 'Active status flag (BOOLEAN, default TRUE)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.last_rr_index
	IS 'Last round robin index (INTEGER, default 0)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.created_at
	IS 'Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN opsrotaplus.assignment_groups.updated_at
	IS 'Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.assignment_groups.updated_by
	IS 'Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';

COMMENT ON CONSTRAINT pk_assignment_groups
	ON opsrotaplus.assignment_groups
	IS 'Primary key on id';
COMMENT ON CONSTRAINT chk_assignment_groups_group_id
	ON opsrotaplus.assignment_groups
	IS 'group_id is not empty';
COMMENT ON CONSTRAINT chk_assignment_groups_group_name
	ON opsrotaplus.assignment_groups
	IS 'group_name is not empty';
COMMENT ON CONSTRAINT chk_assignment_groups_group_id_length
	ON opsrotaplus.assignment_groups
	IS 'Limits group_id to 63 characters';
COMMENT ON CONSTRAINT chk_assignment_groups_group_name_length
	ON opsrotaplus.assignment_groups
	IS 'Limits group_name to 127 characters';
COMMENT ON CONSTRAINT chk_assignment_groups_created_by_length
	ON opsrotaplus.assignment_groups
	IS 'Limits created_by to 255 characters';
COMMENT ON CONSTRAINT chk_assignment_groups_updated_by_length
	ON opsrotaplus.assignment_groups
	IS 'Limits updated_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_assignment_groups_group_id
-- Purpose	:Enforces uniqueness of group_id.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_assignment_groups_group_id ON opsrotaplus.assignment_groups (group_id);
COMMENT ON INDEX opsrotaplus.idx_assignment_groups_group_id
	IS 'Enforces uniqueness of group_id.';

-- ====================================================================================================
-- Index	:idx_assignment_groups_name
-- Purpose	:Enforces uniqueness of group_name.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_assignment_groups_name ON opsrotaplus.assignment_groups (group_name);
COMMENT ON INDEX opsrotaplus.idx_assignment_groups_name
	IS 'Enforces uniqueness of group_name.';

-- ====================================================================================================
-- Index	:idx_assignment_groups_metadata
-- Purpose	:Enables fast search/filtering on assignment group metadata (JSONB).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_assignment_groups_metadata ON opsrotaplus.assignment_groups USING GIN (metadata);
COMMENT ON INDEX opsrotaplus.idx_assignment_groups_metadata
	IS 'Enables fast search/filtering on assignment group metadata (JSONB).';

-- ====================================================================================================
-- Trigger	:tr_assignment_groups_audit_columns
-- Purpose	:Automatically update audit columns before row update.
-- Usage		:BEFORE UPDATE trigger on opsrotaplus.assignment_groups table, calls core.update_audit_columns().
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_assignment_groups_audit_columns
	BEFORE UPDATE ON opsrotaplus.assignment_groups
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_assignment_groups_audit_columns
	ON opsrotaplus.assignment_groups
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:opsrotaplus.shift_roster
-- Purpose	:Defines user shift assignments and on-call schedules within assignment groups.
--          Prevents overlapping shifts for the same user via exclusion constraint.
-- Columns:
-- 		id					- Primary key (UUID, auto-generated)
-- 		assignment_group_id	- Reference to assignment group (UUID, FK)
-- 		user_id				- Logical reference to core.users.id (UUID, NO FK - cross-schema)
-- 		priority			- Selection priority in round-robin rotation (INTEGER, higher = preferred)
-- 		start_time			- Shift start timestamp (TIMESTAMPTZ)
-- 		end_time			- Shift end timestamp (TIMESTAMPTZ, must be after start_time)
-- 		is_virtual			- Virtual shift indicator for on-call/remote (BOOLEAN, default FALSE)
-- 		metadata			- Shift attributes and custom data (JSONB)
-- 		created_at			- Creation timestamp (TIMESTAMPTZ, UTC)
-- 		created_by			- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at			- Last update timestamp (TIMESTAMPTZ, UTC)
-- 		updated_by			- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_shift_roster			:Primary key on id
-- 		fk_shift_roster_group		:Foreign key to opsrotaplus.assignment_groups(id)
-- 		chk_shift_roster_user_id	:Ensures user_id is not the zero UUID
-- 		chk_shift_roster_time		:end_time must be after start_time
-- 		ex_shift_roster_no_overlap	:Exclusion constraint preventing overlapping shifts
-- 		chk_shift_roster_created_by_length	:Limits created_by to 255 characters
-- 		chk_shift_roster_updated_by_length	:Limits updated_by to 255 characters
-- Design notes:
--		- user_id references core.users(id) logically (NO FK for cross-schema compatibility)
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.shift_roster (
	id					UUID			NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	assignment_group_id	UUID			NOT NULL,												-- Assignment group reference
	user_id				UUID			NOT NULL,												-- Logical reference to core.users.id (NO FK - cross-schema)
	priority			INTEGER			NOT NULL DEFAULT 0,										-- Assignment priority
	start_time			TIMESTAMPTZ		NOT NULL,												-- Shift start_time
	end_time			TIMESTAMPTZ		NOT NULL,												-- Shift end_time
	is_virtual			BOOLEAN			NOT NULL DEFAULT FALSE,									-- Virtual shift flag (e.g. on-call, remote)
	metadata			JSONB			NOT NULL DEFAULT '{}',									-- Arbitrary metadata
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Creation timestamp
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),						-- Created by (audit actor)
	updated_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Last update timestamp
	updated_by			TEXT			NOT NULL DEFAULT core.get_actor(),						-- Last updated by (audit actor)

	CONSTRAINT pk_shift_roster	PRIMARY KEY (id),

	CONSTRAINT fk_shift_roster_group	FOREIGN KEY (assignment_group_id) REFERENCES opsrotaplus.assignment_groups (id),

	CONSTRAINT chk_shift_roster_user_id	CHECK (user_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_shift_roster_time	CHECK (end_time > start_time),

	CONSTRAINT ex_shift_roster_no_overlap	EXCLUDE USING GIST (
		assignment_group_id WITH =,
		user_id WITH =,
		tstzrange(start_time, end_time) WITH &&
	),

	CONSTRAINT chk_shift_roster_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_shift_roster_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.shift_roster OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.shift_roster
	IS 'Defines user shift assignments within assignment groups.';

COMMENT ON COLUMN opsrotaplus.shift_roster.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN opsrotaplus.shift_roster.assignment_group_id
	IS 'Assignment group reference (UUID, FK to opsrotaplus.assignment_groups)';
COMMENT ON COLUMN opsrotaplus.shift_roster.user_id
	IS 'Logical reference to core.users.id (NO FK for cross-schema compatibility)';
COMMENT ON COLUMN opsrotaplus.shift_roster.priority
	IS 'Assignment priority (INTEGER, higher = more preferred, default 0)';
COMMENT ON COLUMN opsrotaplus.shift_roster.start_time
	IS 'Shift start_time (TIMESTAMPTZ, required)';
COMMENT ON COLUMN opsrotaplus.shift_roster.end_time
	IS 'Shift end_time (TIMESTAMPTZ, required, must be after start_time)';
COMMENT ON COLUMN opsrotaplus.shift_roster.is_virtual
	IS 'Virtual shift flag (BOOLEAN, default FALSE, e.g. on-call, remote)';
COMMENT ON COLUMN opsrotaplus.shift_roster.metadata
	IS 'Arbitrary metadata (JSONB, default ''{}'')';
COMMENT ON COLUMN opsrotaplus.shift_roster.created_at
	IS 'Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.shift_roster.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN opsrotaplus.shift_roster.updated_at
	IS 'Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.shift_roster.updated_by
	IS 'Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';

COMMENT ON CONSTRAINT pk_shift_roster
	ON opsrotaplus.shift_roster
	IS 'Primary key on id';
COMMENT ON CONSTRAINT fk_shift_roster_group
	ON opsrotaplus.shift_roster
	IS 'Foreign key to opsrotaplus.assignment_groups(id)';
COMMENT ON CONSTRAINT chk_shift_roster_user_id
	ON opsrotaplus.shift_roster
	IS 'Ensures user_id is not the zero UUID, preventing references to non-existent users.';
COMMENT ON CONSTRAINT chk_shift_roster_time
	ON opsrotaplus.shift_roster
	IS 'end_time must be after start_time';
COMMENT ON CONSTRAINT ex_shift_roster_no_overlap
	ON opsrotaplus.shift_roster
	IS 'Exclusion constraint to prevent overlapping shifts for the same user in the same group.';
COMMENT ON CONSTRAINT chk_shift_roster_created_by_length
	ON opsrotaplus.shift_roster
	IS 'Limits created_by to 255 characters';
COMMENT ON CONSTRAINT chk_shift_roster_updated_by_length
	ON opsrotaplus.shift_roster
	IS 'Limits updated_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_shift_roster_user
-- Purpose	:Index for user_id to optimize lookups by user.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_shift_roster_user ON opsrotaplus.shift_roster (user_id);
COMMENT ON INDEX opsrotaplus.idx_shift_roster_user
	IS 'Index for user_id.';

-- ====================================================================================================
-- Index	:idx_shift_roster_times
-- Purpose	:Index for shift start_time and end_time to optimize time range queries.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_shift_roster_times ON opsrotaplus.shift_roster (start_time, end_time);
COMMENT ON INDEX opsrotaplus.idx_shift_roster_times
	IS 'Index for shift start_time and end_time.';

-- ====================================================================================================
-- Index	:idx_shift_roster_group_priority_time
-- Purpose	:Index to optimize lookups by group, priority, and time range, includes user_id.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_shift_roster_group_priority_time ON opsrotaplus.shift_roster (assignment_group_id, priority DESC, start_time, end_time) INCLUDE (user_id);
COMMENT ON INDEX opsrotaplus.idx_shift_roster_group_priority_time
	IS 'Index for assignment_group_id, priority, start_time, end_time, includes user_id.';

-- ====================================================================================================
-- Index	:idx_shift_roster_metadata
-- Purpose	:GIN index for metadata.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_shift_roster_metadata ON opsrotaplus.shift_roster USING GIN (metadata);
COMMENT ON INDEX opsrotaplus.idx_shift_roster_metadata
	IS 'GIN index for metadata.';

-- ====================================================================================================
-- Trigger	:tr_shift_roster_audit_columns
-- Purpose	:Automatically update audit columns before row update.
-- Usage		:BEFORE UPDATE trigger on opsrotaplus.shift_roster table, calls core.update_audit_columns().
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_shift_roster_audit_columns
	BEFORE UPDATE ON opsrotaplus.shift_roster
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_shift_roster_audit_columns
	ON opsrotaplus.shift_roster
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:opsrotaplus.escalation_matrix
-- Purpose	:Defines escalation rules for assignment groups.
-- Columns:
-- 		id					- Primary key (UUID, auto-generated)
-- 		assignment_group_id	- Assignment group reference (UUID, FK to opsrotaplus.assignment_groups)
-- 		level				- Escalation level (INTEGER, default 1)
-- 		delay_seconds		- Delay before escalation (INTEGER, seconds, default 30)
-- 		action				- Escalation action (TEXT: 'notify' or 'reassign', default 'notify')
-- 		target_user_id		- Logical reference to core.users.id for notification (UUID, NO FK - cross-schema, nullable)
-- 		target_group_id		- Target group for reassignment (UUID, FK to opsrotaplus.assignment_groups or core.groups, nullable)
-- 		notification_type	- Notification channel (TEXT, nullable): 'email', 'sms', 'phone_call', 'push_notification',
-- 							  'webhook', 'slack' or 'microsoft_teams'
-- 		conditions			- Escalation conditions (JSONB, default '{"true": []}')
-- 		is_active			- Active status flag (BOOLEAN, default TRUE)
-- 		created_at			- Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by			- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at			- Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by			- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_escalation_matrix					:Primary key on id
-- 		fk_escalation_matrix_assignment_group	:Foreign key to assignment_groups(id)
-- 		chk_escalation_matrix_target_user_id	:Ensures target_user_id is not the zero UUID (NULL still allowed)
-- 		chk_escalation_matrix_level				:level must be positive
-- 		chk_escalation_delay_seconds			:delay_seconds must be positive
-- 		chk_escalation_target					:Either target_user_id or target_group_id, not both
-- 		chk_escalation_action					:action='reassign' requires target_group_id
-- 		chk_escalation_notification_type		:action='notify' requires notification_type
-- 		chk_escalation_matrix_action_values		:action is notify or reassign
-- 		chk_escalation_matrix_notification_type_values	:notification_type is NULL or a known channel
-- 		chk_escalation_matrix_created_by_length	:Limits created_by to 255 characters
-- 		chk_escalation_matrix_updated_by_length	:Limits updated_by to 255 characters
-- Design notes:
--		- target_user_id references core.users(id) logically (NO FK for cross-schema compatibility)
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.escalation_matrix (
	id						UUID							NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	assignment_group_id		UUID							NOT NULL,												-- Assignment group reference
	level					INTEGER							NOT NULL DEFAULT 1,										-- Escalation level
	delay_seconds			INTEGER							NOT NULL DEFAULT 30,									-- Delay before escalation
	action					TEXT							NOT NULL DEFAULT 'notify',								-- Escalation action
	target_user_id			UUID							NULL,													-- Logical reference to core.users.id (NO FK - cross-schema)
	target_group_id			UUID							NULL,													-- Target group for reassignment
	notification_type		TEXT							NULL,													-- Notification channel
	conditions				JSONB							NOT NULL DEFAULT '{"true": []}',						-- Escalation conditions
	is_active				BOOLEAN							NOT NULL DEFAULT TRUE,									-- Active status
	created_at				TIMESTAMPTZ						NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Creation timestamp
	created_by				TEXT							NOT NULL DEFAULT core.get_actor(),						-- Created by (audit actor)
	updated_at				TIMESTAMPTZ						NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Last update timestamp
	updated_by				TEXT							NOT NULL DEFAULT core.get_actor(),						-- Last updated by (audit actor)

	CONSTRAINT pk_escalation_matrix	PRIMARY KEY (id),

	CONSTRAINT fk_escalation_matrix_assignment_group	FOREIGN KEY (assignment_group_id) REFERENCES opsrotaplus.assignment_groups (id),

	CONSTRAINT chk_escalation_matrix_target_user_id	CHECK (target_user_id <> '00000000-0000-0000-0000-000000000000'::UUID),
	CONSTRAINT chk_escalation_matrix_level		CHECK (level > 0),
	CONSTRAINT chk_escalation_delay_seconds		CHECK (delay_seconds > 0),
	CONSTRAINT chk_escalation_target			CHECK (
		(target_user_id IS NOT NULL AND target_group_id IS NULL)
		OR
		(target_user_id IS NULL AND target_group_id IS NOT NULL)
	),
	CONSTRAINT chk_escalation_action			CHECK (
		(action <> 'reassign')
		OR
		(action = 'reassign' AND target_group_id IS NOT NULL)
	),
	CONSTRAINT chk_escalation_notification_type	CHECK (
		(action <> 'notify')
		OR
		(action = 'notify' AND notification_type IS NOT NULL)
	),

	CONSTRAINT chk_escalation_matrix_action_values	CHECK (action IN ('notify', 'reassign')),
	CONSTRAINT chk_escalation_matrix_notification_type_values	CHECK (
		notification_type IS NULL
		OR
		notification_type IN ('email', 'sms', 'phone_call', 'push_notification', 'webhook', 'slack', 'microsoft_teams')
	),
	CONSTRAINT chk_escalation_matrix_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_escalation_matrix_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.escalation_matrix OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.escalation_matrix
	IS 'Defines escalation rules for assignment groups.';

COMMENT ON COLUMN opsrotaplus.escalation_matrix.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.assignment_group_id
	IS 'Assignment group reference (UUID, FK to opsrotaplus.assignment_groups)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.level
	IS 'Escalation level (INTEGER, default 1, lower values escalate first)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.delay_seconds
	IS 'Delay in seconds before escalating to this level (INTEGER, default 30, must be > 0)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.action
	IS 'Escalation action to take (TEXT: notify or reassign, default notify)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.target_user_id
	IS 'Logical reference to core.users.id for notification (NO FK for cross-schema compatibility, nullable)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.target_group_id
	IS 'Target group for reassignment or notification (UUID, FK to opsrotaplus.assignment_groups or core.groups depending on action, nullable)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.notification_type
	IS 'Notification channel (TEXT: email, sms, phone_call, push_notification, webhook, slack or microsoft_teams; required when action = notify, nullable)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.conditions
	IS 'Escalation trigger conditions (JSONB, default ''{"true": []}'')';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.is_active
	IS 'Active status flag (BOOLEAN, default TRUE)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.created_at
	IS 'Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.updated_at
	IS 'Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.escalation_matrix.updated_by
	IS 'Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';

COMMENT ON CONSTRAINT pk_escalation_matrix
	ON opsrotaplus.escalation_matrix
	IS 'Primary key on id';
COMMENT ON CONSTRAINT fk_escalation_matrix_assignment_group
	ON opsrotaplus.escalation_matrix
	IS 'Foreign key to assignment_groups(id)';
COMMENT ON CONSTRAINT chk_escalation_matrix_target_user_id
	ON opsrotaplus.escalation_matrix
	IS 'Ensures target_user_id is not the zero UUID when set, preventing references to non-existent users.';
COMMENT ON CONSTRAINT chk_escalation_matrix_level
	ON opsrotaplus.escalation_matrix
	IS 'level must be > 0';
COMMENT ON CONSTRAINT chk_escalation_delay_seconds
	ON opsrotaplus.escalation_matrix
	IS 'delay_seconds must be > 0';
COMMENT ON CONSTRAINT chk_escalation_target
	ON opsrotaplus.escalation_matrix
	IS 'Only one of target_user_id or target_group_id may be set';
COMMENT ON CONSTRAINT chk_escalation_action
	ON opsrotaplus.escalation_matrix
	IS 'If action is reassign, target_group_id must be set';
COMMENT ON CONSTRAINT chk_escalation_notification_type
	ON opsrotaplus.escalation_matrix
	IS 'If action is notify, notification_type must be set';
COMMENT ON CONSTRAINT chk_escalation_matrix_action_values
	ON opsrotaplus.escalation_matrix
	IS 'action is notify or reassign';
COMMENT ON CONSTRAINT chk_escalation_matrix_notification_type_values
	ON opsrotaplus.escalation_matrix
	IS 'notification_type is NULL or a known notification channel';
COMMENT ON CONSTRAINT chk_escalation_matrix_created_by_length
	ON opsrotaplus.escalation_matrix
	IS 'Limits created_by to 255 characters';
COMMENT ON CONSTRAINT chk_escalation_matrix_updated_by_length
	ON opsrotaplus.escalation_matrix
	IS 'Limits updated_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_escalation_matrix_group
-- Purpose	:Index for fast lookups by assignment_group_id, and the index of fk_escalation_matrix_assignment_group (the
-- 			unique level index is partial, so it cannot serve the foreign key).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_escalation_matrix_group ON opsrotaplus.escalation_matrix (assignment_group_id);
COMMENT ON INDEX opsrotaplus.idx_escalation_matrix_group
	IS 'Index for assignment_group_id.';

-- ====================================================================================================
-- Index	:idx_escalation_matrix_level
-- Purpose	:Index for fast lookups by escalation level.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_escalation_matrix_level ON opsrotaplus.escalation_matrix (level);
COMMENT ON INDEX opsrotaplus.idx_escalation_matrix_level
	IS 'Index for escalation level.';

-- ====================================================================================================
-- Index	:idx_escalation_matrix_group_level
-- Purpose	:Enforces uniqueness of (assignment_group_id, level) among the active rows and includes id for fast lookups.
-- 			An inactive row does not reserve its level.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_escalation_matrix_group_level ON opsrotaplus.escalation_matrix (assignment_group_id, level) INCLUDE (id)
WHERE
	is_active;
COMMENT ON INDEX opsrotaplus.idx_escalation_matrix_group_level
	IS 'Unique index for assignment_group_id and level of active rows, includes id.';

-- ====================================================================================================
-- Index	:idx_escalation_matrix_target_user
-- Purpose	:Efficient lookups by target_user_id when not null.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_escalation_matrix_target_user ON opsrotaplus.escalation_matrix (target_user_id)
WHERE
	target_user_id IS NOT NULL;
COMMENT ON INDEX opsrotaplus.idx_escalation_matrix_target_user
	IS 'Index for target_user_id where not null.';

-- ====================================================================================================
-- Index	:idx_escalation_matrix_target_group
-- Purpose	:Efficient lookups by target_group_id when not null.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_escalation_matrix_target_group ON opsrotaplus.escalation_matrix (target_group_id)
WHERE
	target_group_id IS NOT NULL;
COMMENT ON INDEX opsrotaplus.idx_escalation_matrix_target_group
	IS 'Index for target_group_id where not null.';

-- ====================================================================================================
-- Index	:idx_escalation_matrix_notification_type
-- Purpose	:Efficient filtering of escalations by notification type.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_escalation_matrix_notification_type ON opsrotaplus.escalation_matrix (notification_type);
COMMENT ON INDEX opsrotaplus.idx_escalation_matrix_notification_type
	IS 'Index for notification_type.';

-- ====================================================================================================
-- Index	:idx_escalation_matrix_conditions
-- Purpose	:Enables fast search/filtering on conditions (JSONB).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_escalation_matrix_conditions ON opsrotaplus.escalation_matrix USING GIN (conditions);
COMMENT ON INDEX opsrotaplus.idx_escalation_matrix_conditions
	IS 'GIN index for escalation conditions.';

-- ====================================================================================================
-- Function	:check_escalation_target_group_fk
-- Enforces foreign key constraint on target_group_id based on the escalation action.
-- If action is 'reassign', target_group_id must exist in opsrotaplus.assignment_groups.
-- If action is 'notify', target_group_id must exist in core.groups.
-- An update that changes neither action nor target_group_id is not checked, even when it names them in its SET list (as
-- the store's update does), so a row whose target was deleted can still be deactivated.
-- Deliberate exception to the "no foreign key across schemas" rule (docs/dev/sql.md, Cross-Schema References): the target
-- table depends on action, which no single foreign key can express. Limits of the emulation: the check runs only when an
-- escalation matrix row is inserted or its action or target_group_id is updated, so deleting a group (or an assignment
-- group) does not look at the rows that name it, and the lookup takes no row lock, so a concurrent delete can slip past it.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION opsrotaplus.check_escalation_target_group_fk()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = opsrotaplus, core, pg_temp
AS $BODY$
BEGIN
	-- Nothing to check when the update leaves the target as it was. Nested, because OLD exists for an update only.
	IF TG_OP = 'UPDATE' THEN
		IF NEW.action IS NOT DISTINCT FROM OLD.action
			AND NEW.target_group_id IS NOT DISTINCT FROM OLD.target_group_id THEN
			RETURN NEW;
		END IF;
	END IF;

	-- Only check if target_group_id is set
	IF NEW.target_group_id IS NOT NULL THEN
		IF NEW.action = 'reassign' THEN
			-- For 'reassign', target_group_id must exist in opsrotaplus.assignment_groups
			IF NOT EXISTS (SELECT 1 FROM opsrotaplus.assignment_groups WHERE id = NEW.target_group_id) THEN
				RAISE EXCEPTION 'target_group_id % does not exist in opsrotaplus.assignment_groups table', NEW.target_group_id
						USING ERRCODE = 'foreign_key_violation';
			END IF;
		ELSIF NEW.action = 'notify' THEN
			-- For 'notify', target_group_id must exist in core.groups
			IF NOT EXISTS (SELECT 1 FROM core.groups WHERE id = NEW.target_group_id) THEN
				RAISE EXCEPTION 'target_group_id % does not exist in core.groups table', NEW.target_group_id
						USING ERRCODE = 'foreign_key_violation';
			END IF;
		END IF;
	END IF;
	-- Return the modified row to continue with the insert/update
	RETURN NEW;
END;
$BODY$;
COMMENT ON FUNCTION opsrotaplus.check_escalation_target_group_fk()
	IS 'Trigger function to enforce foreign key constraint on target_group_id based on action.';

-- ====================================================================================================
-- Trigger	:tr_escalation_matrix_audit_columns
-- Purpose	:Automatically update audit columns before row update.
-- Usage		:BEFORE UPDATE trigger on opsrotaplus.escalation_matrix table, calls core.update_audit_columns().
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_escalation_matrix_audit_columns
	BEFORE UPDATE ON opsrotaplus.escalation_matrix
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_escalation_matrix_audit_columns
	ON opsrotaplus.escalation_matrix
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Trigger	:tr_escalation_matrix_check_target_group_fk
-- Purpose	:Enforces foreign key constraint on 'target_group_id' based on action.
-- Usage		:BEFORE INSERT OR UPDATE OF action, target_group_id trigger on opsrotaplus.escalation_matrix table, calls
-- 			 check_escalation_target_group_fk(). The function skips an update that leaves both values as they were. A row whose
-- 			 target was deleted can therefore still be switched off.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_escalation_matrix_check_target_group_fk
	BEFORE INSERT OR UPDATE OF action, target_group_id ON opsrotaplus.escalation_matrix
	FOR EACH ROW EXECUTE FUNCTION opsrotaplus.check_escalation_target_group_fk();
COMMENT ON TRIGGER tr_escalation_matrix_check_target_group_fk
	ON opsrotaplus.escalation_matrix
	IS 'Enforces foreign key constraint on target_group_id based on action.';

-- ====================================================================================================
-- Table	:opsrotaplus.automation_rules
-- Purpose	:Defines automation actions and orchestrations for incident response workflows.
--          Supports multiple automation tools (workflows, Ansible playbooks).
-- Columns:
-- 		id          - Primary key (UUID, auto-generated)
-- 		description - Rule description and purpose (TEXT, optional)
-- 		sort_order  - Execution order (INTEGER, ascending execution sequence)
-- 		conditions  - Rule trigger conditions (JSONB)
-- 		tool        - Automation platform (TEXT: 'workflow' or 'ansible')
-- 		tool_config - Tool-specific configuration (JSONB, validated per tool type)
-- 		is_active   - Active status flag (BOOLEAN, default TRUE)
-- 		metadata    - Rule attributes and custom data (JSONB)
-- 		created_at  - Creation timestamp (TIMESTAMPTZ, UTC)
-- 		created_by  - Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at  - Last update timestamp (TIMESTAMPTZ, UTC)
-- 		updated_by  - Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_automation_rules		:Primary key on id
-- 		chk_automation_tool_config	:tool_config is an object with the keys its tool needs
-- 		chk_automation_rules_tool_values		:tool is workflow or ansible
-- 		chk_automation_rules_created_by_length	:Limits created_by to 255 characters
-- 		chk_automation_rules_updated_by_length	:Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS opsrotaplus.automation_rules (
	id					UUID						NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	description			TEXT						NULL,													-- Rule description
	sort_order			INTEGER						NOT NULL DEFAULT 0,										-- Rule order
	conditions			JSONB						NOT NULL DEFAULT '{"true": []}',						-- Rule conditions
	tool				TEXT						NOT NULL,												-- Automation tool
	tool_config			JSONB						NOT NULL DEFAULT '{}',									-- Tool configuration
	is_active			BOOLEAN						NOT NULL DEFAULT TRUE,									-- Active status
	metadata			JSONB						NOT NULL DEFAULT '{}',									-- Arbitrary metadata
	created_at			TIMESTAMPTZ					NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Creation timestamp
	created_by			TEXT						NOT NULL DEFAULT core.get_actor(),						-- Created by (audit actor)
	updated_at			TIMESTAMPTZ					NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Last update timestamp
	updated_by			TEXT						NOT NULL DEFAULT core.get_actor(),						-- Last updated by (audit actor)

	CONSTRAINT pk_automation_rules	PRIMARY KEY (id),

	CONSTRAINT chk_automation_tool_config	CHECK (
		-- The key operators below also match the elements of an array, so the configuration must be an object
		jsonb_typeof(tool_config) = 'object'
		AND (
			-- A workflow rule needs workflow_name and workflow_version in tool_config
			(tool = 'workflow' AND tool_config ?& ARRAY['workflow_name', 'workflow_version'])
			OR
			-- An ansible rule needs the AWX job_template_id in tool_config
			(tool = 'ansible' AND tool_config ? 'job_template_id')
		)
	),

	CONSTRAINT chk_automation_rules_tool_values		CHECK (tool IN ('workflow', 'ansible')),
	CONSTRAINT chk_automation_rules_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_automation_rules_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE opsrotaplus.automation_rules OWNER TO goldbull_owner;

COMMENT ON TABLE opsrotaplus.automation_rules
	IS 'Stores automation rules for assignment groups.';

COMMENT ON COLUMN opsrotaplus.automation_rules.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN opsrotaplus.automation_rules.description
	IS 'Rule description (TEXT, nullable)';
COMMENT ON COLUMN opsrotaplus.automation_rules.sort_order
	IS 'Rule execution order (INTEGER, default 0)';
COMMENT ON COLUMN opsrotaplus.automation_rules.conditions
	IS 'Rule conditions (JSONB, default ''{"true": []}'')';
COMMENT ON COLUMN opsrotaplus.automation_rules.tool
	IS 'Automation tool (TEXT: workflow or ansible)';
COMMENT ON COLUMN opsrotaplus.automation_rules.tool_config
	IS 'Tool configuration (JSONB, default ''{}'')';
COMMENT ON COLUMN opsrotaplus.automation_rules.is_active
	IS 'Active status flag (BOOLEAN, default TRUE)';
COMMENT ON COLUMN opsrotaplus.automation_rules.metadata
	IS 'Arbitrary metadata (JSONB, default ''{}'')';
COMMENT ON COLUMN opsrotaplus.automation_rules.created_at
	IS 'Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.automation_rules.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN opsrotaplus.automation_rules.updated_at
	IS 'Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN opsrotaplus.automation_rules.updated_by
	IS 'Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';

COMMENT ON CONSTRAINT pk_automation_rules
	ON opsrotaplus.automation_rules
	IS 'Primary key on id';
COMMENT ON CONSTRAINT chk_automation_tool_config
	ON opsrotaplus.automation_rules
	IS 'tool_config is a JSON object with the keys its tool needs (workflow or ansible).';
COMMENT ON CONSTRAINT chk_automation_rules_tool_values
	ON opsrotaplus.automation_rules
	IS 'tool is workflow or ansible';
COMMENT ON CONSTRAINT chk_automation_rules_created_by_length
	ON opsrotaplus.automation_rules
	IS 'Limits created_by to 255 characters';
COMMENT ON CONSTRAINT chk_automation_rules_updated_by_length
	ON opsrotaplus.automation_rules
	IS 'Limits updated_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_automation_rules_metadata
-- Purpose	:Enables fast search/filtering on metadata (JSONB).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_automation_rules_metadata ON opsrotaplus.automation_rules USING GIN (metadata);
COMMENT ON INDEX opsrotaplus.idx_automation_rules_metadata
	IS 'GIN index for metadata.';

-- ====================================================================================================
-- Index	:idx_automation_rules_conditions
-- Purpose	:Enables fast search/filtering on conditions (JSONB).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_automation_rules_conditions ON opsrotaplus.automation_rules USING GIN (conditions);
COMMENT ON INDEX opsrotaplus.idx_automation_rules_conditions
	IS 'GIN index for conditions.';

-- ====================================================================================================
-- Index	:idx_automation_rules_tool
-- Purpose	:Enables fast search/filtering on tool.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_automation_rules_tool ON opsrotaplus.automation_rules (tool);
COMMENT ON INDEX opsrotaplus.idx_automation_rules_tool
	IS 'Index for automation tool.';

-- ====================================================================================================
-- Index	:idx_automation_rules_tool_config
-- Purpose	:Enables fast search/filtering on tool_config (JSONB).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_automation_rules_tool_config ON opsrotaplus.automation_rules USING GIN (tool_config);
COMMENT ON INDEX opsrotaplus.idx_automation_rules_tool_config
	IS 'GIN index for tool_config.';

-- ====================================================================================================
-- Index	:idx_automation_rules_sort_order
-- Purpose	:Index for rule execution order.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_automation_rules_sort_order ON opsrotaplus.automation_rules (sort_order);
COMMENT ON INDEX opsrotaplus.idx_automation_rules_sort_order
	IS 'Index for rule execution order.';

-- ====================================================================================================
-- Trigger	:tr_automation_rules_audit_columns
-- Purpose	:Automatically update audit columns before row update.
-- Usage		:BEFORE UPDATE trigger on opsrotaplus.automation_rules table, calls core.update_audit_columns().
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_automation_rules_audit_columns
	BEFORE UPDATE ON opsrotaplus.automation_rules
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_automation_rules_audit_columns
	ON opsrotaplus.automation_rules
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Ownership and privileges	:the opsrotaplus routines
-- Purpose	:Gives every routine of the opsrotaplus schema to goldbull_owner, and revokes EXECUTE from PUBLIC on each
-- 			 SECURITY DEFINER one (see the core scripts). get_version() is the only one: the escalation target trigger
-- 			 function is SECURITY INVOKER. The routine list comes from pg_proc, so a routine added above is covered, and
-- 			 re-running the script is harmless.
-- 			 The only dynamic text is the catalog's own routine signature, never caller input.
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
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('opsrotaplus', 1, '00001-baseline.pgsql')
ON CONFLICT DO NOTHING;
