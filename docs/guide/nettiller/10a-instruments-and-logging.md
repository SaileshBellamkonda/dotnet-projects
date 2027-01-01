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
[workflow observability](../workflow/store-and-observability.md#8-observability); the Durable Task layer over the
same client is a separate document ([the DTFx guide](../dtfx/index.md)) and its instruments are not described here.

**Tag policy.** A metric of the `NetTiller.Core` client has at most two tag keys, `device.type` and `outcome`; the
instruments of the operation runner ([section 10.1](#101-core-instruments)) use `network.protocol.name`,
`goldbull.nettiller.operation.access` and `outcome` instead, and its two stream instruments `device.type` and
`network.protocol.name`; a metric of the
workflow step layer at most three, `device.type`, `operation` and `outcome`; a counter of `NetTiller.Resilience` at most
one, `outcome`. Every value comes from a closed set or from a set bounded by shape and length, and a Core value outside
its set maps to the fixed fallback of the tag (`unknown` or `other` for a device type, `error` for an outcome), so a
free string can never become a series. **Never a tag:** the host, the port, the device name, the user, a command, device
text, a credential domain, the name of a typed operation, and every identifier of a session, a workflow instance or an
execution. The protocol is a tag of the instruments of the operation runner only. The host, the port, the session id and
the operation name are attributes of a span only ([section 10.4](10b-tracing-and-transcripts.md#104-tracing)); the
protocol is also a span attribute and a log scope value; the workflow instance and execution ids are attributes of the
step span only.

**Units.** Durations are in milliseconds (`ms`), not in the seconds of the OpenTelemetry conventions, and the Core
duration histograms carry bucket advice for exporters that honor it ([section 10.1](#101-core-instruments)). The Core
instruments that count sessions, leases, capability failures, streams and stream events carry the UCUM annotations
`{session}`, `{lease}`, `{failure}`, `{stream}` and `{event}`; the other Core counters have no unit. Each counter of `NetTiller.Resilience` carries an annotation of its
own ([section 10.1](#101-core-instruments)).

**Versioning.** `V2` is the version of the activity source and of the meter. A name, a unit or a tag key in this
section is never reused for something else; a change of meaning is a new version.

**Telemetry never fails an operation.** Whatever a listener, a meter provider or a logger throws is swallowed. A scope
that is disposed without an outcome is recorded as a failed operation with outcome `error`, because an exception that
escaped is the likelier reason. Metrics and the health counters ([section 10.6](10c-health-and-audit.md#106-health-checks)) are recorded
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
host, a port, a user, a command or a session identifier. The closed sets (`error.type`, `network.transport`) grow in minor
releases: a dashboard or an alert rule keeps a default arm for a value it does not know ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)).
The names, units, tag keys and closed values of the Core
instruments, spans, attributes and events are public constants and sets of `NetTillerTelemetryNames`. A package that logs
keeps its event ids in a block of its own ([section 10.3](#103-logging)).

### 10.1 Core instruments

The Core package creates the twenty-two instruments below on the meter `GoldBull.NetTiller`. The first seven rows
describe a call (the connection family `nettiller.session.connect.*` and the command family `nettiller.command.*`);
the next nine describe sessions, the session pool ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)), session leases
([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)) and capability providers.
The last six belong to the operation runner for protocols that are not the command line.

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
| `nettiller.operation.runs` | counter | none | `network.protocol.name`, `goldbull.nettiller.operation.access` | Typed operations run through the operation runner; nettiller.command.runs counts them too. |
| `nettiller.operation.failures` | counter | none | `network.protocol.name`, `goldbull.nettiller.operation.access`, `outcome` | Failed typed operations. |
| `nettiller.operation.duration` | histogram | `ms` | `network.protocol.name`, `goldbull.nettiller.operation.access`, `outcome` | Duration of a typed operation, including the wait for a device slot and the connect when the call makes them. |
| `nettiller.endpoint.active` | up-down counter | `{lease}` | `network.protocol.name` | Endpoint leases that are lent now. |
| `nettiller.stream.active` | up-down counter | `{stream}` | `device.type`, `network.protocol.name` | Event streams that are open now. |
| `nettiller.stream.events` | counter | `{event}` | `device.type`, `network.protocol.name` | Events that streams gave to their consumers. |

Each of the sixteen instruments of the client and the two stream instruments carries `device.type`; `outcome` is carried by the five of them that
count a failure or record a duration. A typed operation is recorded by the command family like any other operation, and
by `nettiller.operation.*`, which splits it by protocol and access. So do not add the two families together. The pool counters are zero while the pool is off (`SessionPoolEnabled` is `false`, the default).
`nettiller.session.connect.retries` counts the repeats that a connect retry policy reports through its observer.
`NetTiller.Core` itself makes one attempt to connect, so the counter stays zero unless the credential domain selects a
retry policy that records its repeats: that of `NetTiller.Resilience` (`UseConnectRetryPolicy`, with `MaxAttempts` above
its default of 1, [section 4.7](04e-sessions-leases-and-filters.md#connect-retry)), or a policy of your own whose observer counts them. A policy that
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
| `nettiller.operation.runs` | the start of a typed operation |
| `nettiller.operation.failures` | the end of a typed operation with an outcome other than `success` |
| `nettiller.operation.duration` | the end of a typed operation |
| `nettiller.endpoint.active` | an endpoint lease is lent; a lent endpoint lease is disposed |
| `nettiller.stream.active` | a stream of the operation runner starts; its events end |
| `nettiller.stream.events` | a consumer of a stream gets an event |

For the command family an "operation" in this table is the whole client call, as the next list defines it, not only the
time a session is held.

**Which client operation records what.**

- **The command family** (`nettiller.command.runs`, `.failures`, `.duration`) is recorded once for every call that
  passes the operation pipeline and is not a probe or an open: `SendCommandAsync`, `SendCommandsAsync`,
  `ExecuteAsync`, `SendConfigAsync`, `GetConfigAsync`, `TransferFileAsync` and `DetectDeviceTypeAsync`. A batch of
  commands is one run. The run is counted when the call enters the operation pipeline (after the request is checked
  and the credentials are resolved) and the duration covers everything the call does until it returns: the operation
  filters ([section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters)), the wait for a device slot, the connect, the operation and the
  close. It is therefore longer than the time a session is held.
- **The operation runner** records one `nettiller.command.*` run and one `nettiller.operation.*` run for each
  `RunAsync`, whether it runs on an open lease or connects for one operation; the second kind records the connection
  family for its connect too. `OpenEndpointAsync` and `ProbeAsync` record the connection family only, like `OpenAsync`
  and `TestConnectionAsync`. `nettiller.endpoint.active` counts the leases that are lent, so a connection that waits in
  the endpoint pool is not counted. An endpoint lease counts in `nettiller.lease.held` and `nettiller.lease.lost` too.
- **A stream** ([event streams](04e-sessions-leases-and-filters.md#endpoint-leases)) is one `nettiller.command.*` run and
  one `nettiller.operation.*` run, whose durations cover the whole life of the stream. `nettiller.stream.active` goes down
  when the events end, not when the consumer disposes the stream. `nettiller.stream.events` counts neither dropped events
  nor events that are left unread in the buffer.
- **The connection family** (`nettiller.session.connect.attempts`, `.failures`, `.duration`) is recorded for the
  connecting part of such a call (the wait for the slot and the connect, retries included) as a nested operation, and
  as a whole for `TestConnectionAsync` and `OpenAsync`, which record the connection family only. A call that reuses a
  pooled session connects nothing: it records the command family and `nettiller.session.pool.hits`, and no connection
  family. A call that finds no usable pooled session records `nettiller.session.pool.misses` and then connects.
- **`nettiller.session.connect.attempts` counts connecting calls, not tries.** A connect that is repeated after a
  transient failure ([section 4.7](04e-sessions-leases-and-filters.md#connect-retry)) is one attempt, and each repeat that the retry policy reports adds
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
- **Health.** The same calls update the counters of the health snapshot ([section 10.6](10c-health-and-audit.md#106-health-checks)), so a
  metric and the snapshot cannot disagree.

**Tags.**

| Tag | Instruments that carry it | Values |
|---|---|---|
| `device.type` | all 16 of the client and the 2 stream instruments | `unknown` for a blank device type, `other` for a value of another shape, otherwise the device type in lower case |
| `outcome` | 5 of the 16 of the client, `nettiller.operation.failures` and `.duration` | one of 16 fixed values; `error` is the fallback |
| `network.protocol.name` | the 6 of the operation runner | the telemetry name of the protocol (a protocol key), or `other` |
| `goldbull.nettiller.operation.access` | `nettiller.operation.*` | `read`, `write`, `control`, `subscribe` or `unspecified` |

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
| `nettiller.session.connect.duration`, `nettiller.command.duration`, `nettiller.operation.duration` | 5, 10, 25, 50, 100, 250, 500, 1000, 2500, 5000, 10000, 30000, 60000 |

**Instruments of `NetTiller.Resilience`.** The three connection guards of the package
([section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)) declare six counters of their own and publish them on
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

The `NetTiller.Governance.*` packages ([section 4.15](04h-governance-packages.md#415-optional-governance-packages)) declare no instrument, log
message or span. A refusal by one of them shows as the `Denied` audit event ([section 10.7](10c-health-and-audit.md#107-audit-events)) and, when
it happens inside an operation, as its failed span; the state of the hash-chained audit is `IAuditChainStatus`
([section 4.19](04h-governance-packages.md#419-the-hash-chained-audit)).

### 10.2 Workflow step instruments

The workflow step layer (`NetTiller.Workflow.Steps`, [section 11](11a-registration-and-step-catalogue.md#11-workflow-steps)) records its own set of four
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
  ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).
- A returned result can count as a failure: for `connection.test` and `device.detect` a result with
  `Connected = false` is recorded as `failure`.
- **The device type is bounded differently from Core.** The step metric tag keeps the device type as written (no case
  folding) and uses `unspecified` for a blank one, where the Core instruments fold to lower case and use `unknown`.
  The device type attribute of the step span uses the Core function, so a mixed-case device type is kept as written on
  the step metric and folded to lower case on its span. A request can name any value of the permitted shape while
  overrides are allowed, so the set is bounded by shape and length and not by a fixed list; pin the domain's device
  type with `AllowRequestConnectionOverride = false` ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)) where that
  matters.
- The workflows emit no metrics, spans or log lines of their own (a workflow body must be replay safe,
  [section 12.2](12a-catalogue-replay-and-push-flow.md#122-replay-safety)); the steps carry the telemetry.

### 10.3 Logging

**Mechanism.** NetTiller logs through source-generated `[LoggerMessage]` methods on an optional `ILogger`. Without
logging services in the container nothing is logged. Every message of `NetTiller.Core`, of the SSH, Telnet and RESTCONF packages,
of `NetTiller.Resilience`, of the configuration archive and of the Cisco and Fortinet driver packages has an explicit event id and an event name, so a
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
`network.protocol.name` attribute, [section 10.4](10b-tracing-and-transcripts.md#104-tracing)).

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
| 6000-6999 | Leases and pools | NetTiller.Core | 6000, 6001, 6002, 6100, 6101, 6102, 6103, 6104, 6105 |
| 7000-7099 | Reserved for packages | - | none |
| 7100-7199 | Protocol (NETCONF), in a row reserved for packages | NetTiller.Protocol.NetConf | 7100, 7101, 7102, 7103 |
| 7200-7299 | Protocol (RESTCONF), in a row reserved for packages | NetTiller.Protocol.RestConf | 7200, 7201, 7202, 7203, 7204, 7205, 7206, 7207, 7208, 7209 |
| 7300-7999 | Reserved for packages | - | none |
| 8000-8999 | Getters, state and candidates | NetTiller.Core | none |
| 9000-9099 | Telemetry: operation lifecycle | NetTiller.Core | 9000, 9001, 9002, 9003 |
| 9100-9199 | Telemetry: session transcript | NetTiller.Core | 9100, 9101, 9102 |
| 9200-9299 | Telemetry: health | NetTiller.Core | none |
| 10000-10999 | Features (feature model and capability providers of a lease) | NetTiller.Core | 10000, 10001, 10002 |
| 11000-11999 | Governance (the block is named "Governance and resilience"; the resilience messages are in 14000-14099) | NetTiller.Core | 11000, 11010, 11020, 11030 |
| 12000-12999 | Reserved for packages | - | none |
| 13000-13099 | Configuration archive | NetTiller.Management.Archive | 13000, 13001 |
| 13100-13199 | Management, reserved for future plugin families | - | none |
| 13200-13299 | Configuration compliance | NetTiller.Management.Compliance | 13200 |
| 13300-13999 | Management (rendering), reserved for future plugin families | - | none |
| 14000-14099 | Resilience (connect retry and guards) | NetTiller.Resilience | 14000, 14001, 14002, 14003, 14004, 14005, 14006 |
| 14100-14199 | Drivers (Fortinet) | NetTiller.Drivers.Fortinet | 14100 |
| 14200-14299 | Drivers (Cisco) | NetTiller.Drivers.Cisco | 14200 |
| 15000-15099 | Inventory (composite and cached sources) | NetTiller.Inventory | 15000, 15001 |
| 15100-15199 | Inventory (NetBox source) | NetTiller.Inventory.NetBox | 15100, 15101, 15102 |
| 15200-15299 | Inventory (Nautobot source) | NetTiller.Inventory.Nautobot | 15200, 15201, 15202 |

Id 1002 is retired and is not reused.

**Reserving a block.** A package that logs names its block as a `LogEventRange` (area, first id, last id;
[the logging event id ranges](../logging.md#13-event-id-ranges)) with an owner, the constant that its verbs pass as their owner. Its test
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
set lists (section 13.2 of `docs/dev/nettiller/testing.md`).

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
| 6104 | `EndpointChannelUnavailable` | Warning | `Protocol`, `DeviceType` | `An endpoint protocol is carried on a channel, and the session protocol of its credential domain offers none, so its connect step got no channel. Protocol={Protocol}, DeviceType={DeviceType}.` | NetTiller.Core |
| 6105 | `DeviceUnderTwoIdentities` | Warning | `Host` | `A host is leased under more than one identity, so its slots, circuit breaker and lockout count it as separate devices. Set DeviceTarget.DeviceKey for a device that is reached by more than one protocol. Host={Host}.` | NetTiller.Core |
| 7100 | `NetConfLockNotReleased` | Warning | none | `A NETCONF session is closed with a lock that was not released; closing it releases the lock.` | NetTiller.Protocol.NetConf |
| 7101 | `NetConfCleanupFailed` | Warning | none | `The NETCONF lock or candidate could not be cleaned up; the session is closed, which releases its lock.` | NetTiller.Protocol.NetConf |
| 7102 | `NetConfUntrustedServerCertificateAllowed` | Warning | none | `A NETCONF server is accepted without any check of its certificate, because Tls.AllowUntrustedServerCertificate is set.` | NetTiller.Protocol.NetConf |
| 7103 | `NetConfDeviceTypeUnknown` | Warning | none | `The NETCONF device named no module or could not be read, so the device type is unknown.` | NetTiller.Protocol.NetConf |
| 7200 | `RestConfNoCapabilities` | Information | none | `The device offers no YANG library and no capability list; the module set is empty.` | NetTiller.Protocol.RestConf |
| 7201 | `RestConfDeviceTypeUnknown` | Warning | none | `The YANG library of the device could not be read, so the device type is unknown.` | NetTiller.Protocol.RestConf |
| 7202 | `RestConfUntrustedCertificateAccepted` | Warning | `Endpoint` | `Any certificate of the RESTCONF server of {Endpoint} is accepted, because Tls.AllowUntrustedServerCertificate is set.` | NetTiller.Protocol.RestConf |
| 7203 | `RestConfConnectionOpening` | Debug | `Host`, `Port`, `Authentication` | `Opening a RESTCONF connection to {Host}:{Port}. Authentication={Authentication}.` | NetTiller.Protocol.RestConf |
| 7204 | `RestConfConnectionOpened` | Debug | `Host`, `Port` | `RESTCONF connection to {Host}:{Port} established.` | NetTiller.Protocol.RestConf |
| 7205 | `RestConfConnectFailed` | Debug | `Host`, `Port`, `Outcome` | `Connecting to {Host}:{Port} over RESTCONF failed. Outcome={Outcome}.` | NetTiller.Protocol.RestConf |
| 7206 | `RestConfRequestFailed` | Debug | `Endpoint`, `Outcome` | `A RESTCONF request to {Endpoint} failed. Outcome={Outcome}.` | NetTiller.Protocol.RestConf |
| 7207 | `RestConfRequestRefused` | Debug | `Endpoint`, `Method`, `Status` | `The RESTCONF server {Endpoint} answered a {Method} request with status {Status}.` | NetTiller.Protocol.RestConf |
| 7208 | `RestConfRedirectNotFollowed` | Warning | `Endpoint`, `Method`, `Status` | `The RESTCONF server {Endpoint} answered a {Method} request with the redirect status {Status}, which is not followed; check RestConfOptions.RootPath.` | NetTiller.Protocol.RestConf |
| 7209 | `RestConfResponseLimitExceeded` | Warning | `Endpoint` | `The RESTCONF server {Endpoint} sent an answer over RestConfOptions.MaxResponseBytes; the rest of it was dropped.` | NetTiller.Protocol.RestConf |
| 9000 | `OperationStarted` | Debug | `Operation`, `Host`, `Port`, `DeviceType` | `Operation {Operation} on {Host}:{Port} started. DeviceType={DeviceType}.` | NetTiller.Core |
| 9001 | `OperationCompleted` | Debug | `Operation`, `Host`, `Port`, `DeviceType`, `ElapsedMs` | `Operation {Operation} on {Host}:{Port} completed. DeviceType={DeviceType}, ElapsedMs={ElapsedMs}.` | NetTiller.Core |
| 9002 | `OperationFailed` | Debug | `Operation`, `Host`, `Port`, `DeviceType`, `Outcome`, `FailureKind`, `Retriable`, `StateImpact`, `ExceptionType`, `ElapsedMs`, `Reason` | `Operation {Operation} on {Host}:{Port} failed. DeviceType={DeviceType}, Outcome={Outcome}, FailureKind={FailureKind}, Retriable={Retriable}, StateImpact={StateImpact}, ExceptionType={ExceptionType}, ElapsedMs={ElapsedMs}. {Reason}` | NetTiller.Core |
| 9003 | `StreamEventsDropped` | Debug | `Operation`, `DeviceType`, `DroppedCount` | `A stream dropped events because they were not read fast enough. Operation={Operation}, DeviceType={DeviceType}, DroppedCount={DroppedCount}.` | NetTiller.Core |
| 9100 | `TranscriptUnavailable` | Warning | `SessionId`, `Cause`, `ExceptionType` | `The session transcript could not be written and is disabled for this session. SessionId={SessionId}, Cause={Cause}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 9101 | `TranscriptLimitReached` | Information | `SessionId`, `MaxBytes`, `Segments` | `The session transcript reached its size limit; later entries are dropped. SessionId={SessionId}, MaxBytes={MaxBytes}, Segments={Segments}.` | NetTiller.Core |
| 9102 | `TranscriptFileCreated` | Debug | `SessionId`, `Segment` | `A session transcript file was created. SessionId={SessionId}, Segment={Segment}.` | NetTiller.Core |
| 10000 | `CapabilityProviderFailed` | Warning | `DeviceType`, `ExceptionType` | `A capability provider failed. DeviceType={DeviceType}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 10001 | `FacilityDisposeFailed` | Warning | `DeviceType`, `ExceptionType` | `A facility of a device lease could not be disposed. DeviceType={DeviceType}, ExceptionType={ExceptionType}.` | NetTiller.Core |
| 10002 | `FeaturesInForce` | Information | `FeatureCount`, `SeamCount`, `InformationCount`, `ProblemCount` | `NetTiller started with its features in force. FeatureCount={FeatureCount}, SeamCount={SeamCount}, InformationCount={InformationCount}, ProblemCount={ProblemCount}.` | NetTiller.Core |
| 11000 | `AuditSinkFailed` | Warning | `ExceptionType` | `An audit sink failed and its event was dropped. ExceptionType={ExceptionType}.` | NetTiller.Core |
| 11010 | `ConnectionGuardObserveFailed` | Warning | `ExceptionType` | `A connection guard failed to record the outcome of an attempt, and the attempt went on. ExceptionType={ExceptionType}.` | NetTiller.Core |
| 11020 | `GovernanceCallTimedOut` | Warning | `Component`, `TimeoutMilliseconds` | `A governance call did not answer within its time bound, was abandoned, and the call it judged was refused. Component={Component}, TimeoutMilliseconds={TimeoutMilliseconds}.` | NetTiller.Core |
| 11030 | `PayloadWithheld` | Warning | `Protocol` | `A payload could not be redacted and was withheld. Later ones of the protocol are withheld without a message. Protocol={Protocol}.` | NetTiller.Core |
| 13000 | `ArchiveHashKeyMissing` | Warning |  | `The configuration archive has no hash key, so each version is kept with a plain SHA-256 of the unredacted text. Set ConfigArchiveOptions.HashKey.` | NetTiller.Management.Archive |
| 13001 | `ArchiveRootNotPrivate` | Warning |  | `The directory of the configuration archive is open to more than its owner. Restrict it to its owner.` | NetTiller.Management.Archive |
| 13200 | `ReportWritten` | Debug | `IdempotencyKey` | `Wrote the compliance report of key {IdempotencyKey}.` | NetTiller.Management.Compliance |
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
| 6000 | `PooledSessionEvicted` | `Reason` | `IdleTimeout`, `Lifetime`, `Closed`, `Capacity`, `DeviceSlot`, `Disposed`, `HealthCheck`, `LeaseLost` |
| 6101, 6102 | `LeaseStoreUnavailable`, `LeaseRenewalFailed` | `Policy` | `FailClosed`, `FailOpen` |
| 7203 | `RestConfConnectionOpening` | `Authentication` | `Auto`, `Certificate`, `Bearer`, `Basic` |
| 9002 | `OperationFailed` | `FailureKind` | `Unknown`, `ConnectFailed`, `ConnectTimeout`, `AuthenticationFailed`, `HostKeyRejected`, `ReadFailed`, `ReadTimeout`, `OutputLimitExceeded`, `PromptNotFound`, `ModeChangeFailed`, `ConfigRejected`, `CommitOutcomeUnknown`, `DeviceBusy`, `Unsupported`, `FileTransferFailed`, `LeaseStoreUnavailable`, `LockoutGuard` |
| 9002 | `OperationFailed` | `StateImpact` | `None`, `Unknown`, `Changed` |
| 9100 | `TranscriptUnavailable` | `Cause` | `Directory`, `Open`, `Write`, `Close` |

The `Component` of 11020 is `gate` or `guard`, and the `ErrorType` of 14000 is an `error.type` value of
[section 10.4](10b-tracing-and-transcripts.md#104-tracing).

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
| Warning | 1000, 1103, 1107, 1108, 1110, 1200, 1203, 1204, 1205, 2006, 4000, 4002, 6002, 6100, 6101, 6102, 6103, 6104, 6105, 7201, 7202, 7208, 7209, 9100, 10000, 10001, 11000, 11010, 11020, 11030, 13000, 13001, 14001, 14002, 14004, 14005, 14006, 15000, 15001, 15100, 15101, 15102, 15200, 15201, 15202, `ClassifiedFailure` (no id) |
| Information | 1001, 7200, 9101, 10002, 14003 |
| Debug | 1100, 1101, 1102, 1104, 1105, 1106, 1109, 1201, 1202, 1206, 2000, 2001, 2002, 2003, 2004, 2005, 3000, 3001, 3002, 3003, 4001, 6000, 6001, 7203, 7204, 7205, 7206, 7207, 9000, 9001, 9002, 9003, 9102, 13200, 14000, 14100, 14200 |

- **A failure that is thrown to the caller is logged once, at Debug** (event 9002, with the outcome, the failure kind,
  whether repeating can succeed, the state impact, the sanitized type name and the fixed message of a NetTiller
  failure). The caller owns reporting it, so a **standalone consumer sees nothing above Debug for a failed operation**
  unless it logs the exception it catches. In a workflow worker the step layer adds the single Warning (or Error) line
  above.
- **Information** is the result of a connection probe (1001), a RESTCONF device that offers no capability list (7200), the size limit of a transcript (9101), the features in
  force at start-up (10002) and a circuit that closed (14003).
- **Warning** is a condition an operator acts on:
  - an abandoned close (1000), a host key accepted without verification (1103, `HostKeyVerification = AcceptAny`) and
    Telnet used (1200);
  - an output flood or a protocol violation (1107, 1110, 1203, 1204) and a reader or receive loop left behind (1108,
    1205);
  - file permissions that could not be carried over (4000) and a file transfer that fell back to a second full session
    (4002);
  - a session pool sweep that failed (6002), a lease lost (6100), and a lease store that could not be reached or whose
    renewal or release failed (6101, 6102, 6103);
  - an endpoint protocol carried on a channel in a credential domain that offers none (6104);
  - a host leased under two identities without a device key, once per process and host (6105);
  - a NETCONF lock or candidate that was not cleaned up (7100, 7101), a NETCONF server certificate accepted without any check
    (7102) and a NETCONF device whose type could not be read (7103);
  - a RESTCONF device whose type could not be read (7201), a server certificate that is accepted without trust
    (7202), a redirect that the client does not follow (7208) and an answer cut at its size limit (7209);
  - a transcript that could not be kept (9100), a capability provider or a facility that failed (10000, 10001) and an
    audit sink that failed (11000);
  - a connection guard that failed to learn how an attempt ended (11010) and a gate or guard that did not answer in time
    (11020);
  - a payload that could not be redacted, once per protocol and process (11030);
  - a guard of `NetTiller.Resilience` whose table is full (14001, 14004, 14006), whose circuit opened (14002) or that
    locked a pair (14005).
- **Debug** is everything else, including the start and the end of every operation (9000, 9001), the connect repeats
  (14000), the closes of the session pool and the ignored best-effort failures (2005, 14100, 14200).

**What is never logged.** A command, a configuration line, device output, a banner, a prompt, a credential, the text
of an exception that NetTiller did not raise itself, and a local or remote file path. Source scans in the test suite
(`NetTillerLogHygieneTests`) hold the messages of `NetTiller.Core` to this: every parameter at Information or above is
an enumeration, a number, a boolean, a GUID or one of the bounded strings (`deviceType`, `outcome`, `operation`,
`exceptionType`, `protocol`, `cause`, and the `component` of 11020); no parameter is named like a secret; and no code
logs through the `ILogger` extension methods.

**Where a host name does appear.** In `NetTiller.Core`, no message at Information or above names the host, with two
exceptions, both Warnings: an abandoned close (1000), which names the endpoint because an operator has no other way
to find the device whose close hung, and a host leased under two identities (6105), which names the host that needs a
device key. Both values are configuration, not device text. **This rule covers the
`NetTiller.Core` assembly only.** The SSH, Telnet and RESTCONF packages name the endpoint in their Warnings (1107, 1108, 1110,
1200, 1203, 1204, 1205, 7202, 7208, 7209; 1103 names the host and the SHA-256 fingerprint of the key it accepted), the workflow step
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
- The client and the operation runner also mask the secrets of the credential domain and of the call (from the target,
  a credential provider or the options) in a trusted message, before it is cut to length, with `***`. This covers their
  logs, the `error` entry of a transcript and `DeviceProbeResult.Error`; in a session transcript of the command line the
  secrets of the session itself read `********`, as in the rest of that transcript. When the secrets cannot be read, the
  message is left out. The exception that the caller gets is not changed: for a text about it that you log or store, use
  `SecretMasker.MaskForFailure(exception, text)`. The workflow steps and Durable Task activities do this for their
  failures and logs.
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

Moved to [Telemetry and logging: tracing and session transcripts](10b-tracing-and-transcripts.md#104-tracing).

### 10.5 Session transcripts

Moved to [Telemetry and logging: tracing and session transcripts](10b-tracing-and-transcripts.md#105-session-transcripts).

### 10.6 Health checks

Moved to [Telemetry and logging: health checks and audit events](10c-health-and-audit.md#106-health-checks).

### 10.7 Audit events

Moved to [Telemetry and logging: health checks and audit events](10c-health-and-audit.md#107-audit-events).
