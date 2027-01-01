-- ====================================================================================================
-- Dashboards Schema - Dashboard Store
-- Purpose:        Keeps dashboards, their last revisions, their shares and the settings of each user. Every routine
--                 is told the tenant, the user and the roles, and checks itself that the user may do what it does:
--                 a dashboard the user may not use is reported as not found.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later (schema core, role
--                 goldbull_owner, core.get_actor(), core.update_audit_columns(), core.sp_record_row_access_set,
--                 core.get_version(), core.schema_versions). Run it as a superuser, or as a role that is already a member
--                 of goldbull_owner and may create schemas in the database.
-- Errors:         DB001 the dashboard changed since the version given; DB002 no such dashboard for this user.
-- Last Updated:   2026-12-31
-- ====================================================================================================


-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF current_setting('server_version_num')::INTEGER < 160000 THEN
		RAISE EXCEPTION 'The dashboards schema requires PostgreSQL 16 or later.'
			USING ERRCODE = 'feature_not_supported';
	END IF;

	IF to_regnamespace('core') IS NULL
		OR to_regrole('goldbull_owner') IS NULL
		OR to_regprocedure('core.get_actor()') IS NULL
		OR to_regprocedure('core.update_audit_columns()') IS NULL
		OR to_regprocedure('core.sp_record_row_access_set(text,text,jsonb[],interval)') IS NULL THEN
		RAISE EXCEPTION 'The dashboards schema requires the core schema, its owner role and its audit routines. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	-- Existence has its own IF: an expression that names a missing function fails.
	IF to_regprocedure('core.get_version()') IS NULL
		OR to_regclass('core.schema_versions') IS NULL THEN
		RAISE EXCEPTION 'The dashboards schema requires core version 1 or later, and core records no version. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

	IF core.get_version() < 1 THEN
		RAISE EXCEPTION 'The dashboards schema requires core version 1 or later, not %. Run the core scripts (database/postgresql/core) first.', core.get_version()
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
	IF to_regprocedure('dashboards.get_version()') IS NOT NULL THEN
		IF dashboards.get_version() NOT IN (0, 1) THEN
			RAISE EXCEPTION 'Script dashboards/00001-baseline.pgsql is out of order: the dashboards schema is at version %.', dashboards.get_version()
				USING ERRCODE = 'SV001';
		END IF;
	END IF;
END
$BODY$;


-- ====================================================================================================
-- Schema	:dashboards
-- ====================================================================================================
CREATE SCHEMA IF NOT EXISTS dashboards AUTHORIZATION goldbull_owner;
-- IF NOT EXISTS leaves the owner of an existing schema as it is.
ALTER SCHEMA dashboards OWNER TO goldbull_owner;
COMMENT ON SCHEMA dashboards
	IS 'Database objects of the dashboard store.';


-- ====================================================================================================
-- Function	:dashboards.get_version
-- Purpose	:The version of the dashboards schema: the highest script number recorded for it in core.schema_versions.
-- Usage	:Checked by the order guard of each dashboards script and by the store at host start.
-- Returns	:The version (INTEGER), 0 when no script is recorded.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION dashboards.get_version()
RETURNS INTEGER
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
	SELECT COALESCE(max(sv.version), 0) FROM core.schema_versions AS sv WHERE sv.schema_name = 'dashboards';
$BODY$;
COMMENT ON FUNCTION dashboards.get_version()
	IS 'The highest dashboards script number recorded in core.schema_versions, 0 when none is.';


-- ====================================================================================================
-- Table	:dashboards.dashboards
-- Purpose	:One row per dashboard. A deleted dashboard stays, inactive. Not hot-path: full audit conformance.
-- Columns:
-- 		tenant			- Keeps the applications that share the database apart
-- 		owner_issuer	- Issuer of the owner's subject
-- 		owner_subject	- The owner, as the issuer names them
-- 		definition		- The widgets and their settings, read and written whole
-- 		schema_version	- Format version of the definition
-- 		version			- Counts the saves; an update names the version it was made from
-- 		is_active		- FALSE once deleted
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS dashboards.dashboards (
	id				UUID		NOT NULL DEFAULT uuid_generate_v4(),
	tenant			TEXT		NOT NULL,
	owner_issuer	TEXT		NOT NULL,
	owner_subject	TEXT		NOT NULL,
	name			TEXT		NOT NULL,
	description		TEXT		NOT NULL,
	definition		JSONB		NOT NULL,
	schema_version	INTEGER		NOT NULL,
	version			BIGINT		NOT NULL DEFAULT 1,
	is_active		BOOLEAN		NOT NULL DEFAULT TRUE,
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_dashboards					PRIMARY KEY (id),
	CONSTRAINT chk_dashboards_tenant			CHECK (char_length(tenant) BETWEEN 1 AND 128),
	CONSTRAINT chk_dashboards_owner_issuer		CHECK (char_length(owner_issuer) BETWEEN 1 AND 512),
	CONSTRAINT chk_dashboards_owner_subject		CHECK (char_length(owner_subject) BETWEEN 1 AND 255),
	CONSTRAINT chk_dashboards_name				CHECK (char_length(name) BETWEEN 1 AND 200),
	CONSTRAINT chk_dashboards_description		CHECK (char_length(description) <= 2000),
	CONSTRAINT chk_dashboards_definition_object	CHECK (jsonb_typeof(definition) = 'object'),
	-- jsonb writes spaces that the sender did not, so this is far above what the application accepts.
	CONSTRAINT chk_dashboards_definition_size	CHECK (octet_length(definition::TEXT) <= 1048576),
	CONSTRAINT chk_dashboards_definition_widgets CHECK (
		CASE
			WHEN definition -> 'widgets' IS NULL THEN TRUE
			WHEN jsonb_typeof(definition -> 'widgets') = 'array' THEN jsonb_array_length(definition -> 'widgets') <= 50
			ELSE FALSE
		END),
	CONSTRAINT chk_dashboards_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_dashboards_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE dashboards.dashboards OWNER TO goldbull_owner;
COMMENT ON TABLE dashboards.dashboards
	IS 'Dashboards of each tenant with their owner and definition. Not hot-path.';

-- ====================================================================================================
-- Index	:idx_dashboards_owner
-- Purpose	:Serves the list of a user.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_dashboards_owner
	ON dashboards.dashboards (tenant, owner_issuer, owner_subject)
	WHERE is_active;
COMMENT ON INDEX dashboards.idx_dashboards_owner
	IS 'Serves the list of a user.';

-- ====================================================================================================
-- Trigger	:tr_dashboards_audit_columns
-- Purpose	:Updates updated_at and updated_by before a row is updated.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_dashboards_audit_columns
	BEFORE UPDATE ON dashboards.dashboards
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_dashboards_audit_columns ON dashboards.dashboards
	IS 'Updates updated_at and updated_by before a row is updated.';


-- ====================================================================================================
-- Table	:dashboards.dashboard_revisions
-- Purpose	:The last saved states of each dashboard. Append-only: rows are added and removed, never changed.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS dashboards.dashboard_revisions (
	dashboard_id	UUID		NOT NULL,
	version			BIGINT		NOT NULL,
	name			TEXT		NOT NULL,
	description		TEXT		NOT NULL,
	definition		JSONB		NOT NULL,
	schema_version	INTEGER		NOT NULL,
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_dashboard_revisions					PRIMARY KEY (dashboard_id, version),
	CONSTRAINT fk_dashboard_revisions_dashboard			FOREIGN KEY (dashboard_id) REFERENCES dashboards.dashboards (id) ON DELETE CASCADE,
	CONSTRAINT chk_dashboard_revisions_created_by_length	CHECK (char_length(created_by) <= 255)
);
ALTER TABLE dashboards.dashboard_revisions OWNER TO goldbull_owner;
COMMENT ON TABLE dashboards.dashboard_revisions
	IS 'The last saved states of each dashboard. Append-only.';


-- ====================================================================================================
-- Table	:dashboards.dashboard_shares
-- Purpose	:Who besides the owner may view or edit a dashboard. Shares to a user are kept but give no access,
-- 			 because a subject alone does not say which issuer it comes from.
-- Columns:
-- 		principal	- The role or user; empty for everyone
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS dashboards.dashboard_shares (
	dashboard_id	UUID		NOT NULL,
	principal_kind	TEXT		NOT NULL,
	principal		TEXT		NOT NULL,
	permission		TEXT		NOT NULL,
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_dashboard_shares					PRIMARY KEY (dashboard_id, principal_kind, principal),
	CONSTRAINT fk_dashboard_shares_dashboard		FOREIGN KEY (dashboard_id) REFERENCES dashboards.dashboards (id) ON DELETE CASCADE,
	CONSTRAINT chk_dashboard_shares_kind			CHECK (principal_kind IN ('user', 'role', 'everyone')),
	CONSTRAINT chk_dashboard_shares_principal		CHECK (
		CASE WHEN principal_kind = 'everyone' THEN principal = '' ELSE char_length(principal) BETWEEN 1 AND 256 END),
	CONSTRAINT chk_dashboard_shares_permission		CHECK (permission IN ('view', 'edit')),
	CONSTRAINT chk_dashboard_shares_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_dashboard_shares_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE dashboards.dashboard_shares OWNER TO goldbull_owner;
COMMENT ON TABLE dashboards.dashboard_shares
	IS 'Who besides the owner may view or edit a dashboard.';

-- ====================================================================================================
-- Trigger	:tr_dashboard_shares_audit_columns
-- Purpose	:Updates updated_at and updated_by before a row is updated.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_dashboard_shares_audit_columns
	BEFORE UPDATE ON dashboards.dashboard_shares
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_dashboard_shares_audit_columns ON dashboards.dashboard_shares
	IS 'Updates updated_at and updated_by before a row is updated.';


-- ====================================================================================================
-- Table	:dashboards.user_dashboard_settings
-- Purpose	:What one user set for a dashboard: favourite and default.
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS dashboards.user_dashboard_settings (
	tenant			TEXT		NOT NULL,
	user_issuer		TEXT		NOT NULL,
	user_subject	TEXT		NOT NULL,
	dashboard_id	UUID		NOT NULL,
	is_favorite		BOOLEAN		NOT NULL,
	is_default		BOOLEAN		NOT NULL,
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),

	CONSTRAINT pk_user_dashboard_settings				PRIMARY KEY (user_issuer, user_subject, dashboard_id),
	CONSTRAINT fk_user_dashboard_settings_dashboard		FOREIGN KEY (dashboard_id) REFERENCES dashboards.dashboards (id) ON DELETE CASCADE,
	CONSTRAINT chk_user_dashboard_settings_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_user_dashboard_settings_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE dashboards.user_dashboard_settings OWNER TO goldbull_owner;
COMMENT ON TABLE dashboards.user_dashboard_settings
	IS 'Favourite and default dashboard of each user.';

-- ====================================================================================================
-- Index	:uq_user_dashboard_settings_default
-- Purpose	:Allows one default per user in a tenant.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS uq_user_dashboard_settings_default
	ON dashboards.user_dashboard_settings (tenant, user_issuer, user_subject)
	WHERE is_default;
COMMENT ON INDEX dashboards.uq_user_dashboard_settings_default
	IS 'A user has at most one default dashboard in a tenant.';

-- ====================================================================================================
-- Index	:idx_user_dashboard_settings_dashboard
-- Purpose	:Serves the foreign key to the dashboard.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_user_dashboard_settings_dashboard
	ON dashboards.user_dashboard_settings (dashboard_id);
COMMENT ON INDEX dashboards.idx_user_dashboard_settings_dashboard
	IS 'Serves the foreign key to the dashboard.';

-- ====================================================================================================
-- Trigger	:tr_user_dashboard_settings_audit_columns
-- Purpose	:Updates updated_at and updated_by before a row is updated.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_user_dashboard_settings_audit_columns
	BEFORE UPDATE ON dashboards.user_dashboard_settings
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_user_dashboard_settings_audit_columns ON dashboards.user_dashboard_settings
	IS 'Updates updated_at and updated_by before a row is updated.';


-- ====================================================================================================
-- Function	:dashboards.fn_get_access
-- Purpose	:What the user may do with one dashboard of the tenant.
-- Parameters:
-- 		p_tenant			- Tenant of the application
-- 		p_user_issuer		- Issuer of the user's subject
-- 		p_user_subject		- The user
-- 		p_roles				- Roles of the user
-- 		p_is_administrator	- Whether the user manages every dashboard of the tenant
-- 		p_id				- The dashboard
-- Returns	:'owner' (also for an administrator), 'edit', 'view', or NULL for none, a deleted dashboard included.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION dashboards.fn_get_access(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID
)
RETURNS TEXT
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
	SELECT
		CASE
			WHEN p_is_administrator OR (d.owner_issuer = p_user_issuer AND d.owner_subject = p_user_subject) THEN 'owner'
			ELSE (
				SELECT CASE WHEN bool_or(s.permission = 'edit') THEN 'edit' WHEN count(*) > 0 THEN 'view' END
				FROM dashboards.dashboard_shares AS s
				WHERE s.dashboard_id = d.id
					AND (s.principal_kind = 'everyone' OR (s.principal_kind = 'role' AND s.principal = ANY(p_roles))))
		END
	FROM dashboards.dashboards AS d
	WHERE d.id = p_id AND d.tenant = p_tenant AND d.is_active;
$BODY$;
COMMENT ON FUNCTION dashboards.fn_get_access(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID)
	IS 'What the user may do with a dashboard: owner, edit, view, or NULL.';


-- ====================================================================================================
-- Procedure	:dashboards.sp_require_access
-- Purpose		:Raises DB002 unless the user has at least the access asked for.
-- Parameters:
-- 		p_needed	- 'view', 'edit' or 'owner'
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE dashboards.sp_require_access(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID,
	p_needed			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
DECLARE
	v_access	TEXT;
BEGIN
	v_access := dashboards.fn_get_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id);

	IF v_access IS NULL
		OR (p_needed = 'edit' AND v_access = 'view')
		OR (p_needed = 'owner' AND v_access <> 'owner') THEN
		RAISE EXCEPTION 'No such dashboard for this user.'
			USING ERRCODE = 'DB002';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE dashboards.sp_require_access(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID, TEXT)
	IS 'Raises DB002 unless the user has the access asked for.';


-- ====================================================================================================
-- Function	:dashboards.fn_list_dashboards
-- Purpose	:The dashboards the user owns or that are shared with them, ordered by name.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION dashboards.fn_list_dashboards(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN
)
RETURNS TABLE (
	id			UUID,
	name		TEXT,
	description	TEXT,
	version		BIGINT,
	is_owner	BOOLEAN,
	permission	TEXT,
	is_favorite	BOOLEAN,
	is_default	BOOLEAN,
	updated_at	TIMESTAMPTZ,
	updated_by	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
#variable_conflict use_column
DECLARE
	v_keys		JSONB[];
	v_ids	UUID[];
BEGIN
	v_ids := ARRAY(
		SELECT d.id
		FROM dashboards.dashboards AS d
		WHERE d.tenant = p_tenant
			AND d.is_active
			AND (p_is_administrator
				OR (d.owner_issuer = p_user_issuer AND d.owner_subject = p_user_subject)
				OR EXISTS (
					SELECT 1
					FROM dashboards.dashboard_shares AS s
					WHERE s.dashboard_id = d.id
						AND (s.principal_kind = 'everyone' OR (s.principal_kind = 'role' AND s.principal = ANY(p_roles))))));

	IF cardinality(v_ids) = 0 THEN
		RETURN;
	END IF;

	v_keys := ARRAY(
SELECT jsonb_build_object('id', k.id) FROM unnest(v_ids) AS k(id));
	CALL core.sp_record_row_access_set('dashboards', 'dashboards', v_keys);

	RETURN QUERY
	SELECT
		d.id,
		d.name,
		d.description,
		d.version,
		d.owner_issuer = p_user_issuer AND d.owner_subject = p_user_subject,
		CASE a.access WHEN 'view' THEN 'view' ELSE 'edit' END,
		COALESCE(u.is_favorite, FALSE),
		COALESCE(u.is_default, FALSE),
		d.updated_at,
		d.updated_by
	FROM dashboards.dashboards AS d
	CROSS JOIN LATERAL (
		SELECT dashboards.fn_get_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, d.id) AS access) AS a
	LEFT JOIN dashboards.user_dashboard_settings AS u
		ON u.dashboard_id = d.id AND u.user_issuer = p_user_issuer AND u.user_subject = p_user_subject
	WHERE d.id = ANY(v_ids) AND a.access IS NOT NULL
	ORDER BY d.name, d.id;
END;
$BODY$;
COMMENT ON FUNCTION dashboards.fn_list_dashboards(TEXT, TEXT, TEXT, TEXT[], BOOLEAN)
	IS 'The dashboards the user may see, with the row access recorded.';


-- ====================================================================================================
-- Function	:dashboards.fn_get_dashboard
-- Purpose	:One dashboard the user may see, with its definition; no row otherwise.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION dashboards.fn_get_dashboard(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID
)
RETURNS TABLE (
	id				UUID,
	name			TEXT,
	description		TEXT,
	version			BIGINT,
	is_owner		BOOLEAN,
	permission		TEXT,
	is_favorite		BOOLEAN,
	is_default		BOOLEAN,
	updated_at		TIMESTAMPTZ,
	updated_by		TEXT,
	definition		TEXT,
	schema_version	INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
#variable_conflict use_column
DECLARE
	v_access	TEXT;
BEGIN
	v_access := dashboards.fn_get_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id);

	IF v_access IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('dashboards', 'dashboards', ARRAY[jsonb_build_object('id', p_id)]);

	RETURN QUERY
	SELECT
		d.id,
		d.name,
		d.description,
		d.version,
		d.owner_issuer = p_user_issuer AND d.owner_subject = p_user_subject,
		CASE v_access WHEN 'view' THEN 'view' ELSE 'edit' END,
		COALESCE(u.is_favorite, FALSE),
		COALESCE(u.is_default, FALSE),
		d.updated_at,
		d.updated_by,
		d.definition::TEXT,
		d.schema_version
	FROM dashboards.dashboards AS d
	LEFT JOIN dashboards.user_dashboard_settings AS u
		ON u.dashboard_id = d.id AND u.user_issuer = p_user_issuer AND u.user_subject = p_user_subject
	WHERE d.id = p_id;
END;
$BODY$;
COMMENT ON FUNCTION dashboards.fn_get_dashboard(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID)
	IS 'One dashboard the user may see, with the row access recorded.';


-- ====================================================================================================
-- Procedure	:dashboards.sp_create_dashboard
-- Purpose		:Creates a dashboard owned by the user, with its first revision.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE dashboards.sp_create_dashboard(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_name				TEXT,
	p_description		TEXT,
	p_definition		JSONB,
	p_schema_version	INTEGER,
	INOUT p_id			UUID DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
BEGIN
	PERFORM set_config('app.user', left(p_user_subject, 255), TRUE);

	INSERT INTO dashboards.dashboards (tenant, owner_issuer, owner_subject, name, description, definition, schema_version)
	VALUES (p_tenant, p_user_issuer, p_user_subject, p_name, p_description, p_definition, p_schema_version)
	RETURNING id INTO p_id;

	INSERT INTO dashboards.dashboard_revisions (dashboard_id, version, name, description, definition, schema_version)
	VALUES (p_id, 1, p_name, p_description, p_definition, p_schema_version);
END;
$BODY$;
COMMENT ON PROCEDURE dashboards.sp_create_dashboard(TEXT, TEXT, TEXT, TEXT, TEXT, JSONB, INTEGER, UUID)
	IS 'Creates a dashboard owned by the user.';


-- ====================================================================================================
-- Procedure	:dashboards.sp_update_dashboard
-- Purpose		:Replaces a dashboard that is still at the expected version, and keeps the last revisions.
-- Parameters:
-- 		p_expected_version	- Version the change was made from; DB001 when the dashboard has moved on
-- 		p_keep_revisions	- How many revisions to keep, the new one included
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE dashboards.sp_update_dashboard(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID,
	p_expected_version	BIGINT,
	p_name				TEXT,
	p_description		TEXT,
	p_definition		JSONB,
	p_schema_version	INTEGER,
	p_keep_revisions	INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
DECLARE
	v_version	BIGINT;
BEGIN
	CALL dashboards.sp_require_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id, 'edit');
	PERFORM set_config('app.user', left(p_user_subject, 255), TRUE);

	-- The version is tested again by the update itself, after a concurrent save commits.
	UPDATE dashboards.dashboards AS d
	SET name = p_name,
		description = p_description,
		definition = p_definition,
		schema_version = p_schema_version,
		version = d.version + 1
	WHERE d.id = p_id AND d.version = p_expected_version AND d.is_active
	RETURNING d.version INTO v_version;

	IF v_version IS NULL THEN
		RAISE EXCEPTION 'The dashboard changed since the version given.'
			USING ERRCODE = 'DB001';
	END IF;

	INSERT INTO dashboards.dashboard_revisions (dashboard_id, version, name, description, definition, schema_version)
	VALUES (p_id, v_version, p_name, p_description, p_definition, p_schema_version);

	DELETE FROM dashboards.dashboard_revisions AS r
	WHERE r.dashboard_id = p_id AND r.version <= v_version - GREATEST(p_keep_revisions, 1);
END;
$BODY$;
COMMENT ON PROCEDURE dashboards.sp_update_dashboard(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID, BIGINT, TEXT, TEXT, JSONB, INTEGER, INTEGER)
	IS 'Saves a dashboard the user may edit; DB001 on a stale version.';


-- ====================================================================================================
-- Procedure	:dashboards.sp_delete_dashboard
-- Purpose		:Marks a dashboard deleted. Only its owner or an administrator may.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE dashboards.sp_delete_dashboard(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
BEGIN
	CALL dashboards.sp_require_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id, 'owner');
	PERFORM set_config('app.user', left(p_user_subject, 255), TRUE);

	UPDATE dashboards.dashboards
	SET is_active = FALSE
	WHERE id = p_id;
END;
$BODY$;
COMMENT ON PROCEDURE dashboards.sp_delete_dashboard(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID)
	IS 'Marks a dashboard of the user deleted.';


-- ====================================================================================================
-- Function	:dashboards.fn_list_dashboard_shares
-- Purpose	:The shares of a dashboard, for its owner or an administrator.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION dashboards.fn_list_dashboard_shares(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID
)
RETURNS TABLE (
	principal_kind	TEXT,
	principal		TEXT,
	permission		TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
#variable_conflict use_column
DECLARE
	v_keys	JSONB[];
BEGIN
	CALL dashboards.sp_require_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id, 'owner');

	v_keys := ARRAY(

		SELECT jsonb_build_object('dashboard_id', s.dashboard_id, 'principal_kind', s.principal_kind, 'principal', s.principal)
		FROM dashboards.dashboard_shares AS s
		WHERE s.dashboard_id = p_id);
	CALL core.sp_record_row_access_set('dashboards', 'dashboard_shares', v_keys);

	RETURN QUERY
	SELECT s.principal_kind, NULLIF(s.principal, ''), s.permission
	FROM dashboards.dashboard_shares AS s
	WHERE s.dashboard_id = p_id
	ORDER BY s.principal_kind, s.principal;
END;
$BODY$;
COMMENT ON FUNCTION dashboards.fn_list_dashboard_shares(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID)
	IS 'The shares of a dashboard of the user, with the row access recorded.';


-- ====================================================================================================
-- Procedure	:dashboards.sp_set_dashboard_shares
-- Purpose		:Replaces all shares of a dashboard. Only its owner or an administrator may.
-- Parameters:
-- 		p_kinds, p_principals, p_permissions	- One entry per share; the principal of everyone is NULL
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE dashboards.sp_set_dashboard_shares(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID,
	p_kinds				TEXT[],
	p_principals		TEXT[],
	p_permissions		TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
BEGIN
	CALL dashboards.sp_require_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id, 'owner');
	PERFORM set_config('app.user', left(p_user_subject, 255), TRUE);

	-- Two replacements of one dashboard would otherwise add the same share twice.
	PERFORM 1 FROM dashboards.dashboards AS d WHERE d.id = p_id FOR NO KEY UPDATE;

	DELETE FROM dashboards.dashboard_shares AS s
	WHERE s.dashboard_id = p_id;

	INSERT INTO dashboards.dashboard_shares (dashboard_id, principal_kind, principal, permission)
	SELECT p_id, n.kind, COALESCE(n.principal, ''), CASE WHEN bool_or(n.permission = 'edit') THEN 'edit' ELSE min(n.permission) END
	FROM unnest(p_kinds, p_principals, p_permissions) AS n(kind, principal, permission)
	GROUP BY n.kind, COALESCE(n.principal, '');
END;
$BODY$;
COMMENT ON PROCEDURE dashboards.sp_set_dashboard_shares(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID, TEXT[], TEXT[], TEXT[])
	IS 'Replaces the shares of a dashboard of the user.';


-- ====================================================================================================
-- Procedure	:dashboards.sp_set_dashboard_preference
-- Purpose		:Sets the user's favourite and default mark of a dashboard they may see. A new default replaces the old.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE dashboards.sp_set_dashboard_preference(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID,
	p_is_favorite		BOOLEAN,
	p_is_default		BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
BEGIN
	CALL dashboards.sp_require_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id, 'view');
	PERFORM set_config('app.user', left(p_user_subject, 255), TRUE);

	-- Two new defaults of one user would otherwise not see each other.
	PERFORM pg_advisory_xact_lock(hashtextextended(jsonb_build_array('dashboards.preference', p_tenant, p_user_issuer, p_user_subject)::TEXT, 0));

	IF p_is_default THEN
		UPDATE dashboards.user_dashboard_settings AS u
		SET is_default = FALSE
		WHERE u.tenant = p_tenant
			AND u.user_issuer = p_user_issuer
			AND u.user_subject = p_user_subject
			AND u.is_default
			AND u.dashboard_id <> p_id;
	END IF;

	INSERT INTO dashboards.user_dashboard_settings (tenant, user_issuer, user_subject, dashboard_id, is_favorite, is_default)
	VALUES (p_tenant, p_user_issuer, p_user_subject, p_id, p_is_favorite, p_is_default)
	ON CONFLICT (user_issuer, user_subject, dashboard_id) DO UPDATE SET
		is_favorite = EXCLUDED.is_favorite,
		is_default = EXCLUDED.is_default;
END;
$BODY$;
COMMENT ON PROCEDURE dashboards.sp_set_dashboard_preference(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID, BOOLEAN, BOOLEAN)
	IS 'Sets the favourite and default mark of the user for a dashboard.';


-- ====================================================================================================
-- Function	:dashboards.fn_list_dashboard_revisions
-- Purpose	:The kept revisions of a dashboard the user may see, newest first.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION dashboards.fn_list_dashboard_revisions(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID
)
RETURNS TABLE (
	version		BIGINT,
	created_at	TIMESTAMPTZ,
	created_by	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
#variable_conflict use_column
DECLARE
	v_keys	JSONB[];
BEGIN
	CALL dashboards.sp_require_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id, 'view');

	v_keys := ARRAY(

		SELECT jsonb_build_object('dashboard_id', r.dashboard_id, 'version', r.version)
		FROM dashboards.dashboard_revisions AS r
		WHERE r.dashboard_id = p_id);
	CALL core.sp_record_row_access_set('dashboards', 'dashboard_revisions', v_keys);

	RETURN QUERY
	SELECT r.version, r.created_at, r.created_by
	FROM dashboards.dashboard_revisions AS r
	WHERE r.dashboard_id = p_id
	ORDER BY r.version DESC;
END;
$BODY$;
COMMENT ON FUNCTION dashboards.fn_list_dashboard_revisions(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID)
	IS 'The kept revisions of a dashboard, with the row access recorded.';


-- ====================================================================================================
-- Function	:dashboards.fn_get_dashboard_revision
-- Purpose	:One kept revision of a dashboard the user may see; no row otherwise.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION dashboards.fn_get_dashboard_revision(
	p_tenant			TEXT,
	p_user_issuer		TEXT,
	p_user_subject		TEXT,
	p_roles				TEXT[],
	p_is_administrator	BOOLEAN,
	p_id				UUID,
	p_version			BIGINT
)
RETURNS TABLE (
	name			TEXT,
	description		TEXT,
	definition		TEXT,
	schema_version	INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = dashboards, pg_temp
AS $BODY$
#variable_conflict use_column
DECLARE
	v_keys	JSONB[];
BEGIN
	IF dashboards.fn_get_access(p_tenant, p_user_issuer, p_user_subject, p_roles, p_is_administrator, p_id) IS NULL THEN
		RETURN;
	END IF;

	v_keys := ARRAY(

		SELECT jsonb_build_object('dashboard_id', r.dashboard_id, 'version', r.version)
		FROM dashboards.dashboard_revisions AS r
		WHERE r.dashboard_id = p_id AND r.version = p_version);
	CALL core.sp_record_row_access_set('dashboards', 'dashboard_revisions', v_keys);

	RETURN QUERY
	SELECT r.name, r.description, r.definition::TEXT, r.schema_version
	FROM dashboards.dashboard_revisions AS r
	WHERE r.dashboard_id = p_id AND r.version = p_version;
END;
$BODY$;
COMMENT ON FUNCTION dashboards.fn_get_dashboard_revision(TEXT, TEXT, TEXT, TEXT[], BOOLEAN, UUID, BIGINT)
	IS 'One kept revision of a dashboard, with the row access recorded.';


-- ====================================================================================================
-- Ownership and privileges	:the dashboards routines
-- Purpose	:Gives every routine of the dashboards schema to goldbull_owner and revokes EXECUTE from PUBLIC on each
-- 			 SECURITY DEFINER routine. It grants it to nobody: the deployer grants EXECUTE to the application role. The
-- 			 only dynamic text is the catalog's own routine signature, never caller input.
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
			pg_catalog.pg_proc AS p
		WHERE
			p.pronamespace = 'dashboards'::REGNAMESPACE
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
VALUES ('dashboards', 1, '00001-baseline.pgsql')
ON CONFLICT DO NOTHING;
