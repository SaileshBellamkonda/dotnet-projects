# NetTiller — Workflow steps

## 11. Workflow steps

`NetTiller.Workflow.Steps` exposes the client as workflow steps; `NetTiller.Workflow.Abstractions` defines their
contracts (namespace `GoldBull.NetTiller.Workflow`): the step interfaces, the request and result DTOs, the error codes,
the failure helpers and the request validation that the steps and the workflows share. The contract version is `V2`:
every DTO, step method and step name carries it. The steps are thin wrappers over `INetTillerClient`: they validate the
request before any device is touched, map DTOs, enforce the request policy, scrub the secrets of the credential domain,
cap output, and map failures to `[NT:Code]` reasons and to failure data in the results. Connection building,
credential resolution, prompts and modes live in Core ([section 4](04a-client-and-sessions.md#4-sessions-the-client-api-and-parsing)). The
workflows of [section 12](12a-catalogue-replay-and-push-flow.md#12-workflows) call the steps through `INetTillerCommandSteps` and `INetTillerConfigSteps`
only; the file steps are for workflows of your own. The Durable Task layer over the same client has activities of its
own and is documented in [the DTFx guide](../dtfx/index.md). A package of your own adds steps and workflows beside
these with the helpers of [section 18](18-satellite-authoring.md#18-satellite-authoring-guide).

### 11.1 Registration

```csharp
services.AddWorkflowWorker(worker =>
{
    worker.AddNetTillerWorkflows();                       // NetTiller.Workflow (a repeat registers nothing)
    worker.AddNetTillerSteps();                           // the default (unkeyed) credential domain
    worker.AddNetTillerSteps("prod-core");                // a keyed domain: this string is the SERVICE KEY
});
```

`AddNetTillerSteps` (class `NetTillerWorkflowStepsWorkerBuilderExtensions`) has two overloads, both extending
`IWorkflowWorkerBuilder`:

| Overload | Binds options? |
|---|---|
| `AddNetTillerSteps(string? serviceKey = null)` | No. The host configures `NetTillerOptions` and `NetTillerStepOptions` under the name of the service key (unnamed without one), for example with `AddNetTiller("NetTiller")` plus `AddOptions<NetTillerStepOptions>().BindConfiguration("NetTiller:Steps")`; a keyed domain names the options instance, `AddOptions<NetTillerStepOptions>(key)`. |
| `AddNetTillerSteps(string configurationSectionName, string? serviceKey = null, bool validateOptionsOnStart = false)` | Yes. `NetTillerOptions` from `<section>` (through the Core registration, exactly like `AddNetTiller(section, serviceKey, validate)`) and `NetTillerStepOptions` from `<section>:Steps`, both under the name of the service key. `validateOptionsOnStart` validates both on start (`ValidateOnStart`). A host that runs it (the Generic Host does) then fails to start with an `OptionsValidationException` that lists every problem of the invalid options type, or with an `AggregateException` that holds one such exception for each when both are invalid. Without it the first resolve of a step fails. |

**The positional-string trap.** A single string argument, `AddNetTillerSteps("NetTiller")`, binds to the first
overload and means `serviceKey: "NetTiller"`, **not** a configuration section. To bind a section, name the argument:

```csharp
// default domain
worker.AddNetTillerSteps(configurationSectionName: "NetTiller", validateOptionsOnStart: true);

// keyed domain
worker.AddNetTillerSteps(configurationSectionName: "NetTiller:Lab", serviceKey: "lab", validateOptionsOnStart: true);
```

Both overloads do the same four things:

- The Core registration for the key (`AddNetTiller(configure: null, serviceKey)`; `TryAdd`, so a host that already
  called `AddNetTiller` for ASP.NET endpoints shares its gate, credential domain and parser without duplicates). A key
  that contains `/`, the separator of a step name, is an `ArgumentException` before anything is registered.
- Two start-up checks, for the parser and the drivers (below).
- The step services: the options validator, the telemetry recorder and the three step classes (transient; unkeyed read
  `IOptions<>`, keyed read `IOptionsMonitor<>.Get(key)`).
- The steps: each interface is registered with the worker builder through
  `AddAnnotatedStepsFromInterface<T>(serviceKey)`, once for each worker builder and service key. A repeat of the call
  for the same key on the same builder registers no step a second time (the engine refuses a name and version that is
  registered twice); another key, or another worker builder, registers its own. A blank service key is the default
  registration. After a call that threw part way through, a retry is not promised.

**The host chooses the parser and the drivers.** The registration adds neither. Each is checked with `ValidateOnStart`,
so a host that runs start-up validation (the Generic Host does) fails to start, whatever `validateOptionsOnStart` says;
a service provider that is built without a host runs neither check.

| Requirement | How it is judged | Message of the failure |
|---|---|---|
| An output parser or a template engine | For each credential domain; a keyed domain is satisfied by a parser of its own or by the unkeyed one. The check asks whether a parser is registered and resolves none. | `The NetTiller workflow steps need a template engine or an output parser, and neither is registered. Call UseTextExtractTemplates (or the verb of another template engine), or choose a parser with UseOutputParser.` |
| A driver beyond the generic one | Once for the container, however many credential domains, on the driver registry that the container serves (one that the application registered is judged as it is). A key counts by the platform it names, so an alias of the generic platform does not count, and neither does a platform without a shell. | `The NetTiller workflow steps need a driver beyond the generic one, and only the generic drivers are registered. Register the drivers of the platforms of the host with ConfigureDrivers: the Add...Driver verbs, or AddDefaultDrivers.` |

`AddNetTiller` alone registers only the `generic` driver, and a template engine holds only the content that the host adds
to it. Add the drivers with `ConfigureDrivers` ([section 14](14-adding-a-platform.md#14-adding-a-driver)) and the templates in the callback of
`UseTextExtractTemplates` ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). A driver brings no templates with it: a host
that parses MikroTik output, for example, adds `AddDefaultTemplates()` or `AddMikroTikTemplates()`.

The Core registration is **not returned**, so customize it with a separate `services.AddNetTiller(...)` call (for
example `ConfigureDrivers`, [section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)); registrations of the same key
merge. The same separate call adds the parser and the wire protocol of each credential domain, which the steps
registration does not: `UseSshProtocol` for the SSH domains, and `UseTelnetProtocol` in a keyed domain of its own for
the devices reached over Telnet (a domain has one session protocol; Telnet stays off until `TelnetOptions.Allow` is set,
[section 9](09-security-model.md#9-security-model)). Without a session protocol a device cannot be reached
([section 1.1](01-standalone-use.md#11-registration)).

```csharp
// One AddNetTiller call per domain adds its transport and options (registrations of the same key merge).
// The drivers and the templates belong to the whole container; AddDefaultDrivers and AddDefaultTemplates are the
// verbs of the NetTiller.Drivers package.
services.AddNetTiller(configure: null)
    .ConfigureDrivers(static drivers => drivers.AddDefaultDrivers())
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)
    .UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());
services.AddNetTiller(configure: null, serviceKey: "lab").UseSshProtocol("NetTiller:Lab:Ssh", validateOptionsOnStart: true);
```

The steps reference no protocol package and read no `SshOptions`. They use two things that the protocol verb registers for
the credential domain: the `ISecretsContributor` registrations, to scrub the secrets a protocol holds (the jump host secrets of
SSH) from returned text ([section 11.8](11b-conventions-failures-and-options.md#118-secret-and-output-hygiene)), and the `IDeviceEndpointResolver` that `AddNetTiller`
registers, to compare a request with the configured target and to report the port ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)).
Register the protocol under the same service key as the steps, or its secrets are not scrubbed.
`samples/Web/NetTillerWorker` wires two domains this way; like the other
NetTiller web samples it configures `AddDefaultTemplates()`, without which it would have no templates for a MikroTik
device or any other platform.

A keyed registration **prefixes the runtime step name** with the service key (`prod-core/NetTiller/Command/Send`), so
the key selects the credential domain a workflow reaches. Workflows schedule their proxies with
`context.CreateClient<T>(target.ServiceKey)` (`context.CreateRetryableClient<T>(policy, target.ServiceKey)` for the
read-only ones), so an inventory device with `"ServiceKey": "prod-core"` is routed to those credentials. Register the
steps once per key that a `DeviceTargetV2.ServiceKey` can name.

**Two cancellation sources, not one.** The workflow engine injects a real `CancellationToken` into every step method,
but it is the engine's own signal for "this worker is losing its lease or shutting down": cooperative, never a
per-attempt deadline. `NetTillerStepExecutor` links that token with its own `NetTillerStepOptions.StepTimeout` deadline
and, when the call then ends as cancelled or is abandoned, looks at the engine's token first: if that has fired (also
after the step's own limit passed, while the call was still closing), the failure is rethrown as a fresh
`OperationCanceledException` carrying it, not as an `[NT:]` classification at all, so the dispatcher redelivers the work
item rather than recording a false step failure. Only a `StepTimeout` that elapses while the engine token is still
healthy is classified: as `[NT:Timeout]` or `[NT:CommitOutcomeUnknown]`, and as `[NT:TimeoutAfterChange]` for a command
step whose commands are not declared as reading. See [section 11.5](11b-conventions-failures-and-options.md#115-nettillerstepoptions) for what this means for
`GracefulStopTimeout` and `AttemptTimeout`.

### 11.2 Step catalogue

All steps are `Version = "V2"`; the method takes one request DTO and returns one result DTO, plus the engine-injected
`CancellationToken cancellationToken = default` (see 11.1). The names and versions are the `STEP_*` constants of
`NetTillerWorkflowConstants` (for example `STEP_COMMAND_SEND_NAME` and `STEP_COMMAND_SEND_VERSION`); the constants never
carry a service key. A behaviour change ships as a new version alongside the released one, never by editing a released
contract, because in-flight histories reference it.

| Interface | Step name | Method | Request, result |
|---|---|---|---|
| `INetTillerCommandSteps` | `NetTiller/Command/Send` | `SendCommandV2Async` | `DeviceCommandRequestV2`, `DeviceCommandResultV2` |
| | `NetTiller/Command/SendBatch` | `SendCommandsV2Async` | `DeviceCommandBatchRequestV2`, `DeviceCommandBatchResultV2` (one session, N commands) |
| | `NetTiller/Connection/Test` | `TestConnectionV2Async` | `DeviceProbeRequestV2`, `DeviceProbeResultV2` |
| | `NetTiller/Device/Detect` | `DetectDeviceTypeV2Async` | `DeviceDetectRequestV2`, `DeviceDetectResultV2` (see [section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection) for what detection covers) |
| | `NetTiller/Port/Profile` | `GetPortProfileV2Async` | `PortProfileRequestV2`, `PortProfileResultV2` (carries a `PortProfileV2`; reaches no device) |
| `INetTillerConfigSteps` | `NetTiller/Config/Send` | `SendConfigV2Async` | `DeviceConfigRequestV2`, `DeviceConfigResultV2` |
| | `NetTiller/Config/Get` | `GetConfigV2Async` | `DeviceGetConfigRequestV2`, `DeviceConfigSnapshotV2` |
| | `NetTiller/Config/Save` | `SaveConfigV2Async` | `DeviceConfigSaveRequestV2`, `DeviceConfigSaveResultV2` |
| | `NetTiller/Config/Commit` | `CommitConfigV2Async` | `DeviceConfigCommitRequestV2`, `DeviceConfigCommitResultV2` |
| `INetTillerFileSteps` | `NetTiller/File/Upload` | `UploadFileV2Async` | `DeviceFileUploadRequestV2`, `DeviceFileTransferResultV2` |
| | `NetTiller/File/Download` | `DownloadFileV2Async` | `DeviceFileDownloadRequestV2`, `DeviceFileTransferResultV2` |

Behaviour worth knowing:

- **Request checks.** Every step checks its request before it resolves the target or opens a session, and reports all
  problems at once as one `[NT:Unsupported]` failure that is non-retriable, so a refused request opens no connection
  and is never retried ([section 11.7](11b-conventions-failures-and-options.md#117-request-validation)).
- **Governance.** `Command/SendBatch` and `Config/Send` (and the Durable Task activities of the same names) run all they
  send inside `INetTillerClient.ExecuteAsync`: the command policy is not asked for their commands, and an approval hook and an
  audit sink see the kind `Execute` with a `CommandCount` of 0. The other steps use the typed members of the client and are
  governed by them (`Command/Send` as `SendCommand`, `Config/Save` and `Config/Commit` as `SendConfig`, the file steps as
  `TransferFile`). The workflows of [section 12](12a-catalogue-replay-and-push-flow.md#12-workflows) inherit this for their batches, applies and rollbacks.
  A session write gate does judge what these steps type ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)).
  See [section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies), **The product's own steps and activities**.
- **Connection target.** Every request has an optional `Connection`
  (`DeviceConnectionOverrideV2(Host?, Port?, DeviceType?)` and the init-only `EnterSequence?`) that overrides the domain's configured target (policy:
  [section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)); there are no credential members. An override never carries
  credentials.
- **Failures.** A failing step raises a `StepFailureException` with an `[NT:Code]` reason
  ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)). Four kinds of failure are returned in the result instead, where `ErrorCode`,
  `FailureKind` and `IsRetriable` describe them: the transport-level failures of Connection/Test and Device/Detect, a
  command rejected by the request's error pattern, a parse that did not succeed, and a rejected configuration line
  (unless the request asks for it to be raised).
- **Command/Send and SendBatch.** `ReadTimeout`, `ExpectPattern` (single only), `ErrorPattern` (a request regular
  expression, evaluated with `RegexOptions.Multiline` and a one-second match timeout; a command whose output matches
  gets `ErrorCode = CommandRejected` in its result, with a fixed message, and is not parsed), `TemplateName` (single
  only), and `Options` (`DeviceCommandOptions`, flags: `SkipOutput`, `OnErrorReturnOutput`, `OnErrorRaiseException`,
  `ParseOutput`, `ReturnParsedOnly`). A failing command is **returned** in `ErrorCode`/`Error` unless
  `OnErrorRaiseException` is set; in a batch the raise waits until every command that was going to run has run, and it
  names the first failure. A command that cannot run at all (authentication, a lost connection, a timeout) fails the
  whole step with its `[NT:Code]`, whatever `StopOnError` says. `SendBatch` runs the commands over **one session**;
  `StopOnError` (default `true`) stops at the first failing command, and `Completed` is `false` when commands were
  skipped. `AllSucceeded()` and `IsSuccess()` are convenience checks. The prompt that a result returns is capped at 256
  characters.
- **Command intent.** `DeviceCommandRequestV2` and `DeviceCommandBatchRequestV2` have `Intent`
  (`DeviceCommandIntent`: `MayChange`, the default, or `ReadOnly`), persisted with the step input; an input without it
  loads as `MayChange`. It decides only whether a failure after a command was sent can be retried. With `MayChange` a
  timeout, a write that failed on a lost connection or a lost prompt after a command is `[NT:TimeoutAfterChange]`,
  `[NT:ConnectionLostAfterChange]` or `[NT:PromptLostAfterChange]`, another failed read (a channel that closed during
  the reply included) is `[NT:ReadIncomplete]` or `[NT:PatternTimeout]`, and a parse that fails once the command ran is
  `ParseFailedAfterChange`, returned or raised; a policy built on `IsNonRetriable` repeats none of them. With `ReadOnly`
  such a failure keeps its retriable code (a failed parse is `ParseFailed`); a reply that stopped at a pager or at a
  missing-argument question does not. With `MayChange` the step's own `StepTimeout` (a send that never lets go of the
  step included) and a timeout that is not the library's are `[NT:TimeoutAfterChange]`, and a failure that nothing
  classifies is `[NT:UnknownAfterChange]`: neither says how much was sent, and nothing records it, so they are not
  repeated also where they came before the first command. A failure that the library calls retriable (a connection that
  fails or is too slow) or that it says left the device untouched keeps its code. With the defaults the waits for a
  session and for the connection (30 seconds each) end well before the step limit of 5 minutes. With `ReadOnly` the step
  limit is `[NT:Timeout]` and an unclassified failure `[NT:Unknown]`, both retriable. Declare it only for commands that
  only read: nothing infers it from the text, and governance does not read it.
- **Request patterns.** `ErrorPattern` and `ExpectPattern` that are not valid regular expressions are
  `[NT:Unsupported]` before a session opens (non-retriable, so no connection and no retry). A request pattern that
  compiles but takes too long on the output is the same code; only the request's own patterns are blamed (a regular
  expression of the driver or of the prompt that times out is a read failure: `[NT:PatternTimeout]`, not retried by a
  policy built on `IsNonRetriable`, when the library reports it as not retriable, and `[NT:ReadFailed]` otherwise,
  [section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).
- **Parsing.** With `ParseOutput` (`ReturnParsedOnly` implies it) the step parses inside itself through the registered
  `ICliOutputParser`, so raw text need not be persisted (`ReturnParsedOnly` drops it when the parse succeeded; when it
  failed the raw output follows the `SkipOutput` and `OnErrorReturnOutput` rules). The result carries `Parsed`
  (`DeviceParsedRecordV2(Values, ListValues)`), or `TemplateNotFound` (no parser or no template) as the result's error
  code, or, for a template that did not fit, `ParseFailedAfterChange` (`ParseFailed` for a command declared as reading,
  `Intent`). An `Empty` outcome of the parser ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)) is a success: the step
  succeeds with zero records and no error code. The platforms are the ones a Core session passes, `DeviceDriver.GetTemplatePlatforms(deviceType)` of
  the driver the device type resolves to in the client's registry, so `juniper` and `huawei` find their templates too
  (a device type the registry does not know is passed alone, as written). The templates are the ones that the host added
  (the packs of the vendor packages, a template directory or a provider,
  [section 4.4](04b-parsing-templates.md#44-parsing-structured-output)), and the parser is asked for the platforms in order until one answers
  with records (`cisco_xe` and `cisco_ioswlc` also ask `cisco_ios`, `huawei_vrpv8` also asks `huawei_vrp`), so a custom
  parser can see more than one call per command; a template named in the request is asked alone. **Bounds.** The output
  caps bound only the raw text, and the parser reads the full output, so the records have limits of their own:
  `MaxParsedRecords` (10,000) and `MaxParsedLength` (about 1 MiB of key and value characters), applied to one invocation
  (a batch shares them). A record is kept whole or not at all; past the limit the records are dropped and the result
  carries `ParsedTruncated = true`. **A parse failure carries the parser's own text.** `Error` holds
  `ParseOutcome.Error`: for the TextExtract parser fixed wording, the name of the template and the `TX` codes with their
  names (with line and column for a problem in a template or a catalog), never a line of the device output: the excerpt
  that the abort diagnostic of the engine holds is not used (see
  [`textextract/06-diagnostics.md` section 6](../textextract/06-diagnostics.md#6-diagnostics)); a custom `ICliOutputParser` may quote more. The step
  scrubs the secrets of the credential domain from the text, replaces control characters and bounds it to 1,024
  characters ([section 11.8](11b-conventions-failures-and-options.md#118-secret-and-output-hygiene)), but a custom parser may still quote the output: treat the
  `Error` of a parse failure of a custom parser as sensitive as the output itself.
- **Connection/Test.** Transport-level failures (authentication, host key, connection, timeout, busy, prompt) are
  **returned** as `Connected = false` with `ErrorCode`/`Error`, `FailureKind` and `IsRetriable`; other failures throw.
  The host-key name and fingerprint that the device presented are in the result when Core reports the probe as a
  result (a connected probe, and a rejected host key); a failure that the client throws carries none. A step timeout is
  a transport failure too: it is returned as `Timeout` with `FailureKind = StepTimeout`. A returned `Connected = false` counts as a
  failed run in the instruments of the step ([section 11.9](11b-conventions-failures-and-options.md#119-telemetry-of-the-steps)).
- **Device/Detect.** Connects with a generic session and probes the device with read-only commands
  ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection)). The result lists the ranked `Candidates`
  (`DeviceTypeCandidateV2(DeviceType, Accuracy)`), `BestMatch` and `BestAccuracy` (1 to 99; `BestMatch` is `null` and
  `BestAccuracy` is `0` when nothing matched). Every candidate is a registered device type, so it can be used as the
  device type of a target. The signatures come with the drivers, so a platform whose driver the worker did not register
  is never a candidate (the two `frr` signatures, for example, belong to the Frr driver package). The device type of the
  request (else of the domain) is only a hint for which probes go first. No command output travels in the result.
  Transport failures are returned as for Connection/Test.
- **Port/Profile.** Reads the port-state profile of a platform for the `Port/Down` workflow
  ([section 12.7](12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)) and **opens no connection**: the request
  (`PortProfileRequestV2(Connection?)`) names the device like every other request, and the platform is the device type
  that the target resolves to (the override's, else the domain's configured one), looked up with
  `registry.GetPortStateProfile(deviceType)` of `NetTiller.Profiles` ([the profiles package](02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)) in the
  **registry of the worker**, so a platform that a host or a package registered, or attached a profile to, is answered.
  The result (`PortProfileResultV2`) carries `Profile`, a `PortProfileV2` with only strings, flags and lists of strings
  that mirrors the members of `PortStateProfile` plus the two flags the reader derives (command templates with the
  placeholder `{interface}`, pattern texts, the name pattern, `CommitAfter`, `SharedCandidate`, `RequiresExplicitAllow`,
  `SupportsRemediation`, `EmptyReplyIsNotFound`, `ExceptDeviceTypes`), or `null` when the platform has none (the generic driver, the terminal
  servers, `cisco_ioswlc`, a type no driver is registered for). `null` is an answer and not a failure, and a device type
  that the profile excludes is answered with `null`. The override policy applies as for any request and a refusal is the
  non-retriable `[NT:Unsupported]` failure; a driver whose factory throws is classified like any other failure. The
  Telnet gate does not apply, because no socket is opened, and neither does the session protocol of the domain: the
  lookup asks the registry about the device type only. A name with a protocol suffix is no device
  type and is answered with `null`. The lookup runs inside the executor (timeout, telemetry and failure logging as for the other steps).
- **Config/Send.** `Commands` (at least one, bounded by `MaxCommandsPerRequest`), `Options` (`DeviceConfigOptions`:
  `SkipOutput`, `OnErrorReturnOutput`, `OnErrorRaiseException`, `SaveAfter`, `CommitAfter`, `StayInConfigMode`,
  `DiscardCandidateOnError`, `NoDefaultErrorPattern`), `Guard`
  (`DeviceConfigGuardV2(Command, SkipIfMatches?, RequireMatches?)`: check-then-apply, in the same session, so a retry
  of an applied push is a no-op: a match of `SkipIfMatches` returns `Skipped = true`, and a `RequireMatches` that does
  not match fails with `[NT:VerifyFailed]`; both patterns are case-sensitive, `Multiline`, with a one-second match
  timeout), `ErrorPattern`, `ReadTimeout`, `CommitComment`, `CommitTimeout`, `RollbackCommands` (run in the same
  session after a failure, below), `ConfirmedCommitMinutes` (**not supported**: `[NT:Unsupported]`) and
  `RequireSaveSupport` (below). A rejected
  line returns `ErrorDetected = true` (or throws `[NT:ConfigRejected]` with `OnErrorRaiseException`). The commit-safety
  guard applies first ([section 8.1](08-commit-model-safety.md#81-the-guard-rule)). `Committed` and `Saved` report what happened. A redelivered
  step that already applied and committed its change is skipped only by a guard whose `SkipIfMatches` matches the
  state after the change; a guard with only `RequireMatches`, or a push without a guard, sends the lines again.
- **`RequireSaveSupport`** (`bool`, default `false`) is for a caller that saves in a later call. A send that commits
  (`CommitAfter`) is then refused as `[NT:Unsupported]`, with no line written and nothing committed, when the device type
  of the session persists by the commit and has no save command (IOS-XR, Junos, PAN-OS). The step asks its session by a
  dry run of the send with `SaveAfter`, so a session write gate is asked about that plan as well. The check comes after
  the guard, so a send that the guard skips is not refused. It sends no save itself and has no effect without
  `CommitAfter`. Where the platform has a save command it refuses nothing for that reason, but the dry run asks a session
  write gate about the save too, so a gate that denies the planned save refuses the send before the first line. A worker
  that predates the member ignores it.
- **Rejection detection.** A rejected line is detected by default: without a request `ErrorPattern`, Core applies the
  device type driver's own default pattern (most vendor drivers have one; four platform families whose replies
  cannot be bound reliably have none: `linux`, `generic`, `generic_termserver`, `terminal_server`). A send with lines to
  one of those four that has neither a request `ErrorPattern` nor `NoDefaultErrorPattern` is refused as `[NT:Unsupported]`
  before anything is written ([section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)
  shows the pattern and the opt-out). Set `NoDefaultErrorPattern` on `Options` to detect rejections only through a
  request `ErrorPattern`, or on those four platforms to accept that none is detected. The flag applies to
  the in-session rollback too. `ConfigChangeV2` (the fleet push, [section 12](12a-catalogue-replay-and-push-flow.md#12-workflows)) has its own
  `NoDefaultErrorPattern` property with the same effect on both the apply and the rollback.
- **Redacted command output.** On a domain with `NetTillerOptions.RedactCommandOutput`
  ([section 9](09-security-model.md#9-security-model)) the steps receive redacted device text, and what is decided from returned text is
  decided on that text: the request `ErrorPattern` of Command/Send and SendBatch, the parser, the guard patterns of
  Config/Send, and the verification and port-state patterns of the workflows. The `ErrorPattern` of Config/Send is
  judged by Core on the text as the device printed it. Where Core gives no line position and a commit or a save was
  requested after every line was written, the step tells a rejected last line from a refused commit or save by the
  command that the failure names. A name that holds the mask counts as the last line only when it is exactly the
  built-in redaction of that line and of no other line sent; otherwise the step cannot tell which was refused, so no
  rollback runs and the device may hold part of the change (a private candidate that was not committed holds nothing
  either way). Core refuses a configuration line that holds `<redacted>` before anything is sent.
- **Config/Send checks.** Before a session opens, a negative `ReadTimeout` or `CommitTimeout`, a control character in a
  configuration, rollback or guard line, an `ErrorPattern` or guard pattern that is not a valid regular expression, and
  a `DiscardCandidateOnError` that cannot be honoured are `[NT:Unsupported]` (non-retriable; an invalid pattern is one
  Warning line, not an Error with a stack). `DiscardCandidateOnError` is refused without `CommitAfter`, with
  `StayInConfigMode`, without an `ErrorPattern` (the request's own: the worker does not fall back to the
  default pattern of the driver for a discard, so the request must name one), or on a device type that
  cannot discard its candidate. A candidate that already holds uncommitted changes refuses the send after the connect
  and before the first line (`[NT:Unsupported]`, nothing discarded, no rollback, and the message never quotes what is
  pending).
- **The in-session rollback.** The `RollbackCommands` run in the same session, **only when the device had accepted at
  least one configuration line**.
  - *When a push is under way.* The count comes from `DeviceSession.ConfigLinesSent` (read right after the failed send,
    before the rollback's own send resets it), which includes the rejected line, so a rejected line is taken off again.
    A push is under way once one line was written (`ConfigLinesSent >= 1`), whatever the failure: a rejected line, a
    read timeout, a lost prompt, a connection that closed between two lines, a failure to leave configuration mode, an
    unsupported save. Such a failure may have hit a line the device applied, so every line written counts.
  - *Nothing accepted, no rollback.* A read timeout while a slow device echoes `configure terminal` fails before the
    first line, and a rejection of the **first** line accepts nothing: both leave the device untouched, and inverse
    lines such as `no ip route X` would remove configuration that was already there, so no rollback runs (the failure
    says so). A failure that leaves the count at `0` (a refused option, a failure to enter configuration mode) and a
    failure to connect or authenticate (raised before a session is open) are raised as the executor classifies them,
    with no rollback and, apart from the cases listed in [section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy), no token.
  - *A commit whose outcome is unknown* is never rolled back (the workflow reads the device back,
    [section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)); its failure carries `[NT:Rollback=Unknown]`.
  - *A connection that closed mid-push*, that is after at least one line was written. A write that failed on a lost
    connection (`[NT:ConnectionLostAfterChange]`) attempts no rollback, because nothing can be sent over the connection
    (`[NT:Rollback=Unknown]`). A channel that the device closed while a reply was read (`[NT:ReadIncomplete]`) still
    sends the rollback lines, if there are any; they fail on the closed channel (`[NT:Rollback=Failed]`, or `Unknown`
    when none were requested). Neither code is retriable, and both failures carry `[NT:Partial=Yes]`.
  - *What a rejection leaves on the device is what Core reports*, not a guess from the command text:
    `DeviceConfigException.LineIndex` is the position of the rejected line and `RetainedLineCount` how many of the
    lines before it the device still holds after the driver cleaned up. When the device holds none of them
    (`RetainedLineCount == 0` after at least one accepted line: the candidate was discarded by the automatic rollback or
    `DiscardCandidateOnError` on Junos or PAN-OS, or FortiOS aborted the open block that held them) **no rollback
    runs**, the failure is a plain `[NT:ConfigRejected]` with neither a rollback nor a partial token, and the result
    reports `RetainedLineCount = 0`; a positive FortiOS count is what Core reports the device holds. **The count gates
    the rollback; it never trims it**: the request's `RollbackCommands` are sent whole whenever the rollback runs, so
    the list must be safe to run when only a prefix of the change is on the device (idempotent `unset`, `delete` or
    `no` forms).
  - *Count not established.* When Core could not establish the count (the count is `null`: a discard that failed
    midway, an abort that did not leave the block, a FortiOS send that began inside a block an earlier send left open,
    or one with a line that is itself `abort`, `exit` or `quit`) what the device holds is not known, and in some of
    those cases neither is the state of the shell: no inverse line is sent (one sent then could land anywhere or remove
    configuration that was there before), the failure says that the device may hold part of the change, and the result
    reports `RetainedLineCount = null`. A FortiOS rejection whose count is `null` runs no rollback and is flagged as
    partial; one whose count is `0` runs no rollback and is not flagged. A count that no device could hold (negative,
    or above `LineIndex`) is read as `null`, and a `LineIndex` outside the lines of the send as absent, so a faulty
    client cannot pass for a discard.
  - *Private candidates.* On IOS-XR, VyOS, Huawei VRPv8 and Nokia SR Linux (a private candidate that leaving
    configuration mode discards) a rejected line, and a commit the device refuses, leave nothing on the device: the
    lines accepted before them went into a candidate that is gone. Core's count there is the one at the moment of the
    rejection, which the step does not trust; it decides by the platform instead
    (`DeviceDriver.DiscardsUncommittedOnExit`) and reports `RetainedLineCount = 0` for a rejected line (also the first)
    and for a refused commit, **sends no rollback** (the inverse lines would only reach a new, empty candidate, without
    a commit, and could undo nothing), so `RollbackAttempted` is `false`, `RolledBack` and `RollbackError` stay at
    their defaults, and a failure raised with `OnErrorRaiseException` carries no partial and no rollback token. The
    `LinesSent` of a commit refused after the only line stays `0`; the reported count is what a workflow reads first.
    **The exception is a push that has a commit line of its own** (`DeviceDriver.IsCommitLine`: `commit`,
    `commit force`, an abbreviation of at least three characters) among the lines written, the rejected line included
    (a rejected commit may have taken effect): the lines before that commit are live, so the reading stays the
    conservative one: no count is reported, the lines before the rejected one count as accepted, the rollback runs
    (without a commit, so it is never reported as rolled back) and the failure is partial. The zero is inferred from
    what the platform does with an uncommitted candidate, not confirmed against the device the way a Junos discard is.
    Only a rejection that carries neither value is told from the command the exception names. That is a returned error
    pattern, or the refusal of a commit or a save, which comes after every line was accepted and takes nothing off.
  - *On Junos and PAN-OS* the automatic rollback stays on when the push brings `RollbackCommands`. A push that fails
    before any commit of it is known to have succeeded never sends or commits the inverse lines. Core discards the
    candidate only after a rejected line, a line the write gate refuses or a refused commit, and only when the automatic
    rollback applies (on for the driver, no `StayInConfigMode`, no commit line, a clean candidate). After a confirmed
    discard for a rejected line or a refused commit the rollback is `NotNeeded`. Otherwise the lines may stay pending
    and the result is `Rollback = Unknown` with `RollbackAttempted = false`: read the candidate and discard it. This
    covers a read timeout, a lost prompt, a closed connection, a cancellation, a condition not met, a discard not
    confirmed, and a write-gate refusal (of which the step learns no discard). The lines are sent **and committed** only
    after a commit that succeeded; a refused or unconfirmed commit of them is `Rollback = Unknown`. When the device
    accepted a `commit` line in the middle of the pushed lines and the push then fails, nothing is rolled back, because
    the inverse lines are written for the whole change. The lines before that commit stay live and the result is
    `Rollback = Unknown` with `RollbackAttempted = false`. Read the running and the candidate configuration. A `commit`
    line as the last pushed line keeps the rules above. With `DiscardCandidateOnError` the discard stays and no rollback line is sent. A push without
    `RollbackCommands` on an unclean candidate keeps the generic partial text. A commit whose outcome is unknown
    bypasses the in-session rollback. The verification-failure rollback of the push workflow is unchanged. This is verified
    by scripted tests only ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os), with the risks of both).
  - *On every other commit-model platform* the rollback lines are sent without a commit, so they reach only the
    candidate: the rollback is reported as attempted but not in effect (`RolledBack = false`, `Rollback = Unknown`, and
    `RollbackError` says that the lines were applied to the candidate only), so a result never claims a rollback that is
    not in force.
  - *Request patterns that time out.* A request pattern that times out is not rolled back either (the rollback would
    evaluate the same pattern), is `[NT:Unsupported]`, and says that the device may hold part of the change when lines
    had been accepted.
  - *The deadline.* The rollback shares the step's deadline: if the deadline cuts it off, the original failure is
    reported (with the rollback marked as not finished) instead of being replaced by a timeout, and a rejected line that
    would have been returned as a result is **raised** as `[NT:ConfigRejected]` with the `[NT:Rollback=Failed]` token:
    the interrupted session then reaches the Core client as a failure, which closes the connection at once instead of
    logging out gracefully on a device that is probably hung. A failure that the step catches and returns as a result,
    or raises anew, is also reported to the session (`DeviceSession.NoteOperationFailure`), so a session whose shell
    state Core could not vouch for (for example a Fortinet block that could not be aborted) never gets a graceful
    logout either.
- **How a caller learns the outcome of a push.** The outcome has three states (`NetTillerRollbackOutcome`), the answer
  to "is the device in the state it was in before the change?":

  | State | Meaning |
  |---|---|
  | `NotNeeded` | The device holds none of the change: nothing was accepted, the candidate discard is confirmed, or the push succeeded. |
  | `RolledBack` | The inverse lines were sent and the device accepted them; they are in effect. |
  | `Unknown` | The device may hold part of the change: the rollback was sent and did not succeed, or was cut off, or could not run, or none was requested while accepted lines remain, or it reached only a candidate that was not committed. |

  A returned result reports them as `Rollback`, `RollbackAttempted` (rollback lines were sent, whatever came of them),
  `RolledBack` (exactly `Rollback == RolledBack`) and `RollbackError`, together with `LinesSent` (the rejected line
  included; a commit or save refused after the only line of the change is reported as `0`, unknown, because `1` would
  read as a rejected first line) and `RetainedLineCount` (how many of the leading lines the device still holds after a
  rejected line, when the worker knows: `0` for a discarded candidate, an aborted FortiOS block, or a private candidate
  that is discarded on exit, which includes a refused commit there; `null` when it is not known, which is never `0`). A
  failure that is raised carries the rollback state and the partial flag as tokens in its reason
  ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)), because the engine delivers only the reason (and a `FailureDetails` reusing
  it) to the workflow; `LinesSent` and `RetainedLineCount` exist only on a returned result. A rejected line is
  returned with `FailureKind = ConfigRejected` and `IsRetriable = false`.
- **The code of a deadline depends on whether a commit can have been sent.** The commit is written after the last
  line, so a deadline in the guard's check, before the session is open, or with a line still to be written is a plain
  `[NT:Timeout]` even for a push that commits: nothing was committed, so the workflow ends the push as `Failed`
  (flagged `PartiallyApplied` when a line had been accepted, because the lines may still be live, or staged in the
  candidate) instead of reading the device back for a commit that was never sent. A deadline once every line was
  written may have cut the last reply or the commit itself, and is `[NT:CommitOutcomeUnknown]` (with the partial token
  when a line had been accepted), which the workflow reconciles by reading the device back
  ([section 12.4](12b-commit-model-fleet-port-down-and-planners.md#124-commit-model-flow-and-reconcile-outcomes)). No rollback runs past the deadline, so none is
  claimed.
- **Config/Get.** The Core client reads the configuration through a session, normalizes and hashes it, and redacts it
  ([section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)); the step scrubs the configured secrets and caps the text
  (`MaxConfigLength`). `DeviceConfigSnapshotV2` has `Text`, `Sha256` (upper-case hex of the normalized **unredacted**
  text; the plain hash, or the keyed one when the request sets `KeyedHash` and the worker holds the key
  `ConfigHashKey`, in which case the snapshot says `KeyedHash`), `Source` (`DeviceConfigSource.Running`/`Startup`, the
  requested one), `Redacted` (whether the redactor ran), `Truncated`, `Length` (of the redacted, scrubbed text before
  the cap) and `Duration`. The hash always covers the full configuration. A blank reply, or one whose first line of text
  reads as a rejection, is `[NT:ConfigRejected]`, not a snapshot (Core's `GetConfigAsync` refuses it), so a backup never
  records an error message as the configuration and never flips its hash on it. A source the platform has no retrieval
  command for (`Startup` on most platforms; `linux` without a `RunningConfigCommand`,
  [section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)) is `[NT:Unsupported]` before a connection is opened.
- **Config/Save** saves the running configuration (a save-only call); on a platform with no save command (IOS-XR,
  Junos, PAN-OS, linux, fortinet, generic) it is refused as `[NT:Unsupported]` before a connection is opened.
  **Config/Commit** commits the candidate (a commit-only call). It is `[NT:Unsupported]` on session-scoped candidate
  platforms (XR, VyOS, VRPv8, Nokia SR Linux), where a new session has nothing to commit. It is also `[NT:Unsupported]`
  on a platform with no commit model at all: the Core pre-flight refuses it before any connection with the session's own
  message, "Device type 'x' does not support commit.", so a `linux` host sees no login, and no privileged-mode
  escalation is sent. A
  failure that the executor classifies (an exception of the library or of the runtime, or the step timeout) carries
  `[NT:Rollback=Unknown]` unless the library says that the failure left the device untouched, because both steps can
  change the device; the refusals of the step itself (request validation, a commit on a session-scoped platform) carry
  none ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).
- **File/Upload and Download.** Upload takes exactly one of `LocalPath` and `InlineContentBase64` (capped by
  `MaxInlineTransferBytes`; `0` disables inline; over the cap or malformed base64 is `[NT:Unsupported]`); download takes
  a `LocalPath`. `FileSystem`, `Overwrite`, `VerifyHash` (default `true`). Local paths are confined by
  `FileTransferRoot` ([section 6](06-file-transfer.md#6-file-transfer)); content never comes back in a result. The result reports
  `ByteCount`, `Sha256` (as the device layer reports it, `null` when not computed), `Verified`, `Skipped`.
  `IOException` and `UnauthorizedAccessException` are `TransferFailed`. The file steps run under
  `NetTillerStepExecutor.FileStepTimeout`, not the plain `StepTimeout` ([section 11.5](11b-conventions-failures-and-options.md#115-nettillerstepoptions)).

**The RESTCONF pack.** A host that wants typed access to the YANG data of a device over RESTCONF adds the six steps of the
pack `RestConf` with `AddNetTillerRestConfSteps(string? serviceKey = null)` on the worker builder, from the package
`GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps`. The step interface `IRestConfSteps`, the request and result records
and the `RestConfStepConstants` names are in `GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions`, which a client
that only starts workflows references alone. The verb requires `UseRestConfProtocol` on the credential domain of the same
service key (checked when the options are validated, so the order of the calls does not matter) and needs no session
protocol. The steps are contributed through the helpers of
[section 18](18-satellite-authoring.md#18-satellite-authoring-guide); every step is `Version = "V1"` and takes one request
record (`RestConf<Verb>StepRequestV1`) and returns one result record (`RestConf<Verb>StepResultV1`).

| Step | Access | Changes the device | Idempotent on redelivery | Notes |
|---|---|---|---|---|
| `RestConf/Get` | Read | No | Yes | Reads a data resource, or the datastore when the path is empty. A resource that does not exist is a result (`Found = false`, status 404), not a failure. |
| `RestConf/GetCapabilities` | Read | No | Yes | Capabilities, YANG modules, datastores and the YANG library version. `Truncated` is `true` when the client cut one of the lists. |
| `RestConf/Put` | Write | Yes | Yes | Creates or replaces a data resource: the same request leaves the same state. |
| `RestConf/Patch` | Write | Yes | Yes | The plain merge of RFC 8040; the resource has to exist. |
| `RestConf/Post` | Write | Yes | **No** | Creates a child resource. A second delivery fails on a device that kept the child (`data-exists`). |
| `RestConf/Delete` | Write | Yes | Yes | The second delivery finds the resource gone. With `IgnoreMissing` that is a success, with `AlreadyMissing = true` in the result. |

Behaviour worth knowing:

- **Requests.** The request carries a `Path` (already percent-encoded, no query, at most 2,048 characters), an
  `Encoding` (`Json` by default, or `Xml`) and an optional `Datastore`. The writes add the `Body` (at most 262,144
  characters, because a request is kept verbatim in the workflow history), an optional strong `IfMatch` tag and `DryRun`.
  The request has no member for a credential: the account and the secrets come from the options of the credential domain.
  A request that the step cannot use (no path, a blank or too long body, an undefined encoding) and a request that the
  client refuses (a bad path, a body that is not a well-formed document, a weak tag) fail with `[NT:Unsupported]` and a
  fixed text before anything is sent.
- **Connection.** `Connection` is normally `null`: the steps run against the configured device. A request that names a
  port is judged by the rule of [section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy),
  which compares it with the default port of the session protocol of the domain and not with the RESTCONF port, so in a
  domain with no session protocol any named port counts as an override.
- **Dry run.** A write with `DryRun` sends nothing: the result has `StatusCode = 0`, `Executed = false` and the text that
  would be sent in `PlannedText`, with the secrets masked. The step still runs as one that changes the device.
- **Results.** The status code, the entity tag (`ETag` in the record, `eTag` in the JSON of the history), and for a write
  the answer body with its encoding; `RestConf/Post` also returns the `Location` of the new resource.
- **Output size.** The body of an answer is returned whole or the step fails with `[NT:OutputLimitExceeded]`: a document
  is never cut. The limit is `MaxOutputLength` of the step options, 65,536 characters unless the host raises it
  ([section 11.5](11b-conventions-failures-and-options.md#115-nettillerstepoptions)), so a read of a larger subtree fails
  by design until the host does. A write whose answer is over the limit fails the same way, and its failure says that
  the device may have changed.
- **Device data.** The steps scrub the secrets of the credential domain, and nothing else
  ([section 11.8](11b-conventions-failures-and-options.md#118-secret-and-output-hygiene)). A secret that the device
  itself holds in the configuration it returns (a password hash, a community string) is not redacted in the result, as for
  `NetTiller/Config/Get`. The path and the body of a request are also kept verbatim in the history: never put a secret in
  either.
- **Failures.** The codes follow the response of the device: 401 is `AuthFailed`, 403 `AuthorizationDenied`, a request that
  the device cannot accept (400, 404 on a write, 409, 412, 422) `ConfigRejected`, a busy device `DeviceBusy`
  ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)). A failure of a `Post` or a `Patch`
  after the request was sent, whatever status the device answered with, is `UnknownAfterChange`, which a retry policy does
  not repeat, unless it proves that the device refused the request (it then keeps its code, such as `ConfigRejected`) or
  already has a code of its own that is never repeated (a lost connection or a timeout after the send). A `Put` and a
  `Delete` keep the code of the failure, because a repeat of them leaves the same state. The steps do not retry,
  read before a write, or send a second request that changes the device. A deadline that elapses after a write was sent
  is reported with the plain `Timeout` code and `[NT:Rollback=Unknown]`; a retry policy treats `Timeout` as retriable, so a
  policy for write steps should not retry on `Timeout` alone (a known limit of the shared step runner). The Durable Task
  twin of these steps is in [the activity catalogue](durable-task/activities.md#activity-catalogue). The one extra request is the read that
  `IgnoreMissing` makes after a refused delete, to tell a refusal from a missing resource.
- **A repeatable create.** `RestConf/Post` is not safe to deliver again. A workflow that needs a create that survives a
  repeat reads the resource with `RestConf/Get` and writes it with `RestConf/Put`.

**The NETCONF pack.** A host that wants typed access to the datastores of a device over NETCONF adds the eight steps of the
pack `NetConf` with `AddNetTillerNetConfSteps(string? serviceKey = null)` on the worker builder, from the package
`GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps`. The step interface `INetConfSteps`, the request and result records and
the `NetConfStepConstants` names are in `GoldBull.NetTiller.Protocol.NetConf.Workflow.Abstractions`, which a client that only
starts workflows references alone. The verb requires `UseNetConfProtocol` (NETCONF over TLS) on the credential domain of the
same service key, checked when the options are validated, and needs no session protocol. Every step is `Version = "V1"` and
takes one request record (`NetConf<Verb>StepRequestV1`) and returns one result record (`NetConf<Verb>StepResultV1`).

| Step | Access | Changes the device | Idempotent on redelivery | Notes |
|---|---|---|---|---|
| `NetConf/GetCapabilities` | Read | No | Yes | Capability URIs, data models and the capability flags. `Truncated` is `true` when the client cut one of the lists. |
| `NetConf/Get` | Read | No | Yes | The running configuration and the state data, with an optional subtree filter. |
| `NetConf/GetConfig` | Read | No | Yes | One datastore, with an optional subtree filter. |
| `NetConf/ApplyChange` | Write | Yes | **Conditional** | Lock, edit, validate when asked, commit and unlock in one session. A `delete` of data that is gone and a `create` of data that exists are refused. |
| `NetConf/ApplyConfirmed` | Write | Yes | Yes, while the commit is pending or reverted | A commit that the device reverts unless it is confirmed in time. |
| `NetConf/ConfirmCommit` | Write | Yes | **Conditional** | A second delivery is refused unless `ExpectedConfigXml` lets the step see that the change is in place. |
| `NetConf/CancelCommit` | Write | Yes | **Conditional** | Cancels the pending commit, so that the device reverts at once. A second delivery is refused unless `CancelledConfigXml` lets the step see that the change is not in effect. |
| `NetConf/DiscardChanges` | Write | Yes | Yes | Resets the candidate datastore, including what other sessions left in it. |

Behaviour worth knowing:

- **One transaction, one step.** A lock does not outlive the session that holds it, so no lock is taken in one step and
  released in another.
- **Requests.** `ConfigXml` holds elements in their namespaces (or a `config` element that holds them), with `operation`
  attributes of the NETCONF base namespace where wanted, at most 262,144 characters. `FilterXml` is the content of a subtree
  filter, at most 65,536 characters. A request the step cannot use (a document that is not well-formed, a document type
  declaration, a wrong datastore or persist id) fails with `[NT:Unsupported]` before anything is sent. No request has a member
  for a credential, but every request is kept verbatim in the workflow history: never put a secret in one.
- **Port.** Leave the port of `Connection` empty to use 6513. A port that differs from the default port of the session protocol
  of the domain counts as an override ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)).
- **A create.** A request that holds `operation="create"` must carry `IdempotencyKey`. `ApplyChange` then reads the running
  configuration first and succeeds with `AlreadyApplied = true`, without an edit, when what the request creates is there and
  equal. The check is narrow: a request that also deletes, removes or replaces, or that saves to startup, is never skipped.
- **A confirmed commit.** `ApplyConfirmed` returns the persist id in `PersistId`; `ConfirmCommit` takes it. The default
  confirm timeout is 120 seconds. A workflow that fails between the two steps needs no rollback: the device reverts by itself.
  Treat the persist id as a secret.
- **A repeated `ApplyConfirmed`.** The persist id is derived from the workflow execution, the step and the request, so a
  second delivery uses the id of the first. When the device refuses the repeat because that commit is pending, the client sends
  a follow-up commit that names the id (RFC 6241 section 8.4.1): nothing is reverted, the timer restarts and the result holds
  the same id. After a revert the step applies the change again. Two calls with an equal request in one execution are one
  change.
- **Why the history holds the persist id.** `ConfirmCommit` and `CancelCommit` run in other steps and need it, and the engine passes values
  between steps through the history. Anyone who can read the history can confirm, cancel or continue that one commit until it ends.
  Logs and recordings mask the id.
- **A repeated `ConfirmCommit`.** A commit that was confirmed already has no id any more and the device refuses it. With
  `ExpectedConfigXml` (the configuration of the confirmed commit) the step reads the running configuration and succeeds with
  `AlreadyConfirmed = true` when it is there.
- **A repeated `CancelCommit`.** A cancelled commit has no id any more and the device refuses it, as it refuses the id of a
  commit that was confirmed. With `CancelledConfigXml` (the configuration of the cancelled commit) the step reads the running
  configuration and succeeds with `AlreadyCancelled = true` when the data is not there; a change that uses `delete`, `remove`
  or `replace` cannot be proven this way.
- **Output size.** Data is returned whole or the step fails with `[NT:OutputLimitExceeded]`.
- **Device data.** The steps scrub the secrets of the credential domain, and nothing else
  ([section 11.8](11b-conventions-failures-and-options.md#118-secret-and-output-hygiene)). A secret that the device holds in
  the data it returns is not redacted.
- **Failures.** A lock that another session holds is `DeviceBusy`, a rejected change is `ConfigRejected`, a refused access is
  `AuthorizationDenied`, a reply that breaks the protocol is `ProtocolError`, and a commit whose reply was lost is
  `CommitOutcomeUnknown` ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).

### 11.3 DTO conventions

Moved to [Workflow steps: DTO conventions, failures, options and hygiene](11b-conventions-failures-and-options.md#113-dto-conventions).

### 11.4 Failure taxonomy

Moved to [Workflow steps: DTO conventions, failures, options and hygiene](11b-conventions-failures-and-options.md#114-failure-taxonomy).

### 11.5 `NetTillerStepOptions`

Moved to [Workflow steps: DTO conventions, failures, options and hygiene](11b-conventions-failures-and-options.md#115-nettillerstepoptions).

### 11.6 Request-override policy

Moved to [Workflow steps: DTO conventions, failures, options and hygiene](11b-conventions-failures-and-options.md#116-request-override-policy).

### 11.7 Request validation

Moved to [Workflow steps: DTO conventions, failures, options and hygiene](11b-conventions-failures-and-options.md#117-request-validation).

### 11.8 Secret and output hygiene

Moved to [Workflow steps: DTO conventions, failures, options and hygiene](11b-conventions-failures-and-options.md#118-secret-and-output-hygiene).

### 11.9 Telemetry of the steps

Moved to [Workflow steps: DTO conventions, failures, options and hygiene](11b-conventions-failures-and-options.md#119-telemetry-of-the-steps).
