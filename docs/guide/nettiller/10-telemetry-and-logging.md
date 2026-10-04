# NetTiller — Telemetry and logging

## 10. Telemetry and logging

NetTiller publishes through the .NET diagnostics APIs only: instruments on a `System.Diagnostics.Metrics.Meter`, spans
on a `System.Diagnostics.ActivitySource`, and log entries on `Microsoft.Extensions.Logging`. `NetTiller.Core`
references no OpenTelemetry package; the host picks the exporter and subscribes by name. The tables of this section
list every instrument, span, attribute, event, closed tag value, log event id and health option of the source.

| What | Name | Version | Subscribe with |
|---|---|---|---|
| Activity source (spans of the Core client and of the workflow step layer) | `GoldBull.NetTiller` | `V2` | `AddSource(...)` |
| Meter of the Core client and of `NetTiller.Resilience` (all `nettiller.*` instruments) | `GoldBull.NetTiller` | `V2` | `AddMeter(...)` |
| Meter of the workflow step layer (`step.nettiller.*` instruments), with an `IMeterFactory` | `GoldBull.Workflow.Infrastructure` | `V1` | `AddMeter(...)` |
| Same meter without an `IMeterFactory` (the shared `WorkflowInfrastructureMeter`) | `GoldBull.Workflow.Infrastructure` | `V0` | `AddMeter(...)` |
| Root of the logger categories | `GoldBull.NetTiller` | - | log filter prefix |
| Logger category of the workflow step layer | `GoldBull.NetTiller.Workflow.Steps` | - | log filter prefix |

```csharp
// Any SDK that can listen to an ActivitySource and a Meter works; NetTiller needs none of it.
services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME))
    .WithMetrics(metrics => metrics.AddMeter(NetTillerTelemetryNames.METER_NAME, "GoldBull.Workflow.Infrastructure"));
```

`GoldBull.Workflow.Infrastructure` is shared with the other step libraries; the instruments the workflow step layer
records on it are described in [section 10.2](#102-workflow-step-instruments). A host that uses the Core client alone
subscribes to `GoldBull.NetTiller` only. The step layer starts its spans on the same source as the Core client, so one
`AddSource` call covers both. The workflow engine records its own instruments and spans, described in
[`workflow/store-and-observability.md`](../workflow/store-and-observability.md#8-observability); the Durable Task layer over the
same client is a separate document ([`dtfx/index.md`](../dtfx/index.md)) and its instruments are not described here.

**Tag policy.** A metric of `NetTiller.Core` has at most two tag keys, `device.type` and `outcome`; a metric of the
workflow step layer at most three, `device.type`, `operation` and `outcome`; a counter of `NetTiller.Resilience` at most
one, `outcome`. Every value comes from a closed set or from a set bounded by shape and length, and a Core value outside
its set maps to the fixed fallback of the tag (`unknown` or `other` for a device type, `error` for an outcome), so a
free string can never become a series. **Never a tag:** the host, the port, the device name, the user, a command, device
text, a credential domain, the protocol, and every identifier of a session, a workflow instance or an execution. The
host, the port and the session id are attributes of a span only ([section 10.4](#104-tracing)); the protocol is a span
attribute and a log scope value; the workflow instance and execution ids are attributes of the step span only.

**Units.** Durations are in milliseconds (`ms`), not in the seconds of the OpenTelemetry conventions, and the Core
duration histograms carry bucket advice for exporters that honor it ([section 10.1](#101-core-instruments)). The Core
instruments that count sessions, leases and capability failures carry the UCUM annotations `{session}`, `{lease}` and
`{failure}`; the other Core counters have no unit. Each counter of `NetTiller.Resilience` carries an annotation of its
own ([section 10.1](#101-core-instruments)).

**Versioning.** `V2` is the version of the activity source and of the meter. A name, a unit or a tag key in this
section is never reused for something else; a change of meaning is a new version.

**Telemetry never fails an operation.** Whatever a listener, a meter provider or a logger throws is swallowed. A scope
that is disposed without an outcome is recorded as a failed operation with outcome `error`, because an exception that
escaped is the likelier reason. Metrics and the health counters ([section 10.6](#106-health-checks)) are recorded
whether or not anybody listens. A span is created only when a listener is subscribed to the activity source, and its
attributes are set only when that listener asked for data (`IsAllDataRequested`), so an unobserved process pays for
nothing.

**One hub per container.** `AddNetTiller` registers one telemetry hub per service provider (`NetTillerTelemetry`, with
the instruments and the health service behind it). A second `AddNetTiller` call for a keyed credential domain adds
nothing: all domains record on the same instruments, and the credential domain is not a tag. With an `IMeterFactory`
in the container the meter is created through it; without one a process-wide meter of the same name and version is
used.

**For authors of a package.** `NetTillerTelemetry.ActivitySource`, `NetTillerTelemetry.GetMeter(IMeterFactory?)` and
`NetTillerTelemetry.BoundDeviceType(string?)` are public: a package starts its spans on the same source, creates its
instruments on the same meter (so they land next to the engine's), and bounds a device type the way the engine does.
`NetTillerTelemetry.BoundErrorType(NetTillerFailureKind)` bounds an `error.type` value, and the observer of a connect
retry policy counts a repeat with `ConnectRetried(deviceType, failure)` of the hub. A package never tags a metric with a
host, a port, a user, a command or a session identifier. The names, units, tag keys and closed values of the Core
instruments, spans, attributes and events are public constants and sets of `NetTillerTelemetryNames`. A package that logs
keeps its event ids in a block of its own ([section 10.3](#103-logging)).

### 10.1 Core instruments

The Core client creates the sixteen instruments below on the meter `GoldBull.NetTiller`. The first seven rows
describe a call (the connection family `nettiller.session.connect.*` and the operation family `nettiller.command.*`);
the others describe sessions, the session pool ([section 4.7](04c-sessions-and-governance.md#47-connect-retry-and-the-session-pool)), session leases
([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities)) and capability providers.

| Instrument | Type | Unit | Tags | Description |
|---|---|---|---|---|
| `nettiller.session.connect.attempts` | counter | none | `device.type` | Calls that connected a device session; the repeats of one call are counted by nettiller.session.connect.retries. |
| `nettiller.session.connect.failures` | counter | none | `device.type`, `outcome` | Failed device session connection attempts. |
| `nettiller.session.connect.retries` | counter | none | `device.type`, `outcome` | Device session connection attempts that were repeated after a transient failure. |
| `nettiller.session.connect.duration` | histogram | `ms` | `device.type`, `outcome` | Time to open and prepare a device session. |
| `nettiller.command.runs` | counter | none | `device.type` | Device operations run through the client. |
| `nettiller.command.failures` | counter | none | `device.type`, `outcome` | Failed device operations. |
| `nettiller.command.duration` | histogram | `ms` | `device.type`, `outcome` | Duration of a client operation, including the wait for a device slot, the connection, the operation and the close. |
| `nettiller.session.dispose.abandoned` | counter | none | `device.type` | Session closes abandoned because they did not finish within the close timeout. |
| `nettiller.session.active` | up-down counter | `{session}` | `device.type` | Device sessions that are open now. |
| `nettiller.session.pool.hits` | counter | none | `device.type` | Calls that took a session from the session pool. |
| `nettiller.session.pool.misses` | counter | none | `device.type` | Calls that found no usable pooled session and connected anew. |
| `nettiller.session.pool.evictions` | counter | none | `device.type` | Idle pooled sessions the pool closed on its own. |
| `nettiller.session.pool.discards` | counter | none | `device.type` | Sessions a call gave back that the pool closed instead of keeping. |
| `nettiller.lease.held` | up-down counter | `{lease}` | `device.type` | Session leases that callers hold now. |
| `nettiller.lease.lost` | counter | `{lease}` | `device.type` | Session leases the lease coordinator lost while a caller held them. |
| `nettiller.capability.failures` | counter | `{failure}` | `device.type` | Capability providers that failed while a lease asked them for a facility. |

Every Core instrument carries `device.type`; `outcome` is carried by the five instruments that count a failure or
record a duration. The pool counters are zero while the pool is off (`SessionPoolEnabled` is `false`, the default).
`nettiller.session.connect.retries` counts the repeats that a connect retry policy reports through its observer.
`NetTiller.Core` itself makes one attempt to connect, so the counter stays zero unless the credential domain selects a
retry policy that records its repeats: that of `NetTiller.Resilience` (`UseConnectRetryPolicy`, with `MaxAttempts` above
its default of 1, [section 4.7](04c-sessions-and-governance.md#connect-retry)), or a policy of your own whose observer counts them. A policy that
creates no observer emits no retry counter, span event or log message.

| Instrument | Recorded when |
|---|---|
| `nettiller.session.connect.attempts` | the start of a connection attempt |
| `nettiller.session.connect.failures` | the end of a connection attempt with an outcome other than `success` |
| `nettiller.session.connect.retries` | a connect attempt failed with a transient failure, will be repeated and is reported by the observer of the retry policy |
| `nettiller.session.connect.duration` | the end of a connection attempt |
| `nettiller.command.runs` | the start of an operation on an open session |
| `nettiller.command.failures` | the end of an operation on an open session with an outcome other than `success` |
| `nettiller.command.duration` | the end of an operation on an open session |
| `nettiller.session.dispose.abandoned` | a session close that was abandoned because it did not finish within `SessionCloseTimeout` |
| `nettiller.session.active` | a session is open; a session that was open is closed |
| `nettiller.session.pool.hits` | a call took a session from the pool |
| `nettiller.session.pool.misses` | a call found no usable pooled session |
| `nettiller.session.pool.evictions` | the pool closed an idle session on its own |
| `nettiller.session.pool.discards` | a call gave a session back and the pool closed it instead of keeping it |
| `nettiller.lease.held` | a session lease is held by a caller; a session lease that a caller held is disposed |
| `nettiller.lease.lost` | the lease coordinator lost a lease while a caller held it |
| `nettiller.capability.failures` | a capability provider failed while a lease asked it for a facility |

For the command family an "operation" in this table is the whole client call, as the next list defines it, not only the
time a session is held.

**Which client operation records what.**

- **The command family** (`nettiller.command.runs`, `.failures`, `.duration`) is recorded once for every call that
  passes the operation pipeline and is not a probe or an open: `SendCommandAsync`, `SendCommandsAsync`,
  `ExecuteAsync`, `SendConfigAsync`, `GetConfigAsync`, `TransferFileAsync` and `DetectDeviceTypeAsync`. A batch of
  commands is one run. The run is counted when the call enters the operation pipeline (after the request is checked
  and the credentials are resolved) and the duration covers everything the call does until it returns: the operation
  filters ([section 4.8](04c-sessions-and-governance.md#48-operation-filters)), the wait for a device slot, the connect, the operation and the
  close. It is therefore longer than the time a session is held.
- **The connection family** (`nettiller.session.connect.attempts`, `.failures`, `.duration`) is recorded for the
  connecting part of such a call (the wait for the slot and the connect, retries included) as a nested operation, and
  as a whole for `TestConnectionAsync` and `OpenAsync`, which record the connection family only. A call that reuses a
  pooled session connects nothing: it records the command family and `nettiller.session.pool.hits`, and no connection
  family. A call that finds no usable pooled session records `nettiller.session.pool.misses` and then connects.
- **`nettiller.session.connect.attempts` counts connecting calls, not tries.** A connect that is repeated after a
  transient failure ([section 4.7](04c-sessions-and-governance.md#connect-retry)) is one attempt, and each repeat that the retry policy reports adds
  one to `nettiller.session.connect.retries` (with the outcome of the try that failed);
  `nettiller.session.connect.failures` counts a connect that ended in failure after its last try.
- **So a failed connect counts twice**, once in each family and with the same outcome: one run and one failure of
  `nettiller.command.*`, one attempt and one failure of `nettiller.session.connect.*`. A device that stays busy beyond
  `SessionAcquireTimeout` is a failed connect with outcome `busy` (the wait for the slot is part of the connect). An
  operation that fails after the connect succeeded is one failed command and no failed connect.
- **A failure counter counts every outcome but `success`**, `canceled` included. A cancellation is the caller's
  decision; exclude `canceled` from a failure-rate alert where that is what you mean.
- **A request that is refused before it reaches the pipeline** (a missing host, an unregistered device type, a missing
  credential, a command with a line break, a configuration request that the pre-flight refuses) records nothing. A
  refusal by an operation filter is a failed command run whose outcome follows the exception the filter threw (`error`
  for an exception that is not a NetTiller failure), and there is no connect.
- **`nettiller.session.active`** counts open sessions: it goes up when a connect succeeds and down when the session is
  released, idle pooled sessions included, and a file transfer that needs a second connection for its file channel
  counts two. **`nettiller.lease.held`** counts the leases of `OpenAsync` only, from the open until the lease is
  disposed; the one-shot calls hold a lease on the device slot internally, which is not counted here.
  **`nettiller.lease.lost`** is always zero for the in-process lease coordinator, which cannot lose a lease.
- **`nettiller.session.dispose.abandoned`** is recorded once per close of a connection (a session's, or the file
  connection of a transfer) that does not finish within `SessionCloseTimeout` and is abandoned (see
  [section 15](15-known-limitations.md#15-known-limitations-and-leftovers)).
- **Health.** The same calls update the counters of the health snapshot ([section 10.6](#106-health-checks)), so a
  metric and the snapshot cannot disagree.

**Tags.**

| Tag | Instruments that carry it | Values |
|---|---|---|
| `device.type` | all 16 of Core | `unknown` for a blank device type, `other` for a value of another shape, otherwise the device type in lower case |
| `outcome` | 5 of the 16 of Core | one of 16 fixed values; `error` is the fallback |

`device.type` is bounded as follows; the same function bounds the span attribute `goldbull.nettiller.device_type`.

| Device type | Tag value |
|---|---|
| blank or missing | `unknown` |
| at most 32 characters, only `abcdefghijklmnopqrstuvwxyz0123456789_-` (letters of either case are folded to lower case) | the device type, in lower case |
| anything else (longer, or another character) | `other` |

The client refuses a device type that is not registered before any telemetry starts, so for client calls the value is
a registered device type in lower case; `unknown` and `other` are the fallbacks for a package or any other caller that
reports a blank or malformed value.

`outcome` is the exception type of the failure mapped to one of sixteen values:

| Outcome | Produced by | Meaning |
|---|---|---|
| `success` | no exception | A successful call. |
| `canceled` | `OperationCanceledException` | A call that was canceled. |
| `auth` | `DeviceAuthenticationException` | A rejected login. |
| `host_key` | `DeviceHostKeyException` | A rejected host key. |
| `connect_timeout` | `DeviceConnectTimeoutException` | A connection that was not established in time. |
| `connect` | `DeviceConnectionException` | A connection that failed. |
| `busy` | `DeviceBusyException` | A device or slot that was busy. |
| `read_timeout` | `DeviceReadTimeoutException` | A read that timed out. |
| `prompt` | `DevicePromptNotFoundException` | A prompt that was not found. |
| `config` | `DeviceConfigException` | Rejected configuration. |
| `commit_unknown` | `DeviceCommitOutcomeUnknownException` | A commit whose result is not known. |
| `mode` | `DeviceModeException` | A mode change that failed. |
| `unsupported` | `DeviceUnsupportedException` | A request the platform cannot carry out. |
| `transfer` | `DeviceFileTransferException` | A file transfer that failed. |
| `nettiller` | `NetTillerException` | Any other NetTiller failure, for example a read failure that is not a timeout. |
| `error` | any other exception | A failure that is not a NetTiller failure; also the fallback of the outcome tag. |

The duration histograms advise these bucket boundaries to an exporter that honors `InstrumentAdvice`:

| Instruments | Bucket boundaries (ms) |
|---|---|
| `nettiller.session.connect.duration`, `nettiller.command.duration` | 5, 10, 25, 50, 100, 250, 500, 1000, 2500, 5000, 10000, 30000, 60000 |

**Instruments of `NetTiller.Resilience`.** The three connection guards of the package
([section 4.20](04d-governance-packages.md#420-the-connection-guards-of-nettillerresilience)) declare six counters of their own and publish them on
the same meter (`GoldBull.NetTiller`) when the container has the telemetry of `AddNetTiller`. They are not part of the
instrument catalogue of `NetTiller.Core`, and none carries `device.type`, so none names a device or its type.

| Counter | Unit | Tags | Counts |
|---|---|---|---|
| `nettiller.ratelimit.rejected` | `{attempt}` | none | attempts to connect that the token bucket refused |
| `nettiller.circuit.transitions` | `{transition}` | `outcome`: `opened`, `half_opened`, `closed` | transitions of the circuits of the circuit breaker |
| `nettiller.circuit.overflows` | `{device}` | `outcome`: `replaced`, `untracked` | devices that failed to connect and met a full circuit table |
| `nettiller.lockout.locks` | `{lock}` | none | times a pair of a device and credentials reached the refusal limit and was locked |
| `nettiller.lockout.refusals` | `{attempt}` | none | attempts to connect refused because the pair was locked |
| `nettiller.lockout.overflows` | `{pair}` | `outcome`: `replaced`, `untracked` | pairs that their device refused and that met a full lockout table |

- Every refusal of the token bucket (`ratelimit.exhausted`, `ratelimit.saturated` and `ratelimit.failed`) is counted on
  the one untagged counter, so no series tells them apart; the message 14001 says that saturation began.
- `opened` counts a circuit that opens and one that a failed probe opens again (the message 14002 is logged for the
  first only). `half_opened` is counted only when an open circuit admits its probe; a probe that is given back and
  replaced is no transition. `closed` is counted only when a half-open circuit closes; clearing a closed circuit is no
  transition.
- In a full table, `replaced` means that an idle entry made room for the new one, and `untracked` that none could be
  replaced, so the new device or pair is not tracked and is allowed.
- The message for a full table (14001, 14004, 14006) is written once for each episode, not for each attempt. An episode
  ends when a new device or pair is admitted again, so a staggered flood can still write about one warning for each
  slot that comes free.
- A meter listener or a logger that throws never changes the decision of a guard and never loses a change of its state;
  only an `OutOfMemoryException` is not caught. The counters and the messages are separate steps, so a fault of one does
  not take away the other.

The `NetTiller.Governance.*` packages ([section 4.15](04d-governance-packages.md#415-optional-governance-packages)) declare no instrument, log
message or span. A refusal by one of them shows as the `Denied` audit event ([section 10.7](#107-audit-events)) and, when
it happens inside an operation, as its failed span; the state of the hash-chained audit is `IAuditChainStatus`
([section 4.19](04d-governance-packages.md#419-the-hash-chained-audit)).

### 10.2 Workflow step instruments

The workflow step layer (`NetTiller.Workflow.Steps`, [section 11](11-workflow-steps.md#11-workflow-steps)) records its own set of four
instruments for each of the eleven operations below, on the shared workflow infrastructure meter
(`WorkflowInfrastructureMeter` in `GoldBull.Workflow`, named `GoldBull.Workflow.Infrastructure`): version `V1` when
the meter is created through an `IMeterFactory`, `V0` for the shared instance used without one; `V2` is the version of
the step contracts, not of the meter. The other pre-built step libraries of the repository record on the same meter,
and `AddWorkflowObservability` of the workflow API project subscribes to it, but not to `GoldBull.NetTiller`: the
source and the meter of the Core client still need their own `AddSource` and `AddMeter` calls. The instruments are
created once per operation and cached. They have no description, and only the duration has a unit.

| Instrument | Type | Unit | Tags | Description |
|---|---|---|---|---|
| `step.nettiller.<operation>.runs` | counter | none | `device.type`, `operation`, `outcome` | none |
| `step.nettiller.<operation>.failures` | counter | none | `device.type`, `operation`, `outcome` | none |
| `step.nettiller.<operation>.active` | up-down counter | none | `device.type`, `operation` | none |
| `step.nettiller.<operation>.duration` | histogram | `ms` | `device.type`, `operation`, `outcome` | none |

The operation is the value of the `operation` tag and the middle part of the instrument name, for example
`step.nettiller.command.send_batch.runs`:

| Operation | Step | Step version | Can change the device configuration |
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

The tags take these values:

| Tag | Values | Note |
|---|---|---|
| `outcome` | `success`, `failure` | the finer classification is the `[NT:Code]` of the failure |
| `device.type` | blank or missing: `unspecified` | - |
| `device.type` | the value as written, when it has at most 32 characters, all ASCII letters, digits, `_` or `-` (case is not folded) | - |
| `device.type` | `other` for any other value | - |
| `operation` | one of the eleven operations | closed list |

- **A step run records one set of measurements in these instruments** and, inside it, whatever the Core client
  records for the call the step makes ([section 10.1](#101-core-instruments)). The two sets are independent: the
  layer never reads the Core instruments.
- `.active` goes up when the run starts and down when it ends, so it is the number of runs in flight. `.runs` and
  `.duration` are recorded when a run ends, successful or not, and `.failures` is recorded in addition for a run that
  failed. A run that the engine cancels (a lost lease or a worker shutdown) counts as a failure. `outcome` is only
  `success` or `failure`; the finer classification is the `[NT:Code]` of the failure
  ([section 11.4](11-workflow-steps.md#114-failure-taxonomy)).
- A returned result can count as a failure: for `connection.test` and `device.detect` a result with
  `Connected = false` is recorded as `failure`.
- **The device type is bounded differently from Core.** The step metric tag keeps the device type as written (no case
  folding) and uses `unspecified` for a blank one, where the Core instruments fold to lower case and use `unknown`.
  The device type attribute of the step span uses the Core function, so a mixed-case device type is kept as written on
  the step metric and folded to lower case on its span. A request can name any value of the permitted shape while
  overrides are allowed, so the set is bounded by shape and length and not by a fixed list; pin the domain's device
  type with `AllowRequestConnectionOverride = false` ([section 11.6](11-workflow-steps.md#116-request-override-policy)) where that
  matters.
- The workflows emit no metrics, spans or log lines of their own (a workflow body must be replay safe,
  [section 12.2](12-workflows.md#122-replay-safety)); the steps carry the telemetry.

### 10.3 Logging

**Mechanism.** NetTiller logs through source-generated `[LoggerMessage]` methods on an optional `ILogger`. Without
logging services in the container nothing is logged. Every message of `NetTiller.Core`, of the SSH and Telnet packages,
of `NetTiller.Resilience` and of the Cisco and Fortinet driver packages has an explicit event id and an event name, so a
filter or an alert rule can use either. An id is never reused for another message, and an event name belongs to one
message, except `IgnoredFailure`, which `NetTiller.Core` (2005) and the two driver packages (14100, 14200) use for the
same message. The two messages of the workflow step layer have no explicit id: their event names are the names of the
logging methods (`ClassifiedFailure`, `UnclassifiedFailure`) and their ids are generated from those names, so match
them by name, category or text, not by id. The templates are fixed text with named placeholders; the arguments are
enumerations, counts, type names, bounded tag values, and the endpoint where the table below shows a `Host`. No message
with an explicit id takes an exception object; the message that does is the Error line of the workflow step layer. A
client resolved from the container logs under the category of its type (`GoldBull.NetTiller.Core.NetTillerClient`); the
transports, the drivers, the file transfer, the governance controls and the connect retry log through the same logger,
and each guard of `NetTiller.Resilience` logs under the category of its own type. Configure filters on the prefix
`GoldBull.NetTiller`, which also covers the workflow step layer; it logs under `GoldBull.NetTiller.Workflow.Steps`.

While a logger is present, each operation also opens a log scope for its duration with the keys `Operation` (the span
name without `nettiller.`, for example `command` or `config.send`), `DeviceType` and `Protocol` (the value of the
`network.protocol.name` attribute, [section 10.4](#104-tracing)).

Ids are grouped in blocks. `NetTiller.Core` keeps some blocks for itself and sets others aside for packages; a package
reserves the block it logs in.

| Ids | Area | Owner | Ids in use |
|---|---|---|---|
| 1000-1099 | Connection (client level: close, probe) | NetTiller.Core | 1000, 1001 |
| 1100-1199 | Connection (SSH transport), in a row reserved for packages | NetTiller.Protocol.Ssh | 1100, 1101, 1102, 1103, 1104, 1105, 1106, 1107, 1108, 1109, 1110 |
| 1200-1299 | Connection (Telnet transport), in a row reserved for packages | NetTiller.Protocol.Telnet | 1200, 1201, 1202, 1203, 1204, 1205, 1206 |
| 1300-1999 | Connection, reserved for packages | - | none |
| 2000-2999 | Session and I/O (read engine, state machine, drivers, pre-flight) | NetTiller.Core | 2000, 2001, 2002, 2003, 2004, 2005, 2006 |
| 3000-3999 | Configuration and commit | NetTiller.Core | 3000, 3001, 3002, 3003 |
| 4000-4999 | Files | NetTiller.Core | 4000, 4001, 4002 |
| 5000-5999 | Detection and parsing | NetTiller.Core | none |
| 6000-6999 | Leases and pools | NetTiller.Core | 6000, 6001, 6002, 6100, 6101, 6102, 6103 |
| 7000-7999 | Reserved for packages | - | none |
| 8000-8999 | Getters, state and candidates | NetTiller.Core | none |
| 9000-9099 | Telemetry: operation lifecycle | NetTiller.Core | 9000, 9001, 9002 |
| 9100-9199 | Telemetry: session transcript | NetTiller.Core | 9100, 9101, 9102 |
| 9200-9299 | Telemetry: health | NetTiller.Core | none |
| 10000-10999 | Features (feature model and capability providers of a lease) | NetTiller.Core | 10000, 10001, 10002 |
| 11000-11999 | Governance (the block is named "Governance and resilience"; the resilience messages are in 14000-14099) | NetTiller.Core | 11000, 11010, 11020 |
| 12000-12999 | Reserved for packages | - | none |
| 13000-13999 | Management (compliance, rendering, archive), reserved for future plugin families | - | none |
| 14000-14099 | Resilience (connect retry and guards) | NetTiller.Resilience | 14000, 14001, 14002, 14003, 14004, 14005, 14006 |
| 14100-14199 | Drivers (Fortinet) | NetTiller.Drivers.Fortinet | 14100 |
| 14200-14299 | Drivers (Cisco) | NetTiller.Drivers.Cisco | 14200 |

Id 1002 is retired and is not reused.

**Reserving a block.** A package that logs names its block as a `LogEventRange` (area, first id, last id;
[`logging.md`](../logging.md#13-event-id-ranges)) with an owner, the constant that its verbs pass as their owner. Its test
calls `LogEventBlocks.Check(owner, block)` (`GoldBull.NetTiller.Core.Telemetry`), which returns an empty list and reserves
the block, or returns why it refuses it, in fixed text:

- the block shares an id with a block that `NetTiller.Core` keeps for itself (`LogEventBlocks.Core`; the rows that are
  set aside for packages are not among them);
- the block shares an id with a block that was reserved earlier in the same process. Only exactly the same block of the
  same owner is accepted again.

The registry is per process, so the owners of packages agree their blocks out of band. `Check` does not read the ids of a
package: its test checks the log methods against the block with `LogEventRangeValidator.ValidateEventIds`. By
convention a new first-party package takes a block from 14000 to 18999 (a package that has one of the rows set aside
above reserves its block inside that row instead), test packages use 19000 to 19999 and third parties take 20000 and
above; `Check` does not enforce this. The feature verb contract suite of `NetTiller.Testing` checks a block that a verb
set lists ([section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)).

**Log events.** One row per message with an explicit id. `Package` names the assembly that logs it.

| Id | Name | Level | Parameters | Message | Package |
|---|---|---|---|---|---|
| 1000 | `SessionCloseAbandoned` | Warning | `Host`, `Port`, `TimeoutSeconds`, `DeviceType` | `Closing the connection to {Host}:{Port} did not finish within {TimeoutSeconds} seconds and was abandoned; the device slot is released and the rest of the connection is being closed from another thread, but the blocked close keeps a thread. DeviceType={DeviceType}.` | NetTiller.Core |
| 1001 | `ConnectionProbeCompleted` | Information | `DeviceType`, `Connected`, `Outcome` | `Connection probe finished. DeviceType={DeviceType}, Connected={Connected}, Outcome={Outcome}.` | NetTiller.Core |
| 1100 | `SshConnectionOpening` | Debug | `Host`, `Port`, `ViaJumpHost` | `Opening SSH connection to {Host}:{Port}. ViaJumpHost={ViaJumpHost}.` | NetTiller.Protocol.Ssh |
| 1101 | `SshConnectionOpened` | Debug | `Host`, `Port` | `SSH connection to {Host}:{Port} established.` | NetTiller.Protocol.Ssh |
| 1102 | `SshConnectFailed` | Debug | `Host`, `Port`, `Outcome` | `Connecting to {Host}:{Port} failed. Outcome={Outcome}.` | NetTiller.Protocol.Ssh |
| 1103 | `SshHostKeyNotVerified` | Warning | `Host`, `Fingerprint` | `SSH host key for {Host} was accepted without verification. Fingerprint: SHA256:{Fingerprint}.` | NetTiller.Protocol.Ssh |
| 1104 | `SshHostKeyRejected` | Debug | `Endpoint`, `Presented` | `SSH host key verification failed for {Endpoint}. Presented SHA256:{Presented}.` | NetTiller.Protocol.Ssh |
| 1105 | `SshShellClosed` | Debug | `Host`, `Port` | `The shell channel of {Host}:{Port} was closed by the device.` | NetTiller.Protocol.Ssh |
| 1106 | `SshConnectionLost` | Debug | `Host`, `Port`, `Reason` | `The SSH connection to {Host}:{Port} failed and is being closed. Reason={Reason}.` | NetTiller.Protocol.Ssh |
| 1107 | `SshOutputLimitExceeded` | Warning | `Host`, `Port`, `Limit` | `The device {Host}:{Port} sent more than {Limit} characters while nobody was reading; the connection is being closed.` | NetTiller.Protocol.Ssh |
| 1108 | `SshReaderNotStopped` | Warning | `Host`, `Port`, `TimeoutSeconds` | `The reader of the SSH connection to {Host}:{Port} did not stop within {TimeoutSeconds} seconds of the close and is left behind.` | NetTiller.Protocol.Ssh |
| 1109 | `SshChannelRefused` | Debug | `Kind`, `Host`, `Port`, `Budget` | `A {Kind} channel on {Host}:{Port} was refused: all {Budget} channels of the connection are in use.` | NetTiller.Protocol.Ssh |
| 1110 | `SshChannelOverflow` | Warning | `Kind`, `Host`, `Port`, `Limit` | `A {Kind} channel on {Host}:{Port} received more than {Limit} bytes while nobody was reading and was closed.` | NetTiller.Protocol.Ssh |
| 1200 | `TelnetConnectionUsed` | Warning | `Host`, `Port` | `Connecting to {Host}:{Port} over Telnet (cleartext, no host-key pinning, no jump host).` | NetTiller.Protocol.Telnet |
| 1201 | `TelnetConnectFailed` | Debug | `Host`, `Port`, `Outcome` | `Connecting to {Host}:{Port} over Telnet failed. Outcome={Outcome}.` | NetTiller.Protocol.Telnet |
| 1202 | `TelnetConnectionClosed` | Debug | `Host`, `Port`, `Graceful` | `The Telnet connection to {Host}:{Port} was closed by the device. Graceful={Graceful}.` | NetTiller.Protocol.Telnet |
| 1203 | `TelnetOutputLimitExceeded` | Warning | `Host`, `Port`, `Limit` | `The device {Host}:{Port} sent more than {Limit} characters while nobody was reading; the connection is being closed.` | NetTiller.Protocol.Telnet |
| 1204 | `TelnetProtocolViolation` | Warning | `Host`, `Port`, `Violation` | `The device {Host}:{Port} broke a bound of the Telnet parser ({Violation}); the connection is being closed.` | NetTiller.Protocol.Telnet |
| 1205 | `TelnetReceiveLoopNotStopped` | Warning | `Host`, `Port`, `TimeoutSeconds` | `The receive loop of the Telnet connection to {Host}:{Port} did not stop within {TimeoutSeconds} seconds of the close and is left behind.` | NetTiller.Protocol.Telnet |
| 1206 | `TelnetFlowControlTimedOut` | Debug | `Host`, `Port`, `TimeoutSeconds` | `The Telnet device {Host}:{Port} sent XOFF and no XON within {TimeoutSeconds} seconds; writes resume.` | NetTiller.Protocol.Telnet |
| 2000 | `SessionPrepared` | Debug | `DeviceType`, `Driver` | `Device session prepared. DeviceType={DeviceType}, Driver={Driver}.` | NetTiller.Core |
| 2001 | `SessionPoisoned` | Debug | `DeviceType`, `ExceptionType` | `The session is poisoned: the state of the shell is not known after a cancelled or failed operation. DeviceType={DeviceType}, Error={ExceptionType}.` | NetTiller.Core |
| 2002 | `CleanupSkipped` | Debug | `DeviceType` | `The driver cleanup was skipped because the state of the shell is unknown after a cancelled or failed operation. DeviceType={DeviceType}.` | NetTiller.Core |
| 2003 | `CleanupFailed` | Debug | `DeviceType`, `ExceptionType` | `Driver cleanup failed during session disposal and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.` | NetTiller.Core |
| 2004 | `TransportCloseFailed` | Debug | `DeviceType`, `ExceptionType` | `Closing the transport failed during session disposal and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.` | NetTiller.Core |
| 2005 | `IgnoredFailure` | Debug | `DeviceType`, `ExceptionType` | `A best-effort operation failed and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.` | NetTiller.Core |
| 2006 | `OperationIgnoredClose` | Warning | `SessionId`, `DeviceType` | `A session was closed while an operation was still running, and the operation did not stop when it was cancelled, so the transport was aborted and the cleanup did not run: settings of the device that the cleanup restores may not have been restored. SessionId={SessionId}, DeviceType={DeviceType}.` | NetTiller.Core |
| 3000 | `ConfigErrorDetected` | Debug | `CommandNumber`, `DeviceType` | `The device rejected configuration command number {CommandNumber}. DeviceType={DeviceType}.` | NetTiller.Core |
| 3001 | `CandidateNotClean` | Debug | `DeviceType` | `The candidate configuration already holds uncommitted changes, so the configuration send was refused before any line was written. DeviceType={DeviceType}.` | NetTiller.Core |
| 3002 | `CandidateDiscarded` | Debug | `DeviceType`, `Confirmed` | `Discarded the candidate configuration after a failed send. DeviceType={DeviceType}, Confirmed={Confirmed}.` | NetTiller.Core |
| 3003 | `CandidateDiscardFailed` | Debug | `DeviceType`, `ExceptionType` | `Discarding the candidate configuration after a failed send failed, so the state of the candidate is not known. DeviceType={DeviceType}, Error={ExceptionType}.` | NetTiller.Core |
| 4000 | `FilePermissionsNotCopied` | Warning | `DeviceType`, `Outcome` | `The permissions of the replaced file were not copied to the uploaded file. DeviceType={DeviceType}, Outcome={Outcome}.` | NetTiller.Core |
| 4001 | `FileSecondConnectionNotCounted` | Debug | `Limit`, `Host`, `Port` | `A file transfer holds two connections to the device (the shell and the file connection) but MaxConcurrentSessionsPerDevice is {Limit}: the second connection is not counted. Host={Host}, Port={Port}.` | NetTiller.Core |
| 4002 | `FileSecondSessionFallback` | Warning |  | `A file transfer opened a second full session for its file channel, because the session factory in use cannot open a connection without a shell. A device that accepts one channel per connection can refuse the file channel on it. Use the default session factory for such devices. This is logged once per client.` | NetTiller.Core |
| 6000 | `PooledSessionEvicted` | Debug | `DeviceType`, `Reason` | `A pooled session was closed. DeviceType={DeviceType}, Reason={Reason}.` | NetTiller.Core |
| 6001 | `PooledSessionDiscarded` | Debug | `DeviceType` | `A session that a call gave back was closed instead of pooled. DeviceType={DeviceType}.` | NetTiller.Core |
| 6002 | `PooledSessionSweepFailed` | Warning | `ExceptionType` | `A sweep of the session pool failed. ExceptionType={ExceptionType}.` | NetTiller.Core |
| 6100 | `DeviceLeaseLost` | Warning | `DeviceType` | `A device lease was lost while a caller held it, so its connection was cut. DeviceType={DeviceType}.` | NetTiller.Core |
| 6101 | `LeaseStoreUnavailable` | Warning | `Policy`, `ExceptionType` | `The lease store could not be reached. Policy={Policy}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 6102 | `LeaseRenewalFailed` | Warning | `Policy`, `ExceptionType` | `A renewal of a device lease failed. Policy={Policy}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 6103 | `LeaseReleaseFailed` | Warning | `ExceptionType` | `The release of a device lease failed, so its slots lapse by their time-to-live. ExceptionType={ExceptionType}.` | NetTiller.Core |
| 9000 | `OperationStarted` | Debug | `Operation`, `Host`, `Port`, `DeviceType` | `Operation {Operation} on {Host}:{Port} started. DeviceType={DeviceType}.` | NetTiller.Core |
| 9001 | `OperationCompleted` | Debug | `Operation`, `Host`, `Port`, `DeviceType`, `ElapsedMs` | `Operation {Operation} on {Host}:{Port} completed. DeviceType={DeviceType}, ElapsedMs={ElapsedMs}.` | NetTiller.Core |
| 9002 | `OperationFailed` | Debug | `Operation`, `Host`, `Port`, `DeviceType`, `Outcome`, `FailureKind`, `Retriable`, `StateImpact`, `ExceptionType`, `ElapsedMs`, `Reason` | `Operation {Operation} on {Host}:{Port} failed. DeviceType={DeviceType}, Outcome={Outcome}, FailureKind={FailureKind}, Retriable={Retriable}, StateImpact={StateImpact}, ExceptionType={ExceptionType}, ElapsedMs={ElapsedMs}. {Reason}` | NetTiller.Core |
| 9100 | `TranscriptUnavailable` | Warning | `SessionId`, `Cause`, `ExceptionType` | `The session transcript could not be written and is disabled for this session. SessionId={SessionId}, Cause={Cause}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 9101 | `TranscriptLimitReached` | Information | `SessionId`, `MaxBytes`, `Segments` | `The session transcript reached its size limit; later entries are dropped. SessionId={SessionId}, MaxBytes={MaxBytes}, Segments={Segments}.` | NetTiller.Core |
| 9102 | `TranscriptFileCreated` | Debug | `SessionId`, `Segment` | `A session transcript file was created. SessionId={SessionId}, Segment={Segment}.` | NetTiller.Core |
| 10000 | `CapabilityProviderFailed` | Warning | `DeviceType`, `ExceptionType` | `A capability provider failed. DeviceType={DeviceType}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 10001 | `FacilityDisposeFailed` | Warning | `DeviceType`, `ExceptionType` | `A facility of a device lease could not be disposed. DeviceType={DeviceType}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 10002 | `FeaturesInForce` | Information | `FeatureCount`, `SeamCount`, `InformationCount`, `ProblemCount` | `NetTiller started with its features in force. FeatureCount={FeatureCount}, SeamCount={SeamCount}, InformationCount={InformationCount}, ProblemCount={ProblemCount}.` | NetTiller.Core |
| 11000 | `AuditSinkFailed` | Warning | `ExceptionType` | `An audit sink failed and its event was dropped. ExceptionType={ExceptionType}.` | NetTiller.Core |
| 11010 | `ConnectionGuardObserveFailed` | Warning | `ExceptionType` | `A connection guard failed to record the outcome of an attempt, and the attempt went on. ExceptionType={ExceptionType}.` | NetTiller.Core |
| 11020 | `GovernanceCallTimedOut` | Warning | `Component`, `TimeoutMilliseconds` | `A governance call did not answer within its time bound, was abandoned, and the call it judged was refused. Component={Component}, TimeoutMilliseconds={TimeoutMilliseconds}.` | NetTiller.Core |
| 14000 | `ConnectRetrying` | Debug | `DeviceType`, `Attempt`, `MaxAttempts`, `DelayMs`, `ErrorType` | `The connect step failed and will be repeated. DeviceType={DeviceType}, Attempt={Attempt}, MaxAttempts={MaxAttempts}, DelayMs={DelayMs}, ErrorType={ErrorType}.` | NetTiller.Resilience |
| 14001 | `TokenBucketSaturated` | Warning | `Capacity` | `The token bucket table is full of buckets in use, so attempts for devices without a bucket are refused until one is free. Capacity={Capacity}.` | NetTiller.Resilience |
| 14002 | `CircuitOpened` | Warning | `FailureThreshold`, `CooldownMs` | `A circuit opened after repeated connect failures, so connects to that device are refused for the cooldown. FailureThreshold={FailureThreshold}, CooldownMs={CooldownMs}.` | NetTiller.Resilience |
| 14003 | `CircuitClosed` | Information |  | `A circuit closed: a device that had failed to connect answered again.` | NetTiller.Resilience |
| 14004 | `CircuitUntracked` | Warning | `Capacity` | `The circuit table is full and no circuit could be replaced, so a device that failed to connect is not tracked and is allowed. Capacity={Capacity}.` | NetTiller.Resilience |
| 14005 | `LockoutLocked` | Warning | `MaxRefusals`, `CooldownMs` | `A pair of a device and credentials reached the refusal limit and is locked for the cooldown. MaxRefusals={MaxRefusals}, CooldownMs={CooldownMs}.` | NetTiller.Resilience |
| 14006 | `LockoutUntracked` | Warning | `Capacity` | `The lockout table is full and no entry could be replaced, so a refusal by a device is not counted and its device is allowed. Capacity={Capacity}.` | NetTiller.Resilience |
| 14100 | `IgnoredFailure` | Debug | `DeviceType`, `ExceptionType` | `A best-effort operation failed and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.` | NetTiller.Drivers.Fortinet |
| 14200 | `IgnoredFailure` | Debug | `DeviceType`, `ExceptionType` | `A best-effort operation failed and was ignored. DeviceType={DeviceType}, Error={ExceptionType}.` | NetTiller.Drivers.Cisco |

Enumeration-typed parameters print the member name:

| Id | Event | Parameter | Values |
|---|---|---|---|
| 1204 | `TelnetProtocolViolation` | `Violation` | `None`, `SubnegotiationTooLong`, `TooManyNegotiations` |
| 4000 | `FilePermissionsNotCopied` | `Outcome` | `Unknown`, `Default`, `Copied`, `Restricted`, `Failed` |
| 6000 | `PooledSessionEvicted` | `Reason` | `IdleTimeout`, `Lifetime`, `Closed`, `Capacity`, `DeviceSlot`, `Disposed`, `HealthCheck` |
| 6101, 6102 | `LeaseStoreUnavailable`, `LeaseRenewalFailed` | `Policy` | `FailClosed`, `FailOpen` |
| 9002 | `OperationFailed` | `FailureKind` | `Unknown`, `ConnectFailed`, `ConnectTimeout`, `AuthenticationFailed`, `HostKeyRejected`, `ReadFailed`, `ReadTimeout`, `OutputLimitExceeded`, `PromptNotFound`, `ModeChangeFailed`, `ConfigRejected`, `CommitOutcomeUnknown`, `DeviceBusy`, `Unsupported`, `FileTransferFailed`, `LeaseStoreUnavailable`, `LockoutGuard` |
| 9002 | `OperationFailed` | `StateImpact` | `None`, `Unknown`, `Changed` |
| 9100 | `TranscriptUnavailable` | `Cause` | `Directory`, `Open`, `Write`, `Close` |

The `Component` of 11020 is `gate` or `guard`, and the `ErrorType` of 14000 is an `error.type` value of
[section 10.4](#104-tracing).

**The workflow step layer** writes exactly one line per failed attempt, and nothing else:

| Message | Level | Parameters | Template | Exception object | Package |
|---|---|---|---|---|---|
| `ClassifiedFailure` | Warning | `operation`, `code`, `deviceType`, `device`, `exceptionType` | `NetTiller step {operation} failed. Code={code}, DeviceType={deviceType}, Device={device}, Error={exceptionType}.` | no | NetTiller.Workflow.Steps |
| `UnclassifiedFailure` | Error | `operation`, `code`, `deviceType`, `device` | `NetTiller step {operation} failed with an unclassified error. Code={code}, DeviceType={deviceType}, Device={device}.` | yes | NetTiller.Workflow.Steps |

`Device` is `host:port` of the device the step addressed, or `unspecified` when the call site did not pass a target. A
classified failure (every `[NT:Code]` mapping except `Unknown` and `UnknownAfterChange`) is a Warning without an exception object or a stack
trace; an unclassified failure is a defect and is logged at Error with its exception, which is first exchanged for a
stand-in when it comes from the SSH stack or a socket, or when its text holds a configured secret. A
`StepFailureException` that the step raised itself (request validation, policy) answers a malformed request, is
deterministic, and is not logged; a failure of a push in progress (a rejected line, a lost prompt) is logged like any
other failed attempt.

**Level policy.**

| Level | Events |
|---|---|
| Error | `UnclassifiedFailure` (no id) |
| Warning | 1000, 1103, 1107, 1108, 1110, 1200, 1203, 1204, 1205, 2006, 4000, 4002, 6002, 6100, 6101, 6102, 6103, 9100, 10000, 10001, 11000, 11010, 11020, 14001, 14002, 14004, 14005, 14006, `ClassifiedFailure` (no id) |
| Information | 1001, 9101, 10002, 14003 |
| Debug | 1100, 1101, 1102, 1104, 1105, 1106, 1109, 1201, 1202, 1206, 2000, 2001, 2002, 2003, 2004, 2005, 3000, 3001, 3002, 3003, 4001, 6000, 6001, 9000, 9001, 9002, 9102, 14000, 14100, 14200 |

- **A failure that is thrown to the caller is logged once, at Debug** (event 9002, with the outcome, the failure kind,
  whether repeating can succeed, the state impact, the sanitized type name and the fixed message of a NetTiller
  failure). The caller owns reporting it, so a **standalone consumer sees nothing above Debug for a failed operation**
  unless it logs the exception it catches. In a workflow worker the step layer adds the single Warning (or Error) line
  above.
- **Information** is the result of a connection probe (1001), the size limit of a transcript (9101), the features in
  force at start-up (10002) and a circuit that closed (14003).
- **Warning** is a condition an operator acts on: an abandoned close (1000), a host key accepted without verification
  (1103, `HostKeyVerification = AcceptAny`), Telnet used (1200), an output flood or a protocol violation (1107, 1110,
  1203, 1204), a reader or receive loop left behind (1108, 1205), file permissions that could not be carried over
  (4000), a file transfer that fell back to a second full session (4002), a session pool sweep that failed (6002), a
  lease lost (6100), a lease store that could not be reached or whose renewal or release failed (6101, 6102, 6103), a transcript that could not be kept (9100), a capability provider or a facility that failed (10000, 10001), an audit sink that failed (11000), a connection guard that failed to learn how an attempt ended (11010), a gate or guard that did not answer in time (11020), and a guard of `NetTiller.Resilience` whose table is full (14001, 14004, 14006), whose circuit opened (14002) or that locked a pair (14005).
- **Debug** is everything else, including the start and the end of every operation (9000, 9001), the connect repeats
  (14000), the closes of the session pool and the ignored best-effort failures (2005, 14100, 14200).

**What is never logged.** A command, a configuration line, device output, a banner, a prompt, a credential, the text
of an exception that NetTiller did not raise itself, and a local or remote file path. Source scans in the test suite
(`NetTillerLogHygieneTests`) hold the messages of `NetTiller.Core` to this: every parameter at Information or above is
an enumeration, a number, a boolean, a GUID or one of the bounded strings (`deviceType`, `outcome`, `operation`,
`exceptionType`, `protocol`, `cause`, and the `component` of 11020); no parameter is named like a secret; and no code
logs through the `ILogger` extension methods.

**Where a host name does appear.** In `NetTiller.Core`, no message at Information or above names the host; the one
exception is the Warning of an abandoned close (1000), which names the endpoint because an operator has no other way
to find the device whose close hung (the endpoint is configuration, not device text). **This rule covers the
`NetTiller.Core` assembly only.** The SSH and Telnet packages name the endpoint in their Warnings (1107, 1108, 1110,
1200, 1203, 1204, 1205; 1103 names the host and the SHA-256 fingerprint of the key it accepted), the workflow step
layer names `host:port` in its Warning, and at Debug the lifecycle lines (9000 to 9002) and event 4001 carry host and
port. The messages of `NetTiller.Resilience` and of the driver packages carry no host. Treat the log as carrying
endpoints, and never device text or credentials.

**The sanitizer.** A failure reaches a log, a span or a transcript only as a type name or through
`DeviceExceptionSanitizer`, never as the exception object. `Describe(Exception)` returns a `DeviceFailureDiagnostic`:
the type name of the outermost exception, the type names of the chain, whether the chain is cut short, whether it is a
cancellation, the classification of the first NetTiller failure in the chain (`FailureKind`, `IsRetriable`,
`StateImpact`; `Unknown`, not retriable and `Unknown` impact when there is none) and the message of that failure.
`ForLog(Exception)` returns the exception itself only when the whole chain consists of `NetTillerException` types
defined in `NetTiller.Core`, whose messages are fixed text; otherwise it returns a stand-in whose message is the one
line of the diagnostic, with no inner exception and no data, and the stack trace of the original (a stack trace names
code, not data). The rules, as an allow-list:

- The message of an exception is trusted only when it is a `NetTillerException` of `NetTiller.Core`. Every other
  exception (an SSH library, a socket, a parser, a `NetTillerException` subclass written by a package or an application)
  is reported by its type name alone; a `SocketException` also by its `SocketError` name. A package subclass still
  gives its classification, not its message.
- `Exception.Data` is never read, and a property that throws is caught.
- Limits:

| Limit | Value | Meaning |
|---|---|---|
| exceptions inspected per chain | 64 | a longer or cyclic chain is cut off and reported as truncated |
| type names listed | 16 | outermost first; more are reported as truncated |
| longest type name | 96 | characters; characters other than ASCII letters, digits, `_`, `` ` ``, `+` and `.` become `_` |
| longest message | 256 | characters, on one line (control characters and line separators become one space); only the message of a NetTiller exception defined in `NetTiller.Core` |

**Reading the failure of a call.** `DeviceFailureDiagnostic.ToString()` is one line: the type name, then
`[FailureKind, retriable=..., impact=...]` for a NetTiller failure (or `[canceled]`), then `: message` when the message
is trusted, then `; chain: A > B` when the chain has more than one exception. A transcript's `error` event holds
exactly that line.

### 10.4 Tracing

Spans are `System.Diagnostics.Activity` instances started from `NetTillerTelemetry.ActivitySource` (name
`GoldBull.NetTiller`, version `V2`). A span is a child of `Activity.Current` at the moment the call starts, so
NetTiller spans join the trace of the caller: an ASP.NET Core request, or the span of the workflow step that makes the
call (otherwise the span of the caller, or none). NetTiller sends no trace context to a device.

| Span | Kind | Started for | Instruments it records | Description |
|---|---|---|---|---|
| `nettiller.connect` | client | `TestConnectionAsync`, `OpenAsync` and, nested, the connect step of every call that opens a session | `nettiller.session.connect.*` | Opening a device session, or probing a connection. |
| `nettiller.command` | client | `SendCommandAsync`, `SendCommandsAsync`, `ExecuteAsync` | `nettiller.command.*` | Sending a command, or a batch of commands, on a session. |
| `nettiller.config.send` | client | `SendConfigAsync` | `nettiller.command.*` | Sending configuration lines. |
| `nettiller.config.get` | client | `GetConfigAsync` | `nettiller.command.*` | Retrieving a configuration. |
| `nettiller.file.transfer` | client | `TransferFileAsync` | `nettiller.command.*` | Transferring a file to or from a device. |
| `nettiller.detect` | client | `DetectDeviceTypeAsync` | `nettiller.command.*` | Detecting the device type of a device. |

A commit has no span of its own: a commit that `SendConfigAsync` requests (`CommitAfter`) runs inside the
`nettiller.config.send` span, and one that a caller sends on a session inside `ExecuteAsync` runs inside the
`nettiller.command` span.

**Structure of one call.** The telemetry filter is the outermost operation filter, so the operation span covers the
other filters, the wait for the slot, the connect, the operation and the close, and it also records a refusal by a
filter. The connect is a nested span:

```
nettiller.step.config.commit       internal   NetTiller.Workflow.Steps, only when the call comes from a step
  nettiller.config.send            client     the whole call
    nettiller.connect              client     slot wait + connect (and its repeats); none for a pooled hit
```

`TestConnectionAsync` and `OpenAsync` are a single `nettiller.connect` span with nothing nested. A call with a
`SendCommandsAsync` batch is one `nettiller.command` span. A request refused before the pipeline starts no span.

**Attributes.** Set only when the listener asked for data:

| Attribute | Set | Values | Description |
|---|---|---|---|
| `server.address` | span start (when the host is known) | unbounded (never a tag) | Host of the device (a stable OpenTelemetry convention). Spans only, never a tag of a metric. |
| `server.port` | span start (when the port is known) | unbounded (never a tag) | Port of the device (a stable OpenTelemetry convention). Spans only, never a tag of a metric. |
| `network.transport` | span start | `tcp` | Transport protocol, always `tcp` (a stable OpenTelemetry convention). |
| `network.protocol.name` | span start | a protocol key or `other` | Application protocol: the `TelemetryName` of the `TransportDescriptor` of the credential domain (a stable OpenTelemetry convention). |
| `goldbull.nettiller.device_type` | span start | bounded device type | Device type, with the same values as `device.type`. |
| `goldbull.nettiller.session.id` | after the session opens (when the session keeps a transcript) | unbounded (never a tag) | Identifier of the session (a version 7 GUID in the `N` format), set on the connect span of a session that keeps a transcript; it names the transcript. Spans only, never a tag of a metric. |
| `goldbull.nettiller.outcome` | span end (success and failure) | the 16 `outcome` values | Outcome, with the same values as `outcome`. |
| `error.type` | span end, on failure only | the 19 `error.type` values | Category of a failure: one of the `error.type` values (a stable OpenTelemetry convention). Present only on a failed span. |

- `server.address`, `server.port` and `goldbull.nettiller.session.id` are unbounded and exist on spans only; a test
  scans the source so that they are set in one place and can never become a metric tag.
- `goldbull.nettiller.session.id` is set on the connect span of a session that keeps a transcript, once the session is
  open; it is the `sessionId` of the transcript header and the identifier in the file name
  ([section 10.5](#105-session-transcripts)). It is set on the nested connect span of command, configuration,
  retrieval, detection and `ExecuteAsync` calls; the connect span of a probe, an open and a file transfer does not
  carry it.
- `goldbull.nettiller.outcome` is on every span that ended; `error.type` only on a failed one.
- `network.protocol.name` is bounded by the grammar of a protocol key (1 to 32 lower-case ASCII letters, digits or
  hyphens, starting with a letter). A protocol package declares its own value (the SSH and Telnet packages use `ssh` and
  `telnet`), and a descriptor that declares none reads `other`. It is a span attribute and a log scope value, never a
  metric tag. `network.transport` is always `tcp`.

**Failure.** A failed span has the status `Error` whose description is the bounded `error.type` value, the attributes
`goldbull.nettiller.outcome` and `error.type`, and one `exception` event. The message, the stack trace, a command,
output and a credential are never recorded. A successful span keeps the unset status. `error.type` is one of nineteen
values: one for each `NetTillerFailureKind` (seventeen), `canceled`, and `_OTHER` (a failure that is not a NetTiller failure).

| `error.type` | Failure |
|---|---|
| `unknown` | `NetTillerFailureKind.Unknown` |
| `connect_failed` | `NetTillerFailureKind.ConnectFailed` |
| `connect_timeout` | `NetTillerFailureKind.ConnectTimeout` |
| `authentication_failed` | `NetTillerFailureKind.AuthenticationFailed` |
| `host_key_rejected` | `NetTillerFailureKind.HostKeyRejected` |
| `read_failed` | `NetTillerFailureKind.ReadFailed` |
| `read_timeout` | `NetTillerFailureKind.ReadTimeout` |
| `output_limit_exceeded` | `NetTillerFailureKind.OutputLimitExceeded` |
| `prompt_not_found` | `NetTillerFailureKind.PromptNotFound` |
| `mode_change_failed` | `NetTillerFailureKind.ModeChangeFailed` |
| `config_rejected` | `NetTillerFailureKind.ConfigRejected` |
| `commit_outcome_unknown` | `NetTillerFailureKind.CommitOutcomeUnknown` |
| `device_busy` | `NetTillerFailureKind.DeviceBusy` |
| `unsupported` | `NetTillerFailureKind.Unsupported` |
| `file_transfer_failed` | `NetTillerFailureKind.FileTransferFailed` |
| `lease_store_unavailable` | `NetTillerFailureKind.LeaseStoreUnavailable` (the lease store could not be reached) |
| `lockout_guard` | `NetTillerFailureKind.LockoutGuard` (a connection guard refused the attempt to protect the account from a lockout). The `outcome` of such a failure stays `auth`, because the exception is a `DeviceAuthenticationException` |
| `canceled` | a canceled operation (`OperationCanceledException`) |
| `_OTHER` | a failure that is not a NetTiller failure; also the fallback of the attribute |

**Events.**

| Event | Attributes | When |
|---|---|---|
| `exception` | `exception.type` | A failed span: the sanitized type name of the failure. |
| `nettiller.connect.retry` | `error.type`, `goldbull.nettiller.retry.attempt`, `goldbull.nettiller.retry.delay_ms` | A connect span: the connect step failed with a transient failure and will be repeated after a wait. Recorded by the observer of the retry policy. |

| Attribute | Description |
|---|---|
| `exception.type` | Sanitized type name on `exception` (a stable OpenTelemetry convention). The message and the stack trace are never recorded. |
| `goldbull.nettiller.retry.attempt` | Number of the attempt that failed, from 1, on `nettiller.connect.retry`. |
| `goldbull.nettiller.retry.delay_ms` | Wait before the next attempt, in milliseconds, on `nettiller.connect.retry`. |

`NetTiller.Core` makes one attempt to connect, so a span has these events only when a retry policy records them
([section 4.7](04c-sessions-and-governance.md#connect-retry)). With the policy of `NetTiller.Resilience` a connect span carries at most
`ConnectRetryOptions.MaxAttempts - 1` (at most 7) `nettiller.connect.retry` events, one per repeat of the connect step,
on the connect span of the call, and on the span that is current for a probe. A policy that creates no observer records
none.

**The step span of the workflow layer.** Every step body runs inside a span named `nettiller.step.<operation>` (kind
`Internal`) started from the same source, so a host that subscribes to the source sees the step as the parent of the
Core spans of the call it makes. A failure sets the status to `Error` with no description and `error.type` to the
`[NT:Code]` of the failure; no message, command, output or secret is recorded. A step that the engine cancels (a lost
lease or a worker shutdown) ends with the status `Error`, the description `The step was canceled by the engine.` and
no `error.type`. The workflow instance and execution ids are copied from the span that is current when the step
starts (the engine's step span) as attributes; they are unbounded, so they are never tags.

| Span or attribute | Kind | Name | Value |
|---|---|---|---|
| `nettiller.step.<operation>` | internal | - | one of the eleven operations; parent is the current span (the engine's step span when a listener is subscribed to it) |
| attribute | - | `goldbull.nettiller.step.name` | the name of the step, for example `NetTiller/Config/Send` |
| attribute | - | `goldbull.nettiller.step.version` | the version of the step |
| attribute | - | `goldbull.nettiller.operation` | the operation |
| attribute | - | `workflow.instance_id` | copied from the parent span when it carries one: the instance id of the workflow (span only, unbounded) |
| attribute | - | `workflow.execution_id` | copied from the parent span when it carries one: the execution id of the workflow (span only, unbounded) |
| attribute | - | `goldbull.nettiller.device_type` | the device type bounded as the Core client bounds it (`unknown` for blank, lower case, `other` for another shape) |
| attribute on failure | - | `error.type` | the `[NT:Code]` of the failure when it is a known error code, else `other`; the status is `Error` without a description |

**Cardinality.** The names of spans and events are fixed strings. Attribute values are bounded (a closed set, a
device type bounded as above, or a protocol key bounded by its grammar) except the three unbounded span attributes and
the two workflow ids, which are not metric tags. A status description is always the bounded `error.type`, apart from the cancellation by the engine
described above.

### 10.5 Session transcripts

A transcript is the record of what a session read from the device and, for a few events, wrote to it, kept for audit
and for post-mortems. It is off unless you switch it on.

**Switch.**

- **With the DI client:** set `NetTillerOptions.SessionLogDirectory` to an absolute directory. The client creates one
  `FileSessionTranscriptSink` for its credential domain and hands it to every session it opens (the sink is a default group
  of the domain, below). The sink uses the
  default limits below; they are not configurable through `NetTillerOptions`. Unset means off. A blank value, a value
  with a NUL character and a relative path are refused by option validation
  (`SessionLogDirectory must not be blank; leave it unset to disable session logs.` and
  `SessionLogDirectory must be an absolute directory path.`). The directory is created when the first entry is
  written, and NetTiller never cleans it: rotate and expire the files with the tools of the host. Give it a directory
  that only trusted principals can write.
- **With a session you open yourself** ([section 4.1](04a-client-and-sessions.md#41-client-api-versus-session-api)): set
  `DeviceConnectionOptions.TranscriptSink` to a `FileSessionTranscriptSink` constructed with a
  `SessionTranscriptFileOptions` (the limits are options of the sink), or to your own `ISessionTranscriptSink`.
  `DeviceConnectionOptions.TranscriptWriter` takes a `TextWriter` instead: it receives the text of the read and write
  entries only (no offsets, no `close` or `error` events) and is flushed after every entry; it cannot be combined with
  a sink (`Set either TranscriptWriter or TranscriptSink, not both.`). A sink you give to `DeviceConnectionOptions` reaches that
  session only; to give a sink to the sessions of the DI client, register it with `AddTranscriptSink` (**Sinks of
  packages**, below).
- **Not together with redacted output.** A transcript records the device text as the device printed it, so
  `NetTillerOptions.RedactCommandOutput` cannot be combined with a recording. With a `SessionLogDirectory` the options
  fail their validation, a client that has a transcript sink cannot be built, and a session that a session factory
  returns to a redacting client with a recording attached is closed. The text is fixed:

  > NetTillerOptions.RedactCommandOutput cannot be used together with a recording of the sessions
  > (NetTillerOptions.SessionLogDirectory, a transcript sink, or DeviceConnectionOptions.TranscriptWriter or TranscriptSink):
  > a recording receives the device text as the device printed it. Turn one of the two off.

  The recording of `NetTiller.Testing` (below) refuses the connections of such a domain with a text of its own.
- **Recording for tests.** `ConfigureDecorators(d => d.AddRecording())` of `NetTiller.Testing` writes a transcript of its
  own for each connection, in the same format, to the `recordings` folder of the domain's `SessionLogDirectory`
  ([section 13.11](13-testing-your-app.md#1311-recording-and-replaying-a-session)). It always records the writes. It masks at record time with
  the secrets of the request, of the options of the domain and of the domain's `ISecretsContributor` registrations (the
  enable secret of a per-target credential is not visible to it). A text in which a secret would survive fails the write
  or read with a `DeviceUnsupportedException` (*The recording was refused: a secret of the connection would have been
  written to it.*), and a domain without the directory refuses its connections (*The recording has no directory to
  write to: set SessionLogDirectory for the credential domain.*).

| Option | Default | Range | Meaning |
|---|---|---|---|
| `Directory` | required | an absolute path | directory that receives the files; created when the first entry is written |
| `MaxFileBytes` | 4194304 (4 MiB) | 4096 to 1073741824 (1 GiB) | largest size of one file |
| `MaxFilesPerSession` | 4 | 1 to 64 | most files one session writes |
| `MaxEntryChars` | 16384 (16 Ki) | 16 to 1048576 (1 Mi) | most characters of the text of one entry; longer text is cut |

**Sinks of packages.** A package, or the host, gives the DI client a sink of its own with `AddTranscriptSink<T>()` or
`AddTranscriptSink(sink)` on the builder (`GoldBull.NetTiller.Core.Telemetry`). The sink is a singleton, receives the
transcript of every session the client opens, and gets the text already scrubbed of the secrets of the session
(**Masking**, below), like the file sink (the contract is `ISessionTranscriptSink`; see the last paragraphs of this section).

- **Domains.** A keyed builder registers the sink for its own credential domain; the default builder registers it for
  every domain, the way structured parsers are. The client of a keyed domain writes to the sinks of the default builder
  first and then to those of its own key.
- **One sink of each type.** A domain keeps one sink of each type, whether it was added as a type or as an instance, and
  adding the same type again from the same or another builder changes nothing. So a verb that is called from the builder of
  each domain and creates its sink anew each time writes one transcript. To record to two places with one class, give each
  place a class of its own.
- **The file sink is a default group.** `AddNetTiller` puts it in force for each credential domain
  (`AddFileTranscriptSink()` on `IObservabilityBuilder`; the catalog lists the seam `transcript-sink` with the key
  `file-transcript-sink`), whether or not the options name a directory: the sink is made from the options of the domain
  when the client is made and writes only when they name one. It is not an `ISessionTranscriptSink` registration, so
  `RemoveTranscriptSink` of the type `FileSessionTranscriptSink` removes a sink that a package registered with a directory of
  its own and never this one. `RemoveFileTranscriptSink()` on the builder of a domain, or `RemoveDefaults()`, takes it out for
  that domain only, and a directory that the options of the domain still name then fails their validation
  ([default groups](02-projects-and-packages.md#default-groups), [section 16.1](16-troubleshooting.md#161-registration-and-options-validation)).
- **Nothing registered** leaves the client as it was: no transcript, or the files of `SessionLogDirectory`.
- **One sink** is handed to the sessions as it is and keeps the contract of a sink of a session (**Failure semantics**,
  below): a sink that throws or answers too late ends the session once with the fixed failure.
- **Several sinks**, or a sink and a `SessionLogDirectory`, are handed over as one composite, in registration order: the
  sinks of the default builder, then those of the key, then the file sink of the directory. The file sink is a member, so a
  package sink never turns the files off, and a `FileSessionTranscriptSink` that a package registers for another directory
  is not taken for a duplicate of the one the options name.
- **The composite is concurrent and bounded.** It opens, appends to and disposes its members at once, so the waits do
  not add up, and it waits for a member at most nine tenths of `SessionCloseTimeout` for each call, so it answers before
  the session would give up on it. Every member sees the entries in the same order. When the caller cancels the open, the
  transcripts that have opened are closed at once and under the same cut, and a member that is still opening is closed when
  it has opened, so the cancellation reaches the caller within the cut even if a member cannot close.
- **A member that fails is left out, not the session.** A member that throws, says through its store that it stopped (the
  file sink does), or does not answer in that time gets no more entries for the rest of the session. It is still
  disposed, the other members are not affected, and the call does not fail. One Warning 9100 names the step and the type
  of the exception, never its text. The session ends once with the fixed failure only when **no member is left**; when no
  member can be opened, the open fails like the open of a lone sink.
- **A consequence for the files.** A `SessionLogDirectory` that cannot be written fails every call of a domain without a
  package sink, because the directory is then the whole record. In a domain with a package sink the directory is one member
  among others: the call succeeds and Warning 9100 reports the file that was lost.

```csharp
services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").ConfigureObservability(observability => observability.AddTranscriptSink<ArchiveTranscriptSink>());   // every domain
services.AddNetTiller("NetTiller:Lab", serviceKey: "lab").ConfigureObservability(observability => observability.AddTranscriptSink(new LabTranscriptSink()));   // the lab domain only
```

**Files.** A session writes `{start}-{sessionId}-{n}.ndjson`. The file is created when the first entry arrives, so a
connection that fails before anything is read leaves no directory and no file. It is created exclusively
(`FileMode.CreateNew`: an existing file or link is never opened or overwritten), is readable by its owner only on Unix
(mode `0600`; Windows uses the ACL of the directory), may be read while it is open, and every path is resolved inside
the directory whatever links lie in the way. The directory itself may be a link; that is the operator's choice. No
host, device name or user is part of a name or of the header.

| Part | Form | Content |
|---|---|---|
| file name | `{start}-{sessionId}-{n}.ndjson` | `start` is the UTC time of the first write (`yyyyMMddTHHmmssZ`), `sessionId` is the GUID without dashes, `n` is the one-based number of the file |
| header (line 1) | `{"schema":"goldbull.nettiller.transcript/1","kind":"cli","deviceType":"linux","sessionId":"...","segment":1}` | `schema` is `goldbull.nettiller.transcript/1`; `kind` is `cli` (an interactive command-line session) or `rpc` (a session of structured request and reply messages, reserved for the package of a message protocol), and any other value is refused; `deviceType` is the bounded device type; `sessionId` is the GUID without dashes; `segment` is the number of the file |
| event (every other line) | `{"t":12.345,"d":"read","x":"text"}` | `t` is the offset from the start of the session in milliseconds (3 decimals), `d` is `write`, `read`, `close`, `error`, `x` is the scrubbed text (left out when empty), `cut` is the original length in characters (only when the text was cut) |
| end marker (last line) | `{"end":"size-limit"}` | written when the last permitted file is full; later entries are dropped |
| encoding | UTF-8, no byte order mark, LF line ends | all text is JSON-escaped and non-ASCII characters are escaped, so a file is plain ASCII; unpaired surrogates become U+FFFD |

| `d` | Meaning |
|---|---|
| `write` | Text the session wrote to the device. |
| `read` | Text the session read from the device. |
| `close` | The session closed; the entry has no text. |
| `error` | The session failed; the text is the one-line, device-text-free description of the failure (see `DeviceExceptionSanitizer`). |

**Bounds.** A session writes at most `MaxFilesPerSession` files of at most `MaxFileBytes` bytes (4 files of 4 MiB by
default, 16 MiB per session). An entry is never split between two files: when the next entry does not fit, the file is
closed and the next one starts with its own header (`segment` counts up). When the last permitted file is full the
transcript ends with `{"end":"size-limit"}`, later entries are dropped without a cost, and one Information line (9101)
reports it; reaching the limit is not a failure. An entry longer than `MaxEntryChars` characters is cut and records
its original length in `cut`; the sink also cuts an entry so that it always fits an empty file. The `close` and
`error` events are flushed at once, so the end of a session that is later killed is in the file; other entries are
written when the buffer fills or the transcript is disposed.

**What is recorded.**

- Everything the session reads, from the first byte of the login (greeting, banner, login prompts, command output), as
  the read engine delivers it: line feeds are normalized and escape sequences are removed.
- The writes of the session **only when** `DeviceConnectionOptions.TranscriptRecordsWrites` is set, which the DI client
  never does; the commands a client call sends are therefore not recorded as writes, and appear only as the device
  echoes them in the reads. The writes of the end of a session (leaving a mode, the logout) are recorded either way,
  because the end of a session is what an audit looks for.
- An `error` event for the failure of an operation or of the opening (the one-line description of
  [section 10.3](#103-logging), once per failure), and a `close` event when the session ends.
- Not recorded: the host, the port, the user, the credential domain, timestamps other than the offset, and any
  exception message.

**Masking.** The text is masked by the session before the sink sees it, so no sink, and no sink written by a consumer,
ever holds a secret. The session registers its login password, its enable secret, its private key and its key
passphrase (a value decoded from a secret reference included), nothing else. The rules are the same for reads and
writes:

- A secret appears as the fixed mask `********`, whose length does not tell the length of the secret. A secret with line
  breaks (a private key) is masked whichever line end the device prints, `OutputNewLine` included, with or without the
  line break that closes it, and the enable secret also as it is typed, without its trailing white space.
- The scrubber is token aware (the lengths are in the table below): a long secret is masked wherever it occurs, a
  short one only when it stands alone, and a secret below the minimum length is not masked in running text because a
  mask would mangle ordinary text. A secret that the session types (the password or the enable secret) is always
  recorded as the mask plus the line end, whatever its length (and only when writes are recorded).
- Overlapping or adjacent occurrences are masked as one run. Two that only touch and are released by different reads
  each show their own mask.
- **A secret that the device prints in pieces is still masked.** The end of each read that could still be the
  beginning of a secret is held back and released with the next read, masked if the secret turns out to be complete,
  so no fragment of a secret is ever released. What the close finds held back is masked whole, so a transcript can end
  with a mask in place of a harmless fragment: the error is on the side of masking too much.

| Item | Value | Meaning |
|---|---|---|
| mask | `********` | replaces every masked secret; fixed length, so the text does not tell the length of the secret |
| secret masked wherever it occurs | 8 or more characters | also inside another word |
| secret masked as a whole token only | 3 to 7 characters | the characters next to it are not letters, digits or `_` (when its own edge character is one) |
| secret never masked in running text | fewer than 3 characters | a secret that the session types is recorded as the mask whatever its length |

**Failure semantics.** A transcript is a record, so **a session does not go on without one.** If the sink cannot open
its transcript, throws on an entry, or (the file sink) reports that its store failed (the directory cannot be created,
a file cannot be created, written or closed, or a file of that name exists), the session fails once with a
`NetTillerException` whose message is fixed text and names neither the store nor the cause:

> The session transcript could not be kept, so the session was ended. A transcript is a record and a session does not
> go on without it.

The cause is logged once as the Warning 9100 with the session id, the failing step (`Directory`, `Open`, `Write` or
`Close`) and the type name of the exception, never its text or a path. The failure ends the call, closes what the call
opened and releases the device slot; the exception is a plain `NetTillerException`, so the outcome tag is `nettiller`;
the next call, with a working store, is not affected. A failure found while the session closes is only logged: a close
never throws and the logout must still be sent. A failure to record an `error` event is not raised, so the failure the
caller is already reporting stays the one it sees. A sink that prefers to lose entries must catch its own failures.
A sink that does not answer an entry within `SessionCloseTimeout` has failed too: the session ends once with the same
message, Warning 9100 names the step `Write` and the type `TimeoutException`, nothing more is sent to the sink, and the
entry that was left behind is not waited for any more. The time counts from the moment the sink has returned its task, so a
sink that blocks its calling thread before it returns it (a blocking call, sync-over-async) cannot be timed out and holds the
session for as long as it blocks: a sink does its I/O asynchronously or queues the entry. The file sink itself never throws for a store failure; it
disables the transcript, and the session raises the failure above. These are the rules of one sink; the sinks of a composite
follow **Sinks of packages** above.

**Which sessions.** Every call of the DI client opens a session with a transcript of its own, and a connection probe
is recorded too (the login and the prompt it finds); an unusable directory therefore fails every call. A session that
the pool keeps has one transcript for its whole life: all calls that use it write the same file series.

**Reading a transcript.** The file name sorts by start time. The text is JSON-escaped (non-ASCII characters appear as
unicode escapes), so decode the file instead of searching the raw bytes for a non-ASCII needle:

```bash
# device output only (the file name is illustrative)
jq -rj 'select(.d == "read") | .x' 20261024T101500Z-0194f2a8c3d57b2e9a41c6d0b5e7f813-1.ndjson

# every event with its offset in milliseconds
jq -r 'select(.d != null) | "\(.t)\t\(.d)\t\(.x // "")"' ./*.ndjson
```

**Reading a transcript from code.** `TranscriptReader` (a static class in `GoldBull.NetTiller.Core.Telemetry`) reads the files of
`FileSessionTranscriptSink` back into the same `TranscriptEntry` values that a sink is given, so what a reader returns can be
appended to a sink again or handed to a replay unchanged:

| Member | Reads |
|---|---|
| `ReadSessionAsync(directory, sessionId, ct)` | The files that the sink wrote for one session in a directory (only files directly in it; the name narrows the search, the header decides which session a file belongs to) |
| `ReadFilesAsync(paths, ct)` | The files of one session, given in any order, joined by the segment number in their headers (never by their names: `-10` sorts before `-2`) |
| `ReadAsync(TextReader, ct)` | One file, from a reader positioned at the header line; the reader is not disposed |

Each returns a `SessionRecording`: `Session` (the identifier, the device type and the kind of conversation), `Entries` (every entry of
every segment in the order the session wrote them), `IsTruncated` (the last segment ends with the size-limit marker, so entries
after it were dropped by the writer) and `SegmentCount`. The recording is materialized, so a transcript too large for memory is read
entry by entry with `TranscriptStreamReader` (`OpenAsync(TextReader, ct)`, then `ReadEntriesAsync(ct)`, enumerated once, in constant
memory: one line at a time; it owns the reader, is not thread-safe, and raises a rule that is broken late when the enumeration gets
there, after the entries before it were yielded).

```csharp
SessionRecording recording = await TranscriptReader.ReadSessionAsync(directory, sessionId, ct);
foreach (TranscriptEntry entry in recording.Entries.Where(static entry => entry.Direction == TranscriptDirection.Read))
{
    Console.Write(entry.Text);          // null when the writer left the text out; entry.OriginalLength is set when it cut it
}
```

- **The format is closed.** The reader accepts the format family `goldbull.nettiller.transcript/1` (`TranscriptReader.SCHEMA`): a
  header line, one event line per entry and, for a transcript that reached its size limit, the end marker as the last line. A field, a
  value or a schema that the format does not define is refused. The schema id names the family: a changed value of a field that the
  format defines, such as a value of `kind`, does not by itself give a new id. Both a line feed and a
  carriage return plus a line feed end a line, so a transcript that a checkout converted to the line ends of the platform reads like
  the file that was written. A text that the writer left out reads as `null`; a text that the writer cut records its original length
  in `TranscriptEntry.OriginalLength`.
- **Segments.** The files of a long session must belong to one session, be numbered from one without a gap or a repeat, and only the
  last one may end with the size-limit marker.
- **Refusals.** A transcript that does not follow the format is refused with an `InvalidDataException` whose message is fixed text:
  it names the rule that was broken and never quotes the transcript, so a message can be logged without leaking what a session
  recorded. Nothing is returned from a transcript that was refused. A directory that does not exist is a
  `DirectoryNotFoundException`, and a directory with no file of the session a `FileNotFoundException` with fixed text.
- **A transcript that is still written** is readable: the files are opened so that the writer can keep them open. What is read is what
  the writer has flushed (a close or an error entry at once, the other entries when the buffer of the writer fills up or the transcript
  closes). A flush can end inside a line, and the reader cannot tell a line that is not finished from a damaged one, so it refuses
  that line; read again once the line is complete, or after the session ended.
- **Replaying.** The testing package replays a recording that the reader returned, set for a host with
  `ReplayRecordings.Set(host, recording, mode)`. A `close` or `error` entry changes nothing on the replayed channel, so a recorded
  close does not hang the device up; an `error` entry is passed over, and no entry may follow a `close` entry. The recordings that
  are refused are listed in [section 13.11](13-testing-your-app.md#1311-recording-and-replaying-a-session).

**Masking text of your own: `SecretMasker`.** The rule that keeps connection secrets out of a transcript is public, so that a
recording, a report or a log made outside the session never holds them. A masker is built once from the literal secrets
(`new SecretMasker([options.Password, options.PrivilegedModeSecret])`: a `null`, an empty or a too short entry is skipped, a repeated one counts once),
never changes afterwards, is safe to share between threads, and never exposes the values it holds (`ToString` prints
`SecretMasker { redacted }`; `SecretMasker.Empty` holds none). It applies **the rule of the session**, with the thresholds of the table
above, which are fixed and not options (a lower minimum mangles ordinary text and a higher one leaks): a secret of at least eight
characters is masked wherever it occurs, one of three to seven characters only as a whole token, and one of fewer than three never.
Overlapping and adjacent occurrences are masked as one run, and the mask is always `SecretMasker.MASK` (`********`).
`RecordingTransport` of `NetTiller.Testing` uses the same masker and stream: it holds back the end of a read that could
begin a secret and records what is still held at the close as the mask.

| Member | Does |
|---|---|
| `Mask(string?)` | Replaces every occurrence of a secret with the mask; the same instance when nothing was masked, `string.Empty` for `null`. The text may span lines, and a secret that holds a line break is found as it is and with each line end (a line feed, a carriage return or both) |
| `ContainsSecret(string?)` | `true` when `Mask` would change the text. A caller that refuses to write a text in which a secret survived asks this instead of searching for the literal, which would refuse every text where a short secret sits inside a word |
| `MaskConfig(text, extraLinePatterns = null)` | Masks the literals first and then applies the rules of `ConfigRedactor` to the whole text (a private key block, a key chain need the lines around a line), so a line that prints a connection secret keeps the mask of the literal and masking the result again changes nothing. Strict like `ConfigRedactor.Redact`: a `null` text and an invalid pattern throw, because skipping a pattern would leak what it was meant to hide |
| `OpenStream()` | A `SecretMaskStream` for text that arrives in pieces: `Push(piece)` releases the masked piece except the end that could still turn out to be the beginning of a secret, which is held and put in front of the next piece, so a secret split across two reads is masked whole and no fragment of it is released; `Complete()` releases what is still held, masked whole; `HasHeldText` says whether anything is held. A prompt that is not the beginning of a secret is released at once, and the configuration rules are not applied to the pieces, so a piece that ends without a line break is never delayed. A stream is not thread-safe; open one for each conversation |

```csharp
SecretMasker masker = new([options.Password, options.PrivilegedModeSecret]);
string safe = masker.Mask(deviceOutput);                        // the secret reads ******** wherever it occurs

SecretMaskStream stream = masker.OpenStream();                  // text that arrives in pieces
string released = stream.Push(chunk);
string rest = stream.Complete();
```

A custom sink implements two interfaces. The transcript receives entries from several threads and must serialize them:

```csharp
internal sealed class MemoryTranscriptSink : ISessionTranscriptSink
{
    public ValueTask<ISessionTranscript> OpenAsync(TranscriptSessionInfo session, CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<ISessionTranscript>(new MemoryTranscript());
}

internal sealed class MemoryTranscript : ISessionTranscript
{
    private readonly Lock _gate = new();
    private readonly List<TranscriptEntry> _entries = [];

    public ValueTask AppendAsync(TranscriptEntry entry, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _entries.Add(entry);   // entry.Text is already scrubbed
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
```

A sink is checked against the contract with the `SessionTranscriptSinkContractScenarios` of `NetTiller.Testing`, which the xunit
class `SessionTranscriptSinkContractTests` of the repository's `NetTiller.TestKit` runs: give them a harness that hands over the sink
and reads back what its store holds ([section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)).

The file name and the header carry the same GUID as the `goldbull.nettiller.session.id` attribute of the connect span
([section 10.4](#104-tracing)), so a trace and a transcript can be matched without a host in a file name. See also
[section 9](09-security-model.md#9-security-model).

### 10.6 Health checks

The health feature has two parts, and neither needs ASP.NET Core or a generic host. `NetTillerHealth` of
`NetTiller.Core` keeps the counters, and `GetSnapshot` returns a bounded picture of what NetTiller has done in this
process. The `IHealthCheck` implementations that grade the same counters (and those of the session pool and the device
slots) for liveness and readiness probes, their options and their verbs are in the package `NetTiller.Health` (namespace
`GoldBull.NetTiller.Health`), which a host that wants the checks references. The package references `NetTiller.Core` and
the health check abstractions package only, which holds `IHealthCheck` and `HealthCheckRegistration` but not the
`HealthCheckService` or its builder, so it cannot add itself to a host's health check service: you add the
registrations.

```csharp
// using GoldBull.NetTiller.Health;   (package NetTiller.Health)
services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").ConfigureObservability(observability => observability.AddHealthChecks());
services.AddNetTiller("NetTiller:Lab", serviceKey: "lab").UseSshProtocol("NetTiller:Lab:Ssh").ConfigureObservability(observability => observability.AddHealthChecks());

// IHealthChecksBuilder: Microsoft.Extensions.DependencyInjection; HealthCheckRegistration: Microsoft.Extensions.Diagnostics.HealthChecks
IHealthChecksBuilder checks = services.AddHealthChecks();
foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations([null, "lab"]))
{
    checks.Add(registration);
}

// ASP.NET Core (HealthCheckOptions: Microsoft.AspNetCore.Diagnostics.HealthChecks): liveness runs the tagged engine
// check only, readiness runs the rest.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains(NetTillerHealthChecks.LIVE_TAG),
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains(NetTillerHealthChecks.READY_TAG),
});
```

- `AddHealthChecks(Action<NetTillerHealthOptions>? configure = null)` on `IObservabilityBuilder` (reached with
  `ConfigureObservability`) registers the options validator, the four
  checks of the process and the check of the builder's credential domain. It is opt-in (no health check is a default group:
  `AddNetTiller` and `RemoveDefaults()` register and list none of the five), records itself in the feature log
  for the credential domain (seam `health-check`, owner `GoldBull.NetTiller.Health`), and is idempotent: a second call adds no copy
  of a check (the callback runs on every call). `RemoveHealthChecks()` takes the checks of the domain away again, and the
  checks of the process when no other domain holds them. Neither adds anything to a `HealthCheckService`.
  `AddFeatureHealthCheck<T>(owner, name, failureStatus, tags)` on the same scope adds a check of a package, and
  `FeatureHealthChecks.CreateRegistrations(services)` returns the registrations of the checks added that way, to be added to
  the health check service like the engine ones ([section 2](02-projects-and-packages.md#severities-the-catalog-and-the-start-up-check)).
- `NetTillerHealthChecks.CreateRegistrations(credentialDomains, failureStatus)` returns the registrations to add: the
  four process checks and one check per distinct domain. `credentialDomains` holds the service key of each
  `AddNetTiller` registration and `null` for the default one; `null` as a whole means the default domain only.
  `failureStatus` is the status an unhealthy result is reported as (`HealthStatus.Unhealthy` when `null`); pass
  `HealthStatus.Degraded` for a check that must never fail a probe.
- A registration whose services are missing does not throw (the health check service would fail the whole report): its
  check reports the failure status with a fixed description that tells you to call `AddHealthChecks` in the observability
  scope of the builder of that credential domain ("The NetTiller health checks were not added for this credential domain;
  call AddHealthChecks in the observability scope of its builder.").

| Check | Tags | Data keys | Descriptions (fixed text) |
|---|---|---|---|
| `nettiller-engine` | `nettiller-live`, `nettiller-ready` | `waiters`, `heldSlots`, `stalledSeconds`, `sessionsInUse` | Healthy: The engine can run operations. / Stalled: Callers wait for a device slot and no slot was granted or released within the stall limit. / Exhausted: The sessions held from the pool reached the limit. |
| `nettiller-pool` | `nettiller-ready` | `idle`, `inUse`, `hits`, `misses`, `evictions`, `discards`, `healthCheckFailures`, `windowReuses`, `windowReuseFailures` | Healthy: Pooled sessions answer the health check of a reuse. / Degraded: Many pooled sessions did not answer the health check of a reuse. / Failing: Most pooled sessions did not answer the health check of a reuse. |
| `nettiller-leases` | `nettiller-ready` | `devices`, `devicesAtCapacity`, `heldSlots`, `capacitySlots`, `waiters`, `granted`, `busyRejections`, `lostLeases`, `windowBusyRejections`, `windowLostLeases` | Healthy: Device slots are granted and released as designed. / Lost: Leases were lost within the window. / Busy: Callers gave up waiting for a busy device within the window. / Waiting: Many callers wait for a device slot. |
| `nettiller-closes` | `nettiller-ready` | `abandonedCloses`, `windowAbandonedCloses`, `activeSessions` | Healthy: Session closes finish within the close timeout. / Degraded: Some session closes were abandoned within the window. / Failing: Many session closes were abandoned within the window. |
| `nettiller-domain-<domain>` | `nettiller-ready` | `failing`, `lastSuccessAgeSeconds`, `lastFailureAgeSeconds` (the last two once such an event happened) | Healthy: The credential domain is not failing. / Degraded: The credential domain fails and has not succeeded for a while. / Failing: The credential domain fails and has not succeeded for a long time. |

**What each check judges.** All checks grade by what happened in a window (default 5 minutes), not by totals, so one
old event does not keep a check degraded and a process that has done nothing is healthy.

- **`nettiller-engine`** (liveness and readiness) says whether the engine can still run an operation. It is unhealthy
  when callers wait for a device slot and no slot has been granted or released anywhere for `GateStallAfter` (a gate
  that is stuck, for example a hold-and-wait between operations that each hold a slot), or, when `SessionsInUseLimit`
  is set, when the sessions held from the session pool reach it (sessions that are taken and never given back). A
  device that refuses, a pool that fails its checks and a busy device are not reasons to restart the process, so this
  check never reports them; the readiness checks do. `stalledSeconds` is `0` while nobody waits.
- **`nettiller-pool`** judges the share of failed reuses in the window. A reuse is a call that took a pooled session;
  it works when the session answers the health check of a reuse (Enter, and a prompt within one second) and fails when
  it does not, and that call connects anew. With at least `PoolMinimumReuses` reuses in the window the pool is
  degraded from `PoolFailureDegradedPercent` and unhealthy from `PoolFailureUnhealthyPercent`. A pool that is off, or
  idle, is healthy.
- **`nettiller-leases`** grades, worst first: leases lost in the window (`LeaseLostDegradedAt`,
  `LeaseLostUnhealthyAt`), acquisitions that gave up on a busy device in the window (`LeaseBusyDegradedAt`,
  `LeaseBusyUnhealthyAt`), and the callers waiting at the moment of the check (`LeaseWaitersDegradedAt`; degraded
  only). The result takes the worst of the three and its description names the cause (lost before busy before waiting
  when several are as bad). Held slots against capacity are reported but do not grade: a device with one session slot,
  the default, is full whenever it works. The slot probe that the client makes before it closes idle pooled sessions
  of a device is not counted as a busy rejection.
- **`nettiller-closes`** grades the closes abandoned in the window (`AbandonedClosesDegradedAt`,
  `AbandonedClosesUnhealthyAt`); an old abandoned close is forgotten once the window has passed.
- **`nettiller-domain-<domain>`** judges only a domain that is failing at the moment of the check: an operation of the
  domain failed within the window and no success followed it. Then it grades the time elapsed after the last success
  (for a domain that never succeeded, the time elapsed after the start of the process) against `DomainDegradedAfter`
  and `DomainUnhealthyAfter`. A domain whose last failure is followed by a success, or older than the window, is
  healthy, so an idle process is ready. A cancelled, a busy and an unsupported operation are not failures of the
  domain. The default domain is `default`; a key that is not a plain name (letters, digits and `_`, `-`, `.`, `:`, at
  most 64 characters), and a key beyond the first 32 domains, counts under `other`, so such keys share one check.

**Results.** Every result has a fixed description per state (the table above) and a data map of counts, durations in
seconds and flags. No host, user, credential, domain name, device key, device text or exception is part of a result.
An unhealthy grade is reported as the failure status of the registration. A check never throws: invalid options give
the failure status and the description *The health options are not valid.* (the options are validated when a check
runs, not at start-up, and the message of the validator names the option and its limits, never the value).

**Options.** `NetTillerHealthOptions` holds the thresholds. The four process checks read the options without a name
(configure them with `AddHealthChecks` on the default registration or with
`services.Configure<NetTillerHealthOptions>`); the check of a credential domain reads the options named by its service
key and uses `Window`, `DomainDegradedAfter` and `DomainUnhealthyAfter` of them. The options are read on every run
through `IOptionsMonitor`. A batch that runs once a night wants a longer `Window` and `DomainDegradedAfter`.

| Option | Type | Default | Range | Read by | Meaning |
|---|---|---|---|---|---|
| `Window` | `TimeSpan` | 5 minutes | From 10 seconds to 1 hour | all checks | How far back the checks look for abandoned closes, pooled sessions that did not answer, busy rejections, lost leases and a failing credential domain. |
| `GateStallAfter` | `TimeSpan` | 1 hour | From 1 minute to 24 hours | `nettiller-engine` | How long callers may wait for a device slot while no slot is granted or released anywhere before the engine is reported unhealthy (the `nettiller-engine` check, which liveness probes use). |
| `SessionsInUseLimit` | `int?` | unset | At least 1, or `null` to leave the number unjudged | `nettiller-engine` | The number of sessions held from the session pool at which the engine is reported unhealthy. |
| `PoolMinimumReuses` | `int` | 10 | At least 1 | `nettiller-pool` | How many reuses of pooled sessions the window needs before the share of failed reuses is judged. |
| `PoolFailureDegradedPercent` | `int` | 25 | From 1 to 100 | `nettiller-pool` | The share of reuses, in percent, at which the pool is reported degraded. |
| `PoolFailureUnhealthyPercent` | `int` | 75 | From `PoolFailureDegradedPercent` to 100 | `nettiller-pool` | The share of reuses, in percent, at which the pool is reported unhealthy. |
| `LeaseWaitersDegradedAt` | `int` | 10 | At least 1 | `nettiller-leases` | The number of callers waiting for a device slot at which the leases are reported degraded. |
| `LeaseBusyDegradedAt` | `int` | 1 | At least 1 | `nettiller-leases` | The number of acquisitions that failed with a busy device within the window at which the leases are reported degraded. |
| `LeaseBusyUnhealthyAt` | `int` | 25 | At least `LeaseBusyDegradedAt` | `nettiller-leases` | The number of acquisitions that failed with a busy device within the window at which the leases are reported unhealthy. |
| `LeaseLostDegradedAt` | `int` | 1 | At least 1 | `nettiller-leases` | The number of leases lost within the window at which the leases are reported degraded. |
| `LeaseLostUnhealthyAt` | `int` | 3 | At least `LeaseLostDegradedAt` | `nettiller-leases` | The number of leases lost within the window at which the leases are reported unhealthy. |
| `AbandonedClosesDegradedAt` | `int` | 1 | At least 1 | `nettiller-closes` | The number of closes abandoned within the window at which the closes are reported degraded. |
| `AbandonedClosesUnhealthyAt` | `int` | 10 | At least `AbandonedClosesDegradedAt` | `nettiller-closes` | The number of closes abandoned within the window at which the closes are reported unhealthy. |
| `DomainDegradedAfter` | `TimeSpan` | 5 minutes | From 1 second to 30 days | `nettiller-domain-<domain>` | How long a credential domain may go without a success, while it fails, before it is reported degraded. |
| `DomainUnhealthyAfter` | `TimeSpan` | 15 minutes | From `DomainDegradedAfter` to 30 days | `nettiller-domain-<domain>` | How long a credential domain may go without a success, while it fails, before it is reported unhealthy. |

The window is counted in buckets of 10 seconds and includes the bucket that is running, so a window of five minutes
covers between 290 and 300 seconds.

| Item | Value | Meaning |
|---|---|---|
| `NetTillerHealth.MAX_CREDENTIAL_DOMAINS` | 32 | named credential domains the counters keep, besides `default` and `other` |
| `NetTillerHealth.BoundDomain(domain)` | - | the key under which a service key is counted |
| longest credential domain name | 64 | characters of letters, digits and `_`, `-`, `.`, `:`; any other name counts under `other` |
| default domain name | `default` | the unkeyed registration |
| overflow domain name | `other` | domains beyond the limit and names of another shape |
| rolling counter bucket | 10 seconds | the resolution of every window |
| rolling counter buckets | 360 | history kept: 3600 seconds (1 hour) |

**The snapshot.** `NetTillerHealth` is registered by `AddNetTiller` (one per service provider) and `GetSnapshot()`
returns a copy. The totals count from the start of the process and only go up (except `ActiveSessions`), so a monitor
derives rates from two snapshots. The members whose name ends in `Within`, and the window counts of `Leases`, count the
events of a window: `GetSnapshot(TimeSpan window)` sets it (rounded up to whole buckets of 10 seconds, at least one and
at most one hour), and `GetSnapshot()` takes the full hour. Each value is read atomically; the snapshot as a whole is
not a transaction, so a count and the failures within it can be one operation apart, and `ActiveSessions` can read
below zero for a moment.

| Property | Type | Meaning |
|---|---|---|
| `CapturedAt` | `DateTimeOffset` | Time the snapshot was taken, from the `TimeProvider` of the service. |
| `ActiveSessions` | `long` | Number of device sessions that are open. |
| `ConnectAttempts` | `long` | Number of connection attempts since the process started. |
| `ConnectFailures` | `long` | Number of connection attempts that failed (including canceled ones) since the process started. |
| `CommandRuns` | `long` | Number of operations run on open sessions since the process started. |
| `CommandFailures` | `long` | Number of operations that failed (including canceled ones) since the process started. |
| `AbandonedCloses` | `long` | Number of session closes that were abandoned because they did not finish within the close timeout. |
| `LastSuccessAt` | `DateTimeOffset?` | Time of the last successful connection or operation. |
| `LastSuccessByDomain` | `IReadOnlyDictionary<string, DateTimeOffset>` | Time of the last success of each credential domain (the service key a client was registered under, or `default`). |
| `LastFailureByDomain` | `IReadOnlyDictionary<string, DateTimeOffset>` | Time of the last failure of each credential domain that failed, under the same keys; a cancellation, a busy device and an unsupported request are not failures of a domain. |
| `StartedAt` | `DateTimeOffset` | Time the counters were created; a credential domain that never succeeded is measured from it. |
| `Pool` | `NetTillerPoolCounts` | `Idle`, `InUse`, `Hits`, `Misses`, `Evictions`, `Discards` and `HealthCheckFailures` of the session pool; all zero while the pool is off. |
| `Leases` | `NetTillerLeaseCounts` | `Devices`, `DevicesAtCapacity`, `HeldSlots`, `CapacitySlots`, `Waiters`, `Granted`, `BusyRejections`, `LostLeases`, `BusyInWindow`, `LostInWindow` and `SinceProgress` of the device slots. |
| `AbandonedClosesWithin` | `long` | Session closes abandoned within the window. |
| `PoolHitsWithin` | `long` | Reuses of pooled sessions that answered the health check, within the window. |
| `PoolFailuresWithin` | `long` | Pooled sessions that did not answer the health check of a reuse, within the window. |

**What health does not cover.** The state of an optional package is not graded: the hash-chained audit can report
`IAuditChainStatus.IsFaulted` or dropped records while every check, the feature catalog check included, stays healthy,
so a host that must know watches the status itself ([section 4.19](04d-governance-packages.md#419-the-hash-chained-audit)). The checks never
connect to a device and never look at a device's answer: they grade
counters, so a device that is down shows up as failed operations: in the instruments, in the snapshot and, once a
credential domain has no success, in the check of that domain. Counts are per process; a second process has its own,
and the in-process lease coordinator sees only its own process. A device is never named, so there is no per-device
status. Health emits no log event and no instrument of its own: the instruments of
[section 10.1](#101-core-instruments) and the snapshot are fed by the same calls.

### 10.7 Audit events

An `IAuditSink` receives one `AuditEvent` for every operation of the client, and one for every refusal by a command policy, an approval hook or a session write gate: what was
done to which device, by which route and for whom, when, for how long, and how it ended. It is the place to send an audit trail to
a log, a database or a queue, and it is off unless a sink is registered (`GoldBull.NetTiller.Core.Governance`;
`NetTiller.Governance.AuditChain` ships one, [section 4.19](04d-governance-packages.md#419-the-hash-chained-audit)). A request that the pre-flight refuses, and a call whose actor could not be determined, write no event.

```csharp
internal sealed class LogAuditSink(ILogger<LogAuditSink> logger) : IAuditSink
{
    public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("#{Sequence} {Kind} on {Identity} ({Domain}) for {Actor}: {Outcome} {FailureKind} {ReasonCode} in {Duration}",
            auditEvent.Sequence, auditEvent.Kind, auditEvent.Identity, auditEvent.CredentialDomain, auditEvent.Actor,
            auditEvent.Outcome, auditEvent.FailureKind, auditEvent.ReasonCode, auditEvent.Duration);
        return ValueTask.CompletedTask;
    }
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").ConfigureGovernance(governance => governance.AddAuditSink<LogAuditSink>());
```

| Member | Type | Meaning |
|---|---|---|
| `Timestamp` | `DateTimeOffset` | The UTC time the operation started, from the `TimeProvider` of the client |
| `Kind` | `DeviceOperationKind` | The client member that was called (`SendCommand`, `SendCommands`, `SendConfig`, `GetConfig`, `TransferFile`, `TestConnection`, `Execute`, `DetectDeviceType`, `Open`) |
| `Host`, `Port` | `string`, `int` | The resolved endpoint the connection used |
| `DeviceType` | `string` | The resolved device type |
| `Identity` | `string` | The device key of the target when it has one, otherwise `host:port` |
| `CredentialDomain` | `string?` | The service key of the client, `null` for the default domain |
| `TransportName` | `string?` | `ssh`, `telnet`, the name of a transport a package adds, or `null` |
| `CommandCount` | `int` | How many command or configuration lines the call carried (never the lines); `0` for `Execute`, whose commands are the delegate's and are not counted |
| `IsDryRun` | `bool` | `true` on every event of a `SendCommandAsync`, `SendCommandsAsync` or `SendConfigAsync` call made with `DryRun`; `false` otherwise |
| `Outcome` | `AuditOutcome` | `Succeeded`, `Failed`, `Denied` (governance refused the call) or `Started` (the event that precedes an operation when the audit fails closed) |
| `FailureKind` | `NetTillerFailureKind?` | The classification of the first NetTiller failure in the exception that ended the operation (or the category that a failure classifier of the container gives an exception that is not a failure of NetTiller); `null` for a success, a denial (the reason is `ReasonCode`), an operation that has not begun, and an exception that nothing classifies (a refusal by a filter of the host, a cancellation) |
| `Sequence` | `long` | The number of the event, from one counter of the container (below); `0` for an event that no client created |
| `Actor` | `string?` | The `OperationActor.Id` of the call, `null` for an anonymous caller; asserted by the caller and not verified, and the roles are not recorded ([section 4.10](04c-sessions-and-governance.md#410-the-actor-of-a-call)) |
| `ReasonCode` | `string?` | Set only on a `Denied` event: the reason code of the first refusal of the call (`policy.denied`, `approval.timeout`, `gate.failed`, ...); `null` on every other event |
| `Duration` | `TimeSpan` | From `Timestamp` to the end of the operation; zero on a `Started` event |

- **No free text, by construction.** The event has no member that can hold a command, an output, a configuration line, the
  message of an exception or a secret. Its members are a time, enumerations, three numbers (the port, the count of lines and the
  sequence), one flag (`IsDryRun`), a duration, the five strings that name the device and the route to it (`Host`, `DeviceType`, `Identity`,
  `CredentialDomain`, `TransportName`; they come from the target of the call and the configuration, never from the device), and two
  strings that a grammar bounds: the `Actor`, the one text that a caller supplies, which is validated when the actor is created (1 to
  128 characters, no control, format or private-use character, no white space at either end), and the `ReasonCode`, which can only
  hold a reason code (lowercase letters and digits with single separators, at most 64 characters; a value outside the grammar is
  refused when it is set). A failure is its classification, never its message. So "no secrets" needs no filter and no scrubbing,
  and a sink cannot leak what it was never given. A test pins the set of string members by reflection. The host and the identity
  name a device: treat the trail like an inventory.
- **The type is not positional.** The members are `init`-only, so a member can be added in a later release without breaking
  code that creates or copies events, and a consumer treats an enumeration value it does not know as an unknown value.
- **`Sequence`.** One counter for the container numbers the events of every credential domain, because the sinks are shared by
  every domain: a counter for each filter would give two domains the same numbers on one sink. A number is taken when the event is
  created, with an atomic increment, so no two events share a number and a number is greater than every number taken before it. It is
  **not the order in which a sink receives the events** (the sinks are called concurrently), it has **gaps** (an event that was
  created and then lost leaves one, and a gap is not a missing record), it starts at one in each container (each service provider: two containers in one process number their events apart) and does not survive a
  restart. A sink that needs the order sorts by it; a sink that needs a chain keeps its own index. It is a number, not a hash chain.
- **One event for every operation that reaches the pipeline, on every path.** The audit filter writes the event in a
  `finally`: for a result, for a failure of NetTiller, for a refusal by a filter of yours (an exception that is not one of
  NetTiller: `Failed`, no classification), and for a cancellation (`Failed`, no classification; the sink is given a token that
  is not the caller's, so a cancelled operation is recorded). `TestConnectionAsync` returns a failed probe as data, but the
  operation failed and is audited as `Failed` with the classification of the connection failure. A request that is refused
  before the pipeline by the **pre-flight** (a null or invalid argument, a request the pre-flight rejects, a token that is already
  cancelled), an empty list of commands (it returns at once, and only a policy that refuses it writes an event, `Denied`), a provider of the actor that throws (`actor.failed`: the actor is resolved while the context of the call is made, before the policies and the pipeline) and a credential lookup that fails are not operations of the pipeline and write no event; what
  a caller does with a leased session after `Open` is not seen, as for the filters ([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities)).
- **`Denied`: a refusal by governance is audited.** A call that a **command policy**, an **approval hook** or a **session write gate**
  refused is recorded as `Denied` with the reason code of the first refusal, whatever the call came to afterwards: the filter reads
  the note that the refusal left on the context of the call and not the exception that left the operation, because a step of the
  product can catch the refusal of one write and go on, and the event is still written once, for the refusal that happened. The
  three controls share one bucket so that a trail is read for refusals in one place, and the reason code says which control refused
  and why; the event carries no command text. An upload that a write gate refuses is recorded the same way, once for the call
  ([section 4.11](04c-sessions-and-governance.md#411-the-session-write-gate), which also gives the texts of the refusals). A gate that does not answer within
  `GovernanceCallTimeout` refuses with the reason code `governance.timeout`, so the call is `Denied`; a guard that does not
  answer is a refusal by a guard (below): `Failed`, `DeviceBusy`, no reason code. A request that a command policy refuses never enters the pipeline (it is refused before
  the credentials are looked up, so it has no span and meets no filter or hook), and the client writes its event itself, through the
  same path, so it carries the numbering, the actor and the failure mode of the domain like every other event. Three refusals are
  **not** `Denied`: a connection guard that refuses a connect (an availability control, recorded as `Failed` with its classification,
  `DeviceBusy` or `LockoutGuard`), a failure of the device, and a refusal by a filter of a plugin. A refusal by a session write gate after
  a lease from `OpenAsync` was handed out is not audited either: the event of the opening was written when the lease was returned. The refusal for an actor that could not be determined (`actor.failed`) is not audited either: it is raised while the context of the call is made, before the policies and the pipeline, so there is no event for it ([section 4.10](04c-sessions-and-governance.md#410-the-actor-of-a-call)).
- **Position.** The client puts the audit filter behind its telemetry filter and in front of the approval filter and the
  filters you register, and builds it only when at least one audit sink is registered. The span of the operation is still
  current when a sink is called, and a refusal by an approval hook or by one of your filters is audited (a denial by a hook as
  `Denied` with the reason code of the hook; a refusal by a filter of yours as `Failed`, not classified).
- **Fail closed (`NetTillerOptions.AuditFailureMode`).** By default (`FailOpen`) the record is best effort. A credential domain that
  sets `FailClosed` records the **intent** first: before it opens a connection, takes a lease, asks an approval hook or runs the operation (the command policies, the actor and the lookup of the credentials come before it), the audit
  filter writes an `AuditOutcome.Started` event to every sink, and **when a sink cannot record it the operation is refused** with a
  `NetTillerException` of fixed text (*The operation was refused because its start could not be recorded in the audit trail (the audit
  fails closed). Nothing was sent to the device.*), whose `DeviceStateImpact` is `None` and which is not retriable; no event follows. A
  failing sink is one that throws, cancels itself or has not answered within `SessionCloseTimeout`. The event that records how an
  operation that did run ended stays best effort, as it is when the audit fails open. Two events are written for each operation, so
  this mode costs one more write of each sink; the `Started` event has a zero `Duration`, no `FailureKind` and a lower `Sequence` than the
  event that follows it, and a trail that holds a `Started` event with nothing after it for the same operation shows an operation that was
  interrupted, or one that was refused because the trail could not be written. A request that a command policy refuses writes only its
  `Denied` event. The mode belongs to a credential domain while the sinks are shared by all of them, so one sink can serve a domain
  that fails open and one that fails closed. **A domain that fails closed in a container with no audit sink fails the validation of
  its options** ([section 3](03-options.md#validation)), because the audit filter exists only when a sink is registered and the mode would do
  nothing.
- **A dry run is an operation of its kind.** A call that plans and does not write (`CommandOptions.DryRun`, `ConfigOptions.DryRun`) is
  recorded as an event of its kind, with the count of its commands, and `IsDryRun` set on every event of the call: `Succeeded`, `Failed`,
  `Denied` and the `Started` event of a domain that fails closed alike, so a trail tells a dry run from a change. A dry run that a caller asks
  for on a session it holds (inside `ExecuteAsync` or `OpenAsync`) is not marked, because the event of that call stands for the whole call
  ([section 4.13](04c-sessions-and-governance.md#413-dry-run)).
- **Contract of a sink.** An audit record is best effort and never part of the result of an operation, with one exception, the
  `Started` event of a domain that fails closed (above). A sink that throws, is cancelled or returns a task that never completes changes
  neither the result nor the exception of the operation. Every sink
  is started in registration order and awaited together under one bound, `SessionCloseTimeout`; the token a sink gets is
  cancelled at the bound, and a sink that has not completed its task then is not waited for any more. A sink that fails, is
  cancelled or misses the bound is logged once as Warning 11000 (`AuditSinkFailed`, the type of the exception, never its text)
  and its event is dropped; the late failure of an abandoned sink is read and dropped. The hash-chained audit reports a
  destination that fails by throwing, so such a failure is this Warning too; what it drops without a throw is only counted
  ([section 4.19](04d-governance-packages.md#419-the-hash-chained-audit)). A sink that answers at once costs no
  timer. The bound counts from the moment the sink has returned its task: a sink that blocks its calling thread before it
  returns it (a blocking call, sync-over-async) cannot be interrupted, delays the sinks after it, and holds the operation
  for as long as it blocks. A sink that cannot keep up should queue the event and return.
- **Domains and registration.** The sinks are shared by every credential domain (the domain is in the event), whichever
  builder adds them. One sink of each type is kept, so a verb that is called from the builder of each domain registers its sink
  once and writes each event once. A sink that the host registered directly as an `IAuditSink` singleton counts too. `AddAuditSink`
  records a feature of `NetTiller.Core`, and `RemoveAuditSink` removes the registrations of that implementation type whoever made
  them. The hash-chained audit registers its own internal sink and is removed with `RemoveHashChainedAudit()` only.
- **What it is not.** `NetTiller.Core` stores nothing: the trail is a stream of events that is not ordered across processes
  (`Sequence` numbers the events of one container and has gaps; it is not a chain), the actor is asserted by the caller and never
  verified, and the roles are not recorded. `AddHashChainedAudit` of `NetTiller.Governance.AuditChain` adds a sink that writes one
  record of a SHA-256 chain per event to a stream the host supplies, with a chain index of its own and no command text
  ([section 4.19](04d-governance-packages.md#419-the-hash-chained-audit)). The chain has no signature and no key, so records cut off the end, or an edit with
  the rest chained again, show only against a head that the host keeps elsewhere; a destination takes one writer, and an event that
  the sink drops leaves no trace in the file. Approving or refusing an operation is the job of an approval hook, a
  command policy or a write gate ([section 4.9](04c-sessions-and-governance.md#49-approval-hooks-and-command-policies), [section 4.11](04c-sessions-and-governance.md#411-the-session-write-gate)).
