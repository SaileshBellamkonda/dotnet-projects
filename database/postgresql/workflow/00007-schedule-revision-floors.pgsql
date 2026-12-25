-- ====================================================================================================
-- Workflow Schema - Schedule revision floors
-- Purpose:        Keeps a schedule revision from being used twice: a schedule created after a delete starts above the
--                 revision the deleted one had, so a revision read from the deleted one is stale for the new one.
--                 Added: the table workflow.schedule_revision_floors, the trigger functions
--                 fn_keep_deleted_schedule_revision and fn_raise_new_schedule_revision, and the triggers
--                 tr_schedules_keep_revision and tr_schedules_raise_revision of workflow.schedules.
--                 No routine changes. Schedules deleted before this script ran are not known to it.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 6 (script 00006-schedule-revision-fences.pgsql). Run it as a superuser, or as a role that is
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
-- The previous script, or this one again, must be the latest recorded.
DO $BODY$
BEGIN
	IF to_regprocedure('workflow.get_version()') IS NULL THEN
		RAISE EXCEPTION 'Script workflow/00007-schedule-revision-floors.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (6, 7) THEN
		RAISE EXCEPTION 'Script workflow/00007-schedule-revision-floors.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Table	:workflow.schedule_revision_floors
-- Purpose	:For each hub that has had a schedule deleted, the highest revision a deleted schedule had. One row a hub
-- 			 rather than one a schedule id, so that it does not grow with the ids used. sp_delete_hub leaves the row:
-- 			 a hub created again under the name must not repeat the revisions of the one before.
-- Columns:
-- 		hub			- Task hub (TEXT, 1 to 255 characters)
-- 		revision	- Highest revision of a deleted schedule (BIGINT)
-- 		created_at	- Creation timestamp (TIMESTAMPTZ)
-- 		created_by	- Created by, the audit actor (TEXT, at most 255 characters)
-- 		updated_at	- Time of the last change (TIMESTAMPTZ)
-- 		updated_by	- Who made it, the audit actor (TEXT, at most 255 characters)
-- ====================================================================================================
CREATE TABLE IF NOT EXISTS workflow.schedule_revision_floors (
	hub			TEXT		NOT NULL,									-- Task hub
	revision	BIGINT		NOT NULL,									-- Highest deleted revision
	created_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- Creation timestamp
	created_by	TEXT		NOT NULL DEFAULT core.get_actor(),			-- Created by (audit actor)
	updated_at	TIMESTAMPTZ	NOT NULL DEFAULT CURRENT_TIMESTAMP,			-- Last change timestamp
	updated_by	TEXT		NOT NULL DEFAULT core.get_actor(),			-- Last changed by (audit actor)

	CONSTRAINT pk_schedule_revision_floors							PRIMARY KEY (hub),
	CONSTRAINT chk_schedule_revision_floors_hub						CHECK (char_length(hub) BETWEEN 1 AND 255),
	CONSTRAINT chk_schedule_revision_floors_revision				CHECK (revision >= 1),
	CONSTRAINT chk_schedule_revision_floors_created_by_length		CHECK (char_length(created_by) <= 255),
	CONSTRAINT chk_schedule_revision_floors_updated_by_length		CHECK (char_length(updated_by) <= 255)
);
ALTER TABLE workflow.schedule_revision_floors OWNER TO goldbull_owner;

COMMENT ON TABLE workflow.schedule_revision_floors
	IS 'For each task hub, the highest revision a deleted schedule had; a new schedule starts above it.';
COMMENT ON COLUMN workflow.schedule_revision_floors.hub IS 'Task hub.';
COMMENT ON COLUMN workflow.schedule_revision_floors.revision IS 'Highest revision of a schedule deleted from the hub.';
COMMENT ON COLUMN workflow.schedule_revision_floors.created_at IS 'Creation timestamp.';
COMMENT ON COLUMN workflow.schedule_revision_floors.created_by IS 'Audit actor that created the row.';
COMMENT ON COLUMN workflow.schedule_revision_floors.updated_at IS 'Time of the last change.';
COMMENT ON COLUMN workflow.schedule_revision_floors.updated_by IS 'Audit actor of that change.';

CREATE OR REPLACE TRIGGER tr_schedule_revision_floors_audit_columns
	BEFORE UPDATE ON workflow.schedule_revision_floors
	FOR EACH ROW
	EXECUTE FUNCTION core.update_audit_columns();
COMMENT ON TRIGGER tr_schedule_revision_floors_audit_columns ON workflow.schedule_revision_floors
	IS 'Sets the audit columns.';

-- ====================================================================================================
-- Function		:workflow.fn_keep_deleted_schedule_revision
-- Purpose		:Raises the floor of the hub to the revision of a deleted schedule. Row-lock order (docs/dev/sql.md): the
-- 				 schedule rows, then the floor.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_keep_deleted_schedule_revision()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	INSERT INTO workflow.schedule_revision_floors AS f (hub, revision)
	VALUES (OLD.hub, OLD.revision)
	ON CONFLICT (hub) DO UPDATE SET revision = excluded.revision
	WHERE f.revision < excluded.revision;

	RETURN NULL;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_keep_deleted_schedule_revision()
	IS 'Trigger: keeps the highest revision of the schedules deleted from a hub.';

CREATE OR REPLACE TRIGGER tr_schedules_keep_revision
	AFTER DELETE ON workflow.schedules
	FOR EACH ROW
	EXECUTE FUNCTION workflow.fn_keep_deleted_schedule_revision();
COMMENT ON TRIGGER tr_schedules_keep_revision ON workflow.schedules
	IS 'Keeps the revision of a deleted schedule from being used again.';

-- ====================================================================================================
-- Function		:workflow.fn_raise_new_schedule_revision
-- Purpose		:Puts a new schedule above the floor of its hub. It runs after the insert: the insert waits for an
-- 				 uncommitted delete of the same id, so the floor read here holds every earlier schedule of this one.
-- 				 The update moves the audit columns only to what the insert just wrote.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_raise_new_schedule_revision()
RETURNS TRIGGER
LANGUAGE plpgsql
SET search_path = workflow, pg_temp
AS $BODY$
BEGIN
	UPDATE workflow.schedules AS s
	SET revision = f.revision + 1
	FROM workflow.schedule_revision_floors AS f
	WHERE s.hub = NEW.hub AND s.schedule_id = NEW.schedule_id AND f.hub = NEW.hub;

	RETURN NULL;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_raise_new_schedule_revision()
	IS 'Trigger: starts a new schedule above the revision of every schedule deleted from its hub.';

CREATE OR REPLACE TRIGGER tr_schedules_raise_revision
	AFTER INSERT ON workflow.schedules
	FOR EACH ROW
	EXECUTE FUNCTION workflow.fn_raise_new_schedule_revision();
COMMENT ON TRIGGER tr_schedules_raise_revision ON workflow.schedules
	IS 'Starts a new schedule above the revision floor of its hub.';

-- ====================================================================================================
-- Ownership and privileges	:the functions this script creates
-- Purpose	:Gives each function to goldbull_owner and revokes EXECUTE from PUBLIC. A trigger function cannot be called
-- 			 by itself and needs no grant to fire.
-- ====================================================================================================
ALTER FUNCTION workflow.fn_keep_deleted_schedule_revision() OWNER TO goldbull_owner;
ALTER FUNCTION workflow.fn_raise_new_schedule_revision() OWNER TO goldbull_owner;
REVOKE ALL ON FUNCTION workflow.fn_keep_deleted_schedule_revision() FROM PUBLIC;
REVOKE ALL ON FUNCTION workflow.fn_raise_new_schedule_revision() FROM PUBLIC;

-- ====================================================================================================
-- Version history	:the last statement of the script, so that a run that fails partway records nothing.
-- ====================================================================================================
INSERT INTO core.schema_versions (schema_name, version, script)
VALUES ('workflow', 7, '00007-schedule-revision-floors.pgsql')
ON CONFLICT DO NOTHING;
