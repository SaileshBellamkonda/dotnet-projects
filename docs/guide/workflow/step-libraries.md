# Workflow step libraries

> **Scope**: the pre-built, reusable step libraries a workflow author plugs in to call HTTP, send mail, run generic
> data operations, run remote commands over SSH, transfer files over SFTP and FTPS, integrate with ServiceNow, and automate network
> devices via NetTiller, without writing that integration code themselves. Covers what exists in
> `src/workflow/Steps/{Data,Http,Mail,Ssh}/`, `src/servicenow/Workflow/`, and `src/nettiller/Workflow/Steps/` today,
> library by library, plus how to add a new one following the same pattern. NetTiller's own steps and workflows are
> covered in full, catalogue and all, by [NetTiller workflow steps](../nettiller/11a-registration-and-step-catalogue.md#11-workflow-steps); this doc only places
> it in the cross-product-exception pattern. General workflow/step/entity authoring is in
> [Workflow authoring guide](authoring-guide.md). Engine, storage and the REST API are covered by the other docs in
> this folder. See also [Database steps](database.md), [Transforming data in a workflow](transform.md), [Working with files](files.md),
> [Transferring files with SFTP and FTPS](file-transfer.md), [Running programs](script.md), [Running PowerShell](powershell.md),
> [Running Terraform and OpenTofu](terraform.md),
> [Managing LDAP and Entra ID directories](directory.md), [Running containers](container.md),
> [Slack messages and approval cards](collaboration-slack.md),
> [Teams messages and approval cards](collaboration-teams.md),
> [GitHub and GitLab steps](collaboration-source-control.md),
> [Azure DevOps steps](collaboration-azure-devops.md),
> [Jira steps](collaboration-jira.md),
> [REST connectors defined as data](rest-connectors.md),
> [Kubernetes steps](kubernetes.md),
> [Ansible steps](ansible.md),
> [Messaging with RabbitMQ, Azure Service Bus, Kafka and Amazon SQS](messaging.md) and
> [Object storage with S3 and Azure Blob](object-storage.md).

## Table of Contents
1. [The plug-in pattern](#1-the-plug-in-pattern)
2. [Data](#2-data)
3. [Http](#3-http)
4. [Mail](#4-mail)
5. [ServiceNow](#5-servicenow)
6. [SSH](#6-ssh)
7. [NetTiller](#7-nettiller)
8. [OpsRotaPlus steps](#8-opsrotaplus-steps)
9. [Adding a new step library](#9-adding-a-new-step-library)
10. [Connections](#10-connections)
11. [The step catalogue](#11-the-step-catalogue)

---

## 1. The plug-in pattern

Data, Http, Mail and SSH are each a single merged project, `Workflow.Steps.{X}` under `src/workflow/Steps/{X}/`
(namespace `GoldBull.Workflow.Steps.{X}`): one or more interfaces whose methods carry
`[Step(Name = "...", Version = "...")]` plus their request/response DTOs, `internal sealed` implementation class(es)
under `Internal/` wrapping whatever external dependency the library integrates (`DbProviderFactory`, `SmtpClient`,
this repo's generic JSON `HttpClient` wrapper, `SSH.NET`), and the DI extension, all in one project, referencing
`Workflow` (the engine) directly. Mail has a second project for [MailKit](#4-mail). Http and SSH have two interfaces in
their one project (`IJsonHttpSteps`/`IHttpSteps`, see [§3](#3-http), and `ISshSteps`/`ISftpSteps`, see
[§6](#6-ssh)); ServiceNow and NetTiller are the exceptions to the merged-project
shape itself, each needing a sanctioned cross-product edge from its own product back to the workflow engine.
ServiceNow splits across two projects, `ServiceNow.Workflow.Abstractions` (contracts) and `ServiceNow.Workflow`
(implementation); see [§5](#5-servicenow). NetTiller splits across three, because its workflow layer separates
*workflows* from *steps*: `NetTiller.Workflow.Abstractions` (contracts), `NetTiller.Workflow` (the product's own
workflows), and `NetTiller.Workflow.Steps` (the step library proper, the thing this doc is otherwise about); see
[§7](#7-nettiller). The dependency rules in
`docs/dev/architecture.md` cover why these two split and why Data, Http, Mail and SSH do not.

A host wires a library in with an `Add{Feature}Steps(this IWorkflowWorkerBuilder, ...)` extension method
(`GoldBull.Workflow.Steps.{X}`), which does two things: registers the interface implementation with DI (keyed,
if a `serviceKey` is supplied, for multi-tenant/multi-provider scenarios), and calls
`builder.AddAnnotatedStepsFromInterface<IXSteps>(serviceKey)`
(`src/workflow/Workflow/WorkflowWorkerRegistrationExtensions.cs`) to reflect over the interface's
`[Step]`-attributed methods and register each as a `MethodStep` (`src/workflow/Workflow/Engine/MethodStep.cs`). A
workflow body never subclasses `StepBase<TInput, TResult>` to consume one of these (see
[Workflow authoring guide](authoring-guide.md) for that authoring path). It instead calls `context.CreateClient<IXSteps>()` (or
`CreateRetryableClient<IXSteps>(policy)` for durable retry backed by workflow timers) on its `WorkflowRunContext`,
and invokes methods on the returned proxy exactly as if it held a real `IXSteps` instance
(`src/workflow/Workflow/WorkflowRunContextExtensions.cs`). Every call the proxy makes becomes a
`WorkflowRunContext.ScheduleStep<TResult>` invocation keyed off the method's `[Step]` name/version,
with no hand-written step name strings or manual parameter serialization at the call site.

The implemented libraries are Data, Http, Mail, SSH, [FTP](file-transfer.md), [Transform](transform.md), [Files](files.md), [Script](script.md), [PowerShell](powershell.md), [Terraform](terraform.md), [LDAP and Entra ID](directory.md), [Container](container.md), [Crypto and Webhook](crypto-and-webhook-send.md), [Slack](collaboration-slack.md), [Teams](collaboration-teams.md), [GitHub and GitLab](collaboration-source-control.md), [Azure DevOps](collaboration-azure-devops.md), [Jira](collaboration-jira.md), [RabbitMQ, Azure Service Bus, Kafka and Amazon SQS](messaging.md), [S3 and Azure Blob](object-storage.md) and [Connections](#10-connections) here,
[OpsRotaPlus's](#8-opsrotaplus-steps), ServiceNow's and NetTiller's. The Data steps and
ServiceNow's Table and Import Set API steps return `StepResponse` / `StepResponse<T>`
(`src/workflow/Workflow/StepResponse.cs`): a required `StepCode`, an optional `Error`, and (for the generic form) typed
`Data`. Every other step interface returns its own result records or primitives directly.
Every implementation except OpsRotaPlus's converts an unhandled exception into `StepFailureException` so the workflow observes a
structured failure rather than an arbitrary CLR exception (a cancellation requested through the step's own
`CancellationToken`, a lost lease, a worker abort or the attempt timeout, is the exception: it propagates as an
`OperationCanceledException` so the engine can tell an abort or timeout from a failure), and every library except OpsRotaPlus's instruments itself with
`Meter`/`Counter`/`UpDownCounter`/`Histogram` via `WorkflowInfrastructureMeter`
(`src/workflow/Abstractions/WorkflowInfrastructureMeter.cs`) or an injected `IMeterFactory`.

## 2. Data

**`Workflow.Steps.Data`** (`GoldBull.Workflow.Steps.Data`, under `src/workflow/Steps/Data/`) is a single project
combining the contract and the implementation. It defines `IDatabaseSteps`
(`src/workflow/Steps/Data/IDatabaseSteps.cs`): provider-agnostic database operations, all parameterized
to prevent SQL injection.

**The command text is trusted input.** The parameterization covers parameter values only: each is bound through a
`DbParameter` and never becomes part of the text. The command text, the command type and the parameter names are handed
to the database provider as given, so a workflow must never build them from untrusted input, such as a workflow input,
an HTTP response or a message. Whoever controls them runs SQL, or any stored procedure, with the rights of the
connection, so give the account of the connection string only the rights the workflows need.

[Database steps](database.md) covers all six, with transactions, bulk inserts and exports. The first three:

- `ExecuteQueryV2Async(command, parameters?, commandType = Text)` → `StepResponse<JsonArray>`: one `JsonObject`
  per result row.
- `ExecuteNonQueryV2Async(command, parameters?, commandType = Text)` → `StepResponse<int>`: rows affected.
- `ExecuteScalarV2Async(command, parameters?, commandType = Text)` → `StepResponse<JsonNode>`: single-value result.

It implements the interface in `DatabaseSteps` (`src/workflow/Steps/Data/Internal/DatabaseSteps.cs`), built on
`System.Data.Common.DbProviderFactory`, provider-agnostic ADO.NET, configured by `DatabaseOptions`
(`ConnectionString`, `ProviderName`, plus optional `ConfigureDbParameter`/`ConfigureDbCommand` hooks, in
`src/workflow/Steps/Data/DatabaseOptions.cs`). Parameter binding and result-row-to-JSON conversion are written
in an AOT-safe style: explicit type switches (`ConvertParameterType`/`ToJsonNode`) rather than reflection-based
(de)serialization, even though the workflow product currently builds with `IsAotCompatible=false` by default
(DispatchProxy-based step clients, reflection-based step/workflow scanning, and Refit's dynamic proxies run through
most of the product; see `src/workflow/Directory.Build.props`).

`ExecuteQueryV2Async` reads its whole result into memory, and the result is recorded in the workflow history.
`DatabaseOptions.MaxRows` bounds both: it is 10000 by default (`DatabaseOptions.DEFAULT_MAX_ROWS`), and a query that
returns more rows fails the step with `The query returned more rows than DatabaseOptions.MaxRows (N).` rather than
returning part of the result. Set it to `null` to remove the limit.
The command has run by then, so a statement that changes data and returns rows keeps its effect. A value below 1 throws
`ArgumentOutOfRangeException` when the steps are created.

Register with `AddDatabaseSteps(string? serviceKey = null)`
(`src/workflow/Steps/Data/WorkflowStepsDataWorkerBuilderExtensions.cs`), which resolves `DatabaseOptions`
via `IOptions<T>` (or `IOptionsMonitor<T>.Get(serviceKey)` when keyed). The required `ConnectionString` and
`ProviderName` are validated when the host starts (`ValidateOnStart`), so a missing value fails the start with an
`OptionsValidationException` instead of the first step run:

```csharp
builder.AddDatabaseSteps();          // default, single database
builder.AddDatabaseSteps("Reports"); // keyed, e.g. a second database/tenant
```

Usage inside a workflow (see [Workflow authoring guide](authoring-guide.md) for `WorkflowBase<TInput, TResult>` itself):

```csharp
IDatabaseSteps db = context.CreateClient<IDatabaseSteps>();
StepResponse<JsonArray> result = await db.ExecuteQueryV2Async(
    "SELECT id, status FROM orders WHERE customer_id = @CustomerId",
    new Dictionary<string, object?> { ["CustomerId"] = input.CustomerId });
```

## 3. Http

**`Workflow.Steps.Http`** (`GoldBull.Workflow.Steps.Http`, under `src/workflow/Steps/Http/`) is a single project
combining the contract and the implementation. It defines `IHttpSteps`, whose `Http/Send` step calls an HTTP API through
a named connection and is described in [HTTP requests from a workflow](http.md), and `IJsonHttpSteps`
(`src/workflow/Steps/Http/IJsonHttpSteps.cs`): `GetV1Async`/`PostV1Async`/`PutV1Async`/`PatchV1Async`/
`DeleteV1Async`, each taking a `JsonHttpRequestV1` (`Path`, optional JMESPath `PathExpression` to extract from the
response, optional JSON `Body`, `Query`, `Headers`, and a `JsonHttpRequestOptions` flags value: `SkipContent`,
`OnErrorReturnContent`, `OnErrorRaiseException`) and returning a `JsonHttpResponseV1` (`StatusCode`, parsed
`Content`, `Headers`, `RawContent`, `IsSuccessCode()`). The companion `HttpResultType` enum (`Raw`/`Json`/`Xml`/
`None`) is defined in this project but not currently referenced by `IJsonHttpSteps` itself.

It implements the interface in `JsonHttpSteps` (`src/workflow/Steps/Http/Internal/JsonHttpSteps.cs`), layered on
`IJsonHttpClient` from this repo's generic HTTP infrastructure (the foundation `Http` project, registered via
`AddJsonHttpClient`, in `src/foundation/Http/HttpServiceCollectionExtensions.cs`), which in
turn is a Refit-generated client. Each verb method delegates to a shared `ExecuteAsync` that runs the JMESPath
extraction with the registered `IJmesPathEngine` (so a function added with `AddJmesPathFunction` applies, see
[JSON](../json/index.md#16-your-own-functions)) and applies the request's error-handling options.

A request without a `Body` is sent without one: a GET has no content, and the other verbs send an empty body with
`Content-Type: application/json`.

`Path` is appended to the base address of the HTTP client and cannot leave it: a path that contains `://`, starts with
`//` or has a `.` or `..` segment fails the step before any request is sent. It is sent as a path only, so put query
parameters in `Query`.

Register with `AddJsonHttpSteps(string serviceKey, jsonHttpClientServiceKey?, httpClientName?, RefitSettings? settings = null)`
(`src/workflow/Steps/Http/WorkflowStepsHttpWorkerBuilderExtensions.cs`): `serviceKey` is required here
(unlike Data/Mail/ServiceNow) because it doubles as the keyed HTTP client registration used to target a specific
API:

```csharp
builder.AddJsonHttpSteps("orders-api"); // registers both the HTTP client and IJsonHttpSteps keyed "orders-api"
```

Without `settings` the registered `IJsonHttpClient` also sends and reads your own types, by reflection: camel case
names and enums as camel case text. `settings` that you pass are used as they are. A client that you registered under
the same key before keeps its own settings, and one registered by `AddJsonHttpClient` without settings handles JSON
documents such as `JsonNode` only.

Usage inside a workflow:

```csharp
IJsonHttpSteps http = context.CreateClient<IJsonHttpSteps>("orders-api");
JsonHttpResponseV1 response = await http.PostV1Async(new JsonHttpRequestV1(
    Path: "/v1/orders",
    Body: JsonNode.Parse(JsonSerializer.Serialize(input.Order))));
```

`Path` is appended to the base address of the client, with or without its leading `/`. A path with a scheme, a leading
`//` or a `.` or `..` segment fails the step.

## 4. Mail

[Sending and reading mail](mail.md) covers both mail packages: the send steps, OAuth2, attachments, the mailbox steps
and their limits.

**`Workflow.Steps.Mail`** (`GoldBull.Workflow.Steps.Mail`, under `src/workflow/Steps/Mail/`) combines the contract and
the implementation. It defines `IEmailSteps`
(`src/workflow/Steps/Mail/IEmailSteps.cs`): `SendEmailV1Async(EmailNotificationDataV1)`,
`SendEmailV2Async(EmailNotificationDataV2)` and
`EmailDataToTextV1Async(EmailNotificationDataV1)` (renders the same data as plain text, for audit logging/preview).
`EmailNotificationDataV1` carries `From`, `To`, `Subject`, optional `Body`/`IsBodyHtml`, `Cc`, `ReplyTo`; `V2` adds
`Bcc`, `Attachments` and `MessageId`.

**`Workflow.Steps.Mail.MailKit`** (`GoldBull.Workflow.Steps.Mail.MailKit`, under `src/workflow/Steps/Mail/MailKit/`)
sends the same steps through MailKit, registered with `AddMailKitEmailSteps` in place of `AddSmtpEmailSteps`, and adds
`IMailboxSteps` (`Email/Search`, `Email/Read`, `Email/SaveAttachment`, `Email/Move`), registered with
`AddMailKitMailboxSteps`.

It implements the interface in `SmtpEmailSteps` (`src/workflow/Steps/Mail/Internal/SmtpEmailSteps.cs`), built on
`System.Net.Mail.SmtpClient`, configured by `SmtpSettings` (`Host`, `Port`, `UseSSL`, optional `Credential`, falling
back to Windows default credentials when unset and running on Windows). A `Credential` with a non-empty user name or
password requires `UseSSL = true`: the registration refuses to resolve the steps otherwise (an options validation
failure, and an `InvalidOperationException` from `SmtpEmailSteps`), so credentials never cross the wire in clear text. An
unauthenticated relay (no `Credential`, for example port 25 inside a trusted network) may stay without TLS. HTML bodies are converted to plain text via
`UnDotNet.HtmlToText` for `EmailDataToTextV1Async`.

An address that appears twice in `To`, `Cc`, `Bcc` or `ReplyTo`, in any letter case, is added to that list once. A failed send
counts on the `step.send_email.failures` counter; a canceled step does not.

Register with `AddSmtpEmailSteps(string? serviceKey = null)`
(`src/workflow/Steps/Mail/WorkflowStepsMailWorkerBuilderExtensions.cs`). The required `Host` (and the rule that a
credential needs `UseSSL`) is validated when the host starts (`ValidateOnStart`), so a missing value fails the start with
an `OptionsValidationException` instead of the first send:

```csharp
builder.AddSmtpEmailSteps();          // default SMTP configuration
builder.AddSmtpEmailSteps("TenantA"); // keyed, e.g. per-tenant SMTP settings
```

Usage inside a workflow:

```csharp
IEmailSteps mail = context.CreateClient<IEmailSteps>();
await mail.SendEmailV1Async(new EmailNotificationDataV1(
    From: "workflows@example.com",
    To: [input.RecipientEmail],
    Subject: "Order confirmed",
    Body: $"Order {input.OrderId} is confirmed.",
    IsBodyHtml: false));
```

## 5. ServiceNow

Unlike Data, Http, Mail and SSH, this step library does not live under `src/workflow/Steps/`: it moved out of the workflow
product entirely, into `src/servicenow/Workflow/`, because the step contracts and their implementation are
ServiceNow-specific knowledge that belongs to the ServiceNow product, not to the engine. It stays split across two
projects (contracts and implementation) because it needs the engine edge back to the workflow engine (`[Step]`,
`StepResponse<T>`, `IWorkflowWorkerBuilder`, `AddAnnotatedStepsFromInterface`). The architecture rule decides that edge
by the project's name and folder, not by a list
(architecture, `docs/dev/architecture.md`): `ServiceNow.Workflow` and
`ServiceNow.Workflow.Abstractions` qualify, as NetTiller's workflow-layer projects do ([§7](#7-nettiller)).

**`ServiceNow.Workflow.Abstractions`** (`GoldBull.ServiceNow.Workflow`, under `src/servicenow/Workflow/Abstractions/`)
defines two ServiceNow API interfaces (and the ticket-dedup contracts, below):

- `IServiceNowTableApiSteps` (`src/servicenow/Workflow/Abstractions/IServiceNowTableApiSteps.cs`): full
  CRUD against a ServiceNow table: `GetV2Async<T>` (query), `CreateV2Async<TReq,TResp>`, `GetV2Async<TResp>` (by
  id), `UpdateV2Async<TReq,TResp>` (PATCH), `ReplaceV2Async<TReq,TResp>` (PUT), and `DeleteRecordV1Async` (the one
  delete, which takes the table and the `sys_id`). Every V2 method is generic over strongly-typed request/response
  DTOs (`Dictionary<string, object>` gives the untyped form) and takes a `CancellationToken`. A V2 method returns the
  unwrapped record (or the list of records): ServiceNow answers every Table API call with a `{"result": ...}`
  envelope, which the client's response transformer removes before the DTO is read, so `TResp` models the record
  itself. Query parameters
  (field selection, display-value preference, domain separation, pagination) go through
  `ServiceNowParms`/`ServiceNowParmsExtended`.
- `IServiceNowImportApiSteps` (`src/servicenow/Workflow/Abstractions/IServiceNowImportApiSteps.cs`): posts
  to and reads from an import set staging table (`PostV2Async`, `GetV2Async`), returning
  `ServiceNowImportSetResponse` (`ImportSet`, `StagingTable`, a `Result` list of `ServiceNowImportSetResultItem`
  with per-record `Status`/`SysId`/`ErrorMessage`).

`TicketId` (`TicketType` + `Id`, `src/servicenow/Workflow/Abstractions/TicketId.cs`) is also defined in this
project but not yet referenced by either interface; it is a forward-looking cross-ITSM identifier, not currently wired
into a method signature.

**`ServiceNow.Workflow`** (`GoldBull.ServiceNow.Workflow`, under `src/servicenow/Workflow/`) implements both in
`ServiceNowTableApiSteps` (`src/servicenow/Workflow/Internal/ServiceNowTableApiSteps.cs`) and
`ServiceNowImportApiSteps` (`src/servicenow/Workflow/Internal/ServiceNowImportApiSteps.cs`), layered on this
repo's ServiceNow REST client, `ServiceNow.Api.Client` (`IServiceNowTableApiClient` / `IServiceNowImportApiClient`,
Refit-generated, and itself never references the workflow product) rather than talking to ServiceNow directly.
The step library is a thin, telemetry-and-`StepFailureException`-wrapped translation over that client. The step
signatures take the client's own `ServiceNowParms`/`ServiceNowParmsExtended` types (namespace
`GoldBull.ServiceNow.Api.Client`).

Register with `AddITSMServiceNowTableApiSteps(serviceKey?, tableApiClientServiceKey?, httpClientName?, RefitSettings? settings = null)`
and `AddITSMServiceNowImportApiSteps(serviceKey?, importApiClientServiceKey?, httpClientName?, RefitSettings? settings = null)`
(`src/servicenow/Workflow/WorkflowStepsServiceNowWorkerBuilderExtensions.cs`): both default the
underlying HTTP client's service key to the `serviceKey` of the instance when that is given, and otherwise to `"ServiceNow"`, so two keyed instances
never share a client:

```csharp
builder.AddITSMServiceNowTableApiSteps();
builder.AddITSMServiceNowImportApiSteps();
```

Usage inside a workflow:

```csharp
IServiceNowTableApiSteps snow = context.CreateClient<IServiceNowTableApiSteps>();
StepResponse<Dictionary<string, object>> incident = await snow.CreateV2Async<Dictionary<string, object>, Dictionary<string, object>>(
    "incident",
    new Dictionary<string, object> { ["short_description"] = "Order fulfillment failed" });
```

**ITSM ticket dedup.** The same two projects also hold a workflow and its steps for finding and closing
duplicate tickets: the workflow `ITSM/Ticket/Dedup` `V1` schedules the steps `ITSM/Ticket/FindDuplicates` and
`ITSM/Ticket/ResolveDuplicates`, declared by `ITicketDedupSteps` in `ServiceNow.Workflow.Abstractions`. Unlike the two
interfaces above, its methods take one request DTO plus the engine's `CancellationToken` and return result DTOs
directly, not `StepResponse<T>`. `ServiceNow.Workflow.Abstractions` also holds the DTOs, the validation and the
product-independent template base class `TicketDedupStepsBase`; `ServiceNow.Workflow` holds the workflow
(`TicketDedupWorkflow`, plus `TicketDedupWorkflowBase<TInput>` to override how duplicates are resolved) and
`ServiceNowTicketDedupSteps`, the implementation over the Table API client. Register both on the worker:

```csharp
builder.AddITSMTicketDedupWorkflow();         // the workflow ITSM/Ticket/Dedup V1
builder.AddITSMServiceNowTicketDedupSteps();  // ITicketDedupSteps over the Table API client, default client key "ServiceNow"
```

`AddITSMServiceNowTicketDedupSteps(serviceKey?, tableApiClientServiceKey?, httpClientName?, RefitSettings? settings = null)`
takes the same parameters as `AddITSMServiceNowTableApiSteps` and registers the Table API client the same way, so the
two can share a client key. `AddITSMTicketDedupWorkflow<TWorkflow>()` registers a subclass of the base workflow (with
its own `[Workflow]` name and version) instead of, or next to, the default. The inputs, the matching and comparison
rule, the text operators, the result, resolution and its limits are in
[ITSM ticket dedup guide](../itsm-ticket-dedup/index.md).

**HTTP retries.** Every ServiceNow step (Table API, Import API and ticket dedup) goes through the same ServiceNow
client, which retries transient HTTP failures itself:

- A safe request (`GET`, `HEAD`, `OPTIONS`) is retried on a transport failure, `408`, `429` and any `5xx`; a state-changing
  request (`POST`, `PUT`, `PATCH`, `DELETE`) is retried on `429` only, so an Import Set `POST` is never replayed after a `5xx`.
- Defaults: 3 retries, exponential backoff with jitter from 2 s, `Retry-After` honoured and capped at 30 s. When the retries
  run out the step sees the last response.
- Tune it with `services.Configure<HttpRetryStrategyOptions>("<http client name>", o => ...)` (the options name is the
  HTTP client name, or the service key when no `httpClientName` is passed). It is a retry strategy only, with no timeout
  or circuit breaker, installed once per client name; do not stack another retry handler on the same named client.
  Details: [ServiceNow specifics of ITSM ticket dedup](../itsm-ticket-dedup/09-resolving-servicenow-and-the-durable-task-adapter.md#12-servicenow-specifics).

## 6. SSH

**`Workflow.Steps.Ssh`** (`GoldBull.Workflow.Steps.Ssh`, under `src/workflow/Steps/Ssh/`) is a single project
combining the contract and the implementation, built on `SSH.NET`. Unlike Data/Http/Mail, it exposes **two**
interfaces from the one project: `ISshSteps` for interactive command execution and `ISftpSteps` for file transfer,
because SSH.NET represents the two through different client types (`SshClient` vs `SftpClient`), while
connection setup, authentication, and host-key verification are shared logic both interfaces' implementations call.

Every method of both interfaces takes a trailing `CancellationToken cancellationToken = default`. The step proxy of a
workflow does not send it, so a workflow body leaves it out; the worker passes the token of the running step. A cancel
surfaces as `OperationCanceledException`. A command that is running is asked to end by a signal, and one that ignores
the signal keeps running on the server.

`ISshSteps` (`src/workflow/Steps/Ssh/ISshSteps.cs`):
- `ExecuteCommandV1Async(SshCommandRequestV1, CancellationToken)` → `SshCommandResultV1`: runs a single command over
  its own exec channel, returning exit status, stdout/stderr (each truncated to `SshOptions.MaxOutputLength`, flagged
  via `OutputTruncated`/`ErrorTruncated`), and `ExitSignal` when the remote process was killed by a signal instead of
  exiting normally. When `OnNonZeroExitRaiseException` raises, the failure message names the host and the exit status or
  signal, never the command line, because the message is persisted in the workflow history.
- `ExecuteScriptV1Async(SshScriptRequestV1, CancellationToken)` → `SshScriptResultV1`: runs an ordered list of
  commands, each in its own exec channel (SSH.NET does not multiplex a shared login shell across commands, so state like
  `cd` does not carry over between them), stopping at the first failing command unless `ContinueOnError` is set. A
  raised script failure names the host and the position of the first failing command, not its text.
- `TestConnectionV1Async(SshConnectivityRequestV1, CancellationToken)` → `SshConnectivityResultV1`: connects and
  disconnects without running a command, to probe reachability, credentials, and host-key trust in isolation.

A command that outlasts `SshOptions.CommandTimeout` fails the step, whatever the request options and `ContinueOnError`
say, with `Command on host '<host>' timed out after <timeout>.` or, in a script, `Script execution failed on host
'<host>': command <number> timed out after <timeout>.` The cause is a `TimeoutException`; neither carries the command
line.

`ISftpSteps` (`src/workflow/Steps/Ssh/ISftpSteps.cs`) has seven operations. [Transferring files with SFTP and
FTPS](file-transfer.md) describes them, the host key check and the FTPS library, `Workflow.Steps.Ftp`.
- `ListV1Async`, `ExistsV1Async`, `MoveV1Async`, `DeleteV1Async` and `CreateDirectoryV1Async` list a folder, test a path,
  move a file, delete a file, link or folder, and create a folder.
- `UploadV1Async(SftpUploadRequestV1, CancellationToken)` → `SftpTransferResultV1`: uploads from a local path or inline
  base64 content, optionally creating the remote directory first and computing a SHA-256 of the uploaded bytes.
- `DownloadV1Async(SftpDownloadRequestV1, CancellationToken)` → `SftpTransferResultV1`: downloads to a local path, or
  returns the content inline as base64 subject to `SshOptions.MaxInlineTransferBytes`, which is checked against the
  reported file size and again while the content arrives. A download to a local path is written to a temporary file next
  to the target and moved over it only after the transfer succeeded, so a failed transfer leaves an existing target
  intact. The path is resolved again during that write, and the step fails if it changed. A replaced file keeps only its
  permission bits, not its owner, group or access lists.

**`LocalPath` is confined to `SshOptions.AllowedLocalRoots` by default.** Both requests' `LocalPath` is step
input, which can originate from a workflow start payload. Unrestricted, it would let a caller read or write any
file the worker process can reach. `LocalPath` is resolved and checked against
`AllowedLocalRoots` *before* `UploadV1Async`/`DownloadV1Async` open any connection, by the `ConfinedPathResolver` of
`GoldBull.Utils`: it requires an absolute path that resolves inside one of the configured roots, and walks every path
segment below the root resolving (and re-validating) any symlink it finds, up to 40 hops. `AllowedLocalRoots` is empty by default, which rejects
every `LocalPath`: a deployment that uses `LocalPath` at all must configure at least one directory. This is not a
defense against every attacker with filesystem access: a symlink created after the check but before the transfer
opens the file (a check-then-open race), or a hard link already present inside an allowed root, are both outside
what a path check alone can close; both require write access to a directory the worker already trusts.

Both request families accept an optional `SshConnectionOverrideV1` (`Host`/`Port` only, never `Username`, so a
request can retarget which host it reaches but never widen its own credentials) to target a different host per
call, honored only when `SshOptions.AllowRequestConnectionOverride` permits it. It defaults to `false`, so a request can
reach only the configured host; `true` lets a request redirect the configured credentials to any host and port. Every result is its own record
(`SshCommandResultV1`, `SshScriptResultV1`, `SshConnectivityResultV1`, `SftpTransferResultV1`) rather than
`StepResponse<T>`, mirroring `IJsonHttpSteps`/`IEmailSteps`'s precedent of a self-describing result when the
operation already carries its own success/failure shape (an SSH exit status, an SFTP byte count, a connectivity
boolean).

It implements both interfaces in `SshSteps`/`SftpSteps` (`src/workflow/Steps/Ssh/Internal/`), layered on `SSH.NET`'s
`SshClient`/`SftpClient`, configured by `SshOptions` (`Host`, `Port = 22`, `Username` (`[Required]`), `Password`,
`PrivateKey`/`PrivateKeyPath`/`PrivateKeyPassphrase`, `AllowKeyboardInteractive`, `ConnectionTimeout`,
`CommandTimeout`, `KeepAliveInterval`, `SftpOperationTimeout`, `MaxOutputLength`, `MaxInlineTransferBytes`,
`AllowedLocalRoots` (empty by default, see below), `HostKeyVerification` (`Strict`/`AcceptAny`),
`HostKeyFingerprints` (per-host trusted SHA-256 fingerprint, required when a host is used in `Strict` mode),
`AllowRequestConnectionOverride`, and a final `ConfigureConnectionInfo` hook, in
`src/workflow/Steps/Ssh/SshOptions.cs`).
`SshConnectionFactory.Create`
(`src/workflow/Steps/Ssh/SshConnectionFactory.cs`) is the shared, pure/hermetic connection-building logic both step
classes call: it merges the request override with the configured target, validates host/username/port, builds the
authentication method chain (private key, then password, then keyboard-interactive, whichever are configured; the
keyboard-interactive method answers with the password only a prompt containing "password" or "passcode", and gives every
other prompt an empty answer),
and constructs SSH.NET's `ConnectionInfo`. `SshConnectionContext`
(`src/workflow/Steps/Ssh/SshConnectionContext.cs`) owns the resulting connection resources and verifies the
server's host key against `HostKeyVerification`/`HostKeyFingerprints` when the SSH.NET client raises its
`HostKeyReceived` event.

Register with `AddSshSteps(string? serviceKey = null)`
(`src/workflow/Steps/Ssh/WorkflowStepsSshWorkerBuilderExtensions.cs`), which resolves `SshOptions` via
`IOptions<T>` (or `IOptionsMonitor<T>.Get(serviceKey)` when keyed) and registers both `ISshSteps` and `ISftpSteps`.
The required `Username` is validated when the host starts (`ValidateOnStart`), so a missing value fails the start with an
`OptionsValidationException` instead of the first step run:

```csharp
builder.AddSshSteps();            // default target host
builder.AddSshSteps("Bastion");   // keyed, e.g. a second jump host
```

```csharp
// AllowedLocalRoots is empty by default -- populate it explicitly for any deployment that uses LocalPath.
services.Configure<SshOptions>(options =>
{
    options.Host = "deploy.internal";
    options.Username = "deploy";
    options.AllowedLocalRoots.Add("/var/workflow/transfers");
});
```

Usage inside a workflow:

```csharp
ISshSteps ssh = context.CreateClient<ISshSteps>();
SshCommandResultV1 result = await ssh.ExecuteCommandV1Async(new SshCommandRequestV1("systemctl restart nginx")
{
    Options = SshRequestOptions.OnErrorReturnOutput,
});

ISftpSteps sftp = context.CreateClient<ISftpSteps>();
await sftp.UploadV1Async(new SftpUploadRequestV1(
    RemotePath: "/opt/app/config.json",
    LocalPath: input.ConfigFilePath));
```

## 7. NetTiller

**`NetTiller.Workflow.Steps`** (`GoldBull.NetTiller.Workflow.Steps`, under `src/nettiller/Workflow/Steps/`) is the
step library that lets a workflow drive network devices (Cisco, Juniper, VyOS, Linux, and others) over SSH/Telnet
through the standalone `NetTiller` product, without a workflow author writing session, retry, or commit-safety logic
by hand. It references `Workflow` (for `[Step]`/`StepResponse<T>`/`IWorkflowWorkerBuilder`),
`NetTiller.Workflow.Abstractions` and the standalone `NetTiller.Core`, `NetTiller.Profiles` and
`NetTiller.Templates.TextExtract` projects (never the other way around: `NetTiller.Core` itself stays clear of the
workflow engine entirely, so it remains usable standalone in a plain ASP.NET Core or Generic Host app). It references no
protocol package: the host selects the session protocol. Register with
`AddNetTillerSteps(configurationSectionName, serviceKey?, validateOptionsOnStart?)`. Whatever that flag says, a host
does not start when it registered no output parser (`UseTextExtractTemplates` or `UseOutputParser`) or no driver beyond
the generic ones (`AddDefaultDrivers` or an `Add...Driver` verb of a vendor package).

A pack outside NetTiller ships its steps as a satellite and registers them with
`AddContributedSteps<I<Pack>Steps>(pack, owner, serviceKey, context => new <Pack>Steps(context))` instead of
`AddAnnotatedStepsFromInterface`. The helper checks the names, refuses a clash at the call and gives the step a
`DeviceStepContext` whose `Runner` supplies the deadline, the `[NT:<Code>]` failures and the scrubbing
([satellite guide](../nettiller/18-satellite-authoring.md#18-satellite-authoring-guide)).

`NetTiller.Workflow` (`GoldBull.NetTiller.Workflow`, under `src/nettiller/Workflow/`) is a second, sibling library in
the same product. It is not a step library at all, but the pre-built *workflows* (device run, fleet run, config backup,
config push, and their fleet/scheduled variants) that call `NetTiller.Workflow.Steps` internally. It is out of scope
for this document; a workflow author who only wants NetTiller's steps as building blocks for their own workflow
needs `NetTiller.Workflow.Steps` alone.

Full catalogue (every step and workflow, request/response DTOs, the failure taxonomy, replay-safety rules, and the
commit-model safety guarantees) lives in [NetTiller guide](../nettiller/index.md); start at
[§11 Workflow steps](../nettiller/11a-registration-and-step-catalogue.md#11-workflow-steps) and [§12 Workflows](../nettiller/12a-catalogue-replay-and-push-flow.md#12-workflows). This doc
does not duplicate it.

## 8. OpsRotaPlus steps

**`GoldBull.OpsRotaPlus.Workflow`** has steps that select an on-call rule, person and escalation level and notify by
email, SMS, phone call, push, Slack, Teams and webhook, registered with `AddOpsRotaPlusSteps`.
`AddOpsRotaPlusEscalationWorkflow` adds the escalation workflow on top. The names that begin with `OpsRotaPlus` are
reserved. See [OpsRotaPlus](../opsrotaplus/index.md#workflow-step-contracts) for the steps and
[OpsRotaPlus escalation](../opsrotaplus/escalation.md) for the workflow.

## 9. Adding a new step library

Contributor material, moved to `docs/dev/workflow/step-libraries.md`.

## 10. Connections

**`Workflow.Steps.Connections`** (`GoldBull.Workflow.Steps.Connections`) has one step, `Connections/Test`, and the
workflow `Connections/TestWorkflow` that runs it. Register them with
`AddConnectionSteps().AddConnectionTestWorkflow()` beside `AddConnections`. The names that begin with `Connections`
are reserved. `Http/Send`, `Http/Download`, `Http/Upload`, `Http/GraphQL` and `Http/Soap` also [read a connection](http.md), as does [`Webhook/Send`](crypto-and-webhook-send.md), and so do the OpsRotaPlus webhook steps, the [FTP steps](file-transfer.md#the-ftp-connection)
and the [mailbox steps](mail.md#7-work-on-a-mailbox). So do the [Slack steps](collaboration-slack.md), the
[Teams steps](collaboration-teams.md), the [GitHub and GitLab steps](collaboration-source-control.md), the
[Azure DevOps steps](collaboration-azure-devops.md) and the [Jira steps](collaboration-jira.md).
[Workflow connections](connections.md) says how to declare, test and use one.

`Workflow.Steps.Rest` (`GoldBull.Workflow.Steps.Rest`) turns a JSON document into one step per operation of a REST
service, each through a connection. See [REST connectors defined as data](rest-connectors.md).

## 11. The step catalogue

A worker that publishes to the worker registry lists the steps it can run, beside its workflows and entities, and
`GET /definitions?includeSteps=true` of the
[REST API](rest-api-and-clients.md#2-endpoint-surface) returns them with their input and output schemas, label and
description. A caller restricted to some workflow names sees only the steps whose names match.

- **Which steps.** Those registered from a method with `[Step]`, and those that the worker describes with
  `DescribeStep`. A step registered as a class or a delegate is not listed without a description, and a generic method
  is listed without schemas.
- **Labels.** Set `Label` and `Description` on `[Step]` or `[Workflow]`.
- **Marks.** `[ConnectionName("http")]` puts `x-connection` on a member of the schema, and `[SecretValue]` puts
  `writeOnly`. Both only describe: neither checks a value, and `[SecretValue]` removes nothing from history.
- **Limits.** A worker publishes at most 1,000 steps and 2 MiB of step schemas, a label of 100 and a description of
  1,000 characters. Over a limit, descriptions, then schemas, then entries are left out, and the worker logs it.
- A worker of an earlier version publishes no steps, and `PublishRegistry = false` publishes nothing.
