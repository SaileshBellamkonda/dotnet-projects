# Database setup

The schema scripts are under `database/postgresql/` in the repository, and each PostgreSQL store package carries the ones
it needs in a `database/postgresql/` folder of its own ([Scripts in the packages](#scripts-in-the-packages)). They need PostgreSQL 16 or later; the reasons and the rules for the
partitioned tables are under Partitioned Tables (`docs/dev/sql.md`).

There are two ways to run them: the [`goldbull-db` tool](#deploying-with-goldbull-db), or
[`psql`](#script-execution-order).

## Deploying with goldbull-db

`goldbull-db` reads the version of each schema, works out which scripts are missing and runs them in order. Install it as
a .NET tool:

```bash
dotnet tool install --global GoldBull.Apps.Cli.Database
```

The scripts are built into the tool, so use the version that matches the packages you run.

Set the connection string, an Npgsql one, in `GOLDBULL_DB_CONNECTION`:

```bash
export GOLDBULL_DB_CONNECTION='Host=localhost;Database=goldbull;Username=deployer;Password=...'

goldbull-db status
goldbull-db plan
goldbull-db apply
```

For a server on another machine, add `SSL Mode=VerifyFull`, because the Npgsql default (`Prefer`) can fall back to plain
text and does not check the server certificate:

```bash
export GOLDBULL_DB_CONNECTION='Host=db.example.com;Database=goldbull;Username=deployer;Password=...;SSL Mode=VerifyFull'
```

`Root Certificate=<file>` names the CA certificate when the system does not already trust it.

The tool sets `Command Timeout` to 0 itself, so a script or commit runs as long as it takes and Ctrl+C ends it. The
`statement_timeout` and `lock_timeout` set for the role on the server still apply to the scripts. The connect timeout is
`Timeout` in the connection string, 15 seconds by default.

A transaction-mode connection pooler is not supported, because the lock that `apply` takes needs one session from start
to end.

| Command | What it does |
|---|---|
| `status` | Shows the installed and available version of each schema |
| `plan` | Lists the scripts that `apply` would run, and changes nothing |
| `apply` | Runs the pending scripts and stops at the first failure |

| Option | What it does |
|---|---|
| `--schema <name>` | Works on this schema and the schemas it depends on. Repeat it for more. Default: all |
| `--path <folder>` | Reads `schemas.json` and the scripts from a folder instead of the built-in ones |
| `--connection <string>` | The connection string. It wins over `GOLDBULL_DB_CONNECTION` |
| `--replay` | For `plan` and `apply`: [runs old scripts](#adding-a-schema-after-a-break) that a break keeps from running in order |
| `-h`, `--help` | Prints the help |

Prefer the variable to `--connection`: the arguments of a program, password included, show on the process list to other
users of the machine.

A `--path` folder has the shape of `database/postgresql/` in the repository: `schemas.json` beside one folder for each
schema, with any full-install scripts in `<schema>/full/`. It may hold at most 1000 scripts, and `schemas.json` must list at least one and be no larger than 1 MiB. The script folders in the store packages have no `schemas.json`, so `--path` cannot read them.

| Exit code | Meaning |
|---|---|
| 0 | Done. For `apply`, every pending script ran or none was pending |
| 1 | A script or the database failed, the connection was lost, or the run was refused |
| 2 | Usage error: the command line, the connection string, the schema name or the script folder |
| 130 | Cancelled |

### The role and the grants

Connect as a role that is not a superuser, was already granted `goldbull_owner` and may create schemas in the database
and extensions ([how to prepare it](#script-execution-order)). A superuser works too, but members of `goldbull_owner` own
objects that the scripts use, so they can influence what a superuser run executes. The tool creates no role and grants
nothing to your application. After
`apply`, issue the grants of [Routine privileges](#routine-privileges), and issue them again after every later run that
adds routines.

### Status and plan

On an empty database `status` prints:

```text
schema       installed  available
core                 0          1
connections          0          1
dashboards           0          1
logging              0          5
nettiller            0          2
opsrotaplus          0          4
workflow             0         13
```

and `plan` prints:

```text
core/00001-baseline.pgsql
connections/00001-baseline.pgsql
dashboards/00001-baseline.pgsql
logging/00001-baseline.pgsql
logging/00002-search.pgsql
logging/00003-query-audit-truncate.pgsql
logging/00004-retention.pgsql
logging/00005-checkpoints.pgsql
nettiller/00001-baseline.pgsql
nettiller/00002-config-archive.pgsql
opsrotaplus/00001-baseline.pgsql
opsrotaplus/00002-alerts.pgsql
opsrotaplus/00003-acknowledge.pgsql
opsrotaplus/00004-console.pgsql
workflow/00001-baseline.pgsql
workflow/00002-signals-after-commit.pgsql
workflow/00003-workflow-name-filters.pgsql
workflow/00004-step-catalog.pgsql
workflow/00005-schedules.pgsql
workflow/00006-schedule-revision-fences.pgsql
workflow/00007-schedule-revision-floors.pgsql
workflow/00008-entity-cleanup-every-run.pgsql
workflow/00009-event-relay-name.pgsql
workflow/00010-connector-definitions.pgsql
workflow/00011-step-limits.pgsql
workflow/00012-step-fairness.pgsql
workflow/00013-step-queue-direct.pgsql
```

When nothing is pending, `plan` and `apply` print `No pending scripts.` Otherwise `apply` prints an `applied <script>`
line for each script and the number applied.

### Transactions

`apply` runs each script in its own transaction, like `psql --single-transaction`. A script that fails is rolled back,
the ones before it stay applied, and the run stops:

```text
error: <script> failed and was rolled back: <SQLSTATE>: <message>
```

A script can break another schema: that schema does not work again until a repair script of its own has run. Such a
script and its repair, with anything the repair still needs, share one transaction, so neither is committed without the
other. `plan` puts `+ ` before each script that runs in the transaction of the line above, and `(forced repair)` after a
repair of a schema that you did not select with `--schema`. A repair runs when its schema is installed or in the plan,
selected or not. In this made-up plan of
`goldbull-db plan --schema core`, `core/00002` breaks `logging`:

```text
core/00002-example.pgsql
+ logging/00002-repair.pgsql (forced repair)
```

None of the built-in scripts breaks another schema today.

A script that contains its own `COMMIT` or `ROLLBACK` ends the transaction that the tool opened. The tool stops after it
and reports that what the script did may already be committed. Check the database before the next run.

Only one `apply` works on a database at a time. A second one writes this to standard error and waits:

```text
notice: waiting for another deployment of this database to finish
```

The lock belongs to the tool, so it does not stop a `psql` run that you start by hand.

### Cancelled and interrupted runs

If you cancel a run or the connection is lost, the scripts that already committed stay applied, and `apply` lists them.
The exit code is 130 for a cancelled run and 1 for a lost connection. Before the first transaction, for example while
waiting for another run, a cancelled run prints only `error: cancelled`. Later the error names the script and says one of
two things:

```text
error: <script>: the run stopped (<reason>) before its transaction began, so none of it ran.
error: <script>: the run stopped (<reason>). The outcome of its transaction is unknown; check with status. Scripts of its transaction: <scripts>
```

A server error after which the tool cannot ask what happened ends with the same "outcome is unknown" text. Run
`goldbull-db status` to see which version each schema reached.

### Version functions

The tool reads versions from `<schema>.get_version()`. A missing function means version 0. It calls the function only if
it is a plain function returning one `integer`, and its owner is one of these:

- a superuser
- the connected user
- `goldbull_owner`, and then the function must also be `SECURITY DEFINER`

Otherwise the tool does not call it, runs no script and exits with code 1:

```text
error: the function <schema>.get_version() is not trusted and was not called: <reason>. No script was run.
```

This matters for your own scripts under `--path`: create each `get_version()` as the built-in scripts do.

A schema can be newer than the tool, when a later version of the tool deployed it. `status`, `plan` and `apply` then
write a notice to standard error:

```text
notice: the schema '<schema>' is at version <installed>, above the last script <last> that this tool has; a newer version of the tool has deployed it.
```

### Adding a schema after a break

Once the database has a script that breaks a schema, a schema that was never installed cannot run its old scripts in
order any more: they had to run before the breaking one. There are two ways to add it: a full-install script, or
`--replay`. An installed schema that is more than one script short of the repair cannot be brought up in order either,
and has only `--replay`, because a full-install script is only for a schema that is missing.

A full-install script, `<schema>/full/<nnnnn>-<slug>.pgsql`, creates the schema at version `nnnnn` in one step. `plan` and
`apply` use it without an option when the schema is not installed and `nnnnn` is at or above the number of every repair
that the database is past. It takes the place of the numbered scripts up to `nnnnn`, and the later ones run after it. If
it breaks an installed schema, as the scripts it replaces would, the repair runs in its transaction. A database that is
not past a break never uses it.

Without such a script and without `--replay`, a run with no `--schema` leaves the schema out and writes a notice to
standard error:

```text
notice: the schema '<schema>' is left out: the database already has <script>, which breaks it, so the schema cannot be added. --replay tries to run its old scripts now.
```

If you select the schema, or a planned script requires it, `plan` and `apply` stop with exit code 1 and change nothing:

```text
error: <script> had to run before <breaking script>, which the database already has: <breaking script> breaks the schema '<schema>', which <repair script> repairs. The schema '<schema>' cannot be added to or brought up on this database in order. A full-install script covers that, and --replay tries to run its old scripts now.
```

For an installed schema the message ends with `--replay tries to run its old scripts now.`

`goldbull-db plan --replay` shows what a replay would run and marks each old script and repair with `(replay)`:

```text
logging/00001-example.pgsql (replay)
+ logging/00002-repair.pgsql (replay)
```

`goldbull-db apply --replay` runs these scripts, and whatever they still need, in one transaction. Replays run before
everything else, so when PostgreSQL rejects one, nothing from it or from the pending scripts is changed. The one
exception: with two independent replays, the first stays committed when the second is rejected. When a replayed script
fails on the old scripts themselves, the error ends with this sentence, without `and needs a full-install script` for a
schema that is installed:

```text
The replay was rejected: the schema '<schema>' cannot be replayed on this database and needs a full-install script
```

The sentence is left out when the failure says nothing about whether the old scripts still fit: a missing privilege
(`42501`), a read-only server (`25006`), a script's own guard (`SV001`, `SV002`), a lock that could not be taken
(`55P03`), and the SQLSTATE classes `08` (connection), `40` (rollback, such as a deadlock), `53` (resources), `57`
(operator intervention) and `58` (system error).

A long replay holds every lock until it commits. If it fails with `53200` (out of shared memory), raise
`max_locks_per_transaction` on the server and run it again.

> [!WARNING]
> An accepted replay is not proof that the schema works. PostgreSQL checks a SQL-language function body when the
> function is created, but not a PL/pgSQL one until it runs, so a function written before the change can fail when it is
> called. A conditional statement, such as `CREATE TABLE IF NOT EXISTS`, can also skip its work without an error
> because the later change already made an object of that name. Test the schema before you rely on it. `apply` reminds
> you in a notice after each replay.

A usable full-install script wins over `--replay`. `--replay` belongs to `plan` and `apply`; with `status` it is a usage
error. None of the built-in scripts breaks another schema, so there is no full-install script today.

## Script Execution Order

Each schema has a folder of numbered scripts. Run every script of a folder in number order, and `core/` first. The other
folders need only `core/`, so they can run in any order. This is the order that `goldbull-db plan` prints:

```
1. core/        → No dependencies (extensions, audit function, USERS, GROUPS, APPLICATIONS)
2. connections/ → Requires: core/
3. dashboards/  → Requires: core/
4. logging/     → Requires: core/
5. nettiller/   → Requires: core/
6. opsrotaplus/ → Requires: core/
7. workflow/    → Requires: core/
```

A script is named `nnnnn-<slug>.pgsql`: `00001-baseline.pgsql` creates the schema, and a later change is the next number.
Each script checks its dependencies and the version of its schema before it changes anything
([Schema versions](#schema-versions)).

Run the scripts as a role that was already granted `goldbull_owner` and may create schemas in the database and
extensions, or as a superuser. Prefer the first: members of `goldbull_owner` own objects that the scripts use, so they can
influence what a superuser run executes. The core scripts create `goldbull_owner` (`NOLOGIN`) when it is missing, but `CREATEROLE` alone
is not enough on PostgreSQL 16, because the creator of a role is not a member of it. For a runner that is not a
superuser, an administrator therefore creates and grants the role first:

```sql
CREATE ROLE goldbull_owner NOLOGIN;
GRANT goldbull_owner TO deployer;
```

Run every script with `psql`, in that order, with `-v ON_ERROR_STOP=1 --single-transaction`: it then applies whole or
not at all, and a failed run records no version. The scripts contain no `BEGIN` or `COMMIT` of their own.

The folder order above holds while no script breaks another schema. When a later script does, run the scripts one at a
time in the order that [`goldbull-db plan`](#deploying-with-goldbull-db) prints for your database. Run a line and the
`+` lines below it in one `psql` command, with one `-f` for each script and `--single-transaction`, so that a break and
its repair commit together.

A schema that you add [after a break](#adding-a-schema-after-a-break) goes the same way:

- With a full-install script for it, run that script instead of the numbered scripts up to its number, then the later
  ones. Choose one whose number is at or above that of every repair your database is past. `goldbull-db plan` picks it
  and shows the repairs of other schemas that have to run with it.
- Without one, `goldbull-db plan --replay` prints the order. Run each line without `+` together with the `+` lines below
  it in one `psql` command with `--single-transaction`, so that a rejected replay changes nothing. The same warning
  applies: a function can fail when it is called.

```bash
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/core/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/connections/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/dashboards/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00002-search.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00003-query-audit-truncate.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00004-retention.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/logging/00005-checkpoints.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/nettiller/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/nettiller/00002-config-archive.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/opsrotaplus/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/opsrotaplus/00002-alerts.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/opsrotaplus/00003-acknowledge.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/opsrotaplus/00004-console.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00002-signals-after-commit.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00003-workflow-name-filters.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00004-step-catalog.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00005-schedules.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00006-schedule-revision-fences.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00007-schedule-revision-floors.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00008-entity-cleanup-every-run.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00009-event-relay-name.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00010-connector-definitions.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00011-step-limits.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00012-step-fairness.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00013-step-queue-direct.pgsql
```

The official `postgres` image runs only `*.sql`, `*.sql.gz` and `*.sh` files from `/docker-entrypoint-initdb.d`, so a
mounted `.pgsql` file needs a small `.sh` wrapper that runs the `psql` commands above on each file in order, adding
`--username "$POSTGRES_USER" --dbname "$POSTGRES_DB"`.

## Schema versions

`core.schema_versions` is the history of the scripts that ran: one row for each schema and script number, with the file
name, the time and the actor. A script adds its row as its last statement, and running it again adds none. The actor is
the one of [Audit actor](#audit-actor), so a plain `psql` run records `psql`; set `PGAPPNAME` to record who ran it.

Each schema has a function that returns the highest script number recorded for it:

```sql
SELECT core.get_version();
SELECT connections.get_version();
SELECT dashboards.get_version();
SELECT logging.get_version();
SELECT opsrotaplus.get_version();
SELECT workflow.get_version();
SELECT nettiller.get_version();
```

A script runs only on a schema at the previous number or at its own. It checks this before its first change and stops
with one of these SQLSTATEs:

| SQLSTATE | Meaning |
|---|---|
| `SV001` | Wrong order: the schema is newer than the script, or a script before it has not run |
| `SV002` | A schema that the script depends on is missing or too old |

## Upgrading

A published script never changes. A change comes as a new numbered script, so the steps below (read the version, run the
files numbered above it) are the whole upgrade.

With `goldbull-db`, install the new version of the tool, run [`apply`](#deploying-with-goldbull-db) and
[grant again](#routine-privileges). By hand, take the scripts of the new package version and, for `core` first and then each schema that you use:

1. Read `<schema>.get_version()`. A schema or function that does not exist means 0.
2. Run every file of the folder numbered above that value, in ascending order, with the `psql` options above. If a
   script breaks another schema, follow the order under [Script Execution Order](#script-execution-order) instead.
3. [Grant again](#routine-privileges): a new routine is not covered by an earlier grant.

To apply a schema again, run the files numbered at or above its version: only the newest script that already ran can run
a second time.

### Workflow script 00002: signals after commit

`workflow/00002-signals-after-commit.pgsql` takes the workflow schema to version 2. Run it before you deploy the
packages that need it: a store that needs it refuses to start on version 1 ([Startup check](#startup-check)).

The script recreates the seven routines that signal: `fn_claim_step`, `sp_create_workflow`, `sp_checkpoint_workflow`,
`sp_complete_step`, `sp_abandon_step`, `sp_send_messages` and `sp_resolve_approval`. Each gets one more trailing
parameter, so the script creates it under the new signature, copies the `EXECUTE` grants of the old signature to it (with
`WITH GRANT OPTION` where the old one had it) and drops the old signature. Callers that pass the old arguments still
work. The script copies only what it finds on the old signatures: a routine that a later script adds is not covered, so
[grant again](#routine-privileges) for it as after any script.

A store of this version sends its notifications after the commit. The routines no longer call `pg_notify` for it:
a write passes the new parameter, the routine sends nothing and returns what the store needs, and the store sends the
notifications once the write has committed, from a sender that has one send in flight, combines equal signals and holds
at most 1024 different signals that wait. Before this version the routines signalled inside their transaction.

A store of an older version, running against the upgraded schema, keeps working. It calls the routines without the new
parameter, so they signal inside the transaction as before, and its commits still queue those signals.

A signal can be lost when the process ends between the commit and the send (stopping or disposing the store sends what
waits, within a bounded time), when a send fails, or when more than 1024 different signals wait. The change feed then
tells its watchers to read again, and a watcher that must not miss anything also reads on a timer. A lost signal that
wakes a waiting worker costs only latency, because a waiting worker polls as well. See
[the change feed](workflow/store-and-observability.md#5-the-iworkflowstore-spi) for what a watcher can rely on.

### Workflow script 00003: workflow name filters

`workflow/00003-workflow-name-filters.pgsql` takes the workflow schema to version 3 and requires version 2, so it runs
after script 00002. Apply the scripts numbered above the version your database reports, in order, with `psql` or with
[`goldbull-db`](#deploying-with-goldbull-db); the script needs only `core` at version 1. Run it before you deploy the
packages that need it: a store of this version refuses to start on version 2 or older ([Startup check](#startup-check)).

The script lets the stores filter by workflow name and lets an API key hold name patterns:

- The list, count, trend, approval, entity, entity cleanup and purge routines get a trailing array of name patterns,
  which by default allows every name. `sp_create_api_key` and `fn_list_api_keys` get a name-pattern parameter and a new
  last result column, and the `api_keys` table gets a `workflow_names` column.
- It adds `fn_validate_api_key_grant`, which returns the key's scopes and its name patterns. `fn_validate_api_key` keeps
  its signature but now matches only keys that are not limited to names.
- It adds four helper functions that match names (`fn_name_pattern_to_like`, `fn_name_allowed`, `fn_execution_allowed`
  and `fn_api_key_names_valid`). They are plain functions, not `SECURITY DEFINER`.

Each recreated routine is created under its new signature, takes the `EXECUTE` grants of the old one (with grant option
where it had it) and the old signature is dropped, so a caller that passes the old arguments still binds. The routines
that the script adds have no earlier grant, so [grant again](#routine-privileges) after the script. The role that
validates API keys, `app_role` in this guide, must be able to execute `fn_validate_api_key_grant`: the PostgreSQL API key
store calls it to validate a key that is limited to names.

Configure no name patterns on an API key until every API server runs the version that needs script 00003. A server of an earlier version ignores the patterns, so a restricted key would see every workflow name
there until it is upgraded.

Name matching counts a character as one code point only in a database with a `UTF8` encoding. In a `SQL_ASCII` database a
`?` matches one byte, so it can match half of a multi-byte character and allow a name that the C# matcher refuses. Use a
`UTF8` database.

### Workflow script 00004: step catalogue

`workflow/00004-step-catalog.pgsql` takes the workflow schema to version 4 and requires version 3, so it runs after
script 00003. **Apply it, and workflow scripts 00005 to 00013 below, before you start upgraded workers or any other host
that uses a PostgreSQL workflow store or API key store:** a store of this version refuses to start on version 12 or older
([Startup check](#startup-check)).

The script adds the steps of a worker to the worker registry. It recreates `sp_register_worker` and
`fn_list_workers`, and each takes the `EXECUTE` grants of the routine it replaces. Workers of an older version keep
working on the upgraded schema and register no steps.

### Workflow script 00005: schedules

`workflow/00005-schedules.pgsql` takes the workflow schema to version 5 and requires version 4, so it runs after
script 00004; it needs only `core` at version 1. **Run it, and scripts
[00006](#workflow-script-00006-schedule-revision-fences), [00007](#workflow-script-00007-schedule-revision-floors),
[00008](#workflow-script-00008-entity-cleanup-judges-every-run),
[00009](#workflow-script-00009-the-event-relay-name-is-reserved),
[00010](#workflow-script-00010-connector-definitions), [00011](#workflow-script-00011-step-limits),
[00012](#workflow-script-00012-weighted-order) and
[00013](#workflow-script-00013-queuing-under-weighted-order), before you upgrade any host that uses a PostgreSQL workflow store
or API key store, whether or not it uses [schedules](workflow/schedules.md):** a store of this version refuses to start
on version 12 or older ([Startup check](#startup-check)).

The script adds the table `workflow.schedules` and the routines that manage and start schedules, and recreates
`sp_delete_hub` so that it deletes a hub's schedules. [Grant again](#routine-privileges) after it: the new routines
have no earlier grant. A store of an older version keeps working on the upgraded schema.

### Workflow script 00006: schedule revision fences

`workflow/00006-schedule-revision-fences.pgsql` takes the workflow schema to version 6 and requires version 5, so it
runs after script 00005; it needs only `core` at version 1. It recreates `sp_delete_schedule` and `sp_start_scheduled`
with the schedule revision the caller decided on. Their `EXECUTE` grants are copied to the new signatures, and a call
with the old arguments keeps working.

### Workflow script 00007: schedule revision floors

`workflow/00007-schedule-revision-floors.pgsql` takes the workflow schema to version 7 and requires version 6, so it
runs after script 00006; it needs only `core` at version 1. It adds the table `workflow.schedule_revision_floors` and
two triggers of `workflow.schedules`, so that a schedule created under the id of a deleted one does not repeat its
revisions. The table keeps one number for each hub that has had a schedule deleted, also after the hub is deleted.

### Workflow script 00008: entity cleanup judges every run

`workflow/00008-entity-cleanup-every-run.pgsql` takes the workflow schema to version 8 and requires version 7, so it
runs after script 00007; it needs only `core` at version 1. It recreates `fn_list_entities_for_cleanup` and
`sp_apply_entity_cleanup` with the same arguments, so their grants stay. Under a name restriction, an entity is now
reported and deleted only when every run of its instance is allowed, not only the current one, because removing an
entity removes all of them. Without a restriction nothing changes.

### Workflow script 00009: the event relay name is reserved

`workflow/00009-event-relay-name.pgsql` takes the workflow schema to version 9 and requires version 8, so it runs after
script 00008; it needs only `core` at version 1. It replaces `fn_name_allowed` with the same arguments, so its grants
stay. A name restriction now never allows `Workflow/EventRelay`, the built-in workflow whose input chooses the instance
that receives an event, as it never allows `Workflow/EntityCall`. Without a restriction nothing changes.

### Workflow script 00010: connector definitions

`workflow/00010-connector-definitions.pgsql` takes the workflow schema to version 10 and requires version 9, so it runs
after script 00009; it needs only `core` at version 1. It adds the table `workflow.connector_definitions`, which keeps the
connectors published to a task hub, and the routines that publish, read and retire them. It recreates `sp_delete_hub` so
that it deletes a hub's connectors. [Grant again](#routine-privileges) after it: the new routines have no earlier grant.
A store of an older version keeps working on the upgraded schema.

### Workflow script 00011: step limits

`workflow/00011-step-limits.pgsql` takes the workflow schema to version 11 and requires version 10, so it runs after
script 00010; it needs only `core` at version 1. Run it before you deploy the packages that need it: a store of this
version refuses to start on version 11 or older ([Startup check](#startup-check)).

The script adds what step limits, running caps and priority need:

- The tables `workflow.limits`, `workflow.limit_keys`, `workflow.fairness_keys` and `workflow.fair_clocks`, and the
  routines that manage limits, fairness settings and fairness keys and admit the steps that wait.
- Columns of `hubs`, `instances`, `schedules` and `step_messages`. A queued step keeps its limit, priority and fairness
  key.
- It recreates the routines that create instances, send, checkpoint, claim, abandon and complete, read state, schedules
  and the step queue, manage schedules, and delete instances or a hub. Added parameters come last and have a default, and
  the `EXECUTE` grants of an old signature are copied to the new one, so a caller that passes the old arguments still
  binds.
- A store of this version claims the priority levels in shares; a claim without a turn, as an older store makes it,
  takes High first. The index `idx_step_messages_visible` is replaced by `idx_step_messages_priority`.
- The bound of the scopes of an API key rises to 1000 characters.

While the script builds its indexes on `step_messages`, writes to the step queue wait, so apply it at a quiet time when
the queue is large. [Grant again](#routine-privileges) after it: the new routines have no earlier grant. A store of an
older version keeps working on the upgraded schema; the steps it queues have no limit and the Normal priority.
[Step limits, priority and fairness](workflow/limits.md#upgrading) says how to use them and in which order to upgrade.

### Workflow script 00012: weighted order

`workflow/00012-step-fairness.pgsql` takes the workflow schema to version 12 and requires version 11, so it runs after
script 00011; it needs only `core` at version 1. Run it before you deploy the packages that need it: a store of this
version refuses to start on version 12 or older ([Startup check](#startup-check)).

The script makes a hub with weighted order serve its fairness keys in proportion to their weights:

- The column `fair_admission_tag` of `step_messages`, and five indexes of the steps that weighted order covers. A hub
  without weighted order puts no step in them.
- It recreates the routines that claim, queue and admit steps, that renew a step lease and that apply a change of
  limits or fairness, with the same arguments, so their grants stay. The one new routine is internal and no role is
  granted it.
- The steps already queued in a hub that has weighted order on get their place while the script runs.

While the script adds the column and builds the indexes on `step_messages`, reads and writes of the step queue wait, so
apply it at a quiet time when the queue is large. A store of an older version keeps working on the upgraded schema.

### Workflow script 00013: queuing under weighted order

`workflow/00013-step-queue-direct.pgsql` takes the workflow schema to version 13 and requires version 12, so it runs
after script 00012; it needs only `core` at version 1. Run it before you deploy the packages that need it: a store of
this version refuses to start on version 12 or older ([Startup check](#startup-check)).

The script recreates `sp_queue_steps` with the same arguments. In a hub with weighted order and no running cap, a step
that names no limit is now stored admitted at once. A checkpoint then holds the lock of its fairness keys for less time.
The order steps are claimed in does not change. It changes no table and no row.

### OpsRotaPlus script 00002: alerts and SLA targets

`opsrotaplus/00002-alerts.pgsql` takes the opsrotaplus schema to version 2 and requires version 1; it needs only `core`
at version 1. Run it before or with the package upgrade: a store of this version refuses to start on version 1
([Startup check](#startup-check)).

The script adds the tables `alerts`, `alert_events`, `notifications`, `alert_automations` and `sla_targets`, the routines
`fn_on_call_candidates`, `fn_take_on_call_turn` and `sp_assign_alert`, and the column
`escalation_matrix.target_on_call`, with which a level pages the person on call. Existing escalation entries keep their
target and are not on call. [Grant again](#routine-privileges) after it: the new tables and `sp_assign_alert` have no
earlier grant.

A store of an older version keeps working on the upgraded schema. During a rolling upgrade, such a process reads an
on-call level as having no target.

### OpsRotaPlus script 00003: acknowledge tokens

`opsrotaplus/00003-acknowledge.pgsql` takes the opsrotaplus schema to version 3 and requires version 2; it needs only
`core` at version 1. Run it before or with the package upgrade: a store of this version refuses to start on an older
version ([Startup check](#startup-check)).

The script adds the table `ack_tokens`, which keeps the hashes of acknowledge link tokens, and two indexes on `alerts`.
It changes no existing row. While it builds the indexes, writes to `alerts` wait. [Grant again](#routine-privileges)
after it: `ack_tokens` has no earlier grant, and the store now also reads `alert_events`. A store of an older version
keeps working on the upgraded schema.

### Logging script 00002: search

`logging/00002-search.pgsql` takes the logging schema to version 2 and requires version 1; it needs only `core` at
version 1. Run it before you use the log search: `AddLogManagementPostgreSqlQuery` refuses to start on version 1
([Startup check](#startup-check)). Writers of an earlier version keep working on the upgraded schema and need no new
grant.

The script adds the table `logging.query_audit` and two full-text indexes of `logging.logs`, one on the message and one
on the exception. Each indexes the first 100000 characters; words beyond them are not found by a search. A partition
created after the script gets both indexes with it.

A script cannot build an index concurrently. It therefore builds the indexes only where that is quick: on every partition
when all partitions together are smaller than 32 MB, otherwise on the empty ones. The other partitions are built by
`goldbull-db index-logs`, while entries are written. Until then a text search reads those partitions row by row and can
run into the statement timeout.

Upgrade a large table in these steps:

1. Check the free disk space. In the measurement below the two indexes took 45% of the size of the table data, and a
   build needs some room beside them.
2. Apply the script, with [`goldbull-db apply`](#deploying-with-goldbull-db) or with `psql` and the options of
   [Script Execution Order](#script-execution-order). It waits at most 5 seconds for the writes that are running and
   otherwise fails without a change, so run it again.
3. List the work, with a login that is a member of `goldbull_owner` and owns `logging.logs` through it:

   ```bash
   goldbull-db index-logs --dry-run
   ```

4. Build the indexes. Choose any time: entries are written meanwhile. The command builds one partition at a time and can
   be stopped and run again; a run that stops can leave an invalid index, which the next run drops and builds again. Two
   runs at the same time are refused.

   ```bash
   goldbull-db index-logs
   ```

5. Check the result. The command ends with exit code 0 when no index is left invalid, and this returns no row:

   ```sql
   SELECT indexrelid::regclass FROM pg_index WHERE indrelid = 'logging.logs'::regclass AND NOT indisvalid;
   ```

Without the tool, run these statements for each partition that holds rows, here `logs_2026_12`. `psql` must be in its
default autocommit mode, because `CONCURRENTLY` cannot run in a transaction. A statement that was stopped leaves an
invalid index of that name: remove it with `DROP INDEX CONCURRENTLY` before you create it again.

```sql
CREATE INDEX CONCURRENTLY logs_2026_12_message_search ON logging.logs_2026_12
    USING gin (to_tsvector('simple', left(message, 100000)));
CREATE INDEX CONCURRENTLY logs_2026_12_exception_search ON logging.logs_2026_12
    USING gin (to_tsvector('simple', left(exception, 100000))) WHERE exception IS NOT NULL;

SET lock_timeout = '2s';
ALTER INDEX logging.idx_logging_logs_message_search ATTACH PARTITION logging.logs_2026_12_message_search;
ALTER INDEX logging.idx_logging_logs_exception_search ATTACH PARTITION logging.logs_2026_12_exception_search;
```

An `ALTER INDEX` that runs into the lock timeout changed nothing; run it again.

The cost, measured once on PostgreSQL 16 with default settings on a 32-core machine, with 3 million entries in two
monthly partitions (messages of about 200 characters, an exception of about 2 KB on one entry in twenty, 1.2 GB of table
data). Your numbers depend on the text and the hardware:

| What | Measured |
|---|---|
| Script on this table | under 0.1 s, no rows read |
| Script on a table just under 32 MB, which it indexes itself | 2.3 s, during which writes wait |
| `goldbull-db index-logs` | about 90 s |
| Single entries written during the build | slowest 24 ms |
| Size of the message index / exception index | 512 MB / 5 MB |
| `COPY` of 200000 entries, without / with the two indexes | 2.9 s / 9.2 s, so about a third of the insert rate |
| Reading and matching 5000 entries without the index | 55 to 75 ms |

The last row is the work of one request of a caller whose text is matched against redacted messages, without the
redaction itself.

`logging.query_audit` has no retention and grows with use.

### Logging script 00003: query audit truncation

`logging/00003-query-audit-truncate.pgsql` takes the logging schema to version 3. It adds a trigger that rejects
`TRUNCATE` of `logging.query_audit`; the triggers of script 00002 already reject `UPDATE` and `DELETE`. The owner of the
table and a superuser can still disable or drop them. No store requires version 3.

### Logging script 00004: retention

`logging/00004-retention.pgsql` takes the logging schema to version 4. It adds the legal holds, the partition history and
their functions, and reads and changes no log entry. It removes nothing: see
[retention and legal holds](logmgmt/retention.md) for the service, its second login and the grants. The retention
registrations require version 4.

### Logging script 00005: checkpoints

`logging/00005-checkpoints.pgsql` takes the logging schema to version 5. It adds `logging.checkpoints` and
`logging.exports`, both append-only, and an index of `logging.logs` on arrival time. On a large table it leaves that
index to `goldbull-db index-logs`, like the search indexes, and nothing is sealed or exported until it is built. Only the
checkpoint and [export](logmgmt/export.md) registrations require version 5. The login of the service needs:

```sql
GRANT USAGE ON SCHEMA logging TO app_checkpoints;
GRANT SELECT ON logging.logs TO app_checkpoints;
GRANT SELECT, INSERT ON logging.checkpoints TO app_checkpoints;
```

See [signed checkpoints](logmgmt/checkpoints.md) for the service, the verifier and what they prove.

### OpsRotaPlus script 00004: overrides and calendar feeds

`opsrotaplus/00004-console.pgsql` takes the opsrotaplus schema to version 4 and requires version 3; it needs only `core`
at version 1. Run it before or with the package upgrade: a store of this version refuses to start on an older version
([Startup check](#startup-check)).

The script adds the tables `overrides` and `calendar_feeds`, and replaces `fn_on_call_candidates` with the same
arguments, so its grants stay. Who is on call changes only where an override exists. No existing row changes.

[Grant again](#routine-privileges) together with the script. The replaced function reads `overrides` with the rights of
its caller, so until the grant exists a role without it gets `permission denied` when it asks for the next person on
call, also from a process of an older version.

## Startup check

Each PostgreSQL store in this table checks the version of its schema when the host starts, before any hosted service
starts. The NetTiller lease store is not one of them: it [checks on first use](#the-nettiller-lease-store).

| Registration | Schema checked |
|---|---|
| `AddPostgreSqlWorkflowStore`, `AddPostgreSqlApiKeyStore` | `workflow` |
| `AddLogManagementPostgreSqlInfrastructure` | `logging` |
| `AddLogManagementPostgreSqlQuery` | `logging` |
| `AddLogManagementPostgreSqlRetention`, `AddLogManagementPostgreSqlRetentionService` | `logging` |
| `AddLogManagementPostgreSqlCheckpoints`, `AddLogManagementPostgreSqlExport` | `logging` |
| `AddOpsRotaPlusPostgreSQL` | `opsrotaplus` |
| `AddPostgreSqlOAuth2TokenStore` | `connections` |
| `AddPostgreSqlDashboardStore` | `dashboards` |

The check reads `<schema>.get_version()` through the data source of the registration. The start fails when the schema or
that function does not exist, which counts as version 0, or when the version is older than the store needs:

```text
The 'workflow' schema of the PostgreSQL database is at version 0; the workflow store requires version 13. Run the scripts ...
```

The rota store requires `opsrotaplus` version 4
([alerts script](#opsrotaplus-script-00002-alerts-and-sla-targets),
[acknowledge script](#opsrotaplus-script-00003-acknowledge-tokens),
[override and feed script](#opsrotaplus-script-00004-overrides-and-calendar-feeds)).

A workflow schema at version 1 to 12 is refused the same way, with that version in the message: the store needs the
[signals script](#workflow-script-00002-signals-after-commit), the
[name filter script](#workflow-script-00003-workflow-name-filters), the
[step catalogue script](#workflow-script-00004-step-catalogue), the
[schedules script](#workflow-script-00005-schedules), the
[schedule revision script](#workflow-script-00006-schedule-revision-fences), the
[revision floor script](#workflow-script-00007-schedule-revision-floors), the
[entity cleanup script](#workflow-script-00008-entity-cleanup-judges-every-run), the
[relay name script](#workflow-script-00009-the-event-relay-name-is-reserved), the
[connector script](#workflow-script-00010-connector-definitions), the
[step limits script](#workflow-script-00011-step-limits), the
[weighted order script](#workflow-script-00012-weighted-order) and the
[queuing script](#workflow-script-00013-queuing-under-weighted-order) first.

The error names the schema, the version found and the version required, and the service key of a keyed data source. It is
a `WorkflowStoreConfigurationException` for the workflow store and an `InvalidOperationException` for the others. To
fix it, run the scripts of `core/` and then of the named schema that are numbered above what each schema reports (every
script where it reports none), as under [Upgrading](#upgrading).

The OAuth2 token store is stricter: it also stops the host when its database cannot be reached
([connections](workflow/connections.md#6-oauth2-tokens-across-workers)). For the other stores, a database that cannot be
asked does not stop the start: when it is unreachable, the login fails or a
[grant](#routine-privileges) is missing, the host logs the warning `The version of the <schema> schema could not be read,
so it is not checked.` with the cause, and goes on. A database that drops packets delays the start by the connect timeout
(`Timeout` in the connection string, 15 seconds by default) for each data source checked. A `HostOptions.StartupTimeout`
that is shorter than that cancels the start instead.

Only a process with a generic host runs the check. One that builds a service provider and uses a store directly is not
checked.

### The NetTiller lease store

`UsePostgreSqlLeaseStore` checks nothing when the host starts. The first call of the store reads
`nettiller.get_version()` and throws a `DeviceLeaseStoreException` when the schema or that function does not exist, or
when the version is older than the store needs. The message names the `core` and `nettiller` scripts to run and this
page.

The lease coordinator between the client and the store does not pass that message on. A request for a device reports only
`The lease store could not be reached, so no lease was granted.`, and a request that only reads goes on under the limit of
its own process. To see the reason, or to fail the start of a host whose database is not ready, call
`EnsureSchemaAsync`:

```csharp
var store = (PostgreSqlLeaseStore)app.Services.GetRequiredService<IDeviceLeaseStore>();
await store.EnsureSchemaAsync();
```

### Schema health checks

The OpsRotaPlus and LogMgmt stores offer the same version test as an ASP.NET Core health check, to run while the host is
up. No store registration adds it.

```csharp
builder.Services.AddHealthChecks()
    .AddOpsRotaPlusHealthChecks("opsrotaplus-database")
    .AddLogMgmtHealthChecks("logging-database", serviceKey: "logs", "ready");
```

The first argument names the check, `serviceKey` names a keyed `NpgsqlDataSource`, and the arguments after it are the
check's tags. The result is healthy when the schema is at the required version or above. Otherwise it has the
registration's `FailureStatus`, which is `Unhealthy` for these two methods.

| Data key | Holds |
|---|---|
| `schema` | the schema asked, `opsrotaplus` or `logging` |
| `required` | the version the store needs |
| `version` | the version found; 0 when the schema or its `get_version()` does not exist |

When the database cannot be asked, the result has no `version`.

> [!CAUTION]
> That result carries the exception, which can name the server. Do not write health check exceptions into a response that
> untrusted callers can read.

## Scripts in the packages

| Package | Script folders, in the order to run them |
|---|---|
| `GoldBull.Workflow.Store.PostgreSQL` | `core/`, `workflow/` |
| `GoldBull.Connections.PostgreSQL` | `core/`, `connections/` |
| `GoldBull.Dashboards.PostgreSQL` | `core/`, `dashboards/` |
| `GoldBull.LogMgmt.PostgreSQL` | `core/`, `logging/` |
| `GoldBull.OpsRotaPlus.PostgreSQL` | `core/`, `opsrotaplus/` |
| `GoldBull.NetTiller.Leasing.PostgreSQL` | `core/`, `nettiller/` |
| `GoldBull.NetTiller.Management.Archive.PostgreSQL` | `core/`, `nettiller/` |

The packages carry the numbered scripts only, not the full-install scripts in `<schema>/full/`
([Adding a schema after a break](#adding-a-schema-after-a-break)). Take one from the repository or use `goldbull-db`.

Installing a package adds nothing to your project or your build output. After a restore the files are in the global
packages folder (`dotnet nuget locals global-packages --list` names it):

```text
<global packages>/goldbull.workflow.store.postgresql/<version>/database/postgresql/
```

A `.nupkg` is also a zip file, so a downloaded package can be unpacked directly. Take the scripts from the same version as
the packages you run, and run the core scripts once when you use more than one store.

## OpsRotaPlus data source

`AddOpsRotaPlusPostgreSQL` resolves an `NpgsqlDataSource` from the container, and a plain one is enough. The escalation
action, notification type and automation tool columns are `text` with check constraints, and the JSONB columns map to
`JsonNode`, which Npgsql handles without `EnableDynamicJson()`. The store names the schema of every table it reads and
writes, so the connection needs no `Search Path`. The package is built with the trim and AOT analyzers on and
suppresses none of their warnings.

The queries that list all active users or groups (or their identifiers), assignment groups, escalation matrices and
automation rules return at most 100,000 rows, and throw `InvalidOperationException` when more are active.

## Routine privileges

PostgreSQL makes a routine executable by every role (`PUBLIC`) when it is created, and a `SECURITY DEFINER` routine runs
with the rights of its owner. The scripts therefore revoke `EXECUTE` from `PUBLIC` on every `SECURITY DEFINER` routine
of their schema, the `get_version()` functions included, and grant it to no one. The objects of all seven schemas belong to
`goldbull_owner`, and so do the monthly partitions the `workflow` and `logging` routines create. Any other role, the
application's own role included, needs an explicit grant:

```sql
GRANT USAGE ON SCHEMA CORE, WORKFLOW TO app_role;
GRANT EXECUTE ON ALL ROUTINES IN SCHEMA CORE, WORKFLOW TO app_role;
REVOKE EXECUTE ON PROCEDURE workflow.sp_revoke_api_key(TEXT, UUID) FROM app_role;
REVOKE EXECUTE ON PROCEDURE core.sp_record_row_access_set(TEXT, TEXT, JSONB[], INTERVAL) FROM app_role;
```

`GRANT EXECUTE ON ALL ROUTINES` includes `workflow.fn_validate_api_key_grant`, which the role that validates API keys
(`app_role` here) needs. If you grant routine by routine, add it:

```sql
GRANT EXECUTE ON FUNCTION workflow.fn_validate_api_key_grant(TEXT, TEXT, SMALLINT[], BYTEA[]) TO app_role;
```

The first `REVOKE` keeps revoking API keys from the application: that is the work of the
[key admin role](#workflow-api-key-admin-role). The second keeps the application from writing the row-access audit: the
`SECURITY DEFINER` routines that record an access call that procedure as their owner, and no package calls it. Run both
again after every grant on all routines, which gives the routines back.

The statements above include `core.get_version()` and `workflow.get_version()`. A role that uses another schema needs
`USAGE` on it and `EXECUTE` on its version function, and the same for `core`; it needs no right on
`core.schema_versions`.

A role that writes logs needs these grants, and no others on the `logging` schema:

```sql
GRANT USAGE ON SCHEMA core, logging TO app_role;
GRANT EXECUTE ON FUNCTION core.get_version(), logging.get_version() TO app_role;
GRANT INSERT, SELECT ON logging.logs TO app_role;
GRANT EXECUTE ON PROCEDURE logging.sp_ensure_partitions(INTEGER, INTEGER) TO app_role;
```

A role that searches logs needs these. It reads every entry and records its reads; it cannot read, change or remove
those records:

```sql
GRANT USAGE ON SCHEMA core, logging TO app_role;
GRANT EXECUTE ON FUNCTION core.get_version(), logging.get_version() TO app_role;
GRANT SELECT ON logging.logs TO app_role;
GRANT INSERT ON logging.query_audit TO app_role;
```

A role that uses the OpsRotaPlus store needs these privileges in the `core` and `opsrotaplus` schemas:

```sql
GRANT USAGE ON SCHEMA core, opsrotaplus TO app_role;
GRANT EXECUTE ON FUNCTION core.get_version(), opsrotaplus.get_version() TO app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON core.users, core.groups TO app_role;
GRANT SELECT, INSERT, DELETE ON core.group_members TO app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON opsrotaplus.assignment_groups, opsrotaplus.shift_roster,
    opsrotaplus.escalation_matrix, opsrotaplus.automation_rules TO app_role;
GRANT SELECT, INSERT, UPDATE ON opsrotaplus.alerts, opsrotaplus.notifications TO app_role;
GRANT SELECT, INSERT ON opsrotaplus.alert_automations TO app_role;
GRANT SELECT, INSERT ON opsrotaplus.alert_events TO app_role;
GRANT SELECT, INSERT, UPDATE ON opsrotaplus.ack_tokens TO app_role;
GRANT SELECT, INSERT, UPDATE ON opsrotaplus.overrides, opsrotaplus.calendar_feeds TO app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON opsrotaplus.sla_targets TO app_role;
GRANT EXECUTE ON PROCEDURE opsrotaplus.sp_assign_alert(UUID, UUID, INTEGER, UUID) TO app_role;
```

The trigger that checks the target of an escalation runs as the writing role, which is why `SELECT` on `core.groups` and
`opsrotaplus.assignment_groups` is part of this set even for a role that only writes escalation matrices.

The store only adds to `alert_events` and reads it for the history of an alert. It never deletes a token, an override or a calendar
feed.

A role that uses the OAuth2 token store needs these grants and no right on its table:

```sql
GRANT USAGE ON SCHEMA connections TO app_role;
GRANT EXECUTE ON ALL ROUTINES IN SCHEMA connections TO app_role;
```

### Dashboard store role

A role that uses the dashboard store needs these grants and no right on the tables. The routines check which user may
do what from the values the application passes, so this role is as trusted as the application:

```sql
GRANT USAGE ON SCHEMA dashboards TO app_role;
GRANT EXECUTE ON ALL ROUTINES IN SCHEMA dashboards TO app_role;
```

### Other store roles

A role that uses the NetTiller lease store needs `USAGE` on the `nettiller` schema and `EXECUTE` on the four routines the
store calls. It needs no right on the table, and none on `core`:

```sql
GRANT USAGE ON SCHEMA nettiller TO app_role;
GRANT EXECUTE ON FUNCTION nettiller.get_version(),
    nettiller.fn_try_acquire_lease(TEXT, INTEGER, INTEGER, BIGINT),
    nettiller.fn_renew_lease(TEXT, BIGINT) TO app_role;
GRANT EXECUTE ON PROCEDURE nettiller.sp_release_lease(TEXT, BIGINT) TO app_role;
```

The store does not call `nettiller.fn_purge_expired_leases()`, which removes the lapsed rows of keys that are not claimed
again. To schedule that housekeeping, grant `EXECUTE` on it to the role that runs it.

A role that uses the NetTiller PostgreSQL configuration archive needs `USAGE` on the `nettiller` schema and `EXECUTE` on
the archive routines. It needs no right on the table, and none on `core`:

```sql
GRANT USAGE ON SCHEMA nettiller TO app_role;
GRANT EXECUTE ON FUNCTION nettiller.get_version(),
    nettiller.fn_add_config_version(TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, BOOLEAN, TIMESTAMPTZ, TEXT),
    nettiller.fn_get_latest_config_version(TEXT, TEXT),
    nettiller.fn_get_config_version(BIGINT),
    nettiller.fn_list_config_versions(TEXT, TEXT, INTEGER),
    nettiller.fn_list_config_devices(),
    nettiller.fn_purge_config_versions(TEXT, INTEGER) TO app_role;
```

The functions that return a version record the access in `core`, so they need a primary server: a read-only transaction
refuses them.

The store sends the configuration text, which the archive has redacted, as a bound parameter, and the PostgreSQL server
log can receive it:

- `log_parameter_max_length_on_error` controls the parameter values that are logged with a failing statement. Its default,
  `0`, logs none. Keep it at `0`.
- `log_parameter_max_length` controls the values that `log_statement`, `log_min_duration_statement` and related settings
  log with a statement that did not fail. Its default, `-1`, logs them in full. Where such logging is on, set it to `0`.
- The `DETAIL` line of an error can quote part of a row. `log_error_verbosity = terse` leaves that line out.

A superuser can set these for the role of the application alone, for example
`ALTER ROLE app_role SET log_parameter_max_length = 0;`.

Grant the narrowest set the application needs. The routines of a schema that a later script creates are not covered by a
grant that ran earlier: grant again after each script.

### Workflow API key admin role

`workflow.sp_revoke_api_key` revokes a key of any hub, so it belongs to a role of its own, which can do what the
application role can and revoke:

```sql
CREATE ROLE workflow_key_admin LOGIN;
GRANT app_role TO workflow_key_admin;
GRANT EXECUTE ON PROCEDURE workflow.sp_revoke_api_key(TEXT, UUID) TO workflow_key_admin;
```

Set its password the way you set the application's. The role has to keep `INHERIT`, the default.

A host that maps the admin API ([REST API](workflow/rest-api-and-clients-planes-and-authorization.md#keys-of-the-postgresql-key-store)) revokes
keys, both for `DELETE /admin/keys/{keyId}` and when it deletes a task hub. It connects its API key store as
`workflow_key_admin`: pass that connection's data source to `AddPostgreSqlApiKeyStore` (the sample host reads it from
`ApiKeyStore:ConnectionString`). Workers and every other host connect as `app_role`. A key store that connects as
`app_role` still issues, lists and validates keys, and its revocation fails with permission denied.

The application role keeps `workflow.sp_delete_hub`, which deactivates every key of the hub it deletes: a hub that has a
row in `workflow.hubs`, which `CreateIfNotExistsAsync` and `POST /admin/create` write. It leaves the keys of a name with no
row as they are. Their revocation, and that of keys kept in another database than the hub, is left to `DELETE /admin`,
which revokes every key listed for its task hub through the API key store, on the key admin connection.

### Workflow partition maintenance role

The workflow store's maintenance round removes the monthly partitions of `workflow.executions` and `workflow.history`
that are past retention. Only the owner of a table may do that, so these statements need a role that is a member of
`goldbull_owner`, and the grants above are not enough for them:

- `ALTER TABLE ... DETACH PARTITION ... CONCURRENTLY`
- `ALTER TABLE ... DETACH PARTITION ... FINALIZE`, for a detach that was interrupted
- `DROP TABLE`, for the detached partition

Create a login of its own for it, set its password the way you set the application's, and hand the store a data source
for it ([store and observability](workflow/store-and-observability.md#5-the-iworkflowstore-spi)):

```sql
CREATE ROLE workflow_maintenance LOGIN;
GRANT goldbull_owner TO workflow_maintenance;
```

The role has to keep `INHERIT`, the default: the store does not run `SET ROLE`. Membership gives it the owner's rights on
every schema these scripts create, so use it for nothing else. Without a maintenance data source the statements run on
the application's connection: that works only if its role is itself a member of `goldbull_owner`, and otherwise every
round reports the refusal and the expired partitions stay.

## Audit actor

`created_by` and `updated_by` of the `core`, `logging`, `nettiller` and `opsrotaplus` tables, and `updated_by` wherever an audit trigger sets it, name
the first of these that is set: the `app.user` setting, the connection's `Application Name`, the database login. To record
the end user, set `app.user` in the transaction that writes (`SET app.user` is a syntax error, because `user` is a reserved
word):

```sql
SELECT set_config('app.user', @user, true);
```

The value is a label for the audit trail, not authentication, and may be at most 255 characters.

## Log partitions

`logging.logs` is partitioned by month on `timestamp`; it needs no `pg_partman` or other extension. The `logging`
scripts create the previous month, the current one and the next three. Schedule this monthly, so that the months ahead
exist (the LogMgmt PostgreSQL writer also calls it once after a write finds no partition):

```sql
CALL logging.sp_ensure_partitions(1, 3);
```

An entry of a month without a partition is rejected. A stored entry cannot be updated or deleted, so old entries are
removed a month at a time. The [retention service](logmgmt/retention.md) does that on a schedule and respects legal
holds. By hand, which ignores holds, run these two statements for each month, outside a transaction block, as a role that
owns the table:

```sql
ALTER TABLE logging.logs DETACH PARTITION logging.logs_yyyy_mm CONCURRENTLY;
DROP TABLE logging.logs_yyyy_mm;
```

## Extensions Used

The `core`, `logging` and `opsrotaplus` scripts `CREATE EXTENSION IF NOT EXISTS` (idempotent, so safe to
re-run). The `connections` and `workflow` scripts create none:

| Extension | Purpose | Used In |
|-----------|---------|---------|
| `uuid-ossp` | `UUID_GENERATE_V4()` for primary keys | `CORE`, `LOGGING`, `OPSROTAPLUS` |
| `hstore` | Key-value pair storage | `LOGGING` schema |
| `btree_gist` | Exclusion constraints that mix equality and range columns | `OPSROTAPLUS` schema |
