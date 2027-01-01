# LogMgmt: retention and legal holds

The retention service drops months of stored log entries that are older than the months you keep. A legal hold keeps the
months it covers. **A dropped month cannot be undone: only a backup brings it back.**

- [1. What it does](#1-what-it-does)
- [2. Database and logins](#2-database-and-logins)
- [3. Enabling](#3-enabling)
- [4. Legal holds](#4-legal-holds)
- [5. Stopped runs and detached months](#5-stopped-runs-and-detached-months)
- [6. Backups and limits](#6-backups-and-limits)

## 1. What it does

`logging.logs` has one partition per month (UTC). With `KeepMonths` set to 1, the current month and the one before it are
kept, and every older month without a legal hold is dropped. A run happens at start and then once every `Interval`.

Each month is detached with `DETACH PARTITION ... CONCURRENTLY`, so that writes and searches continue, and then dropped.
`logging.partition_history` records each step with its time and actor, and a drop commits together with its record.

## 2. Database and logins

Run the scripts up to `logging/00004-retention.pgsql` (see [database setup](../database-setup.md#logging-script-00004-retention)).
Retention uses two logins:

| Login | Used by | Needs |
|---|---|---|
| The application's | Holds, the partition list, the API | `USAGE` on the schema and `EXECUTE` on the functions below |
| The retention service's | The service alone | Membership of `goldbull_owner`, which detaching and dropping require |

```sql
GRANT USAGE ON SCHEMA logging TO log_app;
GRANT EXECUTE ON FUNCTION
	logging.get_version(),
	logging.fn_place_legal_hold(uuid, timestamptz, timestamptz, text, text),
	logging.fn_release_legal_hold(uuid, text, text),
	logging.fn_list_legal_holds(boolean, uuid),
	logging.fn_list_partitions(text),
	logging.fn_list_partition_history()
TO log_app;

CREATE ROLE log_retention LOGIN PASSWORD 'choose one' IN ROLE goldbull_owner;
```

A member of `goldbull_owner` can change and drop every object of these schemas, so give that login to nothing else.

## 3. Enabling

The service is off by default. Start with a dry run, which only logs what it would drop, and read the log before you set
`DryRun` to `false`.

```csharp
builder.Services.AddNpgsqlDataSource(applicationConnectionString);
builder.Services.AddNpgsqlDataSource(retentionConnectionString, serviceKey: "retention");

// Holds and the partition list, for the API.
builder.Services.AddLogManagementPostgreSqlRetention();

builder.Services.AddLogManagementPostgreSqlRetentionService("retention", options =>
{
	options.Enabled = true;
	options.DryRun = true;
	options.KeepMonths = 12;
});
```

| Option | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Whether the service runs |
| `DryRun` | `false` | Only log what a run would do |
| `KeepMonths` | 12 | Months kept before the current one, at least 1 |
| `Interval` | 1 day | Time between runs, at most 31 days |
| `LockTimeout` | 5 seconds | Longest wait for a lock before a month is left to the next run |
| `Actor` | `retention` | The name in the history |
| `RequireCheckpointBeforeDrop` | `false` | Keep a month until [checkpoints](checkpoints.md) cover every row of it |

Both registrations make the host fail to start on a `logging` schema older than version 4. Several hosts can run the
service; only one run works at a time.

## 4. Legal holds

A hold has a range, a reason and optionally an application. It keeps **every month it overlaps, for all applications**:
entries cannot be deleted one by one, so a hold on one application keeps the whole month. A hold is released, never
deleted, and records who placed and who released it, and why. The table keeps the database login beside the name the
application gives. Triggers reject any other change and deletion, but the owner of the table or a superuser, the retention
login among them, can disable or drop them.

The [search API](search.md) offers holds when an `ILogRetentionStore` is registered. Each route needs the
`logmgmt.read` and `logmgmt.holds` scopes:

| Route | Does |
|---|---|
| `GET /logmgmt/v1/holds?includeReleased=false` | Lists holds |
| `POST /logmgmt/v1/holds` | Places a hold: `applicationId` (optional), `from`, `to` (exclusive), `reason` |
| `POST /logmgmt/v1/holds/{id}/release` | Releases a hold with a `reason` |
| `GET /logmgmt/v1/partitions` | Each month with its size and whether it is held, detached and indexed |

A caller who may read only some applications sees only the holds of those. Placing or releasing a hold, and listing the
partitions, needs the right to read all applications, because a hold keeps the month for every application. Give
`logmgmt.holds` only to people who may decide that. `ILogHoldApiClient` calls these routes, and the [screens](search-screen.md) offer them.

A hold waits while the service works on a month, and fails after 30 seconds by default, with `503` from the API. Its
answer names the months of its range that were dropped before (they are gone) and the months that are detached (not
searchable until the next run attaches them).

## 5. Stopped runs and detached months

A run that stops between a detach and a drop is finished by the next one. A hold placed in between wins: the service
attaches that month again instead of dropping it. A month that is no longer old enough, because you raised `KeepMonths`, is
attached again too. A detach that did not happen is recorded as `DetachAbandoned`, so that a detach by hand afterwards
is not finished by the service. Only a service that is killed between the record and the detach leaves it open until its
next run: do not detach by hand before that run.

The service never drops a table that someone else detached. It attaches such a month only when a hold covers it. When
attaching fails, for example because another partition covers the same range, the table stays and the run reports a
failure.

A detached table is not searched and is not protected against `UPDATE` and `DELETE`. To attach it by hand, as a member of
`goldbull_owner`, finish a pending detach first and then attach with the bounds of its month:

```sql
ALTER TABLE logging.logs DETACH PARTITION logging.logs_2026_01 FINALIZE; -- only while the detach is pending
ALTER TABLE logging.logs ATTACH PARTITION logging.logs_2026_01
	FOR VALUES FROM ('2026-01-01T00:00:00+00') TO ('2026-02-01T00:00:00+00');
```

## 6. Backups and limits

- Back up before you turn `DryRun` off, and keep backups for as long as the data may be asked for.
- Retention is per month for all applications. There is no time per application.
- The service follows the schedule and the holds only. It does not wait for a copy or an export of the entries.
- `logging.query_audit` has no retention and grows with use.
