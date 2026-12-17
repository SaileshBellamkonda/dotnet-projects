# Workflow REST API and Clients

> **Scope**: `Workflow.Api` (the packaged REST API library) and `Workflow.Api.Client` (the hand-written
> Refit client that consumes it). Not covered here: authoring workflows/steps/entities
> ([`docs/guide/workflow/authoring-guide.md`](authoring-guide.md)), engine/storage internals
> ([`docs/dev/workflow/engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md)), or the
> Blazor screens and their sign-in ([`docs/guide/ui/workflow-screens.md`](../ui/workflow-screens.md)).

## Table of Contents
1. [What this library is and isn't](#1-what-this-library-is-and-isnt)
2. [Endpoint surface](#2-endpoint-surface)
   - [Control plane](#control-plane)
   - [Store plane (opt-in)](#store-plane-opt-in)
   - [Admin plane (opt-in)](#admin-plane-opt-in)
   - [Approval routes (opt-in)](#approval-routes-opt-in)
3. [Authorization model](#3-authorization-model)
4. [Contract stability: the OpenAPI shape golden](#4-contract-stability-the-openapi-shape-golden)
5. [Hosting it](#5-hosting-it)
6. [The Refit client](#6-the-refit-client)
7. [Deliberate 501s](#7-deliberate-501s)

---

## 1. What this library is and isn't

`Workflow.Api` (`src/workflow/Api/`) is a packagable class library with no entry point of its own. It
supplies service-registration extension methods and four independent route-mapping extension methods, and
nothing else runnable:

- `AddWorkflowApi(this IServiceCollection, WorkflowApiOptions, IHostEnvironment)` —
  `src/workflow/Api/WorkflowApiServiceCollectionExtensions.cs` — registers JSON options (camelCase,
  nulls omitted, enums as strings), problem details, the OpenAPI document, authentication/authorization, and the
  CORS policy when origins are configured. Called once, regardless of how many of the route sets below a host maps.
  Fails at startup for a task hub named `hubs` and for `*` among the CORS origins (§5).
- `MapWorkflowApi(this WebApplication)` —
  `src/workflow/Api/WorkflowApiEndpointRouteBuilderExtensions.cs` — maps exception handling, opt-in CORS, auth
  middleware, the OpenAPI document, the hub list and every control-plane workflow/entity route (§2). Always called.
- `MapWorkflowStoreApi(this WebApplication)` (`WorkflowApiEndpointRouteBuilderExtensions.cs`) — maps the
  store plane (§2). Opt-in per `WorkflowApiOptions.EnableStore`; a host decides whether to call it at all.
- `MapWorkflowAdminApi(this WebApplication)` (`WorkflowApiEndpointRouteBuilderExtensions.cs`) — maps the
  admin plane (§2). Opt-in per `WorkflowApiOptions.EnableAdmin`, independent of `EnableStore`.
- `MapWorkflowApprovalApi(this WebApplication)` — maps the approval routes (§2). Opt-in per
  `WorkflowApiOptions.EnableApprovals`; without the call the API serves nothing about approvals. It is of use only with
  an `IWorkflowApprovalAuthorizer` registered (§3).

**It registers no storage provider.** A library cannot select one without dragging its package into every
consumer, so a host must register an `IWorkflowStore` — and, for the control endpoints, an `IWorkflowClient` — per
configured `WorkflowApiOptions.TaskHubs` entry, keyed by the hub's route segment, before calling `MapWorkflowApi`.
`samples/Web/WorkflowApi` is the reference host that does this against PostgreSQL (§5).

**Multi-tenancy is baked into the route from the first commit.** Every route but the hub list sits under a `{taskHub}` segment
(e.g. `GET /v1/api/{taskHub}/workflows/{instanceId}`) even for a deployment that only ever configures one hub —
adding the segment later would break every generated client. Each `TaskHubs` entry becomes one keyed store
registration; an unrecognized `taskHub` segment answers `404`, never another tenant's data.

A write that finds its hub deleted from the store, while the segment is still configured, is also a `404`, on any route of
the control, store and admin planes: for example starting a workflow, raising an event, issuing a key, or a store route
that creates, sends, appends logs or registers a worker. The problem's `type` is `urn:goldbull:workflow:hub-not-found`,
and nothing is written. `HttpWorkflowStore`
throws `HubNotFoundException` for it, also on the routes where a `404` without that type means a server that predates
the route.

## 2. Endpoint surface

Every route below sits under `{RoutePrefix}/{taskHub}` (default prefix `/v1/api`), regardless of which call maps it,
except the hub list at `{RoutePrefix}/hubs`. The control plane is always mapped; the store and admin planes and the
approval routes are opt-in (§1). The store and admin planes serve a different trust boundary — a worker process's own
dispatch loop, and hub provisioning, rather than a human or service caller (§3).

### Instance ids and entity keys in addresses

An instance id is made of Unicode letters, combining marks and decimal digits of any script, plus `-`, `_`, `:` and `@`,
and is 1 to 255 characters long (UTF-16 code units, as `string.Length` counts them). A space, a slash, a dot, a percent
sign, a control character and any other symbol are not allowed. An entity address `@name@key` follows the same rule, with
three additions: the name is 1 to 252 characters and has no `@`, the key is not empty and may hold `@`, and the whole
address is at most 255 characters, so with the name `counter` the key is at most 246.

These calls enforce the rule. Each answers `400` and names the field that failed:

| Call | Field |
|---|---|
| Start a workflow | `InstanceId` |
| Restart | `NewInstanceId` |
| Raise an event | `instanceId` |
| Entity call, signal, force-release lock | `entityName` or `entityKey` |
| The two entity reads (state and backlog) | `entityName` or `entityKey` |
| Store plane `create-workflow` | `InstanceId` |
| Store plane `send-messages` and `send-messages/rerun` | `TargetInstanceId` |

The message of a `400` states the rule and never repeats the value that was sent. The store plane's checkpoint and
step-completion routes do not check ids themselves: the instance they name already exists, and the database check below
stands behind them.

Every other route that takes an instance id (the reads, the store plane's state reads, wait, terminate, suspend,
resume, rewind and rerun) takes an id outside the rule, so an instance whose id predates it, one with a space for example,
stays readable and controllable. Raising an event on such an instance is one exception: it answers `400`. The other is
terminate, suspend, resume and rewind, which answer `404` and send nothing for an id the database refuses (`/`, `\`, `%`,
`.`, a control character, or more than 255 characters): they queue a message, which the database would not store.

**Breaking change.** An id that contained a dot, a slash, a space or another symbol was accepted before and is refused
now, on every call in the table above. Instances that already exist under such an id keep working as described, but a
new instance cannot be given one, and workflow code cannot send to one (see the
[authoring guide](authoring-guide.md#sub-workflows)).

The database checks only the portable part of the rule: on instances, approvals and message targets it refuses `/`, `\`,
`%`, `.` and the control characters U+0001 to U+001F and U+007F to U+009F, and an empty id (SQLSTATE `23514`). The
full rule is enforced in code, on every write path, because a PostgreSQL regular expression has no portable class for
Unicode letters. A database built by an earlier version of the script keeps its old checks until it is rebuilt (see
[Database setup](../database-setup.md)).

The notes that follow concern ids that predate the rule, since a new id never holds a slash, a dot or a percent sign.

An instance id, an entity name and an entity key are one path segment, percent-encoded: a `/` in one is `%2F` and a
`%` is `%25`. `orders/2026/7` is `/workflows/orders%2F2026%2F7`, and the literal id `orders%2F2026%2F7` is
`/workflows/orders%252F2026%252F7`: two ids. The client does this, and the API reads each route value from the raw request
target, decoded once, so both reach the store exactly as given (the store plane's `/store/state/{instanceId}` routes work
the same way, and so do the `Location` addresses the API returns). An entity key sent with a plain `/`, as `a/b`, is the
same key as `a%2Fb`: an entity route takes the rest of the path.

- A request whose raw path holds `%2F` and that the server had to normalise (a dot segment removed) is answered `404`,
  not read as another resource.
- A proxy or gateway that decodes `%2F` before the request reaches the API breaks this. The routes that take an instance
  id answer `404` for an id with a slash, and an id or key that equals a word of a route once decoded (`x/executions`,
  `backlog/x`) can be read as a different resource. Configure it to pass `%2F` through unchanged.
- `.` and `..` cannot be sent: a path segment of dots is removed from an address before the API reads it, and an address
  built for one names the route one level up (`/workflows/./pending` reads the instance named `pending`). An existing
  instance whose id is one of them cannot be addressed, and neither can an entity key of exactly `.` or `..`.
- An id that equals a literal word of a neighbouring route cannot always be read at its own address. The literal routes
  directly below `/workflows` are `GET /workflows/counts` and the `POST` routes `purge`, `terminate`, `suspend` and
  `resume`; only `counts` shares a method with the routes that take an id, so the instance named `counts` cannot be read
  at `GET /workflows/counts`, which is the counts route. Below an entity name the literal words are `backlog` (`GET`) and
  `forceReleaseLock`, `signal` and `call` (`POST`); only `backlog` shares a method with the entity read, so an entity key
  of exactly `backlog` reads the backlog route with an empty key (`400`), and so does a key that starts with `backlog/`
  and is sent with a plain `/`. Sent as `%2F`, as the client does, such a key is read as itself.
- The in-memory test server sets no raw target, so a test of an id with a slash has to run on a real Kestrel socket.

### Control plane

Above the task hubs, mapped by `MapWorkflowApi`:

- `GET /v1/api/hubs` (`ListHubs`, policy `workflow.hubs.list`) — `{hubs: [{name}]}`, the configured `TaskHubs` ordered
  by name, filtered to the ones the caller's `workflow_hub` claim names (§3); a caller without the claim sees all.
  Bearer tokens only: an API key is `401`. The literal segment would hide a hub called `hubs`, so that name is refused
  at startup.

One extra endpoint lives directly on the group, outside `WorkflowEndpoints`:

- `GET /v1/api/{taskHub}` (`Entrypoint`) — a discovery document: which store-backed features this deployment's
  configured store actually offers (`Features`), and which of the API's named policies the calling principal
  actually satisfies (`Authorized`), checked live per policy through `IPolicyEvaluator` — the evaluator the
  authorization middleware uses — so a policy's pinned authentication scheme counts (§3): a JWT is never reported as
  satisfying `workflow.store`, nor an API key `workflow.admin`. This is what lets a client hide an action rather than
  show it disabled.

The rest is mapped by `WorkflowEndpoints` (`src/workflow/Api/Endpoints/WorkflowEndpoints*.cs`), grouped into
five methods:

**Workflow reads** (`MapWorkflowReads`, policy `workflow.workflows.list`/`workflow.workflows.read`):
- `GET /workflows` — list/search, keyset-paginated (`continuationToken`, not offset); `X-Total-Count` header is
  opt-in via `includeTotal` because it costs a second aggregate query. `runtimeStatus` and `tag` are both
  repeatable query parameters (`?runtimeStatus=Running&runtimeStatus=Pending`, `?tag=customer:acme`): a status
  restricts to any of the given statuses, a tag restricts to instances carrying *every* given `key:value` pair.
  A malformed `tag` entry (no `:`, an empty key, or an empty value) is `400`, not a silently-ignored filter.
  Durable entities (instance ids shaped `@name@key`) are left out unless `includeEntities=true`; they have their own
  `/entities` routes. The store-plane query and `WorkflowQuery` itself keep including them. Hidden instances are left
  out unless `includeHidden=true` ([Hidden instances](#hidden-instances)); every instance response says `isHidden`.
  `createdTimeFrom`/`createdTimeTo` filter on creation time and `completedTimeFrom`/`completedTimeTo` on completion
  time; a `From` bound is inclusive and a `To` bound exclusive. `sort` is `createdAsc` (default,
  oldest first) or `createdDesc`; any other value is `400`. A continuation token belongs to the order that produced
  it, so repeat `sort` on every page: a token presented with the other order is `400`. Each row carries
  `scheduledStartTime`, `parentInstanceId` and `parentExecutionId` when the instance has them. A row never carries
  `failureDetails`.
- `GET /workflows/counts` — per-status breakdown over the same filter vocabulary as the list (`includeEntities`,
  `includeHidden` and the completion-time bounds included), returned as a JSON map (not a header — a header would force every
  generated client to hand-parse a made-up format).
- `GET /workflows/counts/trend?from&to&bucket` — `{buckets: [{start, created, completedByStatus}]}`, optionally
  narrowed by `namePrefix` and repeatable `tag`, with hidden instances counted only with `includeHidden=true`. The range includes `from` and excludes `to`; `bucket` is a
  `[d.]hh:mm:ss` duration of whole seconds; intervals are aligned on `from` and every one is returned, empty ones
  included; at most 500 (`400` beyond that). Entities are never counted and each instance counts once, by its
  current execution, so the figures agree with `/workflows/counts`. `501` without the insights facet (§7).
- `GET /runs?name=&limit=&includeHidden=` — the recent runs of one workflow name (exact, case-sensitive) and where their steps stand:
  `{name, runs: [{instanceId, executionId, version?, status, createdTime, completedTime?, steps: [{name, state}],
  isTruncated}]}`, newest first, 25 runs unless `limit` says otherwise and at most 100. A run is an instance's current
  execution, so a workflow that continued as new is one run. `steps` holds each step name once, in the order first
  scheduled, with `Completed`, `Failed` or `Scheduled` for the latest call of that name. A run is read up to its first
  1,000 history events and says `isTruncated` when it has more. `400` without a name; `501` without the insights facet
  (§7). The route sits beside `/workflows`, not below it, so that it takes no instance id's place. Requires **both**
  `workflow.workflows.list` and `workflow.workflows.read`.
- `GET /workflows/{instanceId}/children?executionId=&pageSize=&continuationToken=` — the direct child workflows of one
  execution, the current one unless `executionId` names another: a page shaped like the list's, oldest first. For a
  rewound or run-again execution it includes the children of the earlier executions that its history still asks for,
  so a page can hold fewer than `pageSize` rows, even none, and still carry a token. A child is listed from its creation,
  before it has run a turn. Hidden children are always listed. `404` for an unknown instance; `400` for a token issued for another list; `501` without the insights facet.
  Requires **both** `workflow.workflows.list` and `workflow.workflows.read`.
- `GET /workflows/{instanceId}/events` — one instance's changes as **server-sent events**, in place of polling: the
  response is `Content-Type: text/event-stream` with `Cache-Control: no-store`, stays open, and every frame is flushed as
  it is written. The hub's stream is not a control-plane route: a worker's store reads it on the store plane,
  `GET /store/changes` (below). Two kinds of frame: `event: resync` with the data `{}`, and `event: change` with the data
  `{"instanceId", "executionId", "kind"}`, `kind` being the name of one of `Created`, `Checkpointed`, `StepClaimed`,
  `StepCompleted`, `StepAbandoned` and `ApprovalResolved` (a reader treats a name it does not know as a reason to read
  again). After `WorkflowApiOptions.EventHeartbeatInterval` without a frame (15 seconds by default, at most 60) a comment
  line, `: keepalive`, is written, which every reader skips; it keeps a forwarder or proxy that cuts a connection that
  carries nothing from cutting this one. **The first frame of every connection is `resync`**: it is the first item of the
  store's change feed (`IWorkflowChangeFeed`, `engine-and-storage.md` §5), delivered once the watch is live, so a reader
  that reads the instance's state when it arrives and applies the signals that follow misses nothing. `resync` comes
  again whenever a signal may have been dropped (the feed's source was lost, or the reader fell too far behind). A
  signal names an instance and an execution and carries no history, and equal ones are combined: the reader reads the
  history after the last sequence number it holds. Not signalled, by design: log entries, the removal of an instance, a
  lease that ran out, a message waiting in an inbox, so a view that shows those reads on a timer too. There is no `id`
  field and `Last-Event-ID` is ignored, because a signal cannot be replayed: every connection starts with `resync`. The
  stream ends when the caller goes away or the application stops (the feed's enumerator is disposed either way), and
  never because an instance is purged. `404` for an unknown hub or instance, before the stream starts; `501`, as a
  problem, when the hub's store has no change feed (`workflow.events`). It requires `workflow.workflows.read`: a stream
  carries ids and kinds only, no more than the read it replaces. **Send `Accept: text/event-stream`**: the UI's forwarder
  exempts only a request that accepts it from its 100-second activity timeout
  ([`docs/guide/ui/shell.md`](../ui/shell.md#4-settings)), and the client's
  `WatchWorkflowEventsAsync` does (§6).
- `GET /workflows/{instanceId}` — current execution, hidden or not.
- `GET /workflows/{instanceId}/executions` — every execution generation (the PostgreSQL store returns the newest 1000). Both carry `failureDetails` when the
  execution failed: `{errorType, errorMessage, stackTrace?, innerFailure?, isNonRetriable, category, properties?}`,
  `innerFailure` nesting the same shape. Stack traces included, so these are for the read policy.
- `GET /workflows/{instanceId}/executions/{executionId}/history` — one execution's recorded history, oldest
  first; the execution id sits behind the literal segment `history` because `/{instanceId}/{executionId}` would
  be shadowed by `/{instanceId}/terminate` under literal-beats-parameter routing precedence. The body is always a
  bare array. Without parameters it is the whole history. `pageSize` (clamped like the list's) bounds a page and
  `afterSequence` returns only later events; a full page carries `X-Next-Sequence`, the value to pass as the next
  `afterSequence`. `summary=true` abridges each event: the top-level `input`/`result`/`data` member leaves `raw`
  and is reported as `payloadPreview` (at most 256 characters) and `payloadSize` (UTF-8 bytes), and every other
  string in `raw` is cut to the same length; a payload that is not a JSON object is previewed and `raw` omitted.
  Containers and member names are bounded too: an array or object in `raw` keeps its first 100 entries (a cut object
  gains a `$omitted` member with the number left out, a cut array a last item `{"$omitted": n}`), and a member name
  longer than 256 characters is cut and ends in `…` plus the member's position.
  Paging works with any store: without the insights facet the API reads everything and slices it.
  Neither this route nor the next returns [global step results](authoring-guide.md#global-steps-hashasync); the store
  plane's history route does, because a worker replays from them.
- `GET /workflows/{instanceId}/executions/{executionId}/history/{sequenceNumber}` — one event in full, `404` when
  there is none with that sequence number. Key on the sequence number, not `eventId`: completion events all carry
  `-1`.
- `GET /workflows/{instanceId}/executions/{executionId}/logs?afterSequence=&taskId=&level=&pageSize=` — what the
  execution's workflow and steps logged, oldest first: `[{sequenceNumber, timestamp, level, category, eventId,
  eventName?, message, exceptionText?, taskId?, stepName?}]`. `taskId` keeps one step task's entries (the `eventId` of
  its `StepScheduled` event), `level` is the least severe to return (`Trace` to `Critical`; `400` for anything else).
  `pageSize` is clamped like the list's. Every page with entries carries `X-Next-Sequence`, however short it is (the
  store may return fewer than asked for), and an empty page carries none: read on until then. A reader following a
  running execution passes the `sequenceNumber` of the last entry it received as `afterSequence`. `404` for an unknown
  execution; `501` when the hub's store keeps no logs (`workflow.logs`). Entries exist only where a worker captures them
  (`engine-and-storage.md`). Policy `workflow.logs.read`, its own: `workflow.workflows.read` does not include it, and a
  caller with that alone gets `403`.
- `GET /workflows/{instanceId}/pending` — what the current execution is waiting for: `{events, timers: [{timerId,
  fireAt, eventName?, isExecutionDeadline}]}`. `timers` are those its history records as created and not fired, in
  creation order, and is empty once the instance has finished. `eventName` marks the time limit of a receive for that
  event, and of the execution deadlines only the last one set is listed. A history records no cancellation, so a
  canceled timer (the limit of a receive whose event arrived, or of a step that finished in time) is listed until it
  fires. `events` are the names of the workflow's unanswered `ReceiveEvent` calls as of its last turn, once each; it is
  empty when none is awaited, which every finished instance reports, and `null` when not known rather than none (before
  the first turn, after a rewind until the new execution's first, after a turn on a worker or API that does not publish
  them, and for an entity; the rules are in `engine-and-storage.md`). The route replays
  nothing: events are as the last turn published them. `404` for an unknown instance.
- `GET /workflows/{instanceId}/pending/steps` — which scheduled steps wait for a worker and which one is running them:
  `{steps: [{taskId, name, state}]}`, in scheduling order. `taskId` is the `eventId` of the `StepScheduled` event, and
  `state` is `Queued` or `Running`. A step is listed from the checkpoint that schedules it until its result is queued; one
  whose worker stopped reads `Running` until the lease expires, and one held back for another delivery reads `Queued`.
  Covers the current execution and what it was rewound from, so a finished instance can still list steps: ending an
  execution does not withdraw them. `steps` is `null`, not an error, when the hub's store cannot read its step queue
  (`workflow.stepStates`). `404` for an unknown instance.

**Workflow lifecycle / control** (`MapWorkflowControl`, policies `workflow.workflows.create` /
`workflow.workflows.control` / `workflow.workflows.raiseEvent` / `workflow.workflows.purge`):
- `POST /workflows` — start (`201 Created`, `409 Conflict` on a caller-chosen id already in use). The request
  body accepts `tags` (up to 64 `key:value` entries, each key 1-128 characters with no `:`, each value up to
  1,024 characters), `startAt` (a UTC instant to defer the instance's first dispatch until — it exists
  immediately but is not claimable, and any control message sent before then is held and applied once the
  instance's first turn actually runs), and `reuseIfStatus` (replaces an existing same-id instance only if it is
  currently in this status; must be a terminal status and requires `instanceId` to be set), and `isHidden` (`false` by
  default; [Hidden instances](#hidden-instances)). A validation failure
  on any of these — including sending `reuseIfStatus` with no `instanceId` — is `400`, not a silent no-op.
- `POST /workflows/{instanceId}/terminate`, `/suspend`, `/resume`, `/rewind` — each `202 Accepted`: these queue a
  message, they don't apply synchronously, so `200` would claim a state change that may not have happened yet. `404`
  also for an [id the database refuses](#instance-ids-and-entity-keys-in-addresses).
- `POST /workflows/{instanceId}/raiseEvent/{eventName}` — `202 Accepted`; does not require anything to be
  waiting on the event. An id in `@name@key` form addresses a durable entity and is refused with `409`, nothing sent: an
  event raised at an entity would create it and choose its operation, which the signal policy guards, and this route has
  the raise-event policy only, so the problem body names `POST /entities/{entityName}/signal/{*entityKey}`
  (`workflow.entities.signal`). Raised at a workflow nobody has started it is still accepted, and is not delivered to an
  instance started under that id later if it was already due by then.
- `POST /workflows/terminate`, `/workflows/suspend`, `/workflows/resume` — the same three over a list:
  `{instanceIds, reason?}` with 1 to 100 ids (`400` otherwise), answered `200` with `{results: [{instanceId,
  outcome}]}`, one per id in order. `Accepted` means queued, as above. The others were not: `NotFound` (no such
  instance), `Finished` (already terminal), `Rejected` (a blank id or a durable entity) and `Failed` (the store failed
  for that id). One id's failure does not stop the rest. The state is read before anything is sent, so
  these never queue a message for an id nobody has created. Policy `workflow.workflows.control`.
- `POST /workflows/{instanceId}/restart` — `{overrideInput?, input?, newInstanceId?}`: starts a **new** instance with
  a finished instance's name, version, input, tags and hidden flag (`201 Created`); the original is not changed, and its deadline
  and deferred start are not carried over. The input comes from the recorded history, byte for byte, unless
  `overrideInput` is `true`. `404` for an unknown instance; `409` when it has not finished, is a sub-workflow or a
  durable entity, has no recorded history and `overrideInput` is not set, or `newInstanceId` is taken; `400` for
  `input` without `overrideInput`, or a `newInstanceId` equal to the original or shaped like an entity id. Requires
  **both** `workflow.workflows.create` and `workflow.workflows.control`.
- `POST /workflows/{instanceId}/rerun` — `{expectedExecutionId, sequenceNumber, reason?}`: runs a finished execution
  again from the task that record scheduled (`202 Accepted`; the rules are in `engine-and-storage.md`). Accepted is not
  applied: the worker also replays the history with the registered workflow and may still refuse, which it only logs.
  Policy `workflow.workflows.control`, as for rewind.
- `GET /workflows/{instanceId}/rerun/preview?expectedExecutionId=&sequenceNumber=` — what that request would do,
  without doing it: `{tasksToRun: [{sequenceNumber, taskId, kind, name}], eventsToDeliver, locksToRelease,
  timersToSet: [{timerId, eventName?, isExecutionDeadline, fireAt?}]}`. Approvals asked again are among the tasks;
  `fireAt` is given for the execution deadline only, which keeps its instant. The plan is the one the engine makes
  (`IWorkflowClient.PlanRerunAsync`), read from the persisted history, so what reached the instance after it finished
  is not seen. Requires **both** `workflow.workflows.read` and `workflow.workflows.control`, since it lists what the
  history records. Both routes refuse alike: `404` for an unknown instance; `409` when it is not completed,
  failed or terminated, has moved on from the execution, or the task cannot be run again; `501` when the hub's store
  cannot revive a finished instance or is not set up for it, or a host's own `IWorkflowClient` cannot run again; `400`
  without an execution id or a sequence number. A refusal names its `WorkflowRerunRefusal` in the problem's `refusal`
  member.
- `DELETE /workflows/{instanceId}` — purge one instance; restricted server-side to terminal statuses
  (`Completed`/`Failed`/`Canceled`/`Terminated`) so a running instance's history — which its next turn would
  replay from — can't be destroyed. Reports `404` for "never existed" and `409` for "exists but not terminal,"
  deliberately without naming the actual status (this endpoint requires the purge policy, not the read policy).
- `POST /workflows/purge` — purge by filter: `{createdTimeFrom, createdTimeTo?, completedTimeTo?, runtimeStatus, instanceIds?, limit?}`.
  `completedTimeTo` selects by when an instance finished.
  `runtimeStatus` must name at least one status and only terminal ones, and `limit` must not be negative (`400`).
  `instanceIds` is left out to purge by the other predicates alone; an empty list is refused (`400`).

**Entity reads** (`MapEntityReads`, policy `workflow.entities.read` / `workflow.entities.clean`):
- `GET /entities` — list/search. `includeTotal=true` adds `X-Total-Count`, the number of entities the filter
  matches across every page; `501` without the insights facet.
- `GET /entities/{entityName}/{*entityKey}` — one entity's metadata and, optionally, state. `entityKey` is a
  catch-all segment (not a single path segment) because only the entity *name* rejects `@`; the key is taken
  verbatim and may itself contain `/` or `@` (see Instance ids and entity keys in addresses).
- `GET /entities/{entityName}/backlog/{*entityKey}` — the raw messages queued against an entity (a peek, not a
  claim). `backlog` sits between name and key — the catch-all key must be the last segment in its own template,
  so it can't follow a verb the way workflow control routes do.
- `POST /entities/cleanup` — reports cleanup candidates (orphaned locks, empty entities); **reports only, deletes
  nothing**.

**Entity control** (`MapEntityControl`, policy `workflow.entities.clean` / `workflow.entities.control` /
`workflow.entities.signal`):
- `POST /entities/cleanup/apply` — actually deletes the entities it names that match an empty-entity filter.
  Unrecoverable. `{instanceIds, emptyEntityIdleWindow?, limit?}`. `instanceIds` is **required** and names the only
  entities that may be deleted, for a caller applying what it reviewed: each must still qualify when the call is made, and
  one not named is never deleted. The answer's `deletedInstanceIds` says which were. `limit` caps how many are deleted, not
  which. There is no request meaning "every entity that matches": a missing body, a body without `instanceIds` (or with it
  `null`) and an empty list are each answered `400` with the problem body, and nothing is deleted; so are a `limit` that is
  not positive and an empty id. A server without the `entity.cleanupByIds` feature predates the requirement and ignores
  `instanceIds`, so a client sends an apply only where that feature is reported.
- `POST /entities/{entityName}/forceReleaseLock/{*entityKey}` — force-releases a durable entity's critical
  section held by an instance that will never call the ordinary release path. `400` if the entity isn't
  currently locked.
- `POST /entities/{entityName}/signal/{*entityKey}` — `{operation, input?, deliverAt?}`, `202 Accepted`:
  fire-and-forget, and it creates the entity if it does not exist (`IWorkflowClient.SignalEntityAsync`).
  `deliverAt` holds the signal until that instant. `400` for a bad name or no operation; `501` for a host's own
  `IWorkflowClient` that does not implement signalling. The entity facet is not needed. Policy
  `workflow.entities.signal`.
- `POST /entities/{entityName}/call/{*entityKey}` — `{operation, input?}`, `202 Accepted` with `{instanceId,
  executionId}`: an operation whose reply the caller wants. It starts the built-in entity call workflow
  (`engine-and-storage.md` §4); poll that instance, whose output is the reply and which fails when the operation does.
  `501`, with nothing started, unless a worker that is not stale publishes that workflow in the registry, which takes
  `AddEntityCallWorkflow()` on the worker. Requires **both** `workflow.entities.signal` and
  `workflow.workflows.create`. The workflow's name is reserved: `POST /workflows` refuses it (`400`) and restart
  refuses an instance of it (`409`), since either would choose the entity and operation without the signal policy.
  Rewind and rerun repeat a call already made and stay under `workflow.workflows.control`.

**Workers and definitions** (`MapRegistryReads`):
- `GET /workers` — every worker of the hub, stale ones included: `{workerId, heartbeatInterval, registeredAt,
  lastHeartbeatAt, isStale, definitions: [{kind, name, version?}]}`. A worker is stale after three missed heartbeat
  intervals. Worker ids name hosts by default, hence a policy of its own: `workflow.workers.read`.
- `GET /definitions` — what the workers that are not stale can run: `{kind, name, version?, inputSchema?,
  workerCount}`, one per kind, name and version, with the schema of the worker that registered last. The entity call
  workflow is left out. Policy `workflow.workflows.create`.

Both answer `501` when the hub keeps no worker registry. A worker that does not publish, or an older one, is absent.

The entrypoint's `Features` map holds these flags (`WorkflowApiFeatures`, mirrored for clients by
`WorkflowApiFeatureNames`). A client treats a flag that is absent as `false`: the server predates it.

| Feature | `true` when |
|---|---|
| `workflow.query`, `workflow.purge`, `workflow.historySummary`, `workflow.pending`, `workflow.bulkControl`, `workflow.restart`, `workflow.hidden` | the hub's store reads state (`IWorkflowStateStore`). `workflow.historySummary` covers history paging, the summary and the one-event route. |
| `workflow.trend`, `workflow.runs`, `workflow.children` | the store implements the insights facet (`IWorkflowInsightsStore`) |
| `entity.query`, `entity.cleanupByIds` | the store implements the entity facet (`IWorkflowEntityStore`) |
| `entity.count` | the store implements both the entity and the insights facet |
| `workflow.stepStates` | the store implements `IWorkflowStepQueueStore`. The HTTP store always does, and answers unknown when its server cannot read the queue. |
| `workflow.logs` | the store implements `IWorkflowLogStore`. The HTTP store always does, and the read answers `501` when its server keeps none. |
| `workflow.rerun` | the store can revive a finished instance (`CanReviveForRerun`). The HTTP store always says so, and learns otherwise only on sending. |
| `workflow.events` | the store implements `IWorkflowChangeFeed`, which the instance's events stream and the store plane's change stream follow. The HTTP store always does, and a watch against a server without it hears nothing after its first resync. |
| `worker.list`, `definition.list`, `entity.call` | the store implements `IWorkflowWorkerRegistry`. Whether a worker runs entity calls is only known on making one. |
| `workflow.suspendResume`, `entity.signal`, `hub.list` | always |
| `admin` | the admin plane is mapped |
| `admin.apiKeys` | the admin plane is mapped and an `IWorkflowApiKeyStore` is registered |
| `admin.maintenance` | the admin plane is mapped and the store implements `IWorkflowStoreMaintenance` |
| `approvals` | the approval routes are mapped and the store implements `IWorkflowApprovalStore` |

`workflow.suspendResume` and `entity.signal` need nothing to be probed: `/suspend`, `/resume`, `/raiseEvent/{eventName}`
and the signal route go through the always-registered `IWorkflowClient`, never an optional store facet. The three
approval policies are listed under `Authorized` whether or not the routes are mapped, like `workflow.admin`.

### Hidden instances

An instance can be hidden: left out of listings, and still reachable by its id and among the children of its parent. A
workflow's sub-workflows are hidden unless it asks otherwise
([authoring guide](authoring-guide.md#sub-workflows)); an instance started over the API is hidden only when the start
says so.

| Request | Hidden instances |
|---|---|
| `GET /workflows`, `/workflows/counts`, `/workflows/counts/trend`, `/runs` | left out unless `includeHidden=true` |
| `GET /workflows/{instanceId}` and what hangs below it, `GET /workflows/{instanceId}/children` | always returned |
| `POST /workflows` | `isHidden: true` creates a hidden instance |
| `POST /workflows/{instanceId}/restart` | the new instance keeps the flag; a sub-workflow is refused with `409` |

Every instance response reports `isHidden`. A rewind and a run again from a task keep it too. Hiding keeps lists
readable; it is not access control, since anyone who may list may ask for hidden instances.

A server that knows hidden instances reports the feature `workflow.hidden`. An older one ignores both `includeHidden`
and `isHidden`, and would create a **visible** instance, so a client sends either only where the feature is reported. An
older server's responses carry no `isHidden`, which the client reads as `false`.

### Store plane (opt-in)

Mapped by `WorkflowStoreEndpoints.MapWorkflowStoreEndpoints` (`src/workflow/Api/Endpoints/WorkflowStoreEndpoints.cs`)
when a host calls `MapWorkflowStoreApi` (§1). This is the complete engine-facing `IWorkflowStore` wire protocol —
what an `HttpWorkflowStore` (a worker that can't reach the backing database directly, e.g.
`samples/Web/WorkflowWorker`) talks to instead of a local provider. Every route below requires the single coarse
`workflow.store` policy, pinned to API-key authentication only (§3); SPI types travel on the wire directly rather
than through a human-facing DTO, since this is a faithful proxy to the storage SPI, not a caller-facing shape.

- **Claim** — `POST /store/claim/workflow`, `POST /store/claim/step`. Long-poll: waits up to a caller-supplied
  `receiveTimeout`, server-clamped to 60 seconds (`WorkflowStoreEndpoints._maxReceiveTimeout`) regardless of what
  the caller requests, since the SPI already documents a claim as "wait up to" and the dispatchers' own default
  fetch timeout is 30 seconds.
- **Lease** — `POST /store/renew/workflow`, `POST /store/renew/step`, `POST /store/abandon/workflow`,
  `POST /store/abandon/step`, `POST /store/release/workflow`.
- **Commit** — `POST /store/checkpoint`, `POST /store/complete-step`, `POST /store/create-workflow`,
  `POST /store/send-messages`, and `POST /store/send-messages/rerun` (messages that ask a finished instance to run
  again; same body, on a route of its own so an older server answers `404` and queues nothing, and `501` when the hub's
  store cannot revive one). `complete-step` and both send routes answer `400`, and queue nothing, for a message that
  carries an approval's result: a decision goes through resolve, which checks that the approval still accepts one. A
  checkpoint, on either route, answers `409` for a lost lease, `503` for a store that is unavailable (a deadlock, a lost
  connection) or misconfigured (a missing permission or table) and `400` for any other store failure. `HttpWorkflowStore`
  reads a `5xx` as transient, which the engine retries without counting toward poisoning a workflow, as it does for both
  kinds in process, and a `400` as permanent, which it does count.
- **Logs** — `POST /store/logs` appends to one execution's log (`WorkflowLogAppendRequest`, the limits included; `204`,
  also for an instance that no longer exists, which stores nothing) and `POST /store/logs/query` reads it
  (`WorkflowLogQuery`). Both `501` when the hub's store does not implement `IWorkflowLogStore`. An append's limits are
  clamped to 32 KB per entry and 10,000 entries per execution: a larger request is cut to them, not refused. The read
  needs the plane's `workflow.store`, as every route here does, not `workflow.logs.read`.
- **Workers** — `POST /store/workers/register`, `/heartbeat`, `/remove` and `GET /store/workers`. Registrations come
  from workers and are untrusted: one outside `WorkflowWorkerRegistryLimits`, or a request body over its size limit, is
  refused. All answer `501` when the hub's store does not implement `IWorkflowWorkerRegistry`.
- **State** — `GET /store/state/{instanceId}`, `GET /store/state/{instanceId}/executions`,
  `GET /store/state/{instanceId}/executions/{executionId}/history`, `GET /store/state/{instanceId}/steps` (the queued step
  messages and which are running; `501` when the hub's store does not implement `IWorkflowStepQueueStore`),
  `POST /store/query`,
  `POST /store/query/counts`, `POST /store/purge`. `query`/`query/counts`/`purge` are `POST`, not `GET`/`DELETE`,
  because their filter shape (`WorkflowQuery`/`WorkflowPurgeFilter`) doesn't fit a query string; `PageSize` and
  an unlimited `purge` batch are both server-clamped the same way the control plane's `/workflows` list is.
- **Approvals** — `POST /store/checkpoint/approvals` (a checkpoint that opens or closes approvals; same body as
  `/store/checkpoint`, on a route of its own so an older server answers `404` and applies nothing),
  `GET /store/approvals/{approvalId}` (`204` when there is none), `POST /store/approvals/query`,
  `POST /store/approvals/resolve` (every outcome is a `200` naming it; a `Deny` without a reason is `400`), and
  `POST /store/approvals/notices/claim`, `/acknowledge` (`409` for a stale lease) and `/abandon`. Each answers `501`
  when the hub's store does not implement `IWorkflowApprovalStore`.
- **Changes** — `GET /store/changes?instanceId=` follows what the hub's `IWorkflowChangeFeed` signals as server-sent
  events: every instance of the hub, or the one `instanceId` names, which need not exist yet (no instance is looked up;
  blank is `400`). The frames, the heartbeat, the first `resync` and the `Accept: text/event-stream` note are those of
  `GET /workflows/{instanceId}/events` (§2), written by the same code. `501` when the hub's store does not implement
  `IWorkflowChangeFeed`. It is a route of this plane so that a worker's key needs **`workflow.store` and nothing else**
  to receive change signals; a JWT is refused, as everywhere here.

33 routes in total.

### Admin plane (opt-in)

Mapped by `WorkflowAdminEndpoints.MapWorkflowAdminEndpoints` (`src/workflow/Api/Endpoints/WorkflowAdminEndpoints.cs`)
when a host calls `MapWorkflowAdminApi` (§1). Every route requires the `workflow.admin` policy, pinned to JWT
bearer authentication only (§3) — an API key, including one this plane just issued, can never satisfy it:

- `POST /admin/create` — creates a task hub's backing resources.
- `DELETE /admin` — deletes a task hub. Also revokes every key listed for the route's own `{taskHub}` segment, since a
  dynamic key is addressed by that segment, which can differ from the store's `HubName`; the PostgreSQL store itself
  deactivates the keys of a hub it has a row for (`SP_DELETE_HUB` of the `workflow` scripts).
- `POST /admin/keys` — issues an API key. A raw key is `wfk_`, a 12-character public id, `_` and the secret; the first
  16 characters are shown in listings and the secret never is. How the PostgreSQL key store keeps and verifies it, and
  what it needs from the host, is [below](#keys-of-the-postgresql-key-store).
- `DELETE /admin/keys/{keyId}` — revokes an API key. The PostgreSQL key store needs the
  [key admin role](../database-setup.md#workflow-api-key-admin-role) for it.
- `GET /admin/keys` — lists a hub's API keys.
- `POST /admin/maintenance` — runs one round of the hub's store maintenance and answers when it ends: `204`, `409`
  while another round is already running, `501` for a store without maintenance. PostgreSQL partitions are shared by
  every hub in the database, so a round reaches beyond `{taskHub}`; one round runs at a time per database, scheduled
  rounds included. Canceling the request stops the round. A round the database refuses to detach or drop a partition for
  ([the maintenance role](../database-setup.md#workflow-partition-maintenance-role)) does the rest of its work and then
  answers `500` with a problem that says the partition step was refused and that the role of the maintenance connection
  must be a member of `goldbull_owner`. The database's own text stays in the server log.

6 routes in total, for 38 routes across the store and admin planes combined.

#### Keys of the PostgreSQL key store

The server keeps only an HMAC-SHA3-256 of the hub name and the key, computed in the API host under a **pepper**: a
secret the host holds and the database does not. The database never receives the key. A key authorizes the one hub it
was issued for, and a stored value copied to another hub does not verify.

Validating a presented key costs about 1.4 µs in the API host and one indexed lookup in the database; nothing is
cached, so a revocation takes effect on the next request. A key configured in `Authentication:ApiKeys` is compared in
memory and costs the database nothing. The API does not limit the rate of attempts; do that in front of it or with
`UseRateLimiter`.

**The pepper is required.** Set `PostgreSqlApiKeyStoreOptions.Pepper` through `AddPostgreSqlApiKeyStore` (the sample
host binds the section `ApiKeyStore`, so `ApiKeyStore:Pepper`, or the environment variable `ApiKeyStore__Pepper`) to at
least 32 random bytes as base64, for example the output of `openssl rand -base64 32`. Take it from a secret source,
never from a committed settings file, give **every instance** the same one, and keep it backed up. It is checked when
the host starts.

**The host needs SHA-3**: Linux with OpenSSL 1.1.1 or later, or Windows build 25324 or later (Windows 11 24H2, Windows
Server 2025). On macOS, Windows Server 2022 and earlier Windows releases a host that registers the key store refuses to
start; configured keys and JWT work there.

**Rotating the pepper** keeps every key valid until it is replaced. `PepperVersion` (default 1) is stored with each key,
and up to three further peppers are accepted for validation (`AcceptedPeppers`, in the sample
`ApiKeyStore:AcceptedPeppers:0:Version` and `ApiKeyStore:AcceptedPeppers:0:Value`):

1. Generate a new pepper and add it to `AcceptedPeppers` under the next version on every instance, then roll out. New
   keys still use the old one, and every instance can verify both.
2. Make the new pepper `Pepper` and `PepperVersion`, move the old one into `AcceptedPeppers`, and roll out. New keys use
   the new pepper.
3. Reissue the active keys that still carry the old version (the owner of the tables lists them with
   `SELECT hub_name, id FROM workflow.api_keys WHERE is_active AND pepper_version = 1`, with the old version's number),
   then revoke the old ones.
4. Remove the old pepper from `AcceptedPeppers`.

Do not merge steps 1 and 2: a key issued on an updated instance would fail on one that is still being rolled.

- **A lost pepper** cannot be recovered: every issued key stops validating (configured keys and JWT keep working).
  Configure a new pepper under a new version and issue every key again.
- **A leaked pepper** reveals no key, because a key's secret is 256 random bits. Together with the right to run the
  key routines in the database it lets someone register a working key, and together with a copy of the table it lets
  someone test a candidate key offline. Rotate it.

### Approval routes (opt-in)

Mapped by `WorkflowApprovalEndpoints.MapWorkflowApprovalEndpoints` when a host calls `MapWorkflowApprovalApi` (§1), for
the people and services that decide what workflows ask for
([`engine-and-storage.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/engine-and-storage.md)). Every route is limited to the caller's approval groups (§3): an
approval outside them answers exactly as one that does not exist, `404` and no list row.

- `GET /approvals` (`ListApprovals`, `workflow.approvals.read`) — `{approvals, continuationToken?}`, oldest request
  first. `status` and `groupName` are repeatable; `groupName` only narrows the caller's own groups. `instanceId`,
  `pageSize` (clamped like the workflow list's) and `continuationToken`. The store filters by group before it pages, and
  no total is reported. A caller in no group gets an empty page. `400` for an unknown status or a token the store did not
  issue.
- `GET /approvals/{approvalId}` (`GetApproval`, `workflow.approvals.read`) — `{approvalId, instanceId, executionId,
  taskScheduledId, groupName, description, requestedAt, expiresAt, status, reason?, decidedBy?,
  completedAt?}`.
- `POST /approvals/{approvalId}/decision` (`DecideApproval`, `workflow.approvals.decide`, a signed-in user only) —
  `{decision: "Approve" | "Deny", reason?}`. `202` once recorded and queued to the workflow; `400` for any other
  decision or a `Deny` without a reason; `409` once decided or closed; `410` once expired. The caller's user id is
  recorded as `decidedBy`.

All three answer `501` when the hub's store does not implement `IWorkflowApprovalStore`, and `404` for an unknown hub.
They need a keyed `IWorkflowApprovalClient` per hub, which `AddWorkflowClient` registers. They honour the same opt-in
CORS policy as the control plane.

## 3. Authorization model

Authorization is **fine-grained per operation**, not a coarse role model:
`WorkflowApiPolicies` (`src/workflow/Api/Security/WorkflowApiPolicies.cs`) declares eighteen named policies —
`workflow.discovery.read`, `workflow.hubs.list`, `workflow.workflows.{list,read,create,control,raiseEvent,purge}`,
`workflow.logs.read`, `workflow.entities.{read,clean,control,signal}`, `workflow.workers.read`,
`workflow.approvals.{read,decide}`, plus the two coarse plane-level policies `workflow.store` and
`workflow.admin` — one per route group above (control-plane policies fine-grained per operation, the store and
admin planes each a single policy since their caller is a worker's or provisioner's credential, not a varying
human/service scope), each requiring a scope claim of the same name. `EndpointPolicyCoverageTests` enumerates
every mapped endpoint and asserts it carries a policy, since the cost of fine-grained policies is that a new
endpoint which forgets one would otherwise ship unprotected silently.

Two server-side authentication handlers are actually implemented, selected per request by a policy scheme
(`WorkflowApiSecurityExtensions.AddWorkflowApiSecurity`,
`src/workflow/Api/Security/WorkflowApiSecurityExtensions.cs`):

- **JWT bearer**, via `AddJwtBearer` against `WorkflowApiAuthenticationOptions.Authority`/`Audience`. Both are
  required when authorization is enabled. A missing `Audience` leaves audience validation on with nothing to match,
  so every bearer token is refused (`IDX10208`) and every JWT request answers `401`; the startup check turns that into
  a configuration error that names the setting. Inbound claim mapping is off (`MapInboundClaims = false`), so
  claims keep the names the issuer gave them: `scp` (how Microsoft Entra ID carries delegated scopes) stays `scp`,
  and `sub`, `oid` or `roles` are not renamed to the long `ClaimTypes` URIs.
- **API key**, via `ApiKeyAuthenticationHandler` (`src/workflow/Api/Security/ApiKeyAuthenticationHandler.cs`)
  — a dedicated `X-API-Key` header (never `Authorization: ApiKey`, so it never collides with the Bearer scheme),
  checked with `CryptographicOperations.FixedTimeEquals` against `WorkflowApiAuthenticationOptions.ApiKeys`. A
  match synthesizes the same `scope`/`scp` claim shape a JWT carries, so it's subject to the identical
  per-operation `ScopeRequirement` policy check. **Always registered**, even when a deployment configures zero
  static keys (`WorkflowApiSecurityExtensions.AddWorkflowApiSecurity`) — the `workflow.store` policy is pinned to this scheme
  (below), so it must be resolvable even for a deployment relying entirely on admin-issued dynamic keys. A
  request without `X-API-Key` is dispatched to the JWT bearer scheme instead (`AddPolicyScheme`'s
  `ForwardDefaultSelector`), so a Bearer-JWT caller never touches this handler; a deployment with no configured
  keys at all simply fails every `X-API-Key` attempt rather than never registering the scheme. A presented key that no
  configured key matches is looked up in a registered `IWorkflowApiKeyStore` only when it is at least 32 characters
  long: a store of your own must not issue a shorter one.
  With authorization enabled, `AddWorkflowApi` refuses to start when a configured key has a blank `Key`, blank `Scopes`
  or a blank name in `HubNames`.

`workflow.store` additionally requires the `ApiKey` scheme specifically, and `workflow.admin`, `workflow.hubs.list`
and `workflow.approvals.decide` require the JWT bearer scheme specifically
(`WorkflowApiSecurityExtensions.AddPolicies`) — an API key can never satisfy `workflow.admin` (key issuance would
otherwise be able to mint more keys), and a JWT can never satisfy `workflow.store` regardless of the scopes either
credential carries.

**Who may follow changes.** The two event streams (§2) ask for different credentials, because they serve different callers:

| Route | Policy (scope) | Credential | Answers |
|---|---|---|---|
| `GET /workflows/{instanceId}/events` | `workflow.workflows.read` | JWT bearer or API key holding the scope | `404` unknown hub or instance, `501` without a change feed |
| `GET /store/changes?instanceId=` | `workflow.store` | API key only (a JWT is `401`) | `404` unknown hub, `400` blank `instanceId`, `501` without a change feed |

A key with only `workflow.workflows.list` or `workflow.workflows.read` is `403` on the store plane's stream, and a worker's
key with `workflow.store` alone is `403` on the instance's.

**A decision needs a signed-in user.** An application's own token is a JWT too, so `workflow.approvals.decide` also asks
`IWorkflowApprovalUserResolver` who the user is. The default takes the `sub` claim and refuses a token with
`idtyp: app`, or whose subject is its own `client_id`, `azp`, `appid` or `cid`. Issuers differ in how they mark such a
token: register a resolver of the host's own where the default would take one for a user.

**Approval groups.** A scope opens an approval route; `IWorkflowApprovalAuthorizer.GetGroupsAsync(caller, taskHub)` says
which approvals it shows. It fails closed: with none registered every caller is in no group, and one that throws fails
the request. `AddWorkflowApprovalClaimAuthorizer(claimType)` registers one that takes each claim of that type as one
group name, the same in every hub; an API key carries no such claim. Group names are compared without regard to case,
and there is no wildcard.

Both handlers feed the same `ScopeRequirement`/`ScopeAuthorizationHandler` pair
(`src/workflow/Api/Security/ScopeRequirement.cs`, `ScopeAuthorizationHandler.cs`) — hand-rolled rather than
`RequireClaim`, because a scope claim is a *space-delimited list*; a plain claim-value comparison only matches a
caller holding exactly one scope, a failure mode invisible until a real token carries two.

**Both credential types can additionally be scoped to specific task hubs**, since every policy sits under the
same `{taskHub}` route group and a credential meant for one tenant should not authenticate against another's:

- A static API key: `WorkflowApiKeyOptions.HubNames` (`IReadOnlyList<string>`, empty — the default — authorizes
  every hub, matching every key configured before this existed). `ApiKeyAuthenticationHandler` checks it
  immediately after the key's constant-time secret comparison already succeeded, so it adds no new timing
  side-channel; a restricted key presented against the wrong hub fails outright (`401`) rather than falling
  through to a dynamic-key store, since naming specific hubs on a static key is an explicit administrative
  choice. A mismatch logs `WorkflowApiSecurityLog.StaticApiKeyHubMismatch` at `Warning` — a real credential
  presented against the wrong tenant is a stronger signal than an ordinary key/scope denial.
- A JWT bearer token: a `workflow_hub` claim, space-delimited like `scope`. No standard claim exists for this, so
  it's this API's own convention. `HubRequirement`/`HubAuthorizationHandler`
  (`src/workflow/Api/Security/HubRequirement.cs`, `HubAuthorizationHandler.cs`) mirror
  `ScopeRequirement`/`ScopeAuthorizationHandler`'s shape and are registered as an extra requirement on every
  policy that has a hub in its route, covering the control and admin planes and the approval routes in one call; the
  hub list has none and filters its answer by the claim instead. Absent claim is unrestricted, matching every token
  minted before this claim existed; a claim *present* but the route's hub unresolvable from the authorization
  resource fails closed rather than defaulting to allow.

Purely additive and backward-compatible either way: a deployment that never sets `HubNames` or issues a
`workflow_hub` claim sees no behavior change. Neither mode requires the other — a deployment can restrict static
keys, JWTs, both, or neither, independently. There is no "require a hub claim" hard-fail mode yet (a natural
follow-up mirroring `DisableAuthorization`'s existing flag shape); issuing the `workflow_hub` claim itself is
entirely up to the external OIDC `Authority` — this API can enforce the claim when present but cannot compel an
issuer to populate it, which is a deployment-side coordination concern, not something solved here.

**The OpenAPI document** is served without a credential, which is what client generators and tools expect: it describes
operations and shapes and carries no data. `WorkflowApiAuthenticationOptions.RequireAuthorizationForOpenApi` (off by
default) serves it only to a bearer token holding `workflow.hubs.list`; an API key does not satisfy it, and the option
has no effect while authorization is disabled.

`WorkflowApiAuthenticationOptions.DisableAuthorization` is a development-only escape hatch that fails at startup
(not silently) outside `IHostEnvironment.IsDevelopment()` — every policy is still registered and every endpoint
still names one, just without the requirement, so the bypass can't hide an endpoint whose policy was never
registered.

This is the server-side half only. How the Blazor screens obtain and attach a credential — sign-in on their host with
OpenID Connect, and a forwarder for pages that run in the browser — is in
[`docs/guide/ui/workflow-screens.md` §9 Authentication](../ui/workflow-screens.md#9-authentication).

## 4. Contract stability: the OpenAPI shape golden

Contributor material, moved to [docs/dev/workflow/rest-api-and-clients.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/workflow/rest-api-and-clients.md#4-contract-stability-the-openapi-shape-golden).

## 5. Hosting it

`samples/Web/WorkflowApi/Program.cs` is the reference host: an explicit `Program` class with `Main`, public so that
`WebApplicationFactory<Program>` can name it from test assemblies. Its registration sequence:

```csharp
namespace GoldBull.Web.WorkflowApi;

public sealed class Program
{
    private static async Task Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

        // Read eagerly, before Build(): TaskHubs decides which storage providers this host registers,
        // and that registration must also happen before Build().
        WorkflowApiOptions apiOptions = builder.Configuration
            .GetSection(WorkflowApiOptions.SECTION_NAME)
            .Get<WorkflowApiOptions>() ?? new WorkflowApiOptions();

        builder.Services.AddWorkflowApi(apiOptions, builder.Environment);

        // Opt-in: with no authorizer nobody may read or decide an approval.
        string? approvalGroupClaimType = builder.Configuration["Approvals:GroupClaimType"];
        if (!string.IsNullOrWhiteSpace(approvalGroupClaimType))
        {
            builder.Services.AddWorkflowApprovalClaimAuthorizer(approvalGroupClaimType);
        }

        // One keyed PostgreSQL store per configured task hub; {taskHub} selects among them at request time.
        foreach ((string routeSegment, TaskHubOptions hub) in apiOptions.TaskHubs)
        {
            if (string.IsNullOrWhiteSpace(hub.ConnectionString))
            {
                throw new InvalidOperationException(
                    $"{WorkflowApiOptions.SECTION_NAME}:TaskHubs:{routeSegment}:ConnectionString is required.");
            }

            builder.Services.AddNpgsqlDataSource(hub.ConnectionString, serviceKey: routeSegment);
            builder.Services.AddPostgreSqlWorkflowStore(
                configureOptions: store =>
                {
                    store.HubName = hub.HubName ?? routeSegment;
                    if (hub.LeaseDuration is { } leaseDuration)
                    {
                        store.LeaseDuration = leaseDuration;
                    }
                },
                serviceKey: routeSegment,
                npgsqlDataSourceServiceKey: routeSegment);
            builder.Services.AddWorkflowClient(serviceKey: routeSegment);
        }

        // Opt-in: run-time API keys live in one database; without it only configured keys authenticate. The key store
        // also needs ApiKeyStore:Pepper, from a secret source and the same on every instance, or the host does not start.
        string? apiKeyConnectionString = builder.Configuration["ApiKeyStore:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(apiKeyConnectionString))
        {
            const string ApiKeyDataSource = "api-key-store:data-source";
            builder.Services.AddNpgsqlDataSource(apiKeyConnectionString, serviceKey: ApiKeyDataSource);
            builder.Services.AddPostgreSqlApiKeyStore(
                options => builder.Configuration.GetSection("ApiKeyStore").Bind(options),
                ApiKeyDataSource);
        }

        WebApplication app = builder.Build();
        app.MapWorkflowApi();

        // Both opt-in and independent of each other -- see WorkflowApiOptions.EnableStore/EnableAdmin.
        if (apiOptions.EnableStore)
        {
            app.MapWorkflowStoreApi();
        }

        if (apiOptions.EnableAdmin)
        {
            app.MapWorkflowAdminApi();
        }

        if (apiOptions.EnableApprovals)
        {
            app.MapWorkflowApprovalApi();
        }

        await app.RunAsync().ConfigureAwait(false);
    }
}
```

(Trimmed: the real host also wires OpenTelemetry export and a `/health` endpoint via `AddWorkflowObservability`/
`AddWorkflowStoreHealthCheck`, orthogonal to the API surface this doc covers, and for the Development environment only
accepts `Approvals:DemoGroup`, which puts every caller in one approval group.)

**Telemetry and health.** `AddWorkflowObservability(options => ...)` exports the engine's spans and metrics.
`WorkflowObservabilityOptions` has `ServiceName` (`GoldBull.Workflow`), `OtlpEndpoint` (`null`, which exports nothing
over OTLP), `IncludeAspNetCoreInstrumentation` (`true`), and `ConfigureTracing` and `ConfigureMetrics` for exporters and
sources of your own, such as those of your store provider. `AddHealthChecks().AddWorkflowStoreHealthCheck(name,
serviceKey)` adds a health check of a registered store.

`WorkflowApiOptions` (`src/workflow/Api/Configuration/WorkflowApiOptions.cs`) binds from the
`WorkflowApi` configuration section and has seven parts:

- `RoutePrefix` — defaults to `/v1/api`.
- `TaskHubs` — `IReadOnlyDictionary<string, TaskHubOptions>`, keyed by route segment (never `hubs`, the hub list). `TaskHubOptions` carries
  `ConnectionString` (required, checked at startup, not `required` on the property itself — the config binder's
  source generator can't satisfy a `required` member), an optional `HubName` (the name recorded in storage,
  when it needs to differ from the public route segment), and an optional `LeaseDuration` (overrides the storage
  provider's own default for this hub only).
- `Authentication` — a `WorkflowApiAuthenticationOptions` (§3): `Authority`, `Audience`,
  `RequireHttpsMetadata`, `DisableAuthorization`, and `ApiKeys`.
- `EnableStore` — defaults to `false`. Whether the host should also call `MapWorkflowStoreApi` (§2). Read by the
  host itself, not by `AddWorkflowApi`/`MapWorkflowApi` — mapping the store plane is always a separate,
  explicit call.
- `EnableAdmin` — defaults to `false`, independent of `EnableStore`. Whether the host should also call
  `MapWorkflowAdminApi` (§2).
- `EnableApprovals` — defaults to `false`. Whether the host should also call `MapWorkflowApprovalApi` (§2).
- `EventHeartbeatInterval` — a `TimeSpan`, `00:00:15` by default. How long an events stream (§2), the instance's or
  the store plane's, may be quiet before the API writes a `: keepalive` comment line to it. Must be above zero and at most 60 seconds, or `AddWorkflowApi`
  throws: the heartbeat has to come well within the 100 seconds after which the UI's forwarder cuts a quiet connection
  (and any proxy's own limit), and the longest bound keeps it so. A shorter one costs a few bytes per stream per
  interval and tells the API sooner that a reader has gone away.
- `Cors` — a `WorkflowApiCorsOptions`. `AllowedOrigins` is empty by default, which configures no CORS at all. Each
  entry is an exact origin (scheme, host, non-default port; no trailing slash) that a browser may call the control and
  admin planes and the approval routes from, with any method, sending `Authorization` and `Content-Type` and reading
  `X-Total-Count`, `Location` and `X-Next-Sequence`; no cookies or other browser credentials, and no `X-API-Key`. The
  store plane is never opened.
  `*`, alone or among other entries, fails startup.
  `MapWorkflowApi` adds `UseCors()` ahead of authentication, so a host adds nothing. A client reaching the API
  server-side or through a same-origin proxy needs none of this.

```jsonc
// appsettings.json
{
  "WorkflowApi": {
    "RoutePrefix": "/v1/api",
    "TaskHubs": {
      "default": { "ConnectionString": "Host=localhost;Database=workflow;..." }
    },
    "Authentication": {
      "Authority": "https://issuer.example.com",
      "Audience": "workflow-api",
      "ApiKeys": [
        {
          "Key": "...",
          "Scopes": "workflow.workflows.read workflow.workflows.list",
          "HubNames": [ "default" ]
        }
      ]
    }
  }
}
```

Note the `AddWorkflowApi`/`MapWorkflowApi` split: `AddWorkflowApi` must run before `Build()` (it registers
services), while a task hub's store/client registrations must *also* happen before `Build()` — but
`MapWorkflowApi` itself just needs to run after `Build()`, reading the same `WorkflowApiOptions` singleton the
host already bound, so the host's provider-selection loop and the library's route-mapping necessarily agree on
which task hubs exist.

## 6. The Refit client

[`docs/dev/code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md#http-client-patterns-refit) requires every HTTP client in this repository to be an interface written by hand with
Refit attributes. Refit generates the implementation; the interface is not generated from the API's OpenAPI document,
because no OpenAPI generator in use here (NSwag, Kiota) emits Refit, and a generated client would be a second client
style in a code base that requires one. `IWorkflowApiClient`
(`IWorkflowApiClient*.cs` in `src/workflow/Api/Client/`) is that hand-written interface for the control plane, and
`IWorkflowAdminApiClient` the separate one for the admin plane — both kept honest by the same contract golden described
in §4, plus `ClientContractParityTests`.

Every method returns `ApiResponse<T>` rather than the bare payload, deliberately: the list endpoint carries its
total in the `X-Total-Count` header, and several operations answer `501` for a capability the deployment lacks
(§7) — both invisible to a caller handed only a deserialized body. `WorkflowApiContracts.cs`
(`src/workflow/Api/Client/WorkflowApiContracts.cs`) declares the client's own DTOs rather than sharing the
server's internal contract types (`Contracts/WorkflowContracts.cs`) — a client that referenced the server's types directly would
compile against whatever the server happens to be right now, hiding the fact that it's talking over a wire to a
*version* of an API. One notable divergence from the server DTOs: `WorkflowInstanceResponse.Status` is a `string`
client-side (not the server's `WorkflowStatus` enum) — binding it to a local enum would throw on any status value
added server-side, turning a forward-compatible server addition into an outage for every already-deployed client.
The same reasoning extends to the newer fields: `ListWorkflowsAsync`/`CountWorkflowsAsync`'s `runtimeStatus`
parameter and `StartWorkflowRequest.ReuseIfStatus` are both `string`/`string[]`, not `WorkflowStatus`, for the
identical forward-compat reason — this client declares no dependency on the engine's own status type at all
(`Workflow.Api.Client` carries zero `ProjectReference`s by design). `ListWorkflowsAsync`/`CountWorkflowsAsync`'s
`tag` parameter and `StartWorkflowRequest.Tags`/`StartAt` mirror the REST fields described in §2 directly.

For [hidden instances](#hidden-instances) the client has `StartWorkflowRequest.IsHidden`,
`WorkflowInstanceResponse.IsHidden`, `WorkflowApiFeatureNames.WORKFLOW_HIDDEN` and a `bool? includeHidden` parameter on
`ListWorkflowsAsync` (after `sort`), `CountWorkflowsAsync`, `GetWorkflowTrendAsync` and `ListWorkflowRunsAsync`, in each
case before the cancellation token.

Register it with `AddWorkflowApiClient`
(`src/workflow/Api/Client/WorkflowApiClientServiceCollectionExtensions.cs`), which configures a
matching `System.Text.Json` serializer (camelCase, nulls omitted, enums as strings) — deliberately not a default,
since a mismatch here deserializes silently into empty objects rather than throwing:

```csharp
services
    .AddWorkflowApiClient(new Uri("https://workflow-api.internal"))
    .AddHttpMessageHandler<MyCredentialHandler>(); // your own DelegatingHandler: attaches a bearer/API-key credential
```

No authentication is attached inside `AddWorkflowApiClient` itself — how a credential is obtained differs per
caller (interactive OIDC for a browser-backed host, a service's own credentials for a daemon), so
`configureClient` and the returned `IHttpClientBuilder` are the seam for attaching one. `Workflow.Ui` does not use this
registration: `AddUiApiClient` builds its clients in the user's scope and attaches the user's credential
([`docs/guide/ui/shell.md`](../ui/shell.md#5-sign-in-and-api-calls)).

**These clients write no request records.** The three registrations (`AddWorkflowApiClient` and the two below) remove the
loggers of `IHttpClientFactory`, whose records hold header values, the bearer token among them
([HTTP client logging](../logging.md#18-http-client-logging)). To have the default records back, call
`.AddDefaultLogger()` on the returned builder, and only where the token may be written to the log. **Breaking:** these
clients logged their requests before.

`AddWorkflowAdminApiClient` registers the admin client the same way, and `AddWorkflowApprovalApiClient` the
`IWorkflowApprovalApiClient` of the approval routes, a separate interface so that the main client does not depend on
routes a host may not map. A host that has to build a client itself, per user scope for example, uses
`WorkflowApiClientFactory.Create` / `CreateAdmin` / `CreateApprovals` over its own `HttpClient`; the settings are those
of the registered clients. Either way a path on the base address stays in front of every route
(`https://host/_api/workflow/` calls `/_api/workflow/v1/api/...`), with or without a trailing slash. Routes are fixed
at `/v1/api/...`, so a server with another `RoutePrefix` is not reachable with these clients.

**Request timeout.** A call that the API does not answer within `WorkflowApiClientOptions.RequestTimeout` fails instead
of waiting for the 100 seconds of `HttpClient`'s own timeout, which a screen rendered on the server would sit through. It is
30 seconds by default, more than zero and at most 10 minutes (validated when the options are read), and binds from
`WorkflowApi:RequestTimeout` (`00:00:45`); a host that registers a client itself sets it with
`services.Configure<WorkflowApiClientOptions>`. The failure is an `HttpRequestException` whose inner exception is a
`WorkflowApiTimeoutException` (a `TimeoutException`; "The workflow API did not answer within 30 seconds.", with the
limit in `Limit`), which the generated client hands back in `ApiResponse<T>.Error` like any API that cannot be reached.
The exception has its own type because the framework also throws a `TimeoutException` when a connection cannot be made:
the screens look for `WorkflowApiTimeoutException` (`WorkflowApiTimeoutException.FindIn`) to say "did not answer within 30
seconds. Try again." and keep "could not be reached" for an API that really could not be reached. It is a `DelegatingHandler` (`WorkflowApiTimeoutHandler`) and not `HttpClient.Timeout` on purpose: that one ends
a request with a `TaskCanceledException`, an `OperationCanceledException` that a screen reads as "the user left the
page" and answers with nothing, so an API that hangs would leave a spinner for good. The handler links its own timeout to the
request and turns only its own expiry into the failure above; a cancellation by the caller stays an
`OperationCanceledException`. It limits the wait for the answer, as `HttpClient.Timeout` does: a body that is already
arriving is not cut, and a request that asks for `text/event-stream` passes through untouched, because the stream stays
open by design (the live view bounds its own connect at 15 seconds). `AddWorkflowApiClient`, `AddWorkflowAdminApiClient`,
`AddWorkflowApprovalApiClient` and `AddWorkflowUi` register the handler outside the handlers a host adds, and leave
`HttpClient.Timeout` infinite so that the handler is the one limit (a `configureClient` hook that sets one wins).
`WorkflowApiClientFactory` builds no pipeline, so a host that builds the `HttpClient` itself puts a
`WorkflowApiTimeoutHandler` in front of its primary handler, or calls `AddWorkflowApiRequestTimeout` on its named client.

**Long-running operations have a second limit.** Some calls work through many rows or partitions in one request, which a
screen cannot split, so cutting them at 30 seconds would report an API that cannot be reached while the server carries on.
They wait for `WorkflowApiClientOptions.LongRequestTimeout` instead: 10 minutes by default, more than zero and at most one
hour, `WorkflowApi:LongRequestTimeout`. Which calls those are was decided from the endpoint and the SQL behind each:

| Long | Why |
|---|---|
| `RunMaintenanceAsync` | a round finalizes detaches, drops orphaned partitions, purges per partition and prunes workers |
| `DeleteHubAsync` | `SP_DELETE_HUB` deletes the hub's data from every table that keeps it, in one call |
| `PurgeWorkflowsAsync` | `SP_PURGE_INSTANCES` deletes every match, up to the limit, and scans every live partition for history |
| `TerminateWorkflowsAsync`, `SuspendWorkflowsAsync`, `ResumeWorkflowsAsync` | the endpoint reads and queues up to 100 instances one after the other |
| `ListEntitiesForCleanupAsync` | `FN_LIST_ENTITIES_FOR_CLEANUP` loops over every entity of the hub, with no limit |
| `ApplyEntityCleanupAsync` | `SP_APPLY_ENTITY_CLEANUP` locks and deletes the named entities from five tables |

Every other call keeps the standard limit: reads are paged or aggregated, and `PurgeWorkflowAsync`, the control and signal
calls, `ForceReleaseEntityLockAsync` and `CreateHubAsync` touch one instance, one entity, or one hub row and the few partitions it needs. The interface marks a
long call with the method-level header `X-GoldBull-Request-Timeout: long`. It is internal to the clients: `WorkflowApiTimeoutHandler`
reads it and removes it from every request before the request leaves, so the API and any proxy never see it (a client built
without the handler sends it as an unknown header, which the API ignores). It changes nothing in the API's contract, so
the OpenAPI golden is unchanged.
**The events stream is the exception to `ApiResponse<T>`.** `OpenWorkflowEventsAsync` returns the raw
`Task<HttpResponseMessage>`: Refit hands a response over as soon as its headers have arrived (it sends every
request with `HttpCompletionOption.ResponseHeadersRead`), so the call returns while the body is still open. They send
`Accept: text/event-stream` in place of the interface's `application/json`, which is what lets the UI's forwarder
exempt the connection from its activity timeout. Read it with `WorkflowApiEventExtensions.WatchWorkflowEventsAsync`:

```csharp
await foreach (WorkflowLiveEvent item in client.WatchWorkflowEventsAsync("default", "order-1", cancellationToken))
{
    // The first item is always Resync: read the instance now, then react to what follows.
    // Change: read what the instance shows again (item.InstanceId, item.ExecutionId, item.ChangeKind).
}
```

Each item is yielded as soon as the server has written it, parsed by the framework's `System.Net.ServerSentEvents` (no
package, and the client keeps its zero `ProjectReference`s and its package list); comment lines and events of a name it
does not know are skipped, and a `change` whose data it cannot read is reported as a `Resync`, since reading again is
the one answer that cannot miss it. The sequence ends when the server closes the stream, which it does when it stops,
and otherwise only when the token is cancelled: a reader opens it again after a pause and is told to read again by the
first item. A refusal (`404`, `501`, `401`, `403`) is an `HttpRequestException` whose `StatusCode` says which, and so is
a `200` that is not `text/event-stream`, as a proxy's own page would be. Reading is not bound by `HttpClient.Timeout`,
which covers the wait for the headers only. **In Blazor WebAssembly** .NET 10 streams response bodies by default, which
`WasmLiveUpdateTests` shows in a browser ([`webassembly.md`](../ui/webassembly.md)); the client sets nothing,
because `SetBrowserResponseStreamingEnabled` is in the `Microsoft.AspNetCore.Components.WebAssembly` package, which this
client does not reference. A WebAssembly host that must force it sets it on the request itself, in a handler of its own
`HttpClient`. Offer a live view only where `EntrypointResponse.Features` reports `workflow.events`, and read on a timer
otherwise.

A representative call:

```csharp
IWorkflowApiClient client = /* resolved from DI */;

ApiResponse<WorkflowPageResponse> page = await client.ListWorkflowsAsync(
    taskHub: "default",
    namePrefix: "OrderFulfillment",
    pageSize: 50,
    includeTotal: true,
    cancellationToken: cancellationToken);

if (page.IsSuccessStatusCode)
{
    string? total = page.Headers.TryGetValues("X-Total-Count", out IEnumerable<string>? values)
        ? values.FirstOrDefault()
        : null;

    foreach (WorkflowInstanceResponse instance in page.Content!.Instances)
    {
        // ...
    }
}
```

## 7. Deliberate 501s

`ListEntities`, `GetEntity`, `GetEntityBacklog`, `ListEntitiesForCleanup`, `ApplyEntityCleanup`, and
`ForceReleaseEntityLock` can all answer `501 Not Implemented`
(`WorkflowEndpoints.EntityFacetUnavailable`, `src/workflow/Api/Endpoints/WorkflowEndpoints.cs`) when the
task hub's configured `IWorkflowStore` doesn't implement `IWorkflowEntityStore`. **This is a deliberate
per-deployment capability signal, not unfinished work.** Durable entities are an optional facet a storage
provider may or may not implement; a store lacking it is a legitimate, supported deployment shape, and `501`
lets a caller (or the entrypoint's `Features` map, §2) distinguish "this deployment doesn't support entities"
from "no such entity" (`404`) or "malformed request" (`400`). `context.HubExists` is checked first in every one
of these handlers specifically so an *unknown* task hub still reports `404` rather than being misreported as
`501`.

`GET /workflows/counts/trend`, `GET /runs`, `GET /workflows/{instanceId}/children`, and `GET /entities` with
`includeTotal=true`, answer `501` the same way when the store doesn't implement `IWorkflowInsightsStore`, an optional
facet of its own. The PostgreSQL provider implements it; the
HTTP store does not. `POST /admin/maintenance` does the same for `IWorkflowStoreMaintenance`, and the API-key routes
when no `IWorkflowApiKeyStore` is registered. `SignalEntity` answers it only when the hub's registered
`IWorkflowClient` is a host's own that does not implement `SignalEntityAsync`; the entity facet plays no part there.

The log read, and the store plane's log routes, answer `501` for a store without `IWorkflowLogStore`.

The instance's events stream and the store plane's change stream answer `501` for a store without `IWorkflowChangeFeed`,
with a problem body and before a stream starts; discovery reports `workflow.events` as `false`. The HTTP store implements the facet whatever its server offers:
a watch against a server that answers `404` or `501` is told to read once and then hears nothing, and asks again after
five minutes.

`GET /workers`, `GET /definitions` and the store plane's worker routes answer `501` for a store without
`IWorkflowWorkerRegistry`. The entity call answers it when no worker that is not stale publishes the entity call
workflow, which includes a hub without a registry.

The approval routes, and the store plane's, answer `501` when the hub's store does not implement
`IWorkflowApprovalStore`. `GET /store/state/{instanceId}/steps` answers it for a store without `IWorkflowStepQueueStore`;
the control plane's `pending/steps` does not, and reports the steps as unknown instead.

## Related docs

- [`docs/guide/ui/workflow-screens.md`](../ui/workflow-screens.md) — the Blazor screens consuming this API, and their authentication (§9).
- [`docs/dev/code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md) — the repo-wide Refit client pattern this interface follows.
- [`docs/dev/architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md) — Dependency & layering conventions; why `Workflow.Api` may not choose
  a storage provider and `Workflow.Api.Client` may not share the server's DTOs.
