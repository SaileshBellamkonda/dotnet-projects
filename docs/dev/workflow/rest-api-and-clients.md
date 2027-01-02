# Workflow REST API — contributor notes

## 4. Contract stability: the OpenAPI shape golden

`test/workflow/Api/Goldens/OpenApiContract.txt` is a committed snapshot of the API's public contract, checked
by `OpenApiContractSnapshotTests` (`test/workflow/Api/OpenApiContractSnapshotTests.cs`). It is deliberately a **shape
snapshot** of the contract, with one sorted line per operation:

```
GET    /v1/api/{taskHub}/workflows/{instanceId} -> GetWorkflow [200,401,403,404]
POST   /v1/api/{taskHub}/workflows -> StartWorkflow [201,400,401,403,404,409]
```

verb, path, `operationId`, and the sorted set of declared status codes, nothing else. Snapshotting the whole
generated OpenAPI JSON would fail on every ASP.NET Core patch that reorders a key or tweaks a description: noise
that trains people to regenerate the golden without reading it, which is worse than no gate at all. What's
captured instead is exactly what breaks a generated client. When this test fails, the fix is to read the diff,
not to regenerate blindly: a removed `operationId`, a changed path, or a dropped status code is a breaking
change for every client consuming this API and needs a version bump.

One implementation detail this golden caught: `TypedResults.Problem(..., statusCode: 501)` populates its OpenAPI
metadata from a *static* member that can't see the `statusCode` passed at the call site, so an undecorated `501`
response documents itself as `500`. `ProducesProblemCodes` (`WorkflowEndpoints.cs`) exists specifically to
correct this: every endpoint that can answer `400`/`409`/`501`/`503` declares it explicitly via `.ProducesProblem(...)`,
because otherwise a generated client can't tell "not implemented" from "server crashed."

`Workflow.Api.Client`'s Refit interfaces lean on this same golden: `ClientContractParityTests`
(`test/workflow/Api/ClientContractParityTests.cs`) reflects over every `IWorkflowApiClient` and
`IWorkflowAdminApiClient` method and asserts each one's verb+route exists among the operations the server's OpenAPI
document publishes, and that every control-plane and admin-plane operation has a method. An un-generated
client can otherwise drift from the server silently, surfacing as a `404` at runtime instead of a build failure.
`IWorkflowApprovalApiClient` is held to the approval routes in the same way.

The DTOs exist twice, in `Api/Contracts` and in `Api/Client`, and both copies change together: the parity test and the
golden are updated in the same change. A field that an older server ignores also needs a feature flag, so that a client
can tell (`workflow.hidden` is the example). Two traps that hidden instances met: the start endpoint builds
`StartWorkflowOptions` only when some option is set, so a new option has to be part of that condition, and restart copies
the options it keeps from the source by name.

## How issued API keys are verified

The PostgreSQL key store keeps `HMAC-SHA3-256(pepper, UTF-8(hub name) || 0x00 || ASCII(raw key))` and the pepper's
version, computed in the application (`Workflow.Store.PostgreSQL`, `Internal/ApiKeyMac.cs`), and the database checks a
key by equality. The reasons, so that none is undone by accident:

- **No slow password hash.** The secret is 256 random bits the store generates itself, so guessing it is infeasible
  whatever the hash costs, while bcrypt at cost 10 spent about 33 ms of database CPU on every request.
- **Computed in the application.** The raw key is then never a statement parameter, and no server or driver log can
  hold it.
- **A pepper.** The application's database role may run `workflow.sp_create_api_key` for any hub
  ([routine privileges](../../guide/database-setup.md#routine-privileges)), and the key database may serve hubs whose
  data lives elsewhere. With an unkeyed hash that role could register the hash of a key it chose and use it over the
  REST API against another hub. Without the pepper it cannot.
- **The hub name is part of the input**, so a row moved to another hub no longer verifies.
- **The input is a persisted format.** A change to it, or to the algorithm, invalidates every issued key, which is why
  there is no fallback on a platform without SHA-3.
- **SHA-3 limits the hosts** to Linux with OpenSSL 1.1.1 or later and Windows build 25324 or later. The host refuses to
  start elsewhere; tests that hash skip there, and one test fails if a Linux machine lacks SHA-3, so that CI cannot skip
  them unnoticed.

The pepper does not restrain the owner of the tables, who can change scopes or reactivate a revoked row, nor does it
stop a role that may run `workflow.sp_revoke_api_key` from revoking a key of any hub: only a narrower grant does, which
is why that routine goes to the [key admin role](../../guide/database-setup.md#workflow-api-key-admin-role) and not to
the application role. `workflow.sp_delete_hub`, which the application role keeps, still deactivates the keys of a hub it
deletes, one that has a row in `workflow.hubs`, and of no other name.

## Connector routes

`WorkflowConnectorEndpoints` serves the routes that `MapWorkflowConnectorApi` maps.

- A published document and an uploaded OpenAPI file are hostile input. Bodies are size limited, and no document text or
  secret is logged.
- A caller restricted to workflow names is checked against the step names of the document, prefixed with the service key
  of the live workers. `ConnectorStepNames` caches those names by the SHA-256 of the document.
- Publish and test read the worker registry: every live worker has to register the test workflow
  `RestPublished/ConnectorTest`, under one service key.
- The routes that start or repeat a workflow refuse that test workflow, so only the test route, which checks the
  connector permission, runs it.
