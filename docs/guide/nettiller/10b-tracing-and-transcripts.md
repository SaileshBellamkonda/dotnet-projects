# NetTiller — Telemetry and logging: tracing and session transcripts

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
| `nettiller.operation` | client | `RunAsync` of `IDeviceOperationRunner` | `nettiller.command.*`, `nettiller.operation.*` | Running a typed operation of a management protocol. |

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

`TestConnectionAsync` and `OpenAsync` are a single `nettiller.connect` span with nothing nested, and so are
`OpenEndpointAsync` and `ProbeAsync` of the operation runner. A `RunAsync` that connects for its one operation nests a
`nettiller.connect` span in its `nettiller.operation` span; a `RunAsync` on an open lease does not. A call with a
`SendCommandsAsync` batch is one `nettiller.command` span. A request refused before the pipeline starts no span.

**Attributes.** Set only when the listener asked for data:

| Attribute | Set | Values | Description |
|---|---|---|---|
| `server.address` | span start (when the host is known) | unbounded (never a tag) | Host of the device (a stable OpenTelemetry convention). Spans only, never a tag of a metric. |
| `server.port` | span start (when the port is known) | unbounded (never a tag) | Port of the device (a stable OpenTelemetry convention). Spans only, never a tag of a metric. |
| `network.transport` | span start | `tcp` or `udp` | Transport protocol (a stable OpenTelemetry convention): `udp` for a protocol whose endpoint runs over UDP, otherwise `tcp`. |
| `network.protocol.name` | span start | a protocol key or `other` | Application protocol: the `TelemetryName` of the `TransportDescriptor` of the credential domain (a stable OpenTelemetry convention). |
| `goldbull.nettiller.device_type` | span start | bounded device type | Device type, with the same values as `device.type`. |
| `goldbull.nettiller.session.id` | when the session or endpoint lease is known | unbounded (never a tag) | Identifier of the session (a version 7 GUID in the `N` format). For the command line it is set on the connect span of a session that keeps a transcript and names the transcript; for the operation runner it identifies the endpoint lease. Spans only, never a tag of a metric. |
| `goldbull.nettiller.outcome` | span end (success and failure) | the 16 `outcome` values | Outcome, with the same values as `outcome`. |
| `goldbull.nettiller.operation.name` | span start of `nettiller.operation` | unbounded (never a tag) | Name of the typed operation, a constant of the protocol package in the grammar of an operation name. |
| `goldbull.nettiller.operation.access` | span start of `nettiller.operation` | `read`, `write`, `control`, `subscribe`, `unspecified` | Access of the typed operation, with the same values as the tag of `nettiller.operation.*`. |
| `error.type` | span end, on failure only | the 21 `error.type` values | Category of a failure: one of the `error.type` values (a stable OpenTelemetry convention). Present only on a failed span. |

- `server.address`, `server.port`, `goldbull.nettiller.session.id` and `goldbull.nettiller.operation.name` are
  unbounded and exist on spans only; a test
  scans the source so that they are set in one place and can never become a metric tag.
- `goldbull.nettiller.session.id` is set on the connect span of a session that keeps a transcript, once the session is
  open; it is the `sessionId` of the transcript header and the identifier in the file name
  ([section 10.5](#105-session-transcripts)). It is set on the nested connect span of command, configuration,
  retrieval, detection and `ExecuteAsync` calls; the connect span of a probe, an open and a file transfer does not
  carry it. The operation runner sets it on the `nettiller.operation` span, and on the `nettiller.connect` span of
  `OpenEndpointAsync`, with one value for one lease.
- `goldbull.nettiller.outcome` is on every span that ended; `error.type` only on a failed one.
- `network.protocol.name` is bounded by the grammar of a protocol key (1 to 32 lower-case ASCII letters, digits or
  hyphens, starting with a letter). A protocol package declares its own value (the SSH, Telnet, RESTCONF and NETCONF packages use `ssh`,
  `telnet`, `restconf` and `netconf`), and a descriptor that declares none reads `other`. It is a span attribute and a log scope value, and a
  metric tag of the operation runner instruments only. A command-line call always reads `tcp` in `network.transport`.

**Failure.** A failed span has the status `Error` whose description is the bounded `error.type` value, the attributes
`goldbull.nettiller.outcome` and `error.type`, and one `exception` event. The message, the stack trace, a command,
output and a credential are never recorded. A successful span keeps the unset status. `error.type` is one of twenty-one
values: one for each `NetTillerFailureKind` (nineteen), `canceled`, and `_OTHER` (a failure that is not a NetTiller failure).
The set grows in minor releases, so a consumer keeps a default arm for a value it does not know ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)).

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
| `authorization_denied` | `NetTillerFailureKind.AuthorizationDenied` (the device authenticated the user and refused the operation; it counts as an answer, not as a failed login) |
| `protocol_error` | `NetTillerFailureKind.ProtocolError` (the device sent something that breaks the rules of the protocol: a malformed message, a reply that violates the schema or an unexpected message) |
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
([section 4.7](04e-sessions-leases-and-filters.md#connect-retry)). With the policy of `NetTiller.Resilience` a connect span carries at most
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
device type bounded as above, or a protocol key bounded by its grammar) except the four unbounded span attributes and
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
  ([default groups](02a-layering-and-feature-model.md#default-groups), [section 16.1](16-troubleshooting.md#161-registration-and-options-validation)).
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
| header (line 1) | `{"schema":"goldbull.nettiller.transcript/1","kind":"cli","deviceType":"linux","sessionId":"...","segment":1}` | `schema` is `goldbull.nettiller.transcript/1` for a command-line session and `goldbull.nettiller.transcript/2` for a session of typed messages; `kind` is `cli` or `rpc` (see [schema 2](#schema-2-sessions-of-typed-messages)); `deviceType` is the bounded device type; `sessionId` is the GUID without dashes; `segment` is the number of the file |
| event (every other line) | `{"t":12.345,"d":"read","x":"text"}` | `t` is the offset from the start of the session in milliseconds (3 decimals), `d` is `write`, `read`, `close`, `error`, `x` is the scrubbed text (left out when empty), `cut` is the original length in characters (only when the text was cut) |
| end marker (last line) | `{"end":"size-limit"}` | written when the last permitted file is full; later entries are dropped |
| encoding | UTF-8, no byte order mark, LF line ends | all text is JSON-escaped and non-ASCII characters are escaped, so a file is plain ASCII; unpaired surrogates become U+FFFD |

| `d` | Meaning |
|---|---|
| `write` | Text the session wrote to the device. |
| `read` | Text the session read from the device. |
| `close` | The session closed; the entry has no text. |
| `error` | The session failed; the text is the one-line, device-text-free description of the failure (see `DeviceExceptionSanitizer`). |

#### Schema 2: sessions of typed messages

A session of typed messages is written in schema `/2`, with the kind `rpc` and the two fields below. RESTCONF is the
protocol package that writes it ([section 19.11](19-restconf.md#1911-transcripts-redaction-and-replay)): one `/2` transcript of the kind `rpc` per lease,
operations named `restconf.get`, `restconf.put` and so on, and one correlation per request and answer. NETCONF writes it too
([section 22.12](22b-netconf-governance-and-operations.md#2212-transcripts-redaction-and-replay)): operations named `netconf.get-config`,
`netconf.apply-change` and so on, with the `message-id` of each `rpc` as correlation. Command-line sessions are still written in schema 1, unchanged.

| Field of an event | `TranscriptEntry` member | Form |
|---|---|---|
| `c` | `Correlation` | ties a request to its reply; 1 to 128 characters, no control characters |
| `o` | `Operation` | the operation name; 1 to 64 lower-case ASCII letters, digits, dots or hyphens |

Both fields are optional. The reader accepts these combinations and refuses every other one:

| Header `schema` | Header `kind` | `c` and `o` in events |
|---|---|---|
| `/1` | `cli` | refused |
| `/2` | `cli` | refused |
| `/2` | `rpc` | accepted |

A writer cuts a correlation to 128 characters, replaces its control characters and unpaired surrogates with U+FFFD, and
leaves out an operation name of another form. The `TextWriter` of `DeviceConnectionOptions.TranscriptWriter` puts
`[operation correlation]` in front of such a message and a line break after it. A reader of an earlier version refuses a
schema 2 file as an unsupported schema.

**What the runner records.** When a transcript sink is registered, or `SessionLogDirectory` is set, the
[device operation runner](04e-sessions-leases-and-filters.md#endpoint-leases) opens a `/2` transcript of kind `rpc` for
each lease, and a connection test records nothing. The work of an operation records its messages through
`DeviceOperationScope.Transcript`:

```csharp
await runner.RunAsync(request, spec, (scope, token) =>
{
    scope.Transcript.Record(TranscriptDirection.Write, new OperationPayload(PayloadFormat.Json, body), correlation: "1");
    return ValueTask.FromResult(body);
}, ct);
```

- **Envelope only.** Unless the descriptor of the protocol sets `PayloadRedaction`, the text of a message is
  `[payload withheld: N bytes]`: the operation, the correlation, the direction and the length stay.
- **Redaction.** With `PayloadRedaction`, the body goes through the payload redactor, and then the registered secrets of
  the domain and of the call are masked ([section 9](09-security-model.md#9-security-model)). A redactor that fails
  withholds the message.
- **Errors.** `RecordError` writes the failure kind of one correlation, and a failure of the work writes its masked
  description.
- **A protocol that redacts.** RESTCONF sets `PayloadRedaction`, so a transcript holds its requests and answers with the
  secrets masked, and `[payload withheld: N bytes]` for a body that cannot be redacted; a request that fails is recorded as an
  error of its correlation, and a dry run records nothing. NETCONF sets it too, and replaces the content of `persist` and
  `persist-id` as well.
- **Bounds and failure.** A message is cut at 1,048,576 characters. A transcript that cannot be opened or written fails
  the call, and its lease is not reused.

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
  [section 10.3](10a-instruments-and-logging.md#103-logging), once per failure), and a `close` event when the session ends.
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
sink that blocks its calling thread before it returns it (a blocking call, sync-over-async) cannot be timed out and
holds the session for as long as it blocks, so a sink does its I/O asynchronously or queues the entry. The file sink
itself never throws for a store failure; it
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

- **The format is closed.** The reader accepts the schemas `goldbull.nettiller.transcript/1` (`TranscriptReader.SCHEMA`)
  and `goldbull.nettiller.transcript/2` (`TranscriptReader.SCHEMA_V2`): a header line, one event line per
  entry and, for a transcript that reached its size limit, the end marker as the last line. A field, a value or a schema
  that the format does not define is refused. A new event field needs a new schema id; a new value of a field, such as
  `kind`, does not by itself. Both a line feed and a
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

`SecretMasker.ForCredentialDomain(options, contributors, additionalSecret)` makes the masker that the workflow steps and
the Durable Task activities use on what they return: it takes every secret of the options and of the secrets contributors,
writes `***`, masks shorter secrets and more shapes of a key than the rule of the session
([section 11.8](11b-conventions-failures-and-options.md#118-secret-and-output-hygiene)). Use it for a result or a failure that leaves your own code.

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
and reads back what its store holds (section 13.2 of `docs/dev/nettiller/testing.md`).

The file name and the header carry the same GUID as the `goldbull.nettiller.session.id` attribute of the connect span
([section 10.4](#104-tracing)), so a trace and a transcript can be matched without a host in a file name. See also
[section 9](09-security-model.md#9-security-model).
