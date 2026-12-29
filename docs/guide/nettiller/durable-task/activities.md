# NetTiller on DTFx

> **Scope**: the Durable Task layer of the NetTiller product: the activity contracts and implementations
> (`NetTiller.DTFx.Abstractions`, `NetTiller.DTFx.Activities`), the orchestrations and planners (`NetTiller.DTFx`), their
> options, failure model, telemetry and tests. It wraps the same `INetTillerClient` facade as the workflow layer, so the
> device semantics (sessions, modes, commit safety, drivers) are documented once, in [the NetTiller guide](../index.md).
> The engine, replay rules, serialization boundary and test harness are in [the DTFx guide](../../dtfx/index.md) and
> [the DTFx authoring guide](../../dtfx/authoring.md). The two engines never reference each other; this page documents only the Durable Task
> side.

## Durable Task activities

`NetTiller.DTFx.Activities` (namespace `GoldBull.NetTiller.DTFx.Activities`) exposes the NetTiller client as eleven Durable
Task activities, and `NetTiller.DTFx.Abstractions` (namespace `GoldBull.NetTiller.DTFx`) defines their contracts: three
interfaces, their request and result DTOs, the failure vocabulary and the request checks. The package IDs are
`GoldBull.NetTiller.DTFx.Abstractions`, `GoldBull.NetTiller.DTFx.Activities` and, for the orchestrations,
`GoldBull.NetTiller.DTFx`. The activities are thin
wrappers over `INetTillerClient` (all but `Port/Profile`, which reads the driver registry and opens no connection): they check the request, apply the override policy, map the DTOs, cap and scrub the
output, record telemetry and map failures to `[NT:Code]` reasons. Connection building, credential resolution, prompts
and modes stay in `NetTiller.Core` ([the NetTiller guide](../index.md)), and so does the governance that a host registers on the
client: the activities run under it with no change to them ([Governance](governance-and-telemetry.md#governance)). The activity registration adds
no wire protocol, no output parser and no driver beyond the generic one: the host chooses them
([Registration](#registration)), with `UseSshProtocol` for every credential domain and `UseTelnetProtocol` in a domain of
its own where Telnet is allowed.

What the stack is, the replay rules, the serialization boundary and the way an activity is written, registered and
tested are in [the DTFx guide](../../dtfx/index.md) and [the DTFx authoring guide](../../dtfx/authoring.md) and are not repeated here. The orchestrations
that schedule these activities are described in [Orchestrations](orchestrations.md#orchestrations).

### Registration

```csharp
// The drivers and the templates belong to the whole container; AddDefaultDrivers and AddDefaultTemplates are the
// verbs of the NetTiller.Drivers package.
services.AddNetTiller(configure: null)
    .ConfigureDrivers(static drivers => drivers.AddDefaultDrivers())
    .UseTextExtractTemplates(static templates => templates.AddDefaultTemplates())
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true);
services.AddNetTiller(configure: null, serviceKey: "prod-core")
    .UseSshProtocol("NetTiller:ProdCore:Ssh", validateOptionsOnStart: true);

services.AddDurableTaskWorker(worker =>
{
    worker.AddNetTillerOrchestrations();                                      // NetTiller.DTFx
    worker.AddNetTillerActivities(configurationSectionName: "NetTiller", validateOptionsOnStart: true);
    worker.AddNetTillerActivities(
        configurationSectionName: "NetTiller:ProdCore", serviceKey: "prod-core", validateOptionsOnStart: true);
});
```

The matching configuration holds the Core options of the domain, its SSH options (host key pins, jump host) and its
activity options:

```json
{
  "NetTiller": {
    "DeviceType": "cisco_ios",
    "Username": "automation",
    "Ssh": { "HostKeyVerification": "Strict" },
    "Activities": { "ActivityTimeout": "00:05:00", "AllowRequestConnectionOverride": false }
  }
}
```

`AddNetTillerActivities` (class `NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions`, namespace
`GoldBull.NetTiller.DTFx.Activities`) has two overloads, both extending `IDurableTaskWorkerBuilder`.
`AddNetTillerOrchestrations` is a separate extension of the `NetTiller.DTFx` project
(`NetTillerDTFxDurableTaskWorkerBuilderExtensions`, namespace `GoldBull.NetTiller.DTFx`) and registers the nine
orchestrations once for each service collection: a repeat registers nothing.

| Overload | Binds options? |
|---|---|
| `AddNetTillerActivities(string? serviceKey = null)` | No. The host configures `NetTillerOptions` and `NetTillerActivityOptions` under the name of the service key (the unnamed instance without one), for example with `AddNetTiller("NetTiller", ...)` plus `AddOptions<NetTillerActivityOptions>().BindConfiguration(...)`. |
| `AddNetTillerActivities(string configurationSectionName, string? serviceKey = null, bool validateOptionsOnStart = false)` | Yes. `NetTillerOptions` from `<section>` (through the Core registration, exactly like `AddNetTiller(section, serviceKey, validate)`) and `NetTillerActivityOptions` from `<section>:Activities`, both under the name of the service key. `validateOptionsOnStart` validates both on start. A `null` or blank section name is an `ArgumentException`. |

**The positional-string trap.** A single string argument, `AddNetTillerActivities("NetTiller")`, binds to the first
overload and means `serviceKey: "NetTiller"`, **not** a configuration section. To bind a section, name the argument:
`configurationSectionName: "NetTiller"`.

Both overloads do the same four things:

- the Core registration for the key (`AddNetTiller(configure: null, serviceKey)`; `TryAdd`, so a host that already called
  `AddNetTiller` for ASP.NET endpoints shares its device session limit, credential domain and parser without duplicates);
- two start-up checks, for the parser and the drivers (below);
- the activity classes (transient: an unkeyed registration reads `IOptions<>`, a keyed one
  `IOptionsMonitor<>.Get(key)`) with their options validator and telemetry;
- the activities: each of the three interfaces registered with the worker builder through
  `AddAnnotatedActivitiesFromInterface<T>(serviceKey)`, once for each service collection and service key. A repeat for
  the same key (a blank key counts as none) registers nothing, because the engine refuses, when the worker is built, a
  name and version that is registered twice. A key that contains `/`, the separator of an activity name, is an
  `ArgumentException` before anything is registered.

**The host chooses the parser and the drivers.** The registration adds neither. `NetTiller.DTFx.Activities` references
`NetTiller.Templates.TextExtract`, so the verb `UseTextExtractTemplates` is at hand. Both requirements are checked with
`ValidateOnStart`, so a host that does not meet one of them fails to start when it runs start-up validation (the Generic
Host does), whatever `validateOptionsOnStart` says; a service provider that is built without a host runs neither check.

| Requirement | How it is judged | Message of the failure |
|---|---|---|
| An output parser or a template engine | For each credential domain; a keyed domain is satisfied by a parser of its own or by the unkeyed one. The check asks whether a parser is registered and resolves none. | `The NetTiller activities need a template engine or an output parser, and neither is registered. Call UseTextExtractTemplates (or the verb of another template engine), or choose a parser with UseOutputParser.` |
| A driver beyond the generic one | Once for the container, on the driver registry that the container serves (one that the application registered is judged as it is). A key counts by the platform it names, so an alias of the generic platform does not count, and neither does a platform without a shell. | `The NetTiller activities need a driver beyond the generic one, and only the generic drivers are registered. Register the drivers of the platforms of the host with ConfigureDrivers: the Add...Driver verbs, or AddDefaultDrivers.` |

`AddNetTiller` alone registers the `generic` platform (the keys `generic`, `generic_termserver` and
`terminal_server`) and `endpoint_only`, the type of a device without a shell. Every other platform comes from a vendor driver package, added with its verb in `ConfigureDrivers`,
or all but the [experimental](../07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers) ones with `AddDefaultDrivers()` of `NetTiller.Drivers` ([vendor packages](../07a-driver-catalogue.md#vendor-packages)), so a
device type such as `cisco_ios`, `arista_eos`, `juniper_junos`, `paloalto_panos`, `fortinet` or `huawei` reaches a
device only in a worker that added its driver. The port-state profile of a platform comes with its driver
([Port/Profile](#portprofile)). A driver brings no templates: add them in the callback of `UseTextExtractTemplates`
(`AddDefaultTemplates()`, or the verb of one vendor such as `AddMikroTikTemplates()`;
[template engines and template sources](../04b-parsing-templates.md#template-engines-and-template-sources)). Which engine answers
when several hold content for one platform is in [several engines](../04b-parsing-templates.md#several-engines-and-writing-an-engine).

The Core registration is **not returned**, so customize it with a separate `services.AddNetTiller(...)` call (for
example `ConfigureDrivers`, [section 7.3](../07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)); registrations of the
same key merge, and the driver registry is one singleton per service provider that every credential domain shares.

**Transports.** Neither overload registers a wire protocol. A worker whose domain selected no session protocol ends every
activity with `[NT:Unsupported]` ("No session protocol is selected for this credential domain. Select one with the matching
Use...Protocol verb on the NetTiller builder."). Telnet needs the Telnet package, its `UseTelnetProtocol()` and
`TelnetOptions.Allow` ([Request-override policy](activities-conventions.md#request-override-policy)). A credential domain has one session protocol,
so a worker that reaches both SSH and Telnet devices puts Telnet in a keyed domain of its own; the device type names no
protocol (`cisco_ios` is the same key in both domains). `NetTiller.DTFx.Activities` references no protocol package: it asks
the `ISecretsContributor` registrations of the credential domain for the secrets to scrub (the SSH package contributes the
secrets of the jump host, [Secrets and output hygiene](governance-and-telemetry.md#secrets-and-output-hygiene)), and the `IDeviceEndpointResolver`
that `AddNetTiller` registers for the port, so register `UseSshProtocol` under the key the activities use.

**Service keys.** A keyed registration prefixes the runtime activity name with the service key
(`prod-core/NetTiller/Command/Send`), so the key selects the credential domain an orchestration reaches
([registering activities and orchestrations](../../dtfx/authoring.md#4-registering-activities-and-orchestrations)). The orchestrations schedule their
activity proxies with `CreateClient<T>(target.ServiceKey)`, so an inventory device with `"ServiceKey": "prod-core"` is
routed to those credentials. Register the activities once for every key that a `DeviceTargetV2.ServiceKey` can name.

**Activities of your own.** A package adds its own activities and orchestrations beside these with
`AddContributedActivities<TActivities>` and `AddContributedOrchestrations` of `NetTiller.DTFx.Activities`. Its activities
are created with a `DeviceActivityContext`: the client of the domain and a `DeviceActivityRunner`, which gives a run the
deadline, failure mapping, scrubbing and telemetry of NetTiller (`DeviceActivityRunOptions` says what the run does to the
device). The helpers check names, owners and clashes, register nothing when a check refuses a call, treat a repeat as a
no-op and add no start-up check of their own. An activities interface contributes the methods of the interfaces it
extends too, under the same checks. [Section 18 of the NetTiller guide](../18-satellite-authoring.md#18-satellite-authoring-guide)
describes them, including what an error of the engine can leave registered.

### Activity catalogue

Every activity is `Version = "V2"`. The method takes one request DTO and returns one result DTO, and has no
`CancellationToken`: the worker dispatches activities with `CancellationToken.None`, so `ActivityTimeout`
([`NetTillerActivityOptions`](activities-conventions.md#nettilleractivityoptions)) is the only deadline. Names and versions are the `ACT_*_NAME`
and `ACT_*_VERSION` constants of `NetTillerDTFxConstants`, so a client can name an activity without referencing the
implementation. A change that running histories must not see ships as a new version and DTO alongside, never as an edit
of a published contract.

| Interface | Activity name | Method | Request, result |
|---|---|---|---|
| `INetTillerCommandActivities` | `NetTiller/Command/Send` | `SendCommandV2Async` | `DeviceCommandRequestV2`, `DeviceCommandResultV2` |
| | `NetTiller/Command/SendBatch` | `SendCommandsV2Async` | `DeviceCommandBatchRequestV2`, `DeviceCommandBatchResultV2` (one session, N commands) |
| | `NetTiller/Connection/Test` | `TestConnectionV2Async` | `DeviceProbeRequestV2`, `DeviceProbeResultV2` |
| | `NetTiller/Device/Detect` | `DetectDeviceTypeV2Async` | `DeviceDetectRequestV2`, `DeviceDetectResultV2` ([section 4.5](../04d-structured-chain-and-detection.md#45-device-type-detection)) |
| | `NetTiller/Port/Profile` | `GetPortProfileV2Async` | `PortProfileRequestV2`, `PortProfileResultV2` (carries a `PortProfileV2`; reaches no device) |
| `INetTillerConfigActivities` | `NetTiller/Config/Send` | `SendConfigV2Async` | `DeviceConfigRequestV2`, `DeviceConfigResultV2` |
| | `NetTiller/Config/Get` | `GetConfigV2Async` | `DeviceGetConfigRequestV2`, `DeviceConfigSnapshotV2` |
| | `NetTiller/Config/Save` | `SaveConfigV2Async` | `DeviceConfigSaveRequestV2`, `DeviceConfigSaveResultV2` |
| | `NetTiller/Config/Commit` | `CommitConfigV2Async` | `DeviceConfigCommitRequestV2`, `DeviceConfigCommitResultV2` |
| `INetTillerFileActivities` | `NetTiller/File/Upload` | `UploadFileV2Async` | `DeviceFileUploadRequestV2`, `DeviceFileTransferResultV2` |
| | `NetTiller/File/Download` | `DownloadFileV2Async` | `DeviceFileDownloadRequestV2`, `DeviceFileTransferResultV2` |

The product orchestrations ([Orchestrations](orchestrations.md#orchestrations)) schedule eight of the eleven. `Config/Commit`,
`File/Upload` and `File/Download` are for orchestrations of your own. The operation names that telemetry uses
(`command.send`, `device.detect`, ...) are listed in [Telemetry](governance-and-telemetry.md#telemetry).

**The RESTCONF pack.** The Durable Task twin of the [RESTCONF steps](../11a-registration-and-step-catalogue.md#112-step-catalogue)
is added with `AddNetTillerRestConfActivities(string? serviceKey = null)` on the Durable Task worker builder, from the
package `GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities`. The interface `IRestConfActivities`, the request and result
records (`RestConf<Verb>ActivityRequestV1`, `RestConf<Verb>ActivityResultV1`) and the `RestConfActivityConstants` names are
in `GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions`, which a client that only starts orchestrations references
alone. The verb requires `UseRestConfProtocol` on the credential domain of the same service key (checked when the options
are validated) and needs no session protocol. These activities are `Version = "V1"`, not `"V2"`, and their names are the
`ACT_*` constants of `RestConfActivityConstants`. The activity records are separate types from the step records, with the
same members, the same limits and the same JSON, and the encoding enum is `RestConfActivityEncoding`.

| Activity | Access | Changes the device | Idempotent on redelivery | Notes |
|---|---|---|---|---|
| `RestConf/Get` | Read | No | Yes | Reads a data resource, or the datastore when the path is empty. A resource that does not exist is a result (`Found = false`, status 404), not a failure. |
| `RestConf/GetCapabilities` | Read | No | Yes | Capabilities, YANG modules, datastores and the YANG library version. `Truncated` is `true` when the client cut one of the lists. |
| `RestConf/Put` | Write | Yes | Yes | Creates or replaces a data resource: the same request leaves the same state. |
| `RestConf/Patch` | Write | Yes | Yes | The plain merge of RFC 8040; the resource has to exist. |
| `RestConf/Post` | Write | Yes | **No** | Creates a child resource. A second delivery fails on a device that kept the child (`data-exists`). |
| `RestConf/Delete` | Write | Yes | Yes | The second delivery finds the resource gone. With `IgnoreMissing` that is a success, with `AlreadyMissing = true` in the result. |

- **Requests, limits, results.** As for the steps: a `Path` (already percent-encoded, no query, at most 2,048
  characters), an `Encoding`, an optional `Datastore`, and for the writes a `Body` of at most 262,144 characters, an
  optional strong `IfMatch` tag and `DryRun` (`StatusCode = 0`, `Executed = false`, `PlannedText` with the secrets
  masked). The request has no member for a credential. A request that the activity cannot use, or that the client refuses
  before it connects, is raised as `[NT:Unsupported]` with a fixed text and nothing is sent.
- **Connection.** `Connection` is normally `null`; a named port is judged by
  [the override policy](activities-conventions.md#request-override-policy), which compares it with the default port of
  the session protocol of the domain, so in a domain with no session protocol any named port is an override.
- **Output and device data.** The body of an answer is returned whole or the activity fails with
  `[NT:OutputLimitExceeded]`; the limit is `MaxOutputLength` (65,536 characters unless the host raises it), so a read of a
  larger subtree fails by design. Only the secrets of the credential domain are scrubbed: a secret that the device holds
  in the configuration it returns is not redacted, as for `NetTiller/Config/Get`. The path and body of a request are kept
  in the orchestration history: never put a secret in either.
- **Retries and the repeat rule.** The Durable Task engine can run an activity more than once, for example after a
  worker restart or when it outlives the lock of its work item. The `RestConf/Post` activity is the only one that is not
  safe to run again: an orchestration that needs a create that survives a repeat reads the resource with `RestConf/Get`
  and writes it with `RestConf/Put`. A failure of a `Post` or a `Patch` after the request was sent is reported as
  `UnknownAfterChange`, which a retry policy does not repeat, whatever status the device answered with, unless the failure
  proves that the device refused the request (a refusal with no effect on the device keeps its code, such as
  `ConfigRejected`) or already has a code of its own that is never repeated (a lost connection or a timeout after the
  send). A `Put` and a `Delete` keep the code of the failure, because a repeat of them leaves the same state. The
  activities do not retry, read before a write, or send a second request that changes the device; the one extra request
  is the read that `IgnoreMissing` makes after a refused delete.
- **Known limit: a deadline after a write.** A deadline that elapses after a write was sent is reported with the plain
  `Timeout` code and `[NT:Rollback=Unknown]`, in the activity runner and in the step runner alike. A retry policy treats
  `Timeout` as retriable, so a policy for write activities should not retry on `Timeout` alone: check the
  rollback marker, or the state of the device, first.
- **No external cancellation.** The activity layer gets no cancellation token from the worker, as for every activity of
  this page; `ActivityTimeout` is the only bound on a run.

The activities and the steps agree member for member in the tables above, and the shared failure cases of
`test/nettiller/Protocol/RestConf` run against both.

**The NETCONF pack.** The Durable Task twin of the [NETCONF steps](../11a-registration-and-step-catalogue.md#112-step-catalogue)
is added with `AddNetTillerNetConfActivities(string? serviceKey = null)` on the Durable Task worker builder, from the
package `GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities`. The interface `INetConfActivities`, the request and result
records (`NetConf<Verb>ActivityRequestV1`, `NetConf<Verb>ActivityResultV1`) and the `NetConfActivityConstants` names are in
`GoldBull.NetTiller.Protocol.NetConf.DTFx.Abstractions`. The verb requires `UseNetConfProtocol` on the credential domain of
the same service key and needs no session protocol. Every activity is `Version = "V1"`. The records have the members, limits
and JSON of the step records.

| Activity | Access | Changes the device | Idempotent on redelivery | Notes |
|---|---|---|---|---|
| `NetConf/GetCapabilities` | Read | No | Yes | Capability URIs, data models and the capability flags. |
| `NetConf/Get` | Read | No | Yes | The running configuration and the state data, with an optional subtree filter. |
| `NetConf/GetConfig` | Read | No | Yes | One datastore, with an optional subtree filter. |
| `NetConf/ApplyChange` | Write | Yes | **Conditional** | As the step: a `create` is read first and reports `AlreadyApplied` when the data is there; a `delete` of data that is gone is refused. |
| `NetConf/ApplyConfirmed` | Write | Yes | Yes, while the commit is pending or reverted | A commit that the device reverts unless it is confirmed in time. |
| `NetConf/ConfirmCommit` | Write | Yes | With `ExpectedConfigXml` | Confirms the commit that the persist id names. |
| `NetConf/CancelCommit` | Write | Yes | With `CancelledConfigXml` | Cancels the pending commit, so that the device reverts at once. A second delivery is refused unless `CancelledConfigXml` shows that the change is not in effect. |
| `NetConf/DiscardChanges` | Write | Yes | Yes | Resets the candidate datastore to the running configuration. |

- **Limits and failures.** As for the steps: the configuration is at most 262,144 characters and a filter at most 65,536;
  an answer longer than `MaxOutputLength` fails with `[NT:OutputLimitExceeded]`; a configuration that creates data needs an
  `IdempotencyKey`. The requests are kept in the orchestration history: never put a secret in one.
- **A repeated `ApplyConfirmed`.** The persist id is derived from the orchestration execution and the request, so a second
  delivery, a retry included, uses the id of the first. When the device refuses the repeat because that commit is pending, the
  client sends a follow-up commit that names the id (RFC 6241 section 8.4.1): nothing is reverted, the timer restarts and the
  result holds the same id. After a revert the activity applies the change again. Two equal requests of one execution are one
  change.
- **What the history holds.** The results and the requests that follow hold the persist id, because `ConfirmCommit` and
  `CancelCommit` need it. Anyone who can read the history can confirm, cancel or continue that one commit until it ends.
  Logs and recordings mask the id.

**What every activity does, in order.**

1. **Check and resolve.** The request is checked ([Request checks](#request-checks)) and the connection override is
   resolved against the policy of [Request-override policy](activities-conventions.md#request-override-policy). A refused request is raised as
   `[NT:Unsupported]` at this point, before the executor starts, so it is neither counted in the activity instruments
   nor logged by the activity layer (an upload whose `InlineContentBase64` does not decode is refused the same way).
2. **Run in the executor.** The body runs inside one executor: a deadline of `ActivityTimeout` (the file activities use
   the longer deadline of [`NetTillerActivityOptions`](activities-conventions.md#nettilleractivityoptions)) that is the token handed to the Core
   call, so an elapsed deadline cancels the device operation (a body that never looks at its token is abandoned once
   `SessionCloseTimeout` has passed since the deadline, with the same timeout failure, and what the abandoned body raises
   later is observed and dropped); a span `nettiller.activity.<operation>`; the activity
   instruments; and, for most failed runs, one log line ([Telemetry](governance-and-telemetry.md#telemetry) says which). Before the body opens a
   connection it compiles the request's regular expressions and, for a configuration push, applies the commit-safety
   rule. The client call that the body makes runs under the governance of the host, and a refusal by it is raised like any
   other failure ([Governance](governance-and-telemetry.md#governance)).
3. **Raise or return.** Every failure is classified, scrubbed and bounded, and raised as a
   `DurableTaskFailureException` whose reason starts with `[NT:<Code>]` ([Failure taxonomy](activities-conventions.md#failure-taxonomy)). A
   `DurableTaskFailureException` that the body raises itself passes through unchanged. The raw exception is never
   attached, because Core exceptions can carry device output. A few failures are returned in the result instead, as
   said per activity below.

**Connection target.** Every request has an optional `Connection`
(`DeviceConnectionOverrideV2(Host?, Port?, DeviceType?)` and the init-only `EnterSequence?`, the Enter key as characters or as
`CR`, `LF` or `CRLF`, [Enter sequence](../03-options.md#enter-sequence)) that overrides the target configured for the domain. An
override never carries credentials.

#### Request checks

`DeviceRequestValidation` (public, in `NetTiller.DTFx.Abstractions`, pure) has one method per request:
`ValidateCommandRequest`, `ValidateCommandBatchRequest(request, maxCommands)`, `ValidateConfigRequest(request,
maxCommands)`, `ValidateCommitRequest`, `ValidateUploadRequest(request, maxInlineBytes)`, `ValidateDownloadRequest` and
`ValidateConnection`. Each returns every problem it finds, not the first: at most 20 messages
(`NetTillerDTFxConstants.MAX_VALIDATION_MESSAGES`), in a fixed order, none quoting a value of the request. `Join` makes
them one text of at most 1,024 characters (`MAX_VALIDATION_TEXT_LENGTH`), cut with a trailing `...`. The worker raises
that text as one non-retriable `[NT:Unsupported]` failure before a connection is opened, so a request with several
faults learns all of them in one pass. A `null` request, or a `null` command list, is a programming error and throws
`ArgumentNullException`. An orchestration or caller of your own can run the same methods before it starts the activity.

| Request | Refused when |
|---|---|
| Command | The command is blank or holds a control character (an embedded line break would run more than one command; a trailing CR or LF and a tab are allowed, the rule Core applies); the read timeout is negative (zero means no limit). |
| Command batch | There is no command, more than `MaxCommandsPerRequest`, or a `null` element; a command holds a control character; the read timeout is negative. |
| Config send | The same checks for the `Commands` lines and for the `RollbackCommands` lines (that list may be empty) and the guard command; a negative read or commit timeout; `DiscardCandidateOnError` without `CommitAfter`, with `StayInConfigMode`, or without an `ErrorPattern`. The worker adds one rule of its own to the contract's checks: `ConfirmedCommitMinutes` is set (confirmed commits are not supported). |
| Config commit | A negative commit timeout; `ConfirmedCommitMinutes` is set (the worker's rule). |
| Upload | The remote path is blank; not exactly one of `LocalPath` and `InlineContentBase64` is set; the inline content is not base64, is larger than `MaxInlineTransferBytes`, or inline uploads are off (`0`). |
| Download | The remote path or the local path is blank. |
| Connection override | The host is empty, longer than 253 characters (`MAX_HOST_LENGTH`) or holds white space or a control character; the port is outside 1 to 65535; the device type is empty, longer than 64 characters (`MAX_DEVICE_TYPE_LENGTH`) or holds anything but ASCII letters, digits, `_` and `-`. |

The patterns of a request are checked inside the activity, before a session opens: an `ErrorPattern`, `ExpectPattern`
or guard pattern that is not a valid regular expression is `[NT:Unsupported]` (one Warning line from the activity, not
an Error with a stack). A pattern that compiles but takes too long on the output (one second where the activity
evaluates it, the match timeout of Core where Core does) is the same code, and only the request's own patterns are
blamed: a regular expression of the driver or of the prompt that times out is a read failure, `[NT:PatternTimeout]` (not
retried by a policy built on `IsNonRetriable`) when the library reports it as not retriable and `[NT:ReadFailed]`
otherwise. The guard check and the verification of `Config/Push` and the port reads of `Port/Down` repeat such a read
([Failure taxonomy](activities-conventions.md#failure-taxonomy)).

The requests above that carry content (command, batch, configuration, commit, upload, download) are checked first, with
the shape of their override, and the override policy runs afterwards. The probe, detect, port profile, get and save requests
carry nothing to check but the override, so they go through the policy first, which checks the shape after it
([Request-override policy](activities-conventions.md#request-override-policy)).

#### Command/Send and Command/SendBatch

- **Members.** `ReadTimeout`, `ExpectPattern` (single command only), `ErrorPattern` (a regular expression; a command
  whose output matches gets `ErrorCode = CommandRejected` in its result), `TemplateName` (single command only) and
  `Options` (`DeviceCommandOptions` flags: `SkipOutput`, `OnErrorReturnOutput`, `OnErrorRaiseException`, `ParseOutput`,
  `ReturnParsedOnly`). The batch request adds `StopOnError`.
- **Command intent.** Both requests have `Intent` (`DeviceCommandIntent`: `MayChange`, the default, or `ReadOnly`),
  persisted with the activity input; an input without it loads as `MayChange`. It decides only whether a failure after a
  command was sent can be retried. With `MayChange` a timeout, a write that failed on a lost connection or a lost prompt
  after a command is
  `[NT:TimeoutAfterChange]`, `[NT:ConnectionLostAfterChange]` or `[NT:PromptLostAfterChange]`, another failed read (a
  channel that closed during the reply included) is `[NT:ReadIncomplete]` or `[NT:PatternTimeout]`, and a policy with
  `Handle = !IsNonRetriable` repeats none of them.
  A parse that fails once the command ran is `ParseFailedAfterChange`, returned or raised, which that policy does not
  repeat either. With `ReadOnly` such a failure keeps its retriable code (a failed parse is `ParseFailed`); a reply that
  stopped at a pager or at a missing-argument question does not. Declare it only for commands that only read: nothing
  infers it from the text, and governance does not read it. With `MayChange` the activity's own time limit (a send that
  never lets go of the activity included) and a timeout that is not the library's are `[NT:TimeoutAfterChange]`, and a
  failure that nothing classifies is `[NT:UnknownAfterChange]`: neither says how much was sent, so they are not repeated
  also where they came before the first command. A failure that the library calls retriable (a connection that fails or is
  too slow) or says left the device untouched keeps its code. With the defaults the waits for a session and for the
  connection (30 seconds each) end well before the activity limit of 5 minutes. With `ReadOnly` the activity limit is
  `[NT:Timeout]` and an unclassified failure `[NT:Unknown]`, both retriable.
- **Failing commands are returned.** A command that fails its error pattern, or whose parse does not succeed, is
  **returned** in `ErrorCode` and `Error` unless `OnErrorRaiseException` is set. `SendBatch` runs the commands over
  **one session**; `StopOnError` (default `true`) stops at the first failing command, and `Completed` is `false` when
  commands were skipped. With `StopOnError = false` every command runs, and `OnErrorRaiseException` raises the first
  failure after the last command. `AllSucceeded()` and `IsSuccess()` are convenience checks.
- **Failure data.** A failure the activity finds itself (`CommandRejected`, `ParseFailed` or `ParseFailedAfterChange`,
  `TemplateNotFound`) carries
  `IsRetriable` from the retry class of its code and no `FailureKind`, because the library did not raise it. A failure
  the library raises is raised as the activity's failure, with the category in the code
  ([Failure taxonomy](activities-conventions.md#failure-taxonomy)).
- **Output.** `MaxOutputLength` bounds the text of each output and `OutputTruncated` says so; the prompt is cut at 256
  characters. `SendBatch` shares one budget, `MaxBatchOutputLength`: the output that crosses it is cut off, the
  non-empty outputs after it are replaced by an empty text, and every output that was cut or dropped is flagged
  `OutputTruncated`. Every command still runs and is judged on the full output (error pattern, parser); only the
  returned text is limited.
- **Parsing.** With `ParseOutput` (which `ReturnParsedOnly` implies) the activity parses inside itself through the
  registered `ICliOutputParser`, so raw text need not be persisted (`ReturnParsedOnly` drops it when the parse
  succeeds). A command that its error pattern rejected is not parsed. The result carries `Parsed`
  (`DeviceParsedRecordV2(Values, ListValues)`), or `TemplateNotFound` (no parser is registered, or the parser has no
  template for the platform and command) as its error code, or, when the parser reported `Failed`,
  `ParseFailedAfterChange` (`ParseFailed` for a command declared as reading, `Intent`). An `Empty`
  outcome of the parser is a success with zero records and no error code. The
  platforms are the template platforms of the driver of the device type, as a Core session resolves them
  (`DeviceDriver.GetTemplatePlatforms`, [section 4.4](../04b-parsing-templates.md#44-parsing-structured-output)), so `juniper` and
  `huawei` find their templates too; a device type that the registry does not know is passed alone, as written. The
  templates are those that the host added (the packs of the vendor packages, a template directory or a provider,
  [Registration](#registration)). The activity asks the parser for the platforms in order until one answers with records,
  so a `cisco_xe` or `cisco_ioswlc` output that only the `cisco_ios` templates parse, and a `huawei_vrpv8` output that
  only the `huawei_vrp` templates parse, are found; a template named in the request is asked alone. The output caps bound
  only the raw text and the parser reads the full output, so the records
  have limits of their own: `MaxParsedRecords` (10,000) and `MaxParsedLength` (about 1 MiB of key and value
  characters), applied to one invocation (a batch shares them). A record is kept whole or not at all; past the limit
  the records are dropped and the result carries `ParsedTruncated = true`.
- **Parse failure text.** The error text of a parse failure is the message of the parser (`ParseOutcome.Error`). For the
  TextExtract parser it is fixed wording, the template name, `TX` codes with their names and, for a problem in a template or
  a catalog, a line and column ([TextExtract diagnostics](../../textextract/06-diagnostics.md#6-diagnostics)); it never holds a line of the
  output. The activity scrubs the secrets of the credential domain from it, reduces it to one line and cuts it at 1,024
  characters. A parser of your own may quote a line of device output, so treat the `Error` of a parse failure as
  sensitive as the output itself, like `CommandResult.ParseError`
  ([section 4.4](../04b-parsing-templates.md#44-parsing-structured-output)).

#### Connection/Test and Device/Detect

- **Transport failures are returned.** A failure with the code `AuthFailed`, `HostKeyRejected`, `ConnectFailed`,
  `Timeout`, `DeviceBusy` or `PromptNotFound` is **returned** as `Connected = false` with `ErrorCode`, `Error`,
  `FailureKind` and `IsRetriable`; `Connection/Test` also returns the presented host key name and SHA-256 fingerprint
  when the probe got that far. This includes the activity timeout: it is returned with
  `FailureKind = ActivityTimeout`, which is the only way that kind reaches a result. Every other failure is raised. A
  refused Telnet connection is raised, not returned ([Request-override policy](activities-conventions.md#request-override-policy)). The result
  reports the port the call went to, as the `IDeviceEndpointResolver` of the credential domain resolves it; a port that is not
  resolved (a protocol with no default port and none configured) is `0`. The refusal of a connection guard is one of these
  failures (`DeviceBusy`, or `AuthFailed` for a lockout), and a lease store that cannot be reached is not: where a coordinator
  delivers it, it is raised as `LeaseStoreUnavailable`, because the device was never contacted (a coordinator that keeps
  its leases in a store does not deliver it to these two, which only read, [Governance](governance-and-telemetry.md#governance)).
- **The probe's own failure.** The library's probe reports the type name of the exception it hit. The activity maps the
  name to a code and a `FailureKind` (a name it does not know is `Unknown`), and `IsRetriable` is the retry class of the
  code.
- **Detection** returns `BestMatch`, `BestAccuracy` and `Candidates` (`DeviceTypeCandidateV2(DeviceType, Accuracy)`);
  every candidate is a registered device type ([section 4.5](../04d-structured-chain-and-detection.md#45-device-type-detection)). A device that
  matches nothing is a connected result with no best match.
- The prompt of a probe is cut at 256 characters and scrubbed.

#### Port/Profile

`Port/Profile` reads the port-state profile of a platform for the port-down orchestration ([The port-down
orchestration](orchestrations-port-down-and-planners.md#the-port-down-orchestration-o8)) and **opens no connection**.

- **The lookup.** The request (`PortProfileRequestV2(Connection?)`) names the device like every other request, and the
  platform is the device type that the target resolves to (the override's, else the one the domain is configured with).
  The activity looks it up with `registry.GetPortStateProfile(deviceType)` of `NetTiller.Profiles` ([the profiles
  package](../02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)) in the **driver registry of the worker**, so a platform that a host or a
  package registered, or attached a profile to, is answered like one of a vendor package. The lookup runs inside the executor
  (timeout, instruments, span and failure log as for the other activities), because it can create the driver of a host
  or a plug-in.
- **The result.** `PortProfileResultV2.Profile` is a `PortProfileV2` that holds only strings, flags and lists of strings
  and mirrors the members of `PortStateProfile` plus the two flags the reader derives from the commit model of the
  platform: the command templates with the placeholder `{interface}`, the pattern texts, the name pattern, `CommitAfter`,
  `SharedCandidate`, `RequiresExplicitAllow`, `SupportsRemediation`, `EmptyReplyIsNotFound` (whether a status read that
  printed nothing means that the device has no such interface) and `ExceptDeviceTypes`. It is `null` when the
  platform has none (the generic driver, the terminal servers, `cisco_ioswlc`, a type no driver is registered for).
  `null` is an answer and not a failure, and a device type that the profile excludes is answered with `null`.
- **Failures.** The override policy applies as for any request ([Request-override policy](activities-conventions.md#request-override-policy)), and
  a refusal is the non-retriable `[NT:Unsupported]` failure; a driver whose factory throws is classified like any other
  failure of an activity. The Telnet gate does not apply, because no socket is opened, and neither does the session
  protocol of the domain: the lookup asks the registry about the device type only. A name with a protocol suffix
  is no device type and is answered with `null`.
- **Replay and retries.** The activity is read-only and reaches no device, so the orchestration retries it like the
  detection. Its result is recorded in the history of the orchestration like any other, so a replay is served the
  profile the run started with.

#### Config/Send

`Config/Send` applies lines to a device. Its members are `Commands` (bounded by `MaxCommandsPerRequest`), `Options`
(`DeviceConfigOptions`: `SkipOutput`, `OnErrorReturnOutput`, `OnErrorRaiseException`, `SaveAfter`, `CommitAfter`,
`StayInConfigMode`, `DiscardCandidateOnError`, `NoDefaultErrorPattern`), `Guard`
(`DeviceConfigGuardV2(Command, SkipIfMatches?, RequireMatches?)`), `ErrorPattern`, `ReadTimeout`, `CommitComment`,
`CommitTimeout`, `RollbackCommands`, `ConfirmedCommitMinutes` (not supported: `[NT:Unsupported]`) and
`RequireSaveSupport` (below).

- **The commit-safety rules come first.** The rules of [section 8.1](../08-commit-model-safety.md#81-the-guard-rule) are applied
  before the guard command and before any connection: a change that would not persist is `[NT:ConfigRejected]`, and a
  request the platform cannot honour (a commit the platform has not, `DiscardCandidateOnError` where the candidate
  cannot be discarded) is `[NT:Unsupported]`.
- **Guard.** The guard is a check-then-apply in the same session, so a DTFx redelivery of an applied push is a no-op: a
  match of `SkipIfMatches` returns `Skipped = true`, and a `RequireMatches` that does not match fails with
  `[NT:VerifyFailed]`; neither sends a line.
- **A rejected line** returns `ErrorDetected = true`, with `ErrorLine`, or is raised as `[NT:ConfigRejected]` when
  `OnErrorRaiseException` is set. Without a request `ErrorPattern`, Core applies the default pattern of the platform
  where it has one ([section 7](../07a-driver-catalogue.md#7-driver-catalogue)); `NoDefaultErrorPattern` turns that off, and the
  flag applies to the in-session rollback too. A change with lines on a platform without a default pattern (`linux`, `generic`,
  `generic_termserver`, `terminal_server`; [section 4.2](../04a-client-and-sessions.md#42-command-options-and-results)) that has
  neither its own `ErrorPattern` nor `NoDefaultErrorPattern` is refused as `[NT:Unsupported]` before a line is sent;
  with `NoDefaultErrorPattern` and no pattern, no rejection is detected. `DiscardCandidateOnError` needs a pattern of the request:
  the worker does not fall back to the default for a discard.
- **`Committed` and `Saved`** report what happened. `SaveAfter` saves in the same session.
- **`RequireSaveSupport`** (`bool`, default `false`) is for a caller that saves in a later call. A send that commits
  (`CommitAfter`) is then refused as `[NT:Unsupported]`, with no line written and nothing committed, when the device type
  of the session persists by the commit and has no save command (IOS-XR, Junos, PAN-OS). The activity asks its session by
  a dry run of the send with `SaveAfter`, so a session write gate is asked about that plan as well. The check comes after
  the guard, so a send that the guard skips is not refused. It sends no save itself and has no effect without
  `CommitAfter`. Where the platform has a save command it refuses nothing for that reason, but the dry run asks a session
  write gate about the save too, so a gate that denies the planned save refuses the send before the first line. A worker
  that predates the member ignores it.

**The in-session rollback.** `RollbackCommands` run in the same session after a failure, **only when the device
accepted at least one configuration line**. The count comes from the session (`DeviceSession.ConfigLinesSent`, read
right after the failed send and before the rollback's own send resets it) and includes the rejected line, so a rejected
line is taken off again. A rejection of the **first** line accepts nothing, and a failure before the first line (a
read timeout while a slow device echoes `configure terminal`) writes nothing, so both leave the device untouched and
get **no** rollback: inverse lines such as `no ip route X` would remove configuration that was already there. A failure
that is not a rejection (a timeout, a lost prompt, a connection that closed between two lines, a failure to leave
configuration mode) may have hit a line the device applied, so every line written counts; such a failure is a **push
under way** once one line was written. The rollback runs when the push failed, when lines were accepted and when the
state of the device is known to the worker. It does not run for:

- a failure to connect or authenticate (raised before a session is open);
- a commit whose outcome is unknown (never rolled back: the orchestration reads the device back, see the commit-model
  flow in [Orchestrations](orchestrations.md#commit-model-flow-and-reconcile-outcomes));
- a write that failed on a lost connection, because there is nothing to send the inverse lines over (after a channel
  that closed while a reply was read the rollback lines are still sent, and they fail);
- a request pattern that timed out (the rollback would evaluate the same pattern);
- a rejection after which Core could not establish what the device holds (see below);
- a deadline that elapsed (the rollback's own send would be cancelled at once).

**What a rejection leaves on the device is what Core reports**, not a guess from the command text.
`DeviceConfigException.LineIndex` is the position of the rejected line and `RetainedLineCount` how many of the lines
before it the device still holds after the driver cleaned up.

| Case | `RetainedLineCount` of the result | Rollback | `PartiallyApplied` of the push |
|---|---|---|---|
| Core reports `0` after at least one accepted line (the candidate was discarded by the automatic rollback or `DiscardCandidateOnError` on Junos or PAN-OS, or FortiOS aborted the open block that held the lines) | `0` | not run | no |
| Core reports a positive count | the count | runs when `RollbackCommands` exist | yes, unless the rollback is confirmed |
| Core could not establish the count (a discard that failed midway, an abort that did not leave the block, a FortiOS send that began inside a block an earlier send left open, or one with a line that is itself `abort`, `exit` or `quit`) | not reported (`null`) | not run: one sent then could land anywhere or remove configuration that was there before | yes |
| A private-candidate platform (IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux), a rejected line or a refused commit, and no commit line among the lines written | `0` | not run: the inverse lines would only reach a new, empty candidate | no |
| The same platforms with a commit line of its own among the lines written (a rejected commit may have taken effect) | not reported | runs, never confirmed as rolled back (no commit) | yes |

The count gates the rollback; it never trims it: the request's `RollbackCommands` are sent whole whenever the rollback
runs, so the list must be safe to run when only a prefix of the change is on the device (idempotent `unset`, `delete`
or `no` forms). A count that no device could hold (negative, or above `LineIndex`) is read as `null`, and a
`LineIndex` outside the lines of the send as absent, so a faulty client cannot pass for a discard. On a private
candidate the worker decides by the platform (`DeviceDriver.DiscardsUncommittedOnExit`) because Core's count there is
the one at the moment of the rejection; the zero is inferred from what the platform does with an uncommitted candidate,
not confirmed against the device the way a Junos discard is. `DiscardCandidateOnError` is refused with
`[NT:Unsupported]` before a session opens without `CommitAfter`, with `StayInConfigMode`, without an `ErrorPattern`, or
on a device type that cannot discard its candidate; a candidate that already holds uncommitted changes refuses the send
after the connect and before the first line (`[NT:Unsupported]`, nothing discarded, no rollback; the message never
quotes what is pending).

On a domain with `NetTillerOptions.RedactCommandOutput` the command that Core names in a rejection is redacted. Where
Core gives no line position and a commit or a save was requested after every line was written, the activity tells a
rejected last line from a refused commit or save by that command: a name that holds the mask counts as the last line only
when it is exactly the built-in redaction of that line and of no other line sent. Otherwise the activity cannot tell which
step was refused, so no rollback runs and the device may hold part of the change (a private candidate that was not
committed holds nothing either way). Core refuses a configuration line that holds `<redacted>` before anything is sent.

**Junos and PAN-OS.** The automatic rollback stays on when the request has `RollbackCommands`. A push that fails before
any commit of it is known to have succeeded never sends or commits the inverse lines. Core discards the candidate only
after a rejected line, a line the write gate refuses or a refused commit, and only when the automatic rollback applies
(on for the driver, no `StayInConfigMode`, no commit line, a clean candidate). After a confirmed discard for a rejected
line or a refused commit the rollback is `NotNeeded`. Otherwise the lines may stay pending and the outcome is `Unknown`
with `RollbackAttempted = false`: read the candidate and discard it. This covers a read timeout, a lost prompt, a closed
connection, a cancellation, a condition not met, a discard not confirmed, and a write-gate refusal (of which the
activity learns no discard). The lines are sent **and committed** only after a commit that succeeded; a refused or
unconfirmed commit of them is `Unknown`. When the device accepted a `commit` line in the middle of the pushed lines and
the push then fails, nothing is rolled back, because the inverse lines are written for the whole change. The lines
before that commit stay live and the outcome is `Unknown` with `RollbackAttempted = false`. Read the running and the candidate
configuration. A `commit` line as the last pushed line keeps the rules above. With `DiscardCandidateOnError` the discard stays and
no rollback line is sent. A request without `RollbackCommands` on an unclean candidate keeps the generic partial text.
A commit whose outcome is unknown bypasses the in-session rollback. This is verified by scripted tests only. The conditions, the ways to turn it off and the risks are in
[section 8.5](../08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os).

On every other commit-model platform the rollback lines are sent without a commit, on purpose (after a rejected line
nothing was committed, and committing inverse lines against a configuration that never had the change could remove
configuration that was there before), so they only clean the candidate. The result then says `RolledBack = false`, with
a `RollbackError` that names the candidate, and the outcome is `Unknown`.

**How a caller learns the outcome.** A returned result has:

| Member | Meaning |
|---|---|
| `Rollback` | The three-state outcome `NetTillerRollbackOutcome`: `NotNeeded` (nothing accepted, the candidate is known discarded, or the push did not fail), `RolledBack` (the inverse lines are in effect) or `Unknown` (the device may not be in its pre-change state). |
| `RollbackAttempted`, `RolledBack`, `RollbackError` | Whether inverse lines were sent, whether they took effect, and why not. |
| `LinesSent` | The lines the session wrote, the rejected line included. A commit or save refused after the only line of the change reports `0` (unknown), because `1` would read as a rejected first line. |
| `RetainedLineCount` | How many of the leading lines the device still holds after a rejected line, when the worker knows. `null` means not known, never `0`. |
| `FailureKind`, `IsRetriable` | `ConfigRejected` and `false` for a rejected line; `null` on success. |

A failure that is **raised** after lines were sent carries the same facts in its reason, right after the code
([Failure taxonomy](activities-conventions.md#failure-taxonomy)): `[NT:Rollback=RolledBack]`, `[NT:Rollback=Unknown]` or `[NT:Rollback=Failed]`,
and `[NT:Partial=Yes]` when the device may hold part of the change. A failure that is not a push under way (a refused
option, a failure to enter configuration mode, a failure to connect) carries no token and reads as `NotNeeded`, except a
commit whose outcome is unknown and a failure nothing classifies once the session was open, which read as `Unknown`.
Every failure raised after lines were sent goes through the same failure log as any other (one line: a Warning, or an
Error for `Unknown`).

**The code of an activity timeout depends on whether a commit can have been sent.** The commit is written after the last
line, so a deadline in the guard's check, before the session is open, or with a line still to be written is a plain
`[NT:Timeout]`, even for a push that commits: nothing was committed, so the orchestration ends the push as `Failed`
(flagged `PartiallyApplied` when a line had been accepted, because the lines may still be live or staged in the
candidate) instead of reading the device back for a commit that was never sent. A deadline once every line was written
may have cut the last reply or the commit itself, and is `[NT:CommitOutcomeUnknown]` (with `[NT:Rollback=Unknown]` and,
when lines were accepted, `[NT:Partial=Yes]`), which the orchestration reconciles by reading the device back. A
commit-only call that times out is `CommitOutcomeUnknown` too. No rollback runs past the deadline: a rollback that the
deadline cut off leaves the original failure, with the rollback marked as not finished (`[NT:Rollback=Failed]`), and a
rejected line that would have been returned is raised as `[NT:ConfigRejected]`, so that the interrupted session reaches
the Core client as a failure and is closed at once instead of logging out gracefully on a device that is probably hung.

#### Config/Get, Config/Save and Config/Commit

- **Config/Get** reads through the client, then scrubs the configured secrets and caps the text (`MaxConfigLength`).
  `DeviceConfigSnapshotV2` has `Text`, `Sha256` (the 64-character upper-case hexadecimal hash that the client computed
  over the normalized, **unredacted** text), `Source` (`DeviceConfigSource.Running` or `Startup`), `Redacted`,
  `Truncated`, `Length` (before the cap), `Duration` and `KeyedHash`. The hash always covers the full configuration. It
  is the plain hash unless the request sets `KeyedHash`: then the activity asks the client for the keyed hash of
  [section 4.3](../04a-client-and-sessions.md#43-configuration-snapshots) with the `ConfigHashKey` option of the worker and
  `KeyedHash` of the snapshot is `true`. A worker without a usable key refuses such a request with `[NT:Unsupported]`
  before a connection is opened. A blank reply, or one that reads as a rejection, is `[NT:ConfigRejected]`, never a snapshot, so a backup
  never records an error message as the configuration; the same holds for a configuration whose redaction does not
  settle. A source that the platform has no command for is `[NT:Unsupported]` before a connection is opened.
- **Config/Save** saves the running configuration (a save-only call: no lines, no configuration mode). A platform with no
  save command (`generic`, `linux`, `fortinet`, `mikrotik_routeros`, `cisco_xr`, `juniper_junos`, `paloalto_panos`) is
  refused as `[NT:Unsupported]` before a connection is opened. `Saved` reports whether the device confirmed it.
- **Config/Commit** commits the candidate (a commit-only call, in configuration mode; its members are `Comment`,
  `CommitTimeout` and `ConfirmedCommitMinutes`, which is not supported). It is `[NT:Unsupported]` on platforms whose
  candidate belongs to the session (IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux), where a new session has nothing to
  commit, and on a platform with no commit model at all (the pre-flight of Core refuses it before any connection, so a
  `linux` host sees no login). A commit the device does not confirm is `[NT:CommitOutcomeUnknown]`.

#### File/Upload and File/Download

Upload takes exactly one of `LocalPath` and `InlineContentBase64` (capped by `MaxInlineTransferBytes`; `0` disables
inline uploads); download takes a `LocalPath`. Both take `RemotePath`, `FileSystem`, `Overwrite` and `VerifyHash`
(default `true`). The transfer is an SCP transfer of the Core client. Local paths are confined by `FileTransferRoot`
([section 6](../06-file-transfer.md#6-file-transfer)); content never comes back in a result. The result
(`DeviceFileTransferResultV2`) reports `RemotePath`, `LocalPath`, `ByteCount`, `Sha256` (upper-case, the digest of the
transferred content, or `null`), `Verified`, `Skipped` (the destination already held the same content, so nothing moved)
and `Duration`. An `IOException` or `UnauthorizedAccessException` of the local side is `TransferFailed`. The file
activities run under the longer deadline of [`NetTillerActivityOptions`](activities-conventions.md#nettilleractivityoptions).

### DTO conventions

Moved to [NetTiller on DTFx: activity conventions, failures and options](activities-conventions.md#dto-conventions).

### Failure taxonomy

Moved to [NetTiller on DTFx: activity conventions, failures and options](activities-conventions.md#failure-taxonomy).

### `NetTillerActivityOptions`

Moved to [NetTiller on DTFx: activity conventions, failures and options](activities-conventions.md#nettilleractivityoptions).

### Request-override policy

Moved to [NetTiller on DTFx: activity conventions, failures and options](activities-conventions.md#request-override-policy).
