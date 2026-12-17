# Workflow REST API and Clients

> **Scope**: `Workflow.Api` (the packaged REST API library) and `Workflow.Api.Client` (the hand-written
> Refit client that consumes it). Not covered here: authoring workflows/steps/entities
> ([`docs/guide/workflow/authoring-guide.md`](authoring-guide.md)), engine/storage internals
> (`docs/dev/workflow/engine-and-storage.md`), or the
> Blazor screens and their sign-in ([`docs/guide/ui/workflow-screens.md`](../ui/workflow-screens.md)).

## Table of Contents
1. [What this library is and isn't](#1-what-this-library-is-and-isnt)
2. [Endpoint surface](#2-endpoint-surface)
   - [Control plane](#control-plane)
   - [Store plane (opt-in)](rest-api-and-clients-planes-and-authorization.md#store-plane-opt-in)
   - [Admin plane (opt-in)](rest-api-and-clients-planes-and-authorization.md#admin-plane-opt-in)
   - [Approval routes (opt-in)](rest-api-and-clients-planes-and-authorization.md#approval-routes-opt-in)
3. [Authorization model](rest-api-and-clients-planes-and-authorization.md#3-authorization-model)
4. [Contract stability: the OpenAPI shape golden](rest-api-and-clients-hosting-and-the-refit-client.md#4-contract-stability-the-openapi-shape-golden)
5. [Hosting it](rest-api-and-clients-hosting-and-the-refit-client.md#5-hosting-it)
6. [The Refit client](rest-api-and-clients-hosting-and-the-refit-client.md#6-the-refit-client)
7. [Deliberate 501s](rest-api-and-clients-hosting-and-the-refit-client.md#7-deliberate-501s)

---

## 1. What this library is and isn't

`Workflow.Api` (`src/workflow/Api/`) is a packagable class library with no entry point of its own. It
supplies service-registration extension methods and four independent route-mapping extension methods, and
nothing else runnable:

- `AddWorkflowApi(this IServiceCollection, WorkflowApiOptions, IHostEnvironment)`
  (`src/workflow/Api/WorkflowApiServiceCollectionExtensions.cs`): registers JSON options (camelCase,
  nulls omitted, enums as strings), problem details, the OpenAPI document, authentication/authorization, and the
  CORS policy when origins are configured. Called once, regardless of how many of the route sets below a host maps.
  Fails at startup for a task hub named `hubs` and for `*` among the CORS origins (§5).
- `MapWorkflowApi(this WebApplication)`
  (`src/workflow/Api/WorkflowApiEndpointRouteBuilderExtensions.cs`): maps exception handling, opt-in CORS, auth
  middleware, the OpenAPI document, the hub list and every control-plane workflow/entity route (§2). Always called.
- `MapWorkflowStoreApi(this WebApplication)` (`WorkflowApiEndpointRouteBuilderExtensions.cs`): maps the
  store plane (§2). Opt-in per `WorkflowApiOptions.EnableStore`; a host decides whether to call it at all.
- `MapWorkflowAdminApi(this WebApplication)` (`WorkflowApiEndpointRouteBuilderExtensions.cs`): maps the
  admin plane (§2). Opt-in per `WorkflowApiOptions.EnableAdmin`, independent of `EnableStore`.
- `MapWorkflowApprovalApi(this WebApplication)`: maps the approval routes (§2). Opt-in per
  `WorkflowApiOptions.EnableApprovals`; without the call the API serves nothing about approvals. It is of use only with
  an `IWorkflowApprovalAuthorizer` registered (§3).

**It registers no storage provider.** A library cannot select one without dragging its package into every
consumer, so a host must register an `IWorkflowStore` and, for the control endpoints, an `IWorkflowClient` per
configured `WorkflowApiOptions.TaskHubs` entry, keyed by the hub's route segment, before calling `MapWorkflowApi`.
`samples/Web/WorkflowApi` is the reference host that does this against PostgreSQL (§5).

**Multi-tenancy is baked into the route from the first commit.** Every route but the hub list sits under a `{taskHub}` segment
(e.g. `GET /v1/api/{taskHub}/workflows/{instanceId}`) even for a deployment that only ever configures one hub:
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
approval routes are opt-in (§1). The store and admin planes serve a different trust boundary: a worker process's own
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

- `GET /v1/api/hubs` (`ListHubs`, policy `workflow.hubs.list`): `{hubs: [{name}]}`, the configured `TaskHubs` ordered
  by name, filtered to the ones the caller's `workflow_hub` claim names (§3); a caller without the claim sees all.
  Bearer tokens only: an API key is `401`. The literal segment would hide a hub called `hubs`, so that name is refused
  at startup.

One extra endpoint lives directly on the group, outside `WorkflowEndpoints`:

- `GET /v1/api/{taskHub}` (`Entrypoint`): a discovery document that lists which store-backed features this deployment's
  configured store actually offers (`Features`), and which of the API's named policies the calling principal
  actually satisfies (`Authorized`), checked live per policy through `IPolicyEvaluator` (the evaluator the
  authorization middleware uses), so a policy's pinned authentication scheme counts (§3): a JWT is never reported as
  satisfying `workflow.store`, nor an API key `workflow.admin`. This is what lets a client hide an action rather than
  show it disabled.

The rest is mapped by `WorkflowEndpoints` (`src/workflow/Api/Endpoints/WorkflowEndpoints*.cs`), grouped into
five methods:

**Workflow reads** (`MapWorkflowReads`, policy `workflow.workflows.list`/`workflow.workflows.read`):
- `GET /workflows`: list/search, keyset-paginated (`continuationToken`, not offset); `X-Total-Count` header is
  opt-in via `includeTotal` because it costs a second aggregate query. `runtimeStatus` and `tag` are both
  repeatable query parameters (`?runtimeStatus=Running&runtimeStatus=Pending`, `?tag=customer:acme`): a status
  restricts to any of the given statuses, a tag restricts to instances carrying *every* given `key:value` pair.
  A malformed `tag` entry (no `:`, an empty key, or an empty value) is `400`, not a silently-ignored filter.
  Durable entities (instance ids shaped `@name@key`) are left out unless `includeEntities=true`; they have their own
  `/entities` routes. The store-plane query and `WorkflowQuery` itself keep including them. Hidden instances are left
  out unless `includeHidden=true` ([Hidden instances](rest-api-and-clients-planes-and-authorization.md#hidden-instances)); every instance response says `isHidden`.
  `createdTimeFrom`/`createdTimeTo` filter on creation time and `completedTimeFrom`/`completedTimeTo` on completion
  time; a `From` bound is inclusive and a `To` bound exclusive. `sort` is `createdAsc` (default,
  oldest first) or `createdDesc`; any other value is `400`. A continuation token belongs to the order that produced
  it, so repeat `sort` on every page: a token presented with the other order is `400`. Each row carries
  `scheduledStartTime`, `parentInstanceId` and `parentExecutionId` when the instance has them. A row never carries
  `failureDetails`.
- `GET /workflows/counts`: per-status breakdown over the same filter vocabulary as the list (`includeEntities`,
  `includeHidden` and the completion-time bounds included), returned as a JSON map (not a header, since a header would force every
  generated client to hand-parse a made-up format).
- `GET /workflows/counts/trend?from&to&bucket`: `{buckets: [{start, created, completedByStatus}]}`, optionally
  narrowed by `namePrefix` and repeatable `tag`, with hidden instances counted only with `includeHidden=true`. The range includes `from` and excludes `to`; `bucket` is a
  `[d.]hh:mm:ss` duration of whole seconds; intervals are aligned on `from` and every one is returned, empty ones
  included; at most 500 (`400` beyond that). Entities are never counted and each instance counts once, by its
  current execution, so the figures agree with `/workflows/counts`. `501` without the insights facet (§7).
- `GET /runs?name=&limit=&includeHidden=`: the recent runs of one workflow name (exact, case-sensitive) and where their steps stand:
  `{name, runs: [{instanceId, executionId, version?, status, createdTime, completedTime?, steps: [{name, state}],
  isTruncated}]}`, newest first, 25 runs unless `limit` says otherwise and at most 100. A run is an instance's current
  execution, so a workflow that continued as new is one run. `steps` holds each step name once, in the order first
  scheduled, with `Completed`, `Failed` or `Scheduled` for the latest call of that name. A run is read up to its first
  1,000 history events and says `isTruncated` when it has more. `400` without a name; `501` without the insights facet
  (§7). The route sits beside `/workflows`, not below it, so that it takes no instance id's place. Requires **both**
  `workflow.workflows.list` and `workflow.workflows.read`.
- `GET /workflows/{instanceId}/children?executionId=&pageSize=&continuationToken=`: the direct child workflows of one
  execution, the current one unless `executionId` names another: a page shaped like the list's, oldest first. For a
  rewound or run-again execution it includes the children of the earlier executions that its history still asks for,
  so a page can hold fewer than `pageSize` rows, even none, and still carry a token. A child is listed from its creation,
  before it has run a turn. Hidden children are always listed. `404` for an unknown instance; `400` for a token issued for another list; `501` without the insights facet.
  Requires **both** `workflow.workflows.list` and `workflow.workflows.read`.
- `GET /workflows/{instanceId}/events`: one instance's changes as **server-sent events**, in place of polling: the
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
- `GET /workflows/{instanceId}`: current execution, hidden or not.
- `GET /workflows/{instanceId}/executions`: every execution generation (the PostgreSQL store returns the newest 1000). Both carry `failureDetails` when the
  execution failed: `{errorType, errorMessage, stackTrace?, innerFailure?, isNonRetriable, category, properties?}`,
  `innerFailure` nesting the same shape. Stack traces included, so these are for the read policy.
- `GET /workflows/{instanceId}/executions/{executionId}/history`: one execution's recorded history, oldest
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
- `GET /workflows/{instanceId}/executions/{executionId}/history/{sequenceNumber}`: one event in full, `404` when
  there is none with that sequence number. Key on the sequence number, not `eventId`: completion events all carry
  `-1`.
- `GET /workflows/{instanceId}/executions/{executionId}/logs?afterSequence=&taskId=&level=&pageSize=`: what the
  execution's workflow and steps logged, oldest first: `[{sequenceNumber, timestamp, level, category, eventId,
  eventName?, message, exceptionText?, taskId?, stepName?}]`. `taskId` keeps one step task's entries (the `eventId` of
  its `StepScheduled` event), `level` is the least severe to return (`Trace` to `Critical`; `400` for anything else).
  `pageSize` is clamped like the list's. Every page with entries carries `X-Next-Sequence`, however short it is (the
  store may return fewer than asked for), and an empty page carries none: read on until then. A reader following a
  running execution passes the `sequenceNumber` of the last entry it received as `afterSequence`. `404` for an unknown
  execution; `501` when the hub's store keeps no logs (`workflow.logs`). Entries exist only where a worker captures them
  (`engine-and-storage.md`). Policy `workflow.logs.read`, its own: `workflow.workflows.read` does not include it, and a
  caller with that alone gets `403`.
- `GET /workflows/{instanceId}/pending`: what the current execution is waiting for: `{events, timers: [{timerId,
  fireAt, eventName?, isExecutionDeadline}]}`. `timers` are those its history records as created and not fired, in
  creation order, and is empty once the instance has finished. `eventName` marks the time limit of a receive for that
  event, and of the execution deadlines only the last one set is listed. A history records no cancellation, so a
  canceled timer (the limit of a receive whose event arrived, or of a step that finished in time) is listed until it
  fires. `events` are the names of the workflow's unanswered `ReceiveEvent` calls as of its last turn, once each; it is
  empty when none is awaited, which every finished instance reports, and `null` when not known rather than none (before
  the first turn, after a rewind until the new execution's first, after a turn on a worker or API that does not publish
  them, and for an entity; the rules are in `engine-and-storage.md`). The route replays
  nothing: events are as the last turn published them. `404` for an unknown instance.
- `GET /workflows/{instanceId}/pending/steps`: which scheduled steps wait for a worker and which one is running them:
  `{steps: [{taskId, name, state}]}`, in scheduling order. `taskId` is the `eventId` of the `StepScheduled` event, and
  `state` is `Queued` or `Running`. A step is listed from the checkpoint that schedules it until its result is queued; one
  whose worker stopped reads `Running` until the lease expires, and one held back for another delivery reads `Queued`.
  Covers the current execution and what it was rewound from, so a finished instance can still list steps: ending an
  execution does not withdraw them. `steps` is `null`, not an error, when the hub's store cannot read its step queue
  (`workflow.stepStates`). `404` for an unknown instance.

**Workflow lifecycle / control** (`MapWorkflowControl`, policies `workflow.workflows.create` /
`workflow.workflows.control` / `workflow.workflows.raiseEvent` / `workflow.workflows.purge`):
- `POST /workflows`: start (`201 Created`, `409 Conflict` on a caller-chosen id already in use). The request
  body accepts `tags` (up to 64 `key:value` entries, each key 1-128 characters with no `:`, each value up to
  1,024 characters), `startAt` (a UTC instant to defer the instance's first dispatch until; it exists
  immediately but is not claimable, and any control message sent before then is held and applied once the
  instance's first turn actually runs), and `reuseIfStatus` (replaces an existing same-id instance only if it is
  currently in this status; must be a terminal status and requires `instanceId` to be set), and `isHidden` (`false` by
  default; [Hidden instances](rest-api-and-clients-planes-and-authorization.md#hidden-instances)). A validation failure
  on any of these (including sending `reuseIfStatus` with no `instanceId`) is `400`, not a silent no-op.
- `POST /workflows/{instanceId}/terminate`, `/suspend`, `/resume`, `/rewind`: each `202 Accepted`; these queue a
  message, they don't apply synchronously, so `200` would claim a state change that may not have happened yet. `404`
  also for an [id the database refuses](#instance-ids-and-entity-keys-in-addresses).
- `POST /workflows/{instanceId}/raiseEvent/{eventName}`: `202 Accepted`; does not require anything to be
  waiting on the event. An id in `@name@key` form addresses a durable entity and is refused with `409`, nothing sent: an
  event raised at an entity would create it and choose its operation, which the signal policy guards, and this route has
  the raise-event policy only, so the problem body names `POST /entities/{entityName}/signal/{*entityKey}`
  (`workflow.entities.signal`). Raised at a workflow nobody has started it is still accepted, and is not delivered to an
  instance started under that id later if it was already due by then.
- `POST /workflows/terminate`, `/workflows/suspend`, `/workflows/resume`: the same three over a list:
  `{instanceIds, reason?}` with 1 to 100 ids (`400` otherwise), answered `200` with `{results: [{instanceId,
  outcome}]}`, one per id in order. `Accepted` means queued, as above. The others were not: `NotFound` (no such
  instance), `Finished` (already terminal), `Rejected` (a blank id or a durable entity) and `Failed` (the store failed
  for that id). One id's failure does not stop the rest. The state is read before anything is sent, so
  these never queue a message for an id nobody has created. Policy `workflow.workflows.control`.
- `POST /workflows/{instanceId}/restart` (`{overrideInput?, input?, newInstanceId?}`): starts a **new** instance with
  a finished instance's name, version, input, tags and hidden flag (`201 Created`); the original is not changed, and its deadline
  and deferred start are not carried over. The input comes from the recorded history, byte for byte, unless
  `overrideInput` is `true`. `404` for an unknown instance; `409` when it has not finished, is a sub-workflow or a
  durable entity, has no recorded history and `overrideInput` is not set, or `newInstanceId` is taken; `400` for
  `input` without `overrideInput`, or a `newInstanceId` equal to the original or shaped like an entity id. Requires
  **both** `workflow.workflows.create` and `workflow.workflows.control`.
- `POST /workflows/{instanceId}/rerun` (`{expectedExecutionId, sequenceNumber, reason?}`): runs a finished execution
  again from the task that record scheduled (`202 Accepted`; the rules are in `engine-and-storage.md`). Accepted is not
  applied: the worker also replays the history with the registered workflow and may still refuse, which it only logs.
  Policy `workflow.workflows.control`, as for rewind.
- `GET /workflows/{instanceId}/rerun/preview?expectedExecutionId=&sequenceNumber=`: what that request would do,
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
- `DELETE /workflows/{instanceId}`: purge one instance; restricted server-side to terminal statuses
  (`Completed`/`Failed`/`Canceled`/`Terminated`) so a running instance's history (which its next turn would
  replay from) can't be destroyed. Reports `404` for "never existed" and `409` for "exists but not terminal,"
  deliberately without naming the actual status (this endpoint requires the purge policy, not the read policy).
- `POST /workflows/purge`: purge by filter, body `{createdTimeFrom, createdTimeTo?, completedTimeTo?, runtimeStatus, instanceIds?, limit?}`.
  `completedTimeTo` selects by when an instance finished.
  `runtimeStatus` must name at least one status and only terminal ones, and `limit` must not be negative (`400`).
  `instanceIds` is left out to purge by the other predicates alone; an empty list is refused (`400`).

**Entity reads** (`MapEntityReads`, policy `workflow.entities.read` / `workflow.entities.clean`):
- `GET /entities`: list/search. `includeTotal=true` adds `X-Total-Count`, the number of entities the filter
  matches across every page; `501` without the insights facet.
- `GET /entities/{entityName}/{*entityKey}`: one entity's metadata and, optionally, state. `entityKey` is a
  catch-all segment (not a single path segment) because only the entity *name* rejects `@`; the key is taken
  verbatim and may itself contain `/` or `@` (see Instance ids and entity keys in addresses).
- `GET /entities/{entityName}/backlog/{*entityKey}`: the raw messages queued against an entity (a peek, not a
  claim). `backlog` sits between name and key, because the catch-all key must be the last segment in its own template,
  so it can't follow a verb the way workflow control routes do.
- `POST /entities/cleanup`: reports cleanup candidates (orphaned locks, empty entities); **reports only, deletes
  nothing**.

**Entity control** (`MapEntityControl`, policy `workflow.entities.clean` / `workflow.entities.control` /
`workflow.entities.signal`):
- `POST /entities/cleanup/apply`: actually deletes the entities it names that match an empty-entity filter.
  Unrecoverable. `{instanceIds, emptyEntityIdleWindow?, limit?}`. `instanceIds` is **required** and names the only
  entities that may be deleted, for a caller applying what it reviewed: each must still qualify when the call is made, and
  one not named is never deleted. The answer's `deletedInstanceIds` says which were. `limit` caps how many are deleted, not
  which. There is no request meaning "every entity that matches": a missing body, a body without `instanceIds` (or with it
  `null`) and an empty list are each answered `400` with the problem body, and nothing is deleted; so are a `limit` that is
  not positive and an empty id. A server without the `entity.cleanupByIds` feature predates the requirement and ignores
  `instanceIds`, so a client sends an apply only where that feature is reported.
- `POST /entities/{entityName}/forceReleaseLock/{*entityKey}`: force-releases a durable entity's critical
  section held by an instance that will never call the ordinary release path. `400` if the entity isn't
  currently locked.
- `POST /entities/{entityName}/signal/{*entityKey}`: `{operation, input?, deliverAt?}`, `202 Accepted`:
  fire-and-forget, and it creates the entity if it does not exist (`IWorkflowClient.SignalEntityAsync`).
  `deliverAt` holds the signal until that instant. `400` for a bad name or no operation; `501` for a host's own
  `IWorkflowClient` that does not implement signalling. The entity facet is not needed. Policy
  `workflow.entities.signal`.
- `POST /entities/{entityName}/call/{*entityKey}`: `{operation, input?}`, `202 Accepted` with `{instanceId,
  executionId}`: an operation whose reply the caller wants. It starts the built-in entity call workflow
  (`engine-and-storage.md` §4); poll that instance, whose output is the reply and which fails when the operation does.
  `501`, with nothing started, unless a worker that is not stale publishes that workflow in the registry, which takes
  `AddEntityCallWorkflow()` on the worker. Requires **both** `workflow.entities.signal` and
  `workflow.workflows.create`. The workflow's name is reserved: `POST /workflows` refuses it (`400`) and restart
  refuses an instance of it (`409`), since either would choose the entity and operation without the signal policy.
  Rewind and rerun repeat a call already made and stay under `workflow.workflows.control`.

**Workers and definitions** (`MapRegistryReads`):
- `GET /workers`: every worker of the hub, stale ones included: `{workerId, heartbeatInterval, registeredAt,
  lastHeartbeatAt, isStale, definitions: [{kind, name, version?}]}`. A worker is stale after three missed heartbeat
  intervals. Worker ids name hosts by default, hence a policy of its own: `workflow.workers.read`.
- `GET /definitions`: what the workers that are not stale can run: `{kind, name, version?, inputSchema?,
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

Moved to [Workflow REST API and Clients: hidden instances, the optional planes and authorization](rest-api-and-clients-planes-and-authorization.md#hidden-instances).

### Store plane (opt-in)

Moved to [Workflow REST API and Clients: hidden instances, the optional planes and authorization](rest-api-and-clients-planes-and-authorization.md#store-plane-opt-in).

### Admin plane (opt-in)

Moved to [Workflow REST API and Clients: hidden instances, the optional planes and authorization](rest-api-and-clients-planes-and-authorization.md#admin-plane-opt-in).

### Approval routes (opt-in)

Moved to [Workflow REST API and Clients: hidden instances, the optional planes and authorization](rest-api-and-clients-planes-and-authorization.md#approval-routes-opt-in).

## 3. Authorization model

Moved to [Workflow REST API and Clients: hidden instances, the optional planes and authorization](rest-api-and-clients-planes-and-authorization.md#3-authorization-model).


## 4. Contract stability: the OpenAPI shape golden

Moved to [Workflow REST API and Clients: contract stability, hosting, the Refit client and 501s](rest-api-and-clients-hosting-and-the-refit-client.md#4-contract-stability-the-openapi-shape-golden).

## 5. Hosting it

Moved to [Workflow REST API and Clients: contract stability, hosting, the Refit client and 501s](rest-api-and-clients-hosting-and-the-refit-client.md#5-hosting-it).

## 6. The Refit client

Moved to [Workflow REST API and Clients: contract stability, hosting, the Refit client and 501s](rest-api-and-clients-hosting-and-the-refit-client.md#6-the-refit-client).

## 7. Deliberate 501s

Moved to [Workflow REST API and Clients: contract stability, hosting, the Refit client and 501s](rest-api-and-clients-hosting-and-the-refit-client.md#7-deliberate-501s).

## Related docs

Moved to [Workflow REST API and Clients: contract stability, hosting, the Refit client and 501s](rest-api-and-clients-hosting-and-the-refit-client.md#related-docs).
