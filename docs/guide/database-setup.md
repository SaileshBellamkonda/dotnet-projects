# Database setup

The schema scripts are under `database/postgresql/` in the repository, and each PostgreSQL store package carries the ones
it needs in a `database/postgresql/` folder of its own ([Scripts in the packages](#scripts-in-the-packages)). They need PostgreSQL 16 or later; the reasons and the rules for the
partitioned tables are under [Partitioned Tables](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/sql.md#partitioned-tables).

## Script Execution Order

Each schema has a folder of numbered scripts. Run every script of a folder in number order, and the folders in this
order:

```
1. core/        → No dependencies (extensions, audit function, USERS, GROUPS, APPLICATIONS)
2. logging/     → Requires: core/
3. opsrotaplus/ → Requires: core/
4. workflow/    → Requires: core/
```

Each script self-validates dependencies at the top using a `DO $$ BEGIN ... END $$;` block.

Run the scripts as a superuser, or as a role that was already granted `goldbull_owner` and may create schemas in the
database and extensions. The core scripts create `goldbull_owner` (`NOLOGIN`) when it is missing, but `CREATEROLE` alone
is not enough on PostgreSQL 16, because the creator of a role is not a member of it. For a runner that is not a
superuser, an administrator therefore creates and grants the role first:

```sql
CREATE ROLE goldbull_owner NOLOGIN;
GRANT goldbull_owner TO deployer;
```

Run the scripts with `psql`, in that order:

```bash
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/core/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/logging/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 -f database/postgresql/opsrotaplus/00001-baseline.pgsql
psql -X -v ON_ERROR_STOP=1 --single-transaction -f database/postgresql/workflow/00001-baseline.pgsql
```

`--single-transaction` runs the workflow script as one transaction, so a failed run leaves nothing behind.

The official `postgres` image runs only `*.sql`, `*.sql.gz` and `*.sh` files from `/docker-entrypoint-initdb.d`, so a
mounted `.pgsql` file needs a small `.sh` wrapper that runs the `psql` commands above on each file in order, adding
`--username "$POSTGRES_USER" --dbname "$POSTGRES_DB"`.

A database built from an earlier version of a script is rebuilt, not migrated. Over such a database the workflow script
can stop with `ERROR:  column "is_entity" of relation "workflow.executions" does not exist`: create a new database and
run the scripts on it.

## Scripts in the packages

| Package | Script folders, in the order to run them |
|---|---|
| `GoldBull.Workflow.Store.PostgreSQL` | `core/`, `workflow/` |
| `GoldBull.LogMgmt.PostgreSQL` | `core/`, `logging/` |
| `GoldBull.OpsRotaPlus.PostgreSQL` | `core/`, `opsrotaplus/` |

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
with the rights of its owner. The `core`, `logging` and `workflow` scripts therefore revoke `EXECUTE` from `PUBLIC`
on every `SECURITY DEFINER` routine of their schema and grant it to no one. The objects of all four schemas belong to
`goldbull_owner`, and so do the monthly partitions the `workflow` and `logging` routines create. Any other role, the
application's own role included, needs an explicit grant:

```sql
GRANT USAGE ON SCHEMA CORE, WORKFLOW TO app_role;
GRANT EXECUTE ON ALL ROUTINES IN SCHEMA CORE, WORKFLOW TO app_role;
REVOKE EXECUTE ON PROCEDURE workflow.sp_revoke_api_key(TEXT, UUID) FROM app_role;
REVOKE EXECUTE ON PROCEDURE core.sp_record_row_access_set(TEXT, TEXT, JSONB[], INTERVAL) FROM app_role;
```

The first `REVOKE` keeps revoking API keys from the application: that is the work of the
[key admin role](#workflow-api-key-admin-role). The second keeps the application from writing the row-access audit: the
`SECURITY DEFINER` routines that record an access call that procedure as their owner, and no package calls it. Run both
again after every grant on all routines, which gives the routines back.

A role that writes logs needs these grants on the `logging` schema, and no others there:

```sql
GRANT USAGE ON SCHEMA logging TO app_role;
GRANT INSERT, SELECT ON logging.logs TO app_role;
GRANT EXECUTE ON PROCEDURE logging.sp_ensure_partitions(INTEGER, INTEGER) TO app_role;
```

A role that uses the OpsRotaPlus store needs these privileges on the `core` and `opsrotaplus` tables:

```sql
GRANT USAGE ON SCHEMA core, opsrotaplus TO app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON core.users, core.groups TO app_role;
GRANT SELECT, INSERT, DELETE ON core.group_members TO app_role;
GRANT SELECT, INSERT, UPDATE, DELETE ON opsrotaplus.assignment_groups, opsrotaplus.shift_roster,
    opsrotaplus.escalation_matrix, opsrotaplus.automation_rules TO app_role;
```

The trigger that checks the target of an escalation runs as the writing role, which is why `SELECT` on `core.groups` and
`opsrotaplus.assignment_groups` is part of this set even for a role that only writes escalation matrices.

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

A host that maps the admin API ([REST API](workflow/rest-api-and-clients.md#keys-of-the-postgresql-key-store)) revokes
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

`created_by` and `updated_by` of the `core`, `logging` and `opsrotaplus` tables, and `updated_by` wherever an audit trigger sets it, name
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

An entry of a month without a partition is rejected. A stored entry cannot be updated or deleted. To remove old entries,
run these two statements for each month, outside a transaction block, as a role that owns the table:

```sql
ALTER TABLE logging.logs DETACH PARTITION logging.logs_yyyy_mm CONCURRENTLY;
DROP TABLE logging.logs_yyyy_mm;
```

## Extensions Used

The `core`, `logging` and `opsrotaplus` scripts `CREATE EXTENSION IF NOT EXISTS` — these are idempotent and safe to
re-run. The `workflow` scripts create none:

| Extension | Purpose | Used In |
|-----------|---------|---------|
| `uuid-ossp` | `UUID_GENERATE_V4()` for primary keys | `CORE`, `LOGGING`, `OPSROTAPLUS` |
| `hstore` | Key-value pair storage | `LOGGING` schema |
| `btree_gist` | Exclusion constraints that mix equality and range columns | `OPSROTAPLUS` schema |
