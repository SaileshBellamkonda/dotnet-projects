# Workflow store and observability

## 1. Overview

Contributor material, moved to `docs/dev/workflow/engine-and-storage.md`.

## 2. Dispatch model

Contributor material, moved to `docs/dev/workflow/engine-and-storage.md`.

## 3. Determinism and replay

Contributor material, moved to `docs/dev/workflow/engine-and-storage.md`.

## 4. Entities

Contributor material, moved to `docs/dev/workflow/engine-and-storage.md`.

## 5. The IWorkflowStore SPI

`IWorkflowStore` (`Abstractions/Store/IWorkflowStore.cs`) composes `IWorkflowStateStore` (reads),
`IWorkflowMessageTransport` (claim/lease/send), and `IWorkflowStoreLifecycle` (provisioning/start/stop), plus
three members declared directly on `IWorkflowStore` itself: `CheckpointWorkflowAsync`, `CompleteStepAsync` and
`CreateWorkflowAsync`, because each spans both the state and transport halves and neither alone can express an
atomic act that touches both. Further facets are opt-in and deliberately outside `IWorkflowStore`:
`IWorkflowEntityStore` and `IWorkflowApprovalStore` (a provider without entity or approval support implements nothing
to say so), `IWorkflowInsightsStore` (figures for monitoring views; the engine never calls it),
`IWorkflowStepQueueStore` (which steps are queued or running; the engine never calls it either),
`IWorkflowLogStore` (what workflows and steps logged; no dispatch decision depends on it),
`IWorkflowWorkerRegistry` (which workers serve the hub and what they run; no dispatch decision depends on it),
`IWorkflowChangeFeed` (tells a watcher that an instance changed, so that it need not poll; no dispatch decision depends
on it) and `IWorkAvailableSignal`/`IWorkflowStoreMaintenance` (optional; correctness never depends on either).

**Writing a store of your own.** The contract is in the package `GoldBull.Workflow.Abstractions`, which depends on no
other package. `GoldBull.Workflow.Store.ConformanceKit` holds the xUnit v3 suites that check a store: implement
`IWorkflowStoreFactory` (namespace `GoldBull.Workflow.Store.Conformance`) and derive a test class from
`WorkflowStoreConformanceTests`, passing it your factory. `WorkflowStateStoreConformanceTests`, with
`IWorkflowStateStoreFactory`, does the same for the read side, and `WorkflowApprovalGateConformanceTests` for an
approval gate.

**The payload boundary rule**, stated on `IWorkflowStore`'s own `<remarks>`: anything the store only ever writes
and reads back verbatim (history events, queued messages) crosses the SPI as an opaque serialized envelope, so
a provider never depends on the engine's own serializer. Anything the store must index, filter, or paginate on
(`WorkflowSnapshot`, `WorkflowStatus`) crosses as a live model type instead.

**Which serializer touches what.** Only user payloads go through the registered `IPayloadSerializer`; everything the
engine reads back from its own history uses the fixed wire format. The contract and the full list are in
[Custom payload serializer](authoring-guide-retries-entities-and-registration.md#custom-payload-serializer).

**Times.** The PostgreSQL store takes a time of kind `Local` or `Unspecified` as the instant it names, an unspecified
one as UTC, and stores it in UTC.

Grouped by concern:

- **Claim** (`IWorkflowMessageTransport`): `TryClaimWorkflowAsync(kind, timeout)` / `TryClaimStepAsync(timeout)`
  return a *leased*, not removed, batch (`WorkflowClaim`/`StepClaim`), carrying `DequeueCount`, a consecutive-
  failure streak, not a lifetime total: incremented on each claim, reset to 0 by a successful checkpoint,
  decremented (floored at 0) by a graceful release, and left untouched by an abandon. `RenewWorkflowLockAsync`/
  `RenewStepLockAsync` extend a lease. `AbandonWorkflowAsync`/`AbandonStepAsync` (failed, should retry) and
  `ReleaseWorkflowAsync` (graceful stop, or a batch the dispatcher chose not to act on) both give a claim back
  immediately claimable by default, and neither ever throws `LeaseLostException`. Abandon alone also has a
  delay-aware overload: a `retryDelay` mints a fresh lock token with `LockedUntil = now + retryDelay`, so the
  claim stays unclaimable for the hold even as unrelated visibility recomputes touch the same row elsewhere;
  the fresh token is what fences out both other workers and the abandoning worker's own now-stale one.
  `SendMessagesAsync` is the client-side send path (raise an event, terminate, suspend, rewind, run again), outside
  any checkpoint, since it isn't produced by a dispatched turn.
  The messages of one send or checkpoint that fall due together are claimed, and listed as an entity's backlog, in the
  order the call lists them. A store of your own has to keep that order; the conformance kit checks the claim order.
- **Reviving a finished instance**: a finished instance's inbox is a dead letter. Two message flags are the
  exceptions: `RevivesTerminalInstance` (a rewind; `Failed` only) and `RevivesForRerun` (a run again; `Completed`,
  `Failed` or `Terminated`). A provider claims the second through `CanReviveForRerun`, and then guarantees: such a
  message makes the instance claimable until a checkpoint consumes it, whatever else arrives and even if it arrived
  while the instance was claimed; a claim of a finished instance delivers every due message, dead letters included; a
  checkpoint continuing from a `Completed` or `Terminated` execution succeeds; one with no state and no history only
  consumes messages; and a purge keeps an instance whose revival is still waiting. The interface's XML documentation
  states the rules and the conformance kit's rerun cases check them (skipped for a store that does not claim it).
- **Checkpoint** (`IWorkflowStore` itself): `CheckpointWorkflowAsync` is the one all-or-nothing act. It appends
  history, consumes the claimed messages that produced it, enqueues whatever the turn decided to send (split three
  ways: workflow/timer/step, since stores route them to queues with different visibility rules), and publishes
  (or, for a discarded batch, deliberately skips) a `WorkflowSnapshot`, with the lease fence checked *before* any
  other effect, so a worker whose lease already expired can never partially apply a checkpoint.
  `CompleteStepAsync` is its step-sized analogue. `CreateWorkflowAsync` atomically creates an instance and its
  start message, honoring `CreateWorkflowRequest.DedupeStatuses` for which existing-instance statuses may be
  replaced.
- **Query** (`IWorkflowStateStore`): `GetWorkflowStateAsync` / `GetAllExecutionStatesAsync` /
  `GetHistoryEventsAsync` / `QueryAsync` / `CountAsync`. The two state reads return
  `WorkflowSnapshot.PendingEvents` as the last checkpoint published it, keeping empty apart from `null`, and empty for
  a superseded execution; the conformance kit checks both. `CountAsync` deliberately takes the same
  `WorkflowQuery` type as `QueryAsync` (its paging properties ignored) rather than a separate filter
  vocabulary, specifically so a displayed total can never silently disagree with the rows the matching query
  actually returns. `WorkflowQuery.SortDescending` pages newest first; a continuation token carries its direction
  and presenting it with the other raises `ContinuationTokenMismatchException` (a `400` on both REST planes; the
  store plane's has the problem type `urn:goldbull:workflow:continuation-token-mismatch`, and the HTTP provider
  raises the exception for no other `400`).
- **Hidden instances**: `CreateWorkflowRequest.IsHidden`, `WorkflowInstanceBootstrap.IsHidden` and
  `WorkflowSnapshot.IsHidden` carry the flag, which the PostgreSQL provider keeps in `workflow.instances.is_hidden`.
  `WorkflowQuery.IncludeHidden` (for `QueryAsync` and `CountAsync`), `WorkflowTrendQuery.IncludeHidden` and the
  `includeHidden` argument of `GetRecentRunsAsync` are `false` by default, which leaves hidden instances out. The state
  reads by id and the child read return them. A store of your own that keeps no flag lists everything and fails the
  conformance kit.
- **Insights** (`IWorkflowInsightsStore`): `CountEntitiesAsync` / `GetTrendAsync` / `GetHistoryPageAsync` /
  `GetRecentRunsAsync` / `QueryChildWorkflowsAsync`. The first three agree with the read each accompanies: the entity
  query, the counts with entities excluded, and the whole history. Replay never uses the paged read. The recent runs are
  the current executions of the instances of one exact workflow name, newest first, entities excluded. The child read
  returns the instances whose parent is the given instance and one of the given executions of it, oldest first and keyset
  paginated. The message that starts a sub-workflow carries its parent in `WorkflowInstanceBootstrap.Parent`, and the store records it
  with the instance, so a child is listed from its creation, before it has run a turn. The child's first checkpoint may
  replace that parent; later checkpoints keep it. A target that already exists keeps the parent it has.
- **Step queue** (`IWorkflowStepQueueStore`): `GetStepQueueAsync` returns every step message queued for an instance, by
  any of its executions, with whether a worker holds an unexpired lease on it. It claims and changes nothing. A step held
  back by a delayed abandon is not running, though its message carries a lock. `null` means the store cannot say, which a
  proxy answers for a store without the facet. The conformance kit's step queue cases skip a store without it.
- **Logs** (`IWorkflowLogStore`): `AppendLogsAsync` / `GetLogsAsync`, per execution. Entries are numbered from one in the
  order appended and become readable in that order; the read continues after a number and filters by task id and least
  severe level. The provider applies both limits the append carries: an entry's message and exception text are cut to
  `MaxEntryBytes` together (default 32 KB), and once an execution holds `MaxEntriesPerExecution` entries (default
  10,000) one marker entry is kept in place of the next and nothing after it. The REST API's store plane allows no more
  than those two defaults, cutting a larger request to them rather than refusing it, so a remote worker can only lower
  them. Purging or replacing an instance and deleting a hub remove its logs; an append for an instance or execution that
  does not exist stores nothing. A `null` read means the store cannot say, which a proxy answers for a store without the
  facet. The conformance kit's log cases skip a store without it.
- **Change feed** (`IWorkflowChangeFeed`): `WatchAsync(filter)` is an asynchronous sequence of small signals, each naming an
  instance, its execution and a kind (`WorkflowChange`): `Created`, `Checkpointed`, `StepClaimed`, `StepCompleted`,
  `StepAbandoned` and `ApprovalResolved`, one for every commit that changes what an instance shows, sent once the commit
  has happened (the PostgreSQL provider sends it after the commit; a signal is lost if the process ends before the send,
  so a watcher that must not miss a change also reads on a timer). A signal carries no
  history: a watcher reads afterwards, and the history after the last sequence number it holds is contiguous, so a delta
  read misses nothing. The filter names the hub's instance to watch, or none for every instance; the hub is always the
  store's own. Not signalled: log entries (read those as they are wanted), the removal of instances, a lease that ran out
  (nothing is committed when it does) and a message that waits in an inbox (the checkpoint that consumes it is signalled),
  so a view that must show those reads on a timer too. The feed is allowed to lose signals and says so: **the first item of
  every watch is `ResyncRequired`**, delivered once the watch is live, so a watcher that reads the instance when it arrives
  and applies what follows has no gap; it comes again after the provider's source of signals was lost and came back, and
  when a watcher fell so far behind that its buffer could not hold the signals, which are then replaced by it and the
  newest ones. Equal signals that wait in a buffer are delivered once. A filter never hides it. Cancelling the token ends
  the enumeration with an `OperationCanceledException`; a store that stops or is disposed ends it without an error. The
  conformance kit's change feed cases skip a store without the facet, and the one that needs the source dropped runs
  where the provider's test project can drop it.
- **Entity** (`IWorkflowEntityStore`): `GetEntityAsync` / `QueryEntitiesAsync` /
  `ListEntityBacklogAsync` (a peek: nothing dequeued or locked) / `ListEntitiesForCleanupAsync` (report-only) /
  `ApplyEntityCleanupAsync` (the one write; §4, §6).
- **Purge/cleanup**: `IWorkflowStateStore.PurgeInstancesAsync` is an unrecoverable, filter-bounded delete
  (history, executions, queued messages, and the instance row). `IWorkflowStoreMaintenance.RunMaintenanceAsync`
  is optional periodic upkeep (partition provisioning/reclaiming for this provider), safe to skip; missing a
  round degrades performance, never correctness, and a provider must never remove data still reachable by a
  non-terminal instance. It returns `false`, having done nothing, while another round is running against the same
  storage.

**Driving both from a host.** `AddWorkflowStoreMaintenance` (`WorkflowServiceCollectionExtensions.cs`) registers an
opt-in `BackgroundService` that runs `IWorkflowStoreMaintenance.RunMaintenanceAsync` (when the registered store
implements it) and, when `WorkflowStoreMaintenanceOptions.TerminalRetention` is set, a batched
`PurgeInstancesAsync` loop over terminal instances, every configured `Interval`, via a `PeriodicTimer` on
`TimeProvider`. Never registered implicitly by `AddWorkflowWorker`/`AddWorkflowClient`; a host opts in explicitly.
A maintenance half that finds another round running is skipped, not failed. The REST API's admin plane can run one
round on demand ([admin plane of the REST API](rest-api-and-clients-planes-and-authorization.md#admin-plane-opt-in)).
The two halves of a round fail independently, and a failed round never blocks the next scheduled one.
**Retention counts from completion, not creation**: an instance is kept for `TerminalRetention` after its current
execution finished, however long it ran. A purge of your own does the same with `WorkflowPurgeFilter.CompletedTimeTo`;
`CreatedTimeFrom` and `CreatedTimeTo` only select by when the instance's current execution started. The PostgreSQL
store's `PartitionRetention` is separate and still goes by creation: it removes a finished instance whose execution
started longer ago than that, however recently it finished.

**Connections of the PostgreSQL provider.** `AddPostgreSqlWorkflowStore` takes the `NpgsqlDataSource` the application
registered. Two more can be registered beside it, each for the same database:

```csharp
builder.Services.AddNpgsqlDataSource(connectionString);
builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = "default");

// The LISTEN connections (work-available signals and the change feed), in a small pool of their own.
builder.Services.AddPostgreSqlWorkflowListenerDataSource(connectionString);

// The statements that detach and drop expired partitions, as a member of goldbull_owner.
builder.Services.AddPostgreSqlWorkflowMaintenanceDataSource(maintenanceConnectionString);
```

- A store registered with a `serviceKey` takes the data sources registered with that same `serviceKey`.
- Without a listener data source the `LISTEN` connections come from the application's pool, each held for as long as it
  listens; the store says so once in its log.
- Without a maintenance data source the partition statements run on the application's connection. If its role is not a
  member of `goldbull_owner`, `RunMaintenanceAsync` does the rest of the round and then throws
  `PartitionMaintenanceRefusedException`. The role is described in
  [database setup](../database-setup.md#workflow-partition-maintenance-role).

**When the PostgreSQL provider signals.** A write sends its notifications after the commit, not inside the transaction:
the store passes the routines a parameter that makes them send nothing, and a sender sends what the write raised once the
call has returned. The sender has one send in flight, combines equal signals that wait and keeps at most 1024 different
ones; it adds no delay of its own, so the first signal leaves at once and the ones raised meanwhile leave together. Stopping
or disposing the store sends what waits, within a bounded time, and `WatchAsync` sends it before it starts to watch, so
a watcher does not hear the late signal of a write that returned before the watch began. This needs the workflow schema at
version 2 ([database setup](../database-setup.md#workflow-script-00002-signals-after-commit)); a store of this version
refuses to start on an older one when the host starts (with a generic host).

A signal can be lost: when the process ends between the commit and the send, when a send fails and when more than 1024
different signals wait. The change feed then answers its watchers with `ResyncRequired`, so a watcher that must not miss
a change also reads on a timer. A lost work-available signal costs latency only, because a worker that waits also polls.

**Options of the PostgreSQL provider** (`PostgreSqlWorkflowStoreOptions`, set in the `AddPostgreSqlWorkflowStore`
callback):

| Option | Default | What it sets |
|---|---|---|
| `HubName` | required | The task hub the store instance is bound to. |
| `LeaseDuration` | 2 minutes | How long a claim lasts without a renewal before another worker may take the work over. |
| `MaxMessagesPerClaim` | 100 | The most inbox messages one workflow or entity claim delivers; zero or less removes the bound. |
| `EnableListenNotify` | `true` | Wake up on `LISTEN`/`NOTIFY` signals; `false` polls only. It governs listening; the store sends its signals either way. |
| `WorkerId` | machine name and process id | Recorded with a claim, for troubleshooting only. |
| `PartitionMonthsBack` / `PartitionMonthsAhead` | 1 / 3 | The monthly partitions a maintenance round keeps in place around the current month. |
| `PartitionRetention` | 90 days | A maintenance round drops the partitions older than this, except those that still hold an unfinished instance. |
| `PartitionPurgeBatchSize` | 500 | The instance rows a maintenance round purges per call. |
| `WorkerRetention` | 1 day | How long a silent worker stays listed before a maintenance round removes it. |

**Approvals** (`IWorkflowApprovalStore`): the checkpoint opens and closes them in its own transaction, and queues
the timeout message with each; `GetApprovalAsync` / `QueryApprovalsAsync` read them;
`ResolveApprovalAsync` is a compare-and-set that records a decision and queues it to the execution that asked,
answering `Accepted`, `NotFound`, `AlreadyResolved`, `Expired` or `NotAllowed`; and each opening and closing is a
leased notice (`TryClaimApprovalNoticeAsync`, acknowledge, abandon), the closing one held until the opening one is
acknowledged. The interface's XML documentation states the full rules, and the conformance kit's approval cases
check them (skipped for a store without the facet). The PostgreSQL provider (§6), the HTTP store (§7) and the
in-memory store (§9) implement it.

- **Deciding.** `WorkflowClient` implements `IWorkflowApprovalClient` (also registered by `AddWorkflowClient`) and
  checks nothing about who is asking. A `Deny` cannot be built without a reason (`ApprovalResult`). `Accepted` means
  recorded and queued, not applied: a concurrent cancel (the workflow withdrawing the approval) or a terminate can still
  discard the decision. Without the facet every call throws `NotSupportedException`. Over HTTP, the opt-in approval
  routes check the caller ([approval routes of the REST API](rest-api-and-clients-planes-and-authorization.md#approval-routes-opt-in)).
- **Timing out.** The engine alone times an approval out: its delayed message answers the workflow `TimeOut` at the
  expiry and records the approval as `TimedOut`, which tells the gate the approval is closed (below). Resolving an
  approval as `TimeOut` is `NotAllowed`, and a decision after its expiry is `Expired`, whether or not the message has
  been consumed yet. A service that keeps its own pending request therefore cancels it when its gate is closed, rather
  than ending the approval itself.
- **Before the first approval.** Rollout order, what must not go into a description and who can forge a result are in
  [the authoring guide](authoring-guide.md#approvals).
- **Pushing to a gate.** `IWorkflowApprovalGate` is the optional hook for notifications or a consumer's own screen.
  `AddWorkflowApprovalGate` runs a `WorkflowApprovalGateDispatcher` that delivers notices to it **at least once**,
  so a gate must be idempotent by approval id. A failed delivery is retried with a growing delay and never dropped;
  one still running at the end of its lease is canceled. The host fails to start when the store lacks the facet.
  `CloseAsync` receives the approval with the status and reason it ended with: `TimedOut` for the engine's timeout,
  `Closed` for a withdrawal or an execution that ended, `Approved` or `Denied` for a decision. An approval service that
  holds a pending request cancels it on `TimedOut` and `Closed`.
- **Testing.** The conformance kit package also holds `InMemoryWorkflowApprovalStore`, `InMemoryWorkflowApprovalGate`
  and `WorkflowApprovalGateConformanceTests`, which a gate's own test project derives from. The first two are test
  doubles for approvals only; a whole store in memory is the package of §9.

**Schedules** (`IWorkflowScheduleStore`): an optional facet for workflows that start on a cron expression or at an
interval. `IWorkflowScheduleClient` (also registered by `AddWorkflowClient`) manages them and `AddWorkflowScheduler`
starts their instances; [Workflow schedules](schedules.md) describes what a schedule does. The interface's XML
documentation states the rules of a store.

- **Clocks.** The client computes the next due time on create, update and resume from the clock of its host, and the
  store claims schedules by its own clock, so keep the two synchronized. A client ahead of the store leaves out a due
  time that falls into the difference. A client behind it can compute a time that is already past, which starts at once,
  or counts as missed when it is older than the catch-up window. Backfill ranges follow the client's clock.
- **Intervals without a start** are counted from the next due time of the schedule, or from the last one when it is
  paused or has ended. A schedule with neither is counted from its creation.

**Step limits** (`IWorkflowLimitStore`): an optional facet for [step limits, priority and fairness](limits.md). A store
does all of it or none. One that does also answers `true` to `IWorkflowMessageTransport.SupportsStepLimits`; the default
is `false`, and a step with a limit, a priority or a fairness key then fails with `WorkflowStoreConfigurationException`.
The HTTP store answers `true` and has no such facet, because the server enforces the limits.

**The engine's clock.** The worker and the client take the `TimeProvider` registered in the host, without a service key,
and the system clock when none is registered. It drives polling, lease renewal, step attempt timeouts, heartbeats and
`WaitForCompletionAsync`, sets the due times of timers, retries and schedules, and stamps new instances and turns. The
approval gate, maintenance and scheduler services use the same registration.

A host that already registers a `TimeProvider` for its own code now drives the engine with it too:

- A fake clock that nobody advances stops the workers, because polling and lease renewal wait on its timers.
- A clock with an offset skews due times against the database clock, which the PostgreSQL store claims work by.

In either case, register `TimeProvider.System` for the host that runs the engine, or remove the registration.
A test of your workflows needs no clock of its own: [the test environment](testing.md#skip-time) brings one.

## 6. The PostgreSQL provider

Contributor material, moved to `docs/dev/workflow/engine-and-storage.md`.

## 7. The HTTP store provider

`Workflow.Store.Http` (`src/workflow/Store/Http/`) is the second `IWorkflowStore` implementation: a thin, faithful
proxy that forwards every member over HTTP onto a remote `Workflow.Api` deployment's store plane
(`docs/guide/workflow/rest-api-and-clients.md` §2), rather than talking to PostgreSQL directly. `HttpWorkflowStore`
(`Store/Http/HttpWorkflowStore.cs`) adds no local storage or caching of its own; the remote deployment owns
every atomicity/fencing guarantee this SPI promises; this class's whole job is the wire hop and translating the
HTTP result back into this SPI's own return shapes and exceptions. `samples/Web/WorkflowWorker` is the reference
host: a worker process with no direct database access, dispatching real workflows entirely against a
remote deployment via an admin-issued API key.

**Register it with `AddHttpWorkflowStore`**
(`Store/Http/WorkflowStoreHttpServiceCollectionExtensions.cs`), configuring `HttpWorkflowStoreOptions`:
`BaseAddress`, `HubName`, and `ApiKey` (sent as `X-API-Key` on every request) are required; `HttpClientTimeout`
defaults to five minutes and must exceed the longest `receiveTimeout` a caller will ever pass to a claim call:
the store plane's claim routes are long-poll-shaped, and a shorter client timeout would abort the request first,
surfacing a confusing `TaskCanceledException` instead of the correct "no work" answer. (The remote server clamps
the actual wait to at most 60 seconds regardless of the `receiveTimeout` sent; see
`docs/guide/workflow/rest-api-and-clients.md` §2. So the five-minute default is generous headroom, not a duration a
well-behaved claim call will ever approach.) Each registration builds its own dedicated `HttpClient` rather than
going through `IHttpClientFactory`'s typed-client registration: `AddRefitClient<T>()` keys its named client by
the interface type alone, so a second call for a second hub would silently reconfigure the first hub's client
instead of adding an independent one, the same keyed-multi-hub shape `AddPostgreSqlWorkflowStore`'s `serviceKey`
supports.

**Lifecycle members need a second credential.** `CreateIfNotExistsAsync`/`DeleteAsync` call the admin plane
(`/admin/*`), which is JWT-bearer-only by design (`docs/guide/workflow/rest-api-and-clients.md` §3); a worker's
ordinary store-plane API key cannot satisfy it. Calling either without also attaching admin credentials via
`AddHttpWorkflowStore`'s `configureClient` hook surfaces as a translated `403`, not a silent no-op.

**`DeleteAsync` revokes the store's own key.** Deleting a hub revokes every dynamic API key issued for it
(`DELETE /v1/api/{taskHub}/admin` plus `SP_DELETE_HUB`), including the store's `HttpWorkflowStoreOptions.ApiKey`
when it was issued through the admin plane. After a successful delete, every later store call returns `401`,
even after `CreateIfNotExistsAsync` re-creates the hub, until an operator issues a new key and the store is
configured with it. A static key from the deployment's configuration is not a dynamic key and is unaffected.

**Approvals, the step queue, logs, the worker registry and the change feed travel; entity, insights and maintenance facets do not.**
`HttpWorkflowStore` implements `IWorkflowStore`, `IWorkflowApprovalStore`, `IWorkflowStepQueueStore` (whose read is
`null`, unknown, from a server that predates the route or whose store lacks the facet), `IWorkflowLogStore` (whose
append is dropped without an error, and whose read is `null`, in the same cases), `IWorkflowWorkerRegistry` (whose
register and remove are dropped, whose heartbeat answers `false` and whose list is `null`, likewise) and
`IWorkflowChangeFeed` (below). It implements none of `IWorkflowEntityStore`, `IWorkflowInsightsStore` or
`IWorkflowStoreMaintenance`, so a worker registered against it reports `501` for every entity route (the
deliberate-501 pattern documented in `docs/guide/workflow/rest-api-and-clients.md` §7) and never runs store maintenance
locally (maintenance is the remote deployment's own concern).

**The HTTP store's change feed is a client of the server's change stream** (`HttpWorkflowStore.ChangeFeed.cs`;
`GET /v1/api/{taskHub}/store/changes`, `rest-api-and-clients.md` §2), a route of the store plane like the ones of the log
and the worker registry, so that **the store's API key needs `workflow.store` and no other scope** to watch. It is always
the hub's stream, with the instance as a query parameter when the filter names one, because a watch may begin before the
instance does and the route looks nothing up. Each connection starts with the server's `ResyncRequired`, passed on as it
is: a watch yields exactly one per connection it opens and makes none up for a drop. A lost connection, a `5xx` and a
stream the server closes cleanly (as it does when it stops) are made good by connecting again, after a pause that starts at
one second, doubles to thirty and starts again after a connection that delivered anything; the watch never ends with an
error for any of them. A server that answers `404` or `501`, or `200` with something that is not `text/event-stream`,
cannot follow changes: the watch yields one `ResyncRequired` if it has not yet, then hears nothing and asks again after
five minutes, as the siblings of this facet do for a route that is not there, and a server upgraded in the meantime is
picked up by the resync of its first connection. Any other refusal (a `401` or `403` for a key the server does not accept)
ends the watch with a `WorkflowStoreException`, because asking again would not change the answer. Cancelling the token ends
the enumeration with an `OperationCanceledException`, wherever the watch is; stopping or disposing the store ends every
watch without an error (a watch begun after a stop runs). A signal of a kind this store does not know, or one it cannot
read, is passed on as `ResyncRequired`: it says that something changed, so reading again is the answer that cannot miss
it.

A checkpoint that carries approvals goes to a route of its own, `POST /store/checkpoint/approvals`, so that a server
predating approvals answers `404` and applies nothing instead of dropping them. That `404`, and the `501` of a server
whose store lacks the facet, surface as `WorkflowStoreConfigurationException`: the turn is retried without counting
against the workflow. The store cannot know in advance what its server offers, so **apply the schema, then deploy the API,
then every worker, before the first workflow asks for an approval**.

Messages that ask a finished instance to run again take a route of their own too,
`POST /store/send-messages/rerun`, so that a server predating running again answers `404` instead of queueing a request
it would never deliver. That `404`, and the `501` of a server whose store does not claim `CanReviveForRerun`, surface
from `SendMessagesAsync` as `WorkflowStoreConfigurationException`, with nothing sent. `HttpWorkflowStore` itself always
claims the capability.

A checkpoint or a send with a step that has a limit, a priority other than `Normal` or a fairness key goes to
`POST /store/checkpoint/limits` or `POST /store/send-messages/limits`. A server that predates them answers `404` and
queues nothing ([upgrading](limits.md#upgrading)).

Treat store keys as fully trusted: whoever holds one can write any history ([approvals](authoring-guide.md#approvals)).

## 8. Observability

**Run logs** (`Engine/WorkflowLogCaptureProvider.cs`): a worker keeps what is logged while it runs a workflow turn or
a step in the store's `IWorkflowLogStore`, so it can be read per execution. Capture is on by default;
`WorkflowWorkerOptions.CaptureLogs = false` turns it off. While it is on, the database grows with what workflows and
steps log until the instances are removed. `AddWorkflowWorker` registers the capture as a logging
provider, alias `WorkflowLogStore`, so the host's filter rules apply (`Logging:WorkflowLogStore:LogLevel:...`). A host
that clears the providers afterwards, or uses a logger factory that ignores providers, must add
`WorkflowLogCaptureProvider` itself.

- Where no logs can be kept, nothing fails and nothing is reported. Over a store without the facet nothing is captured.
  The HTTP store always offers the facet, so its worker captures; when the server cannot keep the entries (`404` or
  `501`), the store drops that append, and without sending them those of the next five minutes, then asks again.
- Everything logged meanwhile is kept, whichever component wrote it. Kept per entry: level, category, event id and name,
  the formatted message, the exception, and the step's task id and name; no scopes or structured properties. The capture
  logs no input or output of its own.
- Redaction happens before the store: a classified parameter of a `[LocalizedLoggerMessage]` method reaches every
  provider already redacted ([logging guide](../logging.md)). Exception messages are kept as they are.
- Reading logs over the REST API needs `workflow.logs.read`, which `workflow.workflows.read` does not include: grant it
  to whoever should read them, API keys included. A store-plane key reads them too.
- A workflow's lines are kept once: nothing while the body replays or while a replay only analyzes a history, and only
  after the turn's checkpoint, so a turn that runs again or a refused run again from a task leaves nothing. A batch that
  continues as new more than once records its later generations' lines against the execution it persisted.
  `context.CreateReplaySafeLogger(logger)` gives the same once-only behavior to the other sinks.
- A step's lines are kept as it writes them, those of every attempt, under the execution that scheduled it.
- Best effort: entries are appended in the background through a bounded queue, and what the store refuses or cannot keep
  up with is dropped and reported by the worker (events 1304 and 1305). A turn or step never fails or waits for it.
  Stopping the worker gently gives the queue a few seconds.
- The dispatch log scope carries `InstanceId` and `ExecutionId`, and for a step `TaskId` and `StepName`.

**Scheduler.** The scheduler of `AddWorkflowScheduler` logs, by schedule id and workflow name, the instances a round
started, the due times it skipped or missed (a warning), a start whose instance id another instance holds, a schedule it
could not evaluate and a failed store call (all three warnings), and a round that was not applied because its lease was
lost. Its log events are 1601 to 1608. No message holds the input or the tags of a schedule.

**Metrics** (`Engine/EngineMetrics.cs`): one instrument set per `Meter`, cached in a
`ConditionalWeakTable<Meter, Lazy<EngineMetrics>>` so a dispatcher and the pump it owns never publish duplicate
same-named instruments. Every instrument lives under `workflow.engine.*`:
`work_item.fetch.duration`, `work_item.active`, `work_item.abandoned`, `work_item.poisoned`, `turn.count`/`turn.duration`,
`step.count`/`step.duration`, `message.dispatched`, `lock.renewal.count`, `entity.batch.count`/`entity.batch.duration`,
`entity.operation.count`, `global_step.count` (the [global step](authoring-guide.md#global-steps-hashasync) results
computed, tagged by workflow and step name), and the gauge `instances.by_status` (where `CollectInstanceCountMetrics`
is on), which counts hidden instances too. The scheduler adds `schedule.round.count`, tagged `workflow.outcome`
(`completed`, `evaluation_failed`, `lease_lost`, or `store_failed`, which counts a failed claim too),
`schedule.start.count`, tagged `workflow.outcome` with what the store answered for a start (`created`,
`already_started` or `taken_by_another`, the last of which started nothing), and `schedule.skipped.count` and
`schedule.missed.count`; none of them is tagged with a schedule id or a workflow name, and the missed count of one round
stops at 10000. Durations are milliseconds, matching the repo's only other duration
histograms, not OpenTelemetry's seconds convention, a deliberate, documented exception to keep the repo internally consistent.

A worker whose store enforces limits also reports the gauges `limit.step.waiting` and `limit.step.admitted` and logs
events 1701 to 1703 ([metrics](limits.md#metrics)).

**Tracing** (`Engine/EngineTracing.cs`): one `ActivitySource` (`"GoldBull.Workflow.Engine"`), a span-name
vocabulary of `{operation}:{resolved-name}` (`create_workflow:*`, `workflow:*`, `step:*`, `entity:*`, plus the
unsuffixed `rewind_workflow` and `rerun_workflow`, since both target an *instance* and an instance id must never be in
a span name). `EngineTracing.StartRooted` explicitly nulls `Activity.Current` before starting a
root span: `Task.Run` flows the ambient `ExecutionContext` captured when the worker started, so on the dispatch
path `Activity.Current` is very often non-null but entirely unrelated. Without `StartRooted`, every turn with no
persisted parent context would silently attach to whatever the host happened to be doing at process start and
stay there for the process's whole life.

**The cardinality rule (stated once, enforced everywhere): an instance id or execution id is never a metric
tag.** From `EngineMetrics.cs`'s own class doc: "Neither is bounded, and a metrics backend keeps one time series
per distinct tag combination forever." It holds for every metric in the
solution, step bodies included, with no carve-out for correlation: a step runs once per execution, so the id is
unbounded wherever it is emitted, and a freshly generated GUID correlates with nothing because no other signal emits it.
`TelemetryCardinalityRuleTests` enforces it, because breaking it has no runtime signal at all. Instance and execution ids *are* span **attributes**
(`workflow.instance_id`, `workflow.execution_id`): a span is one operation, not a pre-aggregated series, so it
carries no cardinality budget to protect.

Workflow/step/entity **name** tags obey a second-order form of the same rule: a name only becomes a tag once the
registration catalog has *resolved* it. Every pre-resolution branch (a discarded batch, a rewind, an
unregistered step, a malformed entity id) tags `EngineMetrics.UNRESOLVED_NAME` instead, because an unresolvable
name is a free-form caller string whose work item is typically abandoned and refetched, so an unbounded name
would mint a permanent new series that never stops receiving points.

**Health.** `AddWorkflowWorkerHealthCheck` (`WorkflowHealthCheckExtensions.cs`) registers a check that reports
`Unhealthy` when the registered `WorkflowWorker`'s `IsRunning` is `false`. This is liveness only; it says nothing about
whether the worker's store is reachable. Built on the plain `Microsoft.Extensions.Diagnostics.HealthChecks` NuGet
package rather than the ASP.NET Core shared framework `Workflow.Api`'s own `AddWorkflowStoreHealthCheck` relies on,
so a non-web, worker-only host can use it without referencing `Workflow.Api` or ASP.NET Core at all.

## 9. The in-memory store

`GoldBull.Workflow.Store.InMemory` keeps everything in the memory of the process. It is for demos, tests and local
development without a database. It is **not for production**: all data is lost when the process ends, and only one
process can use it.

```csharp
using GoldBull.Workflow.Store;

builder.Services.AddInMemoryWorkflowStore(options => options.HubName = "default");
```

Every store registered in one service provider works on the same data, kept apart by hub. A client, a worker and the
REST API that are to see the same workflows therefore have to be in the same service provider. For several hubs, pass
`serviceKey`. The store takes its time from a registered `TimeProvider`, or from the system clock without one.

It implements every facet of §5 that the PostgreSQL provider implements. It has no API key store.

| Option | Default | What it sets |
|---|---|---|
| `HubName` | required | The task hub the store instance is bound to. |
| `LeaseDuration` | 2 minutes | How long a claim lasts without a renewal before another worker may take the work over. |
| `WorkerRetention` | 1 day | How long a silent worker stays listed before a maintenance round removes it. |

Where it differs from the PostgreSQL provider:

- **Disposal.** The store is `IAsyncDisposable` only. Dispose the service provider that holds it with `DisposeAsync`
  (`await using`); a synchronous `Dispose` throws an `InvalidOperationException` once the store has been resolved.
- **Claims.** One workflow or entity claim delivers every due message. It is not bounded to 100, and there is no
  `MaxMessagesPerClaim` option.
- **Comparisons.** Ids and workflow names are compared and ordered ordinally, so they are case-sensitive and can sort
  differently from a database collation.
- **Maintenance.** A round removes silent workers only. Finished instances are not expired by age: they stay, and use
  memory, until they are purged or the process ends. `WorkflowStoreMaintenanceOptions.TerminalRetention` (§5) purges
  them.
