# SQL Database Standards

> **Scope**: This repository's additions to, and differences from, the `database:postgresql` skill, for the `.pgsql`
> schema scripts in [the PostgreSQL scripts folder](../../database/postgresql/) and the C# that calls them.

General PostgreSQL conventions (casing, naming, header blocks, dependency checks, data types, constraints, indexes,
audit columns, routines, comments and security) come from the `database:postgresql` skill of the `database` plugin
([`SaileshBellamkonda/claude-skills`](https://github.com/SaileshBellamkonda/claude-skills)). This page holds only what
this repository adds to or changes in them; where the two differ, this page wins.

## Table of Contents

- [Schema Organization](#schema-organization)
- [Differences from the skill's defaults](#differences-from-the-skills-defaults)
- [Parameters in C# Statements](#parameters-in-c-statements)
- [Cross-Schema References](#cross-schema-references)
- [Append-Only (Immutable) Tables](#append-only-immutable-tables)
- [Hot-Path Runtime Tables](#hot-path-runtime-tables)
- [Row-Lock Order](#row-lock-order)
- [Partitioned Tables](#partitioned-tables)
- [Script Execution Order](#script-execution-order)
- [Adding a Script](#adding-a-script)
- [Security](#security)
- [Extensions Used](#extensions-used)

## Schema Organization

| Schema | Holds |
|--------|-------|
| `core` | Shared objects: extensions, the audit functions and the row-access table, the schema version history, `users`, `groups`, `group_members`, `applications` |
| `connections` | The OAuth2 tokens that workers share, encrypted by the application: `oauth2_tokens` |
| `dashboards` | Dashboards, their last revisions, their shares and the settings of each user: `dashboards`, `dashboard_revisions`, `dashboard_shares`, `user_dashboard_settings` |
| `logging` | Centralized structured logging: `logs`, with the structured properties in `hstore` |
| `nettiller` | NetTiller's device session leases and configuration archive, shared by the workers that use one database: `device_leases`, `config_versions` |
| `opsrotaplus` | The OpsRotaPlus domain: assignment groups, shift roster, escalation matrix, automation rules |
| `workflow` | The workflow engine's storage: hubs, instances, execution history, dispatch queues, approvals, run logs, workers, schedules |

## Differences from the skill's defaults

**Audit objects live in `core`.** There is no `audit` schema. The shared objects are `core.update_audit_columns()` (the
audit trigger function), `core.get_actor()` (the actor chain behind `created_by` and `updated_by`),
`core.sp_record_row_access_set(...)` (row-access auditing) and its table `core.audit_table_row_last_accessed`, which
keeps the last access of a row.

**Existing names are kept.** Routine, table and column names are only written in lower case, never renamed, because C#
calls them. That includes columns the skill would advise against, such as `timestamp`, `level` and `action`. The one
exception: a name that is a reserved word and had to be quoted may be renamed.

**Keys and server version.** PostgreSQL 16 is the minimum. The key default is `uuid_generate_v4()` from `uuid-ossp`;
`uuidv7()` is not used while 16 is the minimum.

**One owner role.** The `NOLOGIN` role `goldbull_owner` owns the objects of all seven schemas. The core scripts create it
behind a `to_regrole` guard, and it is never a superuser. The application role belongs to the deployer: the scripts
neither create it nor grant it anything.

**Ownership and privileges are set from the catalog.** A script does not follow each routine with its own
`ALTER ... OWNER TO` and `REVOKE`: it ends with a block that loops over `pg_proc`, gives every routine of its schema to
the owner role and revokes `EXECUTE` from `PUBLIC` on every `SECURITY DEFINER` one, so a routine added later is covered.

**Lint configuration.** `database/postgresql/.pgsql-lint.json` sets the target version and disables two rules.
`definer-revoke` and `definer-owner` look for a static `REVOKE ... FROM PUBLIC` and `ALTER ... OWNER TO` statement per
routine, which the linter cannot see in a catalog loop. `SecurityDefinerPrivilegeTests` checks both on a live database
instead.

**Audit triggers and generated columns.** The skill puts `WHEN (OLD.* IS DISTINCT FROM NEW.*)` on every audit trigger.
PostgreSQL rejects that clause in a `BEFORE` trigger on a table with a stored generated column, so the triggers of
`core.users`, `core.groups` and `core.applications` (each has `search_vector`) have none. Use the clause only on tables
without generated columns.

**The audit trigger of `workflow.schedules`.** It fires only `WHEN (OLD.revision IS DISTINCT FROM NEW.revision)`. The
revision rises with what a caller does (update, pause, resume) and not with the lease and round writes of the scheduler,
so `updated_at` and `updated_by` keep naming the last change a caller made.

**The rules of the schedule routines.** `sp_create_schedule` refuses a taken id (`DT006`) and a hub that holds 1000
schedules (`DT007`); it counts without a lock on other creates, so concurrent ones can pass the limit by a few.
`sp_update_schedule`, `sp_set_schedule_paused`, `sp_delete_schedule` and `sp_start_scheduled` refuse a stale revision
(`DT008`). The store maps the three to the
schedule exceptions.

**The rules of the connector routines.** `sp_publish_connector` refuses a name and version the hub holds (`DT009`), a
hub that holds 500 versions and a publication that passes the steps or schema bytes it names (`DT010`); it counts under a
lock on the hub row, so no two publishers pass a limit together. `sp_set_connector_status` moves a version from `Active`
to `Retired` or `Blocked` and from `Retired` to `Blocked`, and refuses a move back (`DT011`). No routine changes the
document of a stored version. The store maps the three to the connector exceptions.

**The rota store records no row access.** `OpsRotaPlus.PostgreSQL` reads its tables with direct statements, the name,
e-mail address and phone number of `core.users` included, so none of those reads reaches
`core.sp_record_row_access_set`. A caller names an end user in the audit columns with an `OpsRotaPlusAuditActor` scope:
inside one the store runs each statement in a transaction that sets `app.user` for that transaction only. Without a scope
`created_by` and `updated_by` hold the actor of the connection.

## Parameters in C# Statements

Under `src/`, a bound parameter that a C# statement passes to a routine is named after the routine parameter, with an
`@` in front, in upper case as the code writes it:

```csharp
const string sql = "CALL WORKFLOW.SP_REVOKE_API_KEY(@P_HUB_NAME, @P_ID)";
```

## Cross-Schema References

No foreign key crosses a schema boundary: a column that points into another schema is a logical reference with a check
that rejects the nil UUID (the skill's "Cross-schema references").

**Exception**: `opsrotaplus.escalation_matrix.target_group_id` points at `opsrotaplus.assignment_groups` for the
`reassign` action and at `core.groups` for the `notify` action, which one foreign key cannot express. The trigger function
`opsrotaplus.check_escalation_target_group_fk` checks the target when a matrix row is inserted or its action or target
group changes. It does not guard the other direction: deleting a group does not look at the matrix rows that name it, and the lookup takes no row lock. A new
cross-schema check needs the same written exception here and in the script header.

## Append-Only (Immutable) Tables

These tables are never updated; they have no `updated_*` columns and no audit trigger:

| Table | Notes |
|-------|-------|
| `core.schema_versions` | One row for each script that ran; `applied_at` and `applied_by` stand in for `created_at` and `created_by` |
| `logging.logs` | A trigger rejects `UPDATE` and `DELETE`, for the owner too; the application role needs `INSERT` and `SELECT` only. Retention removes whole partitions |
| `logging.query_audit` | A trigger rejects `UPDATE` and `DELETE`, for the owner too |
| `logging.checkpoints`, `logging.exports` | A trigger rejects `UPDATE`, `DELETE` and `TRUNCATE`; they have `created_at` and `created_by` |
| `logging.partition_history` | A trigger rejects `UPDATE`, `DELETE` and `TRUNCATE`; it has `created_at` and `created_by` |
| `workflow.log_entries` | Rows are removed with their `workflow.log_streams` row |
| `workflow.history` | Also [hot-path](#hot-path-runtime-tables) |
| `core.group_members` | Rows are inserted and deleted, never updated; it has `created_at` and `created_by` |
| `nettiller.config_versions` | Rows are inserted and purged, never updated; it has `created_at` and `created_by` |

## Hot-Path Runtime Tables

The exemption, its criteria and where it must be declared are the skill's "Hot-path tables".

**Currently classified hot-path**: `workflow.instances`, `workflow.executions`, `workflow.history`, `workflow.messages`,
`workflow.step_messages`, `workflow.limit_keys`, `workflow.fair_clocks`, `nettiller.device_leases`. `workflow.hubs` is explicitly **not** hot-path and keeps full
conformance. This list is exhaustive: adding a table to it requires the same review as changing this document.
`SqlStandardsConformanceTests` holds a copy of the `workflow` part of this list, of the audited tables and of the
append-only tables, so they change together; `NettillerSchemaTests` checks the `nettiller` table.

`nettiller.device_leases` is hot-path because every held lease writes its row at each heartbeat, so an audit trigger would
double the cost of a renewal, and the table holds no personal data and nothing a person reads. It keeps the audit columns,
which the renewal sets itself.

`workflow.limit_keys` and `workflow.fair_clocks` are hot-path because admission writes the first and a claim in weighted
order writes the second. They hold lock rows and scheduling state, and no function returns their rows. Their rows have
`created_at` and `created_by` only.

**How the `workflow` scripts apply row-access auditing** (the schema header says the same):

- The hot-path tables are exempt on their own runtime-dispatch read and write path only. Every field of theirs that a
  person or an API can read is also reachable through an audited `fn_*` function.
- `workflow.log_entries` is append-only and `workflow.log_streams` fully audited, neither hot-path; `fn_get_logs` records
  the access, one entry per execution read.
- `workflow.workers` is not hot-path; it has the audit trigger, and `fn_list_workers` records the access.
- `workflow.limits` and `workflow.fairness_keys` are not hot-path and have the audit trigger. `fn_list_limits`,
  `fn_get_limit_usage`, `fn_get_fairness_key` and `fn_get_fairness_usage` record the rows they report on, and
  `fn_get_fairness_settings` records the hub.
- `workflow.schedules` is not hot-path; `fn_get_schedule` and `fn_query_schedules` record the schedules they return.
- `workflow.connector_definitions` is not hot-path and has the audit trigger; `fn_get_connector` and `fn_list_connectors`
  record the versions they return.
- `workflow.schedule_revision_floors` is not hot-path and has the audit trigger. It holds one number for each hub that
  has had a schedule deleted, no personal data, and no function returns it.
- `workflow.hubs`, `workflow.api_keys`, `workflow.approvals` and `workflow.approval_notices` are not hot-path and have the
  audit trigger. `fn_list_api_keys` records the keys it returns and `fn_validate_api_key` records a key only when it
  matches. `fn_get_approval`, `fn_query_approvals` and `fn_claim_approval_notice` record the approvals they return; a
  notice holds only delivery bookkeeping.
- Every dashboard and query function records the access: `fn_get_workflow_state`, `fn_get_all_execution_states`,
  `fn_get_history`, `fn_get_history_page`, `fn_query_workflows`, `fn_get_recent_runs`, `fn_get_child_workflows`,
  `fn_get_entity`, `fn_list_entity_backlog`, `fn_query_entities`, `fn_list_entities_for_cleanup`, `fn_get_step_queue`.
- Aggregates do not: `fn_count_workflows`, `fn_count_entities` and `fn_get_workflow_trend` return no row a caller can
  see, and one audit entry per counted row on each dashboard refresh would be a denial-of-service risk for the audit
  table.

**Claim routines** follow the skill's "Claim functions". The lease columns here are `lock_token`, `locked_by`,
`locked_until` and `dequeue_count`; `fn_claim_step` also calls `pg_notify` on the hub's change-feed channel
(`fn_change_channel`) after its lease write, unless its trailing `p_signal` is `FALSE`, which is what the store passes: it
sends the notification itself after the commit ([the change feed](workflow/engine-and-storage.md#6-the-postgresql-provider)).

## Row-Lock Order

**Rule**: routines that lock more than one row of a table that other routines lock too take those rows in ONE order, the
same in every routine, or two of them can each hold a row the other waits for. PostgreSQL aborts one of the two with
`40P01`, which costs a retry and, under load, a stream of them. For `workflow.instances`, which every write routine of
the schema touches, the order is:

- **One pass, before anything else.** Take every `instances` row the call needs in one pass over the distinct keys, in
  ascending `(hub, instance_id)` order, before touching a row an instance owns (its messages, steps, history,
  executions, approvals, logs). A routine's own row is one key of the pass, not a lock taken ahead of it (a checkpoint
  checks its fence there), and a routine that takes a step row takes its instance's row first. Two calls over overlapping
  instances then meet at the smallest key they share, and the one behind waits holding only smaller ones, so they cannot
  wait for each other. One case skips the pass: a send to one plain instance that no message of the call starts.
- **The cursor is the order.** Drive the pass with `FOR ... IN SELECT DISTINCT ... ORDER BY ... LOOP` and lock one row
  per iteration. A multi-row `UPDATE ... FROM` locks in plan order and a multi-row `INSERT ... SELECT` inserts in no
  documented order, so neither may be the pass.
- **One comparator.** The database's default collation, in every statement that orders keys. No `COLLATE` clause in
  some of them.
- **Every key ends in one of three states.** Locked, because the row exists; inserted at its place in the order
  (`ON CONFLICT DO NOTHING`, and when that lost the race, lock the row the other transaction left at the same place),
  because the key is absent and the call creates it; or left alone, because it is absent and not the call's to create.
  Never silently skipped.
- **Modes.** `FOR NO KEY UPDATE` for a row the call updates without changing its key (the lock the visibility update
  takes), `FOR UPDATE` only where another routine's `FOR UPDATE` must be excluded; an entity target of a send and a
  checkpoint's own row take `FOR UPDATE`. Both modes conflict with the entity cleanup's `FOR UPDATE`, so the cleanup
  cannot delete an entity under a message queued for it. Never a stronger lock than the routine took on that row before.
- **Never wait out of order.** A key that appears after the pass (a concurrent create committed it before the call
  recomputed visibility) is taken `NOWAIT`. When another transaction holds it,
  do not wait for it while holding larger keys: the attempt fails with SQLSTATE `40001` and a fixed message that begins
  `late key`, and the routine repeats itself inside, so that the repeat waits for that key first, holding nothing. The
  pass and everything it protects run in a loop over a `BEGIN ... EXCEPTION WHEN SQLSTATE '40001'` block, which is a
  subtransaction: its failure releases every lock and every write of the attempt. The handler repeats only a message
  that begins `late key` and re-raises any other error, another `40001` and a deadlock included, with a bare `RAISE`.
  PL/pgSQL variables are not rolled back, so the top of the block resets every variable the attempt assigns.
  Notifications are sent after the loop, and arguments that no attempt changes are computed before it. At most five
  attempts are made; the fifth failure re-raises the `late key` error, which applies nothing and which the caller
  repeats.
- **The price is the hold time.** A row taken at the start of the call is held until the commit, so one row that many
  concurrent callers address queues them for the length of a call. Keep the work between the pass and the commit short;
  the measured cost is under "Cost on a hot row" in
  [Workflow engine and storage](workflow/engine-and-storage.md).
- **After the pass, touch only rows the pass holds.**
- **The hub locks and the hub row come first.** A routine that takes several of these takes them in this order, before
  any other row: the step lock, the writer lock (both [advisory](#hub-advisory-locks)), the `workflow.hubs` row. A
  routine that creates rows of a hub (`sp_create_workflow`, `sp_send_messages`,
  `sp_append_logs`, `sp_register_worker`, `sp_create_api_key`, `sp_create_schedule`, `sp_complete_schedule_round`,
  `sp_start_scheduled`) takes the `workflow.hubs` row `FOR KEY SHARE` before any instance row, and `sp_delete_hub` takes
  it `FOR UPDATE`, so that a deletion waits for the writers in flight. The writers take it through `sp_lock_hub`, which
  takes the writer lock shared first and raises `DT003` when the row was there and is gone after the wait.
- **A publication takes the hub row `FOR NO KEY UPDATE`.** `sp_publish_connector` counts what the hub holds, so
  publishers of one hub have to take turns; the lock mode still lets the writers above pass with their `FOR KEY SHARE`,
  and `sp_delete_hub` waits for it. It registers a hub that has no row, so that there is one to lock, raises `DT003` as
  `sp_lock_hub` does, and locks no instance row and no advisory lock, so a hub under continuous publication can delay its
  deletion. `sp_set_connector_status` holds one connector row only.
- **A schedule row sits between the two.** `sp_complete_schedule_round` and `sp_start_scheduled` take the hub row, then
  their schedule row (a scheduled start `FOR SHARE`, so that starts pass each other), then every instance row of their
  starts and terminations in one pass. No routine takes a schedule row while it holds an
  instance row, except `sp_delete_hub`, whose hub lock keeps the rounds out.
- **The hub's revision floor comes after schedule rows.** The delete trigger of `workflow.schedules` writes
  `workflow.schedule_revision_floors` once the schedule rows are locked, and nothing takes a schedule row while it holds
  the floor. The insert trigger only reads it, after its own row is in, which it could not be while a delete of the same
  id was uncommitted.
- **The rows of limits and fairness follow the instance rows**: `workflow.fairness_keys` by ascending key, then
  `workflow.limit_keys` by ascending name and key, then `workflow.step_messages`, then `workflow.fair_clocks` last.
  `sp_lock_admission_keys` takes the key rows in one pass and inserts an absent one at its place. A routine that queues
  or releases steps takes every key it knows of that way before it admits or deletes a step row. A release reads the
  keys of the step rows it will delete under the instance locks, which is safe because a step's keys never change.
- **A step gets its place in the weighted order under a key.** `sp_tag_steps` runs while its caller holds the
  `workflow.fairness_keys` row of every step it tags, or the step lock exclusive, so two calls cannot put steps of one
  key in the same place. `sp_admit_waiting_steps`, and `sp_admit_steps` for the waiting steps that came due, take those
  rows `FOR UPDATE SKIP LOCKED` and leave the rest to a later call. A step that is not due has no place, the largest
  tag, and no step is tagged behind it.
- **Admission does not wait for what it finds.** Step rows, and the key rows that a claim or an admission finds on the
  way, are taken `FOR UPDATE SKIP LOCKED`. A routine that moves a `fair_clocks` row takes it after every other row and
  skips one another transaction holds. In a hub with weighted order a claim first moves up to 20 due steps into the
  ready set, also `SKIP LOCKED`, and only while it holds the step lock.

### Hub advisory locks

A row lock cannot keep traffic off a change: a new `FOR KEY SHARE` passes a waiting `FOR UPDATE`, so on a busy hub a
change of a limit could wait for as long as the traffic lasts. PostgreSQL holds a new shared advisory request back while
an exclusive one waits, so two transaction-level advisory locks for each hub come before its row. Both are held to the
end of the transaction, and no routine takes either while it holds a row lock, unless it holds that advisory lock
already.

| Lock | First key | Shared | Exclusive |
|---|---|---|---|
| Step lock | `2003200115` | `sp_lock_step_hub`: a checkpoint that queues steps, a completion of a step that has a limit, or of any step in a hub with a cap or weighted order, a replacing create, `sp_admit_waiting_steps`. `sp_lock_release_hubs`: entity cleanup and purges, for every such hub before any row. `fn_claim_step` only tries it, before a rate refill and before it moves due steps into the ready set | `sp_lock_limit_hub`, for every change of a limit, a fairness key or the fairness settings, and `sp_delete_hub` |
| Writer lock | `2003200119` | every caller of `sp_lock_hub` | `sp_delete_hub` |

The second key is `(hashtextextended(hub, 0) % 2147483647)::INTEGER`. Two hubs with the same value only wait for each
other more than they need to, and the two-key form does not meet the one-key locks of other scripts.

- A change takes the step lock and then the hub row `FOR NO KEY UPDATE`, so a send, a log append, a heartbeat and a
  schedule call never wait for it.
- A claim never waits: when it cannot take the step lock it leaves the rate refill and the due steps to a later claim.
- A change that waits holds back the new step calls of its hub until the calls in flight end. A long purge or cleanup
  therefore stalls the step traffic of the hub while a change waits for it, up to the command timeout of the change.

Routines that hold one row only, and claims that never wait (`FOR UPDATE SKIP LOCKED`), are outside the rule. A new
routine takes a hub advisory lock only when it belongs in the table above, and does not use another advisory lock or a
table lock to avoid thinking about the order: they serialize calls that have nothing in common.

The `nettiller` lease routines do take an advisory lock, on their one device key: a claim counts rows that may not exist
yet, so there is no row to lock. Only calls on the same key wait for each other. The configuration archive's
`fn_add_config_version` and `fn_purge_config_versions` do the same on their device key, with another hash seed, so that
an add and a lease claim of one device do not wait for each other.

The rule governs the engine's per-call write routines (checkpoint, send, step completion, create, decision, log
append, schedule round and scheduled start), the routines that change limits and fairness, `sp_delete_hub`, which takes
the hub locks and the hub row and then passes over the
hub's instance rows in this order, and `sp_purge_instances` when it is given instance ids, which takes them with one
`ORDER BY instance_id ... FOR UPDATE OF` statement. The maintenance routines never wait for an instance row, so no order
protects them from each other or from anybody: `sp_apply_entity_cleanup`, `sp_purge_instances` over a time range,
`sp_purge_partition_instances` and `sp_delete_headless_instances` all take their candidates `FOR UPDATE SKIP LOCKED` and
leave a row in use for a later call. It does not govern `sp_ensure_partitions`, whose `CREATE TABLE ... PARTITION OF`
takes table locks on `executions` and then on `history` while a checkpoint writes `history` and then `executions`. That
is a known limit: partition creation does its work only when a month is missing, it is one atomic call, and a deadlock
aborts it and loses nothing, so its caller repeats it. A new routine that runs often, or that holds rows while it waits
for others, follows the rule; it does not claim the exception.

```sql
FOR v_instance_id IN SELECT DISTINCT u.instance_id FROM unnest(p_instance_ids) AS u(instance_id) ORDER BY u.instance_id LOOP
	PERFORM 1 FROM workflow.instances AS i WHERE i.hub = p_hub AND i.instance_id = v_instance_id FOR NO KEY UPDATE;
	-- Found: keep it. Absent and created by this call: insert it here. Otherwise: leave it.
END LOOP;
```

## Partitioned Tables

The rules are the skill's partitioning reference. These tables are partitioned by `RANGE`, one partition per month:

| Table | Partition key | Primary key | Partitions are pre-created by |
|-------|---------------|-------------|-------------------------------|
| `workflow.executions` | `execution_created_at` | `pk_executions`, partition key last | `workflow.sp_ensure_partitions` |
| `workflow.history` | `execution_created_at` | `pk_history`, partition key last | `workflow.sp_ensure_partitions` |
| `logging.logs` | `timestamp` | `id`, `timestamp` | `logging.sp_ensure_partitions(p_months_back, p_months_ahead)` |

- The partition key comes last in the key, so that each partition's index leads with the columns a lookup filters on.
- No `DEFAULT` partition: it blocks `DETACH PARTITION ... CONCURRENTLY`.
- Bounds are explicit UTC literals with a `+00` offset: a bound without one resolves in the session time zone.
- Retention is `DETACH PARTITION ... CONCURRENTLY` and then `DROP TABLE`, issued by client code as top-level
  statements: PostgreSQL does not allow the detach inside a transaction block or a routine. A routine may list the
  partitions that can be dropped.
- `logging` retention has two logins. The application's needs `EXECUTE` on the hold and list functions
  (`fn_place_legal_hold`, `fn_release_legal_hold`, `fn_list_legal_holds`, `fn_list_partitions`,
  `fn_list_partition_history`) and nothing on the tables. The retention service's is a member of `goldbull_owner`, which
  detach, attach and drop require; no other code uses it.
- `logging` retention uses session advisory locks of key `1819240307`: `2` is held around the hold check, detach, drop
  and history of one month, and `fn_place_legal_hold` takes it for its transaction, so that no hold lands while a month
  is removed; `3` lets one retention run at a time. `sp_ensure_partitions` uses `1`.
- Key `1819240307`, `4` lets one writer at a time extend the chain of `logging.checkpoints`. The signed form of a
  checkpoint and of a row is versioned; a change of either needs a new format version.
- A legal hold is released, never deleted: a trigger rejects every other change of `logging.legal_holds`.
- A script asserts the PostgreSQL 16 minimum in its dependency block.

## Script Execution Order

Moved to [the script execution order](../guide/database-setup.md#script-execution-order).

## Adding a Script

A schema lives in `database/postgresql/<schema>/`, one folder per schema, as numbered scripts. A script is frozen from
the commit that adds it, released or not: a mistake in it is fixed by a new numbered script. What an
operator sees of the version history, its functions and its errors is in [database setup](../guide/database-setup.md#schema-versions).

`database/postgresql/frozen-scripts.json` enforces the rule. It lists every script with its hash: the SHA-256, in
upper-case hex, of the script text without a byte-order mark and with LF line ends, so that a checkout with other line ends
gives the same value. **Before every commit that adds a script**, run `pwsh scripts/pwsh/Update-FrozenScripts.ps1` and
commit the manifest with the script. `FrozenScriptRuleTests` fails for:

- a listed script that was changed or removed;
- a script that the manifest does not list;
- two scripts of a schema with the same number, or a schema whose numbers have a gap.

The full-install scripts in `<schema>/full/` are frozen and listed the same way. Their numbers must differ from each
other but need not be consecutive.

Editing a script and its entry together passes these. A pull request therefore fails in CI when an entry of the base
branch's manifest changed or vanished (`Update-FrozenScripts.ps1 -Check -BaselinePath <manifest>`).

A change is a new file `nnnnn-<slug>.pgsql` with the next number, without a gap, and the usual header, which names the
`core` version it needs. The `Version` line of the header names the major version (`3.x`), because `main` does not know the
release that will ship the script; the baselines say 3.0.0. [`next-script.pgsql`](../../test/workflow/Store/PostgreSQL/SchemaVersions/next-script.pgsql),
a throwaway script of the version tests, shows the shape. In this order:

1. **Dependency guard**, `SV002`: `core.get_version()` and `core.schema_versions` exist, then `core.get_version()` is at
   least the version needed. Test existence in an `IF` of its own, before the expression that reads the object.
2. **Order guard**, `SV001`, before the first change: `<schema>.get_version()` exists and returns the previous number or
   the script's own.
3. **The change**, re-runnable, without transaction control (`BEGIN`, `COMMIT`, `ROLLBACK`) and without statements that
   cannot run in a transaction block, such as `CREATE INDEX CONCURRENTLY` or `VACUUM`. A script also leaves no session
   state (`SET`, `SET ROLE`) and no temporary object behind: a replay runs many scripts on one session, and the tool
   resets it only between transactions. A script that creates routines repeats the ownership and
   `REVOKE` block: the baseline's block does not run again. A script that adds a parameter to a routine, even one with
   a default, creates a second routine and leaves the old one: `CREATE OR REPLACE` replaces only a routine of the same
   signature. Create the routine under its new signature, copy the `EXECUTE` grants of the old signature to it (the grant
   option included) and then drop the old signature, so that a caller of the old arguments still binds to the new routine
   and loses no grant. Keep the copy re-runnable: when the old signature is gone, there is nothing to copy and the new
   routine keeps its grants. Do not save the grants in a temporary table, which would outlive the script on a replay's
   session; read them from `pg_proc.proacl` as you go. The order guard accepts the script's own number as well as the
   previous one, so that the script can run again.
4. **History row**, the last statement, so that a run that fails partway records nothing:

   ```sql
   INSERT INTO core.schema_versions (schema_name, version, script)
   VALUES ('<schema>', 2, '00002-<slug>.pgsql')
   ON CONFLICT DO NOTHING;
   ```

`<schema>.get_version()` reads the history, so a new script does not redefine it. List the new file in
`package-content.json`, under each package that carries the schema; the store projects pick it up by `*.pgsql`.

Also give the script an entry in [`schemas.json`](../../database/postgresql/schemas.json), from which the `goldbull-db`
tool orders the scripts. The tool refuses a script without an entry and an entry without a script. The key is
`<schema>/<nnnnn>`, or `<schema>/full/<nnnnn>` for a [full-install script](#full-install-scripts):

```json
"logging/00002": { "requires": ["core/00002"] }
```

- `requires` lists the scripts that must have run first. The previous script of the same schema is implied. The
  entries of other schemas have to match the `SV002` guard: a guard `core.get_version() < 2` means `core/00002`, and
  `ScriptCatalogTests` compares the two.
- `breaks` lists the repair scripts, one at most for each other schema that this script breaks. Each repair script
  has to list this script in its `requires`. The tool runs both in one transaction:

  ```json
  "core/00002": { "breaks": ["logging/00002"] },
  "logging/00002": { "requires": ["core/00002"] }
  ```

Because a break and its repair run in one transaction, the repair cannot use an enum value that the break added, or
alter a table that has pending deferred trigger events. A committed script is frozen, so deploy such a pair against a
real database before you commit it.

### Full-install scripts

A break closes the normal route for a database that does not have the broken schema yet. The author of a breaking script
therefore also writes `database/postgresql/<schema>/full/<nnnnn>-<slug>.pgsql`, which creates the schema as it is at
version `nnnnn`, repair included. Without one, the user has only `--replay`
([what the user sees](../guide/database-setup.md#adding-a-schema-after-a-break)).

Write it like any script, with these differences:

- The order guard raises `SV001` when the schema already exists at a version other than `nnnnn`.
- It records one history row, with version `nnnnn` and its own file name, and creates the schema's `get_version()` with
  the ownership and `REVOKE` block.
- Each `requires` entry needs its `SV002` guard, as above.
- It leaves the schema as the history route does: the same column order, comments and grants, the same seed rows and the
  same partition calls. CI compares no table data, so check the rows yourself.

Its entry has only `requires`. For the `logging` pair above it would be:

```json
"logging/full/00002": { "requires": ["core/00002"] }
```

The catalog refuses the folder unless:

- the file is listed, and the entry has a file;
- the schema has numbered scripts, `nnnnn` is from 2 to the last of them, and no other full-install script of the schema
  has that number;
- the entry has no `breaks`, and `requires` names no script of its own schema;
- it requires, directly or through other scripts, every script that breaks its schema and whose repair is numbered
  `nnnnn` or lower;
- it requires, directly or through other scripts, everything that the numbered scripts it replaces (up to `nnnnn`)
  require from other schemas;
- it can run first: nothing that may have to run before it needs a script of its own schema, or breaks its schema above
  `nnnnn`. This check is conservative: it assumes every full-install script could stand in, so it can refuse a folder
  that no real database would have trouble with;
- no `requires` or `breaks` of any entry names a full-install script. Name the numbered script of that version.

Do not list it in `package-content.json`: the four PostgreSQL store packages pack only the numbered scripts, so someone
who runs a package's scripts with `psql` does not get it. The tool carries it.

### What CI checks for a break

`BreakRouteCheckTests` in `Apps.Cli.Database.Tests` takes every declared `breaks`, brings a database just past it without
the broken schema, adds the schema (by the full-install script when there is a usable one, otherwise by replay) and
compares the result with that of the ordered route. A break whose own requirements install the broken schema has nothing
to add late, so it is skipped.

The comparison reads each schema's `get_version()` and, from the catalogs:

- schemas, tables, views, indexes and partitions, with their options, row security, replica identity and definitions;
- columns in their order, with type, nullability, default, identity, generation, collation, storage, compression and
  statistics target;
- constraints, sequences and their owning columns, types, domains, collations and inheritance;
- routines with their bodies, triggers, rules, policies and extended statistics;
- owners, grants, default privileges, comments and extensions.

It does not read table data (seed rows included), operators and operator classes, casts, conversions, text search
objects, foreign data wrappers and servers, event triggers, publications, roles and their memberships, or settings of the
database and its roles. It does not test the order guard of a full-install script, and it does not run the store tests.
Run the store tests of the broken schema against both routes by hand.

No built-in script declares a break today.

## Security

- A script grants `EXECUTE` to no new role; the deployer grants it to the application role
  (see [the routine privileges](../guide/database-setup.md#routine-privileges)). The one thing a script copies is the
  existing grants of a routine it replaces under a new signature, as the scripts after the baseline do.
- The matcher functions of script 00003 (`fn_name_pattern_to_like`, `fn_name_allowed`, `fn_execution_allowed`,
  `fn_api_key_names_valid`) are pure invoker helpers with no `search_path` of their own, so the planner can inline them.
  Every other routine of the script is `SECURITY DEFINER`, owned by `goldbull_owner`, with `EXECUTE` revoked from
  `PUBLIC`. Script 00009 replaces `fn_name_allowed`, which stays such a helper.
- `workflow.sp_revoke_api_key` is kept from the application role: it belongs to the
  [key admin role](../guide/database-setup.md#workflow-api-key-admin-role).
- A routine that receives a secret as a parameter exposes it to statement and parameter logging, so none receives an
  API key: `workflow.sp_create_api_key`, `workflow.fn_validate_api_key` and `workflow.fn_validate_api_key_grant` take an HMAC of the key computed in the
  application, never the key, and the pepper is not in the database
  ([why](workflow/rest-api-and-clients.md#how-issued-api-keys-are-verified)).

## Extensions Used

Moved to [the extensions used](../guide/database-setup.md#extensions-used).

---

*For application-layer repository patterns that use these tables, see [the infrastructure implementation patterns](code-standards.md#infrastructure-implementation-patterns)*
