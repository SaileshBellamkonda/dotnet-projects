# NetTiller — Client API and sessions

## 4. Sessions, the client API and parsing

### 4.1 Client API versus session API

There are two levels, and the difference matters for secrets and for connection reuse.

| | `INetTillerClient` | `DeviceSession` |
|---|---|---|
| Lifecycle | One call = resolve the target, check the request, resolve credentials, run the operation filters, take a slot on the device, connect, run, close, release the slot. | You own it: obtained inside `ExecuteAsync` (or from `OpenAsync`, [section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)), disposed when the delegate returns (or the lease ends). Not a DI service. |
| Concurrency | Thread-safe singleton. | One operation at a time; do not use a session concurrently. |
| Output | Command output as the device printed it, after sanitizing (line breaks normalized, escape sequences removed on the platforms that need it, the echo and trailing prompt stripped by default). Not redacted unless `NetTillerOptions.RedactCommandOutput` is on (below). | Same, plus low-level primitives. |
| Configuration text | `GetConfigAsync` returns a `ConfigSnapshot` (redacted per `RedactConfigSecrets`). | `GetConfigAsync` returns the text itself, **unredacted** unless `RedactCommandOutput` is on. |
| Errors | Throws `NetTillerException` subclasses (table below), and `ArgumentException` for arguments that are refused before anything is sent (a malformed command or configuration line). | Same. |

**Redacted command output.** `NetTillerOptions.RedactCommandOutput` (default `false`) makes the sessions that the client
opens mask the device text they hand out: command output, the prompt, parsed records and the parse error,
configuration, commit and mode output, the command, matched text and output of a `DeviceConfigException`, the partial
output of a timed-out read and the prompt of a probe. While it is on, `DeviceSession.ReadAsync`, the facilities of a
leased session, a driver operation whose result is not text and a configuration line that holds `<redacted>` are
refused, as is a send once the session has sent more secret lines than it can remember. A reply that was not whole (a
timing or `ReplyEndPattern` read, a timeout) has its unfinished last line masked; after such a reply, a failed operation or
a raw write, the next reply is masked as a whole and the session pool does not reuse that session. [Section 9](09-security-model.md#9-security-model) says what is covered and what
is not.

`INetTillerClient` methods:

| Method | Does |
|---|---|
| `SendCommandAsync(target, command, CommandOptions? = null, ct)` | One command; returns `CommandResult`. |
| `SendCommandsAsync(target, IReadOnlyList<string>, CommandOptions? = null, ct)` | Several commands over one connection, one result per command, in order. A command that throws ends the batch, and the results of the commands that ran are then not returned. A reply that holds one of `CommandOptions.FailedWhenContains` is a failed result and not an exception: the batch goes on, or, with `StopOnFailed`, ends after that result and returns the results up to and including it ([section 4.2](#42-command-options-and-results)). An empty list returns an empty list without connecting. |
| `SendConfigAsync(target, IReadOnlyList<string>, ConfigOptions? = null, ct)` | Enter configuration mode, send, exit, optionally save or commit. Refuses a line that is not one line of printable text ([section 4.2](#42-command-options-and-results)) and applies the commit-safety guard ([section 8](08-commit-model-safety.md#8-commit-model-safety)), both before credentials are looked up or anything is opened. |
| `GetConfigAsync(target, ConfigSource = Running, ct)` and `GetConfigAsync(target, source, ConfigRetrievalOptions, ct)` | Read the configuration as a `ConfigSnapshot` ([section 4.3](#43-configuration-snapshots)). |
| `TestConnectionAsync(target, ct)` | Probe connectivity, authentication and the prompt: one Enter is sent to find the prompt, no command is run, and enable mode is not entered. Connect-phase failures are returned as data (`Connected = false`, `Error`, `ErrorKind`, and for a rejected host key the presented fingerprint); configuration problems (no host, no credentials, unsupported device type, no pin under Strict) throw. |
| `TransferFileAsync(target, FileTransferRequest, ct)` | SCP upload or download ([section 6](06-file-transfer.md#6-file-transfer)). |
| `ExecuteAsync<T>(target, Func<DeviceSession, CancellationToken, Task<T>>, ct)` | Run a multi-step flow on **one** connection. The session is in enable mode first when a secret is configured. |
| `DetectDeviceTypeAsync(target, DeviceTypeDetectionOptions? = null, ct)` | Find the device type by probing ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection)). |

`INetTillerDeviceClient.OpenAsync` returns a session that the caller holds
([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).

Configuration-level problems (missing host, credentials, unsupported device type, Strict without a fingerprint) throw
before anything is opened. A call checks its request before it looks up the credentials: the arguments, the target
(host, device type, port) and the text of the request (the command, or the configuration lines, which
`SendConfigAsync` inspects before it resolves the target), then the commit-safety guard and the options the platform
cannot honour. For the members that send a command of the caller, the command policies judge the text next to that check
([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)); the actor of the call is resolved once, after that check and before the policies and the credentials
([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)). The credentials, the operation filters, the device slot, the connection guards
([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)), the connection and the operation follow, and the session asks its write gate
([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)) before it writes the text of the caller. Save
and commit requested through `ConfigOptions` happen inside the session's `SendConfigAsync`; the client never saves
or commits a second time.

Use `ExecuteAsync` for anything that needs the session: read the unredacted configuration, stage a candidate and
commit it in a later step, send several kinds of operation in a row, or call the low-level primitives.

```csharp
string commitOutput = await client.ExecuteAsync(target, async (session, ct) =>
{
    await session.SendConfigAsync(lines, new ConfigOptions { ExitConfigMode = false }, ct);   // stage on a commit platform
    return await session.CommitAsync(comment: "CHG0012345", cancellationToken: ct);
}, cancellationToken);
```

`DeviceSession` (namespace `GoldBull.NetTiller.Core.Sessions`) has a deliberately small public surface:

| Member | Does |
|---|---|
| `SendCommandAsync(command, CommandOptions? = null, ct)` | One command, returns `CommandResult`. |
| `SendConfigAsync(IEnumerable<string>, ConfigOptions? = null, ct)` | Configuration lines with optional save and commit ([section 4.2](#42-command-options-and-results)). Does not enforce the persistence rule of [section 8.1](08-commit-model-safety.md#81-the-guard-rule), because a session can stage a candidate and commit it in a later step; it does refuse `SaveAfter` before the first line on a platform that has no save command: always on `generic`, `linux`, `fortinet` and `mikrotik_routeros`, and on `cisco_xr`, `juniper_junos` and `paloalto_panos`, where a commit is what persists, whether or not the send commits. On `vyos`, `huawei_vrpv8` and `nokia_srl` it refuses `SaveAfter` on a send of lines that does not commit, because the save would not hold them, and any save without a commit while lines of an earlier send of the session are not committed. |
| `GetConfigAsync(ConfigSource = Running, ct)`, `GetConfigAsync(source, ConfigRetrievalOptions?, ct)` | The configuration text itself, unredacted unless `RedactCommandOutput` is on. A reply with no text, or one that reads as a rejection, throws `DeviceConfigException` ([section 4.3](#43-configuration-snapshots)). |
| `CommitAsync(string? comment = null, ct)`, `CommitAsync(comment, TimeSpan? commitTimeout, ct)`, `CommitAsync(CommitRequest, ct)` | Commit on a commit-model platform. `CommitRequest` has `Comment`, `Timeout`, `ConfirmDelay` (a trial commit that the device rolls back unless confirmed) and `Check` (validate only). A request the platform cannot honour is refused before anything is sent ([section 8](08-commit-model-safety.md#8-commit-model-safety)). |
| `EnterConfigModeAsync(string? configCommand = null, ct)`, `ExitConfigModeAsync(ct)` | Move between modes. |
| `WriteAsync(string data, ct)`, `ReadAsync(ct)`, `AsTypedLine(string)` | Raw channel access: text is written exactly as given with no line terminator and is not checked, `ReadAsync` returns what is available without waiting (it is refused while `RedactCommandOutput` is on), and after raw access the session cannot tell where the shell is. A raw call is an operation like the others: a raw call while another operation (or another raw call) runs throws `InvalidOperationException`, and one on a closing or closed session throws `ObjectDisposedException`; a close that starts while a raw call runs waits for it and cancels it when the wait runs out. |
| `IsEnabledAsync(ct)` | Whether the session is privileged. It is not a passive check: it sends the Enter key and reads the prompt that answers, and output that arrived and was not read is consumed and lost to later reads. The write gate is not asked about that write. A platform without a privileged mode answers `true` without writing. |
| `StripPrompt(text)` | Takes the prompt off the end of a text the way the engine does (and, on the platforms that repeat it inside the output, every other line that begins with the prompt). It does not touch the device. A pattern of the platform that runs out of match time raises a `DeviceReadException` that is not retriable (impact `None`). |
| `ConfigLinesSent`, `IsShellStateKnown`, `NoteOperationFailure(Exception)` | Failure bookkeeping, below. |
| `DisposeAsync()` | Closes the session (graceful logout when the shell state is known), bounded by `SessionCloseTimeout`. A close that finds an operation running refuses new operations, waits up to half of the timeout for the operation, then cancels it and gives it a tenth of the timeout to let go; a driver that restores a setting of the device (FortiOS paging) then finds the prompt again and runs its cleanup, any other driver gets its transport aborted, and an operation that never lets go has the transport aborted and a warning logged (event 2006). The Enter that asks for the mode before the logout is skipped when the last prompt still shows the base mode ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)). |
| `CreateAsync(IDeviceTransport, DeviceConnectionOptions, ct)` (static) | Builds a session over a transport you provide. A session built this way enforces a write gate only when `DeviceConnectionOptions.WriteGate` is set (the client sets it from the gates of the container, for every session it opens), and no connection guard asks about it: a guard is asked by the client where it connects, and a hand-built session is not a connect of the client ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate), [section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). |

Entering and leaving the privileged mode and saving without a send are not public session members: the client enters
enable mode when a secret is configured, and `ConfigOptions.SaveAfter` saves. The prompt is found by the engine;
`CommandResult.Prompt` reports it.

**Failures inside `ExecuteAsync`.** A session call that fails judges the failure itself. After a timeout, a
cancellation, a closed channel or an output limit the session is poisoned and aborts its transport (a driver whose
cleanup restores a device setting keeps the connection for the cleanup), and the close writes no logout. After a
failure judged from a complete reply (an invalid argument, a refused mode, an unsupported request, a rejected
configuration line) the session stays usable and logs out gracefully. The client also reports every exception that
leaves the delegate to the session (`DeviceSession.NoteOperationFailure`); that call only marks the session and does
not abort the transport, and it ignores a failure the session judged harmless. An operation that **returns** a result
instead of rethrowing calls `session.NoteOperationFailure(exception)` itself only for a failure of its own that no
session call raised, so that the close skips the logout. Do not send another command on a session after a caught
timeout or cancellation. `session.IsShellStateKnown` tells what the session concluded (it never becomes true again
once false). `session.ConfigLinesSent` is what a failed `SendConfigAsync` had written; it counts the line that the
device rejected, so it is **not**, by itself, a test that inverse lines are safe to send
([section 4.2](#42-command-options-and-results) says how to read it; [section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue) shows the
workflow-step rule).

**Exception types.** Every error NetTiller raises is a `NetTillerException`; a cancellation is an
`OperationCanceledException` and never a `NetTillerException`. Each exception reports its classification as data, so a
caller branches on it without matching types or text: `FailureKind` (`NetTillerFailureKind`), `IsRetriable`, and
`DeviceStateImpact` (`None`: nothing was sent that could change the device; `Unknown`: the device may or may not have
changed; `Changed`: it is known to hold a change). The values come from one table keyed by the exception type, with one
rule on top of it: once a session operation has sent something that may change the device (a command of your own that you
do not declare as reading with `CommandOptions.Intent`, because the session never reads that from the text, a
configuration line, a commit, the save, a write of a driver operation, a raw write and the raw reads that follow it, a
command of a file transfer that creates, moves or deletes on the device),
none of its failures is retriable, whatever its type (a read that timed out, a lost connection or a lost prompt included),
and its impact is `None` only where the device itself confirmed that it holds nothing of what was sent. A later failure of
a command batch, or of an `ExecuteAsync` operation, is judged by what had been sent before it. A failure before the first
such write, while the prompt is found or the mode is entered for example, keeps the values of the table, and so does a
failure of a call that only reads: a command you declare as reading (`CommandIntent.ReadOnly`,
[section 4.2](#42-command-options-and-results)), a configuration retrieval (with your command too), a probe, a detection
and a commit check. The table:

| Exception | `FailureKind` | Retriable | Impact | Raised when |
|---|---|---|---|---|
| `DeviceConnectionException` | `ConnectFailed` | yes | `Unknown` | The connection cannot be opened or was lost, or the target is unusable (no host, a port out of range, no port where the protocol has no default). A connect failure reports `Unknown` even where nothing can have changed, a server that disconnects during the key exchange or right after the login included: the conservative choice. Also the base of the next three. |
| `DeviceConnectTimeoutException` | `ConnectTimeout` | yes | `None` | The connection was not established within `ConnectionTimeout`. |
| `DeviceAuthenticationException` | `AuthenticationFailed`; `LockoutGuard` when a connection guard refused the attempt as locked out | no | `None` | The device rejected the credentials, none are configured, a secret could not be resolved, a login did not finish in time, or a session whose transport authenticates while it connects (SSH) is asked for a new password because the password of the account has expired. `IsDeviceRefusal` is `true` only where an attempt reached the device and the device refused the credentials it was given (what a lockout guard counts); it is `false` for every other cause, and on the exception of a guard that refused the attempt (`LockoutGuard`), because the device was not contacted. |
| `DeviceHostKeyException` | `HostKeyRejected` | no | `None` | The presented host key is not pinned or does not match (`HostKeyName`, `PresentedFingerprintSha256`). |
| `DeviceReadException` | `ReadFailed` | yes | `Unknown` | The channel closed mid-read, a pattern could not be evaluated, or `ThrowOnParseError` found no structured result ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). Also the base of the next two. A reply that stopped at a question the device waits at or at a pager prompt is a `DeviceReadException` too, but it sets `IsRetriable` to `false` (and the impact `None` for the question about a missing argument; `Unknown` for a confirmation), see [section 4.2](#42-command-options-and-results). So does a pattern that runs out of match time once something that the device may act on was written: a command of the caller that is not declared as reading, a configuration line (and everything after the first one), a save, or any write of a driver's own operation. One that runs out before that (finding the prompt, entering a mode) stays retriable, and so does one in a configuration retrieval, with the command of the platform or with one you name, because the call only reads. |
| `DeviceReadTimeoutException` | `ReadTimeout` | yes | `Unknown` | No answer within the read timeout (`PartialOutput`). |
| `DeviceOutputLimitExceededException` | `OutputLimitExceeded` | no | `Unknown` | More output than `MaxBufferedOutputLength` (`Limit`); the message quotes none of it. |
| `DevicePromptNotFoundException` | `PromptNotFound` | yes | `None` | No device prompt could be found. |
| `DeviceModeException` | `ModeChangeFailed`; `AuthenticationFailed` when `Kind` is `Enable` | no | `Unknown`; `None` for `Enable` | The session could not enter or leave a mode (`Kind`: `Enable`, `Config`). A wrong enable secret is deterministic and not retriable. |
| `DeviceConfigException` | `ConfigRejected` | no | `None` when `RetainedLineCount` is 0, `Changed` when it is above 0, else `Unknown` | The device rejected a line, a commit, a save or a configuration retrieval, or the guard refused a change that would not persist (`Command`, `MatchedError`, `Output`, `LineIndex`, `RetainedLineCount`). |
| `DeviceCommitOutcomeUnknownException` | `CommitOutcomeUnknown` | no | `Unknown`; `Changed` when `CommitConfirmed` | The commit was sent and its outcome is not known, or it completed and a later step failed ([section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)). |
| `DeviceBusyException` | `DeviceBusy` | yes | `None` | No slot of the device became free within `SessionAcquireTimeout`, a channel beyond `MaxConcurrentChannels` was asked for, the device refused another channel on the connection, or a connection guard refused the attempt as busy (a rate limit, a circuit breaker, a guard that failed; the connect retry does not repeat it). |
| `DeviceUnsupportedException` | `Unsupported` | no | `None`, except a configuration line that the session write gate refused after earlier lines were written: `None`, `Changed` or `Unknown`, by what the driver says the device holds ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)) | The request cannot be carried out by this platform or with these options, the credential domain selected no session protocol or the driver does not support it, Telnet is not allowed, or governance refused the request: a command policy, an approval hook or a session write gate denied it, or the actor of the call could not be determined (fixed text with a reason code, [section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)). |
| `DeviceFileTransferException` | `FileTransferFailed` | yes | `Unknown` | A file transfer failed ([section 6](06-file-transfer.md#6-file-transfer)). |
| `DeviceLeaseStoreException` | `LeaseStoreUnavailable` | yes | `None` | The lease store behind the lease coordinator could not be reached, so no lease was granted and the device was not contacted; raised only with a coordinator that keeps its leases in a store ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)). |

A plain `NetTillerException` is `Unknown`, not retriable, impact `Unknown`. A subclass in another assembly takes the
row of its nearest listed base type. New `NetTillerFailureKind` values may be added, so a caller that switches over
them needs a default arm. Messages are fixed text that names a category, an endpoint or a device type and never quotes
device output, a command, a configuration line or a credential; the data a caller may need is on properties
(`PartialOutput`, `Command`, `Output`), and treating those as sensitive is the caller's decision.

### 4.2 Command options and results

`CommandOptions` (an immutable record, `null` means the defaults; the setters validate when a value is assigned):

| Option | Default | Meaning |
|---|---|---|
| `ReplyEndPattern` | `null` | Regular expression that ends the read; the device prompt when `null`. A command that names a pattern is not watched for a question of the device or for a pager prompt (see below). |
| `ReadTimeout` | `null` | Maximum wait. When `null`: `NetTillerOptions.ReadTimeout` (10 s unless configured) in pattern mode, 120 s in timing mode. Zero waits without a limit; a negative value is rejected when it is set, with an `ArgumentOutOfRangeException` whose `ParamName` is the property name (as is a negative `QuietPeriod`). It also bounds the wait for the command echo: the echo is awaited for `min(10 s, effective read timeout)` (a zero read timeout leaves it at 10 s), so a device that never echoes fails a call with a short `ReadTimeout` at about that time with `DeviceReadTimeoutException`. |
| `ReadUntilQuiet` | `false` | Quiet-period reads instead of prompt/pattern reads. |
| `QuietPeriod` | 2 s | Quiet period that ends a timing read (not negative). |
| `MaxBufferedOutputLength` | `null` | Most characters of output collected for this command before its end is detected, the echo included; `null` uses `NetTillerOptions.MaxBufferedOutputLength`. At least 1 (rejected when set otherwise). Exceeding it fails the command with a `DeviceOutputLimitExceededException` that never quotes the output. |
| `RefreshPrompt` | `true` | Before the command is written, send one Enter and read the prompt the device has now; the reply ends at that prompt, in any of its modes. A device that shows no prompt within the read timeout of the connection is sent the command all the same. Not done with `ReplyEndPattern`, for a timing read, or for a command that changes the context of the device (`PromptSpec.ContextSwitchPattern`). |
| `StripPrompt` / `StripCommandEcho` / `AppendEnter` | `true` | Remove the trailing prompt; remove the command echo; submit the command (white space at its end removed, one Enter appended; off writes exactly the given characters, but the Enter of `RefreshPrompt` is still written before them when the prompt is refreshed). |
| `VerifyCommandEcho` | `null` | Mode default: on in pattern mode, off in timing mode. |
| `ParseOutput` | `false` | Parse the output into structured records with the configured parser ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). |
| `TemplateName` | `null` | Explicit template; otherwise looked up by platform and command. |
| `ThrowOnParseError` | `false` | Throw on a parse failure instead of returning raw output with `ParseError` set. |
| `FailedWhenContains` | `null` | Non-empty texts that mark a reply as failed when its output contains one of them (ordinal comparison, so case and white space matter; an empty or `null` text is refused when the option is set). The result then has `Failed` set and `FailureMatch` holds the first text of the list that matched; nothing is thrown. The parser does not run on a failed reply. |
| `StopOnFailed` | `false` | A batch (`SendCommandsAsync`) ends after the first result that has `Failed` set: the remaining commands are not sent and the results that ran, the failed one last, are returned. No effect on a single command, and none without `FailedWhenContains`. A command that throws ends the batch whatever this says. |
| `DryRun` | `false` | Plan the command without sending it ([section 4.13](04g-connection-guard-dry-run-and-fleet.md#413-dry-run)). |
| `Intent` | `CommandIntent.MayChange` | What you declare about the command; it decides only whether a failure after the command was written can be retried. With `MayChange` no failure of the call is retriable once the command was written, and in a batch or an `ExecuteAsync` operation every later failure is judged the same way. With `ReadOnly` a failure keeps the retriability of its type, so a read that timed out or a closed channel can be tried again; a reply that stopped at a pager or at a question of the device stays not retriable, and no reply becomes a success. The session never infers it from the text, and nothing else reads it: the write gate, a command policy, approvals, redaction and the session record treat the command the same. |

A command must be **a single line**: `SendCommandAsync` refuses (with an `ArgumentException`, before anything is sent
and without quoting the command) a command that contains a control character other than a tab, apart from a trailing
line break (the Enter key of a command sent with `AppendEnter = false`). An embedded line break would run the text after
it as a second command; NUL, escape, Ctrl-C and the other control characters are refused too, so use
`DeviceSession.WriteAsync` for raw keystrokes. `SendCommandsAsync` checks all commands before the first is sent and
names the number of the offending one. Reply-end patterns are not restricted: they are matched against the output and
never written to the device.

**Configuration input follows the same rule, line by line.** `SendConfigAsync` and
`INetTillerClient.SendConfigAsync` refuse a `null` line, a line that contains a control character other than a tab (a
line break inside the line, NUL, escape, DEL, the C1 controls; a trailing line break is allowed) and a
`ConfigOptions.ConfigModeCommand` that does, with an `ArgumentException` before anything is written: its `ParamName`
is `commands` (`options` for the `ConfigModeCommand`), its message names the number of the offending line and never
quotes it, and `ConfigLinesSent` stays `0`. Every line is inspected before the first is sent, so a bad line 500 does
not leave the device with the 499 before it. The check runs in `SendConfigAsync` before credentials are looked up (so
a request with an unknown device type is refused without connecting as well) and again in `SendConfigAsync` before
it enters configuration mode. It inspects the text, not its meaning: a multi-line banner is sent as **one element per
line**, a banner delimiter written as a raw ETX (`0x03`) character is refused like any other control character (a
printable delimiter, the two characters `^C` included, is not), and the regular-expression options of `ConfigOptions`
(`ErrorPattern`, `PromptSuffix`, `EchoBypassPattern`) are not restricted, because they are never written to the device.
`EnterConfigModeAsync(configCommand)` applies the rule to its argument. The `Config/Send` workflow step applies the
same rule to its configuration, rollback and guard lines before it opens a session (`[NT:Unsupported]`,
[section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)).

`CommandResult` carries `Command`, `Output`, `Prompt`, `Duration`, `StartedAt` and `FinishedAt` (read from the
`TimeProvider` of the session), `Parsed` (`IReadOnlyList<ParsedRecord>?`), `ParseError`, `Failed` and `FailureMatch`, and, for
a dry run, `IsDryRun` and `PlannedText` ([section 4.13](04g-connection-guard-dry-run-and-fleet.md#413-dry-run)). A device that does not like a command usually still
answers it with an error text, and that is not an exception: the device accepted the line and said no. A command the device
rejects therefore returns its (error) output, unless the caller lists the error texts it knows in `FailedWhenContains`: a reply
that contains one of them comes back with `Failed` set and the text that matched in `FailureMatch`. The comparison runs on `Output`
as returned, after the echo and the prompt were removed as the options say, so the echo of a command whose own text holds a listed
word does not fail it unless `StripCommandEcho` is off. A caller that does not list texts has to detect a rejected command itself (the
`ErrorPattern` of a workflow step request does it for the steps).

**A reply that stops where the device waits for input.** A device that asks a question on the line (RouterOS prints the
name of a missing argument and a colon, `interface: `; FortiOS asks for the password of the administrator or for `y` or
`n`) or stops its output at a pager (`-- [Q quit|D dump|right]`)
draws no prompt, and whatever is written next is taken as the answer. A platform that has such a stop describes it
(`PromptSpec.ArgumentQuestionPattern`, `PromptSpec.PagerPattern`, [section 14.1](14-adding-a-platform.md#141-what-a-descriptor-expresses-and-what-needs-a-hook)),
and then the read of the reply of `SendCommandAsync` in pattern mode (which `GetConfigAsync` uses as well) and of each
line of `SendConfigAsync` ends there too. The reads of a timing command (`ReadUntilQuiet`), of the setup, of a mode change,
of a commit and of a save are not watched. The session does not treat that reply as complete:

- It answers in the one way that ends the command and writes nothing else: the interrupt sequence of the terminal
  (`TerminalSpec.InterruptSequence`, Ctrl-C by default) for the question, `PromptSpec.PagerQuitKey` (`q` by default,
  written alone, no Enter) for the pager. The key is written only after the pager prompt was seen, because a `q` typed
  at the command prompt lands on the command line and spoils the next line.
- It reads on to the prompt, and throws a `DeviceReadException` that is not retriable (`DeviceStateImpact.None` for the
  question about a missing argument: nothing was applied). A platform whose question asks for a confirmation instead
  (`PromptSpec.ArgumentQuestionAsksConfirmation`) may already have acted: the message then quotes the question, the
  impact is `DeviceStateImpact.Unknown`, and the session types no password, `y`, `n` or empty line. The output the pager cut short is never returned as if it were complete. The session
  stays usable and logs out gracefully. When no prompt comes back after the answer, the failure is a
  `DeviceReadTimeoutException` (it quotes the question of a confirmation) and the shell state is no longer known.
- In `SendConfigAsync` the line that left the device waiting is rejected whatever the error pattern says: a
  `DeviceConfigException` whose `Command` is that line and whose `MatchedError` is the text the device waited at
  (`interface:`); the lines after it are not written and the lines before it stay on the device.
- The pager prompt counts at once; the question only after the channel stayed silent for 500 ms, because the text of
  a question (`Flags: `) also fits the end of a chunk that holds the first half of a line of a listing, and a prompt
  that arrives in that time wins.
- A caller that passes `CommandOptions.ReplyEndPattern` is not watched: it named the end of the reply and keeps the
  question or the pager open for itself to answer.

Of the platforms that NetTiller ships, `mikrotik_routeros` describes the question about a missing argument and the
pager, and `fortinet` a question that asks for a confirmation: `Please enter current administrator password: ` or a
line that ends in `(y/n)`.

`ConfigOptions` (an immutable record; `null` means the defaults):

| Option | Default | Meaning |
|---|---|---|
| `EnterConfigMode` / `ExitConfigMode` | `true` | Enter configuration mode before, leave it after. A session driven directly on a platform whose uncommitted lines are discarded when it leaves configuration mode does not leave it unless `CommitAfter` is set, and a send whose commit the device refuses or declines leaves it whatever the option says ([section 8](08-commit-model-safety.md#8-commit-model-safety)). |
| `ReadTimeout` | `null` | Wait for the echo of each line, and again for its reply; `ConfigReadTimeout` (15 s unless configured) when `null`. Zero waits without a limit. A negative value is rejected when it is set (`ArgumentOutOfRangeException`, `ParamName` `ReadTimeout`), so it cannot fail a read after the first line was written (the workflow steps also reject it before a session opens). |
| `StripPrompt` | `false` | Remove the trailing prompt line from the output. |
| `ConfigModeCommand` | `null` | Override the command that enters configuration mode (for example an Arista `configure session name`). A single line without control characters other than a tab; anything else is refused before anything is written (`ArgumentException`, `ParamName` `options`). |
| `VerifyCommandEcho` | `true` | Verify each command's echo; one command that `EchoBypassPattern` selects (by default a line that starts with the word `banner` followed by one space) turns it off from that line to the end of the set; the lines in front of it are verified. |
| `ErrorPattern` | `null` | Regular expression detecting a rejected line, matched (multiline) against the echo and the reply of each line after that line was written. `null` (the default) uses the sending driver's own default pattern, when it has one; `""` turns detection off explicitly, the same null/empty convention as `EchoBypassPattern`; a non-empty value of your own always wins. Four platforms (`linux`, `generic`, `generic_termserver`, `terminal_server`) have no default (unbounded false-positive risk), so a send with lines and `null` there is refused with a `DeviceUnsupportedException` before anything is written, a dry run included (a send with no lines is not): pass a pattern of your own, or `""` to accept that no rejection is detected. A pattern, yours or the driver's, that runs out of its match time on a reply stops the send with a `DeviceReadException` around a `RegexMatchTimeoutException` that is not retriable: it is not known whether the device accepted the line, the lines written up to then are on the device, and nothing is discarded or committed. A pattern that judges the reply of a save fails the same way (after a commit, as every later step that fails does, [section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)). |
| `PromptSuffix` | `#` | Alternate end of the reply to a line: the reply also ends where the output ends with this text (matched literally, blanks after it ignored); `null` or `""` for none. |
| `EchoBypassPattern` | `null` | Regular expression of the command from which on echo verification is off: the first line it matches and every line behind it. It replaces the default rule and is searched anywhere in each line (case matters unless the expression says otherwise). `null` uses the default rule, a line that starts with the word `banner` followed by one space (case matters, no white space in front); `""` bypasses nothing. An expression that is not valid, or that takes too long on a line, fails the send with `DeviceReadException`. |
| `SaveAfter` | `false` | Save the configuration after a successful send. Refused with `DeviceUnsupportedException` on a platform with no save command (IOS-XR, Junos, PAN-OS, `linux`, `fortinet`, `generic`, `mikrotik_routeros`): `SendConfigAsync` and the `Config/Send` step refuse it before connecting. A session driven directly refuses it before the first line on the platforms that take effect as the lines are entered and have nothing to save (`linux`, `fortinet`, `generic`, `mikrotik_routeros`: the message says that there is no save command and that configuration takes effect as the lines are entered); on IOS-XR, Junos and PAN-OS, where a commit is what persists, it refuses it before the first line as well, with or without `CommitAfter` (the message says that a commit is what persists). On VyOS, Huawei VRPv8 and Nokia SR Linux it refuses it before the first line on a send of lines without `CommitAfter`, and a save without lines while the session holds lines of an earlier send that are not committed ([section 8.1](08-commit-model-safety.md#81-the-guard-rule)). The save runs after configuration mode is left, so `SaveAfter` together with `EnterConfigMode` and without `ExitConfigMode` is refused with `DeviceUnsupportedException` **before anything is sent**, by a session as well. A save-only call (`EnterConfigMode` and `ExitConfigMode` both off) is not affected. |
| `CommitAfter` | `false` | Commit after a successful send (commit-model platforms). |
| `CommitComment` | `null` | Commit comment/description. With `CommitAfter`, a comment the platform cannot carry is refused **before anything is sent** with `DeviceUnsupportedException`; the message names the rule and never quotes the comment. Ignored without `CommitAfter`. |
| `CommitTimeout` | `null` | Wait for each reply of the commit; the platform default (120 s on every built-in commit platform) when `null`. Zero waits without a limit. A negative value is rejected when it is set (`ArgumentOutOfRangeException`, `ParamName` `CommitTimeout`). |
| `DryRun` | `false` | Plan the send without writing it ([section 4.13](04g-connection-guard-dry-run-and-fleet.md#413-dry-run)): the request is checked, the write gate and the command policies judge the text, and the call returns the lines that a real send would have written. |
| `AutomaticRollback` | `true` | Junos and PAN-OS only: a committing send discards its lines after a rejected line, a line the write gate refuses or a refused commit, when the candidate was clean before it, `ExitConfigMode` is on and no line is a commit command ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). After any other failure, and with `false`, they stay pending. |
| `DiscardCandidateOnError` | `false` | Junos and PAN-OS only, the strict form of the automatic rollback: discard the shared candidate configuration when a line is rejected. Refused with `DeviceUnsupportedException` before anything is written unless `CommitAfter` is set, `ExitConfigMode` is on, `ErrorPattern` names a pattern of your own, there is at least one line, **no line is a commit command**, and the platform can discard its candidate. Before the first line the session reads the candidate and **refuses the send with `DeviceUnsupportedException` when it already holds uncommitted changes** (no configuration line is written and nothing is discarded, so the pending lines stay; the session reads the candidate in configuration mode, which it enters first when it is not in it already, and then tries to leave the mode). When a line is then rejected, the driver discards the candidate, confirms by reading it again, and `DeviceConfigException.RetainedLineCount` is `0`. A timeout, a lost prompt, a closed connection, an output limit and an unknown commit outcome never discard; a refused commit discards when the lines still read as pending. **The commands that read and discard the candidate are unverified against real devices** (scripted transcripts only): a device that answers differently makes the send refuse or the discard stay unconfirmed. |

`ConfigResult` carries `Output`, `Saved`, `Committed` and `Duration`, and, for a dry run, `IsDryRun` and `PlannedLines`
([section 4.13](04g-connection-guard-dry-run-and-fleet.md#413-dry-run)); it also declares `ErrorDetected` and
`ErrorLine`, but the built-in session never sets them, because a rejected line does not return: on a detected error
the session stops at that line, makes a best-effort attempt to leave configuration mode (when `ExitConfigMode` is on),
and throws `DeviceConfigException` with the command, the matched text and the output so far (its `Command`,
`MatchedError` and `Output` properties). Its message never contains the command text.

`DeviceSession.ConfigLinesSent` is the number of configuration lines that the last `SendConfigAsync` call has
written, each counted from the start of its write and taken off again if that write fails (it is reset at the start of every call; entering or leaving
configuration mode, the commit and the save are not lines). **A rejected line counts**: the error pattern is checked
on the reply, after the line was written. The count is therefore not the number of lines the device accepted, and it
must not be used alone to decide that inverse lines are safe:

- `0` after a failure means no line was written (a refused line or option, a failure to enter configuration mode, a
  read timeout before the first write), so there is nothing to undo. A line whose write itself failed is not counted,
  although the device may have received part of it.
- After a `DeviceConfigException` raised for a line (its `Command` is that line, trimmed) the device accepted
  `ConfigLinesSent - 1` lines: `1` means that the **first** line was rejected and the device is untouched, so inverse
  lines such as `no ntp server X` would remove configuration that was there before. A `DeviceConfigException` from a
  commit or a save that the device refused names the commit or save command, comes after every line was accepted, and
  takes nothing off. Core says which it is: `DeviceConfigException.LineIndex` is the zero-based position of the
  rejected line and is `null` for a commit or save refusal (and for a configuration retrieval that read as an error).
- `DeviceConfigException.RetainedLineCount` says how many of the leading lines the device is **still expected to hold,
  as far as the driver knows**, after the driver's own cleanup: by default `LineIndex` (the lines before the rejected
  one); `0` where the cleanup discarded them, that is after a confirmed discard on Junos or PAN-OS (`AutomaticRollback` or `DiscardCandidateOnError`) and, on the platforms
  whose candidate is private to the session (IOS-XR, VyOS, Huawei VRPv8 and Nokia SR Linux), when the session left
  configuration mode after the rejection, which drops the candidate (a session that stays in configuration mode, as a
  direct send without `CommitAfter` does on these platforms, still holds the lines and reports `LineIndex`); on
  FortiOS the number of lines before the outermost `config` or `edit` block that was open at the rejected line (the
  abort discarded that block); and `null` when the driver could not establish it (a discard whose outcome is not
  known, a discard or a dropped candidate although a line of the send is a commit command, a cleanup that did not
  leave configuration mode on a platform with a private candidate or did not leave the block on FortiOS, a FortiOS
  send that began inside a block an earlier send left open, or a FortiOS line that is itself an `abort`, `exit` or
  `quit` or a shortened form of a block command such as `conf`, `ed`, `en`, `nex`, `abo`). A direct caller that sends
  inverse lines itself must not undo more than those lines; the `Config/Send` step uses the count only to decide
  whether the rollback lines of the request run.
- After any other failure (a read timeout, a lost prompt, a connection that closed between two lines, a failure to
  leave configuration mode, an unsupported save) the device may have applied every counted line, so all
  `ConfigLinesSent` of them may need undoing.
- After a `DeviceCommitOutcomeUnknownException` nothing may be undone from the count: read the device back
  ([section 8.4](08-commit-model-safety.md#84-what-callers-must-do)).

Undo only when the number of accepted lines is at least `1`; that is the rule the `Config/Send` step applies
([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). `ConfigLinesSent - 1` can still be too high, on FortiOS, where the abort
after a rejected line discards the open block ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)): use
`DeviceConfigException.RetainedLineCount`. On a commit-model platform inverse lines only clean the candidate
([section 8](08-commit-model-safety.md#8-commit-model-safety)).

### 4.3 Configuration snapshots

`INetTillerClient.GetConfigAsync` reads the configuration of a device and returns a `ConfigSnapshot`. The overload
`GetConfigAsync(target, source, ct)` uses the retrieval command of the platform; the overload
`GetConfigAsync(target, source, ConfigRetrievalOptions, ct)` names the command, the read limit and the kind of hash
yourself. Both run as one client operation of kind `DeviceOperationKind.GetConfig` (it passes the operation filters of
[section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters), takes one device slot, and never uses the session pool).

| Member | Meaning |
|---|---|
| `Text` | The configuration. With `NetTillerOptions.RedactConfigSecrets` on (the default) secret lines are masked with `ConfigRedactor`, `NetTillerOptions.SecretLinePatterns` and the secret-line rules that packages added ([section 5](05-configuration-utilities.md#5-configuration-utilities)); otherwise the text is exactly what the device printed. |
| `Sha256` | The hash for drift detection: the 64-character **upper-case** hexadecimal SHA-256 of the *normalized, unredacted* text. It does not depend on redaction, and a rotated password still changes it. With a keyed hash (below) it is the HMAC-SHA256 of the same text, in the same form. |
| `IsKeyedHash` | `false` for a plain SHA-256 (the default), `true` for an HMAC-SHA256. Only hashes of the same kind, made with the same key, can be compared. |
| `Source` | The requested `ConfigSource` (`Running` or `Startup`). It labels the snapshot; when you supply a command it selects nothing. |
| `IsRedacted` | Whether the redactor ran on the text. `true` does not mean the text changed: a configuration without secrets comes back as it is. |
| `DeviceType` | The device type of the session, which selected the normalization patterns of the hash. |

**Logging a snapshot.** `ConfigSnapshot.ToString()` prints the device type, the source, the redaction flag, the length
of the text, `IsKeyedHash` and `Sha256`, and never `Text`, so a snapshot logged by accident leaks no configuration. It
does print the hash. A plain hash covers the unredacted text, so someone who holds it and can guess a low-entropy secret
can confirm the guess offline: keep a plain hash as private as the configuration when the configuration holds weak
secrets, or use the keyed hash.

**By default only these snapshots are redacted.** The raw configuration comes from `DeviceSession.GetConfigAsync` (inside
`ExecuteAsync`), and any command whose output is a configuration (`SendCommandAsync(target, "show running-config")`)
returns the text as the device printed it, unless `NetTillerOptions.RedactCommandOutput` (default `false`) is on: then
the sessions that the client opens mask that text with the same rules ([section 9](09-security-model.md#9-security-model)), and masked text
cannot be restored to a device. Use the unredacted paths only where secrets may be handled (a restorable backup) and
never log the result.

**Redaction fails closed.** `ConfigRedactor` works line by line ([section 5](05-configuration-utilities.md#5-configuration-utilities)). The client
repeats the redaction of the whole text until a pass changes nothing, at most four passes. A text that still changes
after the fourth pass has not been shown to be free of secrets, so no snapshot is made: `GetConfigAsync` throws
`DeviceConfigException` with a fixed message that holds no device text (`FailureKind` `Unknown`, not retriable). An
invalid entry of `SecretLinePatterns` is refused earlier, by the options validation
([section 3](03-options.md#3-options-and-validation)), and an invalid secret-line rule of a package when it is added.

**The hash.** The text is normalized for the device type of the session (volatile lines such as build timestamps are
dropped, line endings and trailing white space are unified; see `ConfigNormalizer` in
[section 5](05-configuration-utilities.md#5-configuration-utilities)) and hashed before redaction. The normalizer is the `ConfigNormalizer` that the container
registers: the built-in patterns (the default group of built-in volatile-line rules, which `RemoveBuiltInVolatileLineRules()` takes out and so changes every hash), plus the volatile-line rules that packages added. The rules for
a vendor's own output come with the verb that adds its driver
([section 7, Vendor packages](07a-driver-catalogue.md#vendor-packages)), so the hash of that vendor's text depends on whether the driver was
added, and `new ConfigNormalizer()` applies the built-in rules only. A keyed hash replaces the plain digest with an
HMAC-SHA256 over the same normalized text and computes no plain digest at all:

- `ConfigRetrievalOptions.KeyedHash` switches it on and `ConfigRetrievalOptions.HashKey` holds the key (a
  `ReadOnlyMemory<byte>`) of at least `ConfigHash.MINIMUM_KEY_LENGTH` (16) bytes; 32 random bytes are a good key.
- The option is all or nothing. `KeyedHash` without a usable key, and a `HashKey` without `KeyedHash`, are an
  `ArgumentException` that is thrown before the credentials are looked up and before anything is opened (also over
  Telnet). The message is fixed text and never carries the key.
- The key is only read, never copied: the caller owns the bytes and may clear them after the call. It appears in no
  `ToString()`, exception message or log line.
- Hashes made with different keys, or one with and one without a key, are not comparable.

```csharp
byte[] key = RandomNumberGenerator.GetBytes(32);   // keep it where the stored hashes are checked
ConfigRetrievalOptions options = new() { KeyedHash = true, HashKey = key };
ConfigSnapshot snapshot = await client.GetConfigAsync(target, ConfigSource.Running, options, ct);

bool same = snapshot.IsKeyedHash && ConfigHash.AreEqual(snapshot.Sha256, storedHash);   // storedHash: from your store
```

**The retrieval command.** Each driver knows the command that displays its configuration. The table lists the platforms;
one key serves every session protocol the driver supports, so the command does not depend on the protocol. Only the
generic driver is part of `NetTiller.Core`; every other device type of the table exists once the driver of its vendor
package is added ([section 7, Vendor packages](07a-driver-catalogue.md#vendor-packages)).

| Device types | `ConfigSource.Running` | `ConfigSource.Startup` |
|---|---|---|
| `cisco_ios`, `cisco_xe`, `cisco_ioswlc`, `cisco_nxos`, `arista_eos`, `cisco_asa` | `show running-config` | `show startup-config` |
| `cisco_xr`, `frr` | `show running-config` | none |
| `juniper_junos` (and `juniper`), `vyos` (and `vyatta_vyos`, `brocade_vyos`) | `show configuration` | none |
| `paloalto_panos` | `show config running` | none |
| `fortinet` | `show full-configuration` | none |
| `huawei` (and `huawei_vrp`), `huawei_vrpv8` | `display current-configuration` | `display saved-configuration` |
| `nokia_srl` | `info from running /` | none |
| `mikrotik_routeros` | `/export` (secrets are hidden unless the command carries `show-sensitive`; RouterOS keeps no separate startup configuration) | none |
| `linux` | the `RunningConfigCommand` of the driver when one is set, otherwise none | none |
| `generic`, `generic_termserver`, `terminal_server`, `endpoint_only` | none | none |

A request for a source that the platform has no command for, and a request on a platform that has none (`linux` without
a command set, `generic`), is refused with `DeviceUnsupportedException` before the credentials are looked up and
before a connection is opened, unless `ConfigRetrievalOptions.Command` names the command. A host that reads a Linux
file regularly sets the command on the driver ([section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)):

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers
        .AddLinuxDriver()     // NetTiller.Drivers.Linux
        .UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/ssh/sshd_config"));
```

**`ConfigRetrievalOptions`.** `Command` is a single line without control characters (a tab included); a blank value or a
control character is an `ArgumentException` where the value is assigned, so no second command can be smuggled in. The
command runs as an ordinary command after the session setup has turned paging off, so it can also read a part of the
configuration. `ReadTimeout` is positive (a zero or negative value is an `ArgumentOutOfRangeException` where it is
assigned); `null` (the default) uses the limit of the driver, `DeviceDriver.ConfigRetrievalTimeout`, which is 100 s on
every platform that NetTiller ships. `NetTillerOptions.ConfigReadTimeout` does not apply: it belongs to `SendConfigAsync`.

```csharp
ConfigSnapshot snapshot = await client.GetConfigAsync(
    target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config | section bgp" }, ct);
```

**The read.** The client reads on one session and enters the enable mode first when the credentials carry an enable
secret ([section 7.2](07b-platform-notes-and-experimental-drivers.md#72-enable-secrets)). Output longer than `NetTillerOptions.MaxBufferedOutputLength` ends the call
with `DeviceOutputLimitExceededException` (not retriable; the shell state is unknown afterwards).

**A reply that is no configuration is refused.** A device that answers the retrieval command with **no text**, or with a
reply that reads as a rejection, does not yield a snapshot: `GetConfigAsync` (and `DeviceSession.GetConfigAsync`) throws
`DeviceConfigException` (`[NT:ConfigRejected]` in the workflow steps) whose message names the device type and carries
neither the reply nor the command. Otherwise a login that stayed in user mode would store the rejection text as a
successful backup. Two rules decide:

- **Lines that are no configuration.** A platform can name the lines that its device prints into a session on its own
  (`ConfigRetrievalSpec.OmittedLinePattern`); they are taken out of the reply before it is judged, returned and hashed.
  Of the platforms that NetTiller ships, only `mikrotik_routeros` names any (the log lines of the router).
- **No text.** An empty or blank reply, or one that holds only `^` caret markers, is refused without any pattern (an
  empty file behind a `linux` `RunningConfigCommand` included).
- **The first line of text reads as an error.** Only the **first line of text** is searched: the first line that holds
  something other than white space and `^` caret markers (IOS, ASA, Junos and Huawei print the caret line above
  `% Invalid input detected at '^' marker.`). It is trimmed, cut to its first 512 characters and matched
  case-insensitively against three expressions; any match refuses the reply.
  1. The expression every platform shares (table below).
  2. The patterns the platform description declares for `ErrorScope.Retrieval`. Of the platforms that NetTiller ships, only
     `mikrotik_routeros` declares one.
  3. The rejection patterns the platform uses for a configuration line (`DeviceDriver.DefaultErrorPattern`, the
     `ErrorScope.ConfigLine` patterns of the description): a reply that the platform would reject as a configuration
     line is not accepted as a configuration either.

The shared expression anchors at the start of the line (blanks allowed before it):

| Form | Matches, for example |
|---|---|
| Percent-sign rejections | `% Invalid input detected at '^' marker.`, `% Incomplete command.`, `% Ambiguous command: "sh"`, `% Unknown command or computer name`, `% Authorization failed.`, `% Authorization denied for command`, `% Access denied`, `% Permission denied`, `% Unauthorized` |
| The same without the sign | `Command authorization failed.` (the bare text that IOS and ASA print when TACACS+ denies a command), `Authorization failed`, `Authorization denied`, `Incomplete command`, `Ambiguous command`; `Invalid input` and `Invalid command` only when followed by `detected`, `found`, `at`, `near`, `name`, a quote, `->`, a clause mark (`. : , ; ! ( [`) or the end of the line |
| `Error:` | `Error: Unrecognized command found at '^' position.`, `ERROR: % Invalid input detected` |
| Unknown or invalid forms | `Unknown command`, `Unrecognized command`, `Unknown action 0`, `Invalid action`, `Invalid syntax` |
| Failed commands | `Command fail. Return code -3`, `Command failed`, `Command failure`, `command parse error before 'show'` |
| Other texts | `command not found` at the end of a clause, `syntax error`, `Permission denied`, `Access denied`, `No such file or directory` |
| Shell replies | `<name>: ... command not found`, `... Permission denied`, `... No such file or directory`, `... Operation not permitted`, `... Is a directory` at the end of the line, for example `bash: show: command not found` and `cat: /etc/x: Permission denied` |

Each keyword ends at a boundary: it may not be followed by a letter, a digit, an underscore or a hyphen, so a first line
such as `Command failover enable`, `command fail-safe`, `invalid command-line option`, `unknown command-alias foo`,
`syntax errors 0`, `access denied-list`, `Ambiguous command-set` or `invalid input filter` is not a rejection.

Nothing below the first line of text is searched, so a banner or a description further down that contains the same words
(`Access denied to unauthorized users`) does not refuse a real configuration, even a configuration of a few lines; a
reply whose own first line reads that way is refused. The other side of the same rule: a rejection that follows an
unrelated first line of text (an echo that is not stripped, an asynchronous syslog line) is not seen.

**Failures by exception type.**

| Exception | When |
|---|---|
| `ArgumentNullException` | `target` or `options` is `null`. |
| `ArgumentException` | The keyed hash is on without a usable key, or a key is given without it. Before anything is opened. |
| `DeviceUnsupportedException` | The platform has no command for the source and `Command` is not set. Before anything is opened. |
| `DeviceConfigException` | The reply has no text, reads as a rejection, or the redaction does not settle (fixed messages). |
| `DeviceOutputLimitExceededException` | The output is longer than `MaxBufferedOutputLength`. |
| `DeviceReadTimeoutException`, `DevicePromptNotFoundException`, the connection exceptions | The device does not finish within the read limit, shows no prompt, or cannot be reached ([section 4.1](#41-client-api-versus-session-api)). |

A read over a protocol whose descriptor skips the pre-flight (`TransportDescriptor.SkipsConfigPreflight`, which Telnet
sets) skips the platform check and keeps the key check: the transport refuses or connects, and its message is the more
useful one.

**Verification status.** The Docker tier (`Category=Docker`) reads the output of a command and of a
`RunningConfigCommand` from an OpenSSH container. The ContainerLab tier (`Category=ContainerLab`,
section 13 of `docs/dev/nettiller/testing.md`) reads and hashes the running configuration of live VyOS, FRR and Nokia SR Linux nodes in the
configuration backup workflow. The retrieval commands, rejection rules and timeouts of every other platform are
verified against scripted devices only ([section 15](15-known-limitations.md#15-known-limitations-and-leftovers)).
