# NetTiller on DTFx — Governance and telemetry

### Governance

The activities call the Core client, so the governance that a host registers on it applies to them with no change to an
activity, a request or an orchestration. The seams, their contracts and their fail-closed rules are Core's ([approval
hooks and command policies](../04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies), [audit
events](../10c-health-and-audit.md#107-audit-events), [transport, sessions and
leases](../15-known-limitations.md#152-transport-sessions-and-leases)); this section is what is specific to the activities. Every
seam is opt-in, and a worker that registers none behaves as the rest of this page describes. The seams belong to the
container and are shared by every credential domain of the worker, whichever `AddNetTiller` call registers them.
`AddNetTillerActivities` returns the Durable Task worker builder and not the NetTiller builder that these verbs extend, so they go on an `AddNetTiller` call of the host:

```csharp
// The types are the host's own.
services.AddNetTiller(configure: null)
    .UseActorProvider<WorkerActorProvider>()
    .ConfigureGovernance(governance => governance
        .AddCommandPolicy<ChangeWindowPolicy>()
        .AddSessionWriteGate<ReadOnlyGate>()
        .AddConnectionGuard<MaintenanceGuard>()
        .AddAuditSink<TrailSink>());
```

The optional packages (`NetTiller.Governance.PolicyEngine`, `.DenyLists`, `.Approval`, `.AuditChain` and
`NetTiller.Resilience`; [optional governance packages](../04h-governance-packages.md#415-optional-governance-packages)) apply to the
activities with no change either. `NetTiller.DTFx.Activities` references none of them: the worker references the packages
and calls their verbs, and no verb adds them all.

```csharp
// ApproveAsync is an ApprovalCallback of the host; auditPath is a new or empty file.
services.AddNetTiller(configure: null)
    .ConfigureGovernance(governance => governance
        .AddPolicyEngine()
        .AddCallbackApproval(ApproveAsync)
        .AddHashChainedAudit(() => new FileStream(auditPath, FileMode.Append, FileAccess.Write, FileShare.Read))
        .AddTokenBucket()
        .AddCircuitBreaker()
        .AddLockoutGuard())
    .ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists());
```

The deny lists (a verb of the drivers scope) and the policy engine each register a command policy and a session write
gate: the policy judges `Command/Send` before a session opens, and the gate judges the text that `Command/Send`,
`Command/SendBatch`, `Config/Send`, `Config/Save` and `Config/Commit` write, and the request of a `File/Upload`. The
deny lists judge neither an upload nor a commit comment, and a save with the platform's own command has no text for a list
to match. A require-approval rule of the policy engine is always refused on `Command/SendBatch`, `Config/Send` and
`File/Upload` (`policy.approval-not-granted`): the first two run inside `ExecuteAsync`, which no policy sees, and the
gate of an upload is asked before the approval hooks, so no code has been approved. On `Config/Save` and `Config/Commit`
the policy is asked with an empty list, so only a rule without a command condition can ask for an approval there.

What each activity passes through depends on the client member it calls:

| Activity | Client call | Command policy | Session write gate judges | Lease store unreachable |
|---|---|---|---|---|
| `Command/Send` | `SendCommandAsync` | the command | the command | refused |
| `Command/SendBatch` | `ExecuteAsync` | not asked | each command, as it is sent | refused |
| `Connection/Test` | `TestConnectionAsync` | not asked | nothing: a probe sends no text of the caller | goes on under the limit of the process |
| `Device/Detect` | `DetectDeviceTypeAsync` | not asked | nothing: the probes of detection are the engine's text | goes on under the limit of the process |
| `Port/Profile` | none | none | none | none |
| `Config/Send` | `ExecuteAsync` | not asked | the guard command; then the whole list (the lines, the commit when `CommitAfter`, the save when `SaveAfter`) before the first line, and each line again as it is written; the rollback lines the same way | refused |
| `Config/Get` | `GetConfigAsync` | not asked: no command of the caller | nothing: the default retrieval command is the engine's text | goes on under the limit of the process |
| `Config/Save` | `SendConfigAsync` with no line | asked, with an empty list | the save | refused |
| `Config/Commit` | `SendConfigAsync` with no line | asked, with an empty list | the commit; its text is the comment | refused |
| `File/Upload` | `TransferFileAsync` | not asked | the upload request, once: `Put <remote path>` | refused |
| `File/Download` | `TransferFileAsync` | not asked | nothing | refused |

The command policy sees only the client members that send a command of the caller, so it does not see the batch or the
configuration push, which run inside `ExecuteAsync`: a deny list that must cover them is a session write gate (the
packaged deny lists and policy engine register one). Every
activity but `Port/Profile`, which makes no client call and so meets none of the seams, also goes through the actor
provider, the approval hooks and the audit sinks, and meets the connection guard whenever it connects (a pooled session that is handed out again is not a connect, see
**The connection guard** below).

- **Who is calling.** No request carries an identity, the activities set none on the target and open no ambient scope,
  and neither the Durable Task Framework nor the worker hands one to an activity. The actor of an activity call is what
  the host's `IActorProvider` answers, or none (an anonymous call). The command policy sees it in `PolicyContext.Actor`
  next to the client call, the resolved host, port and device type, the transport and the credential domain, which is
  the service key of the activity registration; the audit event carries its identity. The actor is asserted by the
  provider and not verified. A provider that throws fails the call with the reason code `actor.failed`, and so does one
  that builds an `OperationActor` whose text breaks the rules of the type (length, control or format characters). Every
  call that reaches the client asks the provider, `Connection/Test` included, so a provider that cannot answer outside a
  request makes a probe raise `[NT:Unsupported]` instead of returning `Connected = false`.
- **A refusal.** A command policy, an approval hook, a session write gate and a provider that fails each refuse with a
  `DeviceUnsupportedException` whose message holds a reason code and never the text: for example `policy.denied`,
  `policy.not-allowed`, `policy.approval-unavailable`, `approval.timeout`, `gate.failed` (a gate that threw or answered
  nothing), `governance.timeout` (a gate that did not answer within `NetTillerOptions.GovernanceCallTimeout`),
  `actor.failed`, the packages' `deny-list.dangerous-command` and `policy.timeout`, or a code of the host's own
  ([the reason codes](../04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)). The activity
  raises it as `[NT:Unsupported]`: no orchestration retries it, and the reason code is in the reason. A policy or an
  approval hook refuses before a session is opened. The gate refuses at the write, and the session stays usable; it
  refuses an upload before a session is opened.
- **What the gate judges.** The gate judges text of the caller, which for the activities is the text of the request: the
  commands, the guard, configuration and rollback lines, the comment of a commit and the request of an upload, as
  `Put <remote path>` (a file system that the request or its remote path names is joined to the path by the rule of the
  platform, otherwise `RemotePath` is used as written;
  [the session write gate](../04f-approval-actor-and-write-gate.md#411-the-session-write-gate)). The gate is asked about an upload once for the
  call, before the device slot is taken, and an allowance covers the whole transfer; it is never asked about a
  download. The text that the engine writes by itself is not asked about: the login, the enable secret, the pager keys,
  the Enter that finds a prompt, the built-in command that enters configuration mode, the lines that leave a mode, the
  probes of detection, the logout, the default command of a configuration read and the commands that carry out a file
  transfer (the file channel is not a session). A read-only mode that must also refuse downloads uses an approval hook,
  which sees every activity but `Port/Profile`. A gate judges text and is no authorization: a device accepts
  abbreviations and aliases that a rule may not expect ([Security model](../09-security-model.md#9-security-model)).
- **A batch is not judged as a whole.** The gate is asked about each command of a `Command/SendBatch` as the command is
  sent, so the commands before a denied one have run. The activity raises `[NT:Unsupported]` for the batch, whatever
  `StopOnError` says, and the output of the commands that ran is not returned. When earlier commands ran, the message in
  the reason says so, and the library exception has `DeviceStateImpact.Unknown`; the activity failure has no member for
  the impact, and `Command/SendBatch` does not count as an activity that changes the device, so there is no rollback
  token. `Device/RunCommands` ends `Failed` with `Unsupported`, and so does the device entry of `Fleet/RunCommands`.
- **A push and the gate.** `Config/Send` asks about the whole list before it writes the first line, so a list that is
  refused writes nothing: the activity raises `[NT:Unsupported]` with no rollback token, and `Config/Push` ends `Failed`
  with `Unsupported` and neither flag. The guard command of the request is a command, so
  a gate that refuses it ends the push in the same way, before a line. The gate is asked about each line again as it is
  written, as a last guard. A refusal there comes after earlier lines were written, so it is the failure of a push under
  way: the rollback and partial tokens apply as for any failure after lines were sent ([Config/Send](activities.md#configsend)). The
  rollback lines go through the same session and the same gate, and a rollback that the gate refuses is a failed
  rollback (`[NT:Rollback=Failed]`, `RollbackError`) and not a raised refusal, so a gate must allow the inverse lines of
  a change it allows.
- **The connection guard.** It is asked before every attempt to connect, after the lease of the device is taken and
  before the transport is created, by every activity that connects, and it is told how each attempt ended. With the
  session pool off, the default, every activity run opens its own connection, so a guard sees one attempt per run (two
  for a file transfer that needs a shell and a separate file channel), and an orchestration retry or a redelivery is a
  further attempt. With `SessionPoolEnabled` on, `Command/Send`, `Config/Save` and `Config/Commit` can reuse an idle
  pooled session, which is not a connect, so no guard is asked about that call; the write gate still judges its text. A `Busy` refusal (a
  rate limit, a circuit that is open, a guard that threw or did not answer in time; the codes are in
  [Failure taxonomy](activities-conventions.md#failure-taxonomy)) is a `DeviceBusyException`: `[NT:DeviceBusy]`, retriable, so
  the retrying orchestrations wait and ask the guard again. A `LockedOut` refusal (`lockout.active` of the packaged
  guard) is the `DeviceAuthenticationException` of kind `LockoutGuard`: `[NT:AuthFailed]`, never retried, and
  `IsDeviceRefusal` is `false` on it, so a lockout guard does not count its own refusals as refusals of the device. A
  probe reports either as data like any failure to connect
  (`Connected = false`, with `DeviceBusy` or `AuthFailed`), so `Device/WaitUntilReachable` keeps polling through a
  `Busy` refusal and ends at once at a lockout ([Catalogue](orchestrations.md#catalogue)).
- **Audit.** Each client call that an activity makes is an operation of its kind (`SendCommand`, `Execute`,
  `TestConnection`, `DetectDeviceType`, `GetConfig`, `SendConfig`, `TransferFile`) and writes one event when it ends:
  `Succeeded`, `Failed` (the failure kind of Core, never the message) or `Denied` (the reason code of the policy, hook or
  gate that refused, with no command text). A refusal by a command policy is audited too, before it is raised; the refusal of a provider that threw (`actor.failed`) is not, because it is raised while the context of the call is made, before the pipeline. The batch
  and the push run as one `Execute` operation that counts no command. A refusal is recorded once for the call whatever
  the activity does with it afterwards: a step that catches a refusal and goes on, as the rollback of a push does, still
  leaves a `Denied` event. `AuditFailureMode` is an option of `NetTillerOptions`, so it is bound with the rest of the
  section of the domain. The default `FailOpen` loses the event of a sink that fails. `FailClosed` writes a `Started`
  event first, before an approval hook, a lease or a connection, and refuses the call when a sink cannot record it; with
  no sink registered the options fail their validation, and a worker that validates on start does not start. The refusal
  is a plain `NetTillerException`, which the failure mapper has no arm for, so the activity raises `[NT:Unknown]`, logged
  at Error. The orchestrations repeat their read-only calls after an `Unknown` failure, so a sink that is down makes
  `Config/Get`, the verification and the other read-only calls repeat after their back-off, each attempt asking the sink
  again, and a change activity fails with `Unknown` before anything is sent. A refusal by a connection guard is recorded
  as `Failed` (`DeviceBusy` or `LockoutGuard`), not as `Denied`. With `AddHashChainedAudit` the calls of the activities
  are recorded in a verifiable chain ([the hash-chained audit](../04h-governance-packages.md#419-the-hash-chained-audit)).
- **The lease store.** The per-device session limit of the activities (`MaxConcurrentSessionsPerDevice`) is kept by the
  lease coordinator of the container. A host can keep the leases in a store (`UseLeaseStore`, or `UseInMemoryLeaseStore`
  of the package `NetTiller.Leasing.InMemory`, or `UsePostgreSqlLeaseStore` of `NetTiller.Leasing.PostgreSQL`),
  so that a holder renews its lease and a holder that died lapses. When the store cannot be reached the client asks for
  a failure policy per call: `Config/Get`, `Connection/Test` and `Device/Detect` only read and go on under the limit of
  the process, so a store-backed coordinator never raises the failure to them, and every other activity fails with
  `[NT:LeaseStoreUnavailable]`: retriable, and the device was never contacted by the call that meets it. A push whose apply meets it
  sends nothing and ends `Failed` with that code; met after the apply (the verification, the rollback, the save), the
  change is already on the device and the push ends as the step that met it reports. The command calls of the
  orchestrations retry it, and `Config/Get` fails open and never meets it. The only store of the product is the
  in-memory one, whose limit is local to the store instance ([Known limitations](orchestrations-port-down-and-planners.md#known-limitations)).
- **No dry run.** Core's dry run (`CommandOptions.DryRun` and `ConfigOptions.DryRun`, which plan a send and write
  nothing) is not carried by the activities: `DeviceCommandOptions` and `DeviceConfigOptions` have no such flag, no
  request has a member for it, and the activities never set it, so no activity can plan without sending.
  `PortDownInputV2.DryRun` is the orchestration's own and unrelated to it: its status and diagnostic reads still reach
  the device ([The port-down orchestration](orchestrations-port-down-and-planners.md#the-port-down-orchestration-o8)).

### Secrets and output hygiene

- **Credential-free requests.** Credentials come only from the options of the credential domain or from a credential
  provider, never from a request. `DeviceConnectionOverrideV2` carries `Host`, `Port`, `DeviceType` and `EnterSequence` only, and the
  policy above resolves a request to a `DeviceTarget` without credentials. In `DeviceDtoSerializationTests`,
  `DeviceConnectionOverrideV2_ExposesOnlyHostPortDeviceTypeAndEnterSequence` pins those four members, and
  `RequestContracts_HaveNoCredentialMembers` asserts that no `*RequestV2` type, and no type reachable from one, has a
  member whose name matches `password|secret|key|passphrase|token|credential` or embeds `DeviceTargetV2` (its
  `ServiceKey` selects a credential domain and is not a credential; the result types are out of scope because the probe
  result carries only public host key fingerprints).
- **The scrubber.** The executor builds it with `SecretMasker.ForCredentialDomain`: the device `Password`, `PrivilegedModeSecret`,
  `PrivateKey` and `PrivateKeyPassphrase` of `NetTillerOptions` and the secrets that the `ISecretsContributor`
  registrations of the same service key return (the SSH package: the jump host `Password`, `PrivateKey` and
  `PrivateKeyPassphrase`; Telnet contributes none). The contributors are asked when the executor is created, and only a
  domain that selected SSH with `UseSshProtocol` has the jump host ones. It replaces each of them with `***` in every
  returned output, prompt, parsed value, snapshot and failure text; occurrences that overlap or touch share one mask. A
  secret of four characters or more is replaced wherever it occurs; a secret of one to three characters only as a whole
  token (the characters next to it are not letters, digits or underscores, a masked character not counting). A multi-line secret (a PEM key) is also scrubbed line by line, for lines of eight
  characters or more, in its `\n`-escaped form and unwrapped (every line break removed, at whatever line width).
- **What it does not know.** Credentials that an `IDeviceCredentialProvider` supplies per device, and the content of a
  key file that an option names by path, are protected by the scrubbing of Core only. Supply such secrets as option
  values where the worker must not rely on that ([section 9](../09-security-model.md#9-security-model)).
- **Redacted command output.** Command output is not redacted unless the domain sets `NetTillerOptions.RedactCommandOutput`
  (default `false`). With it, the command and configuration activities receive text that Core has already redacted, and
  what is decided from returned text is decided on that text: the `ErrorPattern` of `Command/Send` and
  `Command/SendBatch`, the parser, the guard patterns of `Config/Send`, and the verification and port-state patterns of
  the orchestrations. The `ErrorPattern` of `Config/Send` is judged by Core on the text as the device printed it. What the
  option covers and refuses is in [section 9](../09-security-model.md#9-security-model); the workflow steps behave the same way
  ([section 11.8](../11b-conventions-failures-and-options.md#118-secret-and-output-hygiene)).
- **Logged exceptions.** An exception that reaches the failure log is swapped for a stand-in `InvalidOperationException`
  in two cases. When it comes from an SSH library (`GoldBull.Ssh` types, or `Renci.SshNet` types in a transport of your
  own) or is a `SocketException`, whose messages can carry text the device sent, the stand-in names the type and
  withholds the message. When its `ToString()` holds a secret of
  the domain, the stand-in names the type and keeps the scrubbed message. The stack and the inner exceptions are
  withheld in both cases.
- **Reasons and results.** The message of a reason is bounded to 1,024 characters and neutralized
  ([Failure taxonomy](activities-conventions.md#failure-taxonomy)); a returned error text is the same text. A configuration line that the
  device rejected is echoed in the reason
  (scrubbed and bounded). The commands and configuration lines of a request are stored verbatim in the orchestration
  input and history, and redaction applies to device output, not to these inputs: keep secrets out of commands, and use
  a device-side mechanism (a secret reference, a file already on the device) instead.
- **Caps.** `MaxOutputLength`, `MaxBatchOutputLength`, `MaxParsedRecords`, `MaxParsedLength` and `MaxConfigLength` bound
  what a result can hold, so a history does not grow with the output of a device; a file activity returns no content at
  all.

### Telemetry

The activity layer records its telemetry; the orchestrations record none ([Replay safety](orchestrations.md#replay-safety)). The Core
client records its own instruments and spans for the call an activity makes
([section 10](../10a-instruments-and-logging.md#10-telemetry-and-logging)); the two sets are independent, and the layer never reads the
Core instruments.

| What | Name | Version | Subscribe with |
|---|---|---|---|
| Activity source (the activity span, parent of the Core client's spans) | `GoldBull.NetTiller` | `V2` | `AddSource(...)` |
| Meter of the activity layer (`activity.nettiller.*` instruments), with or without an `IMeterFactory` | `GoldBull.DTFx` | `V1` | `AddMeter(...)` |
| Logger category of the activity layer | `GoldBull.NetTiller.DTFx.Activities` | - | log filter prefix |

```csharp
// Any SDK that can listen to an ActivitySource and a Meter works; the activities need none of it.
services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME))
    .WithMetrics(metrics => metrics.AddMeter(NetTillerTelemetryNames.METER_NAME, DTFxMeter.METER_NAME));
```

`GoldBull.DTFx` is the shared meter of the DTFx product ([writing an activity](../../dtfx/authoring.md#3-writing-an-activity)): it is
created from the container's `IMeterFactory` when there is one, and otherwise `DTFxMeter.Instance` is used. A host that
uses the Core client alone subscribes to `GoldBull.NetTiller` only.

#### Activity instruments

The activity layer records four instruments for each of the eleven operations below, on the meter `GoldBull.DTFx`. A
contributed activity ([section 18](../18-satellite-authoring.md#18-satellite-authoring-guide)) records the same four under the
operation that its name derives (`Sample/Echo` is `sample.echo`). The instruments are created once per operation and
cached. They have no description, and only the duration has a unit (milliseconds).

| Instrument | Type | Unit | Tags |
|---|---|---|---|
| `activity.nettiller.<operation>.runs` | counter | none | `device.type`, `operation`, `outcome` |
| `activity.nettiller.<operation>.failures` | counter | none | `device.type`, `operation`, `outcome` |
| `activity.nettiller.<operation>.active` | up-down counter | none | `device.type`, `operation` |
| `activity.nettiller.<operation>.duration` | histogram | `ms` | `device.type`, `operation`, `outcome` |

The operation is the value of the `operation` tag and the middle part of the instrument name, for example
`activity.nettiller.command.send_batch.runs`:

| Operation | Activity | Activity version | Can change the device configuration |
|---|---|---|---|
| `command.send` | `NetTiller/Command/Send` | `V2` | no |
| `command.send_batch` | `NetTiller/Command/SendBatch` | `V2` | no |
| `connection.test` | `NetTiller/Connection/Test` | `V2` | no |
| `device.detect` | `NetTiller/Device/Detect` | `V2` | no |
| `port.profile` | `NetTiller/Port/Profile` | `V2` | no |
| `config.send` | `NetTiller/Config/Send` | `V2` | yes |
| `config.get` | `NetTiller/Config/Get` | `V2` | no |
| `config.save` | `NetTiller/Config/Save` | `V2` | yes |
| `config.commit` | `NetTiller/Config/Commit` | `V2` | yes |
| `file.upload` | `NetTiller/File/Upload` | `V2` | no |
| `file.download` | `NetTiller/File/Download` | `V2` | no |

The last column marks the activities whose failures can leave the device changed. A failure of `config.save` or
`config.commit` that the executor classifies (an error of the library, the activity timeout) carries
`[NT:Rollback=Unknown]` unless the library reports that the failure left the device untouched; a refusal that the
activity raises itself (a request check, `Config/Commit` on a session-scoped platform) carries no token.
`config.send` reports its own outcome ([Config/Send](activities.md#configsend)), and a failure of any other operation carries no
rollback token ([Failure taxonomy](activities-conventions.md#failure-taxonomy)). The tags take these values:

| Tag | Values | Note |
|---|---|---|
| `outcome` | `success`, `failure` | the finer classification is the `[NT:Code]` of the failure |
| `device.type` | blank or missing: `unspecified` | - |
| `device.type` | the value as written, when it has at most 32 characters, all ASCII letters, digits, `_` or `-` (case is not folded) | - |
| `device.type` | `other` for any other value | - |
| `operation` | one of the eleven operations, or that of a contributed activity | bounded by what is registered |

- **Never a tag:** the host, the port, the device name, the user, a command, device text, a credential domain, and every
  identifier of an orchestration instance or an execution (an instance id is unbounded).
- `.active` goes up when the run starts and down when it ends, so it is the number of runs in flight. `.runs` and
  `.duration` are recorded when a run ends, successful or not, and `.failures` is recorded in addition for a run that
  failed.
- **A returned result can count as a failure.** For `connection.test` and `device.detect` a result with
  `Connected = false` is recorded as `failure`. Every other returned result is recorded as `success`, also when it
  describes a rejection (`ErrorCode` of a command, `ErrorDetected` of a push): only a raised failure is a failed run.
- **The device type is bounded differently from Core.** The metric tag keeps the device type as written (no case
  folding) and uses `unspecified` for a blank one, where the Core instruments fold to lower case and use `unknown`.
  The device type attribute of the activity span uses the Core function, so a mixed-case device type is kept as
  written on the activity metric and folded to lower case on its span. A request can name any value of the permitted
  shape while overrides are allowed, so the set is bounded by shape and length and not by a fixed list; pin the
  domain's device type with `AllowRequestConnectionOverride = false` ([Request-override policy](activities-conventions.md#request-override-policy))
  where that matters.

#### Activity span

Every activity body runs inside an `Internal` span `nettiller.activity.<operation>` started from the activity source
`GoldBull.NetTiller`, so a host that subscribes to the source sees the activity as the parent of the Core spans
(`nettiller.command`, `nettiller.config.send`, ...) of the call it makes. Its parent is the current span: the DurableTask
activity span when a listener is subscribed to it, otherwise the span of the caller, or none. A span exists only when a
listener is subscribed to the source. The span helper reads no clock and no state that changes between two runs of the
same orchestration, so recording a span cannot affect a replay.

| Span or attribute | Name | Value |
|---|---|---|
| span | `nettiller.activity.<operation>` | one of the eleven operations, or that of a contributed activity; kind `Internal` |
| attribute | `goldbull.nettiller.activity.name` | the name of the activity, without a service key; not set for a contributed activity |
| attribute | `goldbull.nettiller.activity.version` | the version of the activity; not set for a contributed activity |
| attribute | `goldbull.nettiller.operation` | the operation |
| attribute | `goldbull.nettiller.device_type` | the device type bounded as the Core client bounds it (`unknown` for blank, lower case, `other` for another shape) |
| attribute | `durabletask.task.instance_id` | copied from the DurableTask span when it has it: the instance id of the orchestration (span only, unbounded) |
| attribute | `durabletask.task.execution_id` | copied from the DurableTask span when it has it: the execution id of the orchestration (span only, unbounded) |
| attribute on failure | `error.type` | the `[NT:Code]` of the failure when it is a known error code, else `other`; the status is `Error` without a description |

The host and the port of the device are not attributes of this span (the Core span has them), and no message, command,
output or secret is ever recorded. The span of the Core client below it tags a failure with the kind instead, in the
snake case of [section 10](../10a-instruments-and-logging.md#10-telemetry-and-logging) (`lockout_guard`, `lease_store_unavailable`), so a
refusal by a lockout guard is `AuthFailed` on the activity span and `lockout_guard` on the span of the client call.

#### Failure log

The activity layer writes one line for most failed attempts and nothing else. The Core client logs the failures it
throws at Debug only, so nothing is reported twice ([section 10.3](../10a-instruments-and-logging.md#103-logging)). The two messages have
no explicit event id: their event names are the names of the logging methods and their ids are generated from those
names, so match them by name, category or text, not by id.

| Message | Level | Parameters | Template | Exception object |
|---|---|---|---|---|
| `ClassifiedFailure` | Warning | `operation`, `code`, `deviceType`, `device`, `exceptionType` | `NetTiller activity {operation} failed. Code={code}, DeviceType={deviceType}, Device={device}, Error={exceptionType}.` | no |
| `UnclassifiedFailure` | Error | `operation`, `code`, `deviceType`, `device` | `NetTiller activity {operation} failed with an unclassified error. Code={code}, DeviceType={deviceType}, Device={device}.` | yes |

`device` is `host:port` of the device the activity addressed, or `unspecified` when the call site did not pass a target;
the log therefore carries endpoints, and never a failure message, a command, device output or a credential. A
classified failure (every `[NT:Code]` mapping except `Unknown`) is a Warning without an exception object or a stack
trace; an unclassified failure is a defect and is logged at Error with its exception, which is first exchanged for a
stand-in when it comes from the SSH stack or a socket, or when its text holds a configured secret
([Secrets and output hygiene](#secrets-and-output-hygiene)).

#### What each failure path records

| Path | Span | Counted as a failed run | Log line |
|---|---|---|---|
| Raised before the executor: the request checks, the override policy, a host that cannot be resolved, an inline upload that does not decode | not started | no | none |
| A `DurableTaskFailureException` that the body raises itself: `OnErrorRaiseException` on a command, `Config/Commit` on a session-scoped platform, an error or guard pattern that is too slow in the activity's own match | `Error` | yes | none |
| A failure of a push that was under way, a guard `RequireMatches` that is not met (`VerifyFailed`), a deadline inside a push | `Error` | yes | one (Warning, or Error with the exception for `Unknown`) |
| Any other exception: a Core refusal inside the body (the commit-safety rule, a platform with no save command, a refusal by governance), an invalid request pattern found before the session opens, an error of the device or the transport, the activity timeout | `Error` | yes | one (Warning, or Error with the exception for `Unknown`) |
| A transport failure of `Connection/Test` or `Device/Detect`, returned as `Connected = false` | `Error` | yes | one |
| A probe that Core reports as not connected without an exception | no error status | yes | none |
| A returned rejection: a command with `CommandRejected`, `ParseFailed`, `ParseFailedAfterChange` or `TemplateNotFound`, a push with `ErrorDetected` | no error status | no | none |

A `DurableTaskFailureException` that the operation raised itself answers a malformed or refused request, is
deterministic, and is not an attempt that failed; a failure of a push in progress (a rejected line, a lost prompt) is
logged like any other failed attempt.
