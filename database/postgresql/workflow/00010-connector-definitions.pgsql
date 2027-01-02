-- ====================================================================================================
-- Workflow Schema - Connector definitions
-- Purpose:        Stores the connectors published to a task hub.
--                 Added: the table workflow.connector_definitions and the routines sp_publish_connector,
--                 sp_set_connector_status, fn_get_connector and fn_list_connectors.
--                 Recreated: sp_delete_hub, which now deletes the connectors of the hub.
--                 No routine changes the document of a stored version. The write routines return no row: a caller reads
--                 the result with fn_get_connector in the same transaction.
-- Errors:         DT009 - Connector version already exists: the hub holds that name and version.
--                 DT010 - Connector limit reached: the hub holds 500 versions, or its active versions would have more
--                         steps or schema bytes than the publication allows.
--                 DT011 - Connector status conflict: the status of a version does not move back.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 9 (script 00009-event-relay-name.pgsql). Run it as a superuser, or as a role that is
--                 already a member of goldbull_owner. Deploy it before the store packages that require it.
-- Last Updated:   2026-12-30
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
		RAISE EXCEPTION 'Script workflow/00010-connector-definitions.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (9, 10) THEN
		RAISE EXCEPTION 'Script workflow/00010-connector-definitions.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:workflow.connector_definitions
-- Purpose	:One row for each published version of a connector of a hub. The document is kept as text, byte for byte,
-- 			 and only the status of a row changes afterwards. Rows are deleted with their hub only. step_count and
-- 			 schema_bytes are what an active version counts against the limits of a worker.
-- Columns:
-- 		hub					- Task hub (TEXT, 1 to 255 characters)
-- 		name				- Name of the connector, compared and ordered ordinally (TEXT)
-- 		version				- Version of the connector, from 1 (INTEGER)
-- 		status				- Active, Retired or Blocked (TEXT)
-- 		document			- The definition as published (TEXT, at most 1048576 bytes)
-- 		document_sha256		- SHA-256 of the UTF-8 bytes of the document, lower case hexadecimal (TEXT)
-- 		step_count			- Steps the version adds to a worker's catalogue (INTEGER)
-- 		schema_bytes		- UTF-8 bytes of the schemas of those steps (INTEGER)
-- 		created_at			- When the version was published (TIMESTAMPTZ)
-- 		created_by			- Who published it, the audit actor (TEXT, at most 255 characters)
-- 		updated_at			- When the status last changed (TIMESTAMPTZ)
-- 		updated_by			- Who changed it, the audit actor (TEXT, at most 255 characters)
-- Constraints:
-- 		pk_connector_definitions						- Primary key on (hub, name, version)
-- 		chk_connector_definitions_hub					- hub has 1 to 255 characters
-- 		chk_connector_definitions_name					- name is 1 to 64 ASCII letters, digits, - and _
-- 		chk_connector_definitions_version				- version is at least 1
-- 		chk_connector_definitions_status				- status is one of the three
-- 		chk_connector_definitions_document_size			- Limits document to 1048576 bytes
-- 		chk_connector_definitions_document_sha256		- document_sha256 is 64 characters
-- 		chk_connector_definitions_counts				- The counts are not negative
-- 		chk_connector_definitions_created_by_length		- Limits created_by to 255 characters
-- 		chk_connector_definitions_updated_by_length		- Limits updated_by to 255 characters
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.connector_definitions (
	hub				TEXT		NOT NULL,									-- Task hub
	name			TEXT		COLLATE "C" NOT NULL,						-- Connector name
	version			INTEGER		NOT NULL,									-- Version
	status			TEXT		NOT NULL DEFAULT 'Active',					-- Status
	document		TEXT		NOT NULL,									-- Definition
	document_sha256	TEXT		NOT NULL,									-- Hash of the definition
	step_count		INTEGER		NOT NULL,									-- Steps
	schema_bytes	INTEGER		NOT NULL,									-- Schema bytes
	created_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- Creation timestamp
	created_by		TEXT		NOT NULL DEFAULT core.get_actor(),			-- Created by (audit actor)
	updated_at		TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- Last change timestamp
	updated_by		TEXT		NOT NULL DEFAULT core.get_actor(),			-- Last changed by (audit actor)

	CONSTRAINT pk_connector_definitions						PRIMARY KEY (hub, name, version),
	CONSTRAINT chk_connector_definitions_hub				CHECK (char_length(hub) BETWEEN 1 AND 255),
	CONSTRAINT chk_connector_definitions_name				CHECK (name ~ '^[A-Za-z0-9_-]{1,64}$'),
	CONSTRAINT chk_connector_definitions_version			CHECK (version >= 1),
	CONSTRAINT chk_connector_definitions_status				CHECK (status IN ('Active', 'Retired', 'Blocked')),
	CONSTRAINT chk_connector_definitions_document_size		CHECK (octet_length(document) BETWEEN 1 AND 1048576),
	CONSTRAINT chk_connector_definitions_document_sha256	CHECK (char_length(document_sha256) = 64),
	CONSTRAINT chk_connector_definitions_counts				CHECK (step_count >= 0 AND schema_bytes >= 0),
	CONSTRAINT chk_connector_definitions_created_by_length	CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_connector_definitions_updated_by_length	CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.connector_definitions OWNER TO goldbull_owner;

COMMENT ON TABLE workflow.connector_definitions
	IS 'Published connector versions of the task hubs. Only the status of a version changes; rows are deleted with their hub.';
COMMENT ON COLUMN workflow.connector_definitions.hub IS 'Task hub.';
COMMENT ON COLUMN workflow.connector_definitions.name IS 'Name of the connector, compared and ordered ordinally.';
COMMENT ON COLUMN workflow.connector_definitions.version IS 'Version of the connector, from 1.';
COMMENT ON COLUMN workflow.connector_definitions.status IS 'Active, Retired or Blocked; never moves back.';
COMMENT ON COLUMN workflow.connector_definitions.document IS 'The definition, exactly as published.';
COMMENT ON COLUMN workflow.connector_definitions.document_sha256 IS 'SHA-256 of the UTF-8 bytes of the document, lower case hexadecimal.';
COMMENT ON COLUMN workflow.connector_definitions.step_count IS 'Steps the version adds to a worker''s catalogue.';
COMMENT ON COLUMN workflow.connector_definitions.schema_bytes IS 'UTF-8 bytes of the schemas of those steps.';
COMMENT ON COLUMN workflow.connector_definitions.created_at IS 'When the version was published.';
COMMENT ON COLUMN workflow.connector_definitions.created_by IS 'Audit actor that published the version.';
COMMENT ON COLUMN workflow.connector_definitions.updated_at IS 'When the status last changed.';
COMMENT ON COLUMN workflow.connector_definitions.updated_by IS 'Audit actor of that change.';

-- ====================================================================================================
-- Trigger	:tr_connector_definitions_audit_columns
-- Purpose	:Sets updated_at and updated_by when a row changes.
-- ====================================================================================================
CREATE OR REPLACE TRIGGER tr_connector_definitions_audit_columns
	BEFORE UPDATE ON workflow.connector_definitions
	FOR EACH ROW
	WHEN (OLD.* IS DISTINCT FROM NEW.*)
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_connector_definitions_audit_columns ON workflow.connector_definitions
	IS 'Sets the audit columns.';

-- ====================================================================================================
-- Procedure	:workflow.sp_publish_connector
-- Purpose		:Stores a new connector version as Active. Takes the hub row FOR NO KEY UPDATE, registering the hub first
-- 				 when it has no row, so that publishers of one hub take turns: each counts what the one before it wrote,
-- 				 and no two pass a limit together. Routines that create rows of the hub hold the row FOR KEY SHARE and are
-- 				 not blocked; sp_delete_hub takes it FOR UPDATE and waits (docs/dev/sql.md).
-- Parameters:
-- 		p_hub						- Task hub
-- 		p_name						- Name of the connector
-- 		p_version					- Version of the connector
-- 		p_document					- The definition, stored as given
-- 		p_step_count				- Steps the version adds to a worker's catalogue
-- 		p_schema_bytes				- UTF-8 bytes of the schemas of those steps
-- 		p_max_active_steps			- Most steps the active versions of the hub may have together, this one included
-- 		p_max_active_schema_bytes	- Most schema bytes they may have together, this one included
-- 		p_actor						- Who publishes it, or NULL or empty when nobody is named
-- Errors		:DT009 when the hub holds the name and version, DT010 when a limit is reached, DT003 when the hub is deleted
-- 				 while the call waits, and the SQLSTATE of the constraint for a value the table refuses.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_publish_connector(
	p_hub						TEXT,
	p_name						TEXT,
	p_version					INTEGER,
	p_document					TEXT,
	p_step_count				INTEGER,
	p_schema_bytes				INTEGER,
	p_max_active_steps			INTEGER,
	p_max_active_schema_bytes	INTEGER,
	p_actor						TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_versions		BIGINT;
	v_steps			BIGINT;
	v_schema_bytes	BIGINT;
BEGIN
	-- There has to be a row to lock. A hub that is being deleted still shows its row here, so it is not registered again,
	-- and the lock below waits for the deletion and finds nothing.
	IF NOT EXISTS (SELECT 1 FROM workflow.hubs AS h WHERE h.name = p_hub) THEN
		CALL workflow.sp_ensure_hub(p_hub);
	END IF;

	PERFORM 1 FROM workflow.hubs AS h WHERE h.name = p_hub FOR NO KEY UPDATE;

	IF NOT FOUND THEN
		RAISE EXCEPTION 'Hub % was deleted while this call waited for it; nothing was written.', p_hub
			USING ERRCODE = 'DT003';
	END IF;

	IF EXISTS (
		SELECT 1
		FROM workflow.connector_definitions AS c
		WHERE c.hub = p_hub AND c.name = p_name AND c.version = p_version
	) THEN
		RAISE EXCEPTION 'Connector % version % already exists.', p_name, p_version
			USING ERRCODE = 'DT009';
	END IF;

	SELECT
		count(*),
		COALESCE(sum(c.step_count) FILTER (WHERE c.status = 'Active'), 0),
		COALESCE(sum(c.schema_bytes) FILTER (WHERE c.status = 'Active'), 0)
	INTO v_versions, v_steps, v_schema_bytes
	FROM workflow.connector_definitions AS c
	WHERE c.hub = p_hub;

	IF v_versions >= 500 THEN
		RAISE EXCEPTION 'Hub % already holds 500 connector versions.', p_hub
			USING ERRCODE = 'DT010';
	END IF;

	IF v_steps + p_step_count > p_max_active_steps OR v_schema_bytes + p_schema_bytes > p_max_active_schema_bytes THEN
		RAISE EXCEPTION 'The active connector versions of hub % would have more steps or schema bytes than a worker can publish.', p_hub
			USING ERRCODE = 'DT010';
	END IF;

	-- The audit actor of this transaction (core.get_actor()).
	IF p_actor <> '' THEN
		PERFORM set_config('app.user', p_actor, TRUE);
	END IF;

	INSERT INTO workflow.connector_definitions (hub, name, version, document, document_sha256, step_count, schema_bytes)
	VALUES (p_hub, p_name, p_version, p_document, encode(sha256(convert_to(p_document, 'UTF8')), 'hex'), p_step_count, p_schema_bytes);
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_publish_connector(TEXT, TEXT, INTEGER, TEXT, INTEGER, INTEGER, INTEGER, INTEGER, TEXT)
	IS 'Realizes IWorkflowConnectorPublishingStore.PublishConnectorAsync under a lock on the hub row. Raises DT009 for a held version and DT010 for a limit.';

-- ====================================================================================================
-- Procedure	:workflow.sp_set_connector_status
-- Purpose		:Moves a connector version to a later status. The status it has changes nothing, and a version the hub does
-- 				 not have changes nothing. Holds one row, so it is outside the row-lock order (docs/dev/sql.md). A status
-- 				 only lowers what the active versions count, so it needs no lock on the hub.
-- Parameters:
-- 		p_hub		- Task hub
-- 		p_name		- Name of the connector
-- 		p_version	- Version of the connector
-- 		p_status	- Active, Retired or Blocked
-- 		p_actor		- Who changes it, or NULL or empty when nobody is named
-- Errors		:DT011 when the version would move back.
-- ====================================================================================================
CREATE OR REPLACE PROCEDURE workflow.sp_set_connector_status(
	p_hub		TEXT,
	p_name		TEXT,
	p_version	INTEGER,
	p_status	TEXT,
	p_actor		TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	-- The order in which a version passes through the statuses.
	k_statuses	CONSTANT TEXT[] := ARRAY['Active', 'Retired', 'Blocked'];
	v_status	TEXT;
BEGIN
	SELECT c.status
	INTO v_status
	FROM workflow.connector_definitions AS c
	WHERE c.hub = p_hub AND c.name = p_name AND c.version = p_version
	FOR NO KEY UPDATE;

	IF NOT FOUND OR v_status = p_status THEN
		RETURN;
	END IF;

	IF array_position(k_statuses, p_status) < array_position(k_statuses, v_status) THEN
		RAISE EXCEPTION 'Connector % version % is %, and a status does not move back.', p_name, p_version, v_status
			USING ERRCODE = 'DT011';
	END IF;

	IF p_actor <> '' THEN
		PERFORM set_config('app.user', p_actor, TRUE);
	END IF;

	UPDATE workflow.connector_definitions AS c
	SET status = p_status
	WHERE c.hub = p_hub AND c.name = p_name AND c.version = p_version;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_set_connector_status(TEXT, TEXT, INTEGER, TEXT, TEXT)
	IS 'Realizes IWorkflowConnectorPublishingStore.SetConnectorStatusAsync. Raises DT011 for a status behind the current one; an unknown version changes nothing.';

-- ====================================================================================================
-- Function		:workflow.fn_get_connector
-- Purpose		:One version of a connector, whatever its status. Records the access of the row returned.
-- Parameters:
-- 		p_hub			- Task hub
-- 		p_name			- Name of the connector
-- 		p_version		- Version of the connector
-- 		p_known_sha256	- Hash of a document the caller holds, or NULL; the document is left out when it matches
-- Returns		:One row, or none when the hub has no such version.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_get_connector(
	p_hub			TEXT,
	p_name			TEXT,
	p_version		INTEGER,
	p_known_sha256	TEXT
)
RETURNS TABLE (
	name			TEXT,
	version			INTEGER,
	status			TEXT,
	document_sha256	TEXT,
	document		TEXT,
	created_at		TIMESTAMPTZ,
	created_by		TEXT,
	updated_at		TIMESTAMPTZ,
	updated_by		TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	RETURN QUERY
	SELECT
		c.name, c.version, c.status, c.document_sha256,
		CASE WHEN c.document_sha256 = p_known_sha256 THEN NULL ELSE c.document END,
		c.created_at, c.created_by, c.updated_at, c.updated_by
	FROM workflow.connector_definitions AS c
	WHERE c.hub = p_hub AND c.name = p_name AND c.version = p_version;

	IF NOT FOUND THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'connector_definitions',
		ARRAY[jsonb_build_object('hub', p_hub, 'name', p_name, 'version', p_version)]);
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_connector(TEXT, TEXT, INTEGER, TEXT)
	IS 'Realizes IWorkflowConnectorStore.GetConnectorAsync; records the row access.';

-- ====================================================================================================
-- Function		:workflow.fn_list_connectors
-- Purpose		:Every connector version of a hub without its document, ordered by name (ordinal) and version. Records
-- 				 the access of every row returned.
-- Parameters:
-- 		p_hub	- Task hub
-- Returns		:The columns of fn_get_connector, document always NULL.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_list_connectors(
	p_hub	TEXT
)
RETURNS TABLE (
	name			TEXT,
	version			INTEGER,
	status			TEXT,
	document_sha256	TEXT,
	document		TEXT,
	created_at		TIMESTAMPTZ,
	created_by		TEXT,
	updated_at		TIMESTAMPTZ,
	updated_by		TEXT
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_primary_keys	JSONB[];
BEGIN
	v_primary_keys := ARRAY(
		SELECT jsonb_build_object('hub', c.hub, 'name', c.name, 'version', c.version)
		FROM workflow.connector_definitions AS c
		WHERE c.hub = p_hub
	);

	IF cardinality(v_primary_keys) = 0 THEN
		RETURN;
	END IF;

	CALL core.sp_record_row_access_set('workflow', 'connector_definitions', v_primary_keys);

	-- Exactly the rows recorded above, whatever was published in between.
	RETURN QUERY
	SELECT
		c.name, c.version, c.status, c.document_sha256, NULL::TEXT, c.created_at, c.created_by, c.updated_at, c.updated_by
	FROM unnest(v_primary_keys) AS k(primary_key)
	JOIN workflow.connector_definitions AS c
		ON c.hub = p_hub AND c.name = k.primary_key ->> 'name' AND c.version = (k.primary_key ->> 'version')::INTEGER
	ORDER BY c.name, c.version;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_list_connectors(TEXT)
	IS 'Realizes IWorkflowConnectorStore.ListConnectorsAsync: a hub''s connector versions without documents, ordered by name and version; records the row access.';

-- ====================================================================================================
-- Procedure	:workflow.sp_delete_hub
-- Purpose		:As in script 00005, and it deletes the connectors of the hub too. The body is that of script 00005 with
-- 				 the one DELETE added; see script 00001 for the lock order it relies on. A publication in flight holds the
-- 				 hub's row, so it has committed by the time the barrier is passed.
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
	IS 'Deletes a hub''s storage and every instance it holds, approvals and logs included, removes its schedules and connectors, forgets its workers, and, for a hub that has a row in hubs, deletes the row and deactivates every API key the hub issued; a name with no row keeps its keys. It locks the hub''s own row first, which the routines that create rows of a hub share, so that it waits for the ones in flight; then the hub''s instance rows, one at a time in ascending instance_id order like the engine''s per-call routines, so that a checkpoint or any other call that holds an instance row and then writes the instance''s rows waits for it at that row instead of closing a cycle with it. Realizes IWorkflowStoreLifecycle.DeleteAsync.';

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
			AND p.proname = ANY(ARRAY['sp_publish_connector', 'sp_set_connector_status', 'fn_get_connector', 'fn_list_connectors'])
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
VALUES ('workflow', 10, '00010-connector-definitions.pgsql')
ON CONFLICT DO NOTHING;
