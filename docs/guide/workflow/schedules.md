# Workflow schedules

A schedule starts a workflow on a cron expression or at a fixed interval. It belongs to one task hub and is kept in the
hub's store, so it survives restarts and can be changed while the hosts run.

## 1. What has to be in place

- **A store that keeps schedules** (`IWorkflowScheduleStore`): the PostgreSQL store or the
  [in-memory store](store-and-observability.md#9-the-in-memory-store). The HTTP store does not.
- **For PostgreSQL, the database scripts** `workflow/00005-schedules.pgsql`
  ([upgrading](../database-setup.md#workflow-script-00005-schedules)),
  `workflow/00006-schedule-revision-fences.pgsql`
  ([upgrading](../database-setup.md#workflow-script-00006-schedule-revision-fences)) and
  `workflow/00007-schedule-revision-floors.pgsql`
  ([upgrading](../database-setup.md#workflow-script-00007-schedule-revision-floors)). Every PostgreSQL host has to run
  them before the upgrade, whether it uses schedules or not.
- **A scheduler.** Nothing is started on a due time until a process runs one.

```csharp
// In a process that registered the hub's store. AddWorkflowScheduler takes the store's service key, if it has one.
builder.Services.AddWorkflowClient();
builder.Services.AddWorkflowScheduler(options => options.PollInterval = TimeSpan.FromSeconds(10));
```

The scheduler is a hosted service. It does not provision or start the store, so register it after the worker or the
provisioner that does. Over a store that keeps no schedules the host fails to start, which includes the HTTP store:
run the scheduler in a process that reaches the database, such as the API server.

Several processes may run a scheduler for one hub. A due schedule is claimed for a lease, and one process at a time
plans its starts.

| `WorkflowSchedulerOptions` | Default | What it sets |
|---|---|---|
| `PollInterval` | 5 seconds | How long the scheduler waits, once nothing is due, before it looks again. A start is about this much later than its due time at most. |
| `LeaseDuration` | 30 seconds | How long a claimed schedule is kept from other schedulers. |
| `MaxStartsPerRound` | 10 | The most instances one round starts. Under `AllowAll` the rest follow in the next round. |

A schedule that cannot be evaluated, for example because the host does not know its time zone, records why in
`lastError` and is looked at again after five minutes. The scheduler's log events and metrics are under
[observability](store-and-observability.md#8-observability).

## 2. Define a schedule

`IWorkflowScheduleClient`, registered by `AddWorkflowClient`, creates, reads, lists, updates, deletes, pauses, resumes,
triggers, backfills and previews schedules.

```csharp
await schedules.CreateScheduleAsync(
	new WorkflowScheduleDefinition
	{
		Id = "nightly-report",
		WorkflowName = "NightlyReport",
		Cron = "0 2 * * 1-5",
		TimeZoneId = "Europe/Berlin",
		Overlap = WorkflowScheduleOverlapPolicy.BufferOne,
	},
	cancellationToken: cancellationToken);
```

| Property | Meaning |
|---|---|
| `Id` | Unique in the hub; the characters of an instance id. |
| `WorkflowName`, `WorkflowVersion` | What to start. Without a version, the one that a start without a version gets. The name is not checked against the workers, and `Workflow/EntityCall` and `Workflow/EventRelay` cannot be scheduled. |
| `Input` | The input of every instance, as JSON text. |
| `Tags`, `IsHidden` | Tags of every instance, and whether it is [hidden](rest-api-and-clients-planes-and-authorization.md#hidden-instances). |
| `Cron`, `Interval` | Exactly one of the two. |
| `TimeZoneId` | The IANA time zone that `Cron` is read in; `UTC` unless set. |
| `StartAt`, `EndAt` | Nothing is due before the one or after the other; both times are included, and both are UTC. |
| `Overlap` | [What happens while an earlier run is still running](#4-overlap). `Skip` unless set. |
| `CatchUpWindow` | [How late a start may still happen](#5-late-and-missed-due-times). One hour unless set. |
| `Note` | Text for the people who manage the schedule. |

A stored schedule also shows whether it is paused, its `revision`, the next and the last due time, the ids of the
instances it started most recently, the number of skipped and missed due times, the last error, and who created and last
changed it. An update names the revision it was read at and fails when the schedule has changed since. The next due
time then counts from now, and a waiting due time is dropped.

`PreviewSchedule` gives the next due times of a definition without storing it, and `PreviewScheduleAsync` those of a
stored schedule, up to 100 at a time.

Delete, pause, resume, trigger, backfill and `PreviewScheduleAsync` take an optional `expectedRevision`, for a caller
that decided from a schedule it read. When the schedule is at another revision they throw
`WorkflowScheduleRevisionConflictException`, and nothing is changed or started. Without it, delete and pause take the
schedule as it is, and resume, trigger and backfill read it again once when it changes while they act. A trigger or a
backfill never starts anything from a definition that has been replaced, and starts nothing for a schedule that has been
deleted meanwhile.

A schedule id does not see a revision twice. Once a schedule has been deleted from a hub, by itself or with the hub, every new one
starts above its revision, so a revision read from a deleted schedule is refused by a later one of the same id. In a hub
that has deleted none, a new schedule is at revision 1. The in-memory store keeps this as long as it keeps schedules,
which is until the process ends.

## 3. When a schedule is due

### Cron expressions

A cron expression has five fields (minute, hour, day of month, month, day of week) or is a macro such as `@daily`.

- **Day of month and day of week both have to match.** Unix cron starts when either matches; a schedule does not.
  `0 0 13 * 5` runs only on a Friday the 13th.
- A seconds field, `@every_second` and the jitter character `H` are refused. A schedule runs at most once a minute.
- **Daylight saving.** A local time that the clocks skip going forward runs at the next valid time. A local time that
  happens twice going back runs both times only when the minute or hour field holds `*`, a range or a step, and once
  otherwise.

### Intervals

An interval is at least one minute and is counted in UTC, so a clock change does not move it. With `StartAt`, that is
the first due time. Without it, the first due time is one interval after the schedule was created.

## 4. Overlap

The policy looks at the instances that the schedule started on its own and that have not finished; a suspended instance
counts. Instances started by hand or by a backfill are not looked at.

| `Overlap` | A due time while an earlier run is still running |
|---|---|
| `Skip` (default) | Starts nothing and counts the due time as skipped. |
| `BufferOne` | Keeps the latest due time and starts it when nothing runs any more. |
| `AllowAll` | Starts, whatever is running. |
| `TerminateRunning` | Terminates the running instances and starts. |

> [!WARNING]
> `TerminateRunning` terminates an instance without compensation: what it has done stays done. It does not wait for the
> instance to end before it starts the next one.

A schedule tracks its 32 most recently started instances.

## 5. Late and missed due times

A scheduler that was down or slow finds due times in the past. Those older than the catch-up window are **missed**:
nothing starts, and they are counted (at most 10,000 for one gap). Of those inside the window:

- `AllowAll` starts each one, oldest first;
- the other policies act on the latest only and count the earlier ones as skipped.

A due time that `BufferOne` already keeps waiting is started when nothing runs, however old it is by then, unless a
later one takes its place.

The client computes due times with the clock of its host while the store claims with its own, so keep the two
[synchronized](store-and-observability.md#5-the-iworkflowstore-spi).

## 6. What a start looks like

The instance of a due time has the id `schedule:<scheduleId>:<yyyyMMddTHHmmssZ>` and the tags `schedule.id` and
`schedule.due`, besides those of the definition. A definition cannot set these two. A workflow reads its due time from
its own instance id with `WorkflowScheduleInstanceId.TryParse`.

**A due time starts once** as long as its instance exists, because the id is the same every time: a repeated round, a
second scheduler or a backfill finds the instance. The workflow's steps still run
[at least once](authoring-guide.md), so they have to be idempotent. After the instance is purged, a backfill of its due
time starts it again; the scheduler itself never goes back.

A start whose id is held by an instance that is not of this schedule is refused. The schedule records it in
`lastError`, and the scheduler logs a warning. The `schedule:` prefix is not reserved, so another client can take such
an id.

## 7. Pause, trigger and backfill

- **Pause** stops the due times. **Resume** counts from now: nothing that fell due during the pause is started.
  Resuming a schedule that is not paused changes nothing.
- **Trigger** starts one instance now, whatever the overlap policy and also while paused. With a request id (at most
  32 characters, no `:`), a repeat starts nothing while the instance exists. The instance id is
  `schedule:<scheduleId>:manual-<requestId>`.
- **Backfill** starts the due times of a past range, both ends included, whatever the overlap policy and also while
  paused. A range with more than 100 due times, or one that ends after now, is refused and nothing starts.
- **Delete** removes the schedule. The instances it started are left alone. Deleting a task hub deletes its schedules.

## 8. Over HTTP and in the screens

The [REST API](rest-api-and-clients-planes-and-authorization.md#schedule-routes-opt-in) serves schedules when the host
maps the routes, `Workflow.Api.Client` has `IWorkflowScheduleApiClient` (`AddWorkflowScheduleApiClient`), and the
[Workflow screens](../ui/workflow-screens.md) list and manage them. The routes only manage schedules: a scheduler still
has to run. The [demo](demo.md) shows one.

## 9. Security

- `workflow.schedules.manage` starts workflows, through a new schedule, a trigger or a backfill, without
  `workflow.workflows.create`. Grant it as you would grant that.
- **A schedule outlives the access of whoever created it.** Removing a user's or a key's rights does not stop the
  schedules they made. The creator and the last editor are stored with each schedule.
- A caller [restricted to workflow names](rest-api-and-clients.md#8-restricting-callers-to-workflow-names) gets the
  schedules of those names only.
- The input is stored as any payload is. The scheduler logs neither input nor tags.

## 10. Limits

| What | Limit |
|---|---|
| Schedules in one task hub | 1,000. Concurrent creates in PostgreSQL can pass it by a few. |
| Schedule id | 200 characters |
| Workflow name and version | 255 characters each |
| Cron expression | 256 characters |
| Note | 1,024 characters |
| Input | 64 KiB in UTF-8 |
| Tags | 62; a key up to 128 characters without `:`, a value up to 1,024 |
| Interval | at least 1 minute |
| Catch-up window | 1 minute to 7 days |
| Due times in one backfill or preview | 100 |
