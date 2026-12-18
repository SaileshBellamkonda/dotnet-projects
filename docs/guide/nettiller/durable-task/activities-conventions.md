# NetTiller — NetTiller on DTFx: activity conventions, failures and options

### DTO conventions

The contracts follow the conventions of [the DTFx authoring guide](../../dtfx/authoring.md#1-the-mental-model) (activity interface names,
`V<N>` suffixes, constants for names and versions) and its serialization boundary
([section 2](../../dtfx/authoring.md#2-the-serialization-boundary)): every payload is Newtonsoft JSON written by
`TypelessJsonDataConverter`, which emits no `$type`.

- Request, result and shared DTO types end in `V2`. Top-level activity requests derive `BaseInput`, results derive
  `BaseResult` (each carries an `AdditionalData` bag); shared parts (`DeviceTargetV2`, `DeviceConfigGuardV2`,
  `ConfigChangeV2`, and so on) are plain positional records. `NetTillerActivityContractTests` pins that every activity
  takes one `*RequestV2` and returns a `Task` of a `V2` type, that every `*RequestV2` derives `BaseInput`, every
  `*ResultV2` (and `DeviceConfigSnapshotV2`) derives `BaseResult`, and that every exported `V2` record is sealed.
- Positional records for required members, `init` properties for optional ones. **No member typed `object`, an
  interface or an abstract type**: every DTO must round-trip through `TypelessJsonDataConverter`. Collections are
  `IReadOnlyList<T>` and `Dictionary<,>`. Payloads are text: output, configuration and parsed values are `string`,
  durations are `TimeSpan`, and file content crosses only as the base64 text of an inline upload, capped by
  `MaxInlineTransferBytes`. `DeviceDtoSerializationTests` holds the shape rule (`DtoMembers_AreConcreteOrReadOnlyLists`)
  and one test that builds a populated instance of every `V2` class of the contract assembly (the widest constructor
  plus every settable member) and requires that the converter's copy serializes to the same text
  (`EveryDto_RoundTripsThroughTheTypelessConverter`), so a new DTO or member is covered without a test of its own. A
  changed shape is a wire change and needs a new DTO version.
- `[Flags]` enums for options (`DeviceCommandOptions`, `DeviceConfigOptions`).
- Content hashes of configurations and files are 64-character **upper-case** hexadecimal strings everywhere (compare
  with `ConfigHash.AreEqual`, which ignores case). The host key fingerprint of a probe (`HostKeyFingerprintSha256`) is the
  exception: it is the unpadded base64 SHA-256 fingerprint of the key.
- Request DTOs are credential-free by construction ([Secrets and output hygiene](governance-and-telemetry.md#secrets-and-output-hygiene)).
- A result that can describe a failure carries `FailureKind` and `IsRetriable` (`DeviceCommandResultV2`,
  `DeviceProbeResultV2`, `DeviceDetectResultV2`, `DeviceConfigResultV2`), both `null` on success. Both are `null` for a
  failure that no library raised unless said otherwise in [Activity catalogue](activities.md#activity-catalogue) (a failure the
  activity finds itself carries `IsRetriable` alone).
- The shared checks of the contract are `DeviceRequestValidation` ([Request checks](activities.md#request-checks)). The orchestration
  inputs are checked by `OrchestrationInputValidation` of the `NetTiller.DTFx` project ([Catalogue](orchestrations.md#catalogue)).
- XML docs are mandatory (the `dotnet:csharp` skill's XML documentation profile; general DTFx patterns in
  `docs/dev/code-standards.md`).

### Failure taxonomy

A failing activity throws a DTFx `TaskFailureException` (aliased `DurableTaskFailureException` in the project sources)
whose **reason starts with `[NT:<Code>]`**, followed by a scrubbed, one-line, bounded (1,024 characters) message. The
details carry only the full name of the originating exception type, when there is one (on the tested engine backend the
orchestration receives only the reason, never the details). A `[NT:` in message text that came from a device
becomes `[NT.`, so device text cannot pass for a code, and every control character in it (C0 including NUL, BEL,
ESC, tab, CR and LF; DEL; C1; the Unicode line and paragraph separators) becomes a space, so an escape or OSC sequence
reaches no terminal or log viewer. The raw exception is never attached: Core exceptions can carry device output.

When the failure comes from a push, the reason carries up to two more tokens right after the code, in this order:

```text
[NT:ConfigRejected] [NT:Rollback=Unknown] [NT:Partial=Yes] The device rejected the configuration line 'ip route ...'.
```

| Token | Meaning | Read with |
|---|---|---|
| `[NT:Rollback=RolledBack]` | The inverse lines are in effect: the device is back in its pre-change state. | `NetTillerFailure.GetRollbackOutcome` (`RolledBack`) |
| `[NT:Rollback=Unknown]` | The state of the device is not established, and no rollback was attempted (none was requested, or none could be sent). | `GetRollbackOutcome` (`Unknown`) |
| `[NT:Rollback=Failed]` | A rollback was attempted and did not succeed; read as `Unknown` plus an attempt. | `GetRollbackOutcome` (`Unknown`), `IsRollbackAttempted` (`true`) |
| `[NT:Partial=Yes]` | The device may hold part of the change. It follows the rollback token. | `NetTillerFailure.IsPartiallyApplied` |

No rollback token reads as `NotNeeded`, and the vocabulary is exactly these four tokens. When several appear the most
cautious wins (`Failed`, then `Unknown`, then `RolledBack`), so a reason is never read as a rollback in effect by
mistake. `NetTillerRollbackOutcome` is `NotNeeded` = 0, `RolledBack` = 1, `Unknown` = 2. The reader methods are linear
scans for fixed text and for `[NT:<letters>]`, not regular expressions: they run in orchestration bodies (the retry
predicate), where a wall-clock match timeout could decide differently on two replays of the same reason.

DTFx surfaces the failure inside an orchestration as `TaskFailedException` (message = reason; no `FailureDetails`).
`NetTillerFailure.TryGetCode(exception, out code)` and `NetTillerFailure.IsNonRetriable(exception)` read any of the
shapes DTFx produces (message, details, failure details, aggregate or inner exceptions), skipping the tokens, and are
what `RetryOptions.Handle` plugs into:

```csharp
using DurableTask.Core.Exceptions;
using GoldBull.NetTiller.DTFx;

static string Describe(TaskFailedException failure)
{
    string code = NetTillerFailure.TryGetCode(failure, out string? found) ? found : DeviceErrorCodes.UNKNOWN;
    NetTillerRollbackOutcome rollback = NetTillerFailure.GetRollbackOutcome(failure);
    bool partial = NetTillerFailure.IsPartiallyApplied(failure);
    bool retried = !NetTillerFailure.IsNonRetriable(failure);
    return $"{code}: rollback {rollback}, partial {partial}, retried by a policy {retried}";
}
```

| Code (`DeviceErrorCodes`) | Raised for | Retried by `Handle = !IsNonRetriable` |
|---|---|---|
| `AuthFailed` | `DeviceAuthenticationException`, which includes the refusal of a connection guard that stopped the attempt because earlier refusals of the credentials reached its lockout limit (failure kind `LockoutGuard`, the device was not contacted); a failed enable-mode step (`DeviceModeException` of kind `Enable`) | no |
| `HostKeyRejected` | `DeviceHostKeyException` | no |
| `Unsupported` | `DeviceUnsupportedException` (also a connection over Telnet that is refused, a domain that selected no session protocol and a driver that does not support the protocol of the domain); request checks; the override policy; command-count and inline-size limits; invalid or too-slow request patterns (a regular expression timeout inside Core on the request's own error or expect pattern maps here too, one on a pattern of the driver or of the prompt does not); negative timeouts; control characters in a command or configuration line; blank commands, guard commands and paths; an empty or `null`-element command list; an upload with neither or both of `LocalPath` and `InlineContentBase64` (a request no retry can fix, so it is never an unclassified `ArgumentException`); a `DiscardCandidateOnError` that cannot be honoured; `ConfirmedCommitMinutes`; `Config/Commit` on session-scoped platforms; a verification whose output the worker cut ([the push flow](orchestrations.md#the-push-flow-o6)); a refusal by governance (a command policy, an approval hook, a session write gate, an actor provider that throws), whose message holds a reason code and never the text ([Governance](governance-and-telemetry.md#governance)) | no |
| `ConfigRejected` | `DeviceConfigException`; any other `DeviceModeException`; the commit-safety rule for a change that would not persist; a `Config/Get` reply that is blank or reads as a rejection | no |
| `CommandRejected` | The request's `ErrorPattern` matched a command's output | no |
| `TemplateNotFound` | No parser registered, no template for the platform and command, or the named template does not exist | no |
| `CommitOutcomeUnknown` | `DeviceCommitOutcomeUnknownException` (both `CommitConfirmed` shapes, also when its inner failure is a flood); the activity timeout while a commit may have been sent | no |
| `OutputLimitExceeded` | `DeviceOutputLimitExceededException`: a read grew beyond `NetTillerOptions.MaxBufferedOutputLength` (the message names the limit, never the output) | no |
| `ConnectFailed` | `DeviceConnectionException` other than a connect timeout, before anything that may change the device was sent or in a call that only reads | yes |
| `Timeout` | `DeviceConnectTimeoutException` or `DeviceReadTimeoutException` before anything that may change the device was sent or in a call that only reads; `TimeoutException`; cancellation; the activity timeout, whatever was sent, when no commit can have been sent. A command activity whose commands are not declared as reading reports its limit, and a timeout that is not the library's, as `TimeoutAfterChange` | yes |
| `DeviceBusy` | `DeviceBusyException` (no session slot within `SessionAcquireTimeout`; also the `Busy` refusal of a connection guard: a rate limit or an open circuit (`ratelimit.exhausted`, `ratelimit.saturated`, `ratelimit.failed`, `circuit-breaker.open` of the packaged guards), a guard that threw (`guard.failed`) or one that did not answer in time (`governance.timeout`)) | yes |
| `TransferFailed` | `DeviceFileTransferException`; a local I/O failure in a file activity | yes |
| `ReadFailed` | `DeviceReadException` that is neither a timeout nor an output-limit failure and that the library calls retriable (for example a channel closed by the device while the call only read, or a regular expression of the driver that timed out) | yes |
| `ReadIncomplete` | Any other `DeviceReadException` that the library reports as not retriable: the output stopped at a pager or at the question of a missing argument, or the read failed, other than by running out of time, after something that may change the device was sent (a channel that the device closed while a reply was read included) | no |
| `PatternTimeout` | A regular expression of the driver or of the prompt timed out and the library reports the failure as not retriable, because what had been sent may have taken effect | no |
| `TimeoutAfterChange` | A connect or read timeout that the library reports as not retriable, because something that may change the device had been sent: a configuration line, a save, or a command not declared as reading. Read the device before sending anything again. Also, for a command activity whose commands are not declared as reading, its own time limit and any timeout that is not the library's, whether or not anything had been sent. The time limit of the other activities stays `Timeout`, and a timeout after a commit line was written is `CommitOutcomeUnknown` | no |
| `ConnectionLostAfterChange` | A `DeviceConnectionException` that the library reports as not retriable for the same reason, typically a write that failed. A channel that the device closed while a reply was read is `ReadIncomplete` | no |
| `PromptLostAfterChange` | A `DevicePromptNotFoundException` that the library reports as not retriable for the same reason | no |
| `ParseFailedAfterChange` | The causes of `ParseFailed`, for a command that was not declared as reading: it was sent and may have changed the device, and only the parse of its output failed. Read the device before sending it again | no |
| `UnknownAfterChange` | The causes of `Unknown`, for a command activity whose commands are not declared as reading (a parser or a driver factory of the host that throws, a transcript that cannot be kept): what had been sent is not known. An unknown failure that the library calls retriable, or says left the device untouched, stays `Unknown`. Read the device before sending anything again | no |
| `PromptNotFound` | `DevicePromptNotFoundException` before anything that may change the device was sent, or in a call that only reads | yes |
| `ParseFailed` | A command declared as reading (`DeviceCommandIntent.ReadOnly`) was sent and the parser reported `Failed`: a template with errors, a failed extraction, or a run that produced no records and does not count as an empty parse (`TX1010`, an output without a line, or one of which only blank lines matched; [section 4.4](../04b-parsing-templates.md#44-parsing-structured-output)) | yes |
| `VerifyFailed` | A guard `RequireMatches` that is not met; an orchestration guard precondition or verification that did not pass | yes |
| `LeaseStoreUnavailable` | `DeviceLeaseStoreException`: the store behind the lease coordinator could not be reached, so no lease was granted and the device was not contacted. A failure of the infrastructure and not of the device or the request ([Governance](governance-and-telemetry.md#governance)) | yes |
| `AuthorizationDenied` | `DeviceAuthorizationException`: the device refused a request of an identity that it had authenticated. Not a credential refusal, so it never counts toward a lockout limit | no |
| `ProtocolError` | `DeviceProtocolException`: the device sent a malformed message, a reply that violates the schema, an unexpected message or one that cannot be decoded | no |
| `Unknown` | Anything unrecognized (also a refusal of the audit when it fails closed and a sink cannot record the start of a call). For a command activity whose commands may change the device see `UnknownAfterChange` above | yes |

There are 26 codes. The sixteen that are never retried are exactly those in `NetTillerFailure.IsNonRetriableCode`; a
policy with `Handle = !IsNonRetriable` repeats the other ten, because "not classified as final" means the retry policy
applies. New codes may be added later; callers must tolerate unknown values.

**`DeviceFailureKind`.** A result that describes a failure it received from the library carries the category and the
retry flag of the library exception, never derived from text. The enum mirrors the 19 members of Core's
`NetTillerFailureKind` (0 to 18) by name and value, and adds the activity's own `ActivityTimeout` = 100 (the library did
not time out, the activity did):

| Value | Members |
|---|---|
| 0 to 4 | `Unknown`, `ConnectFailed`, `ConnectTimeout`, `AuthenticationFailed`, `HostKeyRejected` |
| 5 to 9 | `ReadFailed`, `ReadTimeout`, `OutputLimitExceeded`, `PromptNotFound`, `ModeChangeFailed` |
| 10 to 14 | `ConfigRejected`, `CommitOutcomeUnknown`, `DeviceBusy`, `Unsupported`, `FileTransferFailed` |
| 15 to 18 | `LeaseStoreUnavailable`, `LockoutGuard`, `AuthorizationDenied`, `ProtocolError` |
| 100 | `ActivityTimeout` |

The kind and the flag are those of the library exception (`NetTillerException.FailureKind`, `IsRetriable`); an
exception that is not the library's is `Unknown`, with the retry class of its code. A request the activity refused
before it called the library is `Unsupported` and not retriable. Two differences with Core are deliberate. A bare
`NetTillerException` is not retriable in Core, while an `Unknown` failure is retried by the orchestrations, which repeat
what they cannot classify (for commands that may change the device it is `UnknownAfterChange`, which is not repeated).
A `DeviceModeException` that is not an enable failure is `ModeChangeFailed` in Core and
`ConfigRejected` here. A test of the worker pins that the two enums stay in step: a
category that Core adds later maps to `Unknown` until the worker maps it.

`LockoutGuard` marks the refusal of a connection guard that stopped an attempt because earlier credential refusals
reached its limit, so the device was not contacted. The packaged guard (`AddLockoutGuard()` of `NetTiller.Resilience`,
reason code `lockout.active`) counts the consecutive refusals of the device for each pair of device identity and
credential fingerprint. The activities set no device key, so the identity of their targets is the resolved `host:port`.
The credential domain is not part of the pair, so domains of one worker that reach the same `host:port` with the same
credentials share a count; a changed credential is a new pair, and `ILockoutGuard.Reset(device)`, with that `host:port`
as the device (`[host]:port` for an IPv6 address), clears every pair of it. The exception is still a
`DeviceAuthenticationException`, so the code stays `AuthFailed` (never retried) and `IsRetriable` is `false`; the kind
is what tells the refusal of the guard from the refusal of the device. It reaches a result only where the activity
holds the exception: a returned `Device/Detect` result carries `LockoutGuard`, a raised failure carries the code alone,
and `Connection/Test` carries `AuthenticationFailed`, because the client reports a failed probe by the name of the
exception type, which does not tell the two apart. `LeaseStoreUnavailable` is the failure of the store behind the lease
coordinator ([Governance](governance-and-telemetry.md#governance)): code `LeaseStoreUnavailable`, retriable, and raised, never returned as a probe
that is not connected, because the device was never contacted.

**How the orchestrations read it.** The reported `IsRetriable` wins when the failure has a category. A failure of kind
`Unknown`, and a result that reports no flag, fall back to `NetTillerFailure.IsNonRetriableCode` of the code; nothing
reads a message. A raised failure without a code of the activity (a lost worker) is an unknown device for a push
([the push flow](orchestrations.md#the-push-flow-o6)).

### `NetTillerActivityOptions`

Bound under the **same name** as `NetTillerOptions` (the default instance, or the instance named by the service key).
Connection, credential, timeout, host-key, concurrency, jump-host and redaction settings are **not** here; they are
`NetTillerOptions` ([section 3](../03-options.md#3-options-and-validation)) and the options of the session protocol of the domain (`SshOptions`, `TelnetOptions`).

| Option | Default | Range | Meaning |
|---|---|---|---|
| `ActivityTimeout` | 5 min | greater than zero, at most 24 h | The overall wall-clock cap of one activity invocation, including connecting. **DTFx never cancels an activity, so this is the only protection against a hung device.** Keep it above the Core read timeouts and, for commit-bearing activities, above the commit timeout (120 s by default): if it elapses first, a commit-only call, or a push that had written every line, fails as `CommitOutcomeUnknown` rather than `Timeout`, and a command activity whose commands are not declared as reading fails as `TimeoutAfterChange`. Also keep it above `SessionAcquireTimeout` + `ConnectionTimeout` (30 seconds each by default) so that a device that is slow to reach stays a retriable timeout (a push cut off before its last line is a plain `Timeout`, [Config/Send](activities.md#configsend)). |
| `MaxOutputLength` | 65,536 | 1 to 4,194,304 | Characters of command and configuration output returned in a result; longer output is truncated and flagged (`OutputTruncated`). |
| `MaxBatchOutputLength` | 262,144 | 1 to 16,777,216 | Cumulative characters of output returned by one `Command/SendBatch`. Each output is still capped by `MaxOutputLength`; the output that crosses the budget is cut off and later outputs are dropped, all flagged `OutputTruncated`. |
| `MaxParsedRecords` | 10,000 | 1 to 1,000,000 | Parsed records returned by one command activity invocation (a batch shares the limit). |
| `MaxParsedLength` | 1,048,576 | 1 to 16,777,216 | Estimated size of the parsed records of one invocation: the characters of their keys and values plus a small fixed allowance per entry. The first record that does not fit ends the records and sets `ParsedTruncated`. |
| `MaxConfigLength` | 1,048,576 | 1 to 4,194,304 | Characters of the redacted configuration text in a snapshot; the hash covers the full text. |
| `ConfigHashKey` | `null` | base64 text of at least 16 bytes, or unset | Key of the keyed hash (HMAC-SHA256) for a request that sets `KeyedHash`; unset, such a request fails with `[NT:Unsupported]` before a device is contacted. Never part of a request or a result, and scrubbed from every text. |
| `MaxInlineTransferBytes` | 65,536 | 0 to 1,048,576 | Decoded size cap of an inline (base64) upload; `0` disables inline uploads. |
| `MaxCommandsPerRequest` | 500 | 1 to 10,000 | Commands accepted in one batch, configuration or rollback request; over it is `[NT:Unsupported]`. |
| `AllowRequestConnectionOverride` | `false` | | Whether a request may override host, port or device type; `true` lets a request redirect the configured credentials to any host and port ([Request-override policy](#request-override-policy)). |

A validator (`IValidateOptions<NetTillerActivityOptions>`) reports every violated rule together, prefixed with the domain
name for a keyed one. The options are read through `IOptionsMonitor.Get(key)` for a keyed domain.

The file activities use a longer deadline so that the short default does not cut a legitimate transfer off: the greater
of `ActivityTimeout` and `FileTransferTimeout` + `ConnectionTimeout` + `SessionCloseTimeout` +
`NetTillerOptions.FileTransferCleanupTimeout` (30 seconds), plus `SessionAcquireTimeout` when that is finite and
positive, capped at about 24.8 days. The close of the connection (bounded by `SessionCloseTimeout`) and the removal of a
partial file (for a staged Linux upload, the staged file and its directory) are what a transfer that hit
`FileTransferTimeout` still spends before it reports, so the activity timeout cannot replace that report. With the
defaults that is 31 minutes 40 seconds. Lower `NetTillerOptions.FileTransferTimeout` to bound transfers more tightly.

The read limit of Core, `NetTillerOptions.MaxBufferedOutputLength` (16 Mi characters by default,
[section 3](../03-options.md#3-options-and-validation)), also applies to the activities of a domain;
`NetTillerActivityOptions` has no option for it and a request cannot change it. A command that exceeds it, or a
configuration send whose output does, fails with a `DeviceOutputLimitExceededException`, which is
`[NT:OutputLimitExceeded]` here: non-retriable, because the same command floods the same buffer again (once a commit
was sent the failure stays `CommitOutcomeUnknown`, [section 8.3](../08-commit-model-safety.md#83-commitoutcomeunknown)). Raise the
option for a domain whose commands legitimately print more.

### Request-override policy

`NetTillerRequestPolicy` turns the `Connection` of a request into a credential-free `DeviceTarget`. It is a check of the
worker on the request and not the command policy of Core ([Governance](governance-and-telemetry.md#governance)). With
`AllowRequestConnectionOverride = false` (the default, so a request can reach only the configured host), a request that names a host, port or device type **different from the
configured one** fails with `[NT:Unsupported]`; the message names what differs and never quotes the requested value. A
value that equals the configuration is not an override and is left to Core. The comparison is made on resolved values:

| Member | Compared with |
|---|---|
| Host | `NetTillerOptions.Host`, without regard to case. |
| Device type | `NetTillerOptions.DeviceType`, without regard to case (the way the registry looks a device type up). |
| Enter sequence | The entry of `NetTillerOptions.EnterSequences` for the device type of the request, else `NetTillerOptions.EnterSequence`, compared as characters. A configuration that sets none has nothing to match, so any value is an override; a value that is not valid is refused as `[NT:Unsupported]`. The message names "Enter sequence" and never the value. |
| Port | The port the call would use, as the `IDeviceEndpointResolver` of the credential domain answers it: `NetTillerOptions.Port`, else the default port of the session protocol of the domain (the `DefaultPort` option of the protocol, else the constant of its package: 22 for SSH, 23 for Telnet). The activities hold no port number. A domain whose protocol declares no default port, or that selected none, has no port to match, so any port a request names is an override; and with no host configured the endpoint is not resolved at all, so the refusal of a request that names a port but no host says "a different port". |

Because the orchestrations always send the host, port and device type of their target, a domain that configures its
single device (`NetTillerOptions.Host`) can disable overrides and still run them; a domain with no configured host
cannot, since its requests must name one (`[NT:Unsupported]` says so). The shape of an override (the table of
[Request checks](activities.md#request-checks)) is checked in every case, after the policy for a request that has nothing else
to check and with the rest of the request otherwise.

**Telnet.** The activities decide nothing about Telnet: a request is passed to the client untouched, also when a request
override names a device type, and whether the connection goes over Telnet is decided by the session protocol of the
credential domain, not by the device type. The Telnet package refuses a connection over Telnet at connect, as the
non-retriable `[NT:Unsupported]` failure, with no socket opened and the SSH transport never asked
([section 9](../09-security-model.md#9-security-model)). Credential resolution runs before the Telnet gate, so the
credential provider has been asked by then. A domain with no password for Telnet ends earlier as `[NT:AuthFailed]`
("Device authentication is not configured. Set NetTillerOptions.Password, supply DeviceTarget.Credentials, or register
an IDeviceCredentialProvider."), and one with a private key as `[NT:Unsupported]`
("Key-based authentication is not supported by the session protocol of this credential domain. Use a password instead, or
select a protocol that accepts a private key with the matching Use...Protocol verb."). A commit-model device type is first
judged by the commit guard of the activity, which answers `[NT:ConfigRejected]` for a change without `CommitAfter`. With a
password and no private key configured, the situations are:

| Situation | Message starts with | Code |
|---|---|---|
| The credential domain selected Telnet and `TelnetOptions.Allow` is `false` | `Telnet is disabled.` | `Unsupported` |
| The credential domain selected no session protocol | `No session protocol is selected for this credential domain.` (it names the `Use...Protocol` verbs) | `Unsupported` |
| The driver of the device type does not list the protocol of the domain | `The driver of this device type does not support the session protocol of this credential domain.` | `Unsupported` |
| The device type has no key in the driver registry (a name with a protocol suffix included) | `Unsupported device type '<type>'.` | `Unsupported` |

All four are never retried and open no connection.
