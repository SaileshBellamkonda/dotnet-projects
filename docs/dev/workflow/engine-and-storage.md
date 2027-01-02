# Workflow Engine and Storage

> **Scope**: How the workflow engine executes and persists work: the three dispatch loops in
> `src/workflow/Workflow/Engine/`, the deterministic-replay model, durable entities, the `IWorkflowStore` SPI
> (`src/workflow/Abstractions/Store/`), and its two storage providers: PostgreSQL (`src/workflow/Store/PostgreSQL/`,
> `database/postgresql/workflow/`) and the HTTP passthrough (`src/workflow/Store/Http/`). Not covered here:
> authoring workflows/steps/entities from a consumer's point of view (`docs/guide/workflow/authoring-guide.md`), the
> REST API and its clients (`docs/guide/workflow/rest-api-and-clients.md`), or the Blazor screens
> (`docs/guide/ui/workflow-screens.md`).

## Table of Contents
1. [Overview](#1-overview)
2. [Dispatch model](#2-dispatch-model)
3. [Determinism and replay](#3-determinism-and-replay)
4. [Entities](#4-entities)
5. [The IWorkflowStore SPI](#5-the-iworkflowstore-spi)
6. [The PostgreSQL provider](#6-the-postgresql-provider)
7. [The HTTP store provider](#7-the-http-store-provider)
8. [Observability](#8-observability)
9. [Related docs](#9-related-docs)

## 1. Overview

Three independent dispatch loops drive the engine, one per unit of work:

| Dispatcher | File | Claims | Unit of work |
|---|---|---|---|
| `WorkflowDispatcher` | `Engine/WorkflowDispatcher.cs` | Workflow instances | One turn: replay history, run new events through the workflow body, translate its actions into messages/history |
| `StepDispatcher` | `Engine/StepDispatcher.cs` | Step invocation messages | One step call: no replay, one request in, one response event out |
| `EntityDispatcher` | `Engine/EntityDispatcher.cs` | Entity instances (a disjoint claim pool) | One batch: a sequential fold of claimed operations over an entity's state |

All three are thin façades over the shared `WorkItemPump<T>` (`Engine/WorkItemPump.cs`), a concurrency-gated
fetch/dispatch loop with no knowledge of workflows, steps, or entities. Each dispatcher supplies `WorkItemPump<T>`
typed `fetch`/`process` delegates; the pump owns the semaphore-gated concurrency, the multiple-independent-loops
option (`DispatcherCount`), backoff on fetch/process failure, and graceful drain on stop. Backoff is scoped per
dispatch loop (`LoopBackoff`, `Engine/LoopBackoff.cs`): one exponentially-growing delay per loop, capped at
`MaxBackoff` and reset on a success, so a struggling loop never throttles a healthy loop's own fetch rate; this
is separate from the per-item backoff a poisoned claim gets on abandon (`WorkflowStoreBinding.ComputeRetryDelay`,
§5). `WorkflowStoreBinding` (`Engine/WorkflowStoreBinding.cs`) is where the dispatchers' live, in-memory types
(`WorkflowWorkItem`, `WorkflowAction`, `WorkflowReplayState`) meet `IWorkflowStore`'s serialized-envelope world,
always in the fixed wire format, never through the pluggable payload serializer (see §2 and §5).

These three classes are independently designed against the engine's own `IWorkflowStore` SPI (the repo's own
overlap ceiling: under 10% code overlap with `DurableTask.Core`, names included).

## 2. Dispatch model

Every dispatched batch, workflow or entity, goes through the same four stages: **claim → replay/reconcile →
execute new work → checkpoint**. The four stages commit as one atomic act. A batch that discards does so cleanly (its
messages are still consumed so they are not redelivered forever), and a batch that produces new work produces it durably
in the same checkpoint as the history that decided to produce it.

### Workflow turns

`WorkflowDispatcher.ProcessBatchAsync` is the whole turn:

1. **Claim.** `WorkflowStoreBinding.FetchWorkflowAsync` calls
   `IWorkflowStore.TryClaimWorkflowAsync`, then fetches history for the claim's *own* execution id, never
   "whatever the instance's current execution is," which would race a continue-as-new committed between the claim
   and the read. Persisted history becomes `WorkflowReplayState.PastEvents`; the claim's messages become
   `NewMessages`, not yet folded into history.
2. **Reconcile.** `WorkflowDispatcher.Reconcile` walks the claimed messages against
   its drop rules (DR-0 through DR-8) before any replay runs: a message with no instance id is a hard failure
   (DR-0); corrupt replayed history or a stale message for a purged instance abandons the whole batch
   (DR-1/DR-2); a rewind arriving alongside other messages at a terminal instance abandons the batch (DR-3),
   unless that instance is `Failed` (see rewind below; a `Suspended` instance is not terminal); a
   duplicate genesis event, a message carrying a different execution id (except a result a rewound execution is
   still owed, see rewind below), or an already-applied rewind
   self-trigger are silently dropped or skipped (DR-4/DR-5/DR-6). Surviving messages' events are appended to the
   replay state. The store delivers a new instance's `ExecutionStarted` message first, and the dispatcher also
   copes when it does not: while the replay state holds only the marker the turn just added, a batch whose first
   `ExecutionStarted` message is not first is walked with that message moved to the front and the rest in claim
   order, so a message that was queued ahead of the start (a send that raced the instance's creation) is applied
   after it instead of making DR-2 discard the batch with the start in it. The list the claim carried is not
   changed, and nothing moves for an instance that has history or for a batch with no `ExecutionStarted` message
   (the stale response DR-2 exists for). The move reaches only the batch the store claimed: a start behind more
   messages than one claim holds (`P_MAX_MESSAGES`) is not in it.
3. **Replay + execute new work.** `WorkflowReplayExecutor.Execute` drives the
   workflow body through past events (`isReplaying: true`) and then new events (`isReplaying: false`), and
   returns the `WorkflowAction`s this turn genuinely produced (§3). User middleware
   (`WorkflowDispatcher.Use`/`DispatchPipeline`) wraps this call once per generation; see the continue-as-new
   note below.
4. **Translate + checkpoint.** Each action (`ScheduleStepAction`, `CreateTimerAction`, `CreateSubWorkflowAction`,
   `SendEventAction`, `CallEntityAction`, `LockEntitiesAction`, `ReleaseEntityLocksAction`,
   `RequestApprovalAction`, `CancelApprovalAction`,
   `CompleteWorkflowAction`) becomes both a new history event and, where applicable, an outbound
   `WorkflowMessage`. `WorkflowStoreBinding.CheckpointAsync` builds a
   `WorkflowStoreCheckpoint` and calls `IWorkflowStore.CheckpointWorkflowAsync`, the one all-or-nothing act (§5).

**Continue-as-new is handled in-process, not via re-dispatch.** `ProcessBatchAsync`'s `do`/`while` loop
re-executes the workflow body against a freshly seeded `WorkflowReplayState` for each generation the batch
chains through, up to `MaxContinueAsNewChainLength` (default 100), and checkpoints only once at the end. This is
a deliberate bound, documented in `WorkflowDispatcher`'s own `MaxContinueAsNewChainLength` XML doc: an uncapped,
no-await continue-as-new loop would spin indefinitely within one call, holding its work item's lease alive the
whole time and never returning to the pump. Once the cap is hit, the generation that asked for one more continuation is
checkpointed `Failed` instead.

**Rewind is special-cased before the main loop.** `isRewinding` is computed from the pre-batch status (a rewind
runs no turn of the workflow); `WorkflowDispatcher.TranslateRewind` rewrites a terminal execution's
surviving history (stripping the failed tasks that stopped the run, and their pairing schedule events) into a brand-new
execution, mints a self-trigger message, and cascades an `ExecutionRewound` message to each sub-workflow it runs again.
`NewGuid` keeps returning the values of the execution that was rewound.

Only what stopped the run runs again. A failed step or sub-workflow the workflow handled stays in history, so replay
takes the same path. Handled means that something recorded came of the failure: a compensation, the next step, a timer,
a message, a withdrawn approval. History does not say what came of what, so the dispatcher replays the body with the
failure left out and sees whether the recorded work is still asked for, on the same event
(`RewindFailureAnalysis`). This happens only when history records work after a failure; the replays act on nothing the
body asks for, run inside the middleware pipeline, and need the registered workflow. What follows from the rule:

- A failure nothing recorded came of runs again: one that ended the run, each unhandled failure of parallel branches
  (including a branch that failed while another went on to new work), and one the body caught before failing itself
  without recording anything in between.
- Replay cannot tell a failure a parallel branch caught and then recorded nothing about from one that ended that branch,
  so it runs again too.
- A failure the workflow compensated and then rethrew stays, because successful work never runs again. With nothing
  else to run, the new execution fails as the old one did; run it again from the failed task instead (below).
- A step that failed inside a critical section stays for the same reason, its release having been recorded because of
  the failure. Only running it again from a task before the section runs it.
- A compensation that itself failed runs again, and the failure it compensated for stays.
- When history does not replay with the registered workflow (its code changed) but does once every failed task is left
  out, they all run again. When it does not replay either way, or replaying it throws, every failure with work recorded
  after it is kept and event 1212 is logged.

A failed entity call is never run again by a rewind. An attempt the workflow answered with a delay timer and then made
again stays too: its delay replays as it happened, and only the attempt nothing followed can run again
(`WorkflowDispatcher.FindRetriedTaskIds`). A retry delay records the attempt it follows
(`TimerCreatedRecord.RetryAttempt`); history recorded without it is read by its shape. Replaying the
`ExecutionRewound` record then starts again the budget of every retry loop with such a delay, so the call gets its full
number of attempts; without the number it keeps the one attempt left. A worker that predates the property replays a
history written after such a restart differently and rejects it, so upgrade all workers together.
A suspended instance can be rewound too: its new execution starts suspended and gets no
self-trigger, which would be read there as another rewind; a resume wakes it. A queued timer is addressed to the
execution that created it, so the rewind queues every timer history has not seen fire again for the new execution;
reconciliation drops the old message as stale (DR-5).
Whatever reached a `Failed` instance after it failed is claimed with the rewind: DR-3 does not apply, a task result
or external event is appended and so carried into the new execution, and a fired timer (queued again as above), a
terminate, a suspend, a resume or an approval decision is consumed without being appended (DR-7). A suspended
instance is not finished, so DR-3 does not apply to it either: everything claimed with its rewind is appended and
carried into the new execution, except that a terminate wins, ending the instance in an ordinary turn with no rewind.
A task still
outstanding at the rewind is not issued again. Its result is addressed to the execution that asked, so the rewind
lists that execution in the new execution's `ExecutionStartedRecord.RewoundFromExecutionIds`, and DR-5 takes a step,
sub-workflow, entity-call or lock-grant result addressed to a listed execution. Continue-as-new does not copy the
list. A worker that predates the property still drops such a result. Approvals are the exception: the rewind asks
again in place, under the same sequence number with a new approval id and expiry, for one nobody had decided and for
one that timed out, and a decision on the old request is dropped, never applied. A timeout counts as a failure; an
approval granted or denied is a successful result, kept with its reason and never asked again, so a workflow that
failed because of a denial fails the same way after the rewind. A timeout after which the workflow recorded work the
rewind keeps stands, whether that work was its response to the timeout, a success further on or a failure it handled:
replaying it needs the timeout. Such an instance, rewound, runs on from it. A timeout followed only by work that is run
again is asked again. A decided approval's row stays as decided in the store, and the new
request is a new row.

**Running again from a task is the other way back.** `IWorkflowClient.RerunFromAsync(instanceId,
expectedExecutionId, sequenceNumber, reason)` picks, in a `Completed`, `Failed` or `Terminated` execution, the record
that scheduled a step, sub-workflow, entity call or approval. A history has no dependency graph, so "after" is judged by
turns: the picked task and everything recorded in a later turn run again, side effects included; tasks recorded in the
same turn or an earlier one keep their results, whenever those arrived. That includes the later steps of a parallel
branch, and a task a rewind or an earlier run recorded again counts from the turn that recorded it again.
`WorkflowRerunPlanner` holds the rule; the client, which answers the caller, and the dispatcher both apply it.
`IWorkflowClient.PlanRerunAsync` returns the client's plan, or why it refuses, without sending anything.

The new execution's history is the old one up to the end of the picked turn without the picked task, then one turn made
of an `ExecutionRerunRecord` and what the kept part is still owed: results of kept tasks, decisions of kept approvals,
and every external event that arrived later. The dispatcher runs that turn at once and commits it only if the registered
workflow replays the kept history and asks for the picked task again. Also:

- Kept timers that history has not seen fire there are set again, for the time they had left when the picked task was
  asked for; the execution deadline keeps its instant. History keeps the original instants.
- A kept approval nobody decided is asked for again, and so, in a failed or terminated execution, is a kept task that
  never got a result. A child workflow it started before is left as it is.
- A lock taken only after the kept part and never left is released.
- Retry loops get their budget back, as after a rewind.
- `NewGuid` keeps deriving from the original execution (`ExecutionStartedRecord.GuidSeed`), so a step run again receives
  the identifiers it received before. A `GetVersion` key first asked for after the point is pinned afresh.
- Task ids are used again, so a result addressed to an earlier execution is dropped.

A request is refused, and the execution left as it was, when the instance is unknown, has moved on to another execution
or is not finished; is a durable entity or a sub-workflow; the sequence number names no task; the task was recorded by
the turn that ended the execution, or while it was suspended; a critical section entered before the point is not left
before it; a sub-workflow that would run again was given its instance id by the workflow; the execution deadline has
passed; the workflow no longer replays the kept history; the store keeps no approvals and one would be asked; the store
cannot revive a finished instance for the request; or processing the request kept failing. The client throws
`WorkflowRerunRefusedException`; a refusal found only when the request is applied is logged by the worker. Whatever else
that batch claimed is still recorded in history, but the checkpoint publishes no state, so what the execution published,
custom status included, stays.

The request revives its instance with a flag of its own, `WorkflowOutboundMessage.RevivesForRerun`, which reaches
`Completed`, `Failed` and `Terminated` instances; a rewind keeps `RevivesTerminalInstance`, which reaches `Failed` ones
only. A store says it honors the new flag through `IWorkflowMessageTransport.CanReviveForRerun`, `false` unless it says
otherwise, and the client refuses the request before sending anything to a store that does not (§5). The HTTP store
cannot know until it sends: against a server that predates running again the send throws
`WorkflowStoreConfigurationException`, with nothing queued (§7). A worker that predates the operation cannot read the
request or the history it creates: apply the schema, then deploy the API, then all workers, before the first run again.

**Approvals behave like timers.** `WorkflowRunContext.RequestApproval(groupName, description, timeout,
cancellationToken)` records an `ApprovalRequestedRecord` and the checkpoint carries the approval to open
(`WorkflowStoreCheckpoint.Approvals`), with a delayed `ApprovalResolvedRecord{TimeOut}` message: the engine alone
times an approval out, at its expiry. The decision is matched by
sequence number and then approval id. An open approval holds completion (returning, failing from the body, or
continuing as new) until it is decided or its token is canceled; a canceled one is recorded
(`ApprovalCanceledRecord`) and closed. An execution that ends by any route closes what it still has open, and a
suspended one keeps it. Only a store with the `IWorkflowApprovalStore` facet (§5) can keep one: on any other, the
turn that would open it fails the workflow, not retriably, and sends nothing else it decided
(`WorkflowDispatcher.SupportsApprovals`). `WorkflowStoreBinding.CheckpointAsync` also refuses such a checkpoint with
a `WorkflowStoreConfigurationException`, which covers a rewind asking again and a hand-wired dispatcher.

**The hidden flag travels with the instance.** `CreateSubWorkflowAction.IsHidden` (from `SubWorkflowOptions`) goes into
the `SubWorkflowCreatedRecord` and into the child's `ExecutionStartedRecord`, which is where the flag lives from then on:
`WorkflowReplayState.IsHidden` reads it, continue-as-new, a rewind and a run again from a task copy it into the next
execution's record, and the binding puts it in the snapshot and in a new instance's bootstrap or create request. The
PostgreSQL provider keeps it in `workflow.instances.is_hidden` (store members:
[store and observability](../../guide/workflow/store-and-observability.md#5-the-iworkflowstore-spi)) and copies it into
`workflow.executions.is_hidden` with every execution row it writes. Lists, counts, trends and recent runs filter on the
execution's copy: the partial indexes of the visible executions can serve them, and a run keeps its own flag after its
instance ID is replaced. Those routines need `plan_cache_mode = force_custom_plan`, since a generic plan cannot prove the
indexes' predicate. Both records leave
the property out of the wire form when it is `false`, so a history written without it replays and reads as visible, and
replay does not compare the flag of a call with the record. The worker's instance-count gauge asks for hidden instances
too. Because the default of a query leaves rows out, a test of such a default asserts both sides: what is left out, and
that asking for it returns it.

**The parent travels with the bootstrap.** The dispatcher puts the parent on the child's `ExecutionStartedRecord`
(`Parent`), and `WorkflowStoreBinding.BuildBootstrap` copies it to `WorkflowInstanceBootstrap.Parent`; an entity's
bootstrap has none. `SP_SEND_MESSAGES` and `SP_CHECKPOINT_WORKFLOW` take it as three parallel arrays (instance id,
execution id, task id) and write the three `parent_*` columns of the execution row they create, so a child reports its
parent, and is listed by `fn_get_child_workflows`, from its creation rather than from its first turn. Each array is read
on its own: a shorter one gives NULL for the elements it lacks. A target that already exists keeps what it has. The first
checkpoint of the child replaces the parent while its execution is still `Pending` and the checkpoint names a parent
instance, all three columns together; afterwards a column is only filled when still NULL, so a later checkpoint changes
nothing. A store of your own has to write the parent with the instance, as the conformance kit asserts.

Entities get the same treatment: `workflow.executions.is_entity` is a stored generated column, `instance_id LIKE '@%@%'`,
the expression of `workflow.instances.is_entity`, and the partitions inherit it. `idx_executions_listing_visible` holds
`NOT is_hidden AND NOT is_entity` only, so the newest-first default list (`fn_query_workflows` with
`p_exclude_entities`) does not read through the entity executions, which pile up one per committed batch. That list,
`fn_count_workflows` and `fn_get_workflow_trend` filter on the execution's own `is_entity`; filtering on the instance's
would leave the planner unable to prove the predicate. `fn_get_recent_runs` and its index are unchanged. The cost: a list
that includes entities and leaves hidden instances out cannot use that index and can read past hidden executions. A
database built before this column existed (schema 2.23.0 or earlier) is kept as it is by `CREATE TABLE IF NOT EXISTS`
and lacks the column, so the script stops at the listing index and the replaced list routines fail at their first call:
rebuild such a database, there is no migration
([database setup](../../guide/database-setup.md)).

**What a workflow waits for is published, not recorded.** Once the body of a turn has run, the dispatcher takes the
names of its unanswered `ReceiveEvent` calls from the replay context and the checkpoint carries them
(`WorkflowCheckpointRequest.PendingEvents`, then `WorkflowSnapshot.PendingEvents`). No history record or action is
added, so histories and replay are what they were, and the replays that only analyze a history for a rewind publish
nothing.

- One entry per name, ignoring case, in name order. A wait made through `OnEvent` is not seen. A receive the body
  stopped awaiting without canceling it, such as the loser of a `Task.WhenAny`, stays listed: it would still take the
  next event of that name. A suspended instance lists what it was waiting for.
- Empty means no event is awaited. A finished execution always publishes that, whatever receives it left unanswered,
  and so does a superseded one.
- `null` means not known: before the first turn; after a rewind, which runs no turn, until the new execution's first;
  after a turn on a worker that predates this, whose checkpoint clears what an earlier one published; when a middleware
  component did not run the body; for an entity; and in query results.

### Steps

`StepDispatcher.DispatchAsync` has no replay at all: a step is stateless from the
engine's point of view. Claim → resolve the registered `StepDefinition` from the catalog (deliberately *inside*
the pipeline's terminal stage, so an unregistered name becomes an observable `StepFailedRecord` rather than a
work item abandoned and retried forever) → run it once through user middleware → produce exactly one response
event (`StepCompletedRecord`/`StepFailedRecord`), addressed back to the scheduling instance and delivered as an
ordinary workflow message the next workflow turn will reconcile and replay against.

A retry is not visible to the dispatcher: it is the workflow scheduling the step again. So that history can tell
attempts apart, a step scheduled inside a retried call records which attempt it belongs to
(`StepScheduledRecord.Attempt`, from one; absent outside a retry). Replay does not compare it, so histories written
without it replay unchanged.

The class's own `<remarks>` document a four-branch exception taxonomy that is genuinely observable to middleware:
a generic exception is caught *inside* the terminal stage (middleware sees a normal return with the failure
already recorded); `StepFailureException` propagates *through* the whole middleware chain before being caught
(the one failure a step can deliberately surface to middleware); anything else escaping the pipeline propagates
to the pump, which abandons the work item for retry; `WorkAbortedException` also propagates but means "this work
was not performed" rather than "this work failed," and is logged as routine.

### Entities

`EntityDispatcher.ProcessBatchAsync` is structurally the simplest of the three: no
replay, no history to reconcile against, no awaited tasks: a batch is a straight sequential fold over the
claimed messages against one `EntityDefinition` instance. See §4.

### Poison handling

Every dispatcher and `WorkflowStoreBinding` share one `MaxDeliveryAttempts` knob (default ten; zero disables it),
read from `WorkflowWorkItem`/`StepWorkItem.DequeueCount`, the same consecutive-failure streak §5 and §6
describe, reset by a successful checkpoint. Below the ceiling, a failure still just backs off and retries
(`ComputeRetryDelay`, §1); once `DequeueCount` exceeds the ceiling (attempt Max+1), it is failed outright instead
of retried forever, with the same threshold across all three dispatchers, so the same configured value means the
same number of attempts everywhere:

- **Workflows.** `WorkflowDispatcher.PoisonAsync` fires only after a real failed attempt: the catch around the
  turn loop classifies the exception via `ShouldPoisonAfterFailure`, which excludes a lease loss and a
  store-configuration/transient exception (those never resolve by failing the workflow, only by fixing the
  store), deliberately, since a high `DequeueCount` alone, with no exception object to classify, cannot tell a
  genuine crash loop apart from a recovering store outage. A claim already past the ceiling still gets one real
  attempt at the body before any poison decision; the only cost is one avoidable-but-harmless extra attempt in a
  true crash loop. Poisoning appends an `ExecutionCompletedRecord{Failed}` (synthesizing a placeholder
  `ExecutionStartedRecord` first if history somehow has none yet), notifies a waiting parent, and checkpoints
  through the ordinary path, so every claimed message is still consumed automatically. The instance stays
  rewindable; this is a normal terminal completion, not a purge.
- **Steps.** `StepDispatcher.ProcessAsync` checks the ceiling before calling `DispatchAsync` at all, responding
  with a non-retriable `StepFailedRecord` (`FailureDetails.IsNonRetriable = true`) without ever running the step.
- **Entities.** An unregistered entity name is retried (thrown as `WorkAbortedException`, letting the pump
  abandon it with a growing delay) below the ceiling, then parked once `DequeueCount` exceeds it. It is safe to retry
  at all only because abandon now holds a claim back by a delay instead of resetting its visibility to the
  oldest pending message (§1).
  Parking (also used when the entity cannot be constructed) consumes the batch, fails its calls and lock requests,
  and applies its lock releases. Nothing sends a release again, so a dropped one would leave the entity locked for
  good. A batch that releases the lock commits a new execution with the state carried over unread and no lock; any
  other parked batch publishes no state, so the entity keeps the custom status that says it exists and who holds its
  lock (§4).
- **Unreadable claims (the binding).** `WorkflowStoreBinding.FetchWorkflowAsync`/`FetchStepAsync` distinguish a
  store failure fetching history (always retries, since retrying might fix it) from a deserialize failure on an
  already-successful claim (poison-eligible, since retrying never will). At the ceiling, a workflow-kind claim reads
  the execution's published state (a failed read abandons the claim for another try). An execution still going is
  failed directly at the store level (`PublishUnreadableClaimAsFailedAsync`; no `WorkflowReplayState` exists to
  route through the ordinary checkpoint path, so it writes no new history and a placeholder `Name`, relying on
  `SP_CHECKPOINT_WORKFLOW` leaving an already-persisted execution's real name, input and parent linkage alone, and
  carries the published custom status and tags over). A finished execution, claimed to rewind it or run it again,
  keeps its status and output: the claim is discarded, as an entity-kind claim is (`DiscardUnreadableClaimAsync`,
  the same shape as an ordinary DR-1/DR-2 discard checkpoint; entities have no user-facing Failed status to
  publish). One entity case is not discarded outright: when the history reads and the claim holds lock releases that
  do too, the entity dispatcher gets a work item with only those releases, applies them and consumes the whole claim.
  When the history itself cannot be read, the releases are discarded with the rest and the lock stays, since keeping
  them queued would repeat the claim forever.
- An unreadable step claim is abandoned and rethrown below `MaxDeliveryAttempts`. At the limit the binding reads the
  step's event id from the message as plain JSON and completes the claim with a non-retriable `StepFailedRecord`
  (failure property `phase` = `fetch`), addressed to the instance and execution of the claim: the store queues a step
  under the instance and execution whose checkpoint scheduled it. When the event id cannot be read either, no response
  would match a step, so the message is held back for `RetryDelayMax` and logged as an error each time it comes round.
  `MaxDeliveryAttempts` of 0 keeps abandoning without end.

Every path records the shared `workflow.engine.work_item.poisoned` counter (§8), tagged by dispatcher only.

### Step name prefixes

`IWorkflowWorkerBuilder.AddStepPrefix` registers a step for every name that starts with a prefix.
`RegisteredInstanceCatalog` answers an exact name and version first, else the longest matching prefix, whatever the
version. Metrics and spans are tagged with the prefix, not the scheduled name, which is caller text.

The prefix `RestPublished/` (`WorkflowPublishedSteps.PREFIX`, also after a service key) is reserved: it cannot be an
exact step. A scheduled step under it that the worker cannot resolve is abandoned instead of failed, so nothing is
recorded and another worker of the hub can take it. `StepDispatcher` allows it 300 deliveries, about a day with the
default backoff, then poisons it with the reason.

A worker's registration also lists the steps of every `IWorkflowStepCatalogSource`, which
`AddStepCatalogSource` adds, so published connectors reach the step catalogue without a restart.

### Worker registry publishing

A worker whose store implements `IWorkflowWorkerRegistry` registers itself when it starts, sends a heartbeat every
`HeartbeatInterval` (30 seconds by default), registers again when the heartbeat says the registry no longer knows it,
and removes itself when it stops. It is best effort throughout: a failure is logged once until a call succeeds again and
never stops dispatch. `PublishRegistry` turns it off, and `WorkerId` (host name, process id and a random suffix by
default) is what it is listed under, so whoever can list workers learns host names.

A registration lists the worker's workflows, entities and steps. A step is listed when it was registered from an
annotated interface method or described with `IWorkflowWorkerBuilder.DescribeStep`. A workflow carries an input schema
when it was registered from its annotation and derives from `WorkflowBase<TInput, TResult>`. Schemas are derived only
under the default payload serializer: under any other one they could not be trusted to describe what that serializer
reads. `DescribeDefinition` and `DescribeStep` state what to publish, and naming a definition or a step the worker does
not register fails when the worker is built. `WorkflowWorkerRegistryLimits` bounds a registration; the worker cuts its
own to fit and logs what it leaves out, and the store plane refuses one that does not fit.

### Cancellation

`WorkItemPump<T>` carries a generation-scoped abort token (`_abortSource`), separate from the
shutdown token that merely stops fetching new work. It is cancelled on a forced `StopAsync`, on a graceful
`StopAsync` whose in-flight work outran `GracefulStopTimeout` or the caller's own token (`DrainAsync`), and threaded into every in-flight `process` call. `ProcessWorkItemAsync` treats an `OperationCanceledException` the abort token itself caused as neither success nor
failure: the item is **released**, not abandoned, and no backoff penalty applies, since an abort means "told to stop,"
not "this work failed."

A graceful `StopAsync` also waits for the dispatch loops themselves to exit, and counts an in-flight item until its
abandon and release hooks have run (not just until processing ends), so a `Dispose` right after it never finds
either still unwinding. The wait for the loops runs alongside the drain and shares its `GracefulStopTimeout` and
caller token, so a stop never lasts longer than `GracefulStopTimeout`; a loop whose `fetch` ignores the shutdown
token, or a hook that hangs, is given up on when it runs out, though it can hold an otherwise idle stop for all of
it. A forced `StopAsync` returns without waiting for loops or work items, so a loop or item
may still be unwinding when the pump is disposed (or restarted): both release their concurrency slot through a
helper that ignores a gate disposed meanwhile, rather than faulting: a faulted work item would skip its release
and abandon hooks, and a faulted loop would log a critical failure for an ordinary shutdown.

`LockRenewalLoop.StartIfNeeded` accepts an optional `onLeaseLost` callback, invoked at
most once by `RunUntilCancelledAsync` when a renewal declares a `LeaseLostException`
outright, or when a renewal keeps failing for any other reason once the lock's own expiry has already passed (at
that point another worker may already hold the claim, so retrying is indistinguishable from racing it). Either way
the loop records `RENEWAL_LOST` and stops, unlike an ordinary `RENEWAL_FAILED`, which keeps retrying.

The `ProcessAsync` of each of the three dispatchers
links the pump's abort token with a dispatcher-private `leaseLostSource`, wiring `onLeaseLost: leaseLostSource.Cancel`
into its renewal loop and threading the *linked* token into processing. After catching an
`OperationCanceledException` from that combined token, checking `leaseLostSource.IsCancellationRequested` tells the
two causes apart without the pump or the renewal loop needing to say why:

- **Workflows and entities** rethrow a lease loss as `LeaseLostException`, a real exception, not a plain
  cancellation, so the pump backs off from it exactly as any other processing failure would, except that
  `WorkflowStoreBinding.ComputeBackoffSeconds` (§1) special-cases `LeaseLostException` back to zero delay (someone
  else already owns the claim; there is nothing to wait out). A plain abort propagates unwrapped, so
  `ProcessWorkItemAsync`'s abort-vs-failure distinction still applies. `WorkflowDispatcher.ProcessBatchAsync` also
  calls `ThrowIfCancellationRequested` once per continue-as-new generation and immediately before every checkpoint,
  so a lease already lost mid-chain stops the chain rather than racing whoever now owns it;
  `EntityDispatcher.ProcessBatchAsync` does the same once per operation in its fold and before its own checkpoint.
- **Steps** treat an abort and a lease loss identically, both becoming `WorkAbortedException`: a step already has
  one unified "not performed" path (the taxonomy's Branch 4 in §2's Steps section above), so there is no separate
  backoff behavior to preserve by telling the two apart. `RunStepAsync` rethrows an `OperationCanceledException`
  from its token as `WorkAbortedException` before it can be mistaken for a genuine step failure.

Step authors observe the same token cooperatively: `StepRunContext.CancellationToken` carries the dispatcher's
combined token into `MethodStep.PrepareParameters`, which binds it to any `CancellationToken`-typed step parameter. The
step-client proxy still strips token-typed arguments before
scheduling (`StepClientProxy.Invoke`): a step runs in another turn entirely, where the *caller's* token has no
meaning; only the token the *dispatcher* injects at run time is real.

## 3. Determinism and replay

Every dispatch, even the very first turn after a process restart, re-derives a workflow's entire in-memory state
(open tasks, pending actions, suspension state, the GUID call counter) from scratch, by re-running the
workflow body function against its full persisted history plus whatever new events this batch delivers. There is
no other "resume point." This is why the workflow body must be a pure, side-effect-free function of its history.

**Replay is single-threaded and deterministic by construction.** `WorkflowReplayExecutor.Execute`
pins a `ReplaySynchronizationContext` over a private `InlineTaskScheduler` for the whole call
(set up by `WorkflowReplayExecutor`): every `await` continuation inside the workflow body resumes synchronously,
inline, on the thread driving replay, never on the thread pool. Past events are processed first
(`isReplaying: true`), then new events (`isReplaying: false`), through the identical `ProcessEvent` switch
(in `WorkflowReplayExecutor.Execute`) either way, so the workflow body cannot itself distinguish the two passes except
through `WorkflowRunContext.IsReplaying`.

**Effects only ever happen through a recorded action, never directly.** `ScheduleStep`, `CreateSubWorkflow`,
`CreateTimer`, `CallEntity`, `LockEntities`, `SendEvent`, `RequestApproval` (`ReplayWorkflowRunContext.Scheduling.cs` and `ReplayWorkflowRunContext.Operations.cs`) each record a
`WorkflowAction` at the next sequence number (a [global step](#global-steps), which has no effect to record, excepted)
and return a `Task` the workflow body awaits. A step is never
actually invoked a second time on replay; only its already-recorded response event is threaded back in via
`HandleStepCompletedEvent`/`HandleStepFailedEvent`. This is the mechanism that makes replay safe to run
repeatedly: nothing on the replay path performs I/O, reads the wall clock, or generates randomness directly.

**Non-determinism is detected.** Each `Handle*Event` method on
`ReplayWorkflowRunContext` (`ReplayWorkflowRunContext.History.cs`: `HandleStepScheduledEvent`, `HandleTimerCreatedEvent`, `HandleSubWorkflowCreatedEvent`,
`HandleEventSentEvent`, `HandleEntityLockRequestedEvent`, `HandleEntityCallScheduledEvent`, ...) looks up the
pending action *this* replay produced at the same sequence number and throws `NonDeterministicWorkflowException`
if it is missing or doesn't match in kind or name (the signature of workflow code that changed after an instance
had already started running). `WorkflowReplayExecutor.Execute` catches that exception and calls
`_context.FailWorkflow` rather than letting it escape to the dispatcher, so a
non-deterministic workflow is checkpointed `Failed` (an observable, terminal outcome) instead of corrupting
history further or hanging the work item in an abandon/retry loop forever.

**`GetVersion` holds a sequence number too.** The call that first pins a key takes one and records it
(`VersionRecordedRecord.ConsumesTaskId`), and the first call for that key in every later replay takes one again, so
everything scheduled after it keeps its number. A record persisted without the flag counts as having taken one only
if its own turn scheduled something after it. In both cases a scheduled record carrying that number overrides it:
the history already moved on without it (`WorkflowReplayExecutor.PreScanVersionKeysOwedTaskId`).

**Two values the engine derives instead of reading live**, both determinism-critical:
- `ReplayWorkflowRunContext.NewGuid()` derives from a fixed namespace GUID, the execution id (for a rewind and a
  run again from a task, the original execution's: see §2; continue-as-new starts new values), and a per-execution call
  counter via `NameBasedGuid`: the Nth call within one execution always yields the same value on every replay.
  `Guid.NewGuid()` is never called from workflow code's path.
- `CurrentUtcDateTime` is sourced from the `TurnStartedRecord` marker the dispatcher stamps once per generation
  (`ProcessEvent`'s `TurnStarted` case), never read live from
  `DateTime.UtcNow`.

### Global steps

A step call whose name starts with `WorkflowGlobalSteps.PREFIX` is answered by `ReplayWorkflowRunContext` itself. It
takes a task id like any call, but produces no action, record or message. What an author can rely on is in the
[authoring guide](../../guide/workflow/authoring-guide.md#global-steps-hashasync); this is how it works.

- **Storage.** A computed value is an entry (`GlobalStepResult`: task id, step, call name, result) in
  `TurnStartedRecord.GlobalResults` of the turn that computed it, so it is part of that turn's checkpoint. The
  dispatcher sets it only on the record the running turn added (`RecordGlobalResults`): the older records are stored
  already. The store sees an ordinary history record; the schema and the store contract know nothing of global steps.
- **Replay.** `WorkflowReplayExecutor` collects the entries of every turn record before the body runs
  (`PreScanGlobalResults`), because a value computed late, by changed code or after a rewind dropped it, lies on a turn
  record later than the point of the call. A call is matched by task id, step and call name, the last two ordinally.
  Without an entry it computes, unless history records a task under its id (`RewindFailureAnalysis.IsRecordedWork`).
- **Mismatch.** Another step or name at the id, a recorded task there, another kind of call on an id that has an entry,
  or an unknown global step is only noted where it is found; the caller gets a task that never completes, and the
  executor throws `NonDeterministicWorkflowException` from outside the workflow's code, so that no `catch` of the
  workflow hides it. Pending actions for ids that history already records are removed first, or a recorded step would be
  queued again. A turn that diverged stores no result, and neither does a replay that only analyzes a history.
- **Rewind.** When it removes a failure, asks a timed-out approval again or revives a failed execution,
  `TranslateRewind` drops the entries whose task id is above every task the old history records, the removed ones
  included (`KeepResultsUpTo`, which copies the record: the old execution still holds it). A run again from a task keeps
  the records of the turns it keeps, entries and all.
- **Who sees them.** The worker's side is never filtered: the store, and the store plane's routes, hand records on as
  stored. Whatever reads stored history for a person or a management client passes each record through
  `WorkflowGlobalSteps.RemoveResults`; the REST API does so in `WorkflowEndpoints.Describe`.

A new global step has to obey these rules:

- It is synchronous and has no effect outside the workflow.
- Its result depends only on values that are the same in every replay, since a missing entry is computed again.
- It takes a call name.
- Only the engine registers one: the worker builder refuses the prefix.
- Every new reader of stored history that is not a worker removes the results.

`HashAsync` hashes a versioned label with its fields (`WorkflowGlobalSteps.ComputeHash`). The layout is fixed by a golden
value: stored values outlive a change of it, so a changed layout takes a new label.

## 4. Entities

**An entity is an ordinary workflow instance internally**, addressed `@name@key` (the `IS_ENTITY` generated
column tests `INSTANCE_ID LIKE '@%@%'`). It is dispatched from a claim pool disjoint from ordinary workflow
instances (`WorkflowWorkItemKind.Entity`, its own partial index; see §6) specifically so a hot entity batch,
which can hold its lease far longer than a typical workflow turn, can never starve workflow dispatch.

**Single-writer, lock-then-call semantics.** `EntityDispatcher.ProcessBatchAsync` runs the batch through the same
`DispatchPipeline`/`DispatchContext` middleware shape `WorkflowDispatcher` and `StepDispatcher` already use
(`EntityDispatcher.Use`), wrapping one pipeline run around the whole claimed batch rather than a single generation
or invocation, since an entity has neither. The terminal stage, `EntityDispatcher.RunBatchAsync`, folds the
batch's messages sequentially against one `EntityDefinition` instance. There is no replay, because there is no
history to reconcile against and no awaited task; the entity's state *is* the current execution's
`ExecutionStarted` input, nothing more. A failing operation does not fail the batch: it leaves state untouched
and the fold continues, so one bad operation cannot permanently block every well-formed one queued behind it. A
middleware component that never calls its continuation leaves the batch unchanged; it still commits, with no
operation applied, the same "silent middleware must not look like success" accounting `StepDispatcher.Use`
applies to a step's own short-circuit. Every batch, whether or not it changed anything, **commits as a
brand-new execution** (`EntityDispatcher.CommitAsync`) because an execution's
`INPUT` is immutable once it is set (the checkpoint upsert's `ON CONFLICT` branch fills `INPUT` only while it is
still `NULL` and never overwrites it), so the only way to persist a new state is to start a new execution carrying it
forward. This perpetual
continue-as-new rotation is deliberate, not incidental overhead.

**Critical sections use a chain, sorted once.** `ReplayWorkflowRunContext.LockEntities` sorts and de-duplicates the caller's requested instance ids exactly once,
before recording the `LockEntitiesAction`. Every workflow that locks an overlapping set of entities therefore
always requests them in the same order. `EntityDispatcher.AcquireOrDefer` realizes
the lock as a *chain*, not a fan-out: one message travels entity to entity down the sorted set, each entity
recording itself as the holder and forwarding to the next id, and only the *last* entity in the chain grants,
because only it can know every member is now held. Two callers whose lock sets overlap always acquire in the
same total order, which is the entire deadlock-freedom argument (the matching SQL-side application of this same
principle is in §6). A message an entity cannot act on yet (because another caller holds its section) is
*deferred*: re-sent to itself after `DeferredMessageRetryInterval` (default 5s), a poll rather than a durable
waiter list, on the theory that nothing waiting inside a critical section is latency-sensitive to the wakeup.

**A rejected lock set releases what it took.** An entity that has to park the batch carrying a lock request (it is not
registered, or cannot be built) fails the request, and in the same checkpoint sends the caller's release to every entity
ahead of it in the set: the caller gets an `EntityCallFailedException` instead of a scope, so nothing else would release
them. An entity that already held the section for an earlier request of the same execution leaves itself out of the set
it forwards, so that section stays. Nothing is added to the caller's history. A lock an older worker left behind this way
still needs an operator's force-release.

**The custom-status token trick: why there is no `ENTITIES` table.** `EntityStatusTokens.cs` defines three
constants a store's query surface tests for with a plain substring search, never JSON parsing:

| Token | Value | Present when |
|---|---|---|
| `EXISTS` | `"entityExists":true` | The entity has non-null state |
| `LOCKED_BY` | `"lockedBy":"` (prefix) | Someone holds the entity's critical section |
| `BACKLOG` | `"backlogQueueSize":` (prefix) | The batch reported a non-zero backlog |

Each field is written *only* when it is meaningful: there is no `"entityExists":false`, no `"lockedBy":null`,
no `"backlogQueueSize":0`, so "empty entity" is expressible as the simultaneous *absence* of all three tokens.
`EntityDispatcher.BuildCustomStatus` is the writer, hand-building the string rather
than going through any serializer (least of all the pluggable payload one), because the field names are a contract and a
serializer's naming policy would silently make every entity invisible to every query; it escapes the holder's id, so
that any instance id leaves the status readable. `FN_GET_ENTITY`, `FN_QUERY_ENTITIES`, `FN_COUNT_ENTITIES`,
`FN_LIST_ENTITIES_FOR_CLEANUP` and `SP_APPLY_ENTITY_CLEANUP` in the `workflow` scripts are the readers. They read the
status as JSON through `FN_TRY_JSONB`, which gives `NULL` instead of an error for text that is not JSON: such a status
is no entity, no lock and no backlog, and is also never taken for an empty entity. The mechanism exists because an
entity has no dedicated table, so everything a dashboard needs to know about one (does it exist, is it
locked, does it have queued work) has to be answerable from columns an ordinary workflow execution already has, and
custom status is the one free-form column available.

**Calling an entity from outside a workflow.** A call needs a caller that can be replied to, so
`AddEntityCallWorkflow()` registers a built-in workflow (`WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME`) whose input is
an `EntityCallWorkflowInput` and whose output is the entity's reply as stored. It passes both payloads on without the
payload serializer, and a failed operation fails the instance. The REST API's entity call route starts it
(`docs/guide/workflow/rest-api-and-clients.md` §2).

**Cleanup is report-then-apply, never apply-from-a-stale-report.**
`IWorkflowEntityStore.ListEntitiesForCleanupAsync` only reports candidates (orphaned locks, empty entities);
`ApplyEntityCleanupAsync` is the one write, and re-derives candidates itself; see §6 for the concurrency design this
enables. A caller applying what it reviewed names those entities (`EntityCleanupApplyRequest.InstanceIds`, required: no
request means "every entity that qualifies"). The list only narrows: each named entity is checked again, one not named is
never deleted however it qualifies, and an empty list deletes nothing. `Limit` bounds how many are deleted, not which. The
REST API refuses a request without ids or with an empty list (`400`), and the PostgreSQL store refuses a `null` list
before it asks, because `SP_APPLY_ENTITY_CLEANUP` itself reads a `NULL` list as every entity that qualifies.

## 5. The IWorkflowStore SPI

Moved to [the IWorkflowStore SPI](../../guide/workflow/store-and-observability.md#5-the-iworkflowstore-spi).

### Connector facets

[Published connectors](../../guide/workflow/rest-connectors.md) use two optional facets. `IWorkflowConnectorStore`
reads versions and is what a worker needs. `IWorkflowConnectorPublishingStore` extends it with publishing and status
changes, and the PostgreSQL and in-memory stores implement it. `HttpWorkflowStore` implements the read facet only and
the store plane has no route that writes, so a worker's key cannot publish a connector, which is code that runs with the
credentials of connections.

## 6. The PostgreSQL provider

`PostgreSqlWorkflowStateStore` (`Store/PostgreSQL/PostgreSqlWorkflowStateStore.cs` +
`PostgreSqlWorkflowStateStore.Entities.cs` + `PostgreSqlWorkflowStateStore.Insights.cs`) is a complete,
self-contained *state-only* store: every method is a
read, or `PurgeInstancesAsync`'s one delete-shaped operation. It never touches `MESSAGES`, `STEP_MESSAGES`, or
any lease column. `PostgreSqlWorkflowStore` (the `PostgreSqlWorkflowStore*.cs` files of `src/workflow/Store/PostgreSQL/`)
extends it to add `IWorkflowMessageTransport`, `IWorkflowStore`'s atomic write path, lifecycle, and the optional
capabilities this provider does implement: `IWorkAvailableSignal` (LISTEN/NOTIFY, degrading to a plain poll when
disabled or between reconnects), `IWorkflowStoreMaintenance` (monthly partition provisioning/detach/drop),
`IWorkflowApprovalStore` (`PostgreSqlWorkflowStore.Approvals.cs`; approval notices are polled, not notified),
`IWorkflowStepQueueStore` (`PostgreSqlWorkflowStore.StepQueue.cs`, over `FN_GET_STEP_QUEUE`), `IWorkflowLogStore`
(`PostgreSqlWorkflowStore.Logs.cs`, over `SP_APPEND_LOGS` and `FN_GET_LOGS`), `IWorkflowLimitStore`
(`PostgreSqlWorkflowStore.Limits.cs`, [below](#step-limits-priority-and-weighted-order)) and `IWorkflowChangeFeed`
(`PostgreSqlWorkflowStore.ChangeFeed.cs`, over a NOTIFY channel of its own; see below). A
maintenance round holds a session-level advisory try-lock on a connection of its own, so one round runs at a time per
database, whichever hub or host starts it. A round purges the terminal instances of partitions older than
`PartitionRetention` and drops those partitions.

Every write path (claim, checkpoint, complete-step, send-messages, entity-cleanup-apply, create-workflow) is a
single stored procedure or function call (`CALL WORKFLOW.SP_*` / `SELECT * FROM WORKFLOW.FN_CLAIM_*`); the C#
layer's job is purely translating between .NET types and PostgreSQL array/JSONB parameters
(`TextArrayParameter`, `TimestampArrayParameter`, ... in `PostgreSqlWorkflowStore.Listener.cs`), retrying once through
`ExecuteWritePathAsync` after `SP_ENSURE_PARTITIONS` if a write hits PostgreSQL's "no partition found for row"
(`PostgreSqlPartitionErrors.IsMissingPartition`, narrowed to `SqlState 23514` with no constraint name and, when
present, a table name of `executions`/`history`; an ordinary `CHECK` violation always carries a constraint name,
a genuine missing-partition error never does), and translating driver exceptions into `WorkflowStoreException`.
`SendMessagesAsync` (the bootstrap path a brand-new instance's start message takes before its own `EXECUTIONS`
row's partition necessarily exists) goes through this same retry.

### Schema overview

| Table | Purpose |
|---|---|
| `WORKFLOW.HUBS` | Registry of hubs (tenants) known to this database. |
| `WORKFLOW.INSTANCES` | One row per workflow *or* entity instance: identity, the pointer to its current execution, and **all** dispatch/lease bookkeeping (`LOCK_TOKEN`, `LOCKED_UNTIL`, `VISIBLE_AT`). The single, globally-enforced source of truth for "which execution is current". `EXECUTIONS` carries no `IS_LATEST` flag. |
| `WORKFLOW.EXECUTIONS` | One row per execution generation (continue-as-new and rewind each mint a new row), mapping `WorkflowSnapshot` 1:1. [Partitioned](../sql.md#partitioned-tables), so that bulk retention drops a partition instead of a mass `DELETE`. |
| `WORKFLOW.HISTORY` | History events per execution, in `SEQUENCE_NUMBER` order. Partitioned as `EXECUTIONS` is. |
| `WORKFLOW.MESSAGES` | Inbox messages *and* timers for workflow/entity instances: a timer is a future `AVAILABLE_AT`, no separate table. A message that revives a finished instance says so (`REVIVES_TERMINAL_INSTANCE`, `REVIVES_FOR_RERUN`). Unpartitioned (high-churn, near-empty in steady state). |
| `WORKFLOW.STEP_MESSAGES` | Pending step invocations, with their *own* independent claim/lease columns. A step is claimed separately from the workflow that scheduled it. Also its limit, priority, fairness key and place in weighted order. Unpartitioned. |
| `WORKFLOW.LIMITS` | The named step limits of a hub: concurrency, rate and burst. |
| `WORKFLOW.LIMIT_KEYS` | One row per limit name and key that has had a step: its lock row, rate state and weighted-order clocks. |
| `WORKFLOW.FAIRNESS_KEYS` | Weight and running cap of a fairness key, and the key's lock row. |
| `WORKFLOW.FAIR_CLOCKS` | One row per hub and priority level: the clock of weighted order for the ready steps. |
| `WORKFLOW.APPROVALS` | One row per approval asked for, with its status, decision and decider. A denial must have a reason (`CHECK`). The timeout is a delayed `MESSAGES` row carrying `APPROVAL_ID`. |
| `WORKFLOW.APPROVAL_NOTICES` | Openings and closings still to be delivered to an approval gate, each with its own lease columns. Removed with their approval. |
| `WORKFLOW.LOG_STREAMS` | One row per execution with log entries: the highest sequence number handed out and whether the entry limit was reached. Its row lock serializes one execution's appends. Unpartitioned. |
| `WORKFLOW.LOG_ENTRIES` | The log entries, removed with their `LOG_STREAMS` row. Retention removes the logs of the executions a dropped partition held. |
| `WORKFLOW.WORKERS` | One row per worker of a hub: its heartbeat interval, the definitions it runs (`JSONB`) and when it was last heard from. Deliberately unrelated to `LOCKED_BY`, which is never joined on. Maintenance prunes rows silent for longer than the store's `WorkerRetention`, and deleting a hub removes them. |

Every route out of `Pending` (a decision, a consumed timeout, a withdrawal, or an execution that completes, fails, is
terminated or continues as new) runs in the transaction of the checkpoint or the decision, under the instance's row
lock. Purging or replacing an instance and deleting a hub remove its approvals.

**Instance id checks.** `INSTANCES.INSTANCE_ID`, `APPROVALS.INSTANCE_ID` and `MESSAGES.TARGET_INSTANCE_ID` carry a
`CHECK` that refuses an empty id, `/`, `\`, `%`, `.` and the control characters U+0001 to U+001F and U+007F to U+009F
(SQLSTATE `23514`). It is the portable subset of the instance id rule, not the rule. The full rule allows Unicode letters,
combining marks and decimal digits of any script plus `-`, `_`, `:` and `@`, and a PostgreSQL regular expression has no
portable class for those: `[[:alpha:]]` and `\w` follow the database's collation and locale, so the same id would pass
on one server and fail on another. The rule therefore lives in code, in `InstanceIdRule`, and every write path calls it:
the REST routes, the store plane's create and send routes, `WorkflowClient`, and the calls a workflow makes to a child,
an event target or an entity. The database check is the backstop for a write that skipped all of those, and the messages
table carries it too, because a message to a bad target would otherwise be accepted and then fail the claim's instance
insert on every retry. A database built by an earlier version of the script keeps its old checks until a numbered script that
changes them is run (see [Database setup](../../guide/database-setup.md)). The rule for users is in the
[REST guide](../../guide/workflow/rest-api-and-clients.md#instance-ids-and-entity-keys-in-addresses).

Which of these tables are hot-path or append-only, and how access to them is audited, is in
[SQL standards](../sql.md#hot-path-runtime-tables).

**Schema version.** The header of `database/postgresql/workflow/00001-baseline.pgsql` states the current version of the
schema.

**Row-lock order.** The routines take the rows of the instances they write in the one order that
[SQL standards](../sql.md#row-lock-order) define, with a bounded repeat inside the routine when a key appears late. What
the store adds: a call whose last attempt still fails with that `late key` error applied nothing, and the store reports
it as a `TransientWorkflowStoreException`. The engine's dispatch loops back off and process the work item again, and a
caller of `SendMessagesAsync` outside the engine sees the exception and may repeat the call.

**Where the order applies** is part of the same [rule](../sql.md#row-lock-order), with its one known limit, partition
creation. Operationally: a maintenance routine that skips a row in use leaves it to a later round or call.
`SP_ENSURE_PARTITIONS` runs at worker startup and after a write that found no partition, and only a missing month makes it
take table locks; should that deadlock with a checkpoint, the store reports a transient failure and the caller repeats
the call.

**Cost on a hot row.** Taking the rows at the start of a call keeps them until the call commits, where the routines took a target's
row at their last statement before. One instance that many callers address at the same moment therefore queues them one at a
time for the length of a call: about 2 ms for a send, about 20 ms for a checkpoint, whose body is longer. Measured with
`PostgreSqlConcurrencyStressTests` (the `FanIn_` tests print their report to the file named by the environment variable
`GOLDBULL_TEST_REPORT_FILE`) on a development machine with a PostgreSQL 16 container: 16 callers making 20 calls each to one
instance, one call at a time per caller. A send's median went from 6.8 to 12.9 ms and its 95th percentile from 16 to 94 ms; a
checkpoint's median from 42 to 304 ms and its 95th percentile from 52 to 349 ms; with 13 of the 16 callers waiting at any moment
(none before). The same calls over several instances, the shapes that used to deadlock, are as fast as before or faster, and
none deadlocks any more. The attempt loop for a late key adds nothing measurable. A workflow whose many children report to one
parent at the same moment therefore sees its parent's row serialise the reports; keep the work a routine does between its
first lock and its commit short. Deleting a hub takes the same lock on every instance of the hub, in its first statement,
and keeps it to the commit: each instance row is written twice, once to lock it and once to delete it, on a call that
already deletes everything the instance owns, so the cost grows with the number of instances in the hub and falls on
an administrative call.

**The change feed** (`IWorkflowChangeFeed`) is signalled after the commit of the change, on the
channel `WORKFLOW.FN_CHANGE_CHANNEL(hub)` (`workflow_change_` and the MD5 of `<hub>:change`: not the work-available channel
of `FN_NOTIFY_CHANNEL`, so a worker is never woken by a change and a watcher never by new work). The payload is a JSON object
with the instance, the execution and the kind, built by `FN_CHANGE_PAYLOAD`, which cuts the ids to the 255 characters of the
columns they come from (PostgreSQL does not enforce a parameter's length) so that the payload stays far below `PG_NOTIFY`'s
8000 bytes: an oversized payload would make the send of its whole batch fail. `SP_CHECKPOINT_WORKFLOW` and
`SP_SEND_MESSAGES` also signal `Created` for each instance they actually create (the bootstrap reports only the rows it
inserted, so a message to an existing entity creates nothing). The provider opens **one** dedicated connection per store,
when the first watch is enumerated, shared by every watcher in the process, and closes it when the store stops or is
disposed; a watch begun later opens it again. It is independent of `EnableListenNotify`, which belongs to workers that wait
for work. The connection is opened through a data source (so it carries the real credentials), the store's `ListenerDataSource` when
it has one, as for the two work-available listeners, else the main one; it is kept alive with a round
trip every thirty quiet seconds, and reopened with the work-available listeners' delay after a loss, counted on the same
reconnect counter and logged as a warning; the first thing every watcher then gets is `ResyncRequired`. Each watcher has a
bounded buffer (256 signals) that is filled without waiting, filtered when offered, and combines equal signals; one that
overflows is emptied behind `ResyncRequired` and the newest signal, so a slow watcher costs neither the connection nor the
others anything. A notification it cannot read (not JSON, no instance, a kind of a newer schema) is treated as a
`ResyncRequired` for everyone, because it names no instance.

**When the signals are sent.** Workflow script 00002 gives the seven routines that signal (`FN_CLAIM_STEP`,
`SP_CREATE_WORKFLOW`, `SP_CHECKPOINT_WORKFLOW`, `SP_COMPLETE_STEP`, `SP_ABANDON_STEP`, `SP_SEND_MESSAGES` and
`SP_RESOLVE_APPROVAL`) a trailing parameter: `P_SIGNAL` for the claim, an `INOUT P_CHANGE_PAYLOADS` array for the six
procedures. A caller that leaves it out, or passes `NULL`, gets the behaviour of script 00001, a `pg_notify` inside the
transaction. A caller that passes `FALSE`, or an array, gets no notification at all, the work-available channels
included, and the change payloads come back in the array. The store always passes it, and `SignalSender`
(`Internal/SignalSender.cs`, created by `PostgreSqlWorkflowStore.Signals.cs`) sends the work-available signal of each
target instance and the change payloads, in the order raised, once the call has returned. Nothing is queued for a call
that threw or rolled back, and a refused approval decision or a stale abandon queues nothing.

The sender sends in one statement of its own, with one send in flight; signals raised meanwhile are combined into the next
send, so the commit cost of notifying is paid once for a batch and not once per write. It has no delay of its own. Equal
(channel, payload) pairs that wait are sent once, at the place of the first, and at most 1024 different ones wait; a
signal beyond that is dropped. A failed send loses its batch. Either loss is made up for on the change channel: the next
send ends with a payload that is not JSON, which the feed treats as `ResyncRequired` for every watcher, and after a failed
send that payload is retried by itself every second until a send succeeds. A lost work-available signal costs latency
only, because a waiting worker polls as well. `StopAsync` sends what waits (bounded to five seconds, a timeout reported as
a failed send and not thrown) before it stops the change feed, and `DisposeAsync` does the same and ends the sender. A
signal is lost if the process ends between the commit and the send, so a watcher that must not miss a change also reads
on a timer. `WatchAsync` sends what waits before it starts watching, so a watch begun after a write returned does not
receive the late signal of that write as its first item after the resync.

A store of the version before script 00002 calls the routines without the parameter, so against the upgraded schema its
commits still queue the in-transaction signals. A store of this version requires `workflow.get_version()` of at least 3
at host start (`SchemaVersionCheck`); it does not translate the error of a missing routine, and without a generic host
nothing checks the version. An unreachable database or a missing `EXECUTE` grant on `get_version()` only warns.

**What the signals cost.** Notifying commits are serialized by PostgreSQL at commit time, and the two kinds of
notification take the same lock. With the signals inside the transaction, every dispatch write queued behind the
previous one's commit. After the commit, the sender pays that cost once for each batch, which is why the signals are not
sent inside the transaction.

**Name filtering.** Workflow script 00003 gives the routines that list, count, trend, query approvals and entities, report
and apply entity cleanup, and purge a trailing array of name patterns (default: every name). Each routine applies it in the
statement that pages or counts (through `FN_EXECUTION_ALLOWED`), so rows, counts, trends and page boundaries are all
computed after the restriction and a page is never cut short by rows removed afterwards. The matching helpers
(`FN_NAME_PATTERN_TO_LIKE`, `FN_NAME_ALLOWED`, `FN_EXECUTION_ALLOWED`, `FN_API_KEY_NAMES_VALID`) are plain functions of
the caller, and every other routine of the script is `SECURITY DEFINER`. `IWorkflowNameFilteringStore` is a marker without
members: a store that carries it applies the patterns of the query records that carry them, on each facet it implements.
A store without the marker ignores the patterns and answers with everything, so a caller that needs the restriction has to
refuse such a store. `PostgreSqlWorkflowStateStore`, and with it `PostgreSqlWorkflowStore`, carries the marker.

**A finished instance is claimable only while it is being revived.** `VISIBLE_AT` is `NULL` on a finished instance
unless a revival is waiting or claimed. `SP_SEND_MESSAGES` and `SP_CHECKPOINT_WORKFLOW` set it only for a message
that revives that status, and no other send, step response or decision takes it away. The revival is recorded on the
message row, so a checkpoint of an instance that was already finished (one that refuses a request, for example) finds
a revival that arrived during the claim and leaves the instance claimable. A checkpoint that finishes a running
instance leaves it unclaimable. `FN_CLAIM_WORKFLOW` ignores `P_MAX_MESSAGES` for a finished instance, so the request
is never left behind older dead letters.

**Claim eligibility and ordering.** `FN_CLAIM_WORKFLOW`/`FN_CLAIM_STEP` each run one
`SELECT ... FOR UPDATE SKIP LOCKED ... LIMIT 1` against a partial index keyed on `VISIBLE_AT`
(`IDX_INSTANCES_READY_WF`/`_ENT`, `IDX_STEP_MESSAGES_VISIBLE`). `VISIBLE_AT` is an explicitly-maintained column,
never a generated `GREATEST()` expression, because "locked with an empty inbox" needs a distinct value from "has
pending work." Eligibility also requires the lease to have *actually* expired
(`LOCK_TOKEN IS NULL OR LOCKED_UNTIL <= now`): the lease check is the claim gate. The routines that queue a message
for a leased instance keep its `VISIBLE_AT` at `LOCKED_UNTIL`, so a message that arrives mid-turn does not make the
instance look ready while the first worker still holds it.
`FN_CLAIM_WORKFLOW` also delivers messages in a deterministic `(AVAILABLE_AT, CREATED_AT, MESSAGE_SEQUENCE)` order,
explicit in the aggregate's own `ORDER BY`. An entity applies a claimed batch as a sequential fold, so an
unordered claim could apply a `set()` before an `add()` on one delivery and after it on the next. The messages of one
call share `CREATED_AT`, and `MESSAGE_SEQUENCE`, their insert order, keeps them as the call listed them.
`P_MAX_MESSAGES` bounds how many messages one claim of a running instance ingests; anything beyond the bound
stays in `MESSAGES`, and because every write path recomputes `VISIBLE_AT` from a fresh inbox scan, the remainder
re-reveals the instance the moment the current claim checkpoints; there is no continuation marker and no re-enqueue.

**A scheduled start holds both the instance's visibility and every early message's own delivery position.**
`SP_CREATE_WORKFLOW` accepts an optional `P_SCHEDULED_START_TIME`; the instance's `PENDING_AT`/`VISIBLE_AT` and
its start message's own `AVAILABLE_AT` are all clamped to `GREATEST(scheduled start, now)`, so the instance
exists immediately (readable as `Pending`) but is not claimable until that instant. `SP_SEND_MESSAGES` and
`SP_CHECKPOINT_WORKFLOW` re-derive that same instant from the target's current execution's `SCHEDULED_START_TIME`
whenever a message targets it, and clamp **both** the target's recomputed `VISIBLE_AT` *and* the individual
message row's own `AVAILABLE_AT` no earlier than it, not `VISIBLE_AT` alone. The message-level clamp matters
because of the `(AVAILABLE_AT, CREATED_AT, MESSAGE_SEQUENCE)` delivery order two paragraphs up: an early control
message (a terminate sent before the scheduled start, most plausibly) with an unclamped, "now" `AVAILABLE_AT`
would otherwise sort *ahead of* the instance's own later-`AVAILABLE_AT` start message once the hold lifts and
both become deliverable in the same claim, landing a non-`ExecutionStarted` message first in a brand-new
instance's very first batch, which `Reconcile`'s DR-2 rule (above) takes for a stale response to an
already-purged instance unless the dispatcher has moved the start to the front. With both clamps in place, the
store orders the start message first (the dispatcher also copes when it is not); the early message is
observed in history order once the workflow's first turn actually runs. `CreateWorkflowAsync`'s optional `P_DEDUPE_STATUSES` reuses an existing
same-id instance only when its current status is in that list; a non-terminal or `NULL` entry raises `DT005` before the
existing-row lookup even happens, since replacing a `Running`/`Pending`/`Suspended` instance would destroy
history a live claim may still be replaying from. A replace also clears the old instance's `STEP_MESSAGES`, so
a step from the replaced execution can never complete against the new one.

**A message sent to an id before `CreateWorkflowAsync` creates its instance never blocks the instance's start.**
`SP_SEND_MESSAGES` queues a message for a non-entity id that has no `INSTANCES` row, because nothing refuses a send to
such an id (an entity target is skipped instead, below, unless the message carries a bootstrap; the sender is told
nothing either way). So
`SP_CREATE_WORKFLOW` removes, before it queues the start message, the messages already queued for the id that are due no
later than that start message (`GREATEST(scheduled start, now)`). They are older than it, a claim would deliver them
first, ahead of the start, which is not how a new instance is meant to open (the dispatcher copes, see below). A message
that falls due after the start message stays and is delivered after it, so a delayed signal
to an id that is started before it is due still arrives, and replacing a finished instance removes all of its messages.
`WorkflowClient.RaiseEventAsync` carries an entity's bootstrap when the id is `@name@key`, as `SignalEntityAsync` does, so
an event raised in process at an entity that does not exist creates it instead of being dropped; it creates nothing
else. The REST raise-event route refuses an entity id (`409`, nothing sent) and names the signal route, since the
event would create the entity and choose its operation without the signal policy. Every
store has to behave so, and the conformance kit's create cases (`CreateWorkflowAsync_After...`) check it. A sub-workflow
start under a caller-chosen id goes through the bootstrap of `SP_CHECKPOINT_WORKFLOW` and `SP_SEND_MESSAGES` instead,
which remove the same messages for a non-entity id they have just created, and nothing for an id that already existed
or for an entity (its first message is a signal, not a start); the conformance kit's `StartingASubWorkflow_...` and
`CreatingAnEntityFromABootstrap_...` cases check that. A send that commits after the delete, having started before the
create, is not covered by it, and does not have to be: it is queued with an earlier due time than the start message, so
the claim holds it ahead of the start, and the dispatcher walks that batch with the start first (see the turn
description above), so the message is delivered after the start and the instance starts. That also covers a send that
sees the instance already created, and the replacement of a finished instance. The bound is the claim: a start behind
more messages than one claim holds (`P_MAX_MESSAGES`, 100 by default) is not in the batch, and only messages added by
such races can precede it once the delete has run.

**Partition retention never orphans `INSTANCES`.** `INSTANCES` is not partitioned, but its
`CURRENT_EXECUTION_CREATED_AT` routes to the same monthly partition as its current `EXECUTIONS`/`HISTORY` rows,
so dropping an `EXECUTIONS`/`HISTORY` partition while an `INSTANCES` row still pointed into its range would leave
that row's `CURRENT_EXECUTION_ID` resolving to nothing, forever (nothing else would ever delete the row).
`FN_LIST_DROPPABLE_PARTITIONS` therefore blocks a drop while any `INSTANCES` row (any hub) in range is
non-terminal, visible (`VISIBLE_AT IS NOT NULL`: a pending rewind or run again, or a scheduled redelivery), or locked
(`LOCK_TOKEN IS NOT NULL`: an in-flight claim, including an abandon-with-delay backoff hold). `Workflow.Store.PostgreSQL`'s
`DropRetentionEligiblePartitionsAsync` purges every genuinely idle/terminal `INSTANCES` row in a droppable
partition's range via `SP_PURGE_PARTITION_INSTANCES` (batched, cross-hub: a partition is a database-wide time
range) before issuing the paired `DETACH PARTITION CONCURRENTLY` + `DROP TABLE`. Those two, and the finalize of an
interrupted detach, run on `MaintenanceDataSource` when there is one, because only a member of the owner role may run
them; a refusal (SQLSTATE 42501) is not retried within the round but thrown when the rest of it is done. The identifiers
in that text are quoted by `PostgreSqlIdentifiers`, which takes only month-named partitions. The purge skips an instance another
transaction holds and reports whether any is left in the range; the partition is then kept for a later round, so nothing
is ever left in range to orphan. `SP_DELETE_HEADLESS_INSTANCES` is the backstop for a row orphaned by a drop made outside
this path, such as a manual one: it deletes a row whose `CURRENT_EXECUTION_ID`/`CURRENT_EXECUTION_CREATED_AT` matches no
`EXECUTIONS` row, whatever its status or lease says, since such a row can never be dispatched again, and leaves one that
another transaction holds locked for a later round.

A round does not read every instance. Unless its `P_FULL` is true, the routine reads only the instances whose
`CURRENT_EXECUTION_CREATED_AT` falls in a range that no attached `EXECUTIONS` partition covers: it subtracts the bounds of
the attached partitions (read from the partitions themselves, so a partition with any name covers its range, and one
whose detach is pending, or whose bound it cannot read, covers nothing) from the whole time line, and probes each gap
through `IDX_INSTANCES_CURRENT_EXECUTION_CREATED_AT`. That costs a few index probes however many instances the covered
months hold, where reading every instance grew with them. The orphans of a dropped month that stays missing are found by
every round this way.

A month whose executions were truncated by hand still has its partition, and one that was dropped can have it again by
the next round (worker start-up and a failed write both call `SP_ENSURE_PARTITIONS`), with none of its executions: its
orphans are then in a covered range and a bounded round skips them. That is why the store makes a full pass, which reads every instance, in its first
completed round and again once 24 hours have gone by on its `TimeProvider`. The time of the last full pass lives in the
store object and is kept only when the pass ended without an error, so a restart, and each new store (one per hub and
process), makes a full pass again. The orphans of a month dropped, truncated or recreated by hand can therefore stay up
to a day.

### Two concurrency designs

#### The entity-cleanup / message-send race

`SP_APPLY_ENTITY_CLEANUP` deletes entities whose custom status shows no state, no lock, and no backlog, and
whose `INSTANCES` row is not currently claimed. `SP_SEND_MESSAGES` inserts into `WORKFLOW.MESSAGES` for an
entity target. Because there is no foreign key from `MESSAGES` to `INSTANCES` (this repo's cross-schema-FK-free
convention, applied within-schema here too), nothing at the schema level stops a message being inserted for an
entity the cleanup call is deleting in the same instant, which would silently orphan the
message forever, since nothing ever scans `MESSAGES` for a target with no `INSTANCES` row.

`SP_APPLY_ENTITY_CLEANUP` runs as **three statements, not one**, so the `MESSAGES` correlation is never trusted
to PostgreSQL's `EvalPlanQual` re-check:

1. Lock and select candidates (`LOCK_TOKEN IS NULL`, the three entity fields absent, both queues empty and, when the
   caller named entities, `P_INSTANCE_IDS`) via `ORDER BY I.INSTANCE_ID LIMIT P_LIMIT FOR UPDATE OF I SKIP LOCKED`.
   The queue tests only keep an entity with work waiting from taking a place in the limit.
2. A genuinely separate, **fresh-MVCC-snapshot** statement re-checks `MESSAGES` and `STEP_MESSAGES` for exactly the
   candidates statement 1 locked.
3. Delete only the confirmed set, with everything it owns, still under statement 1's row locks.

Letting statement 1's own `WHERE` clause decide the `MESSAGES` check was tried and rejected. Per an empirical
two-connection spike (see commit `60df55f`): when a `FOR UPDATE` takes a row that a concurrent `SP_SEND_MESSAGES` call
had `UPDATE`d (not deleted) after the statement began, `EvalPlanQual` reliably re-checks predicates against that
*same* row, but was verified **not** to see a row that transaction had committed into a *different* table (`MESSAGES`)
in the interim. A single-statement design could therefore still incorrectly conclude the instance was empty. Statement
2's own brand-new statement gets an unambiguous fresh snapshot instead, which needs no such trust.

`SP_SEND_MESSAGES`'s matching half closes the race from its own side: for every entity-shaped target, it first
locks that target's existing `INSTANCES` row (`FOR UPDATE`), serializing against `SP_APPLY_ENTITY_CLEANUP`'s own
`FOR UPDATE OF I` on the same row. This comes before the bootstrap and covers bootstrap targets, because a signal
from outside a workflow always carries one and the bootstrap's `ON CONFLICT DO NOTHING` locks nothing that already
exists. A non-bootstrap target that loses that lock race (cleanup already deleted it) is silently excluded from the
insert: "no delivery, no exception", with no orphaned row; a bootstrap target is created afresh. A checkpoint does not
skip such a target: it queues a message to an entity it has no row for, which is how a message comes to wait for an
entity that does not exist yet, and the message is delivered once a bootstrap creates the entity. The asymmetry is
deliberate. The conformance suite pins the checkpoint's side
(`CreatingAnEntityFromABootstrap_LeavesWhatWaitsForItsIdQueued`) and the PostgreSQL entity tests the send's
(`SendMessages_RacingAConcurrentCleanupThatWins_SilentlySkipsTheVanishedTarget`).

Integration tests hold a row to force each side
(`ApplyEntityCleanup_RacingAConcurrentSend_...`, `SendMessages_RacingAConcurrentCleanupThatWins_...`,
`SendMessages_WithABootstrap_RacingACleanupHoldingTheRow_...`), and a
25-iteration overlapping-order stress run confirms no deadlocks. `SP_PURGE_INSTANCES` guards against the matching gap
with `SP_SEND_MESSAGES`'s revival paths: a terminal instance is not necessarily inert, since a rewind or a run again
revives it (sets `VISIBLE_AT`) without changing `RUN_STATUS` until the revival's own checkpoint. Every test it applies
is on the instance row itself (a finished status, no `VISIBLE_AT`, no `LOCK_TOKEN`), so one locking statement is enough:
PostgreSQL repeats those tests on the latest row version once it holds the row.

#### Canonical-order entity locking for deadlock freedom

Two independent mechanisms apply the same ordering principle at two different layers, so that neither can
deadlock against the other or against itself:

- **Workflow-level critical sections (C#).** `ReplayWorkflowRunContext.LockEntities` sorts and de-duplicates the
  caller's requested instance ids exactly once, before recording the lock request (§4). `EntityDispatcher`
  realizes the lock as a chain down that sorted set: each entity locks itself, then forwards to the next id;
  only the last one grants.
- **`SP_SEND_MESSAGES`'s row locks (SQL).** A call whose batch touches several entity-shaped targets takes their rows in
  the schema's [row-lock order](../sql.md#row-lock-order), the same ascending order in which `LockEntities` sorts its
  ids.

Both rest on the same argument: if every locker acquires an overlapping resource set in one shared total order,
no two lockers can ever simultaneously be holding what the other is waiting on next.

### Step limits, priority and weighted order

What users get is in the [limits guide](../../guide/workflow/limits.md). This part describes the routines of workflow
scripts 00011 (admission) and 00012 (weighted order). The order they lock in is in
[SQL standards](../sql.md#row-lock-order) and its [hub advisory locks](../sql.md#hub-advisory-locks).

**A step waits while `VISIBLE_AT` is `'infinity'`.** `SP_QUEUE_STEPS` writes a step that way when it names a limit or
its hub has a cap or weighted order, then `SP_ADMIT_STEPS` judges it under the lock rows of its keys. Other steps are
visible at once. Under weighted order with no cap, the steps of a call that names no limit are also visible at once and
enter the ready set without `SP_ADMIT_STEPS`, unless a waiting step of the hub came due without a place or a step of
one of the keys still waits (script 00013). Admission sets `VISIBLE_AT` to the time the step may be claimed. The admitted steps of a limit key or
fairness key are counted from the step rows under that lock row, so there is no counter to drift.

- A limit name the hub does not define has no room. A rate reserves start times up to 5 seconds ahead
  (`RATE_START_AT`, `NEXT_TOKEN_AT`). A key with steps held back by its rate gets a `WAKE_AT`, and a claim judges up to
  20 due keys.
- Deleting a step frees its place: a completion, a replacing create, entity cleanup and purges admit the next steps in
  the same transaction. An abandoned step stays admitted.
- A change of a limit, a key or the fairness settings takes the step lock exclusive, returns the admitted steps that no
  lease is on to waiting, gives back the start times still ahead, applies the change and judges again.
- `SP_ADMIT_WAITING_STEPS`, which workers and API hosts call every 30 seconds, admits what an earlier call passed over.

**Priority** is 1 (`High`), 2 (`Normal`) or 3 (`Low`). Admission takes the higher level first. A claim looks at one
level after another, and each store object passes a turn counter to `FN_CLAIM_STEP`: of ten turns, one starts at
`Normal` and one at `Low`, the other eight at `High`. A claim that finds nothing gives its turn back.

**Tags** order the steps of one level between fairness keys, smaller first. Only a hub with weighted order writes
`FAIR_TAG`, so the partial indexes on tags stay empty elsewhere. The stride of a key is 1000000 divided by its weight,
in whole numbers. A queue is a level plus a limit name and key, or a level and no limit.

- **On arrival** (`SP_TAG_STEPS`) the tag is the later of the queue's clock and the last tag the same fairness key has
  queued there, plus one stride for each step. The queue of a limit counts waiting steps only, the other queue every
  step without a lease.
- **A step that is not due has no place.** It holds the largest `BIGINT` until it comes due, and no step lines up
  behind it.
- **Admission** compares a step by its tag, or, when the tag fell behind its queue's clock, by the clock plus the
  stride. Queues have separate clocks, so candidates of different queues are ordered by that value minus their queue's
  clock at the start of the call. A limit's step that fell behind and was passed over keeps the value in
  `FAIR_ADMISSION_TAG`, at most one step per lane and call, so a heavier key cannot push it back again each time.
- **The ready set** (`FAIR_READY`) holds the visible, placed steps that a weighted claim reads. A step never claimed
  enters with a tag no lower than its own, than the level's clock plus the stride if it fell behind, and than the last
  ready step of its key plus the stride. A step claimed before keeps its tag. Claiming, renewing and abandoning take a
  step out of the set. A claim first moves in up to 20 due steps, and falls back to the longest visible step of a level
  when the set has none.
- **Clocks only move forward.** Admission under a limit moves that limit's clocks (`LIMIT_KEYS.SERVED_*`). A claim
  moves the level's clock (`FAIR_CLOCKS`) to the tag it takes and skips the row when another claim holds it. Switching
  weighted order off and on keeps both.
- **A change retags.** Steps without a lease that the change touches lose their tag, and every untagged one is tagged
  anew from the stored clocks. With weighted order switched off they stay untagged.

Several claimers can reorder steps among themselves, so the weights hold exactly only for one claimer.

**Experimental and cost.** Limits, priority and weighted order are experimental on the PostgreSQL store.
`StepPickupBenchmarks` and `FairStepPickupBenchmarks` in `benchmark/workflow/Store/PostgreSQL` were run once on one
developer machine against the code before the feature. Without fairness, claims were about 17 percent slower with 16
clients and 37 percent slower with 32, and checkpoints with 32 clients about 16 percent slower. With fairness, claims
were 23 to 47 percent slower and checkpoints about half as fast, or about a tenth with 16 or more writers on one tenant.
The cause is not established, and admission under caps has no benchmark.

### Row-access-auditing convention

The rule, the hot-path exemption and how the `workflow` scripts apply both are in
[SQL standards](../sql.md#hot-path-runtime-tables).

## 7. The HTTP store provider

Moved to [the HTTP store provider](../../guide/workflow/store-and-observability.md#7-the-http-store-provider).

## 8. Observability

Moved to [the observability chapter](../../guide/workflow/store-and-observability.md#8-observability).

## 9. Related docs

- [Workflow authoring guide](../../guide/workflow/authoring-guide.md): writing workflows, steps, and entities from a
  consumer's point of view (`WorkflowBase`/`StepBase`/`EntityBase`, `WorkflowRunContext`, entity extension
  methods).
- [Workflow REST API and clients](../../guide/workflow/rest-api-and-clients.md): `Workflow.Api` and
  `Workflow.Api.Client`, the layer built on top of `IWorkflowClient`/`IWorkflowStore`.
- [Workflow UI](../../guide/ui/workflow-screens.md): the Blazor screens.
- [SQL database standards](../sql.md): repo-wide PostgreSQL conventions the `workflow` scripts follow.
