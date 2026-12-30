# NetTiller — Workflow steps: DTO conventions, failures, options and hygiene

### 11.3 DTO conventions

Follow this repository's Workflow DTO patterns (see `docs/dev/code-standards.md` for the general
patterns):

- The 50 DTO records of `NetTiller.Workflow.Abstractions` end in `V2`: 26 belong to the steps (11 requests, 10 results
  and 5 shared parts: `DeviceConnectionOverrideV2`, `DeviceConfigGuardV2`, `DeviceParsedRecordV2`,
  `DeviceTypeCandidateV2`, `PortProfileV2`), and 24 to the workflows ([section 12](12a-catalogue-replay-and-push-flow.md#12-workflows)). Enums and constants
  carry no version suffix (`DeviceCommandOptions`, `DeviceConfigOptions`, `DeviceConfigSource`, `DeviceFailureKind`,
  `NetTillerRollbackOutcome`, `DeviceErrorCodes`).
- Top-level step requests derive `GoldBull.Workflow.BaseInput`, results derive `GoldBull.Workflow.BaseResult`; shared
  parts (`DeviceTargetV2`, `DeviceConfigGuardV2`, `ConfigChangeV2`, and so on) are plain positional records. All
  `V2` records are sealed.
- Positional records for required members, `init` properties for optional ones. **No member typed `object`, an
  interface or an abstract type** (apart from the `AdditionalData` bag of the base types): every DTO must round-trip
  through the engine's default `IPayloadSerializer`, `JsonPayloadSerializer` (asserted for every DTO by
  `DeviceDtoSerializationTests` and `WorkflowDtoSerializationTests`). Collections are `IReadOnlyList<T>` and
  `Dictionary<,>`. A member added within a version is additive: a reader that predates it ignores it, and a result of a
  worker that predates it reports the default.
- `[Flags]` enums for options (`DeviceCommandOptions`, `DeviceConfigOptions`).
- Hashes are 64-character **upper-case** hex strings everywhere (compare with `ConfigHash.AreEqual`, which ignores
  case).
- Request DTOs are credential-free by construction, and a reflection test enforces it
  (`DeviceDtoSerializationTests.RequestContracts_HaveNoCredentialMembers`; [section 9](09-security-model.md#9-security-model)).
- Failures that a result reports instead of raising carry `FailureKind` (`DeviceFailureKind?`) and `IsRetriable`
  (`bool?`) as `init` properties next to `ErrorCode` ([section 11.4](#114-failure-taxonomy)).
- `DeviceProbeResultV2.Port` and `DeviceDetectResultV2.Port` report the port the call went to, as the
  `IDeviceEndpointResolver` of the credential domain resolves it (and the log text `host:port` of the steps uses the same
  value). A port that is not resolved, because the protocol declares no default and none is configured, is `0` and never a
  guess; a nullable port is a later version of the DTO. The failed probe that the `Device/WaitUntilReachable` workflow and orchestration build from a
  raised failure carries the port of the target, or `0` when it names none: a body cannot ask the endpoint resolver, and it states no port of its own.
- XML docs are mandatory.

### 11.4 Failure taxonomy

A failing step throws a `StepFailureException` whose **reason starts with `[NT:<Code>]`**, followed by the optional
tokens below and a scrubbed, one-line, bounded (1,024 characters) message. The exception carries a `FailureDetails`
built from the same reason (`NetTillerFailure.Create`): `ErrorType` is the full type name of the underlying cause (or
`NetTillerFailure`'s own, for a request-validation failure with no specific cause), `ErrorMessage` is the reason,
`IsNonRetriable` is set from the code, and `Properties["code"]` holds the bare code. **Never the `StepFailureException`
constructor that
takes an inner exception**: that overload records the cause's own message and stack trace verbatim, which for a
device-originated cause could carry secrets the caller never had a chance to redact; only the already-scrubbed,
already-bounded reason is ever recorded. A `[NT:` in message text that came from a device is rewritten to `[NT.`, so
device text cannot pass for a code or a token, and every control character in it (C0 including NUL, BEL, ESC, tab, CR
and LF; DEL; C1; the Unicode line and paragraph separators) becomes a space, so an escape or OSC sequence reaches no
terminal or log viewer. The raw exception is never attached (Core exceptions can carry device output). The reason is
read with a plain linear scan for `[NT:<letters>]` (`NetTillerFailure.TryParseReason`), not a regular expression: the
readers run in workflow bodies (the retry predicate), where a wall-clock match timeout could decide differently on two
replays of the same reason. The engine surfaces the failure to an awaiting workflow as `StepFailedException` (reusing
the step's `FailureDetails`), or as `SubWorkflowFailedException` one level up when it escapes a child workflow uncaught
(also reusing it, and its own `FailureDetails.InnerFailure` chain); `NetTillerFailure.TryGetCode` and
`NetTillerFailure.IsNonRetriable` read any of these three shapes (message, `FailureDetails`, the `InnerFailure` chain,
aggregate or inner exceptions, to a bounded depth) and are what `StepRetryPolicy.ShouldRetry` plugs into.

**Rollback and partial tokens.** A step that can change the device writes what it knows about the device into the
reason, right after the code and before the message, so that a bound that cuts a long message cannot cut a token off.
The order is `[NT:Code] [NT:Rollback=...] [NT:Partial=Yes] message`:

| Token | Meaning | `GetRollbackOutcome` | `IsRollbackAttempted` | `IsPartiallyApplied` |
|---|---|---|---|---|
| none | The step made no claim about the device: nothing was accepted (a failure before the first line, a rejected first line), the device holds none of the lines it accepted (a confirmed discard), or the operation cannot change the device. | `NotNeeded` | `false` | `false` |
| `[NT:Rollback=RolledBack]` | The rollback lines were sent and are in effect. | `RolledBack` | `true` | read from `[NT:Partial=Yes]` (the steps do not write both) |
| `[NT:Rollback=Failed]` | The rollback lines were sent and did not succeed (rejected, read failed, cut off by the deadline, or reached only an uncommitted candidate). | `Unknown` | `true` | read from `[NT:Partial=Yes]` |
| `[NT:Rollback=Unknown]` | The device may hold part of the change and no rollback was sent (none requested, none possible, a commit of unknown outcome, a defect after the session opened). | `Unknown` | `false` | read from `[NT:Partial=Yes]` |
| `[NT:Partial=Yes]` | The device still holds configuration lines it accepted, and no rollback is confirmed. Lines that a confirmed discard of the candidate or the abort of a FortiOS block took off again do not count. | not read | not read | `true` |

The tokens have the shape of a code but are not codes: `TryParseReason` and `TryGetCode` skip them and still find the
code. When a reason carries several rollback tokens, the most cautious wins (`Failed`, then `Unknown`, then
`RolledBack`), so a reason is never read as a rollback in effect when it also says that it failed. Absence of the
partial token is not a statement that the device is untouched. A reason that carries only the token of the former
contract version for a successful rollback reads as `NotNeeded`. The helpers `NetTillerFailure.FormatReason` and
`NetTillerFailure.Create` (overloads that take the rollback outcome, `partiallyApplied` and `rollbackAttempted`) write
the tokens; the readers are `GetRollbackOutcome`, `IsRollbackAttempted` and `IsPartiallyApplied`.
Examples of reasons that the steps raise:

```text
[NT:ConfigRejected] [NT:Rollback=RolledBack] The device rejected the configuration line 'bogus'. The rollback commands were applied.
[NT:ConfigRejected] [NT:Rollback=Unknown] [NT:Partial=Yes] The device rejected the configuration line 'bogus'. Configuration lines had been accepted and no rollback commands were requested, so the device may hold part of the change.
[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] The step exceeded its timeout of 00:05:00 while a commit was requested, so the commit may or may not have been applied. Verify the device configuration before retrying.
```

Which failures carry a token follows the operation. Only the steps that can change the device write one: the three of NetTiller below, and the writes of a pack:

- **Config/Send** decides itself for a failure that happens while its lines are being sent (the rollback state of
  [section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). Any other failure goes through the executor, which adds
  `[NT:Rollback=Unknown]` when the session was already open and the failure is a commit of unknown outcome or has no
  classification of the library (a defect), and no token otherwise (a failure to connect or authenticate, a refused
  option, a failure to enter configuration mode).
- **Config/Save** and **Config/Commit** go through the executor's default rule: a failure that the executor classifies (an
  exception of the library or of the runtime, or the step timeout) carries `[NT:Rollback=Unknown]` unless the library
  says that the failure left the device untouched (`DeviceStateImpact.None`). The refusals of the step itself carry no
  token: request validation, and a commit on a platform whose candidate belongs to the session.
- **RestConf/Put, Patch, Post and Delete** (the RESTCONF pack, [section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue))
  declare `ChangesDevice = true` and no commit, so they take the same default rule as Config/Save and Config/Commit: a
  failure after the request was sent carries `[NT:Rollback=Unknown]` unless the library says that the failure left the
  device untouched, as a refusal of the device does. The refusals of the step itself (request checks, a request that the
  client refuses before it connects) carry no token. A failure of a `Post` or a `Patch` after the request was sent that does
  not prove a refusal is reported as `UnknownAfterChange` and carries the token.
- **NetConf/ApplyChange, ApplyConfirmed, ConfirmCommit, CancelCommit and DiscardChanges** (the NETCONF pack,
  [section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)) declare `ChangesDevice = true`, so a failure after
  the first write carries `[NT:Rollback=Unknown]` unless the library says that the failure left the device untouched, as a
  refused lock does. `ApplyConfirmed` also declares a requested commit, so a deadline that elapses is `CommitOutcomeUnknown`.
- The other steps never change the device and write no token; so do `RestConf/Get`, `RestConf/GetCapabilities`,
  `NetConf/GetCapabilities`, `NetConf/Get` and `NetConf/GetConfig`.

The answer comes from the failure data of the library exception, never from message text.

**Failure data in results.** A result that reports a failure instead of raising it says more than its code. The
data is read from the data that the NetTiller library puts on its own exceptions (`NetTillerException.FailureKind`,
`IsRetriable`, `DeviceStateImpact`, [section 4.1](04a-client-and-sessions.md#41-client-api-versus-session-api)), so the library's classification
is the single source. `DeviceFailureKind` mirrors the library's kinds name for name and value for value (a test pins
that the two lists stay in step) and adds `StepTimeout = 100`, the failure that the step raises itself when its own time
limit elapses:

| Result | `FailureKind` | `IsRetriable` |
|---|---|---|
| `DeviceProbeResultV2`, `DeviceDetectResultV2` (`Connected = false`) | The library's kind, or `StepTimeout`; for a probe that Core reported without an exception, the kind of the exception type name Core reports. | The library's flag; for a reported probe, the retry class of `ErrorCode`. |
| `DeviceConfigResultV2` (`ErrorDetected`) | `ConfigRejected`. | `false`. |
| `DeviceCommandResultV2` (`ErrorCode` set) | Always `null` from this worker: a command rejected by the error pattern and a parse that did not succeed are findings of the step, not failures of the library, and a failure of the library is raised. | The retry class of `ErrorCode` (`CommandRejected`, `TemplateNotFound` and `ParseFailedAfterChange` false, `ParseFailed` true). |

`null` in both members means there is no failure. Retriable does not mean safe to repeat for a change of configuration:
check the rollback outcome and the partial flag of the failure first. A consumer that switches over `DeviceFailureKind`
needs a default arm, because values may be added.

| `DeviceFailureKind` | Code | Retriable (library) |
|---|---|---|
| `Unknown` | `Unknown` | no |
| `ConnectFailed` | `ConnectFailed` | yes |
| `ConnectTimeout` | `Timeout` | yes |
| `AuthenticationFailed` | `AuthFailed` | no |
| `HostKeyRejected` | `HostKeyRejected` | no |
| `ReadFailed` | `ReadFailed` | yes |
| `ReadTimeout` | `Timeout` | yes |
| `OutputLimitExceeded` | `OutputLimitExceeded` | no |
| `PromptNotFound` | `PromptNotFound` | yes |
| `ModeChangeFailed` | `ConfigRejected` | no |
| `ConfigRejected` | `ConfigRejected` | no |
| `CommitOutcomeUnknown` | `CommitOutcomeUnknown` | no |
| `DeviceBusy` | `DeviceBusy` | yes |
| `Unsupported` | `Unsupported` | no |
| `FileTransferFailed` | `TransferFailed` | yes |
| `LeaseStoreUnavailable` | `LeaseStoreUnavailable` | yes |
| `LockoutGuard` | `AuthFailed` | no |
| `AuthorizationDenied` | `AuthorizationDenied` | no |
| `ProtocolError` | `ProtocolError` | no |
| `StepTimeout` | `Timeout` | yes |

The code and the flag of this table are those of a failure that came before anything that may change the device was
sent, or in a call that only reads. After such a send the library reports a failure as not retriable, and a connect or
read timeout, a connection failure (typically a failed write) and a lost prompt then carry `TimeoutAfterChange`,
`ConnectionLostAfterChange` and `PromptLostAfterChange`; another failed read (a channel closed during a reply included)
is `ReadIncomplete` or `PatternTimeout`. The kind does not change. A command step whose commands are not declared as
reading also reports its own time limit and any other timeout that is not the library's as `TimeoutAfterChange`, and a
failure that nothing classifies as `UnknownAfterChange`, whether or not anything had been sent; an unknown failure that
the library itself calls retriable, or says left the device untouched, stays `Unknown`.

`LockoutGuard` is the refusal of a connection guard that protects an account from a lockout ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). It
keeps the code `AuthFailed`, because the exception is an authentication exception, and the kind tells the refusal of the guard
apart from a refusal by the device. A refinement that sits on an exception instance is not visible by the type name that a probe
result carries, so a probe of a locked-out device reports `AuthenticationFailed`, while a step that holds the exception reads the
kind `LockoutGuard` from it. `LeaseStoreUnavailable` is a failure of the infrastructure around the device, not of the device or of
the request ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)): it is raised only by a worker whose lease coordinator keeps its leases in a
store, and not for the calls that only read (a configuration read, a probe, a detection), which go on under the limit of the
worker.

The retry flag of a result and the retry class of its code (the table below, which a workflow's retry policy reads) are
two views of one fact and agree for every library exception except in these cases: an exception that carries no better
type is not retriable for the library but maps to `Unknown`, which the retry policy treats as retriable because nothing
says that a retry cannot help (a command step whose commands may change the device reports `UnknownAfterChange` then,
unless the device was not touched); a mode failure that is not an enable failure is `ModeChangeFailed` in the library and
`ConfigRejected` here, the coarse code for it; and a file-transfer, busy or lease-store failure that the library reports
as not retriable, because something that may change the device was sent before it, keeps its retriable code.

| Code (`DeviceErrorCodes`) | Raised for | Retry class |
|---|---|---|
| `AuthFailed` | `DeviceAuthenticationException`, a connection guard's lockout refusal (kind `LockoutGuard`) included; a failed enable-mode step (`DeviceModeKind.Enable`) | non-retriable |
| `HostKeyRejected` | `DeviceHostKeyException` | non-retriable |
| `Unsupported` | `DeviceUnsupportedException` (including a connection over Telnet while Telnet is not allowed, a domain that selected no session protocol, a driver that does not support the protocol of the domain, and a refusal by governance: a command policy, an approval hook or a session write gate said no, or the actor of the call could not be determined); request policy violations; request validation (command-count and inline-size limits, negative timeouts, control characters in a command or configuration line, a blank command, guard command, remote or local path, an empty or `null`-element command list, an upload with neither or both of `LocalPath` and `InlineContentBase64`: a request no retry can fix, so it is never an unclassified `ArgumentException`, which the retry policy would repeat; one that escapes from elsewhere is a defect and stays `Unknown`); invalid or too-slow request patterns (the pattern is checked before the session opens; a regex timeout inside Core on the request's own error or expect pattern maps here too, one on a pattern of the driver or of the prompt does not: it is a read failure, `PatternTimeout` or `ReadFailed`); a configuration send with lines to `linux`, `generic`, `generic_termserver` or `terminal_server` that has neither an `ErrorPattern` nor `NoDefaultErrorPattern`; a `DiscardCandidateOnError` that cannot be honoured (no `CommitAfter`, `StayInConfigMode`, no `ErrorPattern`, a device type that cannot discard its candidate, a candidate that already holds changes); `ConfirmedCommitMinutes`; `Config/Commit` on session-scoped platforms; a verification whose output the worker cut (`Config/Push`, [section 12](12a-catalogue-replay-and-push-flow.md#12-workflows)) | non-retriable |
| `ConfigRejected` | `DeviceConfigException`; a configuration-mode failure; the commit-safety guard; a `Config/Get` reply that is blank or reads as a rejection (`% Invalid input`, `Permission denied`, and the like: an unreadable configuration is never returned as a snapshot) | non-retriable |
| `CommandRejected` | The request's `ErrorPattern` matched a command's output | non-retriable |
| `TemplateNotFound` | No parser registered, or no template for the device type and command | non-retriable |
| `CommitOutcomeUnknown` | `DeviceCommitOutcomeUnknownException` (both `CommitConfirmed` shapes, also when its inner failure is a flood); the step's `StepTimeout` elapsing while a commit may have been sent (a push that commits, once every line was written; a commit-only call) | non-retriable |
| `OutputLimitExceeded` | `DeviceOutputLimitExceededException`: a read grew beyond `NetTillerOptions.MaxBufferedOutputLength` (the message names the limit, never the output) | non-retriable |
| `ConnectFailed` | `DeviceConnectionException` (other than a connect timeout) before anything that may change the device was sent, or in a call that only reads | retriable |
| `Timeout` | Connect or read timeout before anything that may change the device was sent, or in a call that only reads; `TimeoutException`; cancellation that is not the engine's; the step's `StepTimeout`, whatever was sent (no commit requested, or none could have been sent yet: see 11.2). A command step whose commands are not declared as reading reports its limit, and a timeout that is not the library's, as `TimeoutAfterChange` | retriable |
| `DeviceBusy` | `DeviceBusyException` (no session slot in `SessionAcquireTimeout`; a connection guard that refused the attempt as busy) | retriable |
| `TransferFailed` | `DeviceFileTransferException`, local I/O failure in a file step | retriable |
| `ReadFailed` | `DeviceReadException` that is neither a timeout nor an output-limit failure and that the library calls retriable: the channel was closed by the device while the call only read, or a regular expression of the driver or of the prompt timed out | retriable |
| `ReadIncomplete` | Any other `DeviceReadException` that the library reports as not retriable (`IsRetriable` `false`): the output stopped at a pager or at a question of the device, or the read failed, other than by running out of time, after a command or something else that may change the device was sent (a channel that the device closed while a reply was read included). Read the device before sending it again. The reads that the product's own workflows make are the exception ([section 12](12a-catalogue-replay-and-push-flow.md#12-workflows)) | non-retriable |
| `PatternTimeout` | A regular expression of the driver or of the prompt timed out and the library reports the failure as not retriable (`IsRetriable` `false`; its `FailureKind` stays `ReadFailed`), because what had been sent may have taken effect: read the device before sending it again. The reads that the product's own workflows make are the exception ([section 12](12a-catalogue-replay-and-push-flow.md#12-workflows)) | non-retriable |
| `TimeoutAfterChange` | A connect or read timeout that the library reports as not retriable, because something that may change the device had been sent: a configuration line, a save, or a command not declared as reading. Also, for a command step whose commands are not declared as reading, its own `StepTimeout` and any timeout that is not the library's, whether or not anything had been sent. Read the device before sending anything again. The `StepTimeout` of the other steps stays `Timeout`, and a timeout after a commit line was written is `CommitOutcomeUnknown` | non-retriable |
| `ConnectionLostAfterChange` | A `DeviceConnectionException` that the library reports as not retriable for the same reason, typically a write that failed. A channel that the device closed while a reply was read is `ReadIncomplete` | non-retriable |
| `PromptLostAfterChange` | A `DevicePromptNotFoundException` that the library reports as not retriable for the same reason | non-retriable |
| `ParseFailedAfterChange` | The causes of `ParseFailed`, for a command that was not declared as reading: it was sent and may have changed the device, and only the parse of its output failed. Read the device before sending it again | non-retriable |
| `UnknownAfterChange` | The causes of `Unknown`, for a command step whose commands are not declared as reading (a parser or a driver factory of the host that throws, a transcript that cannot be kept): what had been sent is not known. An unknown failure that the library calls retriable, or says left the device untouched, stays `Unknown`. Read the device before sending anything again | non-retriable |
| `LeaseStoreUnavailable` | `DeviceLeaseStoreException`: the store behind the lease coordinator could not be reached and the request failed closed, so no lease was granted and the device was not contacted | retriable |
| `PromptNotFound` | `DevicePromptNotFoundException` before anything that may change the device was sent, or in a call that only reads | unclassified |
| `ParseFailed` | A command declared as reading (`DeviceCommandIntent.ReadOnly`) was sent, and a template matched but did not fit its output, or ran without a record and the run does not count as an empty parse, which is a success ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output); the message is the parser's own text, see 11.2) | unclassified |
| `VerifyFailed` | A guard `RequireMatches` not met; a workflow guard precondition or verification that did not pass | unclassified |
| `Unknown` | Anything unrecognized; a command step whose commands may change the device reports `UnknownAfterChange` instead (above) | unclassified |

There are **three** groups over the twenty-five codes of `DeviceErrorCodes`: fifteen non-retriable, six retriable and
four unclassified. The fifteen non-retriable codes are exactly those in `NetTillerFailure.IsNonRetriableCode`. The workflows'
read-only retry (`ShouldRetry = !IsNonRetriable`) still retries the four *unclassified* codes, because "not classified as
non-retriable" means the retry policy applies. New codes may
be added later; callers must tolerate unknown values (`DeviceErrorCodes.IsKnown`).

A workflow reads a failure from the exception the engine hands it:

```csharp
// In a workflow body (context: the WorkflowRunContext, target: a DeviceTargetV2, request: a DeviceConfigRequestV2).
// A read-only step may be retried with a policy that skips what a retry cannot fix. The request declares that the
// command only reads: without that, a read that times out after the command was sent is not retriable.
StepRetryPolicy retry = new(TimeSpan.FromSeconds(5), maxAttempts: 3)
{
    ShouldRetry = exception => !NetTillerFailure.IsNonRetriable(exception),
};
INetTillerCommandSteps reads = context.CreateRetryableClient<INetTillerCommandSteps>(retry, target.ServiceKey);
DeviceCommandRequestV2 show = new("show version") { Intent = DeviceCommandIntent.ReadOnly };
DeviceCommandResultV2 version = await reads.SendCommandV2Async(show).ConfigureAwait(true);

// A change is not retried blindly: the failure says what is left on the device.
INetTillerConfigSteps changes = context.CreateClient<INetTillerConfigSteps>(target.ServiceKey);
try
{
    DeviceConfigResultV2 result = await changes.SendConfigV2Async(request).ConfigureAwait(true);
}
catch (Exception exception) when (NetTillerFailure.TryGetCode(exception, out string? code))
{
    NetTillerRollbackOutcome rollback = NetTillerFailure.GetRollbackOutcome(exception);
    bool partial = NetTillerFailure.IsPartiallyApplied(exception);

    // code is a DeviceErrorCodes value; rollback and partial say whether the device may hold part of the change.
}
```

A returned result, as opposed to a raised failure, needs none of this: `DeviceConfigResultV2.Rollback` and
`RollbackAttempted` carry the rollback state as data, with `RetainedLineCount` and `LinesSent` besides.

### 11.5 `NetTillerStepOptions`

Bound under the **same name** as `NetTillerOptions` (the default instance, or the instance named by the service key).
Connection, credential, timeout, host-key, concurrency, jump-host and redaction settings are **not** here; they are
`NetTillerOptions`.

| Option | Default | Range | Meaning |
|---|---|---|---|
| `StepTimeout` | 5 min | greater than zero, at most 24 h | The overall wall-clock cap of one step invocation, including connecting: a deadline the executor links alongside the engine's own injected cancellation token, not a replacement for it (see [section 11.1](11a-registration-and-step-catalogue.md#111-registration)). Keep it above the Core read timeouts and, for commit-bearing steps, above the commit timeout (120 s by default): if it elapses first, a commit-only call, or a push that had written every line, fails as `CommitOutcomeUnknown` rather than `Timeout`, and a command step whose commands are not declared as reading fails as `TimeoutAfterChange`. Also keep it above `SessionAcquireTimeout` + `ConnectionTimeout` (30 seconds each by default) so that a device that is slow to reach stays a retriable timeout (a push cut off before its last line is a plain `Timeout`, [section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). Raise the worker's own `WorkflowWorkerOptions.GracefulStopTimeout` (default 30 s) above every domain's `StepTimeout`: a graceful shutdown fires the engine's cancellation token, and if that fires before an in-flight step's own `StepTimeout` would have, the step is stopped as a redelivered work item rather than reaching its own timeout classification. **Do not use `StepCallOptions.AttemptTimeout` for NetTiller steps**: the engine fires the same token it injects when the attempt timeout elapses, so the executor treats it as an engine cancellation, and the engine records a retriable `StepTimeoutException` with no `[NT:]` code. A retry policy built on `NetTillerFailure.IsNonRetriable` then retries a push that may have committed, bypassing the commit-safety reasoning above entirely. Size `StepTimeout` instead. |
| `MaxOutputLength` | 65,536 | 1 to 4,194,304 | Characters of command and configuration output returned in a result; longer output is truncated and flagged (`OutputTruncated`). |
| `MaxBatchOutputLength` | 262,144 | 1 to 16,777,216 | Cumulative characters of output returned by one `Command/SendBatch`. Each output is still capped by `MaxOutputLength`; the output that crosses the budget is cut off and later outputs are dropped (an empty output), all flagged `OutputTruncated`; an output that the request suppressed is not counted and not marked. Every command still runs and is judged on the full output (error pattern, parser); only the returned text is limited. |
| `MaxParsedRecords` | 10,000 | 1 to 1,000,000 | Parsed records returned by one command step invocation (a batch shares the limit). A record is kept whole or not at all; past the limit the records are dropped and `ParsedTruncated` is `true`. |
| `MaxParsedLength` | 1,048,576 | 1 to 16,777,216 | Estimated size of the parsed records of one invocation: the characters of their keys and values plus a small fixed allowance per entry. The first record that does not fit ends the records and sets `ParsedTruncated`; a single record larger than the limit yields no records. |
| `MaxConfigLength` | 1,048,576 | 1 to 4,194,304 | Characters of the redacted configuration text in a snapshot; the hash covers the full text. |
| `ConfigHashKey` | `null` | base64 text of at least 16 bytes, or unset | Key of the keyed hash (HMAC-SHA256) for a request that sets `KeyedHash`; unset, such a request fails with `[NT:Unsupported]` before a device is contacted. Never part of a request or a result, and scrubbed from every text. |
| `MaxInlineTransferBytes` | 65,536 | 0 to 1,048,576 | Decoded size cap of an inline (base64) upload; `0` disables inline uploads. |
| `MaxCommandsPerRequest` | 500 | 1 to 10,000 | Commands accepted in one batch, configuration or rollback request; over it is `[NT:Unsupported]`. |
| `AllowRequestConnectionOverride` | `false` | | Whether a request may override host, port or device type; `true` lets a request redirect the configured credentials to any host and port ([section 11.6](#116-request-override-policy)). |

A validator reports every violated rule together, prefixed with the domain name in brackets for a keyed one. File steps
use a longer timeout (`NetTillerStepExecutor.FileStepTimeout`) so the short default does not cut a legitimate transfer
off: the greater of `StepTimeout` and `SessionAcquireTimeout` (when finite and positive) + `ConnectionTimeout` +
`FileTransferTimeout` + `SessionCloseTimeout` + `NetTillerOptions.FileTransferCleanupTimeout` (30 seconds), capped at
about 24.8 days. The last two are what a transfer that hit `FileTransferTimeout` still spends before it reports: the
bounded close of its SCP connection and the cleanup of a partial file (for a staged Linux upload, the staged file and
its directory), so the step timeout cannot replace that report. With the defaults that is 31 minutes 40 seconds.
Lower `NetTillerOptions.FileTransferTimeout` to bound transfers more tightly.

The read limit of Core, `NetTillerOptions.MaxBufferedOutputLength` (16 Mi characters by default,
[section 3](03-options.md#3-options-and-validation)), also applies to the steps of a domain; `NetTillerStepOptions` has no
option for it and a request cannot change it. A command that exceeds it, or a configuration send whose output does,
fails with a `DeviceOutputLimitExceededException`, which is `[NT:OutputLimitExceeded]` here: non-retriable, because the
same command floods the same buffer again (once a commit was sent the failure stays `CommitOutcomeUnknown`,
[section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)). Raise the option for a domain whose commands legitimately print more.

### 11.6 Request-override policy

`NetTillerRequestPolicy` turns a request's `Connection` into a credential-free `DeviceTarget`: the target never carries
credentials, which come from the options of the credential domain or its credential provider
([section 1.3](01-standalone-use.md#13-using-the-client)). With `AllowRequestConnectionOverride = false` (the default, so a request can reach only the
configured host), a request that names a host, port
or device type **different from the configured one** fails with `[NT:Unsupported]`; the message names the kinds that
differ (host, port, device type, Enter sequence) and never quotes the values, and it says so when no host is configured. A value that
equals the configuration is not an override, and "equals" is decided on the values Core resolves:

- the host and the device type are compared without regard to case;
- the Enter sequence is compared as characters (a name such as `CRLF` is read first) with what the configuration gives the
  device type of the request: the entry of `NetTillerOptions.EnterSequences` for it, else `NetTillerOptions.EnterSequence`
  ([Enter sequence](03-options.md#enter-sequence)). A configuration that sets none has nothing to match, so any value a
  request names counts as an override, even one that equals the platform's own; a value that is not valid does too;
- the port is compared with the port the call would use, as the `IDeviceEndpointResolver` of the credential domain answers it:
  `NetTillerOptions.Port` when it is set, otherwise the default port of the session protocol of the domain (the `DefaultPort`
  option of the protocol, else the constant of its package: 22 for SSH, 23 for Telnet). The steps hold no port number of their
  own. A request that names port 22 in a domain that selected SSH is therefore not an override even when `Port` is unset. A
  domain whose protocol declares no default port, or that selected none, has no port to match, so any port a request names is
  an override. A call that has no host at all (none configured, none requested) is refused because of that, whatever port it
  names: the endpoint of a call is not resolved without a host, so the policy does not compare the port, and the refusal says
  that no host is configured.

A value that equals the configuration is resolved to the configured value (the target then holds no port or device
type, so Core applies its configured defaults), and the host is spelled as configured. Because the workflows always send
the host, port and device type of their target, a domain that configures its single device (`NetTillerOptions.Host`) can
disable overrides and still run them; a domain with no configured host cannot, since its requests must name one.

Other rules:

- **Telnet.** The policy does not judge the protocol. Whether the domain allows Telnet is the business of the
  Telnet package, which the client consults when it connects: a connection over Telnet is
  refused unless `TelnetOptions.Allow` is set (`UseTelnetProtocol`, [section 9](09-security-model.md#9-security-model)), before any socket is
  opened, and the step reports the refusal as `[NT:Unsupported]`. A domain that selected no protocol is refused with the fixed
  text that says to select one with the matching `Use...Protocol` verb. When overrides are disabled, the "overrides disabled"
  failure comes first.
- **Shape.** An overridden host must be a non-empty name of at most 253 characters without whitespace or control
  characters, a device type at most 64 letters, digits, `_` or `-`, a port 1 to 65535, an Enter sequence that is `CR`, `LF`, `CRLF` or one or
  two carriage return or line feed characters; otherwise `[NT:Unsupported]`. The
  step checks the shape together with the rest of its request ([section 11.7](#117-request-validation)), and the policy
  checks it again after the override decision.

### 11.7 Request validation

`DeviceRequestValidation` (a public static class of `NetTiller.Workflow.Abstractions`) holds the rules of what a step
request may contain, so that a workflow and a worker apply the same ones. Every method is pure: it reads the request
and the limits it is given (the worker's `MaxCommandsPerRequest` and `MaxInlineTransferBytes` are parameters), and it
reads neither the driver registry, nor the platform of a device, nor the clock. A rule that needs the worker's drivers
(a commit that would be lost, a save that a platform cannot do) stays in the worker, and so does the compilation of
the regular expressions of a request.

| Method | Checks |
|---|---|
| `ValidateCommandRequest` | The command is not blank and has no control character; the read timeout is not negative; the connection override is well formed. |
| `ValidateCommandBatchRequest(request, maxCommands)` | At least one command, at most `maxCommands`, none `null`; no control character in any command (the message names its position); the read timeout; the connection. |
| `ValidateConfigRequest(request, maxCommands)` | The commit and read timeouts; at least one configuration line and at most `maxCommands`, none `null`, no control character; the rollback lines (none required, same bounds); the guard command is not blank and has no control character; the options against each other (`DiscardCandidateOnError` needs `CommitAfter`, cannot be combined with `StayInConfigMode`, and needs an `ErrorPattern`); the connection. |
| `ValidateCommitRequest` | The commit timeout; the connection. |
| `ValidateUploadRequest(request, maxInlineBytes)` | The remote path is not blank; exactly one of `LocalPath` and `InlineContentBase64`; an inline upload is enabled (`maxInlineBytes` above zero), is valid base64, and has a decoded size within the cap; the connection. |
| `ValidateDownloadRequest` | The remote and local paths are not blank; the connection. |
| `ValidateConnection` | A host that is a non-empty name of at most 253 characters without whitespace or control characters, a port from 1 to 65535, a device type of at most 64 letters, digits, `_` or `-`, an Enter sequence that is `CR`, `LF`, `CRLF` or one or two carriage return or line feed characters (a fixed text that never quotes it). Whether an override is allowed at all is the policy of [section 11.6](#116-request-override-policy), not judged here. |

- **Steps without request fields.** Config/Get, Config/Save, Connection/Test, Device/Detect and Port/Profile have no field of their
  own to check; their connection override is checked by the target resolution, the policy first and then the shape.
- **A control character** is anything `char.IsControl` accepts except a tab, and a trailing CR or LF is allowed (the
  session adds its own): an embedded line break would run several commands, so each command is a separate list element.
  The rule is the one Core applies.
- **All problems at once.** A method returns every problem it found, at most
  `NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES` (20), in a fixed order, so that a caller fixes the whole request
  in one go; the list is empty when the request is valid. `DeviceRequestValidation.Join` joins them with `"; "` and
  cuts the text to `MAX_VALIDATION_TEXT_LENGTH` (1,024) characters, ending in `...` when cut. The messages name a field,
  an index or a limit and never quote a command, a line, a path or a pattern.
- **In the steps.** The step raises one `[NT:Unsupported]` failure that holds the joined problems, before it resolves
  the target and before the executor starts. The worker's own refusal of `ConfirmedCommitMinutes` ("Confirmed commits
  are not supported by this worker.") is appended to the same list for Config/Send and Config/Commit. A refusal is
  deliberately not an `ArgumentException`: such an exception carries no code, so a retry policy that retries what it
  does not know would repeat a request that no retry can fix.
- **In the workflows.** The workflow inputs have validators of their own that report problems the same way: an
  `ArgumentException` whose message is `Join` of the problems, raised before anything is scheduled
  ([section 12.1](12a-catalogue-replay-and-push-flow.md#121-catalogue)).
- **What the steps add.** The patterns of a request (`ErrorPattern`, `ExpectPattern`, the guard patterns) are compiled
  by the step with `RegexOptions.Multiline | CultureInvariant` and a one-second match timeout, and refused as
  `[NT:Unsupported]` when they are not regular expressions; the commit-safety guard and the other rules that need a
  driver are described under [section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue) and [section 8.1](08-commit-model-safety.md#81-the-guard-rule).

### 11.8 Secret and output hygiene

Device output and workflow history share one serialization surface: whatever a step returns, or puts in a failure
reason, is persisted verbatim and stays in the workflow instance store until it is purged. The steps therefore scrub,
sanitize and cap every text that leaves them. The rules below are those of the step layer; the redaction of
configuration snapshots and the other masking of Core are in [section 9](09-security-model.md#9-security-model).

**What is scrubbed.** Each credential domain has one scrubber, built from the secrets its options hold, the `Password`,
`PrivilegedModeSecret`, `PrivateKey` and `PrivateKeyPassphrase` of `NetTillerOptions`, and from the secrets the session protocol of the
domain contributes through `ISecretsContributor` (the SSH package contributes the `Password`, `PrivateKey` and
`PrivateKeyPassphrase` of the jump host, `SshOptions.JumpHost`; Telnet contributes none). The steps read the contributors
of their own credential domain when the executor is created and reference no protocol package. The scrubber is the masker
of `SecretMasker.ForCredentialDomain`: it replaces every occurrence of a secret with `***`, comparing case-sensitively,
and occurrences that overlap or touch share one mask. A secret of four characters or more is replaced wherever it
occurs; a secret of one to three characters is replaced only as a whole token (the characters next to it are not letters,
digits or underscores, a masked character not counting), so a short password that is echoed on its own is masked and `ab`
inside `table` is not. A
multi-line secret such as a PEM key is scrubbed whole, line by line (lines of at least eight characters), in its form with
`\n` (backslash and n) instead of the line breaks, and unwrapped (every line break removed, at whatever line width the
text is wrapped). The jump host secrets are scrubbed only for a domain that selected SSH with
`UseSshProtocol` (selecting another protocol removes the contributors of the domain). Two kinds of secret are **not known** to it: the credentials that an
`IDeviceCredentialProvider` supplies per device, and the content of a key file that an option only names by a path
(`PrivateKeyPath`). Core scrubs the secrets it uses from its own messages; the step scrubber is the second line, so a
host that must not rely on the first line alone supplies such secrets as option values.

**Where it is applied.** The scrubber runs before any cap, so a secret that straddles a cap is still removed whole.

| Text | Treatment |
|---|---|
| Command output, configuration push output | Scrubbed, then capped at `MaxOutputLength` (a batch also at `MaxBatchOutputLength`). Omitted when the request says so (`SkipOutput`). |
| Prompt of a command or a probe | Scrubbed, capped at 256 characters. |
| Parsed records | The values and list items are scrubbed; the keys are not. Bounded by `MaxParsedRecords` and `MaxParsedLength`. |
| Configuration snapshot | Redacted by Core, then scrubbed and capped at `MaxConfigLength`; the hash covers the full unredacted text. |
| Rejected configuration line (`ErrorLine`) | Scrubbed, on one line, bounded to 256 characters. |
| Any message in a result or a failure reason | Scrubbed; `[NT:` becomes `[NT.`; every control character becomes a space; bounded to 1,024 characters (ending in `...` when cut). |

Command output is **not redacted** unless the domain sets `NetTillerOptions.RedactCommandOutput` (default `false`).
Without it, a command whose output is a configuration (`show running-config` sent with Command/Send) returns the device
text, less the scrubbed secrets of the domain. With it, the command and configuration steps receive text that Core has
already redacted with the rules of a snapshot, the echo of a masked line, the parser input and the parsed records
included, and the step scrubber and the caps apply on top. A recording of the sessions is refused beside the option.
The option does not cover a transport or session factory of the host that records or hands out text on its own, a
session that the client did not open, the contents of a transferred file, or free-form text that quotes a secret in a
form no rule knows, and redacted text cannot be restored to a device. [Section 9](09-security-model.md#9-security-model) holds the full list
of what is covered, refused and not covered. Read configurations with Config/Get either way. The request text is
persisted as the caller wrote it: `Command`, `Commands`, `RollbackCommands`, the guard and `CommitComment` must never
carry a secret.

**Messages and device text.** The messages of request validation, of an output limit, of a regular expression that
timed out and of a commit that completed before a later step failed are fixed text. A rejection of a configuration line
names the rejected line; when the rejection reaches the executor as a Core exception (a refused commit, for example),
the matched error of the device follows it. Both pass through the rules above. The `Error` of a parse failure carries
the parser's own text ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)).

**Logs.** The failure log of a step has no message and no exception for a classified failure. The Error line for an
`Unknown` or `UnknownAfterChange` failure (a defect) does carry its exception, and the step passes it through a sanitizer first: an exception
chain that contains a socket exception or a type of an SSH library (`GoldBull.Ssh`, or `Renci.SshNet` in a transport of your own), whose messages can hold text the
device or the peer sent, is replaced by a stand-in that names only the types; and an exception whose text, with its
inner exceptions and stack trace, holds a secret of the domain is replaced by a stand-in with the type name and the
scrubbed message ([section 10.3](10a-instruments-and-logging.md#103-logging)).

`NetTillerSecretGateTests` searches the results, the failure reasons and details, and every log entry for each kind of
secret (device password, enable secret, private key, passphrase, and the three secrets of the jump host) while a fake
client echoes the secret on every path that returns or raises text.

### 11.9 Telemetry of the steps

Every step run is wrapped in one span, records four instruments, and writes one log line when it fails. The tables are
in the sections of the telemetry chapter; this section lists what is specific to the steps.

- **Spans** ([section 10.4](10b-tracing-and-transcripts.md#104-tracing)). The span is named `nettiller.step.<operation>`; the built-in steps have
  eleven operations (`command.send`, `command.send_batch`, `connection.test`, `device.detect`, `port.profile`,
  `config.send`, `config.get`, `config.save`, `config.commit`, `file.upload`, `file.download`), started from the
  activity source `GoldBull.NetTiller` of the Core client, so it is the parent of the Core spans of the call. The step
  name and version, the operation, the bounded device type and the workflow instance and execution ids (copied from the
  span that is current) are attributes; the ids are attributes of the span only. A failure sets `error.type` to the
  `[NT:Code]`; no message, command, output or secret is recorded. A contributed step
  ([section 18](18-satellite-authoring.md#18-satellite-authoring-guide)) is metered under the operation that its name derives (`sample.echo` for
  `Sample/Echo`), and its span carries no step name or version attribute.
- **Instruments** ([section 10.2](10a-instruments-and-logging.md#102-workflow-step-instruments)). `step.nettiller.<operation>.runs`, `.failures`,
  `.active` and `.duration`, tagged with the bounded device type, the operation and the outcome, on the shared workflow
  infrastructure meter. A run that is cancelled by the engine counts as a failure, and so does a probe or detection that
  returns `Connected = false`.
- **Logs** ([section 10.3](10a-instruments-and-logging.md#103-logging)). One Warning line per failed attempt (code, operation, device type, and the
  host and port of the device), logged under the category `GoldBull.NetTiller.Workflow.Steps`; an `Unknown` (or `UnknownAfterChange`) failure is
  logged at Error with its sanitized exception. A step cancelled by the engine logs nothing: it is no failure of the
  device.
- **What is not recorded.** A request that fails validation or is refused by the override policy ends before the
  executor starts ([section 11.7](#117-request-validation)): the step layer records no span, no measurement and no log
  line for it (the engine records the failed step itself, see
  [workflow observability](../workflow/store-and-observability.md#8-observability)). A request pattern that is not a
  regular expression is refused inside the run, and so is logged once and counted as a failure. A
  `StepFailureException` that an operation raises itself passes through the executor unlogged; the push paths that
  raise one for a failed attempt (a guard precondition that was not met, a push that was under way) log it where they
  raise it, once.

The workflows record nothing of their own ([section 12.2](12a-catalogue-replay-and-push-flow.md#122-replay-safety)); the steps carry the telemetry. The step
test doubles are described in section 13.3 of `docs/dev/nettiller/testing.md`.
