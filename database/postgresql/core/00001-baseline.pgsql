-- ====================================================================================================
-- Core Schema
-- Purpose:        Shared database objects including extensions, common functions, and core entity tables
--                 (users, groups, group_members, applications) that are reusable across multiple application domains.
--                 It also creates core.schema_versions, the history in which the scripts of every schema record
--                 themselves, and core.get_version().
-- Version:        2.5.0
-- Dependencies:   PostgreSQL 16 or later; no other script, because this is the first one. It creates the goldbull_owner
--                 role and the uuid-ossp extension. Run it as a superuser, or as a role that is already a member of
--                 goldbull_owner and may create schemas in the database and extensions.
-- Last Updated:   2026-12-16
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
-- Stop before the first object on a server the later scripts would refuse
DO $BODY$
BEGIN
	IF current_setting('server_version_num')::INTEGER < 160000 THEN
		RAISE EXCEPTION 'The core schema requires PostgreSQL 16 or later.'
			USING ERRCODE = 'feature_not_supported';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Order Verification
-- ====================================================================================================
-- A newer schema is refused, because this script would replace its routines with older ones
DO $BODY$
BEGIN
	-- No history means version 0. Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NOT NULL
		AND to_regclass('core.schema_versions') IS NOT NULL THEN
		IF core.get_version() NOT IN (0, 1) THEN
			RAISE EXCEPTION 'Script core/00001-baseline.pgsql is out of order: the core schema is at version %.', core.get_version()
				USING ERRCODE = 'SV001';
		END IF;
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Role		:goldbull_owner
-- Purpose	:Owns the objects of the core, logging, opsrotaplus and workflow schemas, so that a SECURITY DEFINER routine
-- 			never runs with the rights of the login that ran the script. It cannot log in and is not a superuser. A role
-- 			belongs to the whole cluster, so a second database finds it already there.
-- ====================================================================================================
DO $$
BEGIN
	IF to_regrole('goldbull_owner') IS NULL THEN
		CREATE ROLE goldbull_owner NOLOGIN;
	END IF;
END
$$;

-- ====================================================================================================
-- Schema	:core
-- Purpose	:Namespace for shared/core database objects.
-- ====================================================================================================
CREATE SCHEMA IF NOT EXISTS core AUTHORIZATION goldbull_owner;
-- IF NOT EXISTS leaves the owner of an existing schema as it is.
ALTER SCHEMA core OWNER TO goldbull_owner;
COMMENT ON SCHEMA core
	IS 'Shared objects: extensions, audit functions, row-access auditing, schema version history, users, groups, group members and applications.';

-- ====================================================================================================
-- Extension	:uuid-ossp
-- Purpose		:Provides functions to generate UUIDs, used for primary keys.
-- ====================================================================================================
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- ====================================================================================================
-- Function	:get_actor
-- Purpose	:The actor recorded in created_by and updated_by: the app.user setting, which the application sets per
-- 			transaction with set_config('app.user', ..., true); else the application_name of the connection; else the
-- 			database login. The settings are labels for the audit trail, not authentication.
-- Usage	:Column default and audit trigger. SECURITY INVOKER and executable by PUBLIC.
-- Returns	:The actor (TEXT).
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.get_actor()
RETURNS TEXT
LANGUAGE sql
STABLE
RETURN COALESCE(
	NULLIF(current_setting('app.user', true), ''),
	NULLIF(current_setting('application_name', true), ''),
	session_user::TEXT
);

COMMENT ON FUNCTION core.get_actor()
	IS 'The audit actor: the app.user setting, else application_name, else the database login.';

-- ====================================================================================================
-- Function	:update_audit_columns
-- Purpose	:Automatically updates audit columns (updated_at, updated_by) before row modification.
-- 			Sets updated_at to CURRENT_TIMESTAMP and updated_by to core.get_actor().
-- Usage	:Attach as BEFORE UPDATE trigger to tables with audit columns.
-- Returns	:Modified row with updated audit columns.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.update_audit_columns()
RETURNS TRIGGER
LANGUAGE plpgsql
AS $BODY$
BEGIN
	-- Check if updated_at column is not being explicitly updated in the current update statement
	IF NEW.updated_at IS NULL OR NEW.updated_at = OLD.updated_at THEN
		NEW.updated_at = CURRENT_TIMESTAMP;
	END IF;

	-- Check if updated_by column is not being explicitly updated in the current update statement
	IF NEW.updated_by IS NULL OR NEW.updated_by = OLD.updated_by THEN
		NEW.updated_by = core.get_actor();
	END IF;

	-- Return the modified row to continue with the update
	RETURN NEW;
END;
$BODY$;

COMMENT ON FUNCTION core.update_audit_columns()
	IS 'Automatically sets updated_at and updated_by to current timestamp and the audit actor before row update.';

-- ====================================================================================================
-- Table	:core.schema_versions
-- Purpose	:The numbered schema scripts applied to this database, for all four schemas. Append-only: each script adds its
-- 			 row as its last statement, and <schema>.get_version() returns the highest version of its schema.
-- Columns:
-- 		schema_name	:Schema the script belongs to
-- 		version		:Script number, the leading digits of its file name
-- 		script		:File name of the script
-- 		applied_at	:When the script was first applied
-- 		applied_by	:Audit actor of that run (core.get_actor())
-- Constraints:
-- 		pk_schema_versions							:Primary key on (schema_name, version)
-- 		chk_schema_versions_schema_name_length		:Limits schema_name to 63 characters
-- 		chk_schema_versions_version					:version is 1 or greater
-- 		chk_schema_versions_script_length			:Limits script to 255 characters
-- 		chk_schema_versions_applied_by_length		:Limits applied_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS core.schema_versions (
	schema_name	TEXT			NOT NULL,							-- Schema the script belongs to
	version		INTEGER			NOT NULL,							-- Script number
	script		TEXT			NOT NULL,							-- File name of the script
	applied_at	TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- When the script was first applied
	applied_by	TEXT			NOT NULL DEFAULT core.get_actor(),	-- Audit actor of that run

	CONSTRAINT pk_schema_versions						PRIMARY KEY (schema_name, version),
	CONSTRAINT chk_schema_versions_schema_name_length	CHECK (char_length(schema_name) <= 63),
	CONSTRAINT chk_schema_versions_version				CHECK (version >= 1),
	CONSTRAINT chk_schema_versions_script_length		CHECK (char_length(script) <= 255),
	CONSTRAINT chk_schema_versions_applied_by_length	CHECK (char_length(applied_by) <= 255)
);
ALTER TABLE core.schema_versions OWNER TO goldbull_owner;

COMMENT ON TABLE core.schema_versions
	IS 'Append-only history of the numbered schema scripts applied to this database.';
COMMENT ON COLUMN core.schema_versions.version
	IS 'Script number, the leading digits of its file name.';
COMMENT ON COLUMN core.schema_versions.applied_at
	IS 'When the script was first applied; running it again changes nothing.';
COMMENT ON COLUMN core.schema_versions.applied_by
	IS 'Audit actor of that run, see core.get_actor().';

-- ====================================================================================================
-- Function	:core.get_version
-- Purpose	:The version of the core schema: the highest script number recorded for it.
-- Usage	:Checked by the order guard of each core script and by every script and store that depends on core. SECURITY
-- 			 DEFINER, so that a caller needs no right on core.schema_versions.
-- Returns	:The version (INTEGER), 0 when no script is recorded.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.get_version()
RETURNS INTEGER
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = core, pg_temp
AS $BODY$
	SELECT COALESCE(max(sv.version), 0) FROM core.schema_versions AS sv WHERE sv.schema_name = 'core';
$BODY$;

COMMENT ON FUNCTION core.get_version()
	IS 'The highest core script number recorded in core.schema_versions, 0 when none is.';

-- ====================================================================================================
-- Table	:core.audit_table_row_last_accessed
-- Purpose	:Audit table to track the last accessed timestamp for specific rows in other tables (e.g., users, groups) for audit purposes.
-- Columns:
-- 		table_schema		:Source table schema (e.g., 'core', 'config', 'logging', etc.)
-- 		table_name			:Source table name
-- 		primary_key_data	:JSONB representation of row primary key (e.g., {"id": "uuid-value"})
-- 		last_accessed_at	:Timestamp of most recent access
-- Constraints:
-- 		pk_audit_table_row_last_accessed				:Primary key on (table_schema, table_name, primary_key_data)
-- 		chk_audit_table_row_last_accessed_table_schema	:Limits table_schema to 255 characters
-- 		chk_audit_table_row_last_accessed_table_name	:Limits table_name to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS core.audit_table_row_last_accessed (
	table_schema		TEXT			NOT NULL,							-- Schema of the table being accessed (e.g., 'core', 'config', etc.)
	table_name			TEXT			NOT NULL,							-- Name of the table being accessed
	primary_key_data	JSONB			NOT NULL,							-- JSONB column to store primary key data of the accessed row (e.g., {"id": "uuid"})
	last_accessed_at	TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last accessed timestamp for audit purposes

	CONSTRAINT pk_audit_table_row_last_accessed					PRIMARY KEY (table_schema, table_name, primary_key_data),
	CONSTRAINT chk_audit_table_row_last_accessed_table_schema	CHECK (char_length(table_schema) <= 255),
	CONSTRAINT chk_audit_table_row_last_accessed_table_name		CHECK (char_length(table_name) <= 255)
);
ALTER TABLE core.audit_table_row_last_accessed OWNER TO goldbull_owner;

COMMENT ON TABLE core.audit_table_row_last_accessed
	IS 'Audit table to track the last accessed timestamp for specific rows in other tables (e.g., users, groups) for audit purposes.';

COMMENT ON COLUMN core.audit_table_row_last_accessed.table_schema
	IS 'Schema of the table being accessed (e.g., ''core'', ''config'', etc.)';
COMMENT ON COLUMN core.audit_table_row_last_accessed.table_name
	IS 'Name of the table being accessed';
COMMENT ON COLUMN core.audit_table_row_last_accessed.primary_key_data
	IS 'JSONB column to store primary key data of the accessed row (e.g., {"id": "uuid"})';
COMMENT ON COLUMN core.audit_table_row_last_accessed.last_accessed_at
	IS 'Last accessed timestamp for audit purposes';

COMMENT ON CONSTRAINT pk_audit_table_row_last_accessed
	ON core.audit_table_row_last_accessed
	IS 'Primary key on (table_schema, table_name, primary_key_data)';
COMMENT ON CONSTRAINT chk_audit_table_row_last_accessed_table_schema
	ON core.audit_table_row_last_accessed
	IS 'Limits table_schema to 255 characters';
COMMENT ON CONSTRAINT chk_audit_table_row_last_accessed_table_name
	ON core.audit_table_row_last_accessed
	IS 'Limits table_name to 255 characters';

-- ====================================================================================================
-- Index	:idx_audit_table_row_last_accessed_table_name
-- Purpose	:Index to optimize queries filtering by table_name in audit_table_row_last_accessed.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_audit_table_row_last_accessed_table_name ON core.audit_table_row_last_accessed (table_name);
COMMENT ON INDEX core.idx_audit_table_row_last_accessed_table_name
	IS 'Index to optimize queries filtering by table_name in audit_table_row_last_accessed.';

-- ====================================================================================================
-- Index	:idx_audit_table_row_last_accessed_primary_key_data
-- Purpose	:Index to optimize queries filtering by primary_key_data in audit_table_row_last_accessed.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_audit_table_row_last_accessed_primary_key_data ON core.audit_table_row_last_accessed USING gin (primary_key_data);
COMMENT ON INDEX core.idx_audit_table_row_last_accessed_primary_key_data
	IS 'Index to optimize queries filtering by primary_key_data in audit_table_row_last_accessed.';

-- ====================================================================================================
-- Procedure	:sp_record_row_access_set
-- Purpose		:Records row access timestamps for audit purposes.
-- 				Inserts or updates the last accessed timestamp in core.audit_table_row_last_accessed.
-- 				Prevents excessive writes by respecting minimum update interval (default 30 seconds): a key whose entry is
-- 				younger than that is left out before the insert, so that its entry is not even locked and a call with only
-- 				such keys assigns no transaction id. ON CONFLICT alone would lock the row before testing its age.
-- 				Duplicate keys are recorded once. The rows are locked in primary key order, so that callers whose key sets
-- 				overlap wait for each other instead of deadlocking.
-- Usage		:Call with schema, table name, and primary key data of accessed rows.
-- Parameters:
-- 		p_table_schema			:Schema name (e.g., 'core', 'config', 'logging', etc.)
-- 		p_table_name			:Table name
-- 		p_primary_keys			:JSONB representation array of the primary keys of the accessed row (e.g., [{"id": "uuid-value"}])
-- 		p_min_update_interval	:Minimum interval between consecutive updates (default 30 seconds) to prevent excessive writes for frequently accessed rows.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE core.sp_record_row_access_set(
	p_table_schema			TEXT,
	p_table_name			TEXT,
	p_primary_keys			JSONB[],
	p_min_update_interval	INTERVAL	DEFAULT INTERVAL '30 seconds'
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = core, pg_temp
AS $BODY$
BEGIN
	INSERT INTO
		core.audit_table_row_last_accessed (table_schema, table_name, primary_key_data, last_accessed_at)
	SELECT
		p_table_schema,
		p_table_name,
		k.primary_key,
		now()
	FROM
		(
			SELECT DISTINCT
				u.primary_key
			FROM
				unnest(p_primary_keys) AS u(primary_key)
			WHERE
				NOT EXISTS (
					SELECT 1
					FROM core.audit_table_row_last_accessed AS a
					WHERE a.table_schema = p_table_schema
						AND a.table_name = p_table_name
						AND a.primary_key_data = u.primary_key
						AND a.last_accessed_at >= now() - p_min_update_interval
				)
			ORDER BY
				u.primary_key
		) AS k
	-- Callers that saw no fresh entry at the same time still meet here.
	ON CONFLICT (table_schema, table_name, primary_key_data)
	DO UPDATE
		SET last_accessed_at = now()
	WHERE
		core.audit_table_row_last_accessed.last_accessed_at < now() - p_min_update_interval;
END;
$BODY$;
COMMENT ON PROCEDURE core.sp_record_row_access_set
	IS 'Records row access timestamps for audit purposes. Inserts or updates the last accessed timestamp in core.audit_table_row_last_accessed. Prevents excessive writes by respecting minimum update interval (default 30 seconds).';

-- ====================================================================================================
-- Table	:core.users
-- Purpose	:User Directory - stores user identity and contact info.
-- Columns:
-- 		id				:Primary key (UUID, auto-generated)
-- 		user_id			:Unique user identifier from external system (TEXT, at most 63 characters)
-- 		full_name		:User's full name (TEXT, at most 255 characters, nullable)
-- 		email			:User's email address (TEXT, at most 255 characters, required)
-- 		phone			:User's phone number (TEXT, at most 31 characters, nullable)
-- 		metadata		:Arbitrary user metadata (JSONB, default '{}')
-- 		is_active		:Active status flag (BOOLEAN, default TRUE)
-- 		created_at		:Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by		:Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())
-- 		updated_at		:Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by		:Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())
-- 		search_vector	:Generated column for full-text search on user_id, full_name, and email
-- Constraints:
-- 		pk_users					:Primary key on id
-- 		chk_users_user_id			:Ensures user_id is not empty string
-- 		chk_users_email				:Ensures email is not empty string
-- 		chk_users_user_id_length	:Limits user_id to 63 characters
-- 		chk_users_full_name_length	:Limits full_name to 255 characters
-- 		chk_users_email_length		:Limits email to 255 characters
-- 		chk_users_phone_length		:Limits phone to 31 characters
-- 		chk_users_created_by_length	:Limits created_by to 255 characters
-- 		chk_users_updated_by_length	:Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS core.users (
	id					UUID			NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	user_id				TEXT			NOT NULL,												-- External user identifier
	full_name			TEXT			NULL,													-- Full name (optional)
	email				TEXT			NOT NULL,												-- Email address
	phone				TEXT			NULL,													-- Phone number (optional)
	metadata			JSONB			NOT NULL DEFAULT '{}',									-- Arbitrary metadata
	is_active			BOOLEAN			NOT NULL DEFAULT TRUE,									-- Active status
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Creation timestamp
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),								-- Created by (audit actor)
	updated_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Last update timestamp
	updated_by			TEXT			NOT NULL DEFAULT core.get_actor(),								-- Last updated by (audit actor)
	search_vector		TSVECTOR		GENERATED ALWAYS AS (to_tsvector('english', user_id || ' ' || COALESCE(full_name, '') || ' ' || email)) STORED,
																								-- Generated column for full-text search

	CONSTRAINT pk_users						PRIMARY KEY (id),

	CONSTRAINT chk_users_user_id			CHECK (length(user_id) > 0),	-- Ensure user_id is not empty string
	CONSTRAINT chk_users_email				CHECK (length(email) > 0),	-- Ensure email is not empty string
	CONSTRAINT chk_users_user_id_length		CHECK (char_length(user_id) <= 63),
	CONSTRAINT chk_users_full_name_length	CHECK (char_length(full_name) <= 255),
	CONSTRAINT chk_users_email_length		CHECK (char_length(email) <= 255),
	CONSTRAINT chk_users_phone_length		CHECK (char_length(phone) <= 31),
	CONSTRAINT chk_users_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_users_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE core.users OWNER TO goldbull_owner;

COMMENT ON TABLE core.users
	IS 'User Directory - stores user identity and contact info.';

COMMENT ON COLUMN core.users.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN core.users.user_id
	IS 'Unique user identifier from external system (TEXT, at most 63 characters)';
COMMENT ON COLUMN core.users.full_name
	IS 'User''s full name (TEXT, at most 255 characters, nullable)';
COMMENT ON COLUMN core.users.email
	IS 'User''s email address (TEXT, at most 255 characters, required)';
COMMENT ON COLUMN core.users.phone
	IS 'User''s phone number (TEXT, at most 31 characters, nullable)';
COMMENT ON COLUMN core.users.metadata
	IS 'Arbitrary user metadata (JSONB, default ''{}'')';
COMMENT ON COLUMN core.users.is_active
	IS 'Active status flag (BOOLEAN, default TRUE)';
COMMENT ON COLUMN core.users.created_at
	IS 'Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN core.users.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN core.users.updated_at
	IS 'Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN core.users.updated_by
	IS 'Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN core.users.search_vector
	IS 'Generated column for full-text search on user_id, full_name, and email';

COMMENT ON CONSTRAINT pk_users
	ON core.users
	IS 'Primary key on id';
COMMENT ON CONSTRAINT chk_users_user_id
	ON core.users
	IS 'Ensures user_id is not empty string';
COMMENT ON CONSTRAINT chk_users_email
	ON core.users
	IS 'Ensures email is not empty string';
COMMENT ON CONSTRAINT chk_users_user_id_length
	ON core.users
	IS 'Limits user_id to 63 characters';
COMMENT ON CONSTRAINT chk_users_full_name_length
	ON core.users
	IS 'Limits full_name to 255 characters';
COMMENT ON CONSTRAINT chk_users_email_length
	ON core.users
	IS 'Limits email to 255 characters';
COMMENT ON CONSTRAINT chk_users_phone_length
	ON core.users
	IS 'Limits phone to 31 characters';
COMMENT ON CONSTRAINT chk_users_created_by_length
	ON core.users
	IS 'Limits created_by to 255 characters';
COMMENT ON CONSTRAINT chk_users_updated_by_length
	ON core.users
	IS 'Limits updated_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_users_email
-- Purpose	:Efficient lookup of users by email address.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_users_email ON core.users (email);
COMMENT ON INDEX core.idx_users_email
	IS 'Efficient lookup of users by email address.';

-- ====================================================================================================
-- Index	:idx_users_user_id
-- Purpose	:Enforces uniqueness of user_id for active users.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_users_user_id ON core.users (user_id)
WHERE
	is_active = TRUE;
COMMENT ON INDEX core.idx_users_user_id
	IS 'Enforces uniqueness of user_id for active users.';

-- ====================================================================================================
-- Index	:idx_users_external_id
-- Purpose	:Lookup by user_id that also finds inactive users, which the partial unique index cannot serve.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_users_external_id ON core.users (user_id);
COMMENT ON INDEX core.idx_users_external_id
	IS 'Lookup by user_id that also finds inactive users.';

-- ====================================================================================================
-- Index	:idx_users_search_vector
-- Purpose	:Full-text search index on user_id, full_name, and email for efficient searching.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_users_search_vector ON core.users USING gin (search_vector);
COMMENT ON INDEX core.idx_users_search_vector
	IS 'Full-text search index on user_id, full_name, and email for efficient searching.';

-- ====================================================================================================
-- Trigger	:tr_users_audit_columns
-- Purpose	:Automatically update audit columns before row update.
-- Usage	:BEFORE UPDATE trigger on core.users table, calls core.update_audit_columns(). No WHEN (OLD.* IS DISTINCT
-- 			FROM NEW.*) clause: PostgreSQL rejects it here, because the table has the stored generated search_vector.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_users_audit_columns
	BEFORE UPDATE ON core.users
	FOR EACH ROW EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_users_audit_columns
	ON core.users
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:core.groups
-- Purpose	:Stores group information and metadata for user grouping, access control, and organizational structure.
-- Columns:
-- 		id				:Primary key (UUID, auto-generated)
-- 		name			:Unique group name (TEXT, at most 255 characters, required)
-- 		description		:Group description (TEXT, nullable)
-- 		metadata		:Arbitrary group metadata (JSONB, default '{}')
-- 		is_active		:Active status flag (BOOLEAN, default TRUE)
-- 		created_at		:Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by		:Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())
-- 		updated_at		:Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by		:Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())
-- 		search_vector	:Generated column for full-text search on name and description
-- Constraints:
-- 		pk_groups						:Primary key on id
-- 		chk_groups_name					:Ensures name is not empty string
-- 		chk_groups_name_length			:Limits name to 255 characters
-- 		chk_groups_created_by_length	:Limits created_by to 255 characters
-- 		chk_groups_updated_by_length	:Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS core.groups (
	id					UUID			NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	name				TEXT			NOT NULL,												-- Unique group name
	description			TEXT			NULL,													-- Group description
	metadata			JSONB			NOT NULL DEFAULT '{}',									-- Arbitrary group metadata
	is_active			BOOLEAN			NOT NULL DEFAULT TRUE,									-- Active status
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Creation timestamp
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),								-- Created by (audit actor)
	updated_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Last update timestamp
	updated_by			TEXT			NOT NULL DEFAULT core.get_actor(),								-- Last updated by (audit actor)
	search_vector		TSVECTOR		GENERATED ALWAYS AS (to_tsvector('english', name || ' ' || COALESCE(description, ''))) STORED,
																								-- Full-text search vector for name and description

	CONSTRAINT pk_groups					PRIMARY KEY (id),

	CONSTRAINT chk_groups_name				CHECK (length(name) > 0),	-- Ensure name is not empty string
	CONSTRAINT chk_groups_name_length		CHECK (char_length(name) <= 255),
	CONSTRAINT chk_groups_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_groups_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE core.groups OWNER TO goldbull_owner;

COMMENT ON TABLE core.groups
	IS 'Stores group information and metadata for user grouping, access control, and organizational structure.';

COMMENT ON COLUMN core.groups.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN core.groups.name
	IS 'Unique group name (TEXT, at most 255 characters, required)';
COMMENT ON COLUMN core.groups.description
	IS 'Group description (TEXT, nullable)';
COMMENT ON COLUMN core.groups.metadata
	IS 'Arbitrary group metadata (JSONB, default ''{}'')';
COMMENT ON COLUMN core.groups.is_active
	IS 'Active status flag (BOOLEAN, default TRUE)';
COMMENT ON COLUMN core.groups.created_at
	IS 'Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN core.groups.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN core.groups.updated_at
	IS 'Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN core.groups.updated_by
	IS 'Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN core.groups.search_vector
	IS 'Generated column for full-text search on name and description';

COMMENT ON CONSTRAINT pk_groups
	ON core.groups
	IS 'Primary key on id';
COMMENT ON CONSTRAINT chk_groups_name
	ON core.groups
	IS 'Ensures name is not empty string';
COMMENT ON CONSTRAINT chk_groups_name_length
	ON core.groups
	IS 'Limits name to 255 characters';
COMMENT ON CONSTRAINT chk_groups_created_by_length
	ON core.groups
	IS 'Limits created_by to 255 characters';
COMMENT ON CONSTRAINT chk_groups_updated_by_length
	ON core.groups
	IS 'Limits updated_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_groups_name
-- Purpose	:Enforces uniqueness and enables fast lookup by group name.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_groups_name ON core.groups (name);
COMMENT ON INDEX core.idx_groups_name
	IS 'Enforces uniqueness and enables fast lookup by group name.';

-- ====================================================================================================
-- Index	:idx_groups_search_vector
-- Purpose	:Full-text search index on name and description for efficient searching.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_groups_search_vector ON core.groups USING gin (search_vector);
COMMENT ON INDEX core.idx_groups_search_vector
	IS 'Full-text search index on name and description for efficient searching.';

-- ====================================================================================================
-- Trigger	:tr_groups_audit_columns
-- Purpose	:Automatically update audit columns before row update.
-- Usage	:BEFORE UPDATE trigger on core.groups table, calls core.update_audit_columns(). No WHEN (OLD.* IS DISTINCT
-- 			FROM NEW.*) clause: PostgreSQL rejects it here, because the table has the stored generated search_vector.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_groups_audit_columns
	BEFORE UPDATE ON core.groups
	FOR EACH ROW EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_groups_audit_columns
	ON core.groups
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:core.group_members
-- Purpose	:Maps users to groups (many-to-many). Rows are inserted and deleted, never updated: no updated_* columns and
-- 			no update trigger.
-- Columns:
-- 		group_id	:Group UUID (FK, references core.groups(id))
-- 		user_id		:User UUID (FK, references core.users(id))
-- 		created_at	:When the user was added (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by	:Who added the user (TEXT, at most 255 characters, default core.get_actor())
-- Constraints:
-- 		pk_group_members		:Primary key on (group_id, user_id)
-- 		fk_group_members_group	:Foreign key to core.groups(id)
-- 		fk_group_members_user	:Foreign key to core.users(id)
-- 		chk_group_members_created_by_length	:Limits created_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS core.group_members (
	group_id	UUID			NOT NULL,									-- Group UUID (FK, references core.groups(id))
	user_id		UUID			NOT NULL,									-- User UUID (FK, references core.users(id))
	created_at	TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- When the user was added
	created_by	TEXT			NOT NULL DEFAULT core.get_actor(),			-- Who added the user (audit actor)

	CONSTRAINT pk_group_members			PRIMARY KEY (group_id, user_id),

	CONSTRAINT fk_group_members_group	FOREIGN KEY (group_id)	REFERENCES core.groups (id) ON DELETE CASCADE,
	CONSTRAINT fk_group_members_user	FOREIGN KEY (user_id)	REFERENCES core.users (id) ON DELETE CASCADE,

	CONSTRAINT chk_group_members_created_by_length	CHECK (char_length(created_by) <= 255)
);
ALTER TABLE core.group_members OWNER TO goldbull_owner;

COMMENT ON TABLE core.group_members
	IS 'Maps users to groups (many-to-many). Rows are inserted and deleted, never updated.';

COMMENT ON COLUMN core.group_members.group_id
	IS 'Group UUID (FK, references core.groups(id))';
COMMENT ON COLUMN core.group_members.user_id
	IS 'User UUID (FK, references core.users(id))';
COMMENT ON COLUMN core.group_members.created_at
	IS 'When the user was added (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN core.group_members.created_by
	IS 'Who added the user (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON CONSTRAINT pk_group_members
	ON core.group_members
	IS 'Primary key on (group_id, user_id)';
COMMENT ON CONSTRAINT fk_group_members_group
	ON core.group_members
	IS 'Foreign key to core.groups(id)';
COMMENT ON CONSTRAINT fk_group_members_user
	ON core.group_members
	IS 'Foreign key to core.users(id)';
COMMENT ON CONSTRAINT chk_group_members_created_by_length
	ON core.group_members
	IS 'Limits created_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_group_members_user_id
-- Purpose	:Finds the groups of a user, and serves the cascade of fk_group_members_user when a user is deleted.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_group_members_user_id ON core.group_members (user_id);
COMMENT ON INDEX core.idx_group_members_user_id
	IS 'Finds the groups of a user and serves the cascade from core.users.';

-- ====================================================================================================
-- Table		:core.applications
-- Purpose		:Registry of applications that consume core platform services (e.g. logging).
-- 				Serves as a logical reference point for tables in other schemas (e.g. logging.logs).
-- 				Referenced using logical references (no foreign keys due to cross-schema).
-- Management	:Application records are managed exclusively at the database layer via stored procedures
-- 				or direct SQL (not via application-layer CRUD operations).
-- Columns:
-- 		id				:Primary key (UUID, auto-generated,)
-- 		name			:Unique application name (TEXT, at most 127 characters, required, unique among active applications)
-- 		description		:Optional application description (TEXT, nullable)
-- 		metadata		:Arbitrary metadata like environment, version, tags, etc. (JSONB, default '{}')
-- 		is_active		:Active status flag (BOOLEAN, default TRUE)
-- 		created_at		:Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by		:Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())
-- 		updated_at		:Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by		:Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())
-- 		search_vector	:Generated column for full-text search on name and description
-- Constraints:
-- 		pk_applications						:Primary key on id
-- 		chk_applications_name				:Ensures name is not empty string
-- 		chk_applications_name_length		:Limits name to 127 characters
-- 		chk_applications_created_by_length	:Limits created_by to 255 characters
-- 		chk_applications_updated_by_length	:Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS core.applications (
	id					UUID			NOT NULL DEFAULT uuid_generate_v4(),					-- Primary key
	name				TEXT			NOT NULL,												-- Human-readable application name
	description			TEXT			NULL,													-- Optional application description
	metadata			JSONB			NOT NULL DEFAULT '{}',									-- Arbitrary metadata (environment, version, tags)
	is_active			BOOLEAN			NOT NULL DEFAULT TRUE,									-- Active status flag (soft delete support)
	created_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Creation timestamp (UTC)
	created_by			TEXT			NOT NULL DEFAULT core.get_actor(),								-- Created by (audit actor)
	updated_at			TIMESTAMPTZ		NOT NULL DEFAULT CURRENT_TIMESTAMP,						-- Last update timestamp (UTC)
	updated_by			TEXT			NOT NULL DEFAULT core.get_actor(),								-- Last updated by (audit actor)
	search_vector		TSVECTOR		GENERATED ALWAYS AS (to_tsvector('english', name || ' ' || COALESCE(description, ''))) STORED,
																								-- Full-text search vector for name and description

	CONSTRAINT pk_applications						PRIMARY KEY (id),

	CONSTRAINT chk_applications_name				CHECK (length(name) > 0),	-- Ensure name is not empty string
	CONSTRAINT chk_applications_name_length			CHECK (char_length(name) <= 127),
	CONSTRAINT chk_applications_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_applications_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE core.applications OWNER TO goldbull_owner;

COMMENT ON TABLE core.applications
	IS 'Registry of applications consuming core platform services. Referenced by tables in other schemas (e.g. logging) using logical references.';

COMMENT ON COLUMN core.applications.id
	IS 'Primary key (UUID, auto-generated)';
COMMENT ON COLUMN core.applications.name
	IS 'Human-readable application name (TEXT, at most 127 characters, required, must be unique among active applications)';
COMMENT ON COLUMN core.applications.description
	IS 'Optional application description (TEXT, nullable)';
COMMENT ON COLUMN core.applications.metadata
	IS 'Arbitrary metadata (environment, version, tags) (JSONB, default ''{}'')';
COMMENT ON COLUMN core.applications.is_active
	IS 'Active status flag (soft delete support) (BOOLEAN, default TRUE)';
COMMENT ON COLUMN core.applications.created_at
	IS 'Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN core.applications.created_by
	IS 'Created by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN core.applications.updated_at
	IS 'Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)';
COMMENT ON COLUMN core.applications.updated_by
	IS 'Last updated by, the audit actor (TEXT, at most 255 characters, default core.get_actor())';
COMMENT ON COLUMN core.applications.search_vector
	IS 'Generated column for full-text search on name and description';

COMMENT ON CONSTRAINT pk_applications
	ON core.applications
	IS 'Primary key on id';
COMMENT ON CONSTRAINT chk_applications_name
	ON core.applications
	IS 'Ensures name is not empty string';
COMMENT ON CONSTRAINT chk_applications_name_length
	ON core.applications
	IS 'Limits name to 127 characters';
COMMENT ON CONSTRAINT chk_applications_created_by_length
	ON core.applications
	IS 'Limits created_by to 255 characters';
COMMENT ON CONSTRAINT chk_applications_updated_by_length
	ON core.applications
	IS 'Limits updated_by to 255 characters';

-- ====================================================================================================
-- Index	:idx_applications_name
-- Purpose	:Keeps a name unique among active applications and serves the lookup of an active application by name. An
-- 			inactive application keeps its name, so the name can be given to a new one.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_applications_name ON core.applications (name)
WHERE
	is_active;
COMMENT ON INDEX core.idx_applications_name
	IS 'Keeps a name unique among active applications and serves the lookup of an active application by name.';

-- ====================================================================================================
-- Index	:idx_applications_metadata
-- Purpose	:Enables fast search/filtering on application metadata (JSONB). Not partial: fn_search_applications_by_metadata
-- 			can search inactive applications too.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_applications_metadata ON core.applications USING gin (metadata);
COMMENT ON INDEX core.idx_applications_metadata
	IS 'Enables fast search/filtering on application metadata (JSONB).';

-- ====================================================================================================
-- Index	:idx_applications_search_vector
-- Purpose	:Full-text search index on name and description for efficient searching.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_applications_search_vector ON core.applications USING gin (search_vector);
COMMENT ON INDEX core.idx_applications_search_vector
	IS 'Full-text search index on name and description for efficient searching.';

-- ====================================================================================================
-- Trigger	:tr_applications_audit_columns
-- Purpose	:Automatically update audit columns before row update.
-- Usage	:BEFORE UPDATE trigger on core.applications table, calls core.update_audit_columns(). No WHEN (OLD.* IS DISTINCT
-- 			FROM NEW.*) clause: PostgreSQL rejects it here, because the table has the stored generated search_vector.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_applications_audit_columns
	BEFORE UPDATE ON core.applications
	FOR EACH ROW EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_applications_audit_columns
	ON core.applications
	IS 'Automatically update audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Function	:fn_get_application_internal
-- Purpose	:Internal helper function to retrieve applications by IDs with batch processing and auditing.
-- 			Records the access of exactly the applications it returns; an unknown ID is neither audited nor returned.
-- 			Optimized for processing large sets of application IDs efficiently.
-- Usage	:Call with array of application UUIDs to retrieve application details.
-- 			Intended for internal use by other core functions (fn_get_application_by_name, fn_search_applications).
-- Parameters:
-- 		p_app_ids	:Array of application UUIDs to retrieve
-- Returns	:Table of application details (id, name, description, metadata, is_active).
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.fn_get_application_internal(
	p_app_ids	UUID[]
)
RETURNS TABLE (
	id			UUID,
	name		TEXT,
	description	TEXT,
	metadata	JSONB,
	is_active	BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = core, pg_temp
AS $BODY$
DECLARE
	v_primary_keys	JSONB[];
	v_batch_size	INTEGER := 1000;
	v_start_idx		INTEGER := 1;
	v_end_idx		INTEGER;
	v_total_ids		INTEGER;
	v_batch_ids		UUID[];
	v_matched_ids	UUID[];
BEGIN
	-- Early return if no application IDs provided
	IF p_app_ids IS NULL OR array_length(p_app_ids, 1) = 0 THEN
		RETURN;
	END IF;

	-- Get the total number of IDs to process
	v_total_ids := array_length(p_app_ids, 1);

	-- Process IDs in batches to handle large input efficiently
	WHILE v_start_idx <= v_total_ids LOOP
		-- Calculate the end index for the current batch
		v_end_idx := LEAST(v_start_idx + v_batch_size - 1, v_total_ids);

		-- Extract the current batch of IDs to process
		v_batch_ids := p_app_ids[v_start_idx:v_end_idx];

		-- Find the applications of the batch that exist: only their keys are audited
		SELECT
			array_agg(app.id),
			array_agg(jsonb_build_object('id', app.id))
		INTO
			v_matched_ids,
			v_primary_keys
		FROM
			core.applications app
		WHERE
			app.id = ANY(v_batch_ids);

		-- A batch without a match audits and returns nothing; a later batch may still match
		IF v_matched_ids IS NOT NULL THEN
			CALL core.sp_record_row_access_set(p_table_schema => 'core', p_table_name => 'applications', p_primary_keys => v_primary_keys);

			-- Return the matching application information for the current batch
			RETURN
				QUERY
			SELECT
				app.id,
				app.name,
				app.description,
				app.metadata,
				app.is_active
			FROM
				core.applications app
			WHERE
				app.id = ANY(v_matched_ids);
		END IF;

		-- Move to the next batch
		v_start_idx := v_end_idx + 1;
	END LOOP;
END;
$BODY$;
COMMENT ON FUNCTION core.fn_get_application_internal
	IS 'Internal helper function to retrieve applications by IDs with batch processing and auditing. Optimized for processing large sets of application IDs efficiently.';

-- ====================================================================================================
-- Function	:fn_get_applications_by_ids
-- Purpose	:Retrieves application details by IDs.
-- Usage	:Call with application UUIDs to get application details.
-- Parameters:
-- 		p_ids				:Array of application UUIDs to retrieve
-- 		p_include_inactive	:BOOLEAN flag to include inactive applications (default FALSE)
-- Returns	:Table of application details matching the IDs.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.fn_get_applications_by_ids(
	p_ids				UUID[],
	p_include_inactive	BOOLEAN	DEFAULT FALSE
)
RETURNS TABLE (
	id			UUID,
	name		TEXT,
	description	TEXT,
	metadata	JSONB,
	is_active	BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = core, pg_temp
AS $BODY$
DECLARE
	v_rec_ids	UUID[];
BEGIN
	-- Get the list of valid application IDs based on input and active status filter
	SELECT
		array_agg(app.id)
	INTO
		v_rec_ids
	FROM
		core.applications app
	WHERE
		app.id = ANY(p_ids)
		AND
		(
			p_include_inactive
			OR
			app.is_active
		);
	
	RETURN
		QUERY
	SELECT
		func.id,
		func.name,
		func.description,
		func.metadata,
		func.is_active
	FROM
		core.fn_get_application_internal(p_app_ids => v_rec_ids) func;
END
$BODY$;
COMMENT ON FUNCTION core.fn_get_applications_by_ids
	IS 'Retrieves application details by IDs. Call with application UUIDs to get application details. Optionally include inactive applications.';

-- ====================================================================================================
-- Function	:fn_get_application_by_name
-- Purpose	:Retrieves application details by name.
-- Usage	:Call with application name to get application details.
-- Parameters:
-- 		p_name				:Application name (TEXT)
-- 		p_include_inactive	:BOOLEAN flag to include inactive applications (default FALSE)
-- Returns	:Table of application details matching the name.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.fn_get_application_by_name(
	p_name				TEXT,
	p_include_inactive	BOOLEAN	DEFAULT FALSE
)
RETURNS TABLE (
	id			UUID,
	name		TEXT,
	description	TEXT,
	metadata	JSONB,
	is_active	BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = core, pg_temp
AS $BODY$
DECLARE
	v_rec_ids	UUID[];
BEGIN
	SELECT
		array_agg(app.id)
	INTO
		v_rec_ids
	FROM
		core.applications app
	WHERE
		app.name = p_name
		AND
		(
			p_include_inactive
			OR
			app.is_active
		);

	RETURN
		QUERY
	SELECT
		func.id,
		func.name,
		func.description,
		func.metadata,
		func.is_active
	FROM
		core.fn_get_application_internal(p_app_ids => v_rec_ids) func;
END;
$BODY$;
COMMENT ON FUNCTION core.fn_get_application_by_name
	IS 'Retrieves application details by name. Call with application name to get application details. Optionally include inactive applications.';

-- ====================================================================================================
-- Function	:fn_search_applications
-- Purpose	:Searches applications by name and description using full-text search.
-- Usage	:Call with search query string to find matching applications.
-- Parameters:
-- 		p_search_query		:Search text, matched as plain words that must all occur (e.g., 'config service'); tsquery operators are treated as text
-- 		p_include_inactive	:BOOLEAN flag to include inactive applications (default FALSE)
-- Returns	:Table of matching applications.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.fn_search_applications(
	p_search_query		TEXT,
	p_include_inactive	BOOLEAN	DEFAULT FALSE
)
RETURNS TABLE (
	id			UUID,
	name		TEXT,
	description	TEXT,
	metadata	JSONB,
	is_active	BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = core, pg_temp
AS $BODY$
DECLARE
	v_rec_ids	UUID[];
BEGIN
	SELECT
		array_agg(app.id)
	INTO
		v_rec_ids
	FROM
		core.applications app
	WHERE
		app.search_vector @@ plainto_tsquery('english', p_search_query)
		AND
		(
			p_include_inactive
			OR
			app.is_active
		);

	RETURN
		QUERY
	SELECT
		func.id,
		func.name,
		func.description,
		func.metadata,
		func.is_active
	FROM
		core.fn_get_application_internal(p_app_ids => v_rec_ids) func;
END;
$BODY$;
COMMENT ON FUNCTION core.fn_search_applications
	IS 'Searches applications by name and description using full-text search. Call with plain search text (every word must match; no tsquery syntax) to find matching applications. Optionally include inactive applications.';

-- ====================================================================================================
-- Function	:fn_search_applications_by_metadata
-- Purpose	:Searches applications by metadata json path expression.
-- Usage	:Call with json path query to find matching applications.
-- Parameters:
-- 		p_metadata_query	:JSON path query string (e.g., '$.environment == "production"')
-- 		p_include_inactive	:BOOLEAN flag to include inactive applications (default FALSE)
-- Returns	:Table of matching applications.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION core.fn_search_applications_by_metadata(
	p_metadata_query	JSONPATH,
	p_include_inactive	BOOLEAN	DEFAULT FALSE
)
RETURNS TABLE (
	id			UUID,
	name		TEXT,
	description	TEXT,
	metadata	JSONB,
	is_active	BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = core, pg_temp
AS $BODY$
DECLARE
	v_rec_ids	UUID[];
BEGIN
	SELECT
		array_agg(app.id)
	INTO
		v_rec_ids
	FROM
		core.applications app
	WHERE
		app.metadata @@ p_metadata_query
		AND
		(
			p_include_inactive
			OR
			app.is_active
		);

	RETURN
		QUERY
	SELECT
		func.id,
		func.name,
		func.description,
		func.metadata,
		func.is_active
	FROM
		core.fn_get_application_internal(p_app_ids => v_rec_ids) func;
END;
$BODY$;
COMMENT ON FUNCTION core.fn_search_applications_by_metadata
	IS 'Searches applications by metadata json path expression. Call with json path query to find matching applications. Optionally include inactive applications.';

-- ====================================================================================================
-- Ownership and privileges	:the core routines
-- Purpose	:Gives every routine of the core schema to goldbull_owner. PostgreSQL makes a routine executable by PUBLIC when
-- 			 it is created, and a SECURITY DEFINER routine runs with its owner's rights, so by default any role that can reach
-- 			 the schema could call every one of them (for example the audit writers). The block therefore also revokes EXECUTE
-- 			 from PUBLIC on each SECURITY DEFINER routine and grants it to nobody: the deployer grants EXECUTE on the routines
-- 			 the application needs to its own role (see the database setup guide). The routine list comes from pg_proc, so a
-- 			 routine added above is covered, and re-running the script is harmless.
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
			n.nspname = 'core'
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
VALUES ('core', 1, '00001-baseline.pgsql')
ON CONFLICT DO NOTHING;
