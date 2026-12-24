# Workflow REST API and Clients: contract stability, hosting, the Refit client and 501s

## 4. Contract stability: the OpenAPI shape golden

Contributor material, moved to `docs/dev/workflow/rest-api-and-clients.md`.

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

- `RoutePrefix`: defaults to `/v1/api`.
- `TaskHubs`: `IReadOnlyDictionary<string, TaskHubOptions>`, keyed by route segment (never `hubs`, the hub list). `TaskHubOptions` carries
  `ConnectionString` (required, checked at startup, not `required` on the property itself: the config binder's
  source generator can't satisfy a `required` member), an optional `HubName` (the name recorded in storage,
  when it needs to differ from the public route segment), and an optional `LeaseDuration` (overrides the storage
  provider's own default for this hub only).
- `Authentication`: a `WorkflowApiAuthenticationOptions` (§3) holding `Authority`, `Audience`,
  `RequireHttpsMetadata`, `DisableAuthorization`, `ApiKeys`, and `ApiKeyFailureThrottle` (the throttle of failed
  API keys, on by default; its keys are in [Planes and authorization](rest-api-and-clients-planes-and-authorization.md)).
- `EnableStore`: defaults to `false`. Whether the host should also call `MapWorkflowStoreApi` (§2). Read by the
  host itself, not by `AddWorkflowApi`/`MapWorkflowApi`; mapping the store plane is always a separate,
  explicit call.
- `EnableAdmin`: defaults to `false`, independent of `EnableStore`. Whether the host should also call
  `MapWorkflowAdminApi` (§2).
- `EnableApprovals`: defaults to `false`. Whether the host should also call `MapWorkflowApprovalApi` (§2).
- `EventHeartbeatInterval`: a `TimeSpan`, `00:00:15` by default. How long an events stream (§2), the instance's or
  the store plane's, may be quiet before the API writes a `: keepalive` comment line to it. Must be above zero and at most 60 seconds, or `AddWorkflowApi`
  throws: the heartbeat has to come well within the 100 seconds after which the UI's forwarder cuts a quiet connection
  (and any proxy's own limit), and the longest bound keeps it so. A shorter one costs a few bytes per stream per
  interval and tells the API sooner that a reader has gone away.
- `Cors`: a `WorkflowApiCorsOptions`. `AllowedOrigins` is empty by default, which configures no CORS at all. Each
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
          "HubNames": [ "default" ],
          "WorkflowNames": [ "orders-*" ]
        }
      ]
    }
  }
}
```

`WorkflowNames` limits the key to the workflow names that match. Spell it exactly: a misspelled or wrongly shaped entry
leaves the key unrestricted without an error, as
[Where a caller's patterns come from](rest-api-and-clients.md#where-a-callers-patterns-come-from) explains.

Note the `AddWorkflowApi`/`MapWorkflowApi` split: `AddWorkflowApi` must run before `Build()` (it registers
services), while a task hub's store/client registrations must *also* happen before `Build()`, but
`MapWorkflowApi` itself just needs to run after `Build()`, reading the same `WorkflowApiOptions` singleton the
host already bound, so the host's provider-selection loop and the library's route-mapping necessarily agree on
which task hubs exist.

## 6. The Refit client

`docs/dev/code-standards.md` requires every HTTP client in this repository to be an interface written by hand with
Refit attributes. Refit generates the implementation; the interface is not generated from the API's OpenAPI document,
because no OpenAPI generator in use here (NSwag, Kiota) emits Refit, and a generated client would be a second client
style in a code base that requires one. `IWorkflowApiClient`
(`IWorkflowApiClient*.cs` in `src/workflow/Api/Client/`) is that hand-written interface for the control plane, and
`IWorkflowAdminApiClient` the separate one for the admin plane, both kept honest by the same contract golden described
in §4, plus `ClientContractParityTests`.

Every method returns `ApiResponse<T>` rather than the bare payload, deliberately: the list endpoint carries its
total in the `X-Total-Count` header, and several operations answer `501` for a capability the deployment lacks
(§7); both invisible to a caller handed only a deserialized body. `WorkflowApiContracts.cs`
(`src/workflow/Api/Client/WorkflowApiContracts.cs`) declares the client's own DTOs rather than sharing the
server's internal contract types (`Contracts/WorkflowContracts.cs`). A client that referenced the server's types directly would
compile against whatever the server happens to be right now, hiding the fact that it's talking over a wire to a
*version* of an API. One notable divergence from the server DTOs: `WorkflowInstanceResponse.Status` is a `string`
client-side (not the server's `WorkflowStatus` enum). Binding it to a local enum would throw on any status value
added server-side, turning a forward-compatible server addition into an outage for every already-deployed client.
The same reasoning extends to the newer fields: `ListWorkflowsAsync`/`CountWorkflowsAsync`'s `runtimeStatus`
parameter and `StartWorkflowRequest.ReuseIfStatus` are both `string`/`string[]`, not `WorkflowStatus`, for the
identical forward-compat reason: this client declares no dependency on the engine's own status type at all
(`Workflow.Api.Client` carries zero `ProjectReference`s by design). `ListWorkflowsAsync`/`CountWorkflowsAsync`'s
`tag` parameter and `StartWorkflowRequest.Tags`/`StartAt` mirror the REST fields described in §2 directly.

For [hidden instances](rest-api-and-clients-planes-and-authorization.md#hidden-instances) the client has `StartWorkflowRequest.IsHidden`,
`WorkflowInstanceResponse.IsHidden`, `WorkflowApiFeatureNames.WORKFLOW_HIDDEN` and a `bool? includeHidden` parameter on
`ListWorkflowsAsync` (after `sort`), `CountWorkflowsAsync`, `GetWorkflowTrendAsync` and `ListWorkflowRunsAsync`, in each
case before the cancellation token.

Register it with `AddWorkflowApiClient`
(`src/workflow/Api/Client/WorkflowApiClientServiceCollectionExtensions.cs`), which configures a
matching `System.Text.Json` serializer (camelCase, nulls omitted, enums as strings), deliberately not a default,
since a mismatch here deserializes silently into empty objects rather than throwing:

```csharp
services
    .AddWorkflowApiClient(new Uri("https://workflow-api.internal"))
    .AddHttpMessageHandler<MyCredentialHandler>(); // your own DelegatingHandler: attaches a bearer/API-key credential
```

No authentication is attached inside `AddWorkflowApiClient` itself; how a credential is obtained differs per
caller (interactive OIDC for a browser-backed host, a service's own credentials for a daemon), so
`configureClient` and the returned `IHttpClientBuilder` are the seam for attaching one. `Workflow.Ui` does not use this
registration: `AddUiApiClient` builds its clients in the user's scope and attaches the user's credential
([UI shell sign-in and API calls](../ui/shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls)).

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
`WasmLiveUpdateTests` shows in a browser ([WebAssembly render mode](../ui/webassembly.md)); the client sets nothing,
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

- [Workflow UI guide](../ui/workflow-screens.md): the Blazor screens consuming this API, and their authentication (§9).
- `docs/dev/code-standards.md`: the repo-wide Refit client pattern this interface follows.
- `docs/dev/architecture.md`: Dependency & layering conventions; why `Workflow.Api` may not choose
  a storage provider and `Workflow.Api.Client` may not share the server's DTOs.
