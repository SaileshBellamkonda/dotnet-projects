-- ====================================================================================================
-- Workflow Schema - Workflow Name Filters
-- Purpose:        Lets the PostgreSQL stores filter lists, aggregates, approvals, entity queries and cleanup and purge
--                 by workflow name, and lets an API key hold name patterns.
--                 Added: fn_name_pattern_to_like, fn_name_allowed, fn_execution_allowed and fn_api_key_names_valid
--                 (pure helpers), fn_validate_api_key_grant, and the column workflow.api_keys.workflow_names with its checks.
--                 Recreated with a trailing p_name_patterns parameter: fn_query_workflows, fn_count_workflows,
--                 fn_get_workflow_trend, fn_query_approvals, fn_query_entities, fn_count_entities,
--                 fn_list_entities_for_cleanup, sp_apply_entity_cleanup and sp_purge_instances.
--                 Recreated with a trailing p_workflow_names parameter and a new last result column: sp_create_api_key and
--                 fn_list_api_keys. fn_validate_api_key keeps its signature and matches only keys that hold '*'.
--                 A routine with a new parameter list gets its new signature first, takes the EXECUTE grants of the old one
--                 (the grant option included), and the old signature is dropped, so a call with the previous argument list
--                 still binds to the new one.
-- Version:        3.x
-- Dependencies:   the core scripts, database/postgresql/core, at core version 1 or later, and the workflow schema at
--                 version 2 (script 00002-signals-after-commit.pgsql). Run it as a superuser, or as a role that is
--                 already a member of goldbull_owner. Deploy it before the store packages that require it.
-- Last Updated:   2026-12-22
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
		RAISE EXCEPTION 'Script workflow/00003-workflow-name-filters.pgsql is out of order: the workflow schema records no version. Run workflow/00001-baseline.pgsql first.'
			USING ERRCODE = 'SV001';
	END IF;

	IF workflow.get_version() NOT IN (2, 3) THEN
		RAISE EXCEPTION 'Script workflow/00003-workflow-name-filters.pgsql is out of order: the workflow schema is at version %.', workflow.get_version()
			USING ERRCODE = 'SV001';
	END IF;
END
$BODY$;

-- ====================================================================================================
-- Name matching
-- ====================================================================================================
-- The three functions below decide whether a workflow name is allowed by a list of glob patterns, as
-- GoldBull.Workflow.WorkflowNamePatterns does in C#: the shared vectors of test/workflow/Goldens are asked of both. '*'
-- matches any run of characters, '?' exactly one character (a code point), everything else is literal, ordinal and case
-- sensitive. Pure functions: they read no table, so they are not SECURITY DEFINER and carry no search_path of their own,
-- which also lets the planner inline them.

-- ====================================================================================================
-- Function	:workflow.fn_name_pattern_to_like
-- Purpose	:Turns one glob pattern into a LIKE pattern with the default escape character. A backslash, '%' and '_' of the
-- 			 glob are escaped before '*' and '?' become '%' and '_', so no character of a pattern is ever a LIKE wildcard
-- 			 unless it was '*' or '?'. A run of '*' is collapsed to one, which is the same pattern and keeps the number of
-- 			 '%' (and so the work of LIKE, which is bounded by the product of the pattern's and the name's lengths) down.
-- 			 No SQL is built from the pattern: the result is a value, matched with LIKE, never executed.
-- Parameters:
-- 		p_pattern	- The glob pattern
-- Returns	:The LIKE pattern; NULL for a NULL pattern.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_name_pattern_to_like(
	p_pattern	TEXT
)
RETURNS TEXT
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $BODY$
	SELECT replace(replace(replace(replace(replace(
		regexp_replace(p_pattern, '[*]+', '*', 'g'),
		E'\\', E'\\\\'), '%', E'\\%'), '_', E'\\_'), '*', '%'), '?', '_');
$BODY$;
COMMENT ON FUNCTION workflow.fn_name_pattern_to_like(TEXT)
	IS 'Turns a glob pattern (* any run, ? one character, everything else literal) into a LIKE pattern: every backslash, percent sign and underscore of the glob is escaped and a run of stars becomes one percent sign.';

-- ====================================================================================================
-- Function	:workflow.fn_name_allowed
-- Purpose	:Whether a list of patterns allows a workflow name. A list holding exactly '*' allows every name, the reserved
-- 			 'Workflow/EntityCall' included. Otherwise that name is never allowed, and any other name is allowed when one
-- 			 pattern matches all of it. A NULL or empty list allows nothing, a NULL element matches nothing and is skipped
-- 			 wherever it stands, an empty pattern matches only the empty name, and a NULL name is never allowed.
-- Parameters:
-- 		p_patterns	- The glob patterns
-- 		p_name		- The workflow name
-- Returns	:TRUE or FALSE, never NULL.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_name_allowed(
	p_patterns	TEXT[],
	p_name		TEXT
)
RETURNS BOOLEAN
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $BODY$
	SELECT CASE
		WHEN p_patterns IS NULL OR p_name IS NULL THEN FALSE
		WHEN '*' = ANY(p_patterns) THEN TRUE
		WHEN p_name = 'Workflow/EntityCall' THEN FALSE
		ELSE EXISTS (
			SELECT 1
			FROM unnest(p_patterns) AS t(pattern)
			WHERE t.pattern IS NOT NULL AND p_name LIKE workflow.fn_name_pattern_to_like(t.pattern)
		)
	END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_name_allowed(TEXT[], TEXT)
	IS 'Whether glob patterns allow a workflow name: exactly * allows all, Workflow/EntityCall is allowed by nothing else, NULL and empty lists and NULL elements allow nothing. Mirrors WorkflowNamePatterns.IsAllowed.';

-- ====================================================================================================
-- Function	:workflow.fn_execution_allowed
-- Purpose	:Whether a list of patterns allows an execution: its workflow name is allowed and, when its instance id is an
-- 			 entity id ('@name@key': it starts with '@' and holds a second '@'), so is the entity name between the two.
-- 			 '@@key' is an entity id with an empty entity name; '@name' and an id that does not start with '@' are not
-- 			 entity ids. The key is never matched.
-- Parameters:
-- 		p_patterns		- The glob patterns
-- 		p_name			- The execution's workflow name
-- 		p_instance_id	- The instance id; NULL is no entity id
-- Returns	:TRUE or FALSE, never NULL.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_execution_allowed(
	p_patterns		TEXT[],
	p_name			TEXT,
	p_instance_id	TEXT
)
RETURNS BOOLEAN
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $BODY$
	SELECT workflow.fn_name_allowed(p_patterns, p_name)
		AND (
			p_instance_id IS NULL
			OR left(p_instance_id, 1) <> '@'
			OR strpos(substr(p_instance_id, 2), '@') = 0
			OR workflow.fn_name_allowed(p_patterns, substr(p_instance_id, 2, strpos(substr(p_instance_id, 2), '@') - 1))
		);
$BODY$;
COMMENT ON FUNCTION workflow.fn_execution_allowed(TEXT[], TEXT, TEXT)
	IS 'Whether glob patterns allow an execution: its workflow name, and for an entity id (@name@key) the entity name as well. Mirrors WorkflowNamePatterns.IsExecutionAllowed.';

-- ====================================================================================================
-- Filtered lists, counts and trends
-- ====================================================================================================
-- Each routine takes p_name_patterns after every existing parameter, so a call with the previous argument list still binds.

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
-- 		p_name_patterns					- Glob patterns of the workflow names the caller may see (see fn_execution_allowed). The default
-- 										  ARRAY['*'] is unrestricted and, with plan_cache_mode forcing a plan for the arguments given, adds no
-- 										  predicate to the plan; NULL or an empty array selects nothing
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
	p_include_hidden				BOOLEAN					DEFAULT FALSE,
	p_name_patterns					TEXT[]					DEFAULT ARRAY['*']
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
				AND ('*' = ANY(p_name_patterns) OR workflow.fn_execution_allowed(p_name_patterns, e.name, e.instance_id))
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
				AND ('*' = ANY(p_name_patterns) OR workflow.fn_execution_allowed(p_name_patterns, e.name, e.instance_id))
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
	JSONB, BOOLEAN, BOOLEAN, INTEGER, TIMESTAMPTZ, TEXT, TEXT, BOOLEAN, BOOLEAN, TEXT[]
)
	IS 'Realizes IWorkflowStateStore.QueryAsync (WorkflowQuery). Keyset-paginated on (execution_created_at, instance_id, execution_id), oldest or newest first per p_sort_descending, at most 1000 rows a page; the upper bound of a time range is exclusive. Uses starts_with rather than LIKE so a name or instance-id prefix containing _ or % is not treated as a wildcard. Hidden instances are left out unless p_include_hidden. Only executions that p_name_patterns allows are returned, so a page, a count and a trend over the same patterns agree.';

-- ====================================================================================================
-- Function		:workflow.fn_count_workflows
-- Purpose		:Counts matching workflows grouped by run status. Realizes IWorkflowStateStore.CountAsync.
-- 				Takes the SAME filter vocabulary as fn_query_workflows and applies exactly the same predicates,
-- 				minus the two that describe a PAGE rather than a filter -- the keyset cursor and the page size.
-- 				A count that honoured a different filter than the query it accompanies would be worse than no
-- 				count at all: a dashboard would show totals that disagree with the rows beneath them.
-- Parameters	:As fn_query_workflows, p_include_hidden included, without p_page_size, the continuation cursor and the
-- 				sort order.
-- 		p_name_patterns	- As fn_query_workflows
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
	p_include_hidden				BOOLEAN					DEFAULT FALSE,
	p_name_patterns					TEXT[]					DEFAULT ARRAY['*']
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
		AND ('*' = ANY(p_name_patterns) OR workflow.fn_execution_allowed(p_name_patterns, e.name, e.instance_id))
	GROUP BY e.run_status;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_count_workflows(
	TEXT, TEXT, TEXT, TEXT[], TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ, TIMESTAMPTZ,
	JSONB, BOOLEAN, BOOLEAN, BOOLEAN, TEXT[]
)
	IS 'Realizes IWorkflowStateStore.CountAsync. Same predicates as fn_query_workflows minus the page size and keyset cursor, so a count always agrees with the rows the matching query returns. Statuses with no matches are absent rather than zero. Restricted to the executions p_name_patterns allows.';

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
-- 		p_name_patterns	- Glob patterns of the workflow names the caller may see, as fn_query_workflows; entities are never
-- 						  counted, so the name of the execution decides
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
	p_include_hidden	BOOLEAN		DEFAULT FALSE,
	p_name_patterns	TEXT[]		DEFAULT ARRAY['*']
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
		AND ('*' = ANY(p_name_patterns) OR workflow.fn_name_allowed(p_name_patterns, e.name))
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
		AND ('*' = ANY(p_name_patterns) OR workflow.fn_name_allowed(p_name_patterns, e.name))
	GROUP BY 1, 2;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_get_workflow_trend(TEXT, TIMESTAMPTZ, TIMESTAMPTZ, INTERVAL, TEXT, JSONB, BOOLEAN, TEXT[])
	IS 'Realizes IWorkflowInsightsStore.GetTrendAsync: creations and completions per date_bin interval, entities excluded, current executions only. Empty intervals are absent. Hidden instances are left out unless p_include_hidden. Restricted to the executions p_name_patterns allows.';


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
-- 		p_name_patterns					- Glob patterns of the workflow names the caller may see (see fn_execution_allowed), matched against the
-- 										  execution that asked, joined on hub, instance and execution id. The default ARRAY['*'] is unrestricted:
-- 										  it adds no predicate to the plan, and approvals whose execution is gone are still returned. Otherwise an
-- 										  approval whose execution is gone is left out. NULL or an empty array selects nothing.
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
	p_continuation_approval_id		TEXT				DEFAULT NULL,
	p_name_patterns					TEXT[]						DEFAULT ARRAY['*']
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
				'*' = ANY(p_name_patterns)
				OR EXISTS (
					SELECT 1
					FROM workflow.executions e
					WHERE e.hub = a.hub AND e.instance_id = a.instance_id AND e.execution_id = a.execution_id
						AND workflow.fn_execution_allowed(p_name_patterns, e.name, e.instance_id)
				)
			)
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
COMMENT ON FUNCTION workflow.fn_query_approvals(TEXT, TEXT[], TEXT, TEXT[], INTEGER, TIMESTAMPTZ, TEXT, TEXT[])
	IS 'Realizes IWorkflowApprovalStore.QueryApprovalsAsync. Keyset-paginated on (requested_at, approval_id), oldest first, at most 1000 rows a page; group names match ignoring case. Half a cursor raises SQLSTATE 22023. Restricted to approvals of executions p_name_patterns allows (an approval whose execution is gone is left out); the row-access audit records the rows returned.';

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
-- 		p_name_patterns				- Glob patterns of the names the caller may see (see fn_execution_allowed): an entity is returned only when
-- 									both the entity name of its instance id and the name of its current execution are allowed. The
-- 									default ARRAY['*'] is unrestricted and adds no predicate to the plan. NULL or an empty array
-- 									selects nothing.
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
	p_locked_only				BOOLEAN	DEFAULT NULL,
	p_name_patterns				TEXT[]	DEFAULT ARRAY['*']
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
			SELECT x.execution_id, x.name, x.last_updated_at, x.input, x.custom_status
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
			AND ('*' = ANY(p_name_patterns) OR workflow.fn_execution_allowed(p_name_patterns, e.name, i.instance_id))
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
COMMENT ON FUNCTION workflow.fn_query_entities(TEXT, TEXT, BOOLEAN, INTEGER, TEXT, BOOLEAN, TEXT[])
	IS 'Realizes IWorkflowEntityStore.QueryEntitiesAsync. Keyset-paginated on instance_id alone, which needs no tie-breaker because pk_instances makes it unique within a hub; at most 1000 rows a page. Uses starts_with rather than LIKE so an entity name containing _ or % is not treated as a wildcard. p_locked_only is a tri-state filter: NULL matches every entity, TRUE/FALSE narrows to locked/unlocked. p_name_patterns narrows the page to entities whose entity name and execution name are both allowed; the page is filled from allowed rows only.';

-- ====================================================================================================
-- Function		:workflow.fn_count_entities
-- Purpose		:Counts the durable entities that exist. Realizes IWorkflowInsightsStore.CountEntitiesAsync. Applies
-- 				exactly fn_query_entities' predicates, minus the keyset cursor and the page size, so the total agrees with
-- 				what a full page walk returns.
-- Parameters:
-- 		p_hub					- Hub name
-- 		p_instance_id_prefix	- Instance ID prefix filter ("@name@" for one entity type), or NULL
-- 		p_locked_only			- NULL for no filter, TRUE for locked entities only, FALSE for unlocked only
-- 		p_name_patterns			- As fn_query_entities
-- Returns		:Exactly one row.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_count_entities(
	p_hub					TEXT,
	p_instance_id_prefix	TEXT	DEFAULT NULL,
	p_locked_only			BOOLEAN	DEFAULT NULL,
	p_name_patterns			TEXT[]	DEFAULT ARRAY['*']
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
		AND (p_locked_only IS NULL OR COALESCE(jsonb_typeof(parsed.status -> 'lockedBy') = 'string', FALSE) = p_locked_only)
		AND ('*' = ANY(p_name_patterns) OR workflow.fn_execution_allowed(p_name_patterns, e.name, i.instance_id));
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_count_entities(TEXT, TEXT, BOOLEAN, TEXT[])
	IS 'Realizes IWorkflowInsightsStore.CountEntitiesAsync. Same predicates as fn_query_entities minus the keyset cursor and page size, including the name patterns.';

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
-- 		p_name_patterns				- Glob patterns of the names the caller may see (see fn_execution_allowed): an entity is reported only when
-- 									both the entity name of its instance id and the name of its current execution are allowed. The
-- 									default ARRAY['*'] is unrestricted and adds no predicate to the plan. NULL or an empty array
-- 									selects nothing. The filter runs before the page limit, so a page is filled from allowed rows.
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
	p_after_instance_id			TEXT		DEFAULT NULL,
	p_name_patterns				TEXT[]		DEFAULT ARRAY['*']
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
			SELECT x.execution_id, x.name, x.last_updated_at, x.custom_status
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
			AND ('*' = ANY(p_name_patterns) OR workflow.fn_execution_allowed(p_name_patterns, e.name, i.instance_id))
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
COMMENT ON FUNCTION workflow.fn_list_entities_for_cleanup(TEXT, BOOLEAN, BOOLEAN, INTERVAL, INTEGER, TEXT, TEXT[])
	IS 'Realizes IWorkflowEntityStore.ListEntitiesForCleanupAsync, at most 1000 candidates a page. Two independent predicates: a lock holder present (reported unconditionally, since whether the owner is really gone is a question only the caller can answer), and none of the three fields plus an empty queue plus an idle window (empty; the queue is checked in SQL because the backlog field predates any message that arrived since the last checkpoint). p_name_patterns limits the report to entities whose entity name and execution name are both allowed. Advisory: nothing is deleted here.';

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
-- 		p_name_patterns			- Glob patterns of the names the caller may see (see fn_execution_allowed): an entity is a candidate only
-- 								  when both the entity name of its instance id and the name of its current execution are allowed, the
-- 								  same test fn_list_entities_for_cleanup applies, so what is reported is what is deleted. The default
-- 								  ARRAY['*'] is unrestricted and adds no predicate to the plan. NULL or an empty array deletes nothing.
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
			AND ('*' = ANY(p_name_patterns) OR workflow.fn_execution_allowed(p_name_patterns, e.name, i.instance_id))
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
COMMENT ON PROCEDURE workflow.sp_apply_entity_cleanup(TEXT, INTERVAL, INTEGER, TEXT[], TEXT[], TEXT[])
	IS 'Realizes IWorkflowEntityStore.ApplyEntityCleanupAsync: re-derives empty-entity candidates and deletes them, with everything they own, in one transaction. The predicate is that of fn_list_entities_for_cleanup''s empty branch, plus a lock_token IS NULL guard so that a claimed instance is never deleted. An entity another transaction holds is skipped, not waited for. p_instance_ids only narrows the candidates, and so does p_name_patterns: an entity that is not allowed is skipped, never deleted.';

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
-- 		p_name_patterns			- Glob patterns of the names the caller may see (see fn_execution_allowed). An instance is purged only when it
-- 								  has at least one execution and every execution of it is allowed, so an instance whose runs carry
-- 								  different names goes only when every name is. An instance with no execution row has no name to
-- 								  read and is left alone. The default ARRAY['*'] is unrestricted and adds no predicate to the plan, which
-- 								  is what maintenance passes. NULL or an empty array purges nothing. The filter runs before p_limit.
-- Notes		:A finished instance is not necessarily at rest: a rewind or a run again from a task makes it claimable
-- 				(sets visible_at) without changing run_status until that revival's own checkpoint. Such an instance, its
-- 				revival pending or claimed, is never purged: the lock is taken on instances that have neither visible_at
-- 				nor lock_token, a test PostgreSQL repeats on the latest row version once it holds the row. A purge over a
-- 				range skips an instance another transaction holds (FOR UPDATE SKIP LOCKED, oldest first) and leaves it for
-- 				a later call. The name filter only reads executions, in the same statement, and takes no lock: the rows the
-- 				statement locks, and the order it locks them in, are those of a purge without it. A purge that names its instances waits for them, in ascending instance_id order, so that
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
COMMENT ON PROCEDURE workflow.sp_purge_instances(TEXT, TIMESTAMPTZ, TIMESTAMPTZ, TEXT[], INTEGER, TEXT[], TIMESTAMPTZ, INTEGER, TEXT[])
	IS 'Realizes IWorkflowStateStore.PurgeInstancesAsync: bounded/batched row-wise delete across history, executions, messages, step_messages, approvals, log_streams and instances, approval notices and log entries following their parents. Only finished instances with no pending or claimed work are purged. A purge over a range skips instances in use; a purge naming instance ids waits for them. p_name_patterns restricts the purge to instances whose every execution is allowed, and adds no lock.';

-- ====================================================================================================
-- API key name patterns
-- ====================================================================================================
-- A database key holds the workflow names it may use. A key made before this script, and one made without a list, holds
-- the single pattern '*', which is no restriction. The released validation routine matches only such a key, so a server
-- that does not read the patterns cannot authenticate a restricted one; fn_validate_api_key_grant returns the patterns.

-- ====================================================================================================
-- Function		:workflow.fn_api_key_names_valid
-- Purpose		:Tells whether every pattern of a key's list is usable as an entry: not blank and at most 256 characters. NULL
-- 				entries and the shape of the list are checked beside it (see the constraints of workflow.api_keys).
-- Parameters:
-- 		p_names	- The key's name patterns
-- Returns		:TRUE when no entry is blank or longer than 256 characters.
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_api_key_names_valid(
	p_names	TEXT[]
)
RETURNS BOOLEAN
LANGUAGE sql
IMMUTABLE
PARALLEL SAFE
AS $BODY$
	SELECT NOT EXISTS (
		SELECT 1
		FROM unnest(p_names) AS n(pattern)
		WHERE n.pattern ~ '^\s*$' OR char_length(n.pattern) > 256
	);
$BODY$;
COMMENT ON FUNCTION workflow.fn_api_key_names_valid(TEXT[])
	IS 'Backs chk_api_keys_workflow_names_entries and sp_create_api_key: TRUE when no entry of the list is blank or longer than 256 characters. A NULL entry is not judged here.';

-- ====================================================================================================
-- Table		:workflow.api_keys
-- Purpose		:Adds workflow_names. A constant default is added without rewriting the table, and every existing key holds
-- 				ARRAY['*']. The checks are added NOT VALID and then validated, so that the table is locked only briefly.
-- ====================================================================================================
ALTER TABLE workflow.api_keys ADD COLUMN IF NOT EXISTS workflow_names TEXT[] NOT NULL DEFAULT ARRAY['*'];
COMMENT ON COLUMN workflow.api_keys.workflow_names
	IS 'The workflow name patterns this key may use, read as WorkflowNamePatterns describes; ARRAY[''*''] is no restriction. One list of 1 to 64 patterns, none NULL, blank or longer than 256 characters.';

DO $BODY$
DECLARE
	v_check	RECORD;
BEGIN
	FOR v_check IN
		SELECT c.constraint_name, c.definition
		FROM (VALUES
			('chk_api_keys_workflow_names_count', 'CHECK (COALESCE(array_ndims(workflow_names), 0) = 1 AND cardinality(workflow_names) BETWEEN 1 AND 64)'),
			('chk_api_keys_workflow_names_null', 'CHECK (array_position(workflow_names, NULL) IS NULL)'),
			('chk_api_keys_workflow_names_entries', 'CHECK (workflow.fn_api_key_names_valid(workflow_names))')
		) AS c(constraint_name, definition)
	LOOP
		IF NOT EXISTS (
			SELECT 1
			FROM pg_catalog.pg_constraint AS k
			WHERE k.conrelid = 'workflow.api_keys'::REGCLASS AND k.conname = v_check.constraint_name
		) THEN
			EXECUTE format('ALTER TABLE workflow.api_keys ADD CONSTRAINT %I %s NOT VALID', v_check.constraint_name, v_check.definition);
		END IF;

		EXECUTE format('ALTER TABLE workflow.api_keys VALIDATE CONSTRAINT %I', v_check.constraint_name);
	END LOOP;
END;
$BODY$;
COMMENT ON CONSTRAINT chk_api_keys_workflow_names_count ON workflow.api_keys
	IS 'Ensures workflow_names is one list of 1 to 64 patterns.';
COMMENT ON CONSTRAINT chk_api_keys_workflow_names_null ON workflow.api_keys
	IS 'Ensures no pattern of workflow_names is NULL.';
COMMENT ON CONSTRAINT chk_api_keys_workflow_names_entries ON workflow.api_keys
	IS 'Ensures no pattern of workflow_names is blank or longer than 256 characters.';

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
-- 		p_workflow_names	- The workflow name patterns the key may use. The default ARRAY['*'] is no restriction, so a call made
-- 							  without it creates an unrestricted key. One list of 1 to 64 patterns, none NULL, blank or longer than 256
-- 							  characters; NULL, an empty list and any other shape raise 22023 and create nothing.
-- Errors		:22023 for a public id, digest, version or name list that does not have the form above;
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
	INOUT p_created_at	TIMESTAMPTZ DEFAULT NULL,
	p_workflow_names	TEXT[] DEFAULT ARRAY['*']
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

	IF p_workflow_names IS NULL
		OR COALESCE(array_ndims(p_workflow_names), 0) <> 1
		OR cardinality(p_workflow_names) NOT BETWEEN 1 AND 64
		OR array_position(p_workflow_names, NULL) IS NOT NULL
		OR NOT workflow.fn_api_key_names_valid(p_workflow_names) THEN
		RAISE EXCEPTION 'p_workflow_names must be one list of 1 to 64 patterns, none null or blank and none over 256 characters.'
			USING ERRCODE = 'invalid_parameter_value';
	END IF;

	p_key_prefix := 'wfk_' || p_public_id;

	CALL workflow.sp_lock_hub(p_hub_name);

	INSERT INTO workflow.api_keys (hub_name, name, key_prefix, key_digest, pepper_version, scopes, workflow_names)
	VALUES (p_hub_name, p_name, p_key_prefix, p_key_digest, p_pepper_version, p_scopes, p_workflow_names)
	RETURNING id, created_at INTO p_id, p_created_at;
END;
$BODY$;
COMMENT ON PROCEDURE workflow.sp_create_api_key(TEXT, TEXT, TEXT, TEXT, BYTEA, SMALLINT, UUID, TEXT, TIMESTAMPTZ, TEXT[])
	IS 'Realizes IWorkflowApiKeyStore.CreateKeyAsync. Stores the caller''s MAC of the raw key and the pepper''s version, never the key; the stored lookup prefix is wfk_ and the public id. Stores the key''s workflow name patterns, ARRAY[''*''] when none are given. Raises SQLSTATE 22023 for a malformed public id, digest, version or name list, 23505 for a public id already taken, and DT003 when the hub is deleted while the call waits.';

-- ====================================================================================================
-- Function		:workflow.fn_list_api_keys
-- Purpose		:Lists every active API key registered for a hub, most recently created first. Never
-- 				returns key_digest. Realizes IWorkflowApiKeyStore.ListKeysAsync.
-- Parameters:
-- 		p_hub_name	- The hub to list keys for
-- Returns		:One row per active key, most recently created first, with the key's workflow name patterns as the last column.
-- ====================================================================================================
DO $MIGRATE$
DECLARE
	v_old		REGPROCEDURE := to_regprocedure('workflow.fn_list_api_keys(text)');
	v_roles		TEXT[] := ARRAY[]::TEXT[];
	v_options	TEXT[] := ARRAY[]::TEXT[];
	v_grant		RECORD;
	v_index		INTEGER;
BEGIN
	-- The result gains a column, which CREATE OR REPLACE cannot do: the old function is dropped, and the EXECUTE grants it held
	-- (the grant option included) are given to the new one. When the old function is already gone, it is replaced in place.
	IF v_old IS NOT NULL AND pg_get_function_result(v_old) NOT LIKE '%workflow_names%' THEN
		FOR v_grant IN
			SELECT r.rolname AS grantee, a.is_grantable
			FROM pg_catalog.pg_proc AS p
			CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) AS a
			JOIN pg_catalog.pg_roles AS r ON r.oid = a.grantee
			WHERE p.oid = v_old
				AND a.privilege_type = 'EXECUTE'
				AND a.grantee <> p.proowner
			ORDER BY r.rolname
		LOOP
			v_roles := array_append(v_roles, v_grant.grantee);
			v_options := array_append(v_options, CASE WHEN v_grant.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END);
		END LOOP;

		DROP FUNCTION workflow.fn_list_api_keys(TEXT);
	END IF;

	EXECUTE $CREATE$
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
	updated_at	TIMESTAMPTZ,
	workflow_names	TEXT[]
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
	SELECT k.id, k.hub_name, k.name, k.key_prefix, k.scopes, k.is_active, k.created_at, k.updated_at, k.workflow_names
	FROM unnest(v_keys) AS k
	ORDER BY k.created_at DESC;
END;
$BODY$;
	$CREATE$;

	FOR v_index IN 1..cardinality(v_roles) LOOP
		EXECUTE format('GRANT EXECUTE ON FUNCTION workflow.fn_list_api_keys(TEXT) TO %I%s', v_roles[v_index], v_options[v_index]);
	END LOOP;
END;
$MIGRATE$;
COMMENT ON FUNCTION workflow.fn_list_api_keys(TEXT)
	IS 'Realizes IWorkflowApiKeyStore.ListKeysAsync. Never returns key_digest. The last column is the key''s workflow name patterns.';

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
-- Returns		:Zero or one row: the matched key's ID and scopes, or nothing on a miss. Only a key that holds the pattern '*' is
-- 				matched: a key limited to workflow names is matched by fn_validate_api_key_grant alone, because this routine
-- 				returns scopes only and a caller using it would drop the limit.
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
		AND '*' = ANY(ak.workflow_names)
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
	IS 'Realizes IWorkflowApiKeyStore.ValidateKeyAsync. Matches the one row of (hub_name, key_prefix, is_active) that holds the pattern * and whose pepper_version and key_digest are one of the presented pairs, and audits row access only on a match. Raises SQLSTATE 22023 for malformed arrays.';

-- ====================================================================================================
-- Function		:workflow.fn_validate_api_key_grant
-- Purpose		:Looks up a presented key, given as its MACs, against a hub and returns the matched key's scopes. The caller
-- 				computes one MAC for each pepper it accepts; the raw key never reaches the database. The one exception to this
-- 				schema's row-access-auditing rule: a miss touches no real row, so only a match is audited. Realizes
-- 				IWorkflowApiKeyStore.ValidateKeyAsync.
-- Parameters:
-- 		p_hub_name			- The hub the key must authorize
-- 		p_key_prefix		- The presented key's prefix, unique across hubs
-- 		p_pepper_versions	- The versions of the caller's peppers, 1 to 4 positive values
-- 		p_key_digests		- The presented key's MAC under each of those peppers, in the same order, 32 bytes each
-- Returns		:Zero or one row: the matched key's ID, scopes and workflow name patterns, or nothing on a miss. A key is matched
-- 				whether or not it is limited to workflow names; the caller applies the patterns it is given.
-- Errors		:22023 for arrays that are not one-dimensional, differ in length, hold none or more than 4 elements, or hold a
-- 				version below 1 or a digest that is not 32 bytes
-- ====================================================================================================
CREATE OR REPLACE FUNCTION workflow.fn_validate_api_key_grant(
	p_hub_name			TEXT,
	p_key_prefix		TEXT,
	p_pepper_versions	SMALLINT[],
	p_key_digests		BYTEA[]
)
RETURNS TABLE (
	id				UUID,
	scopes			TEXT,
	workflow_names	TEXT[]
)
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = workflow, pg_temp
AS $BODY$
DECLARE
	v_matched_id		UUID;
	v_matched_scopes	TEXT;
	v_matched_names		TEXT[];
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

	SELECT ak.id, ak.scopes, ak.workflow_names
	INTO v_matched_id, v_matched_scopes, v_matched_names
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

	RETURN QUERY SELECT v_matched_id, v_matched_scopes, v_matched_names;
END;
$BODY$;
COMMENT ON FUNCTION workflow.fn_validate_api_key_grant(TEXT, TEXT, SMALLINT[], BYTEA[])
	IS 'Realizes IWorkflowNamedApiKeyStore.ValidateKeyGrantAsync. Matches, restricted or not, the one row of (hub_name, key_prefix, is_active) whose pepper_version and key_digest are one of the presented pairs, and audits row access only on a match. Returns the key''s scopes and workflow name patterns. Raises SQLSTATE 22023 for malformed arrays.';

-- The new validation routine is called by whoever calls the released one, so it takes the EXECUTE grants of that one (the grant
-- option included). A re-run gives the same grants again.
DO $BODY$
DECLARE
	v_grant	RECORD;
BEGIN
	FOR v_grant IN
		SELECT r.rolname AS grantee, a.is_grantable
		FROM pg_catalog.pg_proc AS p
		CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) AS a
		JOIN pg_catalog.pg_roles AS r ON r.oid = a.grantee
		WHERE p.oid = to_regprocedure('workflow.fn_validate_api_key(text,text,smallint[],bytea[])')
			AND a.privilege_type = 'EXECUTE'
			AND a.grantee <> p.proowner
		ORDER BY r.rolname
	LOOP
		EXECUTE format('GRANT EXECUTE ON FUNCTION workflow.fn_validate_api_key_grant(TEXT, TEXT, SMALLINT[], BYTEA[]) TO %I%s', v_grant.grantee,
			CASE WHEN v_grant.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END);
	END LOOP;
END;
$BODY$;

-- ====================================================================================================
-- Grants and old signatures
-- ====================================================================================================
-- Copies each EXECUTE grant of an old signature to the recreated one, then drops the old one, as script 00002 does. When the
-- old signature is gone, because the script ran before, there is nothing to copy and the new routine keeps its grants.
-- Nothing is kept in a temporary table: the deployment tool replays on one session. The only dynamic text is the catalog's
-- own routine signature and role name, quoted by format(), never caller input.
DO $BODY$
DECLARE
	v_pair		RECORD;
	v_grant		RECORD;
BEGIN
	FOR v_pair IN
		SELECT to_regprocedure(s.old_signature) AS old_routine, to_regprocedure(s.new_signature) AS new_routine
		FROM (VALUES
			('workflow.fn_query_workflows(text,text,text,text[],timestamptz,timestamptz,timestamptz,timestamptz,jsonb,boolean,boolean,integer,timestamptz,text,text,boolean,boolean)',
				'workflow.fn_query_workflows(text,text,text,text[],timestamptz,timestamptz,timestamptz,timestamptz,jsonb,boolean,boolean,integer,timestamptz,text,text,boolean,boolean,text[])'),
			('workflow.fn_count_workflows(text,text,text,text[],timestamptz,timestamptz,timestamptz,timestamptz,jsonb,boolean,boolean,boolean)',
				'workflow.fn_count_workflows(text,text,text,text[],timestamptz,timestamptz,timestamptz,timestamptz,jsonb,boolean,boolean,boolean,text[])'),
			('workflow.fn_get_workflow_trend(text,timestamptz,timestamptz,interval,text,jsonb,boolean)',
				'workflow.fn_get_workflow_trend(text,timestamptz,timestamptz,interval,text,jsonb,boolean,text[])'),
			('workflow.fn_query_approvals(text,text[],text,text[],integer,timestamptz,text)',
				'workflow.fn_query_approvals(text,text[],text,text[],integer,timestamptz,text,text[])'),
			('workflow.fn_query_entities(text,text,boolean,integer,text,boolean)',
				'workflow.fn_query_entities(text,text,boolean,integer,text,boolean,text[])'),
			('workflow.fn_count_entities(text,text,boolean)',
				'workflow.fn_count_entities(text,text,boolean,text[])'),
			('workflow.fn_list_entities_for_cleanup(text,boolean,boolean,interval,integer,text)',
				'workflow.fn_list_entities_for_cleanup(text,boolean,boolean,interval,integer,text,text[])'),
			('workflow.sp_apply_entity_cleanup(text,interval,integer,text[],text[])',
				'workflow.sp_apply_entity_cleanup(text,interval,integer,text[],text[],text[])'),
			('workflow.sp_purge_instances(text,timestamptz,timestamptz,text[],integer,text[],timestamptz,integer)',
				'workflow.sp_purge_instances(text,timestamptz,timestamptz,text[],integer,text[],timestamptz,integer,text[])'),
			('workflow.sp_create_api_key(text,text,text,text,bytea,smallint,uuid,text,timestamptz)',
				'workflow.sp_create_api_key(text,text,text,text,bytea,smallint,uuid,text,timestamptz,text[])')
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
			AND p.proname = ANY(ARRAY['fn_name_pattern_to_like', 'fn_name_allowed', 'fn_execution_allowed', 'fn_query_workflows', 'fn_count_workflows', 'fn_get_workflow_trend', 'fn_query_approvals', 'fn_query_entities', 'fn_count_entities', 'fn_list_entities_for_cleanup', 'sp_apply_entity_cleanup', 'sp_purge_instances', 'fn_api_key_names_valid', 'sp_create_api_key', 'fn_list_api_keys', 'fn_validate_api_key', 'fn_validate_api_key_grant'])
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
VALUES ('workflow', 3, '00003-workflow-name-filters.pgsql')
ON CONFLICT DO NOTHING;
