-- ====================================================================================================
-- Workflow Schema - PostgreSQL Workflow Engine Storage Provider
-- Purpose:        First-party storage backend for GoldBull.Workflow: hubs, workflow instances, execution history, the
--                 workflow and step dispatch queues, approvals, run logs and the worker registry. Designed against the
--                 engine's own IWorkflowStore contract, not modeled on a third-party durable-execution storage
--                 provider's table shape.
-- Version:        2.25.0
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later (schema core, role
--                 goldbull_owner, core.get_actor(), core.update_audit_columns(), core.sp_record_row_access_set(...),
--                 core.get_version(), core.schema_versions and the uuid-ossp extension). Run it as a superuser, or as
--                 a role that is already a member of goldbull_owner and may create schemas in the database. Requires
--                 PostgreSQL 16 or later (primary keys of partitioned tables, DETACH PARTITION CONCURRENTLY).
-- Last Updated:   2026-12-16
-- ====================================================================================================

-- ====================================================================================================
-- Dependency Verification
-- ====================================================================================================
DO $BODY$
BEGIN
	IF current_setting('server_version_num')::INTEGER < 160000 THEN
		RAISE EXCEPTION 'The workflow schema requires PostgreSQL 16 or later.'
			USING ERRCODE = 'feature_not_supported';
	END IF;

	IF to_regnamespace('core') IS NULL
		OR to_regrole('goldbull_owner') IS NULL
		OR to_regprocedure('core.get_actor()') IS NULL
		OR to_regprocedure('core.update_audit_columns()') IS NULL
		OR to_regprocedure('core.sp_record_row_access_set(text,text,jsonb[],interval)') IS NULL
		OR to_regprocedure('public.uuid_generate_v4()') IS NULL THEN
		RAISE EXCEPTION 'The workflow schema requires the core schema, its owner role, audit routines and extensions. Run the core scripts (database/postgresql/core) first.'
			USING ERRCODE = 'SV002';
	END IF;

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
-- A newer schema is refused, because this script would replace its routines with older ones
DO $BODY$
BEGIN
	IF to_regprocedure('workflow.get_version()') IS NOT NULL THEN
		IF workflow.get_version() NOT IN (0, 1) THEN
			RAISE EXCEPTION 'Script workflow/00001-baseline.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
				USING ERRCODE = 'SV001';
		END IF;
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Schema	:workflow
-- Purpose	:Namespace for workflow-engine storage objects.
-- ====================================================================================================
CREATE SCHEMA IF NOT EXISTS workflow AUTHORIZATION goldbull_owner;
-- IF NOT EXISTS leaves the owner of an existing schema as it is.
ALTER SCHEMA workflow OWNER TO goldbull_owner;
COMMENT ON SCHEMA workflow
	IS 'Workflow engine storage: hubs, workflow instances, execution history, dispatch queues, approvals, run logs, and the worker registry.';

-- ====================================================================================================
-- Function	:workflow.get_version
-- Purpose	:The version of the workflow schema: the highest script number recorded for it in core.schema_versions.
-- Usage	:Checked by the order guard of each workflow script and by a client that needs a version. SECURITY DEFINER, so
-- 			 that a caller needs no right on core. It returns one number and no stored row, so it records no row access.
-- Returns	:The version (INTEGER), 0 when no script is recorded.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.get_version()
RETURNS INTEGER
LANGUAGE sql
STABLE
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
	SELECT COALESCE(max(sv.version), 0) FROM core.schema_versions AS sv WHERE sv.schema_name = 'workflow';
$BODY$;

COMMENT ON FUNCTION workflow.get_version()
	IS 'The highest workflow script number recorded in core.schema_versions, 0 when none is.';

-- ====================================================================================================
-- Hot-Path Runtime Tables
-- ====================================================================================================
-- These tables are exempt from the audit trigger and from row-access auditing on their runtime-dispatch path, as
-- listed under "Hot-Path Runtime Tables" in docs/dev/sql.md: workflow.instances, workflow.executions,
-- workflow.history, workflow.messages and workflow.step_messages. The engine's dispatch loop writes them at a rate an
-- order of magnitude above ordinary domain tables, and every field of theirs that a person or an API can read is also
-- reachable through a row-access-audited fn_* function (the query and dashboard surface, for example
-- fn_get_workflow_state and fn_query_workflows). They keep created_at and created_by and, where mutable, updated_by and
-- a domain-named "last updated" timestamp that every sp_* write routine sets itself: the audit trail is written by hand
-- instead of by trigger. workflow.hubs is not hot-path and keeps full conformance.

-- ====================================================================================================
-- Table	:workflow.hubs
-- Purpose	:Registry of hubs known to this database. Not hot-path — full audit conformance.
-- Columns:
-- 		id			- Primary key (UUID, auto-generated)
-- 		name		- Hub name, unique (TEXT, at most 255 characters)
-- 		created_at	- Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by	- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at	- Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by	- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_hubs						- Primary key on id
-- 		chk_hubs_name				- Ensures name is not empty
-- 		chk_hubs_name_length		- Limits name to 255 characters
-- 		chk_hubs_created_by_length	- Limits created_by to 255 characters
-- 		chk_hubs_updated_by_length	- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.hubs (
	id			UUID		NOT NULL DEFAULT uuid_generate_v4(),	-- Primary key
	name		TEXT		NOT NULL,								-- Hub name
	created_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Creation timestamp
	created_by	TEXT		NOT NULL DEFAULT core.get_actor(),		-- Created by (audit actor)
	updated_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Last update timestamp
	updated_by	TEXT		NOT NULL DEFAULT core.get_actor(),		-- Last updated by (audit actor)

	CONSTRAINT pk_hubs						PRIMARY KEY (id),
	CONSTRAINT chk_hubs_name				CHECK (length(name) > 0),
	CONSTRAINT chk_hubs_name_length			CHECK (char_length(name) <= 255),
	CONSTRAINT chk_hubs_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_hubs_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.hubs OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.hubs
	IS 'Registry of hubs known to this database.';
COMMENT ON COLUMN workflow.hubs.id
	IS 'Primary key.';
COMMENT ON COLUMN workflow.hubs.name
	IS 'Hub name, unique.';
COMMENT ON COLUMN workflow.hubs.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.hubs.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.hubs.updated_at
	IS 'Last update timestamp.';
COMMENT ON COLUMN workflow.hubs.updated_by
	IS 'Audit actor that last updated this row.';
COMMENT ON CONSTRAINT pk_hubs ON workflow.hubs
	IS 'Primary key on id.';
COMMENT ON CONSTRAINT chk_hubs_name ON workflow.hubs
	IS 'Ensures name is not an empty string.';
COMMENT ON CONSTRAINT chk_hubs_name_length ON workflow.hubs
	IS 'Limits name to 255 characters.';
COMMENT ON CONSTRAINT chk_hubs_created_by_length ON workflow.hubs
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_hubs_updated_by_length ON workflow.hubs
	IS 'Limits updated_by to 255 characters.';

-- ====================================================================================================
-- Index	:idx_hubs_name
-- Purpose	:Enforces one row per hub name; supports lookup by name.
-- ====================================================================================================
CREATE UNIQUE INDEX IF NOT EXISTS idx_hubs_name ON workflow.hubs (name);
COMMENT ON INDEX workflow.idx_hubs_name
	IS 'Enforces one row per hub name; supports lookup by name.';

-- ====================================================================================================
-- Trigger	:tr_hubs_audit_columns
-- Purpose	:Automatically updates audit columns (updated_at, updated_by) before row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_hubs_audit_columns
	BEFORE UPDATE ON workflow.hubs
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_hubs_audit_columns ON workflow.hubs
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:workflow.api_keys
-- Purpose	:Admin-issued API keys that authorize a caller against one hub's store-plane REST surface.
-- 			No foreign key to workflow.hubs/workflow.instances — its own registry, decoupled from task-hub
-- 			storage, so a deployment that never issues a dynamic key never touches this table at all. Not
-- 			hot-path — full audit conformance. sp_delete_hub still deactivates a deleted hub's keys by
-- 			hub_name, so a hub re-created under the same name never silently inherits a still-active one.
-- Columns:
-- 		id			- Primary key (UUID, auto-generated)
-- 		hub_name	- The hub this key authorizes; a key always authorizes exactly one hub (TEXT, at most 255 characters)
-- 		name		- Operator-facing label for the key (TEXT, at most 255 characters)
-- 		key_prefix	- 'wfk_' and the key's public id, the first 16 characters of the raw key, plaintext, for lookup and
-- 					  display only — no part of the secret, never used alone for authentication (TEXT, at most 16 characters)
-- 		key_digest	- HMAC-SHA3-256 of the hub name and the raw key, computed by the application under a pepper the
-- 					  database does not hold; the raw key never reaches the database (BYTEA, 32 bytes)
-- 		pepper_version - Version of the pepper key_digest was computed with (SMALLINT, at least 1)
-- 		scopes		- Space-delimited scopes this key grants, same shape as a configured static key's scope
-- 					  claim (TEXT, at most 500 characters)
-- 		is_active	- Whether this key still authenticates; revocation clears this rather than deleting the
-- 					  row (BOOLEAN, default TRUE)
-- 		created_at	- Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by	- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at	- Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by	- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_api_keys						- Primary key on id
-- 		chk_api_keys_hub_name			- Ensures hub_name is not empty
-- 		chk_api_keys_name				- Ensures name is not empty
-- 		chk_api_keys_key_prefix			- Ensures key_prefix is not empty
-- 		chk_api_keys_key_digest_length	- Ensures key_digest is 32 bytes
-- 		chk_api_keys_pepper_version		- Ensures pepper_version is positive
-- 		uq_api_keys_key_prefix			- Ensures no two keys share a public id
-- 		chk_api_keys_scopes				- Ensures scopes is not empty
-- 		chk_api_keys_hub_name_length	- Limits hub_name to 255 characters
-- 		chk_api_keys_name_length		- Limits name to 255 characters
-- 		chk_api_keys_key_prefix_length	- Limits key_prefix to 16 characters
-- 		chk_api_keys_scopes_length		- Limits scopes to 500 characters
-- 		chk_api_keys_created_by_length	- Limits created_by to 255 characters
-- 		chk_api_keys_updated_by_length	- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.api_keys (
	id				UUID		NOT NULL DEFAULT uuid_generate_v4(),	-- Primary key
	hub_name		TEXT		NOT NULL,								-- Hub this key authorizes
	name			TEXT		NOT NULL,								-- Operator-facing label
	key_prefix		TEXT		NOT NULL,								-- Plaintext lookup prefix
	key_digest		BYTEA		NOT NULL,								-- Peppered MAC of the hub name and the raw key
	pepper_version	SMALLINT	NOT NULL,								-- Version of the pepper behind key_digest
	scopes			TEXT		NOT NULL,								-- Space-delimited granted scopes
	is_active		BOOLEAN		NOT NULL DEFAULT TRUE,					-- Whether this key still authenticates
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),		-- Created by (audit actor)
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Last update timestamp
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),		-- Last updated by (audit actor)

	CONSTRAINT pk_api_keys						PRIMARY KEY (id),
	CONSTRAINT chk_api_keys_hub_name			CHECK (length(hub_name) > 0),
	CONSTRAINT chk_api_keys_name				CHECK (length(name) > 0),
	CONSTRAINT chk_api_keys_key_prefix			CHECK (length(key_prefix) > 0),
	CONSTRAINT chk_api_keys_key_digest_length	CHECK (octet_length(key_digest) = 32),
	CONSTRAINT chk_api_keys_pepper_version		CHECK (pepper_version > 0),
	CONSTRAINT uq_api_keys_key_prefix			UNIQUE (key_prefix),
	CONSTRAINT chk_api_keys_scopes				CHECK (length(scopes) > 0),
	CONSTRAINT chk_api_keys_hub_name_length		CHECK (char_length(hub_name) <= 255),
	CONSTRAINT chk_api_keys_name_length			CHECK (char_length(name) <= 255),
	CONSTRAINT chk_api_keys_key_prefix_length	CHECK (char_length(key_prefix) <= 16),
	CONSTRAINT chk_api_keys_scopes_length		CHECK (char_length(scopes) <= 500),
	CONSTRAINT chk_api_keys_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_api_keys_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.api_keys OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.api_keys
	IS 'Admin-issued API keys authorizing a caller against one hub''s store-plane REST surface. No foreign key to workflow.hubs/workflow.instances; sp_delete_hub deactivates a deleted hub''s keys by hub_name.';
COMMENT ON COLUMN workflow.api_keys.id
	IS 'Primary key.';
COMMENT ON COLUMN workflow.api_keys.hub_name
	IS 'The hub this key authorizes. A key always authorizes exactly one hub.';
COMMENT ON COLUMN workflow.api_keys.name
	IS 'Operator-facing label for the key.';
COMMENT ON COLUMN workflow.api_keys.key_prefix
	IS 'wfk_ and the key''s public id, the first 16 characters of the raw key, plaintext, for lookup and display only; holds no part of the secret and never authenticates alone.';
COMMENT ON COLUMN workflow.api_keys.key_digest
	IS 'HMAC-SHA3-256 of the hub name, a zero byte and the raw key, computed by the application under the pepper of pepper_version. The pepper is not in the database and the raw key never reaches it; the key is returned to the caller exactly once, at creation.';
COMMENT ON COLUMN workflow.api_keys.pepper_version
	IS 'Version of the application''s pepper that key_digest was computed with.';
COMMENT ON COLUMN workflow.api_keys.scopes
	IS 'Space-delimited scopes this key grants, the same shape as a configured static key''s scope claim.';
COMMENT ON COLUMN workflow.api_keys.is_active
	IS 'Whether this key still authenticates. Revocation clears this rather than deleting the row.';
COMMENT ON COLUMN workflow.api_keys.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.api_keys.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.api_keys.updated_at
	IS 'Last update timestamp.';
COMMENT ON COLUMN workflow.api_keys.updated_by
	IS 'Audit actor that last updated this row.';
COMMENT ON CONSTRAINT pk_api_keys ON workflow.api_keys
	IS 'Primary key on id.';
COMMENT ON CONSTRAINT chk_api_keys_hub_name ON workflow.api_keys
	IS 'Ensures hub_name is not an empty string.';
COMMENT ON CONSTRAINT chk_api_keys_name ON workflow.api_keys
	IS 'Ensures name is not an empty string.';
COMMENT ON CONSTRAINT chk_api_keys_key_prefix ON workflow.api_keys
	IS 'Ensures key_prefix is not an empty string.';
COMMENT ON CONSTRAINT chk_api_keys_key_digest_length ON workflow.api_keys
	IS 'Ensures key_digest is 32 bytes, the length of an HMAC-SHA3-256.';
COMMENT ON CONSTRAINT chk_api_keys_pepper_version ON workflow.api_keys
	IS 'Ensures pepper_version is positive.';
COMMENT ON CONSTRAINT uq_api_keys_key_prefix ON workflow.api_keys
	IS 'Ensures no two keys, of any hub, share a public id, so that a validation compares one row.';
COMMENT ON CONSTRAINT chk_api_keys_scopes ON workflow.api_keys
	IS 'Ensures scopes is not an empty string.';
COMMENT ON CONSTRAINT chk_api_keys_hub_name_length ON workflow.api_keys
	IS 'Limits hub_name to 255 characters.';
COMMENT ON CONSTRAINT chk_api_keys_name_length ON workflow.api_keys
	IS 'Limits name to 255 characters.';
COMMENT ON CONSTRAINT chk_api_keys_key_prefix_length ON workflow.api_keys
	IS 'Limits key_prefix to 16 characters.';
COMMENT ON CONSTRAINT chk_api_keys_scopes_length ON workflow.api_keys
	IS 'Limits scopes to 500 characters.';
COMMENT ON CONSTRAINT chk_api_keys_created_by_length ON workflow.api_keys
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_api_keys_updated_by_length ON workflow.api_keys
	IS 'Limits updated_by to 255 characters.';

-- ====================================================================================================
-- Index	:idx_api_keys_lookup
-- Purpose	:Serves the per-hub listing of active keys (fn_list_api_keys) as a prefix, and the lookup of fn_validate_api_key
-- 			by hub and key prefix beside uq_api_keys_key_prefix.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_api_keys_lookup ON workflow.api_keys (hub_name, key_prefix)
WHERE
	is_active = TRUE;
COMMENT ON INDEX workflow.idx_api_keys_lookup
	IS 'Serves the per-hub listing of active keys (fn_list_api_keys) as a prefix, and the lookup of fn_validate_api_key by hub and key prefix beside uq_api_keys_key_prefix.';

-- ====================================================================================================
-- Trigger	:tr_api_keys_audit_columns
-- Purpose	:Automatically updates audit columns (updated_at, updated_by) before row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_api_keys_audit_columns
	BEFORE UPDATE ON workflow.api_keys
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_api_keys_audit_columns ON workflow.api_keys
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:workflow.instances
-- Purpose	:One row per workflow (or entity) instance: identity, the pointer to its current execution,
-- 			and dispatch/lease bookkeeping. The single, globally-enforced source of truth for "which
-- 			execution is current" — workflow.executions carries no IS_LATEST flag (see header). Hot-path: exempt
-- 			from the audit trigger and row-access auditing (see "Hot-Path Runtime Tables" in docs/dev/sql.md).
-- Columns:
-- 		hub							- Hub name (TEXT, at most 255 characters)
-- 		instance_id					- Workflow instance ID; entity instances are addressed "@name@key" (TEXT, at most 255 characters)
-- 		current_execution_id		- The instance's current execution ID (TEXT, at most 255 characters)
-- 		current_execution_created_at- Creation time of the current execution; the partition-routing key for
-- 									  workflow.executions/workflow.history rows of this execution (TIMESTAMPTZ)
-- 		run_status					- The current execution's status, a WorkflowStatus name (TEXT)
-- 		is_entity					- Generated: TRUE when instance_id follows the "@name@key" entity convention (BOOLEAN)
-- 		is_hidden					- TRUE leaves the instance out of lists, counts, trends and recent runs unless asked
-- 									  for (BOOLEAN, default FALSE)
-- 		pending_at					- Earliest available_at among this instance's undelivered inbox messages, or NULL (TIMESTAMPTZ)
-- 		visible_at					- Explicitly-maintained claim-ordering column: NULL when not claimable, locked_until
-- 									  while the instance is leased (a message that arrives then does not move it), and
-- 									  otherwise when its pending work can be claimed (TIMESTAMPTZ). A necessary but
-- 									  not sufficient claim condition on its own — fn_claim_workflow also requires
-- 									  lock_token IS NULL or an expired locked_until
-- 		lock_token					- Fencing token of the current claim, or NULL if unclaimed (UUID)
-- 		locked_by					- Diagnostic identifier of the worker holding the claim, or NULL (TEXT, at most 255 characters)
-- 		locked_until				- Lease expiry of the current claim, or NULL if unclaimed (TIMESTAMPTZ)
-- 		dequeue_count				- Consecutive claims without a successful checkpoint releasing this instance:
-- 									  incremented by fn_claim_workflow, reset to 0 by a successful
-- 									  sp_checkpoint_workflow, decremented (floored at 0) by sp_release_workflow.
-- 									  A failure streak, not a lifetime total (INTEGER, default 0)
-- 		created_at					- Creation timestamp (TIMESTAMPTZ)
-- 		created_by					- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at					- Last update timestamp, set explicitly by sp_* routines (TIMESTAMPTZ)
-- 		updated_by					- Last updated by, the audit actor, set explicitly by sp_* routines (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_instances								- Primary key on (hub, instance_id)
-- 		chk_instances_instance_id					- Ensures instance_id is not empty and holds none of / \ % . or a control character
-- 												  (the portable subset of the id rule; the full rule is InstanceIdRule in code)
-- 		chk_instances_current_execution_id			- Ensures current_execution_id is not empty
-- 		chk_instances_run_status					- Limits run_status to the WorkflowStatus names
-- 		chk_instances_hub_length					- Limits hub to 255 characters
-- 		chk_instances_instance_id_length			- Limits instance_id to 255 characters
-- 		chk_instances_current_execution_id_length	- Limits current_execution_id to 255 characters
-- 		chk_instances_locked_by_length				- Limits locked_by to 255 characters
-- 		chk_instances_created_by_length				- Limits created_by to 255 characters
-- 		chk_instances_updated_by_length				- Limits updated_by to 255 characters
-- 		chk_instances_lease							- lock_token and locked_until are both set or both NULL
-- 		chk_instances_dequeue_count					- Ensures dequeue_count is not negative
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.instances (
	hub								TEXT		NOT NULL,							-- Hub name
	instance_id						TEXT		NOT NULL,							-- Workflow/entity instance ID
	current_execution_id			TEXT		NOT NULL,							-- Current execution ID
	current_execution_created_at	TIMESTAMPTZ	NOT NULL,							-- Current execution's creation time (partition-routing key)
	run_status						TEXT		NOT NULL,							-- Current execution's status
	is_entity						BOOLEAN		GENERATED ALWAYS AS (instance_id LIKE '@%@%') STORED,	-- Entity-addressing convention (reserved hook)
	is_hidden						BOOLEAN		NOT NULL DEFAULT FALSE,				-- Left out of lists unless asked for
	pending_at						TIMESTAMPTZ	NULL,								-- Earliest undelivered inbox message
	visible_at						TIMESTAMPTZ	NULL,								-- Explicitly-maintained claim ordering
	lock_token						UUID		NULL,								-- Fencing token of the current claim
	locked_by						TEXT		NULL,								-- Diagnostic worker identifier
	locked_until					TIMESTAMPTZ	NULL,								-- Lease expiry
	dequeue_count					INTEGER		NOT NULL DEFAULT 0,					-- Claim count
	created_at						TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by						TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)
	updated_at						TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last update timestamp (hand-written, no trigger)
	updated_by						TEXT		NOT NULL DEFAULT core.get_actor(),	-- Last updated by (audit actor)

	CONSTRAINT pk_instances									PRIMARY KEY (hub, instance_id),
	CONSTRAINT chk_instances_instance_id					CHECK (length(instance_id) > 0 AND instance_id !~ '[/\\%.\u0001-\u001f\u007f-\u009f]'),
	CONSTRAINT chk_instances_current_execution_id			CHECK (length(current_execution_id) > 0),
	CONSTRAINT chk_instances_run_status						CHECK (run_status IN ('Running', 'Completed', 'ContinuedAsNew', 'Failed', 'Canceled', 'Terminated', 'Pending', 'Suspended')),
	CONSTRAINT chk_instances_hub_length						CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_instances_instance_id_length				CHECK (char_length(instance_id) <= 255),
	CONSTRAINT chk_instances_current_execution_id_length	CHECK (char_length(current_execution_id) <= 255),
	CONSTRAINT chk_instances_locked_by_length				CHECK (char_length(locked_by) <= 255),
	CONSTRAINT chk_instances_created_by_length				CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_instances_updated_by_length				CHECK (char_length(updated_by) <= 255),
	CONSTRAINT chk_instances_lease							CHECK ((lock_token IS NULL) = (locked_until IS NULL)),
	CONSTRAINT chk_instances_dequeue_count					CHECK (dequeue_count >= 0)
)
-- Every claim, renewal and checkpoint updates this table: the free space keeps updates on their page, and the low
-- scale factors vacuum and analyze it after about 2% churn instead of the default 20% and 10%.
WITH (
	fillfactor = 80,
	autovacuum_vacuum_scale_factor = 0.02,
	autovacuum_vacuum_threshold = 25,
	autovacuum_analyze_scale_factor = 0.02
);
ALTER TABLE workflow.instances OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.instances
	IS 'One row per workflow/entity instance: identity, current-execution pointer, and dispatch/lease bookkeeping. Hot-path (see schema header) — exempt from the audit trigger and row-access auditing on the dispatch read path.';
COMMENT ON COLUMN workflow.instances.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.instances.instance_id
	IS 'Workflow instance ID; entities use the "@name@key" convention.';
COMMENT ON COLUMN workflow.instances.current_execution_id
	IS 'The instance''s current execution ID — the sole source of truth for "latest execution" (workflow.executions carries no IS_LATEST flag).';
COMMENT ON COLUMN workflow.instances.current_execution_created_at
	IS 'Creation time of the current execution; used to route to the correct workflow.executions/workflow.history partition.';
COMMENT ON COLUMN workflow.instances.run_status
	IS 'The current execution''s runtime status: a GoldBull.Workflow.WorkflowStatus member name, stored and read back with no translation.';
COMMENT ON COLUMN workflow.instances.is_entity
	IS 'Generated column: TRUE when instance_id follows the "@name@key" Durable Entities addressing convention.';
COMMENT ON COLUMN workflow.instances.is_hidden
	IS 'TRUE leaves the instance out of lists, counts, trends and recent runs unless the caller asks for hidden instances; reads by instance ID and of an instance''s children return it either way. Set when the instance is created or replaced.';
COMMENT ON COLUMN workflow.instances.pending_at
	IS 'Earliest available_at among this instance''s undelivered workflow.messages rows, or NULL if none.';
COMMENT ON COLUMN workflow.instances.visible_at
	IS 'Explicitly-maintained claim-ordering column: the lease expiry while the instance is leased, otherwise when its pending work can be claimed. Not a generated GREATEST() expression — that would misvalue "locked with an empty inbox". NULL when the instance is not currently claimable.';
COMMENT ON COLUMN workflow.instances.lock_token
	IS 'Fencing token of the current claim, or NULL if unclaimed. Every subsequent call against a claim must present this value.';
COMMENT ON COLUMN workflow.instances.locked_by
	IS 'Diagnostic-only identifier of the worker holding the current claim.';
COMMENT ON COLUMN workflow.instances.locked_until
	IS 'Lease expiry of the current claim. Once past, the instance becomes reclaimable by another worker via the normal visible_at scan — no separate expired-lease sweep is required.';
COMMENT ON COLUMN workflow.instances.dequeue_count
	IS 'Consecutive claims without a successful checkpoint: fn_claim_workflow increments it, a successful sp_checkpoint_workflow resets it to 0, sp_release_workflow decrements it (floored at 0). A failure streak, not a lifetime total.';
COMMENT ON COLUMN workflow.instances.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.instances.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.instances.updated_at
	IS 'Last update timestamp, set explicitly by every sp_* write routine (hot-path table; no BEFORE UPDATE trigger).';
COMMENT ON COLUMN workflow.instances.updated_by
	IS 'Audit actor that last updated this row, set explicitly by every sp_* write routine.';
COMMENT ON CONSTRAINT pk_instances ON workflow.instances
	IS 'Primary key on (hub, instance_id).';
COMMENT ON CONSTRAINT chk_instances_instance_id ON workflow.instances
	IS 'Ensures instance_id is not empty and holds none of / \ % . or a control character: the portable subset of the id rule, whose full form (letters, marks, digits and - _ : @ only) InstanceIdRule enforces in code.';
COMMENT ON CONSTRAINT chk_instances_current_execution_id ON workflow.instances
	IS 'Ensures current_execution_id is not an empty string.';
COMMENT ON CONSTRAINT chk_instances_run_status ON workflow.instances
	IS 'Limits run_status to the WorkflowStatus names.';
COMMENT ON CONSTRAINT chk_instances_hub_length ON workflow.instances
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_instances_instance_id_length ON workflow.instances
	IS 'Limits instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_instances_current_execution_id_length ON workflow.instances
	IS 'Limits current_execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_instances_locked_by_length ON workflow.instances
	IS 'Limits locked_by to 255 characters.';
COMMENT ON CONSTRAINT chk_instances_created_by_length ON workflow.instances
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_instances_updated_by_length ON workflow.instances
	IS 'Limits updated_by to 255 characters.';
COMMENT ON CONSTRAINT chk_instances_lease ON workflow.instances
	IS 'lock_token and locked_until are both set or both NULL, so no claim is left without an expiry.';
COMMENT ON CONSTRAINT chk_instances_dequeue_count ON workflow.instances
	IS 'Ensures dequeue_count is not negative.';

-- ====================================================================================================
-- Index	:idx_instances_ready_wf
-- Purpose	:Single-branch range scan for claiming the next ready workflow instance within a hub.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_instances_ready_wf ON workflow.instances (hub, visible_at)
WHERE
	visible_at IS NOT NULL AND is_entity = FALSE;
COMMENT ON INDEX workflow.idx_instances_ready_wf
	IS 'Single-branch range scan for claiming the next ready workflow instance within a hub.';

-- ====================================================================================================
-- Index	:idx_instances_ready_ent
-- Purpose	:Single-branch range scan for claiming the next ready entity instance within a hub, kept apart from
-- 			idx_instances_ready_wf so entity and workflow dispatch never share a scan.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_instances_ready_ent ON workflow.instances (hub, visible_at)
WHERE
	visible_at IS NOT NULL AND is_entity = TRUE;
COMMENT ON INDEX workflow.idx_instances_ready_ent
	IS 'Single-branch range scan for claiming the next ready entity instance within a hub, kept apart from idx_instances_ready_wf so entity and workflow dispatch never share a scan.';

-- ====================================================================================================
-- Index	:idx_instances_current_execution_created_at
-- Purpose	:Cross-hub range scan backing fn_list_droppable_partitions's and sp_purge_partition_instances's check of
-- 			every instances row whose current execution falls inside a candidate partition's bound range, and
-- 			sp_delete_headless_instances's read of the creation times no partition covers.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_instances_current_execution_created_at ON workflow.instances (current_execution_created_at);
COMMENT ON INDEX workflow.idx_instances_current_execution_created_at
	IS 'Cross-hub range scan backing fn_list_droppable_partitions''s and sp_purge_partition_instances''s check of every instances row whose current execution falls inside a candidate partition''s bound range, and sp_delete_headless_instances''s read of the creation times no partition covers — not partial, unlike idx_instances_ready_*, since the droppability check must find a blocking row regardless of its status/visibility/lock state, not only an idle one.';

-- ====================================================================================================
-- Index	:idx_instances_entities
-- Purpose	:The entities of a hub alone, in the byte order a prefix filter needs, so that listing, counting and
-- 			cleaning up entities do not read every instance of the hub.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_instances_entities ON workflow.instances (hub, instance_id text_pattern_ops)
WHERE
	is_entity;
COMMENT ON INDEX workflow.idx_instances_entities
	IS 'The entities of a hub alone, in the byte order a prefix filter needs (fn_query_entities, fn_count_entities, fn_list_entities_for_cleanup).';

-- ====================================================================================================
-- Index	:idx_instances_entities_order
-- Purpose	:The entities of a hub alone, in the instance_id order of the database's collation, which is the order
-- 			fn_query_entities and fn_list_entities_for_cleanup page in: without it a page reads past every
-- 			workflow instance whose ID sorts before the entities it returns. idx_instances_entities holds the byte
-- 			order, which serves a prefix filter but no ORDER BY.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_instances_entities_order ON workflow.instances (hub, instance_id)
WHERE
	is_entity;
COMMENT ON INDEX workflow.idx_instances_entities_order
	IS 'The entities of a hub alone, in the order fn_query_entities and fn_list_entities_for_cleanup page in.';

-- ====================================================================================================
-- Table	:workflow.executions
-- Purpose	:One row per workflow execution, mapping GoldBull.Workflow.WorkflowSnapshot 1:1. Partitioned
-- 			RANGE (execution_created_at), monthly, so bulk retention is DETACH PARTITION CONCURRENTLY + DROP
-- 			TABLE instead of a mass DELETE. Hot-path: exempt from the audit trigger and row-access auditing (see
-- 			"Hot-Path Runtime Tables" in docs/dev/sql.md).
-- Columns:
-- 		hub							- Hub name (TEXT, at most 255 characters)
-- 		instance_id					- Workflow instance ID (TEXT, at most 255 characters)
-- 		execution_id				- Execution ID (TEXT, at most 255 characters)
-- 		execution_created_at		- Execution creation time; partition key (TIMESTAMPTZ)
-- 		name						- Workflow type name (TEXT, at most 255 characters)
-- 		version						- Workflow type version (TEXT, at most 255 characters)
-- 		run_status					- Execution status, a WorkflowStatus name (TEXT)
-- 		input						- Serialized workflow input, opaque (TEXT)
-- 		output						- Serialized workflow output, opaque (TEXT)
-- 		custom_status				- Serialized custom status, opaque (TEXT)
-- 		failure_details				- Serialized failure details, opaque (TEXT)
-- 		tags						- Workflow tags (JSONB, default '{}')
-- 		parent_instance_id			- Logical reference to the parent workflow's instance ID, or NULL (TEXT, at most 255 characters)
-- 		parent_execution_id		- Logical reference to the parent workflow's execution ID, or NULL (TEXT, at most 255 characters)
-- 		parent_task_scheduled_id	- The parent's task-scheduled ID for this sub-workflow call, or NULL (INTEGER)
-- 		scheduled_start_time		- Deferred-start time, or NULL if started immediately (TIMESTAMPTZ)
-- 		completed_time				- Completion time, or NULL while running (TIMESTAMPTZ)
-- 		size_bytes					- Uncompressed state size, or NULL (BIGINT)
-- 		compressed_size_bytes		- Compressed state size, or NULL (BIGINT)
-- 		generation					- Executions this instance had before this one, or NULL (INTEGER)
-- 		created_at					- Row creation timestamp (TIMESTAMPTZ)
-- 		created_by					- Created by, the audit actor (TEXT, at most 255 characters)
-- 		last_updated_at				- Bumped on every checkpoint; resolves WorkflowEntityMetadata.LastModifiedTime (TIMESTAMPTZ)
-- 		updated_by					- Last updated by, the audit actor, set explicitly by sp_* routines (TEXT, at most 255 characters)
-- 		pending_events				- Names of the events the execution is waiting to receive: empty for none, NULL when
-- 									  not known (TEXT[])
-- 		is_hidden					- The hidden flag the instance had when this execution was created, which leaves the
-- 									  execution out of lists, counts, trends and recent runs unless asked (BOOLEAN,
-- 									  default FALSE)
-- 		is_entity					- Generated: TRUE when instance_id follows the "@name@key" entity convention (BOOLEAN)
-- Constraints:
-- 		pk_executions								- Primary key on (hub, instance_id, execution_id, execution_created_at)
-- 		chk_executions_name							- Ensures name is not empty
-- 		chk_executions_run_status					- Limits run_status to the WorkflowStatus names
-- 		chk_executions_hub_length					- Limits hub to 255 characters
-- 		chk_executions_instance_id_length			- Limits instance_id to 255 characters
-- 		chk_executions_execution_id_length			- Limits execution_id to 255 characters
-- 		chk_executions_name_length					- Limits name to 255 characters
-- 		chk_executions_version_length				- Limits version to 255 characters
-- 		chk_executions_parent_instance_id_length	- Limits parent_instance_id to 255 characters
-- 		chk_executions_parent_execution_id_length	- Limits parent_execution_id to 255 characters
-- 		chk_executions_created_by_length			- Limits created_by to 255 characters
-- 		chk_executions_updated_by_length			- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.executions (
	hub							TEXT		NOT NULL,							-- Hub name
	instance_id					TEXT		NOT NULL,							-- Workflow instance ID
	execution_id				TEXT		NOT NULL,							-- Execution ID
	execution_created_at		TIMESTAMPTZ	NOT NULL,							-- Execution creation time (partition key)
	name						TEXT		NOT NULL,							-- Workflow type name
	version						TEXT		NOT NULL DEFAULT '',				-- Workflow type version
	run_status					TEXT		NOT NULL,							-- Execution status
	input						TEXT		NULL,								-- Serialized input (opaque)
	output						TEXT		NULL,								-- Serialized output (opaque)
	custom_status				TEXT		NULL,								-- Serialized custom status (opaque)
	failure_details				TEXT		NULL,								-- Serialized failure details (opaque)
	tags						JSONB		NOT NULL DEFAULT '{}',				-- Workflow tags
	parent_instance_id			TEXT		NULL,								-- Parent instance ID (logical reference, no FK)
	parent_execution_id			TEXT		NULL,								-- Parent execution ID (logical reference, no FK)
	parent_task_scheduled_id	INTEGER		NULL,								-- Parent's task-scheduled ID for this call
	scheduled_start_time		TIMESTAMPTZ	NULL,								-- Deferred-start time
	completed_time				TIMESTAMPTZ	NULL,								-- Completion time
	size_bytes					BIGINT		NULL,								-- Uncompressed state size
	compressed_size_bytes		BIGINT		NULL,								-- Compressed state size
	generation					INTEGER		NULL,								-- Prior execution count for this instance
	created_at					TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Row creation timestamp
	created_by					TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)
	last_updated_at				TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Bumped every checkpoint (hot-path "updated_at")
	updated_by					TEXT		NOT NULL DEFAULT core.get_actor(),	-- Last updated by (audit actor)
	pending_events				TEXT[]		NULL,								-- Awaited event names
	is_hidden					BOOLEAN		NOT NULL DEFAULT FALSE,				-- Left out of lists unless asked for
	is_entity					BOOLEAN		GENERATED ALWAYS AS (instance_id LIKE '@%@%') STORED,	-- Entity-addressing convention

	CONSTRAINT pk_executions								PRIMARY KEY (hub, instance_id, execution_id, execution_created_at),
	CONSTRAINT chk_executions_name							CHECK (length(name) > 0),
	CONSTRAINT chk_executions_run_status					CHECK (run_status IN ('Running', 'Completed', 'ContinuedAsNew', 'Failed', 'Canceled', 'Terminated', 'Pending', 'Suspended')),
	CONSTRAINT chk_executions_hub_length					CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_executions_instance_id_length			CHECK (char_length(instance_id) <= 255),
	CONSTRAINT chk_executions_execution_id_length			CHECK (char_length(execution_id) <= 255),
	CONSTRAINT chk_executions_name_length					CHECK (char_length(name) <= 255),
	CONSTRAINT chk_executions_version_length				CHECK (char_length(version) <= 255),
	CONSTRAINT chk_executions_parent_instance_id_length		CHECK (char_length(parent_instance_id) <= 255),
	CONSTRAINT chk_executions_parent_execution_id_length	CHECK (char_length(parent_execution_id) <= 255),
	CONSTRAINT chk_executions_created_by_length				CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_executions_updated_by_length				CHECK (char_length(updated_by) <= 255)
) PARTITION BY RANGE (execution_created_at);
ALTER TABLE workflow.executions OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.executions
	IS 'One row per workflow execution, mapping GoldBull.Workflow.WorkflowSnapshot 1:1. Partitioned RANGE (execution_created_at), monthly. Hot-path (see schema header) — exempt from the audit trigger and row-access auditing on the dispatch read path.';
COMMENT ON COLUMN workflow.executions.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.executions.instance_id
	IS 'Workflow instance ID.';
COMMENT ON COLUMN workflow.executions.execution_id
	IS 'Execution ID.';
COMMENT ON COLUMN workflow.executions.execution_created_at
	IS 'Execution creation time; the partition key. Constant for the execution''s life.';
COMMENT ON COLUMN workflow.executions.name
	IS 'Workflow type name.';
COMMENT ON COLUMN workflow.executions.version
	IS 'Workflow type version.';
COMMENT ON COLUMN workflow.executions.run_status
	IS 'Execution status: a GoldBull.Workflow.WorkflowStatus member name, stored and read back with no translation. Renaming a member is a storage-format break.';
COMMENT ON COLUMN workflow.executions.input
	IS 'Serialized workflow input. Opaque — not guaranteed-valid JSON, never inspected by this schema.';
COMMENT ON COLUMN workflow.executions.output
	IS 'Serialized workflow output. Opaque.';
COMMENT ON COLUMN workflow.executions.custom_status
	IS 'Serialized custom status set by the workflow. Opaque.';
COMMENT ON COLUMN workflow.executions.failure_details
	IS 'Serialized failure details, when the execution failed. Opaque.';
COMMENT ON COLUMN workflow.executions.tags
	IS 'Workflow tags, genuinely ours-shaped — indexed via GIN for filtered queries.';
COMMENT ON COLUMN workflow.executions.parent_instance_id
	IS 'Logical reference to the parent workflow''s instance ID (NO FK — cross-partition), or NULL for a top-level workflow.';
COMMENT ON COLUMN workflow.executions.parent_execution_id
	IS 'Logical reference to the parent workflow''s execution ID (NO FK — cross-partition), or NULL for a top-level workflow.';
COMMENT ON COLUMN workflow.executions.parent_task_scheduled_id
	IS 'The parent workflow''s task-scheduled ID for this sub-workflow call, or NULL.';
COMMENT ON COLUMN workflow.executions.scheduled_start_time
	IS 'Deferred-start time requested at creation, or NULL if the execution started immediately.';
COMMENT ON COLUMN workflow.executions.completed_time
	IS 'Completion time, or NULL while the execution is still running.';
COMMENT ON COLUMN workflow.executions.size_bytes
	IS 'Uncompressed state size in bytes, or NULL if not tracked.';
COMMENT ON COLUMN workflow.executions.compressed_size_bytes
	IS 'Compressed state size in bytes, or NULL if not tracked.';
COMMENT ON COLUMN workflow.executions.generation
	IS 'How many executions this instance had before this one, bumped on every continue-as-new or rewind, or NULL if not tracked. Maps to GoldBull.Workflow.WorkflowSnapshot.Generation.';
COMMENT ON COLUMN workflow.executions.created_at
	IS 'Row creation timestamp.';
COMMENT ON COLUMN workflow.executions.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.executions.last_updated_at
	IS 'Bumped on every checkpoint (hot-path table''s "updated_at", domain-named since this is what WorkflowEntityMetadata.LastModifiedTime resolves to). Set explicitly by sp_* routines; no BEFORE UPDATE trigger.';
COMMENT ON COLUMN workflow.executions.updated_by
	IS 'Audit actor that last updated this row, set explicitly by every sp_* write routine.';
COMMENT ON COLUMN workflow.executions.pending_events
	IS 'Names of the events the execution is waiting to receive, as the last checkpoint published them. Empty for none; NULL when not known, such as before the first turn or after a checkpoint that published none. Maps to GoldBull.Workflow.WorkflowSnapshot.PendingEvents.';
COMMENT ON COLUMN workflow.executions.is_hidden
	IS 'The hidden flag of the instance when this execution was created, kept so that an earlier hidden run stays hidden after its instance ID is used again by a visible one. Lists, counts, trends and recent runs filter on it.';
COMMENT ON COLUMN workflow.executions.is_entity
	IS 'Generated column: TRUE when instance_id follows the "@name@key" Durable Entities addressing convention, the expression of workflow.instances.is_entity, so that a list can leave entity executions out of the index it reads.';
COMMENT ON CONSTRAINT pk_executions ON workflow.executions
	IS 'Primary key on (hub, instance_id, execution_id, execution_created_at). execution_created_at trails so each partition''s local index leads with the hot replay filter columns. Uniqueness of (hub, instance_id, execution_id) across partitions is not enforced by this PK alone — sound because execution_created_at is functionally determined by the engine-minted execution_id.';
COMMENT ON CONSTRAINT chk_executions_name ON workflow.executions
	IS 'Ensures name is not an empty string.';
COMMENT ON CONSTRAINT chk_executions_run_status ON workflow.executions
	IS 'Limits run_status to the WorkflowStatus names.';
COMMENT ON CONSTRAINT chk_executions_hub_length ON workflow.executions
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_instance_id_length ON workflow.executions
	IS 'Limits instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_execution_id_length ON workflow.executions
	IS 'Limits execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_name_length ON workflow.executions
	IS 'Limits name to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_version_length ON workflow.executions
	IS 'Limits version to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_parent_instance_id_length ON workflow.executions
	IS 'Limits parent_instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_parent_execution_id_length ON workflow.executions
	IS 'Limits parent_execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_created_by_length ON workflow.executions
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_executions_updated_by_length ON workflow.executions
	IS 'Limits updated_by to 255 characters.';

-- ====================================================================================================
-- Index	:idx_executions_status
-- Purpose	:Supports status-filtered, time-ranged queries (fn_query_workflows).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_status ON workflow.executions (hub, run_status, execution_created_at);
COMMENT ON INDEX workflow.idx_executions_status
	IS 'Supports status-filtered, time-ranged queries (fn_query_workflows).';

-- ====================================================================================================
-- Index	:idx_executions_listing
-- Purpose	:Leads with (hub, execution_created_at, instance_id, execution_id), the exact order fn_query_workflows'
-- 			keyset pagination filters and sorts by, so an unfiltered (or status/tag-only-filtered) listing page can be
-- 			satisfied by an index scan instead of a sequential scan of the partition.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_listing ON workflow.executions (hub, execution_created_at, instance_id, execution_id);
COMMENT ON INDEX workflow.idx_executions_listing
	IS 'Leads with (hub, execution_created_at, instance_id, execution_id), the exact order fn_query_workflows'' keyset pagination filters and sorts by, so an unfiltered (or status/tag-only-filtered) listing page can be satisfied by an index scan instead of a sequential scan of the partition.';

-- ====================================================================================================
-- Index	:idx_executions_listing_visible
-- Purpose	:The order of idx_executions_listing over the visible, non-entity executions only, so that a default list
-- 			does not read past the hidden ones, which sub-workflows are unless asked otherwise, nor past entity
-- 			executions, which pile up as one per committed batch. A list that includes entities, or hidden
-- 			instances, cannot use it and can read past the ones left out.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_listing_visible ON workflow.executions (hub, execution_created_at, instance_id, execution_id)
WHERE
	NOT is_hidden AND NOT is_entity;
COMMENT ON INDEX workflow.idx_executions_listing_visible
	IS 'The keyset order of fn_query_workflows over the visible executions that are not entities, so that a default list, count or trend does not read past hidden or entity ones. Used only where the plan knows neither are asked for, hence the plan_cache_mode of those routines.';

-- ====================================================================================================
-- Index	:idx_executions_tags
-- Purpose	:GIN index supporting tag-filtered queries.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_tags ON workflow.executions USING GIN (tags);
COMMENT ON INDEX workflow.idx_executions_tags
	IS 'GIN index supporting tag-filtered queries.';

-- ====================================================================================================
-- Index	:idx_executions_name
-- Purpose	:Supports fn_query_workflows/fn_count_workflows's name-prefix filter. text_pattern_ops, not the default
-- 			opclass, is load-bearing here.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_name ON workflow.executions (hub, name text_pattern_ops);
COMMENT ON INDEX workflow.idx_executions_name
	IS 'Supports fn_query_workflows/fn_count_workflows''s name-prefix filter. text_pattern_ops, not the default opclass, is load-bearing here: starts_with(name, p_name_prefix) only rewrites into an indexable (~>=~, ~<~) range scan against a pattern-ops index under this database''s default (non-C) collation — verified with EXPLAIN against a scratch instance before adding this; a plain-opclass index on name is a no-op for this predicate and would only ever satisfy an exact-match name filter, which no query here issues.';

-- ====================================================================================================
-- Index	:idx_executions_instance_id_prefix
-- Purpose	:Supports the instance-id-prefix filter of fn_query_workflows/fn_count_workflows, the same way
-- 			idx_executions_name supports the name-prefix filter.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_instance_id_prefix ON workflow.executions (hub, instance_id text_pattern_ops);
COMMENT ON INDEX workflow.idx_executions_instance_id_prefix
	IS 'Supports the instance-id-prefix filter of fn_query_workflows/fn_count_workflows, the same way idx_executions_name supports the name-prefix filter: text_pattern_ops turns starts_with() into an index range scan under a non-C collation. Equality on instance_id is served by it too, and by the leading columns of pk_executions.';

-- ====================================================================================================
-- Index	:idx_executions_completed_time
-- Purpose	:Supports completion-time ranges.
-- Note	:Building this on an existing deployment blocks writes to workflow.executions until the script finishes: a
-- 			partitioned table's index cannot be created CONCURRENTLY. Apply the script while workers are stopped.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_completed_time ON workflow.executions (hub, completed_time)
WHERE
	completed_time IS NOT NULL;
COMMENT ON INDEX workflow.idx_executions_completed_time
	IS 'Supports completion-time ranges: fn_get_workflow_trend''s completions and the completed-time filter of fn_query_workflows/fn_count_workflows. Partial, because a running execution has no completion time to find.';

-- ====================================================================================================
-- Index	:idx_executions_name_created_at
-- Purpose	:Supports fn_get_recent_runs.
-- Note	:Like idx_executions_completed_time, building this on an existing deployment blocks writes to workflow.executions.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_name_created_at ON workflow.executions (hub, name, execution_created_at, instance_id);
COMMENT ON INDEX workflow.idx_executions_name_created_at
	IS 'Supports fn_get_recent_runs: the executions of one name in creation order, read backwards so the newest come first and the scan stops at the limit.';

-- ====================================================================================================
-- Index	:idx_executions_name_created_at_visible
-- Purpose	:Supports fn_get_recent_runs when hidden instances are not asked for: a name that mostly or only hidden
-- 			instances use is not read through to find the visible ones.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_name_created_at_visible ON workflow.executions (hub, name, execution_created_at, instance_id)
WHERE
	NOT is_hidden;
COMMENT ON INDEX workflow.idx_executions_name_created_at_visible
	IS 'Supports fn_get_recent_runs when hidden instances are left out: the visible executions of one name in creation order.';

-- ====================================================================================================
-- Index	:idx_executions_parent
-- Purpose	:Supports fn_get_child_workflows.
-- Note	:Like idx_executions_completed_time, building this on an existing deployment blocks writes to workflow.executions.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_executions_parent ON workflow.executions (hub, parent_instance_id, parent_execution_id, execution_created_at, instance_id)
WHERE
	parent_instance_id IS NOT NULL;
COMMENT ON INDEX workflow.idx_executions_parent
	IS 'Supports fn_get_child_workflows: the child executions of one parent instance and execution. Partial, because most executions have no parent.';

-- ====================================================================================================
-- Table	:workflow.history
-- Purpose	:Append-only history events for an execution, in sequence order. Partitioned RANGE
-- 			(execution_created_at), monthly, matching workflow.executions. Hot-path: exempt from row-access
-- 			auditing (see "Hot-Path Runtime Tables" in docs/dev/sql.md); append-only, so there is no audit trigger to
-- 			exempt in the first place.
-- Columns:
-- 		hub						- Hub name (TEXT, at most 255 characters)
-- 		instance_id				- Workflow instance ID (TEXT, at most 255 characters)
-- 		execution_id			- Execution ID (TEXT, at most 255 characters)
-- 		sequence_number			- Position within the execution's history, caller-assigned (BIGINT)
-- 		execution_created_at	- Execution creation time; partition key (TIMESTAMPTZ)
-- 		payload					- Serialized HistoryEvent, opaque (TEXT)
-- 		created_at				- Row creation timestamp (TIMESTAMPTZ)
-- 		created_by				- Created by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_history						- Primary key on (hub, instance_id, execution_id, sequence_number, execution_created_at)
-- 		chk_history_hub_length			- Limits hub to 255 characters
-- 		chk_history_instance_id_length	- Limits instance_id to 255 characters
-- 		chk_history_execution_id_length	- Limits execution_id to 255 characters
-- 		chk_history_created_by_length	- Limits created_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.history (
	hub						TEXT		NOT NULL,							-- Hub name
	instance_id				TEXT		NOT NULL,							-- Workflow instance ID
	execution_id			TEXT		NOT NULL,							-- Execution ID
	sequence_number			BIGINT		NOT NULL,							-- Position within the execution's history
	execution_created_at	TIMESTAMPTZ	NOT NULL,							-- Execution creation time (partition key)
	payload					TEXT		NOT NULL,							-- Serialized HistoryEvent (opaque)
	created_at				TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Row creation timestamp
	created_by				TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)

	CONSTRAINT pk_history						PRIMARY KEY (hub, instance_id, execution_id, sequence_number, execution_created_at),
	CONSTRAINT chk_history_hub_length			CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_history_instance_id_length	CHECK (char_length(instance_id) <= 255),
	CONSTRAINT chk_history_execution_id_length	CHECK (char_length(execution_id) <= 255),
	CONSTRAINT chk_history_created_by_length	CHECK (char_length(created_by) <= 255)
) PARTITION BY RANGE (execution_created_at);
ALTER TABLE workflow.history OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.history
	IS 'Append-only history events for an execution, in sequence order. Partitioned RANGE (execution_created_at), monthly. NO update trigger — append-only. Hot-path (see schema header).';
COMMENT ON COLUMN workflow.history.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.history.instance_id
	IS 'Workflow instance ID.';
COMMENT ON COLUMN workflow.history.execution_id
	IS 'Execution ID.';
COMMENT ON COLUMN workflow.history.sequence_number
	IS 'Position within the execution''s history, caller-assigned and contiguous from the prior high-water mark. Lets sp_checkpoint_workflow insert idempotently on (instance_id, execution_id, sequence_number) so replaying the same checkpoint twice appends no new rows.';
COMMENT ON COLUMN workflow.history.execution_created_at
	IS 'Execution creation time; the partition key, constant for the execution''s life.';
COMMENT ON COLUMN workflow.history.payload
	IS 'Serialized HistoryEvent. Opaque — not guaranteed-valid JSON, never inspected by this schema.';
COMMENT ON COLUMN workflow.history.created_at
	IS 'Row creation timestamp.';
COMMENT ON COLUMN workflow.history.created_by
	IS 'Audit actor that created this row.';
COMMENT ON CONSTRAINT pk_history ON workflow.history
	IS 'Primary key, execution_created_at trailing so each partition''s local index leads with the hot replay query''s filter columns, ending in sequence_number replay order.';
COMMENT ON CONSTRAINT chk_history_hub_length ON workflow.history
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_history_instance_id_length ON workflow.history
	IS 'Limits instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_history_execution_id_length ON workflow.history
	IS 'Limits execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_history_created_by_length ON workflow.history
	IS 'Limits created_by to 255 characters.';

-- ====================================================================================================
-- Table	:workflow.messages
-- Purpose	:Inbox messages and timers for workflow/entity instances. A timer is simply a future
-- 			available_at — no separate table. Unpartitioned: high-churn, near-empty in steady state.
-- 			Hot-path: exempt from the audit trigger and row-access auditing (see "Hot-Path Runtime Tables" in
-- 			docs/dev/sql.md).
-- Columns:
-- 		hub					- Hub name (TEXT, at most 255 characters)
-- 		message_id			- Primary key, client/adapter-supplied (UUID)
-- 		message_sequence	- Insert order of the messages (BIGINT identity): orders the messages of one call,
-- 							  which share created_at
-- 		target_instance_id	- The instance this message is addressed to (TEXT, at most 255 characters)
-- 		payload				- Serialized TaskMessage, opaque (TEXT)
-- 		available_at		- When this message becomes deliverable; a future value is a timer (TIMESTAMPTZ)
-- 		created_at			- Row creation timestamp (TIMESTAMPTZ)
-- 		created_by			- Created by, the audit actor (TEXT, at most 255 characters)
-- 		approval_id			- Set only on the timeout message of an approval: the approval it
-- 							  times out (logical reference to workflow.approvals, no FK) (TEXT, at most 255 characters)
-- 		revives_terminal_instance	- Makes a 'Failed' instance claimable: a rewind (BOOLEAN, default FALSE)
-- 		revives_for_rerun	- Makes a 'Completed', 'Failed' or 'Terminated' instance claimable: a request to run
-- 							  again from a task (BOOLEAN, default FALSE)
-- Constraints:
-- 		pk_messages								- Primary key on (hub, message_id)
-- 		chk_messages_hub_length					- Limits hub to 255 characters
-- 		chk_messages_target_instance_id			- Ensures target_instance_id is not empty and holds none of / \ % . or a control character
-- 		chk_messages_target_instance_id_length	- Limits target_instance_id to 255 characters
-- 		chk_messages_created_by_length			- Limits created_by to 255 characters
-- 		chk_messages_approval_id_length			- Limits approval_id to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.messages (
	hub							TEXT		NOT NULL,								-- Hub name
	message_id					UUID		NOT NULL DEFAULT uuid_generate_v4(),	-- Primary key
	message_sequence			BIGINT		GENERATED ALWAYS AS IDENTITY,			-- Insert order
	target_instance_id			TEXT		NOT NULL,								-- Addressed instance
	payload						TEXT		NOT NULL,								-- Serialized TaskMessage (opaque)
	available_at				TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Delivery eligibility time
	created_at					TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Row creation timestamp
	created_by					TEXT		NOT NULL DEFAULT core.get_actor(),		-- Created by (audit actor)
	approval_id					TEXT		NULL,									-- Approval this message times out
	revives_terminal_instance	BOOLEAN		NOT NULL DEFAULT FALSE,					-- Revives a failed instance
	revives_for_rerun			BOOLEAN		NOT NULL DEFAULT FALSE,					-- Revives a finished instance

	CONSTRAINT pk_messages								PRIMARY KEY (hub, message_id),
	CONSTRAINT chk_messages_hub_length					CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_messages_target_instance_id			CHECK (length(target_instance_id) > 0 AND target_instance_id !~ '[/\\%.\u0001-\u001f\u007f-\u009f]'),
	CONSTRAINT chk_messages_target_instance_id_length	CHECK (char_length(target_instance_id) <= 255),
	CONSTRAINT chk_messages_created_by_length			CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_messages_approval_id_length			CHECK (char_length(approval_id) <= 255)
)
-- A queue: its rows are short-lived and rewritten often (the settings of workflow.instances).
WITH (
	fillfactor = 80,
	autovacuum_vacuum_scale_factor = 0.02,
	autovacuum_vacuum_threshold = 25,
	autovacuum_analyze_scale_factor = 0.02
);
ALTER TABLE workflow.messages OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.messages
	IS 'Inbox messages and timers for workflow/entity instances. Unpartitioned (high-churn, near-empty steady state). Hot-path (see schema header).';
COMMENT ON COLUMN workflow.messages.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.messages.message_id
	IS 'Primary key, supplied by the adapter.';
COMMENT ON COLUMN workflow.messages.message_sequence
	IS 'Insert order. The messages of one checkpoint or send are inserted in the order the call lists them and share created_at, so this column keeps that order.';
COMMENT ON COLUMN workflow.messages.target_instance_id
	IS 'The workflow/entity instance this message is addressed to.';
COMMENT ON COLUMN workflow.messages.payload
	IS 'Serialized TaskMessage. Opaque — not guaranteed-valid JSON, never inspected by this schema.';
COMMENT ON COLUMN workflow.messages.available_at
	IS 'When this message becomes deliverable. A future value implements a timer.';
COMMENT ON COLUMN workflow.messages.created_at
	IS 'Row creation timestamp.';
COMMENT ON COLUMN workflow.messages.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.messages.approval_id
	IS 'Set only on the timeout message of an approval, naming it: consuming such a message records the approval as timed out, and deciding or closing the approval first removes the message.';
COMMENT ON COLUMN workflow.messages.revives_terminal_instance
	IS 'TRUE on a message that makes a Failed instance claimable (a rewind). Kept with the message so that a revival which arrives while the instance is claimed is not lost when that claim checkpoints.';
COMMENT ON COLUMN workflow.messages.revives_for_rerun
	IS 'TRUE on a message that makes a Completed, Failed or Terminated instance claimable (a request to run again from a task). Kept with the message for the same reason as revives_terminal_instance.';
COMMENT ON CONSTRAINT pk_messages ON workflow.messages
	IS 'Primary key on (hub, message_id).';
COMMENT ON CONSTRAINT chk_messages_hub_length ON workflow.messages
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_messages_target_instance_id ON workflow.messages
	IS 'Ensures target_instance_id is not empty and holds none of / \ % . or a control character: the portable subset of the id rule, whose full form InstanceIdRule enforces in code.';
COMMENT ON CONSTRAINT chk_messages_target_instance_id_length ON workflow.messages
	IS 'Limits target_instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_messages_created_by_length ON workflow.messages
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_messages_approval_id_length ON workflow.messages
	IS 'Limits approval_id to 255 characters.';

-- ====================================================================================================
-- Index	:idx_messages_target
-- Purpose	:Supports fetching a claimed instance's deliverable inbox messages.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_messages_target ON workflow.messages (hub, target_instance_id, available_at);
COMMENT ON INDEX workflow.idx_messages_target
	IS 'Supports fetching a claimed instance''s deliverable inbox messages.';

-- ====================================================================================================
-- Table	:workflow.step_messages
-- Purpose	:Pending step invocations, with their own claim/lease columns (distinct from
-- 			workflow.instances', since a step message is claimed independently of its scheduling
-- 			workflow). Unpartitioned. Hot-path: exempt from the audit trigger and row-access auditing (see
-- 			"Hot-Path Runtime Tables" in docs/dev/sql.md).
-- Columns:
-- 		hub				- Hub name (TEXT, at most 255 characters)
-- 		message_id		- Primary key, client/adapter-supplied (UUID)
-- 		instance_id		- The scheduling workflow's instance ID (TEXT, at most 255 characters)
-- 		execution_id	- The scheduling workflow's execution ID (TEXT, at most 255 characters)
-- 		payload			- Serialized TaskMessage, opaque (TEXT)
-- 		lock_token		- Fencing token of the current claim, or NULL if unclaimed (UUID)
-- 		locked_by		- Diagnostic identifier of the worker holding the claim, or NULL (TEXT, at most 255 characters)
-- 		locked_until	- Lease expiry of the current claim, or NULL if unclaimed (TIMESTAMPTZ)
-- 		dequeue_count	- Number of times this message has been claimed (INTEGER, default 0)
-- 		available_at	- When this message becomes deliverable (TIMESTAMPTZ)
-- 		visible_at		- Explicitly-maintained claim-ordering column: available_at until claimed, then the lease
-- 						  expiry, mirroring workflow.instances.visible_at's design (TIMESTAMPTZ)
-- 		created_at		- Row creation timestamp (TIMESTAMPTZ)
-- 		created_by		- Created by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_step_messages						- Primary key on (hub, message_id)
-- 		chk_step_messages_hub_length			- Limits hub to 255 characters
-- 		chk_step_messages_instance_id_length	- Limits instance_id to 255 characters
-- 		chk_step_messages_execution_id_length	- Limits execution_id to 255 characters
-- 		chk_step_messages_locked_by_length		- Limits locked_by to 255 characters
-- 		chk_step_messages_created_by_length		- Limits created_by to 255 characters
-- 		chk_step_messages_lease					- lock_token and locked_until are both set or both NULL
-- 		chk_step_messages_dequeue_count			- Ensures dequeue_count is not negative
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.step_messages (
	hub				TEXT		NOT NULL,								-- Hub name
	message_id		UUID		NOT NULL DEFAULT uuid_generate_v4(),	-- Primary key
	instance_id		TEXT		NOT NULL,								-- Scheduling workflow's instance ID
	execution_id	TEXT		NOT NULL,								-- Scheduling workflow's execution ID
	payload			TEXT		NOT NULL,								-- Serialized TaskMessage (opaque)
	lock_token		UUID		NULL,									-- Fencing token of the current claim
	locked_by		TEXT		NULL,									-- Diagnostic worker identifier
	locked_until	TIMESTAMPTZ	NULL,									-- Lease expiry
	dequeue_count	INTEGER		NOT NULL DEFAULT 0,						-- Claim count
	available_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Delivery eligibility time
	visible_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Explicitly-maintained claim ordering
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Row creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),		-- Created by (audit actor)

	CONSTRAINT pk_step_messages							PRIMARY KEY (hub, message_id),
	CONSTRAINT chk_step_messages_hub_length				CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_step_messages_instance_id_length		CHECK (char_length(instance_id) <= 255),
	CONSTRAINT chk_step_messages_execution_id_length	CHECK (char_length(execution_id) <= 255),
	CONSTRAINT chk_step_messages_locked_by_length		CHECK (char_length(locked_by) <= 255),
	CONSTRAINT chk_step_messages_created_by_length		CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_step_messages_lease					CHECK ((lock_token IS NULL) = (locked_until IS NULL)),
	CONSTRAINT chk_step_messages_dequeue_count			CHECK (dequeue_count >= 0)
)
-- A queue: its rows are short-lived and rewritten often (the settings of workflow.instances).
WITH (
	fillfactor = 80,
	autovacuum_vacuum_scale_factor = 0.02,
	autovacuum_vacuum_threshold = 25,
	autovacuum_analyze_scale_factor = 0.02
);
ALTER TABLE workflow.step_messages OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.step_messages
	IS 'Pending step invocations with their own claim/lease columns. Unpartitioned. Hot-path (see schema header).';
COMMENT ON COLUMN workflow.step_messages.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.step_messages.message_id
	IS 'Primary key, supplied by the adapter.';
COMMENT ON COLUMN workflow.step_messages.instance_id
	IS 'The workflow instance that scheduled this step — where the response is routed.';
COMMENT ON COLUMN workflow.step_messages.execution_id
	IS 'The workflow execution that scheduled this step.';
COMMENT ON COLUMN workflow.step_messages.payload
	IS 'Serialized TaskMessage. Opaque — not guaranteed-valid JSON, never inspected by this schema.';
COMMENT ON COLUMN workflow.step_messages.lock_token
	IS 'Fencing token of the current claim, or NULL if unclaimed.';
COMMENT ON COLUMN workflow.step_messages.locked_by
	IS 'Diagnostic-only identifier of the worker holding the current claim.';
COMMENT ON COLUMN workflow.step_messages.locked_until
	IS 'Lease expiry of the current claim. Once past, visible_at already reflects reclaimability — no separate sweep required.';
COMMENT ON COLUMN workflow.step_messages.dequeue_count
	IS 'Number of times this message has been claimed.';
COMMENT ON COLUMN workflow.step_messages.available_at
	IS 'When this message becomes deliverable.';
COMMENT ON COLUMN workflow.step_messages.visible_at
	IS 'Explicitly-maintained claim-ordering column: available_at at insert, locked_until at claim time. Mirrors workflow.instances.visible_at''s design so a single-branch index scan covers both "never claimed" and "lease expired".';
COMMENT ON COLUMN workflow.step_messages.created_at
	IS 'Row creation timestamp.';
COMMENT ON COLUMN workflow.step_messages.created_by
	IS 'Audit actor that created this row.';
COMMENT ON CONSTRAINT pk_step_messages ON workflow.step_messages
	IS 'Primary key on (hub, message_id).';
COMMENT ON CONSTRAINT chk_step_messages_hub_length ON workflow.step_messages
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_step_messages_instance_id_length ON workflow.step_messages
	IS 'Limits instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_step_messages_execution_id_length ON workflow.step_messages
	IS 'Limits execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_step_messages_locked_by_length ON workflow.step_messages
	IS 'Limits locked_by to 255 characters.';
COMMENT ON CONSTRAINT chk_step_messages_created_by_length ON workflow.step_messages
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_step_messages_lease ON workflow.step_messages
	IS 'lock_token and locked_until are both set or both NULL, so no claim is left without an expiry.';
COMMENT ON CONSTRAINT chk_step_messages_dequeue_count ON workflow.step_messages
	IS 'Ensures dequeue_count is not negative.';

-- ====================================================================================================
-- Index	:idx_step_messages_visible
-- Purpose	:Single-branch range scan for claiming the next ready step message within a hub.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_visible ON workflow.step_messages (hub, visible_at);
COMMENT ON INDEX workflow.idx_step_messages_visible
	IS 'Single-branch range scan for claiming the next ready step message within a hub.';

-- ====================================================================================================
-- Index	:idx_step_messages_instance
-- Purpose	:Supports the several purge/cleanup paths that delete step messages by exact (hub, instance_id).
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_step_messages_instance ON workflow.step_messages (hub, instance_id);
COMMENT ON INDEX workflow.idx_step_messages_instance
	IS 'Supports the several purge/cleanup paths that delete step messages by exact (hub, instance_id) — this table carried only pk_step_messages and idx_step_messages_visible before, neither of which serves that predicate.';

-- ====================================================================================================
-- Approvals
-- ====================================================================================================
-- Written by the checkpoint and by a decision, both under the asking instance's row lock. Their rates follow
-- how often people are asked, not the dispatch loop, so neither table is hot-path: both keep full audit
-- conformance.

-- ====================================================================================================
-- Table	:workflow.approvals
-- Purpose	:One row per approval a workflow asked for: what was asked and what became of it. A row that is no
-- 			longer pending is kept until its instance is purged or replaced. Not hot-path — full audit
-- 			conformance.
-- Columns:
-- 		hub					- Hub name (TEXT, at most 255 characters)
-- 		approval_id			- Engine-minted approval ID, unique within a hub (TEXT, at most 255 characters)
-- 		instance_id			- The asking workflow's instance ID, logical reference (TEXT, at most 255 characters)
-- 		execution_id		- The asking execution; a decision is only good for this one (TEXT, at most 255 characters)
-- 		task_scheduled_id	- Sequence number of the request within that execution (INTEGER)
-- 		group_name			- Group asked to decide, of any length (TEXT)
-- 		description			- Everything an approver needs to decide (TEXT)
-- 		requested_at		- When the approval was asked for (TIMESTAMPTZ)
-- 		expires_at			- When the approval expires (TIMESTAMPTZ)
-- 		status				- Where it stands, a WorkflowApprovalStatus name (TEXT, default 'Pending')
-- 		reason				- Reason given with the decision, or NULL (TEXT)
-- 		decided_by			- Who decided, or NULL (TEXT)
-- 		completed_at		- When it stopped being pending, or NULL while it is (TIMESTAMPTZ)
-- 		created_at			- Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by			- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at			- Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by			- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_approvals						- Primary key on (hub, approval_id)
-- 		chk_approvals_approval_id			- Ensures approval_id is not empty
-- 		chk_approvals_instance_id			- Ensures instance_id is not empty and holds none of / \ % . or a control character
-- 		chk_approvals_execution_id			- Ensures execution_id is not empty
-- 		chk_approvals_group_name			- Ensures group_name is not empty
-- 		chk_approvals_denied_reason			- Ensures a denied approval carries a reason
-- 		chk_approvals_completed_at			- Ensures completed_at is set exactly when the approval is not pending
-- 		chk_approvals_status				- Limits status to the WorkflowApprovalStatus names
-- 		chk_approvals_hub_length			- Limits hub to 255 characters
-- 		chk_approvals_approval_id_length	- Limits approval_id to 255 characters
-- 		chk_approvals_instance_id_length	- Limits instance_id to 255 characters
-- 		chk_approvals_execution_id_length	- Limits execution_id to 255 characters
-- 		chk_approvals_created_by_length		- Limits created_by to 255 characters
-- 		chk_approvals_updated_by_length		- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.approvals (
	hub					TEXT		NOT NULL,							-- Hub name
	approval_id			TEXT		NOT NULL,							-- Approval ID
	instance_id			TEXT		NOT NULL,							-- Asking instance (logical reference, no FK)
	execution_id		TEXT		NOT NULL,							-- Asking execution
	task_scheduled_id	INTEGER		NOT NULL,							-- Request's sequence number
	group_name			TEXT		NOT NULL,							-- Group asked to decide
	description			TEXT		NOT NULL,							-- What the approver needs to know
	requested_at		TIMESTAMPTZ	NOT NULL,							-- When it was asked for
	expires_at			TIMESTAMPTZ	NOT NULL,							-- When it expires
	status				TEXT		NOT NULL DEFAULT 'Pending',			-- Where it stands
	reason				TEXT		NULL,								-- Reason given with the decision
	decided_by			TEXT		NULL,								-- Who decided
	completed_at		TIMESTAMPTZ	NULL,								-- When it stopped being pending
	created_at			TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by			TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)
	updated_at			TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last update timestamp
	updated_by			TEXT		NOT NULL DEFAULT core.get_actor(),	-- Last updated by (audit actor)

	CONSTRAINT pk_approvals							PRIMARY KEY (hub, approval_id),
	CONSTRAINT chk_approvals_approval_id			CHECK (length(approval_id) > 0),
	CONSTRAINT chk_approvals_instance_id			CHECK (length(instance_id) > 0 AND instance_id !~ '[/\\%.\u0001-\u001f\u007f-\u009f]'),
	CONSTRAINT chk_approvals_execution_id			CHECK (length(execution_id) > 0),
	CONSTRAINT chk_approvals_group_name				CHECK (length(group_name) > 0),
	CONSTRAINT chk_approvals_denied_reason			CHECK (status <> 'Denied' OR (reason IS NOT NULL AND length(btrim(reason)) > 0)),
	CONSTRAINT chk_approvals_completed_at			CHECK ((status = 'Pending') = (completed_at IS NULL)),
	CONSTRAINT chk_approvals_status					CHECK (status IN ('Pending', 'Approved', 'Denied', 'TimedOut', 'Closed')),
	CONSTRAINT chk_approvals_hub_length				CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_approvals_approval_id_length		CHECK (char_length(approval_id) <= 255),
	CONSTRAINT chk_approvals_instance_id_length		CHECK (char_length(instance_id) <= 255),
	CONSTRAINT chk_approvals_execution_id_length	CHECK (char_length(execution_id) <= 255),
	CONSTRAINT chk_approvals_created_by_length		CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_approvals_updated_by_length		CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.approvals OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.approvals
	IS 'One row per approval a workflow asked for: what was asked and what became of it. Kept until its instance is purged or replaced. Not hot-path.';
COMMENT ON COLUMN workflow.approvals.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.approvals.approval_id
	IS 'Engine-minted approval ID, unique within a hub; a decision names it.';
COMMENT ON COLUMN workflow.approvals.instance_id
	IS 'Logical reference to workflow.instances.instance_id (NO FK).';
COMMENT ON COLUMN workflow.approvals.execution_id
	IS 'The execution that asked. A decision is only good while this is still the instance''s current execution.';
COMMENT ON COLUMN workflow.approvals.task_scheduled_id
	IS 'Sequence number of the request within its execution, which the decision is matched to.';
COMMENT ON COLUMN workflow.approvals.group_name
	IS 'Group asked to decide. Filtered ignoring case.';
COMMENT ON COLUMN workflow.approvals.description
	IS 'Everything an approver needs to decide. Also recorded in history, so it must hold no secret.';
COMMENT ON COLUMN workflow.approvals.requested_at
	IS 'When the approval was asked for.';
COMMENT ON COLUMN workflow.approvals.expires_at
	IS 'When the approval expires.';
COMMENT ON COLUMN workflow.approvals.status
	IS 'Where the approval stands. Only a pending one accepts a decision, and none returns to pending.';
COMMENT ON COLUMN workflow.approvals.reason
	IS 'Reason given with the decision, or NULL. A denied approval always has one.';
COMMENT ON COLUMN workflow.approvals.decided_by
	IS 'Who decided, or NULL while pending, after an expiry or a close, or when the resolver named nobody.';
COMMENT ON COLUMN workflow.approvals.completed_at
	IS 'When the approval stopped being pending, or NULL while it is.';
COMMENT ON COLUMN workflow.approvals.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.approvals.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.approvals.updated_at
	IS 'Last update timestamp.';
COMMENT ON COLUMN workflow.approvals.updated_by
	IS 'Audit actor that last updated this row.';
COMMENT ON CONSTRAINT pk_approvals ON workflow.approvals
	IS 'Primary key on (hub, approval_id).';
COMMENT ON CONSTRAINT chk_approvals_approval_id ON workflow.approvals
	IS 'Ensures approval_id is not an empty string.';
COMMENT ON CONSTRAINT chk_approvals_instance_id ON workflow.approvals
	IS 'Ensures instance_id is not empty and holds none of / \ % . or a control character: the portable subset of the id rule, whose full form InstanceIdRule enforces in code.';
COMMENT ON CONSTRAINT chk_approvals_execution_id ON workflow.approvals
	IS 'Ensures execution_id is not an empty string.';
COMMENT ON CONSTRAINT chk_approvals_group_name ON workflow.approvals
	IS 'Ensures group_name is not an empty string.';
COMMENT ON CONSTRAINT chk_approvals_denied_reason ON workflow.approvals
	IS 'Ensures a denied approval carries a reason.';
COMMENT ON CONSTRAINT chk_approvals_completed_at ON workflow.approvals
	IS 'Ensures completed_at is set exactly when the approval is not pending.';
COMMENT ON CONSTRAINT chk_approvals_status ON workflow.approvals
	IS 'Limits status to the WorkflowApprovalStatus names.';
COMMENT ON CONSTRAINT chk_approvals_hub_length ON workflow.approvals
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_approvals_approval_id_length ON workflow.approvals
	IS 'Limits approval_id to 255 characters.';
COMMENT ON CONSTRAINT chk_approvals_instance_id_length ON workflow.approvals
	IS 'Limits instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_approvals_execution_id_length ON workflow.approvals
	IS 'Limits execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_approvals_created_by_length ON workflow.approvals
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_approvals_updated_by_length ON workflow.approvals
	IS 'Limits updated_by to 255 characters.';

-- ====================================================================================================
-- Index	:idx_approvals_requested_at
-- Purpose	:Supports fn_query_approvals' keyset pagination, oldest request first.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_approvals_requested_at ON workflow.approvals (hub, requested_at, approval_id);
COMMENT ON INDEX workflow.idx_approvals_requested_at
	IS 'Supports fn_query_approvals'' keyset pagination, oldest request first.';

-- ====================================================================================================
-- Index	:idx_approvals_pending
-- Purpose	:Supports listing what still waits for a decision without reading past every decided approval.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_approvals_pending ON workflow.approvals (hub, requested_at, approval_id)
WHERE
	status = 'Pending';
COMMENT ON INDEX workflow.idx_approvals_pending
	IS 'Supports listing what still waits for a decision without reading past every decided approval.';

-- ====================================================================================================
-- Index	:idx_approvals_instance_id
-- Purpose	:Supports the instance filter, closing an ending execution's approvals, and the purge paths.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_approvals_instance_id ON workflow.approvals (hub, instance_id);
COMMENT ON INDEX workflow.idx_approvals_instance_id
	IS 'Supports the instance filter, closing an ending execution''s approvals, and the purge paths.';

-- ====================================================================================================
-- Trigger	:tr_approvals_audit_columns
-- Purpose	:Automatically updates audit columns (updated_at, updated_by) before row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_approvals_audit_columns
	BEFORE UPDATE ON workflow.approvals
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_approvals_audit_columns ON workflow.approvals
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:workflow.approval_notices
-- Purpose	:What a gate still has to be told about approvals: one row per opening and per closing, removed
-- 			once the delivery is acknowledged. Claimed with a lease, as step messages are. Not hot-path —
-- 			full audit conformance.
-- Columns:
-- 		hub				- Hub name (TEXT, at most 255 characters)
-- 		notice_id		- Notice ID (UUID, auto-generated)
-- 		approval_id		- The approval the notice is about (TEXT, at most 255 characters)
-- 		kind			- What the gate has to be told, a WorkflowApprovalNoticeKind name (TEXT)
-- 		lock_token		- Fencing token of the current claim, or NULL if unclaimed (UUID)
-- 		locked_by		- Diagnostic identifier of the claiming dispatcher's store, or NULL (TEXT, at most 255 characters)
-- 		locked_until	- Lease expiry of the current claim, or NULL if unclaimed (TIMESTAMPTZ)
-- 		dequeue_count	- Number of times this notice has been claimed (INTEGER, default 0)
-- 		visible_at		- When the notice can next be claimed (TIMESTAMPTZ)
-- 		created_at		- Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by		- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at		- Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by		- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_approval_notices						- Primary key on (hub, notice_id)
-- 		fk_approval_notices_approval			- The notice's approval; removing the approval removes its notices
-- 		chk_approval_notices_kind				- Limits kind to the WorkflowApprovalNoticeKind names
-- 		chk_approval_notices_hub_length			- Limits hub to 255 characters
-- 		chk_approval_notices_approval_id_length	- Limits approval_id to 255 characters
-- 		chk_approval_notices_locked_by_length	- Limits locked_by to 255 characters
-- 		chk_approval_notices_created_by_length	- Limits created_by to 255 characters
-- 		chk_approval_notices_updated_by_length	- Limits updated_by to 255 characters
-- 		chk_approval_notices_lease				- lock_token and locked_until are both set or both NULL
-- 		chk_approval_notices_dequeue_count		- Ensures dequeue_count is not negative
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.approval_notices (
	hub				TEXT		NOT NULL,								-- Hub name
	notice_id		UUID		NOT NULL DEFAULT uuid_generate_v4(),	-- Notice ID
	approval_id		TEXT		NOT NULL,								-- Approval concerned
	kind			TEXT		NOT NULL,								-- What the gate has to be told
	lock_token		UUID		NULL,									-- Fencing token of the current claim
	locked_by		TEXT		NULL,									-- Diagnostic claimant identifier
	locked_until	TIMESTAMPTZ	NULL,									-- Lease expiry
	dequeue_count	INTEGER		NOT NULL DEFAULT 0,						-- Claim count
	visible_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- When it can next be claimed
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),		-- Created by (audit actor)
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,		-- Last update timestamp
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),		-- Last updated by (audit actor)

	CONSTRAINT pk_approval_notices						PRIMARY KEY (hub, notice_id),
	CONSTRAINT fk_approval_notices_approval				FOREIGN KEY (hub, approval_id) REFERENCES workflow.approvals (hub, approval_id) ON DELETE CASCADE,
	CONSTRAINT chk_approval_notices_kind				CHECK (kind IN ('Opened', 'Closed')),
	CONSTRAINT chk_approval_notices_hub_length			CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_approval_notices_approval_id_length	CHECK (char_length(approval_id) <= 255),
	CONSTRAINT chk_approval_notices_locked_by_length	CHECK (char_length(locked_by) <= 255),
	CONSTRAINT chk_approval_notices_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_approval_notices_updated_by_length	CHECK (char_length(updated_by) <= 255),
	CONSTRAINT chk_approval_notices_lease				CHECK ((lock_token IS NULL) = (locked_until IS NULL)),
	CONSTRAINT chk_approval_notices_dequeue_count		CHECK (dequeue_count >= 0)
)
-- A queue: its rows are short-lived and rewritten often (the settings of workflow.instances).
WITH (
	fillfactor = 80,
	autovacuum_vacuum_scale_factor = 0.02,
	autovacuum_vacuum_threshold = 25,
	autovacuum_analyze_scale_factor = 0.02
);
ALTER TABLE workflow.approval_notices OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.approval_notices
	IS 'Notices a gate still has to be told: one per approval opening and closing, removed once acknowledged. Not hot-path.';
COMMENT ON COLUMN workflow.approval_notices.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.approval_notices.notice_id
	IS 'Notice ID.';
COMMENT ON COLUMN workflow.approval_notices.approval_id
	IS 'The approval the notice is about.';
COMMENT ON COLUMN workflow.approval_notices.kind
	IS 'What the gate has to be told. A closing notice is not handed out while the opening one of its approval remains.';
COMMENT ON COLUMN workflow.approval_notices.lock_token
	IS 'Fencing token of the current claim, or NULL if unclaimed.';
COMMENT ON COLUMN workflow.approval_notices.locked_by
	IS 'Diagnostic-only identifier of the current claimant.';
COMMENT ON COLUMN workflow.approval_notices.locked_until
	IS 'Lease expiry of the current claim. Once past, visible_at already reflects reclaimability.';
COMMENT ON COLUMN workflow.approval_notices.dequeue_count
	IS 'Number of times this notice has been claimed.';
COMMENT ON COLUMN workflow.approval_notices.visible_at
	IS 'When the notice can next be claimed: when it was queued, its lease expiry, or the end of an abandon delay.';
COMMENT ON COLUMN workflow.approval_notices.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.approval_notices.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.approval_notices.updated_at
	IS 'Last update timestamp.';
COMMENT ON COLUMN workflow.approval_notices.updated_by
	IS 'Audit actor that last updated this row.';
COMMENT ON CONSTRAINT pk_approval_notices ON workflow.approval_notices
	IS 'Primary key on (hub, notice_id).';
COMMENT ON CONSTRAINT fk_approval_notices_approval ON workflow.approval_notices
	IS 'The notice''s approval. Cascades, so that purging an instance or deleting a hub leaves no notice behind.';
COMMENT ON CONSTRAINT chk_approval_notices_kind ON workflow.approval_notices
	IS 'Limits kind to the WorkflowApprovalNoticeKind names.';
COMMENT ON CONSTRAINT chk_approval_notices_hub_length ON workflow.approval_notices
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_approval_notices_approval_id_length ON workflow.approval_notices
	IS 'Limits approval_id to 255 characters.';
COMMENT ON CONSTRAINT chk_approval_notices_locked_by_length ON workflow.approval_notices
	IS 'Limits locked_by to 255 characters.';
COMMENT ON CONSTRAINT chk_approval_notices_created_by_length ON workflow.approval_notices
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_approval_notices_updated_by_length ON workflow.approval_notices
	IS 'Limits updated_by to 255 characters.';
COMMENT ON CONSTRAINT chk_approval_notices_lease ON workflow.approval_notices
	IS 'lock_token and locked_until are both set or both NULL, so no claim is left without an expiry.';
COMMENT ON CONSTRAINT chk_approval_notices_dequeue_count ON workflow.approval_notices
	IS 'Ensures dequeue_count is not negative.';

-- ====================================================================================================
-- Index	:idx_approval_notices_visible_at
-- Purpose	:Single-branch range scan for claiming the next waiting notice within a hub.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_approval_notices_visible_at ON workflow.approval_notices (hub, visible_at);
COMMENT ON INDEX workflow.idx_approval_notices_visible_at
	IS 'Single-branch range scan for claiming the next waiting notice within a hub.';

-- ====================================================================================================
-- Index	:idx_approval_notices_approval_id
-- Purpose	:Supports the foreign key's cascade and the check that holds a closing notice behind its opening one.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_approval_notices_approval_id ON workflow.approval_notices (hub, approval_id);
COMMENT ON INDEX workflow.idx_approval_notices_approval_id
	IS 'Supports the foreign key''s cascade and the check that holds a closing notice behind its opening one.';

-- ====================================================================================================
-- Trigger	:tr_approval_notices_audit_columns
-- Purpose	:Automatically updates audit columns (updated_at, updated_by) before row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_approval_notices_audit_columns
	BEFORE UPDATE ON workflow.approval_notices
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_approval_notices_audit_columns ON workflow.approval_notices
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:workflow.log_streams
-- Purpose	:One row per execution that has log entries: the highest sequence number handed out, and whether the
-- 			execution reached its entry limit. An append holds the row's lock until it commits, so one execution's
-- 			appends are serialized and its sequence numbers become readable in order. Not hot-path — full audit
-- 			conformance.
-- Columns:
-- 		hub						- Hub name (TEXT, at most 255 characters)
-- 		instance_id				- Workflow instance ID (TEXT, at most 255 characters)
-- 		execution_id			- Execution ID (TEXT, at most 255 characters)
-- 		execution_created_at	- The execution's creation time, which retention goes by (TIMESTAMPTZ)
-- 		last_sequence_number	- Highest sequence number handed out (BIGINT, default 0)
-- 		is_capped				- Whether the execution reached its entry limit (BOOLEAN, default FALSE)
-- 		created_at				- Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by				- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at				- Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by				- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_log_streams						- Primary key on (hub, instance_id, execution_id)
-- 		chk_log_streams_hub_length			- Limits hub to 255 characters
-- 		chk_log_streams_instance_id_length	- Limits instance_id to 255 characters
-- 		chk_log_streams_execution_id_length	- Limits execution_id to 255 characters
-- 		chk_log_streams_created_by_length	- Limits created_by to 255 characters
-- 		chk_log_streams_updated_by_length	- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.log_streams (
	hub						TEXT		NOT NULL,							-- Hub name
	instance_id				TEXT		NOT NULL,							-- Workflow instance ID
	execution_id			TEXT		NOT NULL,							-- Execution ID
	execution_created_at	TIMESTAMPTZ	NOT NULL,							-- Execution creation time
	last_sequence_number	BIGINT		NOT NULL DEFAULT 0,					-- Highest sequence number handed out
	is_capped				BOOLEAN		NOT NULL DEFAULT FALSE,				-- Entry limit reached
	created_at				TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by				TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)
	updated_at				TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last update timestamp
	updated_by				TEXT		NOT NULL DEFAULT core.get_actor(),	-- Last updated by (audit actor)

	CONSTRAINT pk_log_streams						PRIMARY KEY (hub, instance_id, execution_id),
	CONSTRAINT chk_log_streams_hub_length			CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_log_streams_instance_id_length	CHECK (char_length(instance_id) <= 255),
	CONSTRAINT chk_log_streams_execution_id_length	CHECK (char_length(execution_id) <= 255),
	CONSTRAINT chk_log_streams_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_log_streams_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.log_streams OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.log_streams
	IS 'One row per execution with log entries: the highest sequence number handed out and whether its entry limit was reached. Not hot-path.';
COMMENT ON COLUMN workflow.log_streams.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.log_streams.instance_id
	IS 'Workflow instance ID.';
COMMENT ON COLUMN workflow.log_streams.execution_id
	IS 'Execution ID.';
COMMENT ON COLUMN workflow.log_streams.execution_created_at
	IS 'The execution''s creation time, by which retention removes its log.';
COMMENT ON COLUMN workflow.log_streams.last_sequence_number
	IS 'Highest log_entries.sequence_number handed out for the execution.';
COMMENT ON COLUMN workflow.log_streams.is_capped
	IS 'Whether the execution reached its entry limit, after which it takes no further entry.';
COMMENT ON COLUMN workflow.log_streams.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.log_streams.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.log_streams.updated_at
	IS 'Last update timestamp.';
COMMENT ON COLUMN workflow.log_streams.updated_by
	IS 'Audit actor that last updated this row.';
COMMENT ON CONSTRAINT pk_log_streams ON workflow.log_streams
	IS 'Primary key on (hub, instance_id, execution_id).';
COMMENT ON CONSTRAINT chk_log_streams_hub_length ON workflow.log_streams
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_log_streams_instance_id_length ON workflow.log_streams
	IS 'Limits instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_log_streams_execution_id_length ON workflow.log_streams
	IS 'Limits execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_log_streams_created_by_length ON workflow.log_streams
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_log_streams_updated_by_length ON workflow.log_streams
	IS 'Limits updated_by to 255 characters.';

-- ====================================================================================================
-- Index	:idx_log_streams_execution_created_at
-- Purpose	:Range scan for removing the logs of the executions a dropped partition held.
-- ====================================================================================================
CREATE INDEX IF NOT EXISTS idx_log_streams_execution_created_at ON workflow.log_streams (execution_created_at);
COMMENT ON INDEX workflow.idx_log_streams_execution_created_at
	IS 'Range scan for removing the logs of the executions a dropped partition held.';

-- ====================================================================================================
-- Trigger	:tr_log_streams_audit_columns
-- Purpose	:Automatically updates audit columns (updated_at, updated_by) before row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_log_streams_audit_columns
	BEFORE UPDATE ON workflow.log_streams
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_log_streams_audit_columns ON workflow.log_streams
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Table	:workflow.log_entries
-- Purpose	:The log entries written while an instance's workflow and steps ran. Append-only: NO update trigger.
-- 			Removed with their log_streams row. The text arrives already redacted and cut to size.
-- Columns:
-- 		hub				- Hub name (TEXT, at most 255 characters)
-- 		instance_id		- Workflow instance ID (TEXT, at most 255 characters)
-- 		execution_id	- Execution ID (TEXT, at most 255 characters)
-- 		sequence_number	- Position within the execution's log, from 1 (BIGINT)
-- 		logged_at		- When the entry was written (TIMESTAMPTZ)
-- 		log_level		- Severity, 0 (trace) to 5 (critical) (SMALLINT)
-- 		task_id			- Task ID of the step that wrote the entry, or NULL for the workflow's own (INTEGER)
-- 		step_name		- Name of the step that wrote the entry, or NULL for the workflow's own (TEXT)
-- 		category		- Logger category (TEXT)
-- 		event_id		- Numeric event ID, 0 when none (INTEGER)
-- 		event_name		- Event name, or NULL (TEXT)
-- 		message_text	- Formatted message (TEXT)
-- 		exception_text	- Logged exception as text, or NULL (TEXT)
-- 		created_at		- Row creation timestamp (TIMESTAMPTZ)
-- 		created_by		- Created by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_log_entries						- Primary key on (hub, instance_id, execution_id, sequence_number)
-- 		fk_log_entries_log_stream			- The entry's execution log; removing it removes its entries
-- 		chk_log_entries_log_level			- log_level is one of the six levels
-- 		chk_log_entries_hub_length			- Limits hub to 255 characters
-- 		chk_log_entries_instance_id_length	- Limits instance_id to 255 characters
-- 		chk_log_entries_execution_id_length	- Limits execution_id to 255 characters
-- 		chk_log_entries_created_by_length	- Limits created_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.log_entries (
	hub				TEXT		NOT NULL,							-- Hub name
	instance_id		TEXT		NOT NULL,							-- Workflow instance ID
	execution_id	TEXT		NOT NULL,							-- Execution ID
	sequence_number	BIGINT		NOT NULL,							-- Position within the execution's log
	logged_at		TIMESTAMPTZ	NOT NULL,							-- When it was written
	log_level		SMALLINT	NOT NULL,							-- Severity
	task_id			INTEGER		NULL,								-- Step task ID
	step_name		TEXT		NULL,								-- Step name
	category		TEXT		NOT NULL,							-- Logger category
	event_id		INTEGER		NOT NULL,							-- Numeric event ID
	event_name		TEXT		NULL,								-- Event name
	message_text	TEXT		NOT NULL,							-- Formatted message
	exception_text	TEXT		NULL,								-- Logged exception
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Row creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)

	CONSTRAINT pk_log_entries						PRIMARY KEY (hub, instance_id, execution_id, sequence_number),
	CONSTRAINT fk_log_entries_log_stream			FOREIGN KEY (hub, instance_id, execution_id) REFERENCES workflow.log_streams (hub, instance_id, execution_id) ON DELETE CASCADE,
	CONSTRAINT chk_log_entries_log_level			CHECK (log_level BETWEEN 0 AND 5),
	CONSTRAINT chk_log_entries_hub_length			CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_log_entries_instance_id_length	CHECK (char_length(instance_id) <= 255),
	CONSTRAINT chk_log_entries_execution_id_length	CHECK (char_length(execution_id) <= 255),
	CONSTRAINT chk_log_entries_created_by_length	CHECK (char_length(created_by) <= 255)
);
ALTER TABLE workflow.log_entries OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.log_entries
	IS 'Log entries of workflow executions and their steps. Append-only (immutable once created); removed with their log_streams row.';
COMMENT ON COLUMN workflow.log_entries.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.log_entries.instance_id
	IS 'Workflow instance ID.';
COMMENT ON COLUMN workflow.log_entries.execution_id
	IS 'Execution ID.';
COMMENT ON COLUMN workflow.log_entries.sequence_number
	IS 'Position within the execution''s log, from 1, in the order appended. The cursor a reader continues from.';
COMMENT ON COLUMN workflow.log_entries.logged_at
	IS 'When the entry was written.';
COMMENT ON COLUMN workflow.log_entries.log_level
	IS 'Severity: 0 trace, 1 debug, 2 information, 3 warning, 4 error, 5 critical.';
COMMENT ON COLUMN workflow.log_entries.task_id
	IS 'Task ID of the step that wrote the entry, or NULL for one the workflow itself wrote.';
COMMENT ON COLUMN workflow.log_entries.step_name
	IS 'Name of the step that wrote the entry, or NULL for one the workflow itself wrote.';
COMMENT ON COLUMN workflow.log_entries.category
	IS 'Logger category.';
COMMENT ON COLUMN workflow.log_entries.event_id
	IS 'Numeric event ID, 0 when none.';
COMMENT ON COLUMN workflow.log_entries.event_name
	IS 'Event name, or NULL.';
COMMENT ON COLUMN workflow.log_entries.message_text
	IS 'Formatted message, already redacted.';
COMMENT ON COLUMN workflow.log_entries.exception_text
	IS 'Logged exception as text, or NULL.';
COMMENT ON COLUMN workflow.log_entries.created_at
	IS 'Row creation timestamp.';
COMMENT ON COLUMN workflow.log_entries.created_by
	IS 'Audit actor that created this row.';
COMMENT ON CONSTRAINT pk_log_entries ON workflow.log_entries
	IS 'Primary key; its prefix serves the read after a sequence number and the cascade from log_streams.';
COMMENT ON CONSTRAINT fk_log_entries_log_stream ON workflow.log_entries
	IS 'The entry''s execution log. Cascades, so that removing an execution''s log removes its entries.';
COMMENT ON CONSTRAINT chk_log_entries_log_level ON workflow.log_entries
	IS 'log_level is one of the six levels.';
COMMENT ON CONSTRAINT chk_log_entries_hub_length ON workflow.log_entries
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_log_entries_instance_id_length ON workflow.log_entries
	IS 'Limits instance_id to 255 characters.';
COMMENT ON CONSTRAINT chk_log_entries_execution_id_length ON workflow.log_entries
	IS 'Limits execution_id to 255 characters.';
COMMENT ON CONSTRAINT chk_log_entries_created_by_length ON workflow.log_entries
	IS 'Limits created_by to 255 characters.';

-- ====================================================================================================
-- Table	:workflow.workers
-- Purpose	:The workers serving each hub: what each can run, and when it was last heard from. A directory for
-- 			monitoring and for finding out what can be started; no dispatch decision depends on it, and
-- 			locked_by on a claim says nothing about it. Written once per worker per heartbeat interval. Not
-- 			hot-path — full audit conformance.
-- Columns:
-- 		hub					- Hub name (TEXT, at most 255 characters)
-- 		worker_id			- Worker ID, as the worker chose it (TEXT, at most 255 characters)
-- 		heartbeat_interval	- How often the worker said it would send a heartbeat (INTERVAL)
-- 		definitions			- The workflows and entities the worker runs (JSONB array, default '[]')
-- 		registered_at		- When the worker last registered (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		last_heartbeat_at	- When the worker was last heard from (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_at			- Creation timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		created_by			- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at			- Last update timestamp (TIMESTAMPTZ, default CURRENT_TIMESTAMP)
-- 		updated_by			- Last updated by, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_workers						- Primary key on (hub, worker_id)
-- 		chk_workers_worker_id			- Ensures worker_id is not empty
-- 		chk_workers_heartbeat_interval	- Ensures heartbeat_interval is positive and at most a day
-- 		chk_workers_definitions			- Ensures definitions is an array; sp_register_worker limits its size
-- 		chk_workers_hub_length			- Limits hub to 255 characters
-- 		chk_workers_worker_id_length	- Limits worker_id to 255 characters
-- 		chk_workers_created_by_length	- Limits created_by to 255 characters
-- 		chk_workers_updated_by_length	- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.workers (
	hub					TEXT		NOT NULL,							-- Hub name
	worker_id			TEXT		NOT NULL,							-- Worker ID
	heartbeat_interval	INTERVAL	NOT NULL,							-- Declared heartbeat interval
	definitions			JSONB		NOT NULL DEFAULT '[]',				-- Workflows and entities it runs
	registered_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last registration
	last_heartbeat_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last heard from
	created_at			TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Creation timestamp
	created_by			TEXT		NOT NULL DEFAULT core.get_actor(),	-- Created by (audit actor)
	updated_at			TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,	-- Last update timestamp
	updated_by			TEXT		NOT NULL DEFAULT core.get_actor(),	-- Last updated by (audit actor)

	CONSTRAINT pk_workers						PRIMARY KEY (hub, worker_id),
	CONSTRAINT chk_workers_worker_id			CHECK (length(worker_id) > 0),
	CONSTRAINT chk_workers_heartbeat_interval	CHECK (heartbeat_interval > INTERVAL '0' AND heartbeat_interval <= INTERVAL '1 day'),
	CONSTRAINT chk_workers_definitions			CHECK (jsonb_typeof(definitions) = 'array'),
	CONSTRAINT chk_workers_hub_length			CHECK (char_length(hub) <= 255),
	CONSTRAINT chk_workers_worker_id_length		CHECK (char_length(worker_id) <= 255),
	CONSTRAINT chk_workers_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_workers_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.workers OWNER TO goldbull_owner;
COMMENT ON TABLE workflow.workers
	IS 'The workers serving each hub: what each can run and when it was last heard from. A directory only; no dispatch decision depends on it. Not hot-path.';
COMMENT ON COLUMN workflow.workers.hub
	IS 'Hub name.';
COMMENT ON COLUMN workflow.workers.worker_id
	IS 'Worker ID, as the worker chose it. Often holds its host name.';
COMMENT ON COLUMN workflow.workers.heartbeat_interval
	IS 'How often the worker said it would send a heartbeat. Silent for three of these, it is stale.';
COMMENT ON COLUMN workflow.workers.definitions
	IS 'The workflows and entities the worker runs, with their input schemas where known.';
COMMENT ON COLUMN workflow.workers.registered_at
	IS 'When the worker last registered.';
COMMENT ON COLUMN workflow.workers.last_heartbeat_at
	IS 'When the worker last registered or sent a heartbeat.';
COMMENT ON COLUMN workflow.workers.created_at
	IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.workers.created_by
	IS 'Audit actor that created this row.';
COMMENT ON COLUMN workflow.workers.updated_at
	IS 'Last update timestamp.';
COMMENT ON COLUMN workflow.workers.updated_by
	IS 'Audit actor that last updated this row.';
COMMENT ON CONSTRAINT pk_workers ON workflow.workers
	IS 'Primary key on (hub, worker_id): one row per worker of a hub; its prefix serves the listing of a hub.';
COMMENT ON CONSTRAINT chk_workers_worker_id ON workflow.workers
	IS 'Ensures worker_id is not an empty string.';
COMMENT ON CONSTRAINT chk_workers_heartbeat_interval ON workflow.workers
	IS 'Ensures heartbeat_interval is positive and at most a day, so that a silent worker does become stale.';
COMMENT ON CONSTRAINT chk_workers_definitions ON workflow.workers
	IS 'Ensures definitions is a JSON array. The 8 MB limit on it is sp_register_worker''s, so that a heartbeat does not render the payload as text.';
COMMENT ON CONSTRAINT chk_workers_hub_length ON workflow.workers
	IS 'Limits hub to 255 characters.';
COMMENT ON CONSTRAINT chk_workers_worker_id_length ON workflow.workers
	IS 'Limits worker_id to 255 characters.';
COMMENT ON CONSTRAINT chk_workers_created_by_length ON workflow.workers
	IS 'Limits created_by to 255 characters.';
COMMENT ON CONSTRAINT chk_workers_updated_by_length ON workflow.workers
	IS 'Limits updated_by to 255 characters.';

-- ====================================================================================================
-- Trigger	:tr_workers_audit_columns
-- Purpose	:Automatically updates audit columns (updated_at, updated_by) before row update.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_workers_audit_columns
	BEFORE UPDATE ON workflow.workers
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_workers_audit_columns ON workflow.workers
	IS 'Automatically updates audit columns (updated_at, updated_by) before row update.';

-- ====================================================================================================
-- Custom Error Codes (DT class)
-- ====================================================================================================
-- PostgreSQL lets application code raise any 5-character SQLSTATE via RAISE ... USING ERRCODE. This schema
-- reserves the 'DT' class for its own conditions, mapped by Workflow.Store.PostgreSQL's error translator
-- to the typed exception hierarchy in GoldBull.Workflow.Store.Exceptions — SQLSTATE never leaks past that layer.
--   DT001 - Lease lost: a presented lock_token no longer matches the target's current lock (fencing failure),
--           or the approval notice it was presented for is gone.
--   DT002 - Instance already exists: sp_create_workflow's dedupe check rejected the request.
--   DT003 - Hub not found: sp_lock_hub, for a write that saw the hub's row and finds it gone after waiting for a
--           deletion of the hub.
--   DT004 - API key not found: the hub sp_revoke_api_key names has no active key with that ID.
--   DT005 - Invalid dedupe status: sp_create_workflow's p_dedupe_statuses named a status that is not terminal, or
--           held a NULL element.
--   22023 - invalid_parameter_value, an argument a routine refuses, for example a claim's lease that is not positive,
--           or a consumed message id that is not in the checkpointed instance's inbox.
--   40001 - serialization_failure, raised by sp_checkpoint_workflow and sp_send_messages ("late key") when an instance
--           they address keeps changing under them: nothing was applied and the call is repeated.
--   P0001 - raise_exception: the instance, the previous execution or the step message a write names does not exist.
-- Any other write-path failure surfaces PostgreSQL's own SQLSTATE (23514 "no partition found for row",
-- 40001/40P01/etc. for transient conditions), translated by the C# layer without this schema's involvement.

-- ====================================================================================================
-- Partitioned Tables
-- ====================================================================================================
-- No DEFAULT partition on workflow.executions or workflow.history, ever — a DEFAULT partition would block DETACH
-- PARTITION ... CONCURRENTLY and force full-table scans on ATTACH. sp_ensure_partitions pre-creates
-- partitions ahead of need instead. Partition bounds are always explicit UTC literals — never a bare
-- TIMESTAMPTZ, which resolves in the session timezone at DDL time and would silently drift with server TZ.

-- ====================================================================================================
-- Procedure	:workflow.sp_ensure_partitions
-- Purpose		:Pre-creates monthly workflow.executions/workflow.history partitions covering a window of months
-- 				relative to the current UTC month. Idempotent — safe to call repeatedly (worker startup,
-- 				and periodically thereafter as part of IWorkflowStoreMaintenance.RunMaintenanceAsync). Callers are
-- 				serialized by a transaction-level advisory lock.
-- Parameters:
-- 		p_months_back	- How many months before the current UTC month to ensure exist (default 1)
-- 		p_months_ahead	- How many months after the current UTC month to ensure exist (default 3)
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_ensure_partitions(
	p_months_back	INTEGER DEFAULT 1,
	p_months_ahead	INTEGER DEFAULT 3
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_offset		INTEGER;
	v_month_start	TIMESTAMP;
	v_month_end		TIMESTAMP;
	v_bound_from	TEXT;
	v_bound_to		TEXT;
	v_suffix		TEXT;
BEGIN
	-- Workers start together and each calls this: without the lock two callers both find a month missing and the second
	-- one's CREATE TABLE fails. The lock is held until the commit, so the next caller sees what this one created.
	PERFORM pg_advisory_xact_lock(hashtextextended('workflow.sp_ensure_partitions', 0));

	FOR v_offset IN -p_months_back..p_months_ahead LOOP
		v_month_start := date_trunc('month', (CURRENT_TIMESTAMP AT TIME ZONE 'UTC')) + make_interval(months => v_offset);
		v_month_end := v_month_start + INTERVAL '1 month';
		v_suffix := to_char(v_month_start, 'YYYY_MM');
		v_bound_from := to_char(v_month_start, 'YYYY-MM-DD"T"HH24:MI:SS') || '+00';
		v_bound_to := to_char(v_month_end, 'YYYY-MM-DD"T"HH24:MI:SS') || '+00';

		IF to_regclass('workflow.executions_' || v_suffix) IS NULL THEN
			EXECUTE format('CREATE TABLE IF NOT EXISTS workflow.%I PARTITION OF workflow.executions FOR VALUES FROM (%L) TO (%L)',
				'executions_' || v_suffix, v_bound_from, v_bound_to);
		END IF;

		IF to_regclass('workflow.history_' || v_suffix) IS NULL THEN
			EXECUTE format('CREATE TABLE IF NOT EXISTS workflow.%I PARTITION OF workflow.history FOR VALUES FROM (%L) TO (%L)',
				'history_' || v_suffix, v_bound_from, v_bound_to);
		END IF;
	END LOOP;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_ensure_partitions(INTEGER, INTEGER)
	IS 'Pre-creates monthly executions/history partitions for the given month window relative to the current UTC month. Idempotent, and serialized by a transaction-level advisory lock so concurrent callers do not collide.';

-- ====================================================================================================
-- Function		:workflow.fn_list_droppable_partitions
-- Purpose		:Lists executions/history partitions entirely older than the given retention window and not
-- 				holding any non-terminal instance (Running/Pending/Suspended) in any hub — partition
-- 				drop is a database-wide operation since hub is a column, not a partition key. ALSO blocks a
-- 				drop while any workflow.instances row still points its current_execution_created_at into the
-- 				partition's range and is non-terminal, visible (visible_at IS NOT NULL — a pending rewind or
-- 				run again, or a scheduled redelivery), or locked (lock_token IS NOT NULL — an in-flight claim, including a
-- 				commit 5-style abandon-with-delay backoff hold). Dropping executions/history out from under a
-- 				row like that would orphan it: instances is not partitioned, so nothing would ever remove the
-- 				row itself once its current_execution_id stops resolving to anything. A genuinely idle,
-- 				terminal instances row in range does not block the drop — the caller purges exactly those
-- 				rows first, via workflow.sp_purge_partition_instances, so by the time the drop actually runs
-- 				there is nothing left in range to orphan. The months are those of either parent: a history
-- 				month whose executions month is already gone, because a round ended between the two drops, is
-- 				listed too. The caller drops executions first, and history only once that detach succeeded.
-- Parameters:
-- 		p_retention	- How far back from the current UTC month a partition's upper bound must fall to qualify
-- Errors		:22023 when p_retention is NULL or not positive
-- Returns		:One row per droppable month suffix, with its computed bounds and which of the two parents has
-- 				a partition for it.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_droppable_partitions(
	p_retention	INTERVAL
)
RETURNS TABLE (
	partition_suffix			TEXT,
	partition_lower_bound		TIMESTAMPTZ,
	partition_upper_bound		TIMESTAMPTZ,
	has_executions_partition	BOOLEAN,
	has_history_partition		BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_cutoff	TIMESTAMPTZ := (date_trunc('month', (CURRENT_TIMESTAMP AT TIME ZONE 'UTC')) - p_retention) AT TIME ZONE 'UTC';
	v_suffix	TEXT;
	v_lower		TIMESTAMPTZ;
	v_upper		TIMESTAMPTZ;
BEGIN
	-- With no age test, or with one that every month passes, the current and the coming months would be listed.
	IF p_retention IS NULL OR p_retention <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_retention must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	FOR v_suffix, has_executions_partition, has_history_partition IN
		SELECT substring(c.relname FROM '[0-9]{4}_[0-9]{2}$'), bool_or(p.relname = 'executions'), bool_or(p.relname = 'history')
		FROM pg_class c
		JOIN pg_namespace n ON c.relnamespace = n.oid
		JOIN pg_inherits i ON i.inhrelid = c.oid
		JOIN pg_class p ON i.inhparent = p.oid
		WHERE n.nspname = 'workflow' AND p.relname IN ('executions', 'history')
			-- A child with another name, attached by hand, has no month to compare and is never droppable here.
			AND c.relname ~ ('^' || p.relname || '_[0-9]{4}_[0-9]{2}$')
		GROUP BY 1
		ORDER BY 1
	LOOP
		v_lower := (to_date(v_suffix, 'YYYY_MM')::TIMESTAMP) AT TIME ZONE 'UTC';
		v_upper := (to_date(v_suffix, 'YYYY_MM')::TIMESTAMP + INTERVAL '1 month') AT TIME ZONE 'UTC';

		CONTINUE WHEN v_upper > v_cutoff;

		CONTINUE WHEN EXISTS (
			SELECT 1
			FROM workflow.executions e
			WHERE e.execution_created_at >= v_lower
				AND e.execution_created_at < v_upper
				AND e.run_status IN ('Running', 'Pending', 'Suspended')
		);

		CONTINUE WHEN EXISTS (
			SELECT 1
			FROM workflow.instances i
			WHERE i.current_execution_created_at >= v_lower
				AND i.current_execution_created_at < v_upper
				AND (
					i.run_status IN ('Running', 'Pending', 'Suspended')
					OR i.visible_at IS NOT NULL
					OR i.lock_token IS NOT NULL
				)
		);

		partition_suffix := v_suffix;
		partition_lower_bound := v_lower;
		partition_upper_bound := v_upper;
		RETURN NEXT;
	END LOOP;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_droppable_partitions(INTERVAL)
	IS 'Lists the months, with which of executions and history has a partition for each, safe to DETACH PARTITION CONCURRENTLY + DROP TABLE: entirely older than the retention window, holding no non-terminal executions row in any hub, and holding no instances row (any hub) whose current_execution_created_at falls in range and is non-terminal, visible, or locked. The caller (Workflow.Store.PostgreSQL) purges genuinely idle/terminal instances rows in range via sp_purge_partition_instances before issuing the actual DETACH/DROP as top-level statements outside any transaction — PG16 forbids CONCURRENTLY detach inside a transaction block or a plpgsql routine. A NULL or non-positive retention raises 22023.';

-- ====================================================================================================
-- Function		:workflow.fn_list_orphaned_partitions
-- Purpose		:Crash recovery: lists month partitions that exist on disk but are no longer attached — the
-- 				signature of a DETACH PARTITION CONCURRENTLY that completed but whose paired DROP TABLE
-- 				never ran because the process crashed in between. The caller drops what is listed, so only
-- 				the names sp_ensure_partitions creates qualify (executions_YYYY_MM, history_YYYY_MM): any
-- 				other table, a hand-made copy included, is left alone.
-- Returns		:One row per orphaned table name.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_orphaned_partitions()
RETURNS TABLE (
	table_name	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	RETURN QUERY
	SELECT
		c.relname::TEXT
	FROM
		pg_class c
	JOIN
		pg_namespace n ON c.relnamespace = n.oid
	WHERE
		n.nspname = 'workflow'
		AND c.relkind = 'r'
		AND c.relname ~ '^(executions|history)_[0-9]{4}_[0-9]{2}$'
		AND NOT EXISTS (SELECT 1 FROM pg_inherits i WHERE i.inhrelid = c.oid);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_orphaned_partitions()
	IS 'Lists month partitions (executions_YYYY_MM, history_YYYY_MM) present on disk but not attached to their parent — the sign of an interrupted DETACH PARTITION CONCURRENTLY. The caller finalizes with ALTER TABLE ... DETACH PARTITION ... FINALIZE, then drops.';

-- ====================================================================================================
-- Function		:workflow.fn_notify_channel
-- Purpose		:Computes the LISTEN/NOTIFY channel name for a hub's workflow or entity
-- 				work-available signal. Hub names are user data, so the raw name cannot be used
-- 				directly as a channel identifier — both the notifying write routines below and the
-- 				listening worker (Workflow.Store.PostgreSQL's IWorkAvailableSignal implementation)
-- 				resolve the channel through this same function, so they can never drift apart. The 'workflow_'
-- 				prefix guarantees the result never starts with a digit, so a bare LISTEN "<result>" never
-- 				needs special-case quoting logic beyond the ordinary double-quote wrapping every identifier
-- 				gets.
-- Parameters:
-- 		p_hub		- Hub name
-- 		p_is_entity	- Whether this is the entity work-item channel (TRUE) or workflow (FALSE)
-- Returns		:The channel name.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_notify_channel(
	p_hub		TEXT,
	p_is_entity	BOOLEAN
)
RETURNS TEXT
LANGUAGE sql
IMMUTABLE
AS $BODY$
	SELECT 'workflow_' || md5(p_hub || ':' || CASE WHEN p_is_entity THEN 'entity' ELSE 'workflow' END);
$BODY$;
COMMENT ON FUNCTION workflow.fn_notify_channel(TEXT, BOOLEAN)
	IS 'Computes the LISTEN/NOTIFY channel name for a hub''s workflow or entity work-available signal, from an md5 hash of the hub name so raw (user-supplied) names never become channel identifiers.';

-- ====================================================================================================
-- Function		:workflow.fn_change_channel
-- Purpose		:Computes the LISTEN/NOTIFY channel name of a hub's change feed: the channel the routines that
-- 				change what an instance shows signal on, and the one Workflow.Store.PostgreSQL's IWorkflowChangeFeed
-- 				implementation listens on. Not fn_notify_channel's work-available channel, which wakes workers that
-- 				wait for work: a different prefix and a different hash input, so a worker is never woken by a change
-- 				and a watcher never by new work. The prefix cannot be mistaken for fn_notify_channel's 'workflow_'
-- 				followed by 32 hexadecimal digits, because 'change_' holds characters that are not hexadecimal. The result
-- 				is 48 characters, within the 63 of an identifier. Hub names are user data, so the raw name is never used.
-- 				Signalled by: sp_create_workflow (Created), sp_checkpoint_workflow (Checkpointed, and Created for each
-- 				instance the turn starts), sp_send_messages (Created for each instance it starts), fn_claim_step
-- 				(StepClaimed), sp_complete_step (StepCompleted), sp_abandon_step (StepAbandoned) and sp_resolve_approval
-- 				(ApprovalResolved), each inside the transaction of the change. Not signalled: log entries, deletions
-- 				(purge, cleanup), a lease that expires (nothing is committed when it does), and a message that only
-- 				waits in an inbox (what it changes is signalled when the instance checkpoints).
-- Parameters:
-- 		p_hub	- Hub name
-- Returns		:The channel name.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_change_channel(
	p_hub		TEXT
)
RETURNS TEXT
LANGUAGE sql
IMMUTABLE
AS $BODY$
	SELECT 'workflow_change_' || md5(p_hub || ':change');
$BODY$;
COMMENT ON FUNCTION workflow.fn_change_channel(TEXT)
	IS 'Computes the LISTEN/NOTIFY channel name of a hub''s change feed, from an md5 hash of the hub name so raw (user-supplied) names never become channel identifiers. Distinct from fn_notify_channel, the work-available channel.';

-- ====================================================================================================
-- Function		:workflow.fn_change_payload
-- Purpose		:Builds the text of a change-feed notification: a small JSON object naming the instance, the execution
-- 				and the kind of change, and nothing of the change itself — a watcher reads that afterwards. The one place the
-- 				format is written, so every signalling routine agrees with the reader in Workflow.Store.PostgreSQL. Within
-- 				pg_notify's limit of 8000 bytes by construction, which matters because a payload over it raises an error that
-- 				would roll the signalling transaction back. A function parameter has no length limit, and a caller may name an
-- 				execution that no column ever held (a checkpoint that publishes no state
-- 				inserts none), so the ids are cut to 255 characters here, the limit of the columns they come from: even if every
-- 				character were one that JSON writes as six bytes (a control character) or UTF-8 as four, the two ids and the kind
-- 				take at most about 3.3 kilobytes. STABLE rather than IMMUTABLE, because json_build_object is.
-- Parameters:
-- 		p_instance_id	- The instance that changed
-- 		p_execution_id	- The execution of it the change belongs to
-- 		p_kind			- Created, Checkpointed, StepClaimed, StepCompleted, StepAbandoned or ApprovalResolved
-- Returns		:The notification payload.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_change_payload(
	p_instance_id	TEXT,
	p_execution_id	TEXT,
	p_kind			TEXT
)
RETURNS TEXT
LANGUAGE sql
STABLE
AS $BODY$
	SELECT json_build_object('instanceId', left(p_instance_id, 255), 'executionId', left(p_execution_id, 255), 'kind', left(p_kind, 32))::TEXT;
$BODY$;
COMMENT ON FUNCTION workflow.fn_change_payload(TEXT, TEXT, TEXT)
	IS 'Builds the text of a change-feed notification: a JSON object with the instance, the execution and the kind of change, the ids cut to 255 characters so that it is always far below pg_notify''s payload limit. The one place the format is written.';

-- ====================================================================================================
-- Claim and Dequeue Routines
-- ====================================================================================================
-- The one exception to "reads are functions, writes are procedures": a claim reads-and-marks-owned
-- atomically, which a PostgreSQL procedure cannot return a result set for. Each is written as a fn_claim_*
-- function that writes lease/ownership columns only — never business data.

-- ====================================================================================================
-- Function		:workflow.fn_claim_workflow
-- Purpose		:Attempts to claim one ready workflow (or entity) instance and its deliverable inbox
-- 				messages, in a single statement. A single attempt — the caller's receive-timeout/polling
-- 				loop lives in Workflow.Store.PostgreSQL, not here. The eligibility check requires both
-- 				visible_at <= now AND the current lease (if any) to have expired. A message can arrive for an
-- 				instance that is claimed and mid-turn (an external event, a child workflow's result, a step
-- 				response, a decision): the routines that queue it keep visible_at at locked_until while the
-- 				instance is leased, so it stays out of the ready range of the claim index until the lease ends,
-- 				and the lock_token/locked_until check remains the claim gate.
-- Parameters:
-- 		p_hub				- Hub name
-- 		p_is_entity			- Claim from the entity pool (TRUE) or the workflow pool (FALSE)
-- 		p_locked_by			- Diagnostic identifier of the claiming worker
-- 		p_lease_duration	- How long the claim's lease lasts before it becomes reclaimable; NULL or not
-- 							  greater than zero raises SQLSTATE 22023
-- 		p_max_messages		- Most messages to deliver in this claim; NULL (the default) for no bound
-- Returns		:Zero or one row — the claimed instance's identity, lease, and deliverable messages.
-- Notes		:Messages are delivered in send order — (available_at, created_at, message_sequence) —
-- 				and the aggregate carries that ORDER BY explicitly. Without it the two ARRAY_AGGs are ordered
-- 				only by whatever plan the executor happened to choose, so a durable entity applying a claimed
-- 				batch sequentially could apply set() after add() on one delivery and before it on the next.
-- 				The messages of one checkpoint or send share created_at (the transaction's time);
-- 				message_sequence keeps them in the order the call listed them.
--
-- 				p_max_messages bounds what one claim INGESTS, which is what keeps a batch's memory, its
-- 				checkpoint transaction and (for an entity) its sequential drain all bounded by the same
-- 				number. Messages beyond the bound are simply left in workflow.messages: every write path
-- 				recomputes visible_at from a fresh scan of the instance's own inbox, so the remainder
-- 				re-reveals the instance the moment this claim checkpoints — no continuation marker, no
-- 				re-enqueue, and no carrying an undrained backlog forward inside the execution row.
--
-- 				p_max_messages does not apply to a finished instance, which is only ever claimed to be revived
-- 				(see sp_send_messages). The batch that revives it has to see everything the instance was sent,
-- 				dead letters included: a bounded claim could hand over old dead letters without the request that
-- 				revives it, and its checkpoint would leave that request behind a finished instance again.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_claim_workflow(
	p_hub				TEXT,
	p_is_entity			BOOLEAN,
	p_locked_by			TEXT,
	p_lease_duration	INTERVAL,
	p_max_messages		INTEGER	DEFAULT NULL
)
RETURNS TABLE (
	instance_id				TEXT,
	execution_id			TEXT,
	execution_created_at	TIMESTAMPTZ,
	lock_token				UUID,
	locked_until			TIMESTAMPTZ,
	dequeue_count			INTEGER,
	message_ids				UUID[],
	message_payloads		TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_instance_id			TEXT;
	v_execution_id			TEXT;
	v_execution_created_at	TIMESTAMPTZ;
	v_lock_token			UUID := public.uuid_generate_v4();
	v_locked_until			TIMESTAMPTZ := CURRENT_TIMESTAMP + p_lease_duration;
	v_dequeue_count			INTEGER;
	v_run_status			TEXT;
	v_message_ids			UUID[];
	v_message_payloads		TEXT[];
BEGIN
	IF p_lease_duration IS NULL OR p_lease_duration <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_lease_duration must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	SELECT i.instance_id INTO v_instance_id
	FROM workflow.instances i
	WHERE i.hub = p_hub
		AND i.is_entity = p_is_entity
		AND i.visible_at IS NOT NULL
		AND i.visible_at <= CURRENT_TIMESTAMP
		AND (i.lock_token IS NULL OR i.locked_until <= CURRENT_TIMESTAMP)
	ORDER BY i.visible_at
	FOR UPDATE SKIP LOCKED
	LIMIT 1;

	IF v_instance_id IS NULL THEN
		RETURN;
	END IF;

	UPDATE workflow.instances AS upd
	SET lock_token = v_lock_token,
		locked_by = p_locked_by,
		locked_until = v_locked_until,
		visible_at = v_locked_until,
		dequeue_count = upd.dequeue_count + 1,
		updated_at = CURRENT_TIMESTAMP,
		updated_by = core.get_actor()
	WHERE upd.hub = p_hub AND upd.instance_id = v_instance_id
	RETURNING upd.current_execution_id, upd.current_execution_created_at, upd.dequeue_count, upd.run_status
	INTO v_execution_id, v_execution_created_at, v_dequeue_count, v_run_status;

	-- LIMIT NULL is unbounded in PostgreSQL, so the default preserves the previous take-everything behaviour
	-- exactly; the inner ORDER BY is what makes "the first p_max_messages" a well-defined set rather than an
	-- arbitrary sample, and the aggregate repeats it because a subquery's order does not bind array_agg. A
	-- finished instance is unbounded whatever the caller asked — see the header.
	SELECT
		array_agg(m.message_id ORDER BY m.available_at, m.created_at, m.message_sequence),
		array_agg(m.payload ORDER BY m.available_at, m.created_at, m.message_sequence)
	INTO
		v_message_ids,
		v_message_payloads
	FROM (
		SELECT message_id, message_sequence, payload, available_at, created_at
		FROM workflow.messages
		WHERE hub = p_hub
			AND target_instance_id = v_instance_id
			AND available_at <= CURRENT_TIMESTAMP
		ORDER BY available_at, created_at, message_sequence
		LIMIT CASE WHEN v_run_status IN ('Completed', 'Failed', 'Canceled', 'Terminated') THEN NULL ELSE p_max_messages END
	) m;

	instance_id := v_instance_id;
	execution_id := v_execution_id;
	execution_created_at := v_execution_created_at;
	lock_token := v_lock_token;
	locked_until := v_locked_until;
	dequeue_count := v_dequeue_count;
	message_ids := COALESCE(v_message_ids, ARRAY[]::UUID[]);
	message_payloads := COALESCE(v_message_payloads, ARRAY[]::TEXT[]);

	RETURN NEXT;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_claim_workflow(TEXT, BOOLEAN, TEXT, INTERVAL, INTEGER)
	IS 'Claim routine (see "Claim and Dequeue Routines" above): claims one ready workflow/entity instance and up to p_max_messages of its deliverable inbox messages (all of them for a finished instance being revived) atomically, in (available_at, created_at, message_sequence) order, writing only lease/ownership columns.';

-- ====================================================================================================
-- Function		:workflow.fn_claim_step
-- Purpose		:Attempts to claim one ready step invocation. A single attempt — the caller's
-- 				receive-timeout/polling loop lives in Workflow.Store.PostgreSQL, not here.
-- Parameters:
-- 		p_hub				- Hub name
-- 		p_locked_by			- Diagnostic identifier of the claiming worker
-- 		p_lease_duration	- How long the claim's lease lasts before it becomes reclaimable; NULL or not
-- 							  greater than zero raises SQLSTATE 22023
-- Returns		:Zero or one row — the claimed step message.
-- Notes		:Signals the hub's change feed (fn_change_channel) that the step is now running, inside the claim's own
-- 				transaction. The signal is not a write of business data: it is what the lease change shows to a watcher.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_claim_step(
	p_hub				TEXT,
	p_locked_by			TEXT,
	p_lease_duration	INTERVAL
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
	-- same names, which are assigned below.
	PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_instance_id, v_execution_id, 'StepClaimed'));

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
COMMENT ON FUNCTION workflow.fn_claim_step(TEXT, TEXT, INTERVAL)
	IS 'Claim routine (see "Claim and Dequeue Routines" above): claims one ready step message atomically, writing only lease/ownership columns, and signals the hub''s change feed that the step is running.';

-- ====================================================================================================
-- Write Routines
-- ====================================================================================================
-- The store takes no advisory lock: every CALL of these routines is its own transaction, and nothing
-- here depends on one. Correctness comes from the row-level FOR UPDATE fencing check below
-- (checkpoint/complete-step, where the row already exists) and from unique constraints plus
-- ON CONFLICT (create, where it may not). The order in which a routine takes its row locks is what keeps
-- two routines from waiting for each other: docs/dev/sql.md states the rule (Row-Lock Order).
--
-- 23514 ("no partition found for row") is handled by the caller, not here: on that SQLSTATE, call
-- sp_ensure_partitions and retry exactly once. This schema does not self-heal partitions inline.

-- ====================================================================================================
-- Procedure	:workflow.sp_complete_approvals
-- Purpose		:Takes the named approvals of one instance out of Pending, removes their queued timeout messages
-- 				and queues a Closed notice for each. The one route out of Pending: sp_checkpoint_workflow and
-- 				sp_resolve_approval call it while holding the instance's row lock, and recompute the instance's
-- 				claim visibility themselves. An ID with no pending approval of that instance is ignored.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- The instance the approvals belong to
-- 		p_approval_ids	- The approvals to complete; NULL or empty does nothing
-- 		p_status		- The status they take
-- 		p_reason		- Reason to record, or NULL
-- 		p_decided_by	- Who decided, or NULL
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_complete_approvals(
	p_hub			TEXT,
	p_instance_id	TEXT,
	p_approval_ids	TEXT[],
	p_status		TEXT,
	p_reason		TEXT	DEFAULT NULL,
	p_decided_by	TEXT	DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_completed_ids	TEXT[];
BEGIN
	IF COALESCE(cardinality(p_approval_ids), 0) = 0 THEN
		RETURN;
	END IF;

	WITH completed AS (
		UPDATE workflow.approvals AS a
		SET status = p_status, reason = p_reason, decided_by = p_decided_by, completed_at = CURRENT_TIMESTAMP
		WHERE a.hub = p_hub AND a.instance_id = p_instance_id AND a.approval_id = ANY(p_approval_ids) AND a.status = 'Pending'
		RETURNING a.approval_id
	)
	SELECT array_agg(c.approval_id) INTO v_completed_ids FROM completed c;

	IF v_completed_ids IS NULL THEN
		RETURN;
	END IF;

	DELETE FROM workflow.messages
	WHERE hub = p_hub AND target_instance_id = p_instance_id AND approval_id = ANY(v_completed_ids);

	INSERT INTO workflow.approval_notices (hub, approval_id, kind)
	SELECT p_hub, u.completed_id, 'Closed'
	FROM unnest(v_completed_ids) AS u(completed_id);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_complete_approvals(TEXT, TEXT, TEXT[], TEXT, TEXT, TEXT)
	IS 'Takes pending approvals of one instance out of Pending, removing their timeout messages and queuing a Closed notice for each. Called only under the instance''s row lock.';

-- ====================================================================================================
-- Procedure	:workflow.sp_checkpoint_workflow
-- Purpose		:Atomically applies a single workflow turn's completion: history append, execution
-- 				state upsert, outbound message enqueue (workflow/timer/step), consumed-inbox-message
-- 				delete, and lease release. p_execution_id/p_execution_created_at/p_history_* always describe
-- 				the execution this checkpoint records — for an ordinary turn that is the execution the lock
-- 				was claimed against; for a turn that called ContinueAsNew, the engine settles the whole
-- 				eager-continuation chain in process and hands back only the final execution,
-- 				so this checkpoint instead records *that* execution (p_history_* then carries its complete
-- 				history from sequence zero — nothing about it has been persisted before) and p_previous_execution_id,
-- 				when set, names the execution it superseded, which is marked ContinuedAsNew in the same call.
-- 				Realizes IWorkflowStore.CheckpointWorkflowAsync.
-- 				The lock_token fence is checked before any other effect is applied — see the "fence before
-- 				effects" requirement documented on GoldBull.Workflow.Store.IWorkflowStore. History insert
-- 				is idempotent on (instance_id, execution_id, sequence_number): replaying the same checkpoint
-- 				twice appends no new rows, but only the fence check — not the idempotent insert alone —
-- 				protects against a *different*, racing checkpoint from a worker whose lease already expired.
-- 				A workflow message whose p_workflow_bootstrap_* entry is non-NULL starts a brand-new target
-- 				instance (a sub-workflow's first message, most commonly — the engine has no separate
-- 				creation call for those, it delivers them through this same generic list) — the target's
-- 				instances/executions rows are bootstrapped atomically with the rest of
-- 				this checkpoint, mirroring sp_create_workflow. Every workflow/timer message target
-- 				other than p_instance_id also has its claim visibility recomputed here — necessary both for a
-- 				just-bootstrapped target and for an already-existing one that may currently be visible_at NULL
-- 				(idled, awaiting exactly this message). A target that is leased keeps visible_at at locked_until: its own
-- 				checkpoint, release or abandon computes the visibility from what is pending when the lease ends.
-- 				A bootstrap that creates a NON-entity target also removes the messages queued for its ID before it
-- 				existed (a send to an ID with no row is queued all the same, see sp_send_messages) that are due no later
-- 				than the start message of this call for that ID: they are older than it. One that falls due later stays,
-- 				and is delivered after the start message. An entity target loses nothing, and neither does a target the
-- 				bootstrap found already existing. That happens before this checkpoint's own messages are queued, so it
-- 				can never remove one of them.
-- 				An execution's row is created before its first checkpoint (by sp_create_workflow or the bootstrap
-- 				above). sp_create_workflow leaves input and the parent_* columns NULL. A bootstrap writes the parent that
-- 				its message names (the p_workflow_bootstrap_parent_* entries), so a child reports it before its first
-- 				turn. The first checkpoint fills input when it is still NULL; it replaces the parent, the three columns
-- 				together, when the execution is still 'Pending' and the checkpoint names a parent instance, and fills
-- 				the parent columns that are still NULL otherwise. A later checkpoint never changes them.
-- 				Approvals follow IWorkflowApprovalStore: a consumed timeout message records its approval as timed
-- 				out; the approvals named in p_approval_ids are opened, each with a notice and its timeout
-- 				message; those in p_closed_approval_ids are closed; and a checkpoint that publishes a terminal
-- 				status or supersedes an execution closes every other pending approval of the instance, whether or
-- 				not it names any.
-- 				Claim visibility of a finished instance follows its revivals (see sp_send_messages). A checkpoint of
-- 				an instance that was already finished when it was claimed — one that refuses or discards a revival
-- 				and so leaves it finished — keeps it claimable for any revival that arrived while it was claimed.
-- 				A checkpoint that finishes a running instance leaves it unclaimable: nothing can have asked to
-- 				revive an execution that had not finished.
-- 				A checkpoint with a NULL p_run_status and no history only consumes messages and releases the claim.
-- 				pending_events is replaced, like custom_status, by every checkpoint that publishes a state, so that a
-- 				caller that passes none leaves it unknown rather than stale. A superseded execution waits for nothing.
-- Parameters:
-- 		p_hub							- Hub name
-- 		p_instance_id					- Workflow instance ID
-- 		p_execution_id					- Execution ID this checkpoint records
-- 		p_execution_created_at			- Creation time of the execution this checkpoint records (partition key)
-- 		p_lock_token					- Fencing token from the claim this checkpoint completes; NULL raises DT001
-- 		p_history_sequence_numbers		- Parallel array: new history event sequence numbers
-- 		p_history_payloads				- Parallel array: new history event serialized payloads
-- 		p_consumed_message_ids			- Inbox message IDs to delete atomically with the rest of the checkpoint; one that
-- 										  is not in this instance's inbox raises SQLSTATE 22023 and applies nothing
-- 		p_workflow_target_instance_ids		- Parallel array: workflow-message target instance IDs
-- 		p_workflow_payloads				- Parallel array: workflow-message payloads
-- 		p_workflow_available_ats		- Parallel array: workflow-message availability times
-- 		p_workflow_bootstrap_execution_ids				- Parallel array: NULL unless the message starts a new instance
-- 		p_workflow_bootstrap_execution_created_ats		- Parallel array: NULL unless the message starts a new instance
-- 		p_workflow_bootstrap_names						- Parallel array: NULL unless the message starts a new instance
-- 		p_workflow_bootstrap_versions					- Parallel array: NULL unless the message starts a new instance
-- 		p_workflow_revives_terminal_instance			- Parallel array: TRUE bypasses the OTHER-instance dead-letter
-- 														  guard below for that message (a rewind cascading to a
-- 														  failed child sub-workflow, and only that — see sp_send_messages)
-- 		p_timer_target_instance_ids		- Parallel array: timer-message target instance IDs
-- 		p_timer_payloads				- Parallel array: timer-message payloads
-- 		p_timer_available_ats			- Parallel array: timer-message availability times (future = timer)
-- 		p_step_payloads					- Parallel array: scheduled-step payloads (always target this instance)
-- 		p_step_available_ats			- Parallel array: scheduled-step availability times
-- 		p_name, p_version				- Workflow type identity
-- 		p_run_status					- Execution status after this turn
-- 		p_input, p_output, p_custom_status, p_failure_details, p_tags	- Execution state fields (opaque except tags)
-- 		p_parent_instance_id, p_parent_execution_id, p_parent_task_scheduled_id	- Parent linkage, or NULL
-- 		p_scheduled_start_time, p_completed_time, p_size_bytes, p_compressed_size_bytes, p_generation	- Execution metadata
-- 		p_previous_execution_id			- Set only for a ContinueAsNew checkpoint: the superseded execution's ID
-- 		p_previous_execution_created_at	- Set only for a ContinueAsNew checkpoint: the superseded execution's creation time
-- 		p_approval_ids						- Parallel array: approvals to open; an ID already held opens nothing
-- 		p_approval_execution_ids			- Parallel array: the execution that asked for each
-- 		p_approval_task_scheduled_ids		- Parallel array: the request's sequence number within that execution
-- 		p_approval_group_names				- Parallel array: group asked to decide
-- 		p_approval_descriptions				- Parallel array: what the approver needs to know
-- 		p_approval_requested_ats			- Parallel array: when each was asked for
-- 		p_approval_expires_ats				- Parallel array: when each expires
-- 		p_approval_timeout_payloads			- Parallel array: the timeout message to queue for each
-- 		p_approval_timeout_available_ats	- Parallel array: when that message becomes deliverable, which is the expiry
-- 		p_closed_approval_ids				- Approvals of this instance to close without a decision
-- 		p_workflow_revives_for_rerun		- Parallel array to the workflow messages: TRUE makes a Completed, Failed
-- 											  or Terminated target claimable (see sp_send_messages); NULL for none
-- 		p_pending_events					- Names of the events the execution is waiting to receive: empty for none,
-- 											  NULL when not known
-- 		p_workflow_bootstrap_is_hidden		- Parallel array to the workflow messages: TRUE creates the instance that a message
-- 											  starts as hidden; a NULL array or element creates it visible
-- 		p_workflow_bootstrap_parent_instance_ids	- Parallel array to the workflow messages: the parent instance ID that the
-- 											  execution a message creates records; a NULL array or element records none.
-- 											  Each of the three parent arrays is read on its own: an array shorter than
-- 											  the others reads as NULL for its missing elements, and none decides what
-- 											  another one holds
-- 		p_workflow_bootstrap_parent_execution_ids	- Parallel array to the workflow messages: the parent execution ID, read as
-- 											  p_workflow_bootstrap_parent_instance_ids
-- 		p_workflow_bootstrap_parent_task_ids		- Parallel array to the workflow messages: the parent's task-scheduled ID for
-- 											  the sub-workflow call, read as p_workflow_bootstrap_parent_instance_ids
-- Notes		:Lock order. The instances rows of this instance and of every instance a workflow or timer message targets
-- 				are taken in ONE pass over the distinct keys, in ascending instance_id order (the database's default
-- 				collation, the comparator of every statement that orders instance ids), before the checkpoint writes
-- 				anything else, so that two checkpoints, or a checkpoint and a send (see sp_send_messages), over overlapping
-- 				instances never wait for each other. This instance's own row is locked FOR UPDATE at its place in that order
-- 				and the lock_token fence is checked there: a checkpoint that fails the fence may already have locked or
-- 				inserted rows of smaller keys, and they roll back with the failed call, which has applied no effect.
-- 				Every other key is locked FOR NO KEY UPDATE, the lock the visibility UPDATE takes on it: an entity target
-- 				too, whose signal is then serialized against sp_apply_entity_cleanup, since that procedure's FOR UPDATE
-- 				conflicts with it; or inserted, when the key is absent and a message of this call starts it, at its place in
-- 				the order, and when that insert lost to another transaction's insert of the same key the row that
-- 				transaction left is locked at the same position; or left alone, when it is absent and this call does not
-- 				create it. The visibility UPDATE of the other instances touches only keys the pass holds.
-- 				A key that appeared after the pass (a concurrent create or bootstrap committed it) is locked NOWAIT before that
-- 				UPDATE, never waited for, because the call holds larger keys by then. If another transaction holds it the
-- 				attempt fails with SQLSTATE 40001 and a message that begins 'late key', and the procedure repeats itself:
-- 				the work from the fence to the last UPDATE runs in a block with an exception handler, so everything the
-- 				failed attempt wrote and locked is released, and the repeat starts holding nothing and finds the key at its
-- 				place. At most five attempts are made; a fifth that ends in a late key raises SQLSTATE 40001 with that
-- 				message and applies nothing, which the store reports as a transient failure and the engine runs the turn
-- 				again. Only a late key is repeated: any other error (a fence failure, a lock token mismatch, a 40001 of
-- 				another origin, a deadlock) propagates unchanged. A key is never skipped: it is held, or absent and not
-- 				created by this call, or the call is aborted.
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
	p_workflow_bootstrap_parent_task_ids		INTEGER[]		DEFAULT NULL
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

	-- NOTIFY last, inside the transaction — Postgres only delivers on COMMIT, so a woken listener can never
	-- observe uncommitted work. A missed or spurious notify only costs latency, never correctness.
	PERFORM pg_notify(workflow.fn_notify_channel(p_hub, v_is_entity), p_instance_id);

	-- The change feed, on its own channel and also inside the transaction: this instance's turn, and each instance the turn
	-- started (the bootstrap above reports only what it actually created, so a signal to an existing entity is no creation).
	PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(p_instance_id, p_execution_id, 'Checkpointed'));
	FOREACH v_created_payload IN ARRAY COALESCE(v_created_payloads, ARRAY[]::TEXT[]) LOOP
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), v_created_payload);
	END LOOP;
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
	TEXT[], TIMESTAMPTZ[], TEXT[], BOOLEAN[], TEXT[], BOOLEAN[], TEXT[], TEXT[], INTEGER[]
)
	IS 'Realizes IWorkflowStore.CheckpointWorkflowAsync: the single atomic call applying one workflow turn''s complete effects, including sub-workflow target bootstrap (which removes the messages sent to a new non-entity target before it existed that are due no later than its start message), an optional ContinueAsNew transition, and the approvals the turn opens, closes or times out. The execution a bootstrap creates records the parent its message names, each parent array read on its own; the first checkpoint of an execution that is still Pending replaces the parent, all three columns together, when it names one, and a later checkpoint changes none. It locks the instance rows of this instance and of every target in one ascending pass, inserting at its place in it a target that a message of the call starts; a plain or entity key that appears after the pass and is held by another transaction makes the attempt fail with SQLSTATE 40001 and a message that begins ''late key''; the procedure repeats itself inside, at most five attempts, and the fifth aborts the call with that error, applying nothing. A workflow/timer message to another instance whose current execution has a future scheduled_start_time is held claimable no earlier than that instant. An instance that was already finished stays claimable for a revival that arrived while it was claimed. See the procedure header for the full parameter list.';

-- ====================================================================================================
-- Procedure	:workflow.sp_complete_step
-- Purpose		:Atomically applies a step invocation's completion: claimed-message delete and
-- 				response-message enqueue to the scheduling workflow's inbox. Realizes
-- 				IWorkflowStore.CompleteStepAsync. Fences on lock_token before any effect is applied.
-- Parameters:
-- 		p_hub							- Hub name
-- 		p_message_id					- The claimed step message's ID
-- 		p_lock_token					- Fencing token from the claim this call completes; NULL raises DT001
-- 		p_response_target_instance_id	- The workflow instance to deliver the response to
-- 		p_response_payload				- The serialized response TaskMessage
-- 		p_response_available_at		- When the response becomes deliverable (normally immediately)
-- Notes		:Takes the instances row of the step's instance, and of the response target when that is another instance
-- 				(ascending instance_id order), BEFORE the step row. A routine that replaces, purges or checkpoints an
-- 				instance holds the instance's row first and then deletes or inserts its step rows, so a completion that
-- 				held the step row while it waited for the instance row would wait for a routine that waits for the
-- 				step row. Taking the instance row first makes the completion wait where the others wait, holding
-- 				nothing. A completion that fails (no such step, a token mismatch) has waited for the instance row too.
-- 				A response target that is leased keeps visible_at at locked_until, so that it stays out of the ready
-- 				range of the claim index until its lease ends.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_complete_step(
	p_hub							TEXT,
	p_message_id					UUID,
	p_lock_token					UUID,
	p_response_target_instance_id	TEXT,
	p_response_payload				TEXT,
	p_response_available_at			TIMESTAMPTZ	DEFAULT NULL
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

	PERFORM pg_notify(workflow.fn_notify_channel(p_hub, p_response_target_instance_id LIKE '@%@%'), p_response_target_instance_id);

	-- The change feed: the step is gone from the queue. Named by the step's own instance and execution, which the step message
	-- recorded when it was scheduled, not by where the response goes.
	PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_step_instance_id, v_step_execution_id, 'StepCompleted'));
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_complete_step(TEXT, UUID, UUID, TEXT, TEXT, TIMESTAMPTZ)
	IS 'Realizes IWorkflowStore.CompleteStepAsync: claimed-message delete and response-message enqueue, atomically. Takes the instance row (the step''s instance and the response target, ascending) before the step row, so it never holds a step row while it waits for an instance row.';

-- ====================================================================================================
-- Procedure	:workflow.sp_create_workflow
-- Purpose		:Atomically creates a brand-new workflow instance: dedupe check, instance-row
-- 				insert/replace, execution-row insert, and start-message enqueue. Realizes
-- 				IWorkflowStore.CreateWorkflowAsync.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_instance_id			- Workflow instance ID
-- 		p_execution_id			- New execution's ID
-- 		p_execution_created_at	- New execution's creation time (partition key)
-- 		p_name, p_version		- Workflow type identity
-- 		p_start_message_payload	- The serialized ExecutionStarted TaskMessage
-- 		p_tags					- User-supplied, queryable key/value tags, or NULL for none
-- 		p_scheduled_start_time	- Deferred-start time, or NULL to make the instance claimable immediately.
-- 								  Recorded on executions as given, but clamped no earlier than "now" for the
-- 								  instance's actual claim-visibility (a past deferred start means "now", not
-- 								  "already overdue" — the queue has no way to run a claim retroactively)
-- 		p_dedupe_statuses		- Statuses an existing same-ID instance is allowed to be in for this call to
-- 								  proceed (replacing it); any other existing status raises DT002. Every entry
-- 								  must itself be terminal, or the call raises DT005 before touching any row —
-- 								  replacing a Running/Pending/Suspended instance would destroy history a live
-- 								  claim may be replaying from. NULL names no status, like an empty list; a NULL element
-- 								  raises DT005.
-- 		p_is_hidden				- TRUE creates the instance hidden; FALSE or NULL visible. A replacement takes this
-- 								  value too, whatever the replaced instance had
-- Notes		:A message sent to p_instance_id while no instance had that ID waits in messages all the same, because
-- 				nothing refuses a send to a non-entity ID that has no row (see sp_send_messages). Left there, it would
-- 				be claimed with the new instance: it is older than the start message, so fn_claim_workflow delivers it
-- 				ahead of the start message (the engine copes, applying the start message first, but a new instance is
-- 				meant to open with it). So creating a new instance removes the messages already queued for its ID that
-- 				are due no later than its start message (p_scheduled_start_time, or
-- 				now); one that falls due later stays, and is delivered after the start message. That happens before
-- 				the start message is queued, so it can never remove it. Replacing a finished instance removes all of
-- 				its messages instead.
-- 				Lock order: the hub row FOR KEY SHARE (see sp_lock_hub), then the instance row.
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
	p_is_hidden				BOOLEAN	DEFAULT FALSE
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

	PERFORM pg_notify(workflow.fn_notify_channel(p_hub, p_instance_id LIKE '@%@%'), p_instance_id);

	-- The change feed: a created instance, or a finished one replaced by a new execution under the same id.
	PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(p_instance_id, p_execution_id, 'Created'));
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_create_workflow(TEXT, TEXT, TEXT, TIMESTAMPTZ, TEXT, TEXT, TEXT, JSONB, TIMESTAMPTZ, TEXT[], BOOLEAN)
	IS 'Realizes IWorkflowStore.CreateWorkflowAsync: dedupe check, instance-row insert/replace (a replacement removes the old instance''s history, messages, approvals and logs; a new instance removes the messages sent to its ID before it existed that are due no later than its start message), execution-row insert, and start-message enqueue, atomically. Raises DT002 when an existing same-ID instance is not in a dedupe-permitted status, or DT005 when p_dedupe_statuses itself names a non-terminal status or holds a NULL element.';

-- ====================================================================================================
-- Procedure	:workflow.sp_send_messages
-- Purpose		:Sends messages directly, outside a workflow checkpoint — for example, an externally
-- 				raised event or a force-terminate signal. Realizes IWorkflowMessageTransport.SendMessagesAsync.
-- 				Bootstraps a target's instances/executions rows when the message itself starts a new
-- 				instance (an entity auto-start signal, most commonly — see sp_checkpoint_workflow's
-- 				header for why this same bootstrap is needed on the workflow-message path too). Every
-- 				target's instances row is locked first, in one pass over the distinct targets in ascending instance_id
-- 				order (see Notes). An entity-shaped target's row is locked FOR UPDATE, which serializes this procedure
-- 				against a concurrent sp_apply_entity_cleanup call on the same row: see that procedure's own header for
-- 				the race this closes.
--
-- 				A message to a leased target leaves its visible_at at locked_until, so that a claimed instance stays out
-- 				of the ready range of the claim index until its lease ends.
--
-- 				A finished instance's inbox is a dead letter, with two exceptions that revive it: a message with
-- 				p_revives_terminal_instance makes a 'Failed' instance claimable, and one with p_revives_for_rerun
-- 				a 'Completed', 'Failed' or 'Terminated' one. The instance then stays claimable until a checkpoint
-- 				consumes the message: nothing else it is sent takes the visibility away, and the claim delivers every
-- 				pending message, dead letters included. A visible instance is never purged or dropped with a partition.
--
-- 				A message to a non-entity ID that has no instances row is queued all the same, to wait for an instance
-- 				created under that ID (only an entity target is skipped, below). What creates that instance removes what
-- 				is already due: sp_create_workflow, and the bootstrap below when a message of this call starts a
-- 				non-entity instance (a sub-workflow with a caller-chosen ID), so that such a message does not reach the
-- 				instance ahead of its start. The bootstrap removes the messages due no later than the start message of
-- 				this call for that ID, and only for an ID it created: one that falls due later stays, an entity target
-- 				loses nothing, and neither does a target the bootstrap found already existing. That happens before this
-- 				call's own messages are queued, so it can never remove one of them.
-- Parameters:
-- 		p_hub								- Hub name
-- 		p_target_instance_ids				- Parallel array: target instance IDs
-- 		p_payloads							- Parallel array: serialized TaskMessage payloads
-- 		p_available_ats						- Parallel array: availability times
-- 		p_revives_terminal_instance		- Parallel array: TRUE makes a 'Failed' target claimable (a rewind)
-- 		p_bootstrap_execution_ids			- Parallel array: NULL unless this message starts a new instance
-- 		p_bootstrap_execution_created_ats	- Parallel array: NULL unless this message starts a new instance
-- 		p_bootstrap_names					- Parallel array: NULL unless this message starts a new instance
-- 		p_bootstrap_versions				- Parallel array: NULL unless this message starts a new instance
-- 		p_revives_for_rerun				- Parallel array: TRUE makes a 'Completed', 'Failed' or 'Terminated' target
-- 											  claimable (a request to run again from a task); NULL for none
-- 		p_bootstrap_is_hidden				- Parallel array: TRUE creates the instance that the message starts as hidden; a
-- 											  NULL array or element creates it visible
-- 		p_bootstrap_parent_instance_ids		- Parallel array: the parent instance ID that the execution the message creates
-- 											  records; a NULL array or element records none. Each of the three parent arrays is
-- 											  read on its own: an array shorter than the others reads as NULL for its missing
-- 											  elements, and none decides what another one holds
-- 		p_bootstrap_parent_execution_ids	- Parallel array: the parent execution ID, read as p_bootstrap_parent_instance_ids
-- 		p_bootstrap_parent_task_ids			- Parallel array: the parent's task-scheduled ID for this sub-workflow call, read as
-- 											  p_bootstrap_parent_instance_ids
-- Notes		:Lock order. First the hub row, FOR KEY SHARE (see sp_lock_hub). The instances rows of the targets are then taken
-- 				in ONE pass over the distinct targets, in ascending
-- 				instance_id order (the database's default collation, the comparator of every statement that orders
-- 				instance ids), before the call writes anything else. At each key the pass locks the row that exists
-- 				(an entity target FOR UPDATE, any other target FOR NO KEY UPDATE, the lock the visibility UPDATE takes);
-- 				inserts the row when the key is absent and a message of this call starts it, and when that insert
-- 				lost to another transaction's insert of the same key locks the row that transaction left, at the same
-- 				position; or leaves the key alone, when it is absent and this call does not create it. Two calls over
-- 				overlapping keys meet at the smallest key they share, and the one behind waits there holding only smaller
-- 				keys, so they never wait for each other, and the visibility UPDATE touches only keys the pass holds. A
-- 				call whose only target is one plain instance that no message of the call starts skips the pass: it
-- 				cannot lock out of order and its UPDATE takes the one lock it always took.
-- 				A plain key that appeared after the pass (a concurrent create or bootstrap committed it) is locked
-- 				NOWAIT before the visibility UPDATE, never waited for, because the call holds larger keys by then. If
-- 				another transaction holds it the attempt fails with SQLSTATE 40001 and a message that begins 'late key',
-- 				and the procedure repeats itself: the work from the first lock to the visibility UPDATE runs in a block
-- 				with an exception handler, so everything the failed attempt wrote and locked is released, and the repeat
-- 				starts holding nothing and finds the key at its place. At most five attempts are made; a fifth that ends
-- 				in a late key raises SQLSTATE 40001 with that message and applies nothing, which the store reports as a
-- 				transient failure for the caller to repeat. Only a late key is repeated: any other error, a 40001 of
-- 				another origin included, propagates unchanged. A key is never skipped: it is held, or absent and not
-- 				created by this call, or the call is aborted.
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
	p_bootstrap_parent_task_ids			INTEGER[]	DEFAULT NULL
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

	FOR v_target IN SELECT DISTINCT u.target FROM unnest(p_target_instance_ids) AS u(target) ORDER BY u.target LOOP
		PERFORM pg_notify(workflow.fn_notify_channel(p_hub, v_target LIKE '@%@%'), v_target);
	END LOOP;

	-- The change feed signals only the instances this call created, which the bootstrap above reports: a message that waits in
	-- an inbox changes nothing an instance shows until it checkpoints, and that checkpoint is signalled.
	FOREACH v_created_payload IN ARRAY COALESCE(v_created_payloads, ARRAY[]::TEXT[]) LOOP
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), v_created_payload);
	END LOOP;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_send_messages(TEXT, TEXT[], TEXT[], TIMESTAMPTZ[], BOOLEAN[], TEXT[], TIMESTAMPTZ[], TEXT[], TEXT[], BOOLEAN[], BOOLEAN[], TEXT[], TEXT[], INTEGER[])
	IS 'Realizes IWorkflowMessageTransport.SendMessagesAsync: locks the instance row of every target in one ascending pass (an entity target FOR UPDATE), creating at its place in that pass a target that a message of the call starts (a bootstrap that creates a non-entity instance removes the messages sent to its ID before it existed that are due no later than its start message), bulk message insert, and instance visibility recomputation for the rows held, outside any checkpoint. The execution a bootstrap creates records the parent its message names, each parent array read on its own. A plain instance that appears after the pass and is held by another transaction makes the attempt fail with SQLSTATE 40001 and a message that begins ''late key''; the procedure repeats itself inside, at most five attempts, and the fifth aborts the call with that error, applying nothing. A target whose current execution has a future scheduled_start_time is held claimable no earlier than that instant. A finished target becomes claimable only for a message that revives it.';

-- ====================================================================================================
-- Procedure	:workflow.sp_renew_workflow_lock
-- Purpose		:Extends a workflow claim's lease. Realizes IWorkflowMessageTransport.RenewWorkflowLockAsync.
-- 				Takes the instance row FOR NO KEY UPDATE (pk_instances): the key does not change, so a log
-- 				append or a foreign-key check (FOR KEY SHARE) does not wait for a renewal.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_instance_id			- Claimed instance's ID
-- 		p_lock_token			- Fencing token from the original claim
-- 		p_lease_duration		- How long the renewed lease lasts from now
-- 		p_new_locked_until		- OUT: the lease's new expiry time
-- Errors		:DT001 when p_lock_token is NULL or is not the token that holds the row; 22023 when p_lease_duration is NULL or
-- 				not positive
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_renew_workflow_lock(
	p_hub					TEXT,
	p_instance_id			TEXT,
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
	FROM workflow.instances
	WHERE hub = p_hub AND instance_id = p_instance_id
	FOR NO KEY UPDATE;

	-- A row nobody holds has a NULL token of its own, which a NULL p_lock_token must not match.
	IF NOT FOUND OR p_lock_token IS NULL OR v_current_lock_token IS DISTINCT FROM p_lock_token THEN
		RAISE EXCEPTION 'Lock token mismatch for workflow instance % in hub %.', p_instance_id, p_hub
			USING ERRCODE = 'DT001';
	END IF;

	p_new_locked_until := CURRENT_TIMESTAMP + p_lease_duration;

	UPDATE workflow.instances
	SET locked_until = p_new_locked_until,
		visible_at = p_new_locked_until,
		updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
	WHERE hub = p_hub AND instance_id = p_instance_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_renew_workflow_lock(TEXT, TEXT, UUID, INTERVAL, TIMESTAMPTZ)
	IS 'Realizes IWorkflowMessageTransport.RenewWorkflowLockAsync. Raises DT001 on a fencing mismatch or a NULL token, and 22023 for a lease that is NULL or not positive.';

-- ====================================================================================================
-- Procedure	:workflow.sp_renew_step_lock
-- Purpose		:Extends a step claim's lease. Realizes IWorkflowMessageTransport.RenewStepLockAsync. Takes
-- 				the step row FOR NO KEY UPDATE (pk_step_messages), as its key does not change.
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
		visible_at = p_new_locked_until
	WHERE hub = p_hub AND message_id = p_message_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_renew_step_lock(TEXT, UUID, UUID, INTERVAL, TIMESTAMPTZ)
	IS 'Realizes IWorkflowMessageTransport.RenewStepLockAsync. Raises DT001 on a fencing mismatch or a NULL token, and 22023 for a lease that is NULL or not positive.';

-- ====================================================================================================
-- Procedure	:workflow.sp_abandon_workflow
-- Purpose		:Abandons a workflow claim without completing it. With no p_retry_delay, the instance
-- 				becomes immediately reclaimable — the original behavior. With p_retry_delay, it instead
-- 				enters a backoff hold: unclaimable until the delay elapses, even if a new message arrives
-- 				for it in the meantime. Realizes IWorkflowMessageTransport.AbandonWorkflowAsync. Best-effort:
-- 				a stale p_lock_token simply matches zero rows — never raises, since this is itself called
-- 				from error paths.
-- 				A backoff hold works by minting a FRESH lock_token with locked_until = now + p_retry_delay,
-- 				rather than only pushing visible_at forward. fn_claim_workflow's eligibility check is
-- 				"visible_at <= now AND (lock_token IS NULL OR locked_until <= now)" — a non-NULL lock_token
-- 				forces the locked_until half of that check, which nothing else in this schema can pull
-- 				backward. The token also keeps visible_at in place: the routines that queue a message
-- 				(sp_checkpoint_workflow, sp_send_messages, sp_complete_step, sp_resolve_approval) leave a
-- 				leased target's visible_at at locked_until, so a message arriving mid-hold does not cut the
-- 				hold short. The fresh token also fences out the abandoning worker itself —
-- 				it no longer holds a token that matches, so a stray renew/checkpoint call using the old one
-- 				is rejected rather than silently extending or ending the hold early.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- Claimed instance's ID
-- 		p_lock_token	- Fencing token from the original claim
-- 		p_retry_delay	- How long to hold the instance unclaimable, or NULL (the default) for immediate release
-- ====================================================================================================

CREATE OR REPLACE PROCEDURE workflow.sp_abandon_workflow(
	p_hub			TEXT,
	p_instance_id	TEXT,
	p_lock_token	UUID,
	p_retry_delay	INTERVAL DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	UPDATE workflow.instances
	SET lock_token = CASE WHEN p_retry_delay IS NULL THEN NULL ELSE public.uuid_generate_v4() END,
		locked_by = NULL,
		locked_until = CASE WHEN p_retry_delay IS NULL THEN NULL ELSE CURRENT_TIMESTAMP + p_retry_delay END,
		visible_at = CASE WHEN p_retry_delay IS NULL THEN COALESCE(pending_at, CURRENT_TIMESTAMP)
							ELSE GREATEST(COALESCE(pending_at, CURRENT_TIMESTAMP), CURRENT_TIMESTAMP + p_retry_delay) END,
		updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
	WHERE hub = p_hub AND instance_id = p_instance_id AND lock_token = p_lock_token;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_abandon_workflow(TEXT, TEXT, UUID, INTERVAL)
	IS 'Realizes IWorkflowMessageTransport.AbandonWorkflowAsync. Best-effort no-op on a fencing mismatch — never raises. A non-NULL p_retry_delay holds the instance unclaimable via a fresh fencing token instead of releasing it immediately — see this procedure''s own header for why.';

-- ====================================================================================================
-- Procedure	:workflow.sp_release_workflow
-- Purpose		:Releases a workflow claim without completing it, for intentional shutdown or a batch the
-- 				dispatcher chose not to act on. Realizes IWorkflowMessageTransport.ReleaseWorkflowAsync. Same
-- 				best-effort semantics as sp_abandon_workflow — never raises on a fencing mismatch. Decrements
-- 				dequeue_count (floored at 0) rather than resetting it: a release is not a failure, but it is
-- 				also not the "this turn genuinely made progress" signal a successful sp_checkpoint_workflow
-- 				is, so it only partially forgives a prior failure streak instead of erasing it outright.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- Claimed instance's ID
-- 		p_lock_token	- Fencing token from the original claim
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_release_workflow(
	p_hub			TEXT,
	p_instance_id	TEXT,
	p_lock_token	UUID
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	UPDATE workflow.instances
	SET lock_token = NULL, locked_by = NULL, locked_until = NULL,
		visible_at = COALESCE(pending_at, CURRENT_TIMESTAMP),
		dequeue_count = GREATEST(dequeue_count - 1, 0),
		updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
	WHERE hub = p_hub AND instance_id = p_instance_id AND lock_token = p_lock_token;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_release_workflow(TEXT, TEXT, UUID)
	IS 'Realizes IWorkflowMessageTransport.ReleaseWorkflowAsync. Best-effort no-op on a fencing mismatch — never raises. Decrements dequeue_count (floored at 0) rather than resetting it — see this procedure''s own header for why.';

-- ====================================================================================================
-- Procedure	:workflow.sp_abandon_step
-- Purpose		:Abandons a step claim without completing it. With no p_retry_delay, the message becomes
-- 				immediately reclaimable — the original behavior. With p_retry_delay, it instead enters a
-- 				backoff hold via a fresh fencing token, the step-message counterpart of
-- 				sp_abandon_workflow's own hold — see that procedure's header for why a fresh lock_token,
-- 				not just a pushed-forward visible_at, is what makes the hold survive a concurrent
-- 				sp_complete_step's visible_at recompute on a different message. Realizes
-- 				IWorkflowMessageTransport.AbandonStepAsync. Best-effort: a stale p_lock_token simply matches
-- 				zero rows — never raises.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_message_id	- Claimed message's ID
-- 		p_lock_token	- Fencing token from the original claim
-- 		p_retry_delay	- How long to hold the message unclaimable, or NULL (the default) for immediate release
-- ====================================================================================================

CREATE OR REPLACE PROCEDURE workflow.sp_abandon_step(
	p_hub			TEXT,
	p_message_id	UUID,
	p_lock_token	UUID,
	p_retry_delay	INTERVAL DEFAULT NULL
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

	-- The change feed: the step reads as queued again. Only when the claim was still held: a stale token matched nothing.
	IF FOUND THEN
		PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_instance_id, v_execution_id, 'StepAbandoned'));
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_abandon_step(TEXT, UUID, UUID, INTERVAL)
	IS 'Realizes IWorkflowMessageTransport.AbandonStepAsync. Best-effort no-op on a fencing mismatch — never raises. A non-NULL p_retry_delay holds the message unclaimable via a fresh fencing token instead of releasing it immediately — see this procedure''s own header for why.';

-- ====================================================================================================
-- Approval Routines
-- ====================================================================================================
-- IWorkflowApprovalStore's own surface; opening, closing and timing out happen in sp_checkpoint_workflow. Every
-- route out of Pending runs under the asking instance's row lock and through sp_complete_approvals.

-- ====================================================================================================
-- Procedure	:workflow.sp_resolve_approval
-- Purpose		:Records a decision and queues it to the workflow, if the approval still accepts one. Realizes
-- 				IWorkflowApprovalStore.ResolveApprovalAsync. A compare-and-set serialized on the instance's row
-- 				lock, which checkpoints, creates and purges take too: of any number of decisions for one
-- 				approval, at most one is accepted. Checked in this order:
-- 					NotAllowed		- No decision, or no instance to address it to; checked before any row is read
-- 					NotFound		- No approval has this ID
-- 					NotAllowed		- The message is addressed to another instance than the one that asked
-- 					NotAllowed		- A TimeOut decision: only the timeout message queued with the approval records one
-- 					Expired			- Pending or timed out, and its expiry has passed
-- 					AlreadyResolved	- Not pending, or the execution that asked is no longer current or has finished
-- 					Accepted		- Otherwise
-- 				Only Accepted changes anything. The expiry is measured with clock_timestamp() after the lock is
-- 				held, so a decision cannot be accepted once a claim could already have delivered the timeout.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_approval_id			- The approval being decided
-- 		p_decision				- The decision: 'TimeOut', 'Approve' or 'Deny'; any other name raises SQLSTATE 22023,
-- 								  and NULL answers NotAllowed
-- 		p_reason				- Reason to record, or NULL
-- 		p_decided_by			- Who decided, or NULL
-- 		p_target_instance_id	- Instance the decision message is addressed to; NULL, empty or another instance than the
-- 								  one that asked answers NotAllowed
-- 		p_payload				- The serialized decision message
-- 		p_available_at			- When it becomes deliverable, or NULL for at once
-- 		p_result				- OUT: one of the five names above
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
	INOUT p_result			TEXT	DEFAULT NULL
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

	PERFORM pg_notify(workflow.fn_notify_channel(p_hub, p_target_instance_id LIKE '@%@%'), p_target_instance_id);

	-- The change feed: the decision is part of what the asking instance shows, whether or not its workflow has turned on it yet.
	PERFORM pg_notify(workflow.fn_change_channel(p_hub), workflow.fn_change_payload(v_instance_id, v_execution_id, 'ApprovalResolved'));
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_resolve_approval(TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, TIMESTAMPTZ, TEXT)
	IS 'Realizes IWorkflowApprovalStore.ResolveApprovalAsync: an atomic compare-and-set on the instance''s row lock that records an accepted decision, removes the timeout message and enqueues the decision. A message addressed to another instance than the one that asked answers NotAllowed.';

-- ====================================================================================================
-- Function		:workflow.fn_get_approval
-- Purpose		:Gets one approval. Realizes IWorkflowApprovalStore.GetApprovalAsync.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_approval_id	- Approval ID
-- Returns		:Zero or one row.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_approval(
	p_hub			TEXT,
	p_approval_id	TEXT
)
RETURNS TABLE (
	approval_id			TEXT,
	instance_id			TEXT,
	execution_id		TEXT,
	task_scheduled_id	INTEGER,
	group_name			TEXT,
	description			TEXT,
	requested_at		TIMESTAMPTZ,
	expires_at			TIMESTAMPTZ,
	status				TEXT,
	reason				TEXT,
	decided_by			TEXT,
	completed_at		TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	IF NOT EXISTS (SELECT 1 FROM workflow.approvals a WHERE a.hub = p_hub AND a.approval_id = p_approval_id) THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'approvals', ARRAY[jsonb_build_object('hub', p_hub, 'approval_id', p_approval_id)]);

	RETURN QUERY
	SELECT
		a.approval_id, a.instance_id, a.execution_id, a.task_scheduled_id, a.group_name, a.description,
		a.requested_at, a.expires_at, a.status, a.reason, a.decided_by, a.completed_at
	FROM workflow.approvals a
	WHERE a.hub = p_hub AND a.approval_id = p_approval_id;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_approval(TEXT, TEXT)
	IS 'Realizes IWorkflowApprovalStore.GetApprovalAsync.';

-- ====================================================================================================
-- Function		:workflow.fn_query_approvals
-- Purpose		:Runs a filtered, keyset-paginated query over approvals, oldest request first. Realizes
-- 				IWorkflowApprovalStore.QueryApprovalsAsync. Every filter is optional and they combine with AND.
-- Parameters:
-- 		p_hub							- Hub name
-- 		p_group_names					- Groups to include, ignoring case; NULL for every group, empty for none
-- 		p_instance_id					- Instance filter, or NULL
-- 		p_statuses						- Statuses to include; NULL for every status, empty for none
-- 		p_page_size						- Maximum rows to return, held to 1..1000; NULL means 100
-- 		p_continuation_requested_at/approval_id	- Keyset cursor from a prior page's last row, or NULL for the first;
-- 										  one without the other raises SQLSTATE 22023
-- Returns		:Up to p_page_size approvals, ordered by (requested_at, approval_id).
-- Notes		:plan_cache_mode forces a plan for the filters actually given: a generic plan for the optional
-- 				filters cannot use the keyset or the partial index.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_query_approvals(
	p_hub							TEXT,
	p_group_names					TEXT[]						DEFAULT NULL,
	p_instance_id					TEXT				DEFAULT NULL,
	p_statuses						TEXT[]	DEFAULT NULL,
	p_page_size						INTEGER						DEFAULT 100,
	p_continuation_requested_at		TIMESTAMPTZ					DEFAULT NULL,
	p_continuation_approval_id		TEXT				DEFAULT NULL
)
RETURNS TABLE (
	approval_id			TEXT,
	instance_id			TEXT,
	execution_id		TEXT,
	task_scheduled_id	INTEGER,
	group_name			TEXT,
	description			TEXT,
	requested_at		TIMESTAMPTZ,
	expires_at			TIMESTAMPTZ,
	status				TEXT,
	reason				TEXT,
	decided_by			TEXT,
	completed_at		TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_row RECORD;
	v_page_size INTEGER := LEAST(GREATEST(COALESCE(p_page_size, 100), 1), 1000);
BEGIN
	IF (p_continuation_requested_at IS NULL) <> (p_continuation_approval_id IS NULL) THEN
		RAISE EXCEPTION 'p_continuation_requested_at and p_continuation_approval_id are given together or not at all.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- A single materializing pass: see fn_query_workflows for why the audit can follow the buffered rows.
	FOR v_row IN
		SELECT
			a.approval_id, a.instance_id, a.execution_id, a.task_scheduled_id, a.group_name, a.description,
			a.requested_at, a.expires_at, a.status, a.reason, a.decided_by, a.completed_at
		FROM workflow.approvals a
		WHERE a.hub = p_hub
			AND (p_group_names IS NULL OR upper(a.group_name) IN (SELECT upper(g.wanted) FROM unnest(p_group_names) AS g(wanted)))
			AND (p_instance_id IS NULL OR a.instance_id = p_instance_id)
			AND (p_statuses IS NULL OR a.status = ANY(p_statuses))
			AND (
				p_continuation_requested_at IS NULL
				OR (a.requested_at, a.approval_id) > (p_continuation_requested_at, p_continuation_approval_id)
			)
		ORDER BY a.requested_at, a.approval_id
		LIMIT v_page_size
	LOOP
		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', p_hub, 'approval_id', v_row.approval_id));

		approval_id := v_row.approval_id;
		instance_id := v_row.instance_id;
		execution_id := v_row.execution_id;
		task_scheduled_id := v_row.task_scheduled_id;
		group_name := v_row.group_name;
		description := v_row.description;
		requested_at := v_row.requested_at;
		expires_at := v_row.expires_at;
		status := v_row.status;
		reason := v_row.reason;
		decided_by := v_row.decided_by;
		completed_at := v_row.completed_at;

		RETURN NEXT;
	END LOOP;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'approvals', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_query_approvals(TEXT, TEXT[], TEXT, TEXT[], INTEGER, TIMESTAMPTZ, TEXT)
	IS 'Realizes IWorkflowApprovalStore.QueryApprovalsAsync. Keyset-paginated on (requested_at, approval_id), oldest first, at most 1000 rows a page; group names match ignoring case. Half a cursor raises SQLSTATE 22023.';

-- ====================================================================================================
-- Function		:workflow.fn_claim_approval_notice
-- Purpose		:Leases one waiting approval notice. A claim routine (see "Claim and Dequeue Routines"): it writes
-- 				lease columns only, and uses FOR UPDATE SKIP LOCKED so that two dispatchers never hold one
-- 				notice. A closing notice is passed over while the opening one of its approval is still there.
-- 				Realizes IWorkflowApprovalStore.TryClaimApprovalNoticeAsync; the caller owns the wait.
-- Parameters:
-- 		p_hub				- Hub name
-- 		p_locked_by			- Diagnostic identifier of the claimant
-- 		p_lease_duration	- How long the claim's lease lasts before the notice becomes reclaimable; NULL or not
-- 							  greater than zero raises SQLSTATE 22023
-- Returns		:Zero or one row: the notice, its lease, and the approval it is about as it stands now, which for a
-- 				closing notice is how it ended (status, reason, decided_by, completed_at).
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_claim_approval_notice(
	p_hub				TEXT,
	p_locked_by			TEXT,
	p_lease_duration	INTERVAL
)
RETURNS TABLE (
	notice_id			UUID,
	kind				TEXT,
	lock_token			UUID,
	locked_until		TIMESTAMPTZ,
	dequeue_count		INTEGER,
	approval_id			TEXT,
	instance_id			TEXT,
	execution_id		TEXT,
	task_scheduled_id	INTEGER,
	group_name			TEXT,
	description			TEXT,
	requested_at		TIMESTAMPTZ,
	expires_at			TIMESTAMPTZ,
	status				TEXT,
	reason				TEXT,
	decided_by			TEXT,
	completed_at		TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_notice_id		UUID;
	v_kind			TEXT;
	v_approval_id	TEXT;
	v_lock_token	UUID := public.uuid_generate_v4();
	v_locked_until	TIMESTAMPTZ := CURRENT_TIMESTAMP + p_lease_duration;
	v_dequeue_count	INTEGER;
BEGIN
	IF p_lease_duration IS NULL OR p_lease_duration <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_lease_duration must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	SELECT n.notice_id INTO v_notice_id
	FROM workflow.approval_notices n
	WHERE n.hub = p_hub
		AND n.visible_at <= CURRENT_TIMESTAMP
		AND (
			n.kind = 'Opened'
			OR NOT EXISTS (
				SELECT 1 FROM workflow.approval_notices o
				WHERE o.hub = n.hub AND o.approval_id = n.approval_id AND o.kind = 'Opened'
			)
		)
	ORDER BY n.visible_at
	FOR UPDATE SKIP LOCKED
	LIMIT 1;

	IF v_notice_id IS NULL THEN
		RETURN;
	END IF;

	UPDATE workflow.approval_notices AS upd
	SET lock_token = v_lock_token,
		locked_by = p_locked_by,
		locked_until = v_locked_until,
		visible_at = v_locked_until,
		dequeue_count = upd.dequeue_count + 1
	WHERE upd.hub = p_hub AND upd.notice_id = v_notice_id
	RETURNING upd.approval_id, upd.kind, upd.dequeue_count
	INTO v_approval_id, v_kind, v_dequeue_count;

	CALL core.sp_record_row_access_set('workflow', 'approvals', ARRAY[jsonb_build_object('hub', p_hub, 'approval_id', v_approval_id)]);

	RETURN QUERY
	SELECT
		v_notice_id, v_kind, v_lock_token, v_locked_until, v_dequeue_count,
		a.approval_id, a.instance_id, a.execution_id, a.task_scheduled_id, a.group_name, a.description,
		a.requested_at, a.expires_at, a.status, a.reason, a.decided_by, a.completed_at
	FROM workflow.approvals a
	WHERE a.hub = p_hub AND a.approval_id = v_approval_id;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_claim_approval_notice(TEXT, TEXT, INTERVAL)
	IS 'Claim routine (see "Claim and Dequeue Routines"): leases one waiting approval notice, writing only lease columns, and returns the approval it is about with its status and reason. A closing notice waits for the opening one of its approval to be acknowledged. A NULL or non-positive lease raises 22023.';

-- ====================================================================================================
-- Procedure	:workflow.sp_acknowledge_approval_notice
-- Purpose		:Removes a delivered notice. Realizes IWorkflowApprovalStore.AcknowledgeApprovalNoticeAsync.
-- 				Raises DT001 when the notice was claimed again since, or is gone.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_notice_id		- Delivered notice's ID
-- 		p_lock_token	- Fencing token from its claim
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_acknowledge_approval_notice(
	p_hub			TEXT,
	p_notice_id		UUID,
	p_lock_token	UUID
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	DELETE FROM workflow.approval_notices
	WHERE hub = p_hub AND notice_id = p_notice_id AND lock_token = p_lock_token;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'Lock token mismatch for approval notice % in hub %.', p_notice_id, p_hub
			USING ERRCODE = 'DT001';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_acknowledge_approval_notice(TEXT, UUID, UUID)
	IS 'Realizes IWorkflowApprovalStore.AcknowledgeApprovalNoticeAsync. Raises DT001 on a fencing mismatch or a notice that is gone.';

-- ====================================================================================================
-- Procedure	:workflow.sp_abandon_approval_notice
-- Purpose		:Gives up a notice that was not delivered, holding it back for a delay. Realizes
-- 				IWorkflowApprovalStore.AbandonApprovalNoticeAsync. Best-effort: a stale p_lock_token matches
-- 				no row and never raises. Nothing else moves a notice's visible_at, so the delay holds without
-- 				the fresh lock token sp_abandon_step needs.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_notice_id		- Claimed notice's ID
-- 		p_lock_token	- Fencing token from its claim
-- 		p_retry_delay	- How long before it can be claimed again; NULL means at once
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_abandon_approval_notice(
	p_hub			TEXT,
	p_notice_id		UUID,
	p_lock_token	UUID,
	p_retry_delay	INTERVAL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	UPDATE workflow.approval_notices
	SET lock_token = NULL,
		locked_by = NULL,
		locked_until = NULL,
		visible_at = CURRENT_TIMESTAMP + COALESCE(p_retry_delay, INTERVAL '0')
	WHERE hub = p_hub AND notice_id = p_notice_id AND lock_token = p_lock_token;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_abandon_approval_notice(TEXT, UUID, UUID, INTERVAL)
	IS 'Realizes IWorkflowApprovalStore.AbandonApprovalNoticeAsync. Best-effort no-op on a fencing mismatch; never drops a notice.';

-- ====================================================================================================
-- Lifecycle Routines
-- ====================================================================================================

-- ====================================================================================================
-- Procedure	:workflow.sp_ensure_hub
-- Purpose		:Registers a hub if it is not already registered. Realizes the storage-provisioning
-- 				half of IWorkflowStoreLifecycle.CreateIfNotExistsAsync (schema objects themselves are created by
-- 				running this script, not by this routine). Idempotent.
-- Parameters:
-- 		p_name	- Hub name
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_ensure_hub(
	p_name	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	INSERT INTO workflow.hubs (name)
	VALUES (p_name)
	ON CONFLICT (name) DO NOTHING;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_ensure_hub(TEXT)
	IS 'Registers a hub if not already registered. Idempotent. Realizes IWorkflowStoreLifecycle.CreateIfNotExistsAsync''s registration half.';

-- ====================================================================================================
-- Procedure	:workflow.sp_lock_hub
-- Purpose		:Takes the row of a hub FOR KEY SHARE, for the routines that create rows of a hub, so that sp_delete_hub
-- 				waits for them. A call that saw the row and finds it gone after waiting for a deletion fails, so that it writes
-- 				nothing under the name of the deleted hub. A hub that has no row when the call looks is not refused: not every
-- 				writer registers its hub first.
-- Parameters:
-- 		p_hub	- Hub name
-- Errors		:DT003 when the hub's row was deleted between the look and the lock
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_lock_hub(
	p_hub	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	-- Two statements, each with a snapshot of its own: the first does not wait and sees the row of a hub that is being
	-- deleted, the second waits for that deletion and then finds nothing.
	IF NOT EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub) THEN
		RETURN;
	END IF;

	PERFORM 1 FROM workflow.hubs AS h WHERE h.name = p_hub FOR KEY SHARE;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'Hub % was deleted while this call waited for it; nothing was written.', p_hub
			USING ERRCODE = 'DT003';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_lock_hub(TEXT)
	IS 'Takes a hub''s row FOR KEY SHARE for a routine that creates rows of the hub. Raises DT003 when the row was there and a deletion removed it while the call waited; a hub with no row is not refused.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_hub
-- Purpose		:Deletes a hub's storage and every instance it holds, approvals and their notices included, forgets
-- 				its workers, and, for a hub that has a row in hubs, deletes that row and deactivates every API key the
-- 				hub issued. A name with no row keeps its keys: the application role may run this for any name, and
-- 				must not be able to deactivate the keys of one that is no hub here. Realizes
-- 				IWorkflowStoreLifecycle.DeleteAsync.
-- Parameters:
-- 		p_name	- Hub name
-- Notes		:Lock order: the hub's own row, then instance rows in ascending instance_id order. The first statement locks the
-- 				hub row FOR UPDATE. It is the barrier against the routines that create rows of a hub (sp_create_workflow,
-- 				sp_send_messages, sp_append_logs, sp_register_worker, sp_create_api_key), which each take that row FOR KEY
-- 				SHARE before they take or write any other row (sp_lock_hub): the deletion waits for the ones in flight and then removes what they wrote, and the ones
-- 				that arrive meanwhile wait for its commit and then fail with DT003. A call that starts after the commit, like any
-- 				call for a hub that was never registered, finds no row to take and writes under the name all the same. A steady
-- 				stream of such callers can delay the lock. The next statement locks the instances row of every instance of the hub FOR UPDATE, one row per
-- 				iteration, in ascending instance_id order, which is the order the engine's per-call routines take instance rows in
-- 				(see the Notes of sp_checkpoint_workflow), before any other table is touched. A checkpoint, a step completion, a
-- 				decision and a log append each take an instance's row before they write the rows the instance owns. A call that
-- 				holds a row of this hub therefore makes the pass wait at that key, holding only smaller keys, and a call that writes
-- 				an instance's rows after this procedure holds the instance's row waits at that row, before it has taken any row
-- 				this procedure is about to delete. The pass is what keeps those routines out of a cycle with this one; the order of
-- 				the deletes after it no longer does, and no foreign key orders them (the two that exist, from the notices to their
-- 				approvals and from the log entries to their streams, cascade), so they are listed in the order the procedure had
-- 				before the pass. A checkpoint, which creates sub-workflow instances without the hub row, does so
-- 				while it holds an instance row of the hub, so the pass waits for it and the delete of instances below finds
-- 				what it created.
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
	IS 'Deletes a hub''s storage and every instance it holds, approvals and logs included, forgets its workers, and, for a hub that has a row in hubs, deletes the row and deactivates every API key the hub issued; a name with no row keeps its keys. It locks the hub''s own row first, which the routines that create rows of a hub share, so that it waits for the ones in flight; then the hub''s instance rows, one at a time in ascending instance_id order like the engine''s per-call routines, so that a checkpoint or any other call that holds an instance row and then writes the instance''s rows waits for it at that row instead of closing a cycle with it. Realizes IWorkflowStoreLifecycle.DeleteAsync.';

-- ====================================================================================================
-- API Key Management Routines
-- ====================================================================================================
-- Admin-plane surface backing IWorkflowApiKeyStore — NOT hot-path. Full docs/dev/sql.md conformance except
-- fn_validate_api_key, which audits row access only on a successful match (see its own header): a miss
-- touches no real row, so there is nothing to record.

-- ====================================================================================================
-- Procedure	:workflow.sp_create_api_key
-- Purpose		:Registers a new API key for a hub. The caller generates the raw key and sends only its MAC under a pepper
-- 				the database does not hold, so that the key never crosses the C#/SQL boundary, and a role that may call this
-- 				cannot register a key that works without the pepper. What is stored for lookup is 'wfk_' and the public id,
-- 				which the caller generates apart from the secret, so that no character of the secret is kept or listed.
-- 				Realizes IWorkflowApiKeyStore.CreateKeyAsync.
-- Parameters:
-- 		p_hub_name			- The hub this key authorizes
-- 		p_name				- Operator-facing label for the key
-- 		p_scopes			- Space-delimited scopes this key grants
-- 		p_public_id			- 12 random characters of a-z and 0-9, not secret
-- 		p_key_digest		- HMAC-SHA3-256 of the hub name and the raw key, 32 bytes
-- 		p_pepper_version	- Version of the pepper p_key_digest was computed with, at least 1
-- 		p_id				- OUT: the created key's ID
-- 		p_key_prefix		- OUT: the created key's lookup prefix, 'wfk_' and p_public_id
-- 		p_created_at		- OUT: the created key's creation timestamp
-- Errors		:22023 for a public id, digest or version that does not have the form above;
-- 				23505 on uq_api_keys_key_prefix when the public id is taken;
-- 				DT003 when the hub is deleted while the call waits for it
-- Notes		:Takes the hub row FOR KEY SHARE (see sp_lock_hub), so that sp_delete_hub deactivates the key. A hub with no
-- 				row here is not refused: the keys may live in another database than the hub's data.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_create_api_key(
	p_hub_name			TEXT,
	p_name				TEXT,
	p_scopes			TEXT,
	p_public_id			TEXT,
	p_key_digest		BYTEA,
	p_pepper_version	SMALLINT,
	INOUT p_id			UUID DEFAULT NULL,
	INOUT p_key_prefix	TEXT DEFAULT NULL,
	INOUT p_created_at	TIMESTAMPTZ DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	IF p_public_id IS NULL OR p_public_id !~ '^[a-z0-9]{12}$' THEN
		RAISE EXCEPTION 'p_public_id must be 12 characters of a-z and 0-9.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF p_key_digest IS NULL OR octet_length(p_key_digest) <> 32 THEN
		RAISE EXCEPTION 'p_key_digest must be 32 bytes.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF p_pepper_version IS NULL OR p_pepper_version < 1 THEN
		RAISE EXCEPTION 'p_pepper_version must be 1 or more.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	p_key_prefix := 'wfk_' || p_public_id;

	CALL workflow.sp_lock_hub(p_hub_name);

	INSERT INTO workflow.api_keys (hub_name, name, key_prefix, key_digest, pepper_version, scopes)
	VALUES (p_hub_name, p_name, p_key_prefix, p_key_digest, p_pepper_version, p_scopes)
	RETURNING id, created_at INTO p_id, p_created_at;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_create_api_key(TEXT, TEXT, TEXT, TEXT, BYTEA, SMALLINT, UUID, TEXT, TIMESTAMPTZ)
	IS 'Realizes IWorkflowApiKeyStore.CreateKeyAsync. Stores the caller''s MAC of the raw key and the pepper''s version, never the key; the stored lookup prefix is wfk_ and the public id. Raises SQLSTATE 22023 for a malformed public id, digest or version, 23505 for a public id already taken, and DT003 when the hub is deleted while the call waits.';

-- ====================================================================================================
-- Procedure	:workflow.sp_revoke_api_key
-- Purpose		:Revokes an API key of one hub so it never authenticates again. Soft-delete via is_active,
-- 				matching this schema's established revocation primitive. Realizes
-- 				IWorkflowApiKeyStore.RevokeKeyAsync.
-- Parameters:
-- 		p_hub_name	- The hub the key must belong to
-- 		p_id		- The key's ID
-- Notes		:The setup guide takes EXECUTE on this routine from the application role and gives it to a key admin role.
-- Errors		:DT004 when that hub has no active key with that ID
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_revoke_api_key(
	p_hub_name	TEXT,
	p_id		UUID
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	UPDATE workflow.api_keys
	SET is_active = FALSE
	WHERE hub_name = p_hub_name AND id = p_id AND is_active = TRUE;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'No active API key found with ID % for hub %.', p_id, p_hub_name
			USING ERRCODE = 'DT004';
	END IF;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_revoke_api_key(TEXT, UUID)
	IS 'Realizes IWorkflowApiKeyStore.RevokeKeyAsync. Raises DT004 when the hub has no active key with that ID.';

-- ====================================================================================================
-- Function		:workflow.fn_list_api_keys
-- Purpose		:Lists every active API key registered for a hub, most recently created first. Never
-- 				returns key_digest. Realizes IWorkflowApiKeyStore.ListKeysAsync.
-- Parameters:
-- 		p_hub_name	- The hub to list keys for
-- Returns		:One row per active key, most recently created first.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_api_keys(
	p_hub_name	TEXT
)
RETURNS TABLE (
	id			UUID,
	hub_name	TEXT,
	name		TEXT,
	key_prefix	TEXT,
	scopes		TEXT,
	is_active	BOOLEAN,
	created_at	TIMESTAMPTZ,
	updated_at	TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_keys			workflow.api_keys[];
	v_primary_keys	JSONB[];
BEGIN
	-- One read: the rows recorded below are the rows returned, whatever is committed in between.
	v_keys := ARRAY(
		SELECT ak
		FROM workflow.api_keys AS ak
		WHERE ak.hub_name = p_hub_name AND ak.is_active = TRUE
	);

	IF cardinality(v_keys) = 0 THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('id', k.id)) INTO v_primary_keys FROM unnest(v_keys) AS k;
	CALL core.sp_record_row_access_set('workflow', 'api_keys', v_primary_keys);

	RETURN QUERY
	SELECT k.id, k.hub_name, k.name, k.key_prefix, k.scopes, k.is_active, k.created_at, k.updated_at
	FROM unnest(v_keys) AS k
	ORDER BY k.created_at DESC;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_api_keys(TEXT)
	IS 'Realizes IWorkflowApiKeyStore.ListKeysAsync. Never returns key_digest.';

-- ====================================================================================================
-- Function		:workflow.fn_validate_api_key
-- Purpose		:Looks up a presented key, given as its MACs, against a hub and returns the matched key's scopes. The caller
-- 				computes one MAC for each pepper it accepts; the raw key never reaches the database. The one exception to this
-- 				schema's row-access-auditing rule: a miss touches no real row, so only a match is audited. Realizes
-- 				IWorkflowApiKeyStore.ValidateKeyAsync.
-- Parameters:
-- 		p_hub_name			- The hub the key must authorize
-- 		p_key_prefix		- The presented key's prefix, unique across hubs
-- 		p_pepper_versions	- The versions of the caller's peppers, 1 to 4 positive values
-- 		p_key_digests		- The presented key's MAC under each of those peppers, in the same order, 32 bytes each
-- Returns		:Zero or one row — the matched key's ID and scopes, or nothing on a miss.
-- Errors		:22023 for arrays that are not one-dimensional, differ in length, hold none or more than 4 elements, or hold a
-- 				version below 1 or a digest that is not 32 bytes
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_validate_api_key(
	p_hub_name			TEXT,
	p_key_prefix		TEXT,
	p_pepper_versions	SMALLINT[],
	p_key_digests		BYTEA[]
)
RETURNS TABLE (
	id		UUID,
	scopes	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_matched_id		UUID;
	v_matched_scopes	TEXT;
	v_primary_keys		JSONB[];
BEGIN
	-- array_ndims is NULL for a NULL and for an empty array alike.
	IF array_ndims(p_pepper_versions) IS DISTINCT FROM 1
		OR array_ndims(p_key_digests) IS DISTINCT FROM 1
		OR cardinality(p_pepper_versions) <> cardinality(p_key_digests)
		OR cardinality(p_pepper_versions) > 4 THEN
		RAISE EXCEPTION 'p_pepper_versions and p_key_digests must be arrays of the same 1 to 4 elements.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF EXISTS (
		SELECT 1
		FROM unnest(p_pepper_versions, p_key_digests) AS c(pepper_version, key_digest)
		WHERE c.pepper_version IS NULL OR c.pepper_version < 1 OR c.key_digest IS NULL OR octet_length(c.key_digest) <> 32
	) THEN
		RAISE EXCEPTION 'Each pepper version must be 1 or more and each key digest 32 bytes.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	SELECT ak.id, ak.scopes
	INTO v_matched_id, v_matched_scopes
	FROM workflow.api_keys AS ak
		JOIN unnest(p_pepper_versions, p_key_digests) AS c(pepper_version, key_digest)
			ON ak.pepper_version = c.pepper_version AND ak.key_digest = c.key_digest
	WHERE ak.hub_name = p_hub_name
		AND ak.key_prefix = p_key_prefix
		AND ak.is_active = TRUE
	LIMIT 1;

	IF v_matched_id IS NULL THEN
		RETURN;
	END IF;

	v_primary_keys := ARRAY[jsonb_build_object('id', v_matched_id)];
	CALL core.sp_record_row_access_set('workflow', 'api_keys', v_primary_keys);

	RETURN QUERY SELECT v_matched_id, v_matched_scopes;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_validate_api_key(TEXT, TEXT, SMALLINT[], BYTEA[])
	IS 'Realizes IWorkflowApiKeyStore.ValidateKeyAsync. Matches the one row of (hub_name, key_prefix, is_active) whose pepper_version and key_digest are one of the presented pairs, and audits row access only on a match. Raises SQLSTATE 22023 for malformed arrays.';

-- ====================================================================================================
-- Query and Purge Routines
-- ====================================================================================================
-- Dashboard/API-facing surface — NOT hot-path (see the schema header). Full docs/dev/sql.md conformance: row
-- access auditing via core.sp_record_row_access_set, SECURITY DEFINER + SET search_path, RETURNS TABLE.

-- ====================================================================================================
-- Function		:workflow.fn_get_workflow_state
-- Purpose		:Gets a single execution's state — the instance's current execution when p_execution_id is
-- 				NULL, or a specific execution otherwise. Realizes IWorkflowStateStore.GetWorkflowStateAsync.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- Workflow instance ID
-- 		p_execution_id	- Execution ID, or NULL for the instance's current execution
-- Returns		:Zero or one row. is_hidden is the instance's flag; a hidden instance is returned like any other. Row access
-- 				is recorded only when a row is returned.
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
	is_hidden					BOOLEAN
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
		COALESCE((SELECT i.is_hidden FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = p_instance_id), FALSE)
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
-- Function		:workflow.fn_get_all_execution_states
-- Purpose		:Gets every execution's state for an instance, most recent first. Realizes
-- 				IWorkflowStateStore.GetAllExecutionStatesAsync.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- Workflow instance ID
-- 		p_limit			- Most executions to return, held to 1..1000; NULL means 1000
-- Returns		:One row per execution of the instance, most recent first, the newest 1000 at most. Empty if the
-- 				instance does not exist. is_hidden is the instance's flag; a hidden instance is returned like any other.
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
	is_hidden					BOOLEAN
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
		COALESCE((SELECT i.is_hidden FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = p_instance_id), FALSE)
	FROM unnest(v_executions) AS r
	ORDER BY r.execution_created_at DESC, r.execution_id DESC;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_all_execution_states(TEXT, TEXT, INTEGER)
	IS 'Realizes IWorkflowStateStore.GetAllExecutionStatesAsync: the executions of an instance, most recent first, the newest 1000 at most.';

-- ====================================================================================================
-- Function		:workflow.fn_get_history
-- Purpose		:Gets a single execution's history, in sequence order. Realizes
-- 				IWorkflowStateStore.GetHistoryEventsAsync. Resolves execution_created_at via workflow.executions
-- 				first so the workflow.history query prunes to a single partition.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- Workflow instance ID
-- 		p_execution_id	- Execution ID
-- Returns		:One row per history event, in sequence order. Empty if no such execution exists.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_history(
	p_hub			TEXT,
	p_instance_id	TEXT,
	p_execution_id	TEXT
)
RETURNS TABLE (
	sequence_number	BIGINT,
	payload			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_execution_created_at	TIMESTAMPTZ;
	v_primary_keys			JSONB[];
BEGIN
	SELECT e.execution_created_at INTO v_execution_created_at
	FROM workflow.executions e
	WHERE e.hub = p_hub AND e.instance_id = p_instance_id AND e.execution_id = p_execution_id;

	IF v_execution_created_at IS NULL THEN
		RETURN;
	END IF;

	v_primary_keys := ARRAY[jsonb_build_object('hub', p_hub, 'instance_id', p_instance_id, 'execution_id', p_execution_id)];
	CALL core.sp_record_row_access_set('workflow', 'history', v_primary_keys);

	RETURN QUERY
	SELECT h.sequence_number, h.payload
	FROM workflow.history h
	WHERE h.hub = p_hub AND h.instance_id = p_instance_id AND h.execution_id = p_execution_id
		AND h.execution_created_at = v_execution_created_at
	ORDER BY h.sequence_number;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_history(TEXT, TEXT, TEXT)
	IS 'Realizes IWorkflowStateStore.GetHistoryEventsAsync, in sequence order.';

-- ====================================================================================================
-- Function		:workflow.fn_get_history_page
-- Purpose		:Gets part of a single execution's history, in sequence order. Realizes
-- 				IWorkflowInsightsStore.GetHistoryPageAsync. A read for display: replay keeps using
-- 				fn_get_history, which always returns the whole history. Resolves execution_created_at first, as
-- 				fn_get_history does, so the workflow.history query prunes to a single partition.
-- Parameters:
-- 		p_hub				- Hub name
-- 		p_instance_id		- Instance ID
-- 		p_execution_id		- Execution ID
-- 		p_after_sequence	- Only events with a higher sequence_number are returned, or NULL to start at the first
-- 		p_page_size			- Maximum rows to return, held to 1..1001 (a page of 1000 and the one more row that shows
-- 							  whether another follows); NULL, kept for GetHistoryPageAsync's contract, returns every
-- 							  remaining one
-- Returns		:Matching history events, in sequence order. Empty if no such execution exists.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_history_page(
	p_hub				TEXT,
	p_instance_id		TEXT,
	p_execution_id		TEXT,
	p_after_sequence	BIGINT			DEFAULT NULL,
	p_page_size			INTEGER			DEFAULT NULL
)
RETURNS TABLE (
	sequence_number	BIGINT,
	payload			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_execution_created_at	TIMESTAMPTZ;
	v_primary_keys			JSONB[];
	-- LIMIT NULL returns every remaining row, which only an absent size asks for.
	v_page_size				INTEGER := CASE WHEN p_page_size IS NOT NULL THEN LEAST(GREATEST(p_page_size, 1), 1001) END;
BEGIN
	SELECT e.execution_created_at INTO v_execution_created_at
	FROM workflow.executions e
	WHERE e.hub = p_hub AND e.instance_id = p_instance_id AND e.execution_id = p_execution_id;

	IF v_execution_created_at IS NULL THEN
		RETURN;
	END IF;

	v_primary_keys := ARRAY[jsonb_build_object('hub', p_hub, 'instance_id', p_instance_id, 'execution_id', p_execution_id)];
	CALL core.sp_record_row_access_set('workflow', 'history', v_primary_keys);

	RETURN QUERY
	SELECT h.sequence_number, h.payload
	FROM workflow.history h
	WHERE h.hub = p_hub AND h.instance_id = p_instance_id AND h.execution_id = p_execution_id
		AND h.execution_created_at = v_execution_created_at
		AND (p_after_sequence IS NULL OR h.sequence_number > p_after_sequence)
	ORDER BY h.sequence_number
	LIMIT v_page_size;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_history_page(TEXT, TEXT, TEXT, BIGINT, INTEGER)
	IS 'Realizes IWorkflowInsightsStore.GetHistoryPageAsync: the events after a sequence number, at most a page of them, in sequence order.';

-- ====================================================================================================
-- Function		:workflow.fn_get_step_queue
-- Purpose		:Gets the step messages queued for an instance, and whether a worker is running each. Realizes
-- 				IWorkflowStepQueueStore.GetStepQueueAsync. A read for display: it locks no row and changes none,
-- 				so it never claims, delays or reorders a step.
-- 				A step is running while a worker holds an unexpired lease on its message. locked_by is what tells
-- 				that apart from the hold sp_abandon_step leaves for a delayed retry, which has a lock token and an
-- 				expiry but names no worker.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- Workflow instance ID
-- Returns		:One row per step message queued by any execution of the instance, oldest first. Empty if none.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_step_queue(
	p_hub			TEXT,
	p_instance_id	TEXT
)
RETURNS TABLE (
	execution_id	TEXT,
	is_running		BOOLEAN,
	payload			TEXT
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
		r.payload
	FROM unnest(v_steps) AS r
	ORDER BY r.created_at, r.message_id;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_step_queue(TEXT, TEXT)
	IS 'Realizes IWorkflowStepQueueStore.GetStepQueueAsync: the step messages queued for an instance, and which a worker holds an unexpired lease on. Locks and changes nothing.';

-- ====================================================================================================
-- Procedure	:workflow.sp_append_logs
-- Purpose		:Appends log entries to one execution. Realizes IWorkflowLogStore.AppendLogsAsync. Stores nothing
-- 				for an instance or an execution that does not exist. The hub row is taken first, FOR KEY SHARE (see
-- 				sp_lock_hub), then the instance row is locked FOR KEY SHARE until
-- 				commit, so a purge, a replacement or a hub deletion of the instance, each of which takes the row FOR UPDATE,
-- 				waits and then removes what was written. A lock that leaves the key alone, FOR NO KEY UPDATE, does not conflict
-- 				with it: a send to a plain instance and a step completion are not held up. A checkpoint of the instance is,
-- 				since its fence takes the row FOR UPDATE: it waits for the append to commit. That is a wait and not a cycle,
-- 				because the append takes the instance row before anything else and holds no row a checkpoint takes before
-- 				that one. The log_streams row lock (FOR NO KEY UPDATE, pk_log_streams) serializes one execution's appends, so
-- 				sequence numbers become readable in order. A capped stream is neither locked nor written. Once the execution holds p_max_entries entries, the first one beyond that is replaced by the limit
-- 				marker and nothing further is taken.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_instance_id			- Instance ID
-- 		p_execution_id			- Execution ID
-- 		p_max_entries			- Most entries the execution keeps, the marker not counted
-- 		p_logged_ats			- Parallel array: when each entry was written
-- 		p_log_levels			- Parallel array: severities
-- 		p_task_ids				- Parallel array: step task IDs, or NULL
-- 		p_step_names			- Parallel array: step names, or NULL
-- 		p_categories			- Parallel array: logger categories
-- 		p_event_ids				- Parallel array: numeric event IDs
-- 		p_event_names			- Parallel array: event names, or NULL
-- 		p_messages				- Parallel array: formatted messages
-- 		p_exceptions			- Parallel array: exception texts, or NULL
-- 		p_limit_log_level		- Severity of the limit marker
-- 		p_limit_category		- Category of the limit marker
-- 		p_limit_event_name		- Event name of the limit marker
-- 		p_limit_message			- Message of the limit marker
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_append_logs(
	p_hub				TEXT,
	p_instance_id		TEXT,
	p_execution_id		TEXT,
	p_max_entries		INTEGER,
	p_logged_ats		TIMESTAMPTZ[],
	p_log_levels		SMALLINT[],
	p_task_ids			INTEGER[],
	p_step_names		TEXT[],
	p_categories		TEXT[],
	p_event_ids			INTEGER[],
	p_event_names		TEXT[],
	p_messages			TEXT[],
	p_exceptions		TEXT[],
	p_limit_log_level	SMALLINT,
	p_limit_category	TEXT,
	p_limit_event_name	TEXT,
	p_limit_message		TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_execution_created_at	TIMESTAMPTZ;
	v_last					BIGINT;
	v_count					INTEGER := COALESCE(array_length(p_messages, 1), 0);
	v_accepted				INTEGER;
BEGIN
	IF v_count = 0 THEN
		RETURN;
	END IF;

	-- The hub row (as every writer that sp_delete_hub must wait for), the instance row, then the stream row: the order a
	-- hub deletion, a purge and a replacement take them in.
	CALL workflow.sp_lock_hub(p_hub);

	PERFORM 1 FROM workflow.instances i
	WHERE i.hub = p_hub AND i.instance_id = p_instance_id
	FOR KEY SHARE;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	SELECT e.execution_created_at INTO v_execution_created_at
	FROM workflow.executions e
	WHERE e.hub = p_hub AND e.instance_id = p_instance_id AND e.execution_id = p_execution_id;

	IF v_execution_created_at IS NULL THEN
		RETURN;
	END IF;

	INSERT INTO workflow.log_streams (hub, instance_id, execution_id, execution_created_at)
	VALUES (p_hub, p_instance_id, p_execution_id, v_execution_created_at)
	ON CONFLICT (hub, instance_id, execution_id) DO NOTHING;

	-- A capped stream takes nothing more, so the predicate keeps its row from being locked or written. An append that
	-- waits here for the one that caps the stream finds it capped and returns too.
	SELECT s.last_sequence_number INTO v_last
	FROM workflow.log_streams AS s
	WHERE s.hub = p_hub AND s.instance_id = p_instance_id AND s.execution_id = p_execution_id AND NOT s.is_capped
	FOR NO KEY UPDATE;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	v_accepted := LEAST(v_count, GREATEST(p_max_entries - v_last, 0))::INTEGER;

	INSERT INTO workflow.log_entries (hub, instance_id, execution_id, sequence_number, logged_at, log_level, task_id, step_name,
		category, event_id, event_name, message_text, exception_text)
	SELECT p_hub, p_instance_id, p_execution_id, v_last + t.ord, t.logged_at, t.log_level, t.task_id, t.step_name,
		t.category, t.event_id, t.event_name, t.message_text, t.exception_text
	FROM unnest(p_logged_ats, p_log_levels, p_task_ids, p_step_names, p_categories, p_event_ids, p_event_names, p_messages, p_exceptions)
		WITH ORDINALITY AS t(logged_at, log_level, task_id, step_name, category, event_id, event_name, message_text, exception_text, ord)
	WHERE t.ord <= v_accepted;

	IF v_accepted < v_count THEN
		INSERT INTO workflow.log_entries (hub, instance_id, execution_id, sequence_number, logged_at, log_level, task_id, step_name,
			category, event_id, event_name, message_text, exception_text)
		VALUES (p_hub, p_instance_id, p_execution_id, v_last + v_accepted + 1, CURRENT_TIMESTAMP, p_limit_log_level, NULL, NULL,
			p_limit_category, 0, p_limit_event_name, p_limit_message, NULL);
	END IF;

	UPDATE workflow.log_streams s
	SET last_sequence_number = v_last + v_accepted + CASE WHEN v_accepted < v_count THEN 1 ELSE 0 END,
		is_capped = v_accepted < v_count,
		updated_at = CURRENT_TIMESTAMP, updated_by = core.get_actor()
	WHERE s.hub = p_hub AND s.instance_id = p_instance_id AND s.execution_id = p_execution_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_append_logs(TEXT, TEXT, TEXT, INTEGER, TIMESTAMPTZ[], SMALLINT[], INTEGER[], TEXT[], TEXT[], INTEGER[], TEXT[], TEXT[], TEXT[], SMALLINT, TEXT, TEXT, TEXT)
	IS 'Realizes IWorkflowLogStore.AppendLogsAsync: appends entries to one execution in order, up to its entry limit, storing nothing for an instance or execution that does not exist.';

-- ====================================================================================================
-- Function		:workflow.fn_get_logs
-- Purpose		:Gets part of one execution's log, in sequence order. Realizes IWorkflowLogStore.GetLogsAsync.
-- Parameters:
-- 		p_hub				- Hub name
-- 		p_instance_id		- Instance ID
-- 		p_execution_id		- Execution ID
-- 		p_after_sequence	- Only entries with a higher sequence_number are returned, or NULL to start at the first
-- 		p_task_id			- Only the entries of this step task, or NULL for every entry
-- 		p_minimum_level		- Only entries at least this severe
-- 		p_page_size			- Maximum rows to return, held to 1..1000; NULL means 100
-- Returns		:Matching entries, in sequence order. Empty if the execution has none.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_logs(
	p_hub				TEXT,
	p_instance_id		TEXT,
	p_execution_id		TEXT,
	p_after_sequence	BIGINT			DEFAULT NULL,
	p_task_id			INTEGER			DEFAULT NULL,
	p_minimum_level		SMALLINT		DEFAULT 0,
	p_page_size			INTEGER			DEFAULT 100
)
RETURNS TABLE (
	sequence_number	BIGINT,
	logged_at		TIMESTAMPTZ,
	log_level		SMALLINT,
	task_id			INTEGER,
	step_name		TEXT,
	category		TEXT,
	event_id		INTEGER,
	event_name		TEXT,
	message_text	TEXT,
	exception_text	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_page_size INTEGER := LEAST(GREATEST(COALESCE(p_page_size, 100), 1), 1000);
BEGIN
	IF NOT EXISTS (
		SELECT 1 FROM workflow.log_streams s
		WHERE s.hub = p_hub AND s.instance_id = p_instance_id AND s.execution_id = p_execution_id
	) THEN
		RETURN;
	END IF;

	v_primary_keys := ARRAY[jsonb_build_object('hub', p_hub, 'instance_id', p_instance_id, 'execution_id', p_execution_id)];
	CALL core.sp_record_row_access_set('workflow', 'log_entries', v_primary_keys);

	RETURN QUERY
	SELECT l.sequence_number, l.logged_at, l.log_level, l.task_id, l.step_name, l.category, l.event_id, l.event_name,
		l.message_text, l.exception_text
	FROM workflow.log_entries l
	WHERE l.hub = p_hub AND l.instance_id = p_instance_id AND l.execution_id = p_execution_id
		AND (p_after_sequence IS NULL OR l.sequence_number > p_after_sequence)
		AND (p_task_id IS NULL OR l.task_id = p_task_id)
		AND l.log_level >= p_minimum_level
	ORDER BY l.sequence_number
	LIMIT v_page_size;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_logs(TEXT, TEXT, TEXT, BIGINT, INTEGER, SMALLINT, INTEGER)
	IS 'Realizes IWorkflowLogStore.GetLogsAsync: the entries after a sequence number, filtered by step task and severity, at most a page of them, in sequence order.';

-- ====================================================================================================
-- Worker Registry Routines
-- ====================================================================================================

-- ====================================================================================================
-- Procedure	:workflow.sp_register_worker
-- Purpose		:Records a worker, replacing whatever is kept under the same ID, and counts as hearing from it.
-- 				Realizes IWorkflowWorkerRegistry.RegisterWorkerAsync.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_worker_id				- Worker ID
-- 		p_heartbeat_interval	- How often the worker will send a heartbeat
-- 		p_definitions			- The workflows and entities it runs, as a JSON array of at most 8 MB as text; a larger one
-- 								  raises SQLSTATE 22023
-- Notes		:Takes the hub row FOR KEY SHARE (see sp_lock_hub).
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_register_worker(
	p_hub					TEXT,
	p_worker_id				TEXT,
	p_heartbeat_interval	INTERVAL,
	p_definitions			JSONB
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	IF octet_length(p_definitions::TEXT) > 8388608 THEN
		RAISE EXCEPTION 'p_definitions is larger than the 8 MB a worker may register.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- So that sp_delete_hub waits for this registration and then removes it, and this one fails if the deletion was
	-- there first.
	CALL workflow.sp_lock_hub(p_hub);

	INSERT INTO workflow.workers (hub, worker_id, heartbeat_interval, definitions)
	VALUES (p_hub, p_worker_id, p_heartbeat_interval, p_definitions)
	ON CONFLICT (hub, worker_id) DO UPDATE SET
		heartbeat_interval = EXCLUDED.heartbeat_interval,
		definitions = EXCLUDED.definitions,
		registered_at = CURRENT_TIMESTAMP,
		last_heartbeat_at = CURRENT_TIMESTAMP;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_register_worker(TEXT, TEXT, INTERVAL, JSONB)
	IS 'Realizes IWorkflowWorkerRegistry.RegisterWorkerAsync: inserts or replaces the worker of that ID.';

-- ====================================================================================================
-- Procedure	:workflow.sp_heartbeat_worker
-- Purpose		:Records that a registered worker is still there. Realizes
-- 				IWorkflowWorkerRegistry.HeartbeatWorkerAsync.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_worker_id		- Worker ID
-- 		p_is_known		- OUT: whether the worker is registered; when not, it registers again
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_heartbeat_worker(
	p_hub				TEXT,
	p_worker_id			TEXT,
	INOUT p_is_known	BOOLEAN	DEFAULT FALSE
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	UPDATE workflow.workers
	SET last_heartbeat_at = CURRENT_TIMESTAMP
	WHERE hub = p_hub AND worker_id = p_worker_id;

	p_is_known := FOUND;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_heartbeat_worker(TEXT, TEXT, BOOLEAN)
	IS 'Realizes IWorkflowWorkerRegistry.HeartbeatWorkerAsync: moves the worker''s last heartbeat to now, and says whether it is registered.';

-- ====================================================================================================
-- Procedure	:workflow.sp_remove_worker
-- Purpose		:Forgets a worker; does nothing for one that is not registered. Realizes
-- 				IWorkflowWorkerRegistry.RemoveWorkerAsync.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_worker_id		- Worker ID
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_remove_worker(
	p_hub			TEXT,
	p_worker_id		TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	DELETE FROM workflow.workers
	WHERE hub = p_hub AND worker_id = p_worker_id;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_remove_worker(TEXT, TEXT)
	IS 'Realizes IWorkflowWorkerRegistry.RemoveWorkerAsync. Idempotent.';

-- ====================================================================================================
-- Procedure	:workflow.sp_prune_workers
-- Purpose		:Removes, across every hub, the workers silent for longer than the retention, and never one that is
-- 				not yet stale. Part of IWorkflowStoreMaintenance.RunMaintenanceAsync: a worker that stopped
-- 				without removing itself stays visible as stale until then.
-- Parameters:
-- 		p_retention		- How long a silent worker is kept
-- 		p_deleted_count	- OUT: number of workers removed
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_prune_workers(
	p_retention				INTERVAL,
	INOUT p_deleted_count	INTEGER		DEFAULT 0
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	DELETE FROM workflow.workers
	WHERE last_heartbeat_at < CURRENT_TIMESTAMP - GREATEST(p_retention, heartbeat_interval * 3);

	GET DIAGNOSTICS p_deleted_count = ROW_COUNT;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_prune_workers(INTERVAL, INTEGER)
	IS 'Maintenance: removes, across every hub, the workers silent for longer than the retention and past three of their heartbeat intervals.';

-- ====================================================================================================
-- Function		:workflow.fn_list_workers
-- Purpose		:Lists a hub's workers, and decides on this database's clock which are stale. Realizes
-- 				IWorkflowWorkerRegistry.ListWorkersAsync.
-- Parameters:
-- 		p_hub	- Hub name
-- Returns		:One row per worker, ordered by ID, the stale ones included.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_workers(
	p_hub	TEXT
)
RETURNS TABLE (
	worker_id			TEXT,
	heartbeat_interval	INTERVAL,
	registered_at		TIMESTAMPTZ,
	last_heartbeat_at	TIMESTAMPTZ,
	is_stale			BOOLEAN,
	definitions			TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_workers		workflow.workers[];
	v_primary_keys	JSONB[];
BEGIN
	-- One read: the rows recorded below are the rows returned, whatever is committed in between.
	v_workers := ARRAY(
		SELECT w
		FROM workflow.workers AS w
		WHERE w.hub = p_hub
	);

	IF cardinality(v_workers) = 0 THEN
		RETURN;
	END IF;

	SELECT array_agg(jsonb_build_object('hub', r.hub, 'worker_id', r.worker_id))
	INTO v_primary_keys
	FROM unnest(v_workers) AS r;
	CALL core.sp_record_row_access_set('workflow', 'workers', v_primary_keys);

	RETURN QUERY
	SELECT
		r.worker_id,
		r.heartbeat_interval,
		r.registered_at,
		r.last_heartbeat_at,
		r.last_heartbeat_at < CURRENT_TIMESTAMP - r.heartbeat_interval * 3,
		r.definitions::TEXT
	FROM unnest(v_workers) AS r
	ORDER BY r.worker_id;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_workers(TEXT)
	IS 'Realizes IWorkflowWorkerRegistry.ListWorkersAsync: a hub''s workers ordered by ID, stale when silent for more than three heartbeat intervals.';

-- ====================================================================================================
-- Function		:workflow.fn_query_workflows
-- Purpose		:Runs a filtered, paginated query over workflow instances. Realizes
-- 				IWorkflowStateStore.QueryAsync against GoldBull.Workflow.Store's WorkflowQuery shape. Keyset
-- 				pagination on (execution_created_at, instance_id, execution_id) — the caller (Workflow.Store.PostgreSQL) encodes/
-- 				decodes the opaque continuation token; this routine takes/returns the raw typed cursor.
-- 				Oldest first and newest first are two separate static queries, so each ORDER BY matches
-- 				idx_executions_listing and the index is scanned forward or backward instead of the page being sorted.
-- Parameters:
-- 		p_hub							- Hub name
-- 		p_name_prefix					- Workflow type name prefix filter, or NULL
-- 		p_instance_id_prefix			- Instance ID prefix filter, or NULL
-- 		p_run_statuses					- Status filter, or NULL for any status
-- 		p_created_time_from/to			- Execution creation time range, from inclusive and to exclusive, or NULL
-- 		p_completed_time_from/to		- Completion time range, from inclusive and to exclusive, or NULL
-- 		p_tags							- Tag containment filter (JSONB @>), or NULL
-- 		p_exclude_entities				- Excludes entity instances when TRUE
-- 		p_include_previous_executions	- Includes every matching execution, not just each instance's current one
-- 		p_page_size						- Maximum rows to return, held to 1..1000; NULL means 100
-- 		p_continuation_created_at/instance_id	- Keyset cursor from a prior page's last row, or NULL for the first page;
-- 										  one without the other raises SQLSTATE 22023
-- 		p_continuation_execution_id		- Third part of the cursor, which tells apart the executions of one instance
-- 										  created at the same time; without it the page starts after the instance. Given
-- 										  without the other two it raises SQLSTATE 22023
-- 		p_sort_descending				- Newest first when TRUE; the cursor must come from a page read in the same order
-- 		p_include_hidden				- Includes hidden instances when TRUE; FALSE or NULL leaves them out
-- Returns		:Up to p_page_size matching rows, each with the is_hidden of its execution, ordered by (execution_created_at, instance_id, execution_id), all ascending
-- 				or all descending.
-- Notes		:plan_cache_mode forces a plan for the filters actually given: a generic plan for the optional filters cannot
-- 				use the prefix, tag or keyset indexes.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_query_workflows(
	p_hub							TEXT,
	p_name_prefix					TEXT			DEFAULT NULL,
	p_instance_id_prefix			TEXT			DEFAULT NULL,
	p_run_statuses					TEXT[]	DEFAULT NULL,
	p_created_time_from				TIMESTAMPTZ				DEFAULT NULL,
	p_created_time_to				TIMESTAMPTZ				DEFAULT NULL,
	p_completed_time_from			TIMESTAMPTZ				DEFAULT NULL,
	p_completed_time_to				TIMESTAMPTZ				DEFAULT NULL,
	p_tags							JSONB					DEFAULT NULL,
	p_exclude_entities				BOOLEAN					DEFAULT FALSE,
	p_include_previous_executions	BOOLEAN					DEFAULT FALSE,
	p_page_size						INTEGER					DEFAULT 100,
	p_continuation_created_at		TIMESTAMPTZ				DEFAULT NULL,
	p_continuation_instance_id		TEXT			DEFAULT NULL,
	p_continuation_execution_id		TEXT			DEFAULT NULL,
	p_sort_descending				BOOLEAN					DEFAULT FALSE,
	p_include_hidden				BOOLEAN					DEFAULT FALSE
)
RETURNS TABLE (
	instance_id					TEXT,
	execution_id				TEXT,
	execution_created_at		TIMESTAMPTZ,
	name						TEXT,
	version						TEXT,
	run_status					TEXT,
	custom_status				TEXT,
	tags						JSONB,
	completed_time				TIMESTAMPTZ,
	last_updated_at				TIMESTAMPTZ,
	scheduled_start_time		TIMESTAMPTZ,
	parent_instance_id			TEXT,
	parent_execution_id			TEXT,
	parent_task_scheduled_id	INTEGER,
	is_hidden					BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_rows REFCURSOR;
	v_row RECORD;
	v_page_size INTEGER := LEAST(GREATEST(COALESCE(p_page_size, 100), 1), 1000);
BEGIN
	IF (p_continuation_created_at IS NULL) <> (p_continuation_instance_id IS NULL)
		OR (p_continuation_created_at IS NULL AND p_continuation_execution_id IS NOT NULL) THEN
		RAISE EXCEPTION 'p_continuation_created_at and p_continuation_instance_id are given together or not at all, and p_continuation_execution_id only with them.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- Two static queries behind one cursor, rather than one query with a CASE in its ORDER BY: a computed sort key
	-- cannot use idx_executions_listing, so every page would sort the whole filtered set.
	IF p_sort_descending THEN
		OPEN v_rows FOR
			SELECT
				e.hub, e.instance_id, e.execution_id, e.execution_created_at, e.name, e.version, e.run_status,
				e.custom_status, e.tags, e.completed_time, e.last_updated_at, e.scheduled_start_time,
				e.parent_instance_id, e.parent_execution_id, e.parent_task_scheduled_id, e.is_hidden
			FROM workflow.executions e
			JOIN workflow.instances i ON i.hub = e.hub AND i.instance_id = e.instance_id
				AND (p_include_previous_executions OR i.current_execution_id = e.execution_id)
			WHERE e.hub = p_hub
				AND (p_name_prefix IS NULL OR starts_with(e.name, p_name_prefix))
				AND (p_instance_id_prefix IS NULL OR starts_with(e.instance_id, p_instance_id_prefix))
				AND (p_run_statuses IS NULL OR e.run_status = ANY(p_run_statuses))
				AND (p_created_time_from IS NULL OR e.execution_created_at >= p_created_time_from)
				AND (p_created_time_to IS NULL OR e.execution_created_at < p_created_time_to)
				AND (p_completed_time_from IS NULL OR e.completed_time >= p_completed_time_from)
				AND (p_completed_time_to IS NULL OR e.completed_time < p_completed_time_to)
				AND (p_tags IS NULL OR e.tags @> p_tags)
				AND (NOT p_exclude_entities OR NOT e.is_entity)
				AND (COALESCE(p_include_hidden, FALSE) OR NOT e.is_hidden)
				AND (
					p_continuation_created_at IS NULL
					OR (e.execution_created_at, e.instance_id, e.execution_id)
						< (p_continuation_created_at, p_continuation_instance_id, p_continuation_execution_id)
				)
			ORDER BY e.execution_created_at DESC, e.instance_id DESC, e.execution_id DESC
			LIMIT v_page_size;
	ELSE
		OPEN v_rows FOR
			SELECT
				e.hub, e.instance_id, e.execution_id, e.execution_created_at, e.name, e.version, e.run_status,
				e.custom_status, e.tags, e.completed_time, e.last_updated_at, e.scheduled_start_time,
				e.parent_instance_id, e.parent_execution_id, e.parent_task_scheduled_id, e.is_hidden
			FROM workflow.executions e
			JOIN workflow.instances i ON i.hub = e.hub AND i.instance_id = e.instance_id
				AND (p_include_previous_executions OR i.current_execution_id = e.execution_id)
			WHERE e.hub = p_hub
				AND (p_name_prefix IS NULL OR starts_with(e.name, p_name_prefix))
				AND (p_instance_id_prefix IS NULL OR starts_with(e.instance_id, p_instance_id_prefix))
				AND (p_run_statuses IS NULL OR e.run_status = ANY(p_run_statuses))
				AND (p_created_time_from IS NULL OR e.execution_created_at >= p_created_time_from)
				AND (p_created_time_to IS NULL OR e.execution_created_at < p_created_time_to)
				AND (p_completed_time_from IS NULL OR e.completed_time >= p_completed_time_from)
				AND (p_completed_time_to IS NULL OR e.completed_time < p_completed_time_to)
				AND (p_tags IS NULL OR e.tags @> p_tags)
				AND (NOT p_exclude_entities OR NOT e.is_entity)
				AND (COALESCE(p_include_hidden, FALSE) OR NOT e.is_hidden)
				AND (
					p_continuation_created_at IS NULL
					OR (e.execution_created_at, e.instance_id, e.execution_id)
						> (p_continuation_created_at, p_continuation_instance_id, p_continuation_execution_id)
				)
			ORDER BY e.execution_created_at, e.instance_id, e.execution_id
			LIMIT v_page_size;
	END IF;

	-- A single materializing pass, not the filtered/joined/ordered/limited query run twice: the loop both
	-- accumulates the audit key list and buffers every row RETURN NEXT emits. Buffered rows are not visible to
	-- the caller until this function returns normally, so a failing audit CALL below still yields zero rows,
	-- exactly like the two-query form it replaces.
	LOOP
		FETCH v_rows INTO v_row;
		EXIT WHEN NOT FOUND;

		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', v_row.hub, 'instance_id', v_row.instance_id, 'execution_id', v_row.execution_id));

		instance_id := v_row.instance_id;
		execution_id := v_row.execution_id;
		execution_created_at := v_row.execution_created_at;
		name := v_row.name;
		version := v_row.version;
		run_status := v_row.run_status;
		custom_status := v_row.custom_status;
		tags := v_row.tags;
		completed_time := v_row.completed_time;
		last_updated_at := v_row.last_updated_at;
		scheduled_start_time := v_row.scheduled_start_time;
		parent_instance_id := v_row.parent_instance_id;
		parent_execution_id := v_row.parent_execution_id;
		parent_task_scheduled_id := v_row.parent_task_scheduled_id;
		is_hidden := v_row.is_hidden;

		RETURN NEXT;
	END LOOP;

	CLOSE v_rows;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_query_workflows(
	TEXT, TEXT, TEXT, TEXT[], TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ,
	JSONB, BOOLEAN, BOOLEAN, INTEGER, TIMESTAMPTZ, TEXT, TEXT, BOOLEAN, BOOLEAN
)
	IS 'Realizes IWorkflowStateStore.QueryAsync (WorkflowQuery). Keyset-paginated on (execution_created_at, instance_id, execution_id), oldest or newest first per p_sort_descending, at most 1000 rows a page; the upper bound of a time range is exclusive. Uses starts_with rather than LIKE so a name or instance-id prefix containing _ or % is not treated as a wildcard. Hidden instances are left out unless p_include_hidden.';

-- ====================================================================================================
-- Function		:workflow.fn_count_workflows
-- Purpose		:Counts matching workflows grouped by run status. Realizes IWorkflowStateStore.CountAsync.
-- 				Takes the SAME filter vocabulary as fn_query_workflows and applies exactly the same predicates,
-- 				minus the two that describe a PAGE rather than a filter -- the keyset cursor and the page size.
-- 				A count that honoured a different filter than the query it accompanies would be worse than no
-- 				count at all: a dashboard would show totals that disagree with the rows beneath them.
-- Parameters	:As fn_query_workflows, p_include_hidden included, without p_page_size, the continuation cursor and the
-- 				sort order.
-- Returns		:One row per status present in the filtered set, with its count. Statuses with no matches are
-- 				absent rather than zero -- the caller knows the full status set and can fill the gaps.
-- Notes		:plan_cache_mode as fn_query_workflows; a generic plan cannot use the index of the visible executions either.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_count_workflows(
	p_hub							TEXT,
	p_name_prefix					TEXT			DEFAULT NULL,
	p_instance_id_prefix			TEXT			DEFAULT NULL,
	p_run_statuses					TEXT[]	DEFAULT NULL,
	p_created_time_from				TIMESTAMPTZ				DEFAULT NULL,
	p_created_time_to				TIMESTAMPTZ				DEFAULT NULL,
	p_completed_time_from			TIMESTAMPTZ				DEFAULT NULL,
	p_completed_time_to				TIMESTAMPTZ				DEFAULT NULL,
	p_tags							JSONB					DEFAULT NULL,
	p_exclude_entities				BOOLEAN					DEFAULT FALSE,
	p_include_previous_executions	BOOLEAN					DEFAULT FALSE,
	p_include_hidden				BOOLEAN					DEFAULT FALSE
)
RETURNS TABLE (
	run_status		TEXT,
	status_count	BIGINT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
BEGIN
	-- No core.sp_record_row_access_set call, unlike the query routines. An aggregate reads no row a caller can
	-- see; recording per-row access for a COUNT would write one audit entry per counted row on a cold dashboard
	-- refresh, which is a denial of service against the audit table rather than a security improvement.
	RETURN QUERY
	SELECT e.run_status, count(*)::BIGINT
	FROM workflow.executions e
	JOIN workflow.instances i ON i.hub = e.hub AND i.instance_id = e.instance_id
		AND (p_include_previous_executions OR i.current_execution_id = e.execution_id)
	WHERE e.hub = p_hub
		AND (p_name_prefix IS NULL OR starts_with(e.name, p_name_prefix))
		AND (p_instance_id_prefix IS NULL OR starts_with(e.instance_id, p_instance_id_prefix))
		AND (p_run_statuses IS NULL OR e.run_status = ANY(p_run_statuses))
		AND (p_created_time_from IS NULL OR e.execution_created_at >= p_created_time_from)
		AND (p_created_time_to IS NULL OR e.execution_created_at < p_created_time_to)
		AND (p_completed_time_from IS NULL OR e.completed_time >= p_completed_time_from)
		AND (p_completed_time_to IS NULL OR e.completed_time < p_completed_time_to)
		AND (p_tags IS NULL OR e.tags @> p_tags)
		AND (NOT p_exclude_entities OR NOT e.is_entity)
		AND (COALESCE(p_include_hidden, FALSE) OR NOT e.is_hidden)
	GROUP BY e.run_status;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_count_workflows(
	TEXT, TEXT, TEXT, TEXT[], TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ,
	JSONB, BOOLEAN, BOOLEAN, BOOLEAN
)
	IS 'Realizes IWorkflowStateStore.CountAsync. Same predicates as fn_query_workflows minus the page size and keyset cursor, so a count always agrees with the rows the matching query returns. Statuses with no matches are absent rather than zero.';

-- ====================================================================================================
-- Function		:workflow.fn_get_workflow_trend
-- Purpose		:Counts workflows created and completed in each interval of a time range. Realizes
-- 				IWorkflowInsightsStore.GetTrendAsync. Counts each instance's current execution and never an
-- 				entity -- what fn_count_workflows counts with entities excluded -- so a chart agrees with the
-- 				totals beside it.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_time_from		- Start of the range, inclusive; intervals are aligned on it
-- 		p_time_to		- End of the range, exclusive
-- 		p_bucket		- Interval length; date_bin requires it positive and without months or years
-- Errors		:22023 when p_time_from or p_time_to is NULL, or p_bucket is NULL or not positive
-- 		p_name_prefix	- Workflow type name prefix filter, or NULL
-- 		p_tags			- Tag containment filter (JSONB @>), or NULL
-- 		p_include_hidden- Counts hidden instances too when TRUE; FALSE or NULL leaves them out
-- Returns		:One row per interval with creations (completed_status NULL) and one per interval and status with
-- 				completions. An interval or status with nothing to count is absent.
-- Notes		:plan_cache_mode forces a plan for the arguments actually given: a generic plan cannot use the index of the
-- 				visible executions.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_workflow_trend(
	p_hub			TEXT,
	p_time_from		TIMESTAMPTZ,
	p_time_to		TIMESTAMPTZ,
	p_bucket		INTERVAL,
	p_name_prefix	TEXT	DEFAULT NULL,
	p_tags			JSONB			DEFAULT NULL,
	p_include_hidden	BOOLEAN		DEFAULT FALSE
)
RETURNS TABLE (
	bucket_start		TIMESTAMPTZ,
	completed_status	TEXT,
	item_count			BIGINT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
BEGIN
	IF p_time_from IS NULL OR p_time_to IS NULL THEN
		RAISE EXCEPTION 'p_time_from and p_time_to are required.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	IF p_bucket IS NULL OR p_bucket <= INTERVAL '0' THEN
		RAISE EXCEPTION 'p_bucket must be a positive interval.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- An aggregate: no row-access audit, for the reason fn_count_workflows gives.
	RETURN QUERY
	SELECT date_bin(p_bucket, e.execution_created_at, p_time_from), NULL::TEXT, count(*)::BIGINT
	FROM workflow.executions e
	JOIN workflow.instances i ON i.hub = e.hub AND i.instance_id = e.instance_id AND i.current_execution_id = e.execution_id
	WHERE e.hub = p_hub
		AND NOT e.is_entity
		AND (COALESCE(p_include_hidden, FALSE) OR NOT e.is_hidden)
		AND e.execution_created_at >= p_time_from
		AND e.execution_created_at < p_time_to
		AND (p_name_prefix IS NULL OR starts_with(e.name, p_name_prefix))
		AND (p_tags IS NULL OR e.tags @> p_tags)
	GROUP BY 1
	UNION ALL
	SELECT date_bin(p_bucket, e.completed_time, p_time_from), e.run_status, count(*)::BIGINT
	FROM workflow.executions e
	JOIN workflow.instances i ON i.hub = e.hub AND i.instance_id = e.instance_id AND i.current_execution_id = e.execution_id
	WHERE e.hub = p_hub
		AND NOT e.is_entity
		AND (COALESCE(p_include_hidden, FALSE) OR NOT e.is_hidden)
		AND e.completed_time >= p_time_from
		AND e.completed_time < p_time_to
		AND (p_name_prefix IS NULL OR starts_with(e.name, p_name_prefix))
		AND (p_tags IS NULL OR e.tags @> p_tags)
	GROUP BY 1, 2;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_workflow_trend(TEXT, TIMESTAMPTZ, TIMESTAMPTZ, INTERVAL, TEXT, JSONB, BOOLEAN)
	IS 'Realizes IWorkflowInsightsStore.GetTrendAsync: creations and completions per date_bin interval, entities excluded, current executions only. Empty intervals are absent. Hidden instances are left out unless p_include_hidden.';

-- ====================================================================================================
-- Function		:workflow.fn_get_recent_runs
-- Purpose		:Gets the recent runs of one workflow: the current execution of the newest instances with its name.
-- 				Realizes IWorkflowInsightsStore.GetRecentRunsAsync. Entities are never included.
-- Parameters:
-- 		p_hub		- Hub name
-- 		p_name		- Workflow name, matched whole and with regard to case
-- 		p_limit		- Maximum rows to return, held to 1..1000; NULL means 100
-- 		p_include_hidden- Includes hidden instances when TRUE; FALSE or NULL leaves them out
-- Returns		:The columns of fn_query_workflows, ordered by (execution_created_at, instance_id) descending.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_recent_runs(
	p_hub	TEXT,
	p_name	TEXT,
	p_limit	INTEGER,
	p_include_hidden	BOOLEAN	DEFAULT FALSE
)
RETURNS TABLE (
	instance_id					TEXT,
	execution_id				TEXT,
	execution_created_at		TIMESTAMPTZ,
	name						TEXT,
	version						TEXT,
	run_status					TEXT,
	custom_status				TEXT,
	tags						JSONB,
	completed_time				TIMESTAMPTZ,
	last_updated_at				TIMESTAMPTZ,
	scheduled_start_time		TIMESTAMPTZ,
	parent_instance_id			TEXT,
	parent_execution_id			TEXT,
	parent_task_scheduled_id	INTEGER,
	is_hidden					BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_row RECORD;
	v_limit INTEGER := LEAST(GREATEST(COALESCE(p_limit, 100), 1), 1000);
BEGIN
	-- A single materializing pass, not the query run twice: see fn_query_workflows for why buffering via RETURN NEXT
	-- keeps the audit-before-visible guarantee.
	FOR v_row IN
		SELECT
			e.hub, e.instance_id, e.execution_id, e.execution_created_at, e.name, e.version, e.run_status,
			e.custom_status, e.tags, e.completed_time, e.last_updated_at, e.scheduled_start_time,
			e.parent_instance_id, e.parent_execution_id, e.parent_task_scheduled_id, e.is_hidden
		FROM workflow.executions e
		JOIN workflow.instances i ON i.hub = e.hub AND i.instance_id = e.instance_id AND i.current_execution_id = e.execution_id
		WHERE e.hub = p_hub
			AND e.name = p_name
			AND i.is_entity = FALSE
			AND (COALESCE(p_include_hidden, FALSE) OR NOT e.is_hidden)
		ORDER BY e.execution_created_at DESC, e.instance_id DESC
		LIMIT v_limit
	LOOP
		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', v_row.hub, 'instance_id', v_row.instance_id, 'execution_id', v_row.execution_id));

		instance_id := v_row.instance_id;
		execution_id := v_row.execution_id;
		execution_created_at := v_row.execution_created_at;
		name := v_row.name;
		version := v_row.version;
		run_status := v_row.run_status;
		custom_status := v_row.custom_status;
		tags := v_row.tags;
		completed_time := v_row.completed_time;
		last_updated_at := v_row.last_updated_at;
		scheduled_start_time := v_row.scheduled_start_time;
		parent_instance_id := v_row.parent_instance_id;
		parent_execution_id := v_row.parent_execution_id;
		parent_task_scheduled_id := v_row.parent_task_scheduled_id;
		is_hidden := v_row.is_hidden;

		RETURN NEXT;
	END LOOP;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_recent_runs(TEXT, TEXT, INTEGER, BOOLEAN)
	IS 'Realizes IWorkflowInsightsStore.GetRecentRunsAsync: the current execution of the newest instances of one name, entities excluded. Hidden instances are left out unless p_include_hidden.';

-- ====================================================================================================
-- Function		:workflow.fn_get_child_workflows
-- Purpose		:Gets a page of the direct children of one parent instance: the current executions whose parent
-- 				execution is one of those named. Realizes IWorkflowInsightsStore.QueryChildWorkflowsAsync.
-- 				A child's parent columns are written when the child is created, by the bootstrap of the message that
-- 				starts it, so a child is returned from its creation, before its first turn. Its first checkpoint may
-- 				replace the parent, so which parent a child reports can change once, at that checkpoint.
-- Parameters:
-- 		p_hub							- Hub name
-- 		p_parent_instance_id			- The parent instance
-- 		p_parent_execution_ids			- The parent executions whose children are wanted
-- 		p_page_size						- Maximum rows to return, held to 1..1000; NULL means 100
-- 		p_continuation_created_at/instance_id	- Keyset cursor from a prior page's last row, or NULL for the first page;
-- 										  one without the other raises SQLSTATE 22023
-- Returns		:The columns of fn_query_workflows, ordered by (execution_created_at, instance_id) ascending.
-- 				Hidden children are returned like any other.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_child_workflows(
	p_hub						TEXT,
	p_parent_instance_id		TEXT,
	p_parent_execution_ids		TEXT[],
	p_page_size					INTEGER,
	p_continuation_created_at	TIMESTAMPTZ		DEFAULT NULL,
	p_continuation_instance_id	TEXT	DEFAULT NULL
)
RETURNS TABLE (
	instance_id					TEXT,
	execution_id				TEXT,
	execution_created_at		TIMESTAMPTZ,
	name						TEXT,
	version						TEXT,
	run_status					TEXT,
	custom_status				TEXT,
	tags						JSONB,
	completed_time				TIMESTAMPTZ,
	last_updated_at				TIMESTAMPTZ,
	scheduled_start_time		TIMESTAMPTZ,
	parent_instance_id			TEXT,
	parent_execution_id			TEXT,
	parent_task_scheduled_id	INTEGER,
	is_hidden					BOOLEAN
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_row RECORD;
	v_page_size INTEGER := LEAST(GREATEST(COALESCE(p_page_size, 100), 1), 1000);
BEGIN
	IF (p_continuation_created_at IS NULL) <> (p_continuation_instance_id IS NULL) THEN
		RAISE EXCEPTION 'p_continuation_created_at and p_continuation_instance_id are given together or not at all.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	-- A single materializing pass: see fn_query_workflows for why buffering via RETURN NEXT keeps the
	-- audit-before-visible guarantee.
	FOR v_row IN
		SELECT
			e.hub, e.instance_id, e.execution_id, e.execution_created_at, e.name, e.version, e.run_status,
			e.custom_status, e.tags, e.completed_time, e.last_updated_at, e.scheduled_start_time,
			e.parent_instance_id, e.parent_execution_id, e.parent_task_scheduled_id, i.is_hidden
		FROM workflow.executions e
		JOIN workflow.instances i ON i.hub = e.hub AND i.instance_id = e.instance_id AND i.current_execution_id = e.execution_id
		WHERE e.hub = p_hub
			AND e.parent_instance_id = p_parent_instance_id
			AND e.parent_execution_id = ANY(p_parent_execution_ids)
			AND (
				p_continuation_created_at IS NULL
				OR (e.execution_created_at, e.instance_id) > (p_continuation_created_at, p_continuation_instance_id)
			)
		ORDER BY e.execution_created_at, e.instance_id
		LIMIT v_page_size
	LOOP
		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', v_row.hub, 'instance_id', v_row.instance_id, 'execution_id', v_row.execution_id));

		instance_id := v_row.instance_id;
		execution_id := v_row.execution_id;
		execution_created_at := v_row.execution_created_at;
		name := v_row.name;
		version := v_row.version;
		run_status := v_row.run_status;
		custom_status := v_row.custom_status;
		tags := v_row.tags;
		completed_time := v_row.completed_time;
		last_updated_at := v_row.last_updated_at;
		scheduled_start_time := v_row.scheduled_start_time;
		parent_instance_id := v_row.parent_instance_id;
		parent_execution_id := v_row.parent_execution_id;
		parent_task_scheduled_id := v_row.parent_task_scheduled_id;
		is_hidden := v_row.is_hidden;

		RETURN NEXT;
	END LOOP;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_child_workflows(TEXT, TEXT, TEXT[], INTEGER, TIMESTAMPTZ, TEXT)
	IS 'Realizes IWorkflowInsightsStore.QueryChildWorkflowsAsync: the current executions whose parent is one of the named executions of one instance. Keyset-paginated on (execution_created_at, instance_id), oldest first, at most 1000 rows a page.';

-- ====================================================================================================
-- Entity Query Routines
-- ====================================================================================================
-- A durable entity is an ordinary workflow instance addressed "@name@key" (see IS_ENTITY above), so there is no
-- entity table to interrogate: existence, lock state and backlog are answered from fields the entity publishes into
-- its current execution's custom_status, and the entity's own state is that execution's input -- which is what the
-- perpetual ContinueAsNew rotation carries forward.
--
-- The fields are declared in C# on GoldBull.Workflow.EntityStatusTokens. An entity exists when its status is a JSON
-- object whose entityExists is the boolean true, it is locked when lockedBy is a string, and it has work waiting when
-- backlogQueueSize is present; each is written ONLY when it is meaningful, so "empty entity" is the absence of all
-- three. A status that cannot be read as JSON is none of these and is never taken for empty. Changing a spelling
-- there without changing it here makes every entity invisible to every one of these routines, silently.
--
-- Dashboard/API-facing, NOT hot-path: full docs/dev/sql.md conformance, exactly as the workflow query routines above.

-- ====================================================================================================
-- Function		:workflow.fn_try_jsonb
-- Purpose		:Reads text as JSONB, or gives NULL for text that cannot be read, so that one bad value does not fail the
-- 				whole statement that reads it.
-- Parameters:
-- 		p_value	- The text
-- Returns		:The value, or NULL when p_value is NULL or not JSON that JSONB can hold.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_try_jsonb(
	p_value	TEXT
)
RETURNS JSONB
LANGUAGE plpgsql
IMMUTABLE
STRICT
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	RETURN p_value::JSONB;
EXCEPTION
	-- Class 22: invalid syntax, an escape JSONB cannot hold, a number out of range.
	WHEN data_exception THEN
		RETURN NULL;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_try_jsonb(TEXT)
	IS 'Reads text as JSONB, or gives NULL for text that cannot be read. Used by the entity routines on custom_status.';

-- ====================================================================================================
-- Function		:workflow.fn_get_entity
-- Purpose		:Gets a single durable entity's metadata, and optionally its state. Realizes
-- 				IWorkflowEntityStore.GetEntityAsync. Existence is decided in SQL, not by the caller after the fact, so a
-- 				non-existent entity returns no row rather than a row the caller must then learn to discard.
-- Parameters:
-- 		p_hub			- Hub name
-- 		p_instance_id	- Entity instance ID ("@name@key")
-- 		p_include_state	- Returns the entity's serialized state when TRUE, NULL otherwise
-- Returns		:Zero or one row. locked_by and backlog_queue_size come from the lockedBy and backlogQueueSize fields of
-- 				custom_status; the size is 0 unless that field is a whole number of at most nine digits.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_entity(
	p_hub			TEXT,
	p_instance_id	TEXT,
	p_include_state	BOOLEAN	DEFAULT FALSE
)
RETURNS TABLE (
	instance_id			TEXT,
	last_updated_at		TIMESTAMPTZ,
	state				TEXT,
	locked_by			TEXT,
	backlog_queue_size	INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_row RECORD;
BEGIN
	-- One read: the row recorded below is the row returned. The execution's creation time keeps the probe to its one
	-- partition. A join that reads executions first does not name it: instances is not partitioned, so nothing would be
	-- pruned, and the planner, taking the time for independent of the execution ID, would expect one row of the join.
	SELECT
		e.instance_id, e.execution_id, e.last_updated_at,
		CASE WHEN p_include_state THEN e.input END AS state,
		parsed.status
	INTO v_row
	FROM workflow.instances AS i
	JOIN workflow.executions AS e ON e.hub = i.hub AND e.instance_id = i.instance_id AND e.execution_id = i.current_execution_id
		AND e.execution_created_at = i.current_execution_created_at
	CROSS JOIN LATERAL (SELECT workflow.fn_try_jsonb(e.custom_status) AS status OFFSET 0) AS parsed
	WHERE i.hub = p_hub
		AND i.instance_id = p_instance_id
		AND i.is_entity = TRUE
		AND parsed.status -> 'entityExists' = 'true'::JSONB;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'executions',
		ARRAY[jsonb_build_object('hub', p_hub, 'instance_id', p_instance_id, 'execution_id', v_row.execution_id)]);

	instance_id := v_row.instance_id;
	last_updated_at := v_row.last_updated_at;
	state := v_row.state;
	locked_by := CASE WHEN jsonb_typeof(v_row.status -> 'lockedBy') = 'string' THEN v_row.status ->> 'lockedBy' END;
	backlog_queue_size := CASE WHEN v_row.status ->> 'backlogQueueSize' ~ '^[0-9]{1,9}$' THEN (v_row.status ->> 'backlogQueueSize')::INTEGER ELSE 0 END;

	RETURN NEXT;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_entity(TEXT, TEXT, BOOLEAN)
	IS 'Realizes IWorkflowEntityStore.GetEntityAsync. An entity exists when the entityExists field of custom_status is true, tested here rather than by the caller, so the with-state and metadata-only paths agree without an empty-page retry loop.';

-- ====================================================================================================
-- Function		:workflow.fn_list_entity_backlog
-- Purpose		:Lists the raw messages queued against one entity instance, oldest first. Realizes
-- 				IWorkflowEntityStore.ListEntityBacklogAsync. A peek, not a claim -- unlike fn_claim_workflow, nothing here
-- 				is dequeued, locked, or otherwise consumed, so listing the backlog has no effect on delivery. payload is
-- 				returned opaque, exactly as messages stores it -- this schema never inspects it (see the column's own
-- 				comment); the caller decides how to interpret it.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_target_instance_id	- Entity instance ID ("@name@key") the messages are addressed to
-- 		p_limit					- Maximum rows to return, held to 1..1000; NULL means 50
-- Returns		:Zero or more rows, in the order a claim delivers them: (available_at, created_at, message_sequence).
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_entity_backlog(
	p_hub					TEXT,
	p_target_instance_id	TEXT,
	p_limit					INTEGER	DEFAULT 50
)
RETURNS TABLE (
	message_id		UUID,
	payload			TEXT,
	available_at	TIMESTAMPTZ,
	created_at		TIMESTAMPTZ
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_row RECORD;
	v_limit INTEGER := LEAST(GREATEST(COALESCE(p_limit, 50), 1), 1000);
BEGIN
	-- A single materializing pass: see fn_query_workflows for why buffering via RETURN NEXT keeps the
	-- audit-before-visible guarantee.
	FOR v_row IN
		SELECT m.message_id, m.payload, m.available_at, m.created_at
		FROM workflow.messages AS m
		WHERE m.hub = p_hub AND m.target_instance_id = p_target_instance_id
		ORDER BY m.available_at, m.created_at, m.message_sequence
		LIMIT v_limit
	LOOP
		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', p_hub, 'message_id', v_row.message_id));

		message_id := v_row.message_id;
		payload := v_row.payload;
		available_at := v_row.available_at;
		created_at := v_row.created_at;

		RETURN NEXT;
	END LOOP;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'messages', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_entity_backlog(TEXT, TEXT, INTEGER)
	IS 'Realizes IWorkflowEntityStore.ListEntityBacklogAsync. A read-only peek at messages for one target instance, at most 1000 -- no FOR UPDATE, no dequeue, unlike the claim path. payload is returned opaque; this schema does not interpret it.';

-- ====================================================================================================
-- Function		:workflow.fn_query_entities
-- Purpose		:Lists durable entities that exist, keyset-paginated. Realizes IWorkflowEntityStore.QueryEntitiesAsync.
-- Parameters:
-- 		p_hub						- Hub name
-- 		p_instance_id_prefix		- Instance ID prefix filter ("@name@" for one entity type), or NULL
-- 		p_include_state				- Returns each entity's serialized state when TRUE, NULL otherwise
-- 		p_page_size					- Maximum rows to return, held to 1..1000; NULL means 100
-- 		p_continuation_instance_id	- Keyset cursor from a prior page's last row, or NULL for the first page
-- 		p_locked_only				- NULL for no filter, TRUE for locked entities only, FALSE for unlocked only
-- Returns		:Up to p_page_size matching rows, ordered by instance_id. locked_by and backlog_queue_size are read as in
-- 				fn_get_entity.
-- Notes		:plan_cache_mode forces a plan for the filters actually given: a generic plan cannot turn the prefix into a
-- 				range of idx_instances_entities. The rows are driven from instances and each current execution is fetched by
-- 				its whole key, one partition, in a LATERAL subquery that OFFSET 0 keeps from being flattened into a join:
-- 				the planner expects few rows from the status filter and would otherwise join every execution of the hub for
-- 				one page.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_query_entities(
	p_hub						TEXT,
	p_instance_id_prefix		TEXT	DEFAULT NULL,
	p_include_state				BOOLEAN	DEFAULT FALSE,
	p_page_size					INTEGER	DEFAULT 100,
	p_continuation_instance_id	TEXT	DEFAULT NULL,
	p_locked_only				BOOLEAN	DEFAULT NULL
)
RETURNS TABLE (
	instance_id			TEXT,
	last_updated_at		TIMESTAMPTZ,
	state				TEXT,
	locked_by			TEXT,
	backlog_queue_size	INTEGER
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_row RECORD;
	v_page_size INTEGER := LEAST(GREATEST(COALESCE(p_page_size, 100), 1), 1000);
BEGIN
	-- A single materializing pass: see fn_query_workflows for why buffering via RETURN NEXT keeps the
	-- audit-before-visible guarantee.
	FOR v_row IN
		SELECT
			i.instance_id, e.execution_id, e.last_updated_at,
			CASE WHEN p_include_state THEN e.input END AS state,
			parsed.status
		FROM workflow.instances AS i
		CROSS JOIN LATERAL (
			SELECT x.execution_id, x.last_updated_at, x.input, x.custom_status
			FROM workflow.executions AS x
			WHERE x.hub = i.hub
				AND x.instance_id = i.instance_id
				AND x.execution_id = i.current_execution_id
				AND x.execution_created_at = i.current_execution_created_at
			OFFSET 0
		) AS e
		CROSS JOIN LATERAL (SELECT workflow.fn_try_jsonb(e.custom_status) AS status OFFSET 0) AS parsed
		WHERE i.hub = p_hub
			AND i.is_entity = TRUE
			AND parsed.status -> 'entityExists' = 'true'::JSONB
			AND (p_instance_id_prefix IS NULL OR starts_with(i.instance_id, p_instance_id_prefix))
			AND (p_continuation_instance_id IS NULL OR i.instance_id > p_continuation_instance_id)
			AND (p_locked_only IS NULL OR COALESCE(jsonb_typeof(parsed.status -> 'lockedBy') = 'string', FALSE) = p_locked_only)
		ORDER BY i.instance_id
		LIMIT v_page_size
	LOOP
		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', p_hub, 'instance_id', v_row.instance_id, 'execution_id', v_row.execution_id));

		instance_id := v_row.instance_id;
		last_updated_at := v_row.last_updated_at;
		state := v_row.state;
		locked_by := CASE WHEN jsonb_typeof(v_row.status -> 'lockedBy') = 'string' THEN v_row.status ->> 'lockedBy' END;
		backlog_queue_size := CASE WHEN v_row.status ->> 'backlogQueueSize' ~ '^[0-9]{1,9}$' THEN (v_row.status ->> 'backlogQueueSize')::INTEGER ELSE 0 END;

		RETURN NEXT;
	END LOOP;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_query_entities(TEXT, TEXT, BOOLEAN, INTEGER, TEXT, BOOLEAN)
	IS 'Realizes IWorkflowEntityStore.QueryEntitiesAsync. Keyset-paginated on instance_id alone, which needs no tie-breaker because pk_instances makes it unique within a hub; at most 1000 rows a page. Uses starts_with rather than LIKE so an entity name containing _ or % is not treated as a wildcard. p_locked_only is a tri-state filter: NULL matches every entity, TRUE/FALSE narrows to locked/unlocked.';

-- ====================================================================================================
-- Function		:workflow.fn_count_entities
-- Purpose		:Counts the durable entities that exist. Realizes IWorkflowInsightsStore.CountEntitiesAsync. Applies
-- 				exactly fn_query_entities' predicates, minus the keyset cursor and the page size, so the total agrees with
-- 				what a full page walk returns.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_instance_id_prefix	- Instance ID prefix filter ("@name@" for one entity type), or NULL
-- 		p_locked_only			- NULL for no filter, TRUE for locked entities only, FALSE for unlocked only
-- Returns		:Exactly one row.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_count_entities(
	p_hub					TEXT,
	p_instance_id_prefix	TEXT	DEFAULT NULL,
	p_locked_only			BOOLEAN	DEFAULT NULL
)
RETURNS TABLE (
	entity_count	BIGINT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
BEGIN
	-- An aggregate: no row-access audit, for the reason fn_count_workflows gives.
	RETURN QUERY
	SELECT count(*)::BIGINT
	FROM workflow.instances AS i
	JOIN workflow.executions AS e ON e.hub = i.hub AND e.instance_id = i.instance_id AND e.execution_id = i.current_execution_id
	CROSS JOIN LATERAL (SELECT workflow.fn_try_jsonb(e.custom_status) AS status OFFSET 0) AS parsed
	WHERE i.hub = p_hub
		AND i.is_entity = TRUE
		AND parsed.status -> 'entityExists' = 'true'::JSONB
		AND (p_instance_id_prefix IS NULL OR starts_with(i.instance_id, p_instance_id_prefix))
		AND (p_locked_only IS NULL OR COALESCE(jsonb_typeof(parsed.status -> 'lockedBy') = 'string', FALSE) = p_locked_only);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_count_entities(TEXT, TEXT, BOOLEAN)
	IS 'Realizes IWorkflowInsightsStore.CountEntitiesAsync. Same predicates as fn_query_entities minus the keyset cursor and page size.';

-- ====================================================================================================
-- Function		:workflow.fn_list_entities_for_cleanup
-- Purpose		:Reports durable entities that are cleanup candidates, a page at a time. Realizes
-- 				IWorkflowEntityStore.ListEntitiesForCleanupAsync. Reports only -- releasing a lock or deleting an entity is
-- 				a workflow-level act with ordering requirements a store cannot see, so nothing is cleaned up as a side
-- 				effect of asking.
-- Parameters:
-- 		p_hub						- Hub name
-- 		p_release_orphaned_locks	- Reports entities holding a lock when TRUE
-- 		p_remove_empty_entities		- Reports entities with no state, no lock, no backlog and empty queues when TRUE.
-- 									The queue is consulted directly rather than trusted to the backlog field, because
-- 									that field is the dispatcher's count as of its last checkpoint and a message that
-- 									arrived after it is invisible to it -- which is exactly the window between an
-- 									entity emptying itself and a new signal for it landing. An entity whose status
-- 									cannot be read is not reported as empty.
-- 		p_empty_idle_window			- Minimum idle time before an empty entity is reported, or NULL for none
-- 		p_limit						- Maximum rows to return, held to 1..1000; NULL means 100
-- 		p_after_instance_id			- The last instance_id of the previous page, or NULL for the first page
-- Returns		:One row per candidate, ordered by instance_id, with category 'orphaned_lock' or 'empty'. Fewer than
-- 				p_limit rows means there are no more.
-- Notes		:Each current execution is fetched as fn_query_entities fetches it.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_entities_for_cleanup(
	p_hub						TEXT,
	p_release_orphaned_locks	BOOLEAN		DEFAULT FALSE,
	p_remove_empty_entities		BOOLEAN		DEFAULT FALSE,
	p_empty_idle_window			INTERVAL	DEFAULT NULL,
	p_limit						INTEGER		DEFAULT 100,
	p_after_instance_id			TEXT		DEFAULT NULL
)
RETURNS TABLE (
	instance_id	TEXT,
	category	TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
SET plan_cache_mode = force_custom_plan
AS $BODY$
DECLARE
	v_primary_keys JSONB[];
	v_row RECORD;
	v_limit INTEGER := LEAST(GREATEST(COALESCE(p_limit, 100), 1), 1000);
BEGIN
	-- A single materializing pass: see fn_query_workflows for why buffering via RETURN NEXT keeps the
	-- audit-before-visible guarantee.
	FOR v_row IN
		SELECT
			i.instance_id, e.execution_id,
			CASE WHEN jsonb_typeof(parsed.status -> 'lockedBy') = 'string' THEN 'orphaned_lock' ELSE 'empty' END AS category
		FROM workflow.instances AS i
		CROSS JOIN LATERAL (
			SELECT x.execution_id, x.last_updated_at, x.custom_status
			FROM workflow.executions AS x
			WHERE x.hub = i.hub
				AND x.instance_id = i.instance_id
				AND x.execution_id = i.current_execution_id
				AND x.execution_created_at = i.current_execution_created_at
			OFFSET 0
		) AS e
		CROSS JOIN LATERAL (SELECT workflow.fn_try_jsonb(e.custom_status) AS status OFFSET 0) AS parsed
		WHERE i.hub = p_hub
			AND i.is_entity = TRUE
			AND (p_after_instance_id IS NULL OR i.instance_id > p_after_instance_id)
			AND (
				(p_release_orphaned_locks AND jsonb_typeof(parsed.status -> 'lockedBy') = 'string')
				OR (
					p_remove_empty_entities
					AND (NULLIF(e.custom_status, '') IS NULL OR parsed.status IS NOT NULL)
					AND (parsed.status -> 'entityExists' = 'true'::JSONB) IS NOT TRUE
					AND (jsonb_typeof(parsed.status -> 'lockedBy') = 'string') IS NOT TRUE
					AND parsed.status -> 'backlogQueueSize' IS NULL
					AND NOT EXISTS (
						SELECT 1
						FROM workflow.messages AS m
						WHERE m.hub = i.hub
							AND m.target_instance_id = i.instance_id
					)
					AND NOT EXISTS (
						SELECT 1
						FROM workflow.step_messages AS q
						WHERE q.hub = i.hub
							AND q.instance_id = i.instance_id
					)
					AND (p_empty_idle_window IS NULL OR e.last_updated_at <= CURRENT_TIMESTAMP - p_empty_idle_window)
				)
			)
		ORDER BY i.hub, i.instance_id
		LIMIT v_limit
	LOOP
		v_primary_keys := array_append(v_primary_keys, jsonb_build_object('hub', p_hub, 'instance_id', v_row.instance_id, 'execution_id', v_row.execution_id));

		instance_id := v_row.instance_id;
		category := v_row.category;

		RETURN NEXT;
	END LOOP;

	IF v_primary_keys IS NULL THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'executions', v_primary_keys);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_entities_for_cleanup(TEXT, BOOLEAN, BOOLEAN, INTERVAL, INTEGER, TEXT)
	IS 'Realizes IWorkflowEntityStore.ListEntitiesForCleanupAsync, at most 1000 candidates a page. Two independent predicates: a lock holder present (reported unconditionally, since whether the owner is really gone is a question only the caller can answer), and none of the three fields plus an empty queue plus an idle window (empty; the queue is checked in SQL because the backlog field predates any message that arrived since the last checkpoint). Advisory: nothing is deleted here.';

-- ====================================================================================================
-- Procedure	:workflow.sp_apply_entity_cleanup
-- Purpose		:Deletes durable entities that currently match the empty-entity cleanup predicate, with everything they own.
-- 				Realizes IWorkflowEntityStore.ApplyEntityCleanupAsync. The one write IWorkflowEntityStore exposes,
-- 				alongside fn_list_entities_for_cleanup's read-only report: re-derives candidates and deletes them in the
-- 				same transaction, so a stale instance id list from an earlier, separate scan call is never trusted.
-- 				p_instance_ids narrows the candidates to the entities a caller reviewed; every predicate is still checked
-- 				for them.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_empty_idle_window		- Minimum idle time before an empty entity is deleted, or NULL for none
-- 		p_limit					- Maximum entities to delete in this call, or NULL for unbounded
-- 		p_deleted_instance_ids	- OUT: the entities actually deleted, which may be fewer than a prior scan reported if a
-- 								  message arrived for one of them, or one was in use, in the meantime
-- 		p_instance_ids			- The only entities that may be deleted, or NULL for every one that qualifies; an empty
-- 								  array deletes nothing
-- Notes		:Three statements, so that the messages correlation is never trusted to PostgreSQL's re-check of a row
-- 				changed under it: (1) lock candidates, FOR UPDATE SKIP LOCKED in ascending instance_id order, so that an
-- 				entity in use is left for a later call rather than waited for; (2) a separate statement, with its own
-- 				snapshot, checks messages and step_messages for exactly those candidates; (3) delete the confirmed set.
-- 				Statement 1 filters on both queues too, so that entities with work waiting take no place in p_limit, but it
-- 				does not decide: a send that committed between its snapshot and its row lock is invisible to it, and was
-- 				verified empirically not to be seen by PostgreSQL's re-check, which covers the locked row only.
-- 				sp_send_messages locks an entity target's instances row before it inserts, which is what statement 1's
-- 				lock serializes against.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_apply_entity_cleanup(
	p_hub							TEXT,
	p_empty_idle_window				INTERVAL	DEFAULT NULL,
	p_limit							INTEGER		DEFAULT NULL,
	INOUT p_deleted_instance_ids	TEXT[]		DEFAULT NULL,
	p_instance_ids					TEXT[]		DEFAULT NULL
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_locked_ids	TEXT[];
	v_ids			TEXT[];
BEGIN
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

	-- Statement 2: the queues again, with a snapshot taken after the locks (see the Notes of the header).
	SELECT COALESCE(array_agg(i.instance_id ORDER BY i.instance_id), ARRAY[]::TEXT[])
	INTO v_ids
	FROM workflow.instances AS i
	WHERE i.hub = p_hub
		AND i.instance_id = ANY(v_locked_ids)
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
	deleted_step_messages AS (
		DELETE FROM workflow.step_messages WHERE hub = p_hub AND instance_id = ANY(v_ids)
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
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_apply_entity_cleanup(TEXT, INTERVAL, INTEGER, TEXT[], TEXT[])
	IS 'Realizes IWorkflowEntityStore.ApplyEntityCleanupAsync: re-derives empty-entity candidates and deletes them, with everything they own, in one transaction. The predicate is that of fn_list_entities_for_cleanup''s empty branch, plus a lock_token IS NULL guard so that a claimed instance is never deleted. An entity another transaction holds is skipped, not waited for. p_instance_ids only narrows the candidates.';

-- ====================================================================================================
-- Procedure	:workflow.sp_purge_instances
-- Purpose		:Purges (permanently deletes) finished instances matching a filter — history, executions, queued messages,
-- 				approvals and their notices, logs, and the instance row itself. Realizes IWorkflowStateStore.PurgeInstancesAsync
-- 				(WorkflowPurgeFilter). Bounded/batched via p_limit. The candidate scan against workflow.instances is
-- 				index-driven, but the history and executions deletes key only on (hub, instance_id) — deliberately, since
-- 				one instance's executions can span multiple monthly partitions after ContinueAsNew — so those two deletes
-- 				scan every live partition, not just the candidates' own. This is an accepted cost on a cold administrative
-- 				path. This is the precise, per-instance row-wise purge — bulk retention maintenance is DETACH PARTITION
-- 				CONCURRENTLY + DROP TABLE, driven by fn_list_droppable_partitions instead.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_created_time_from		- Lower bound (inclusive) on execution creation time
-- 		p_created_time_to		- Upper bound (inclusive) on execution creation time, or NULL for unbounded
-- 		p_run_statuses			- Statuses to purge, or NULL for every finished one. Only Completed, ContinuedAsNew,
-- 								  Failed, Canceled and Terminated are ever purged: any other entry is ignored
-- 		p_limit					- Maximum instances to purge in this call, or NULL for unbounded
-- 		p_instance_ids			- The only instances that may be purged, or NULL for every one that matches
-- 		p_completed_time_to		- Upper bound (inclusive) on the completion time of the current execution, or NULL for
-- 								  unbounded. An execution that records none counts from its last update
-- 		p_deleted_count			- OUT: number of instances actually purged
-- Notes		:A finished instance is not necessarily at rest: a rewind or a run again from a task makes it claimable
-- 				(sets visible_at) without changing run_status until that revival's own checkpoint. Such an instance, its
-- 				revival pending or claimed, is never purged: the lock is taken on instances that have neither visible_at
-- 				nor lock_token, a test PostgreSQL repeats on the latest row version once it holds the row. A purge over a
-- 				range skips an instance another transaction holds (FOR UPDATE SKIP LOCKED, oldest first) and leaves it for
-- 				a later call. A purge that names its instances waits for them, in ascending instance_id order, so that
-- 				"not purged" means the instance is not finished and not that somebody was reading it.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_purge_instances(
	p_hub					TEXT,
	p_created_time_from		TIMESTAMPTZ,
	p_created_time_to		TIMESTAMPTZ	DEFAULT NULL,
	p_run_statuses			TEXT[]		DEFAULT NULL,
	p_limit					INTEGER		DEFAULT NULL,
	p_instance_ids			TEXT[]		DEFAULT NULL,
	p_completed_time_to		TIMESTAMPTZ	DEFAULT NULL,
	INOUT p_deleted_count	INTEGER		DEFAULT 0
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_ids			TEXT[];
	v_run_statuses	TEXT[];
BEGIN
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
	deleted_step_messages AS (
		DELETE FROM workflow.step_messages WHERE hub = p_hub AND instance_id = ANY(v_ids)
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
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_purge_instances(TEXT, TIMESTAMPTZ, TIMESTAMPTZ, TEXT[], INTEGER, TEXT[], TIMESTAMPTZ, INTEGER)
	IS 'Realizes IWorkflowStateStore.PurgeInstancesAsync: bounded/batched row-wise delete across history, executions, messages, step_messages, approvals, log_streams and instances, approval notices and log entries following their parents. Only finished instances with no pending or claimed work are purged. A purge over a range skips instances in use; a purge naming instance ids waits for them.';

-- ====================================================================================================
-- Procedure	:workflow.sp_purge_partition_instances
-- Purpose		:Cross-hub row-wise purge of the instances (plus their messages, step_messages, approvals and log_streams)
-- 				whose current execution falls inside a partition's bound range and is finished and at rest — the same test
-- 				fn_list_droppable_partitions applies before it reports a partition droppable. Driven by
-- 				Workflow.Store.PostgreSQL's maintenance in a loop, batched via p_limit, BEFORE the paired DETACH PARTITION
-- 				CONCURRENTLY + DROP TABLE of that range — without it, dropping a partition whose range still held instances
-- 				rows would orphan them: current_execution_id would stop resolving to any executions row, and instances is
-- 				not partitioned. history and executions are deliberately left to the drop. Cross-hub: a partition is a time
-- 				range shared by every hub.
-- Parameters:
-- 		p_lower_bound		- Inclusive lower bound on current_execution_created_at (a partition's own lower bound)
-- 		p_upper_bound		- Exclusive upper bound on current_execution_created_at (a partition's own upper bound)
-- 		p_limit				- Maximum instances to purge in this call, or NULL for unbounded
-- 		p_deleted_count		- OUT: number of instances actually purged
-- 		p_has_remaining		- OUT: whether an instance's current execution is still in the range after this call; the
-- 							  partition must then not be dropped
-- Notes		:Candidates are locked FOR UPDATE SKIP LOCKED, oldest first, so a purge never waits for an instance in use;
-- 				p_has_remaining reports it instead. Logs: an execution created in the range loses its history with the
-- 				drop, so its log stream goes too when its instance has moved on to a later execution or is gone
-- 				(log_streams is not partitioned, so nothing else would remove it). An instance whose current execution is
-- 				still in the range keeps all its logs until it is purged itself.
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
BEGIN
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
	deleted_step_messages AS (
		DELETE FROM workflow.step_messages
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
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
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_purge_partition_instances(TIMESTAMPTZ, TIMESTAMPTZ, INTEGER, INTEGER, BOOLEAN)
	IS 'Cross-hub, bounded/batched row-wise delete of the finished, at-rest instances whose current execution falls in [p_lower_bound, p_upper_bound), with their messages, step_messages, approvals and log_streams, and of the log_streams of earlier executions in that range whose instance has moved on. Instances in use are skipped, and p_has_remaining says whether the range still holds any, in which case its partitions must not be dropped.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_headless_instances
-- Purpose		:Backstop cleanup for instances rows orphaned by a partition drop: current_execution_id no longer has a
-- 				matching workflow.executions row at all, proving that execution's partition was dropped from under it. Such
-- 				a row can never be dispatched again — its history is gone in the same drop — whatever its stale
-- 				run_status, visible_at and lock_token say, so it is deleted once confirmed headless. Bounded/batched via
-- 				p_limit; safe to run on every maintenance pass. Unless p_full is true it reads only the instances whose
-- 				current execution falls in a range that no attached partition of workflow.executions covers, so a round
-- 				costs a few index probes however many instances the covered months hold.
-- Parameters:
-- 		p_limit			- Maximum instances to delete in this call, or NULL for unbounded
-- 		p_deleted_count	- OUT: number of instances actually deleted
-- 		p_full			- When true, reads every instance instead of the uncovered ranges only. A month that was dropped and
-- 						  created again has a partition but none of its executions, so only a full pass finds its orphans
-- Notes		:The covered ranges are read from the bounds of the attached partitions in pg_inherits, not from their
-- 				names, so a partition with any name covers its range. A partition whose detach is pending, or whose bound
-- 				cannot be read, covers nothing and its range is searched. The bounds are parsed from their text form, so the
-- 				routine pins datestyle. Candidates are locked FOR UPDATE SKIP LOCKED in ascending (hub, instance_id) order
-- 				within each range, so this never waits for an instance somebody holds and cannot close a cycle with
-- 				sp_send_messages.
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
BEGIN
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
	deleted_step_messages AS (
		DELETE FROM workflow.step_messages
		WHERE (hub, instance_id) IN (SELECT t.hub, t.instance_id FROM unnest(v_hubs, v_ids) AS t(hub, instance_id))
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
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_delete_headless_instances(INTEGER, INTEGER, BOOLEAN)
	IS 'Backstop, bounded/batched delete of instances (with their messages, step_messages, approvals and log_streams) whose current_execution_id and current_execution_created_at no longer match any executions row — orphaned by a partition drop. Unless p_full is true only the creation times that no attached executions partition covers are read; a full call reads every instance and also finds the orphans of a month that was dropped and created again. Instances in use are skipped. Safe to run unconditionally: such a row can never be dispatched again.';

-- ====================================================================================================
-- Ownership and privileges	:the workflow routines
-- Purpose	:Gives every routine of the workflow schema to goldbull_owner, which owns the schema and its tables, so that a
-- 			 SECURITY DEFINER routine runs with that role's rights and never with those of the login that ran the script,
-- 			 and the monthly partitions sp_ensure_partitions creates belong to it. PostgreSQL makes a routine executable by
-- 			 PUBLIC when it is created, so EXECUTE is revoked from PUBLIC on each SECURITY DEFINER routine. It is granted to
-- 			 nobody: the deployer grants EXECUTE to the application role, without sp_revoke_api_key, which goes to a role of
-- 			 its own (see the database setup guide). The routine list
-- 			 comes from pg_proc, so a routine added above is covered, and re-running the script is harmless.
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
			n.nspname = 'workflow'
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
VALUES ('workflow', 1, '00001-baseline.pgsql')
ON CONFLICT DO NOTHING;
