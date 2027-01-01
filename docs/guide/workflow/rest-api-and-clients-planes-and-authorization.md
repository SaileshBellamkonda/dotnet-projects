# Workflow REST API and Clients: hidden instances, the optional planes and authorization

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
when a host calls `MapWorkflowStoreApi` (§1). This is the complete engine-facing `IWorkflowStore` wire protocol:
what an `HttpWorkflowStore` (a worker that can't reach the backing database directly, e.g.
`samples/Web/WorkflowWorker`) talks to instead of a local provider. Every route below requires the single coarse
`workflow.store` policy, pinned to API-key authentication only (§3); SPI types travel on the wire directly rather
than through a human-facing DTO, since this is a faithful proxy to the storage SPI, not a caller-facing shape.

- **Claim**: `POST /store/claim/workflow`, `POST /store/claim/step`. Long-poll. Waits up to a caller-supplied
  `receiveTimeout`, server-clamped to 60 seconds (`WorkflowStoreEndpoints._maxReceiveTimeout`) regardless of what
  the caller requests, since the SPI already documents a claim as "wait up to" and the dispatchers' own default
  fetch timeout is 30 seconds.
- **Lease**: `POST /store/renew/workflow`, `POST /store/renew/step`, `POST /store/abandon/workflow`,
  `POST /store/abandon/step`, `POST /store/release/workflow`.
- **Commit**: `POST /store/checkpoint`, `POST /store/complete-step`, `POST /store/create-workflow`,
  `POST /store/send-messages`, and `POST /store/send-messages/rerun` (messages that ask a finished instance to run
  again; same body, on a route of its own so an older server answers `404` and queues nothing, and `501` when the hub's
  store cannot revive one). `complete-step` and both send routes answer `400`, and queue nothing, for a message that
  carries an approval's result: a decision goes through resolve, which checks that the approval still accepts one. A
  checkpoint, on either route, answers `409` for a lost lease, `503` for a store that is unavailable (a deadlock, a lost
  connection) or misconfigured (a missing permission or table) and `400` for any other store failure. `HttpWorkflowStore`
  reads a `5xx` as transient, which the engine retries without counting toward poisoning a workflow, as it does for both
  kinds in process, and a `400` as permanent, which it does count.
- **Logs**: `POST /store/logs` appends to one execution's log (`WorkflowLogAppendRequest`, the limits included; `204`,
  also for an instance that no longer exists, which stores nothing) and `POST /store/logs/query` reads it
  (`WorkflowLogQuery`). Both `501` when the hub's store does not implement `IWorkflowLogStore`. An append's limits are
  clamped to 32 KB per entry and 10,000 entries per execution: a larger request is cut to them, not refused. The read
  needs the plane's `workflow.store`, as every route here does, not `workflow.logs.read`.
- **Workers**: `POST /store/workers/register`, `/heartbeat`, `/remove` and `GET /store/workers`. Registrations come
  from workers and are untrusted: one outside `WorkflowWorkerRegistryLimits`, or a request body over its size limit, is
  refused. All answer `501` when the hub's store does not implement `IWorkflowWorkerRegistry`.
- **State**: `GET /store/state/{instanceId}`, `GET /store/state/{instanceId}/executions`,
  `GET /store/state/{instanceId}/executions/{executionId}/history`, `GET /store/state/{instanceId}/steps` (the queued step
  messages and which are running; `501` when the hub's store does not implement `IWorkflowStepQueueStore`),
  `POST /store/query`,
  `POST /store/query/counts`, `POST /store/purge`. `query`/`query/counts`/`purge` are `POST`, not `GET`/`DELETE`,
  because their filter shape (`WorkflowQuery`/`WorkflowPurgeFilter`) doesn't fit a query string; `PageSize` and
  an unlimited `purge` batch are both server-clamped the same way the control plane's `/workflows` list is.
- **Approvals**: `POST /store/checkpoint/approvals` (a checkpoint that opens or closes approvals; same body as
  `/store/checkpoint`, on a route of its own so an older server answers `404` and applies nothing),
  `GET /store/approvals/{approvalId}` (`204` when there is none), `POST /store/approvals/query`,
  `POST /store/approvals/resolve` (every outcome is a `200` naming it; a `Deny` without a reason is `400`), and
  `POST /store/approvals/notices/claim`, `/acknowledge` (`409` for a stale lease) and `/abandon`. Each answers `501`
  when the hub's store does not implement `IWorkflowApprovalStore`.
- **Connectors**: `GET /store/connectors` and `GET /store/connectors/{name}/versions/{version}` read the
  [published connectors](rest-connectors.md) of the hub. No route of this plane writes one. Both answer `501` when the
  hub's store does not implement `IWorkflowConnectorStore`.
- **Changes**: `GET /store/changes?instanceId=` follows what the hub's `IWorkflowChangeFeed` signals as server-sent
  events: every instance of the hub, or the one `instanceId` names, which need not exist yet (no instance is looked up;
  blank is `400`). The frames, the heartbeat, the first `resync` and the `Accept: text/event-stream` note are those of
  `GET /workflows/{instanceId}/events` (§2), written by the same code. `501` when the hub's store does not implement
  `IWorkflowChangeFeed`. It is a route of this plane so that a worker's key needs **`workflow.store` and nothing else**
  to receive change signals; a JWT is refused, as everywhere here.

35 routes in total.

### Admin plane (opt-in)

Mapped by `WorkflowAdminEndpoints.MapWorkflowAdminEndpoints` (`src/workflow/Api/Endpoints/WorkflowAdminEndpoints.cs`)
when a host calls `MapWorkflowAdminApi` (§1). Every route requires the `workflow.admin` policy, pinned to JWT
bearer authentication only (§3); an API key, including one this plane just issued, can never satisfy it:

- `POST /admin/create`: creates a task hub's backing resources.
- `DELETE /admin`: deletes a task hub. Also revokes every key listed for the route's own `{taskHub}` segment, since a
  dynamic key is addressed by that segment, which can differ from the store's `HubName`; the PostgreSQL store itself
  deactivates the keys of a hub it has a row for (`SP_DELETE_HUB` of the `workflow` scripts).
- `POST /admin/keys`: issues an API key. A raw key is `wfk_`, a 12-character public id, `_` and the secret; the first
  16 characters are shown in listings and the secret never is. How the PostgreSQL key store keeps and verifies it, and
  what it needs from the host, is [below](#keys-of-the-postgresql-key-store). The body can carry `workflowNames`, a list
  of workflow name patterns that limits the key to the matching workflows and entities
  ([Restricting callers to workflow names](rest-api-and-clients.md#8-restricting-callers-to-workflow-names)). Leave it
  out, or send only `*`, for an unrestricted key. A list holds at most 64 patterns of at most 256 characters, none blank,
  and not empty. A list that breaks that, or a key with a list that holds the `workflow.store` or `workflow.admin` scope, is refused with
  `400` and creates nothing, and a deployment whose key store cannot keep names answers `501`. The response lists the
  patterns the store kept.
- `DELETE /admin/keys/{keyId}`: revokes an API key. The PostgreSQL key store needs the
  [key admin role](../database-setup.md#workflow-api-key-admin-role) for it.
- `GET /admin/keys`: lists a hub's API keys.
- `POST /admin/maintenance`: runs one round of the hub's store maintenance and answers when it ends with `204`, `409`
  while another round is already running, or `501` for a store without maintenance. PostgreSQL partitions are shared by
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
memory and costs the database nothing.

**Failed keys are throttled.** The API counts the presented keys that matched no configured and no registered key, per
client address and per key prefix, and answers a blocked caller with `429 Too Many Requests` and a `Retry-After`
header in whole seconds. The 429 body is the problem details of the status-code pages. The settings are the keys of
`WorkflowApi:Authentication:ApiKeyFailureThrottle`:

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | `false` switches the throttle off, for a host that limits elsewhere |
| `MaxFailuresPerAddress` | 10 | Failures of one client address in the window (an IPv6 address counts as its /64 prefix) |
| `MaxFailuresPerKeyPrefix` | 50 | Failures with one key prefix in the window, for every address |
| `Window` | 1 minute | The sliding window, above zero and at most one hour |
| `KeyPrefixLength` | 16 | Leading characters of a key that name it for the per-prefix count: the `wfk_` prefix and the 12-character public id, none of the secret |
| `MaxTrackedEntries` | 10000 | Counters held in memory; the expired ones are dropped first, then the least recently updated |

A key that matched is never counted, and a request with no `X-API-Key` header, or a blank one, is never throttled. A
setting that is not valid stops the host at start and names the key. The counters live in the memory of one process, and the
throttle never stores or logs a character of a presented key. `UseRateLimiter` in front of the host still suits a limit on
all requests.

- ⚠️ **A blocked caller is refused even with a valid key**, a configured static key included, until the window passes.
- ⚠️ **An address shared by many callers shares its limit.** Behind a reverse proxy the host must call
  `UseForwardedHeaders` with the trusted `KnownProxies` or `KnownNetworks`, or every caller looks like the proxy and
  they all share one limit.
- 🔒 A person who knows the public id of a key (the key list shows it) can make that key answer 429 for one window by
  presenting wrong keys with its prefix. They can never read or use the key.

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
(`docs/dev/workflow/engine-and-storage.md`). Every route is limited to the caller's approval groups (§3): an
approval outside them answers exactly as one that does not exist, `404` and no list row.

- `GET /approvals` (`ListApprovals`, `workflow.approvals.read`): `{approvals, continuationToken?}`, oldest request
  first. `status` and `groupName` are repeatable; `groupName` only narrows the caller's own groups. `instanceId`,
  `pageSize` (clamped like the workflow list's) and `continuationToken`. The store filters by group before it pages, and
  no total is reported. A caller in no group gets an empty page. `400` for an unknown status or a token the store did not
  issue.
- `GET /approvals/{approvalId}` (`GetApproval`, `workflow.approvals.read`): `{approvalId, instanceId, executionId,
  taskScheduledId, groupName, description, requestedAt, expiresAt, status, reason?, decidedBy?,
  completedAt?}`.
- `POST /approvals/{approvalId}/decision` (`DecideApproval`, `workflow.approvals.decide`, a signed-in user only):
  `{decision: "Approve" | "Deny", reason?}`. `202` once recorded and queued to the workflow; `400` for any other
  decision or a `Deny` without a reason; `409` once decided or closed; `410` once expired. The caller's user id is
  recorded as `decidedBy`.

All three answer `501` when the hub's store does not implement `IWorkflowApprovalStore`, and `404` for an unknown hub.
They need a keyed `IWorkflowApprovalClient` per hub, which `AddWorkflowClient` registers. They honour the same opt-in
CORS policy as the control plane.

### Chat approval routes (opt-in)

Mapped by `MapWorkflowChatApprovalApi` after `AddWorkflowChatApprovals`: `POST {prefix}/chat/slack` and
`POST {prefix}/chat/teams`, for the buttons of an approval card. The routes ask for no credential of this API, also
under a fallback policy. Their handlers verify the Slack signature or the Bot Connector token, and disabling
authorization does not switch those checks off. The user that an `IWorkflowChatUserMapper` gives is then judged as the
caller of `DecideApproval` is. See [Approve from chat](collaboration-approvals.md).

### Schedule routes (opt-in)

Mapped when a host calls `MapWorkflowScheduleApi` (§1), for the people and services that manage
[schedules](schedules.md). `{id}` is the schedule id. Reading takes `workflow.schedules.read`, changing and starting
take `workflow.schedules.manage`.

| Route | Policy | Body and answer |
|---|---|---|
| `GET /schedules?name=&pageSize=&continuationToken=` | read | `{schedules, continuationToken?}`, ordered by id; `name` is a workflow name pattern |
| `POST /schedules` | manage | a definition; `201` with the schedule. `409` for a taken id or a full hub |
| `GET /schedules/{id}` | read | `{definition, paused, revision, nextDueAt?, ...}` |
| `PUT /schedules/{id}` | manage | `{revision, definition}`; `409` when the schedule has changed since that revision |
| `DELETE /schedules/{id}` | manage | `204` |
| `POST /schedules/{id}/pause`, `/resume` | manage | the schedule; a resume answers `409` when the schedule keeps changing |
| `POST /schedules/{id}/trigger` | manage | optional `{requestId}`; `{instanceId, status}`, `409` when another instance holds the id |
| `POST /schedules/{id}/backfill` | manage | `{from, to}` in UTC with `Z` (an offset is `400`); `{starts: [{instanceId, status}]}` |
| `GET /schedules/{id}/preview?count=` | read | `{dueTimes}`, 1 to 100 |
| `POST /schedules/preview` | read | `{definition, count}`; `{dueTimes}`, nothing is stored |

For a caller [restricted to workflow names](rest-api-and-clients.md#8-restricting-callers-to-workflow-names), delete,
pause, resume, trigger, backfill and the preview of a stored schedule act at the revision whose workflow name was
checked. They answer `409`, and do nothing, when the schedule has changed since; read it again. Trigger and backfill
also answer `409` to any caller when the schedule changes twice while they start.

A definition has the properties of `WorkflowScheduleDefinition`, for example
`{"id":"nightly-report","workflowName":"NightlyReport","cron":"0 2 * * *","timeZoneId":"Europe/Berlin"}`; a time span
is written `[d.]hh:mm:ss`. A rule that a definition or a range breaks is `400`, an unknown schedule or hub `404`, and
a hub whose store keeps no schedules `501`. A backfill in which some ids are held by other instances answers `409`
although the other due times were started. The creator and the last editor are the user id that
`IWorkflowApprovalUserResolver` gives (§3); for a caller that it names nobody for, the store records nobody or an actor
of its own. The routes need a keyed `IWorkflowScheduleClient` per hub, which `AddWorkflowClient` registers, and honour
the same opt-in CORS policy as the control plane.

### Limit routes (opt-in)

`MapWorkflowLimitApi` serves the [step limits and fairness settings](limits.md#rest-routes) of a task hub. Reading takes
`workflow.limits.read` and changing takes `workflow.limits.manage`. A caller
[restricted to workflow names](rest-api-and-clients.md#8-restricting-callers-to-workflow-names) gets `403`.

The start and schedule routes accept a `fairnessKey` in the body only with `WorkflowApiOptions.AllowCallerFairnessKey`.
Otherwise the key comes from `IWorkflowFairnessKeyResolver` ([fairness keys](limits.md#fairness-keys)).

### Connector routes (opt-in)

`MapWorkflowConnectorApi` serves the [connectors published to a task hub](rest-connectors.md#7-publish-connectors).
`WorkflowApi:EnableConnectors` opens the list and the view, which take `workflow.connectors.read`.
`WorkflowApi:EnableConnectorPublishing` also opens validate, import, publish, retire, block and test, which take
`workflow.connectors.publish`; a test also takes `workflow.workflows.create`. The routes are listed under
[Routes](rest-connectors.md#routes).

### Webhook route (opt-in)

Mapped by `MapWorkflowWebhookApi`: `POST {prefix}/{taskHub}/webhooks/{hook}`, for the hooks of `WorkflowApi:Webhooks`.
The route asks for no credential of this API, also under a fallback policy. The receiver verifies the sender's signature
or token itself, and disabling authorization does not switch that check off. See [Workflow webhooks](webhooks.md).

## 3. Authorization model

Authorization is **fine-grained per operation**, not a coarse role model:
`WorkflowApiPolicies` (`src/workflow/Api/Security/WorkflowApiPolicies.cs`) declares twenty-four named policies:
`workflow.discovery.read`, `workflow.hubs.list`, `workflow.workflows.{list,read,create,control,raiseEvent,purge}`,
`workflow.logs.read`, `workflow.entities.{read,clean,control,signal}`, `workflow.workers.read`,
`workflow.approvals.{read,decide}`, `workflow.schedules.{read,manage}`, `workflow.connectors.{read,publish}`, `workflow.limits.{read,manage}`, plus the two coarse plane-level policies `workflow.store` and `workflow.admin`, one
per route group above. Each requires a scope claim of the same name. Control-plane policies are fine-grained per
operation. The store and admin planes each have a single policy, because their caller is a worker's or provisioner's
credential and not a varying human or service scope. `EndpointPolicyCoverageTests` enumerates
every mapped endpoint and asserts it carries a policy, since the cost of fine-grained policies is that a new
endpoint which forgets one would otherwise ship unprotected silently. The webhook route and the chat approval routes
are the exceptions it accepts: they carry no policy, because their handlers verify the sender.

Two server-side authentication handlers are implemented, selected per request by a policy scheme
(`WorkflowApiSecurityExtensions.AddWorkflowApiSecurity`,
`src/workflow/Api/Security/WorkflowApiSecurityExtensions.cs`):

- **JWT bearer**, via `AddJwtBearer` against `WorkflowApiAuthenticationOptions.Authority`/`Audience`. Both are
  required when authorization is enabled. A missing `Audience` leaves audience validation on with nothing to match,
  so every bearer token is refused (`IDX10208`) and every JWT request answers `401`; the startup check turns that into
  a configuration error that names the setting. Inbound claim mapping is off (`MapInboundClaims = false`), so
  claims keep the names the issuer gave them: `scp` (how Microsoft Entra ID carries delegated scopes) stays `scp`,
  and `sub`, `oid` or `roles` are not renamed to the long `ClaimTypes` URIs.
- **API key**, via `ApiKeyAuthenticationHandler` (`src/workflow/Api/Security/ApiKeyAuthenticationHandler.cs`)
  uses a dedicated `X-API-Key` header (never `Authorization: ApiKey`, so it never collides with the Bearer scheme),
  checked with `CryptographicOperations.FixedTimeEquals` against `WorkflowApiAuthenticationOptions.ApiKeys`. A
  match synthesizes the same `scope`/`scp` claim shape a JWT carries, so it's subject to the identical
  per-operation `ScopeRequirement` policy check. **Always registered**, even when a deployment configures zero
  static keys (`WorkflowApiSecurityExtensions.AddWorkflowApiSecurity`); the `workflow.store` policy is pinned to this scheme
  (below), so it must be resolvable even for a deployment relying entirely on admin-issued dynamic keys. A
  request without `X-API-Key` is dispatched to the JWT bearer scheme instead (`AddPolicyScheme`'s
  `ForwardDefaultSelector`), so a Bearer-JWT caller never touches this handler; a deployment with no configured
  keys at all fails every `X-API-Key` attempt rather than never registering the scheme. A presented key that no
  configured key matches is looked up in a registered `IWorkflowApiKeyStore` only when it is at least 32 characters
  long: a store of your own must not issue a shorter one.
  With authorization enabled, `AddWorkflowApi` refuses to start when a configured key has a blank `Key`, blank `Scopes`
  or a blank name in `HubNames`.

`workflow.store` also requires the `ApiKey` scheme specifically, and `workflow.admin`, `workflow.hubs.list`
and `workflow.approvals.decide` require the JWT bearer scheme specifically
(`WorkflowApiSecurityExtensions.AddPolicies`): an API key can never satisfy `workflow.admin` (key issuance would
otherwise be able to mint more keys), and a JWT can never satisfy `workflow.store` regardless of the scopes either
credential carries.

**`workflow.schedules.manage` starts workflows.** A new schedule, a trigger and a backfill start instances without
`workflow.workflows.create`, and a schedule keeps running after its creator has lost access
([schedule security](schedules.md#9-security)).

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
token: register a resolver of the host's own where the default would take one for a user. The default can also
[name approvers by other claims](collaboration-approvals.md#4-name-approvers-by-claims) than `sub`
(`ApproverIdClaimTypes`) and ask for claims that only a user token has (`RequiredUserClaimTypes`). With Microsoft Entra
ID list `scp` there.

**Approval groups.** A scope opens an approval route; `IWorkflowApprovalAuthorizer.GetGroupsAsync(caller, taskHub)` says
which approvals it shows. It fails closed: with none registered every caller is in no group, and one that throws fails
the request. `AddWorkflowApprovalClaimAuthorizer(claimType)` registers one that takes each claim of that type as one
group name, the same in every hub; an API key carries no such claim. Group names are compared without regard to case,
and there is no wildcard.

Both handlers feed the same `ScopeRequirement`/`ScopeAuthorizationHandler` pair
(`src/workflow/Api/Security/ScopeRequirement.cs`, `ScopeAuthorizationHandler.cs`), hand-rolled rather than
`RequireClaim`, because a scope claim is a *space-delimited list*; a plain claim-value comparison only matches a
caller holding exactly one scope, a failure mode invisible until a real token carries two.

**Both credential types can also be scoped to specific task hubs**, since every policy sits under the
same `{taskHub}` route group and a credential meant for one tenant should not authenticate against another's:

- A static API key: `WorkflowApiKeyOptions.HubNames` (`IReadOnlyList<string>`, empty, the default, authorizes
  every hub, matching every key configured before this existed). `ApiKeyAuthenticationHandler` checks it
  immediately after the key's constant-time secret comparison already succeeded, so it adds no new timing
  side-channel; a restricted key presented against the wrong hub fails outright (`401`) rather than falling
  through to a dynamic-key store, since naming specific hubs on a static key is an explicit administrative
  choice. A mismatch logs `WorkflowApiSecurityLog.StaticApiKeyHubMismatch` at `Warning`: a real credential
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
`workflow_hub` claim sees no behavior change. Neither mode requires the other; a deployment can restrict static
keys, JWTs, both, or neither, independently. There is no "require a hub claim" hard-fail mode yet (a natural
follow-up mirroring `DisableAuthorization`'s existing flag shape); issuing the `workflow_hub` claim itself is
entirely up to the external OIDC `Authority`; this API can enforce the claim when present but cannot compel an
issuer to populate it, which is a deployment-side coordination concern, not something solved here.

**The OpenAPI document** is served without a credential, which is what client generators and tools expect: it describes
operations and shapes and carries no data. `WorkflowApiAuthenticationOptions.RequireAuthorizationForOpenApi` (off by
default) serves it only to a bearer token holding `workflow.hubs.list`; an API key does not satisfy it, and the option
has no effect while authorization is disabled.

`WorkflowApiAuthenticationOptions.DisableAuthorization` is a development-only escape hatch that fails at startup
(not silently) outside `IHostEnvironment.IsDevelopment()`. Every policy is still registered and every endpoint
still names one, just without the requirement, so the bypass can't hide an endpoint whose policy was never
registered.

This is the server-side half only. How the Blazor screens obtain and attach a credential (sign-in on their host with
OpenID Connect, and a forwarder for pages that run in the browser) is in
[`docs/guide/ui/workflow-screens.md` §9 Authentication](../ui/workflow-screens-detail-page-and-run-graph.md#9-authentication).
