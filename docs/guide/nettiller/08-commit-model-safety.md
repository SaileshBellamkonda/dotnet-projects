# NetTiller — Commit-model safety

## 8. Commit-model safety

A configuration send does not mean the same on every platform. The commit model of the descriptor (`CommitSpec.Model`)
says what an accepted line does and what the caller must add so that the change stays on the device:

| Commit model | Platforms | An accepted line | A one-shot send without `CommitAfter` |
|---|---|---|---|
| `None` | `generic` (with `generic_termserver` and `terminal_server`), `fortinet`, `mikrotik_routeros` | is sent as an ordinary command (there is no configuration mode) | `CommitAfter` and `SaveAfter` are refused |
| `Immediate` | `linux`, `frr`, `cisco_ios`, `huawei`, `cisco_nxos`, `arista_eos`, `cisco_asa` | takes effect as it is entered | is fine (`SaveAfter` only where the platform has a save command); `CommitAfter` is refused |
| `Candidate`, dropped on exit | `vyos`, `nokia_srl`, `huawei_vrpv8`, `cisco_xr` | goes into a candidate that only a commit makes active; the session (or the engine) drops it when the mode is left | is refused: the change would be lost |
| `Candidate`, `Shared` | `juniper_junos`, `paloalto_panos` | goes into a candidate that every administrator sees and that outlives the session | is refused, unless the send stages the lines on purpose |

The candidate platforms differ in how long a candidate lives, who discards it, what a rejected line leaves behind and
how a commit is written and judged. The two tables below follow the platform descriptors (`CommitSpec`).

| Platform | Candidate lifetime | Engine discards on entry / on exit | After a rejected line | `DiscardCandidateOnError` |
|---|---|---|---|---|
| `vyos` | `Session` | no / yes | `DiscardsAll`: the lines are gone once the mode is left | not supported |
| `nokia_srl` | `Persistent` | yes / yes | `DiscardsAll` | not supported |
| `huawei_vrpv8` | `Session` | no / yes | `DiscardsAll` | not supported |
| `cisco_xr` | `Session` | no / yes | `DiscardsAll` | not supported |
| `juniper_junos` | `Shared` | no / no | `KeepsAccepted`: a committing send discards them ([8.5](#85-automatic-rollback-on-junos-and-pan-os)); else they stay pending | supported |
| `paloalto_panos` | `Shared` | no / no | `KeepsAccepted`: a committing send discards them ([8.5](#85-automatic-rollback-on-junos-and-pan-os)); else they stay pending | supported |

| Platform | Commit line | With a comment (`CommitComment`) | Trial commit | Check | Reply handling |
|---|---|---|---|---|---|
| `vyos` | `commit` | `commit comment "<comment>"`; refuses the double quote, backslash, dollar sign, backtick, exclamation mark and control characters | none | none | a success marker, or an empty reply; Enter is written before the line |
| `nokia_srl` | `commit stay` | none: every comment is refused | none | none | a success marker |
| `huawei_vrpv8` | `commit` | `commit description "<comment>"`; refuses the double quote, backslash, question mark (the router reads it as a request for help) and control characters | none | none | a success marker; the commit leaves the mode |
| `cisco_xr` | `commit` | `commit comment <comment>`; refuses the question mark (the router reads it as a request for help) and control characters | `commit confirmed <n>`, in seconds, at least 1; with a comment `commit confirmed <n> comment <comment>` | none | a success marker (the reply that confirms a running trial commit, `% Confirming commit for trial session.` under the time line, is one), or an empty reply; the question for a large configuration is answered `y`, the question that other sessions committed meanwhile is answered `n` and declines the commit |
| `juniper_junos` | `commit` | `commit comment "<comment>"`; refuses the double quote, backslash and control characters | `commit confirmed <n>`, in minutes, at least 1 | `commit check` | a success marker (a trial commit and a check have markers of their own) |
| `paloalto_panos` | `commit` | `commit description "<comment>"`; refuses the double quote, backslash and control characters | none | none | a success marker; the commit leaves the mode |

The trial commit and the check are reachable only through `CommitRequest`
([section 8.2](#82-commitafter-and-committimeout)). Behaviour of each commit dialog that the tables do not show
(questions, success markers, jobs) is in [section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks).

**NETCONF** has no platform descriptor for its commit: the capabilities of each device decide. With `:candidate`, a change
edits the candidate and commits it, which every session shares; with `:confirmed-commit:1.1` it can be a commit that the
device reverts unless it is confirmed; without a candidate, an edit of the running datastore takes effect at once. The
NETCONF client runs the lock, the edit and the commit as one call, and saves to startup when the request asks
([section 22.5](22a-netconf.md#225-changing-the-configuration) and [section 22.6](22a-netconf.md#226-confirmed-commit)). The
guard rules below are those of the command line.

### 8.1 The guard rule

**Rule.** A configuration request that could not leave the change on the device, or that asks for something the
platform cannot do, is refused **before anything is sent**, with a fixed message that names the device type and the
option at fault and never quotes a line, a command or a comment. A refusal costs no connection.

Where the guard runs:

- **`INetTillerClient.SendConfigAsync`.** First every line is checked for line breaks and control characters, for any
  device type, an unknown one included. Then the device type is resolved (an unknown one fails here) and the driver's
  rules below are applied. All of that happens before the credentials are looked up, the filters run, a lease is taken
  or a connection is opened.
- **The workflow steps.** `Config/Send` applies the same driver rule before the guard command and before any
  connection: `[NT:ConfigRejected]` for a change that would not persist (a `DeviceConfigException`), `[NT:Unsupported]`
  for options the platform cannot honour (a `DeviceUnsupportedException`). The step validates its own request first
  (control characters, patterns, negative timeouts; `[NT:Unsupported]`). `Config/Commit` is a commit-only
  `SendConfigAsync`, so it gets the refusals of the client (`[NT:Unsupported]` for a platform without a commit model),
  and it also refuses a platform whose candidate belongs to the session, because a commit in a new session commits
  nothing ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)).
- **A host's own flow.** `DeviceDriver.ThrowIfConfigWouldNotPersist(deviceType, commands, options)` is public: resolve
  the driver with `DeviceDriverRegistry.Resolve` and call it to get the same refusal.
- **A session** (`DeviceSession.SendConfigAsync`, inside `INetTillerClient.ExecuteAsync` or on an open session) runs
  the same checks **except the persistence rule** (row 4), because a session can stage a candidate and commit it in a
  later step. The options are judged as the caller wrote them; afterwards the session turns `ExitConfigMode` off by
  itself when the send does not commit on a platform that drops uncommitted lines on exit, so the lines stay staged in
  the session. A request that fails these checks leaves the session usable. One part of row 4a does apply to a session:
  `SaveAfter` on a platform that has no save command is refused before the first line, because the lines would be
  written and the send would then fail on the save. That is so on `generic`, `linux`, `fortinet` and
  `mikrotik_routeros`, and on IOS-XR, Junos and PAN-OS, where a commit is what persists, with or without `CommitAfter`:
  a send that asks for both commits nothing. A session also refuses `SaveAfter` on a send of lines without
  `CommitAfter` on VyOS, Huawei VRPv8 and Nokia SR Linux, which have a save command that holds only what is committed;
  a commit command among the lines does not count. A save without lines is accepted there, unless the session wrote lines
  in an earlier call that are not committed or dropped: it refuses that save too (a send with `SaveAfter` and without
  `CommitAfter`), before anything is written. `CommitAsync` or a send with `CommitAfter` commits them; leaving the
  configuration mode (`ExitConfigModeAsync`, or the cleanup after a rejected line) and a confirmed discard drop them. A
  commit or discard that you type, with `SendCommandAsync` or as a configuration line, is not seen, so use those calls.
  To save without sending lines, call `session.SendConfigAsync([], save)`, where `save` is
  `new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }`, or
  `INetTillerClient.SendConfigAsync(target, [], save)`, which does not see the lines that another session staged.

The checks, in the order they run. A one-shot send throws the first problem it finds;
`DeviceDriver.ThrowIfConfigWouldNotPersist` does the same.

| # | Refused when | Exception |
|---|---|---|
| 1 | a line is `null`, holds a line break before its end (one at its end is allowed) or holds a control character other than a tab; `ConfigModeCommand` is not one line (the message names the number of the line) | `ArgumentException` |
| 2 | `SaveAfter` with `EnterConfigMode = true` and `ExitConfigMode = false` (the save would be typed at the configuration prompt but reported as saved) | `DeviceUnsupportedException` |
| 3 | `DiscardCandidateOnError` with no lines | `DeviceUnsupportedException` |
| 4a | `SaveAfter` on a platform with no save command: `generic`, `linux`, `fortinet`, `mikrotik_routeros`, `cisco_xr`, `juniper_junos`, `paloalto_panos` (the message says that a commit is what persists, where the platform has a commit model) | `DeviceUnsupportedException` |
| 4b | no lines, `CommitAfter`, on a platform that drops uncommitted lines on exit (`vyos`, `nokia_srl`, `huawei_vrpv8`, `cisco_xr`): a commit in a new session commits nothing | `DeviceUnsupportedException` |
| 4c | lines, no `CommitAfter`, on a platform that drops uncommitted lines on exit: the change would be lost | `DeviceConfigException` |
| 4d | lines, no `CommitAfter`, on a shared candidate (`juniper_junos`, `paloalto_panos`) with `ExitConfigMode` (the default) or `SaveAfter`: the lines would stay pending and inactive until any later commit by anyone activates them | `DeviceConfigException` |
| 5 | `DiscardCandidateOnError` where the platform cannot discard its candidate; without `CommitAfter`; with `ExitConfigMode = false`; or without a `ConfigOptions.ErrorPattern` of the caller's own | `DeviceUnsupportedException` |
| 6 | `CommitAfter` with a `CommitComment` the commit line cannot carry (a platform without comments, a refused character, a control character) | `DeviceUnsupportedException` (its inner exception is an `ArgumentException`) |
| 7 | `DiscardCandidateOnError` with a commit command among the lines (first word `commit` or an abbreviation of at least three letters, `DeviceDriver.IsCommitLine`) | `DeviceUnsupportedException` |
| 8 | `CommitAfter` on a platform with no commit model | `DeviceUnsupportedException` |

Rules of the table:

- **Staging is allowed on a shared candidate only.** Lines with `ExitConfigMode = false`, no `SaveAfter` and no
  `CommitAfter` stay in the shared candidate on purpose. Commit them later with a commit-only call (no lines,
  `CommitAfter`), which is allowed there and commits **whatever the candidate holds, other administrators' lines
  included**.
- **A comment is checked only with `CommitAfter`.** A comment without `CommitAfter` is ignored. A comment that fails
  the check never reaches the device, so no line is staged in a shared candidate and none is silently dropped. Through
  `DeviceSession.CommitAsync` the same failure is an `ArgumentException` with the parameter name `comment` (or a
  `DeviceUnsupportedException` when the platform has no commit model).
- **The refusals of rows 4c and 4d are `DeviceConfigException`s with `DeviceStateImpact.None`**, because nothing is
  sent: a caller that maps `DeviceConfigException` to "the device rejected a line" checks `LineIndex` (null here) and
  `DeviceStateImpact`. A `DeviceUnsupportedException` classifies as `Unsupported`, non-retriable, impact `None`.
- **The first problem wins.** One refusal names one problem: fix it and send again; the next refusal, if any, names
  the next problem.
- **What the guard cannot know.** It judges the request and the platform, not the device: a device that is in another
  mode, a candidate that already holds lines, or a rejected line is found only after connecting.

`DeviceDriverCommitSafetyTests` runs every registered device type against every combination of line count (none or
one), `ExitConfigMode`, `SaveAfter` and `CommitAfter`, and `NetTillerClientCommitSafetyTests` checks that each refusal
arrives before a connection is opened.

### 8.2 `CommitAfter` and `CommitTimeout`

A send with `ConfigOptions.CommitAfter` runs these steps on one session:

1. Enters the configuration mode (unless `EnterConfigMode` is off), then, on `juniper_junos` and `paloalto_panos`, reads the
   candidate: with `DiscardCandidateOnError` it refuses the send if the candidate already holds changes (below), and
   otherwise the read decides whether a failed send discards its lines ([section 8.5](#85-automatic-rollback-on-junos-and-pan-os)).
2. Writes the lines one by one. The echo of a line is awaited (when echo verification is on) and then its reply up to
   the prompt, each within `ConfigOptions.ReadTimeout` (default `NetTillerOptions.ConfigReadTimeout`, 15 s; zero waits
   without a limit). Echo and reply are matched against the error pattern. A
   rejected line stops the send: the later lines are not sent, the mode is left (unless `ExitConfigMode` is off) and a
   `DeviceConfigException` is thrown ([section 8.4](#84-what-callers-must-do)).
3. **Commits while still in the configuration mode.** The commit line is written, its echo is read (up to 10 s, when
   echo verification is on), then the reply, answering the questions of the platform
   ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)). The wait of the commit is `ConfigOptions.CommitTimeout`.
4. Judges the reply. A commit succeeds only when the reply carries the success marker of the platform, or is empty
   where the platform prints nothing for a commit that worked. A reply that matches a commit error pattern, a reply
   that has no marker, and a question that declines the commit (XR) are a `DeviceConfigException` (the session stays
   usable). The send then leaves the configuration mode before it throws, whatever `ExitConfigMode` says, so that no
   later command runs in it: on `cisco_xr`, `vyos`, `huawei_vrpv8` and `nokia_srl` the refused lines are gone with the
   candidate, and on `juniper_junos` and `paloalto_panos` they are discarded where the send discards on failure
   ([section 8.5](#85-automatic-rollback-on-junos-and-pan-os)) and stay pending otherwise. A session that
   cannot leave the mode is given up.
5. Leaves the configuration mode (unless `ExitConfigMode` is off, or the commit already left it: `paloalto_panos`,
   `huawei_vrpv8`), then saves when `SaveAfter` is set (`TimingSpec.SaveTimeout`, 100 s; 5 minutes on the Huawei
   platforms).

A send that succeeds reports `ConfigResult.Committed` and `ConfigResult.Saved`. A failure after step 4 is reported as
an unknown outcome with `CommitConfirmed = true` ([section 8.3](#83-commitoutcomeunknown)).

**`CommitTimeout`.**

| Wait | Default | Set by |
|---|---|---|
| Each line: the echo, and again the reply | `NetTillerOptions.ConfigReadTimeout`, 15 s | `ConfigOptions.ReadTimeout` |
| Each reply of the commit dialog (the reply to the commit line and to every answer) | `TimingSpec.CommitTimeout`, 120 s on every platform | `ConfigOptions.CommitTimeout`, `CommitRequest.Timeout` |
| The reply of a save | `TimingSpec.SaveTimeout`, 100 s; 300 s on `huawei` and `huawei_vrpv8` | none |

- **Every commit platform has the same default**: none changes `CommitTimeout`, so each
  waits up to 120 s for each reply. The wait bounds each reply, not the whole commit. Raise it for large
  configurations; do not retry a commit that timed out ([section 8.3](#83-commitoutcomeunknown)).
- **Zero waits without a limit** (in effect a year). A negative value throws an `ArgumentOutOfRangeException` where it
  is assigned, never later, because a wait refused after the commit line is written would fail as a read error:
  `ParamName` is `ReadTimeout` (`ConfigOptions.ReadTimeout`), `CommitTimeout` (`ConfigOptions.CommitTimeout`),
  `Timeout` (`CommitRequest.Timeout`), `ConfirmDelay` (`CommitRequest.ConfirmDelay`, which must be positive),
  `commitTimeout` (`DeviceSession.CommitAsync(comment, commitTimeout)`) and `ReadTimeoutOverride`
  (`DeviceConnectionOptions.ReadTimeoutOverride`). The workflow steps refuse a negative `ReadTimeout` or
  `CommitTimeout` of their requests before a session opens (`[NT:Unsupported]`), and the push workflows refuse it
  earlier still, in their input validation, before any step is scheduled ([section 12.1](12a-catalogue-replay-and-push-flow.md#121-catalogue)).
- **A connection-wide `DeviceConnectionOptions.ReadTimeoutOverride` that is positive wins** over `ReadTimeout`,
  `CommitTimeout` and `CommitRequest.Timeout`: it replaces the time of every read of the session, the commit included.
- **`CommitTimeout` does not bound entering the mode or sending the lines**; that is `ReadTimeout`.
- When the commit wait elapses the result is `DeviceCommitOutcomeUnknownException`, not a read timeout.

**Trial commits and checks.** `ConfigOptions` has no switch for them. They are `CommitRequest.ConfirmDelay` (the
device rolls the commit back after the delay unless it is confirmed; converted to the unit of the platform, minutes on
`juniper_junos` and seconds on `cisco_xr`, and **rounded up** to whole units, so a trial never ends sooner than asked)
and `CommitRequest.Check` (`juniper_junos` only; applies nothing and takes no comment or delay). Both go through
`DeviceSession.CommitAsync(CommitRequest, ct)` inside `INetTillerClient.ExecuteAsync`. A trial commit carries a
comment on `cisco_xr` only; every other platform refuses the combination. A platform without trial commits or checks, a delay shorter than the minimum of the platform (one unit), and a
combination the commit line cannot carry are refused before anything is sent. A check applies nothing, so its failures
stay ordinary read failures. The vendor's own commit options (IOS XR labels and `commit replace`, Junos `and-quit`,
PAN-OS forced and partial commits) are not part of the public API.

**`DiscardCandidateOnError`** (shared candidates: `juniper_junos` and `paloalto_panos` only). Lines left pending in the
shared candidate are activated by any later commit by any administrator. A committing send discards the lines of a
failure by itself where the candidate is clean ([section 8.5](#85-automatic-rollback-on-junos-and-pan-os)); this option
is the strict form, which refuses a send instead. With the option, the session reads the candidate before the first line and **refuses the
send** (a `DeviceUnsupportedException`, `ConfigLinesSent` stays 0) when it already holds uncommitted changes, so
another administrator's lines are never touched. When the candidate is clean and a line is rejected, the engine
discards the candidate, confirms that it reads clean again, leaves the mode and throws the `DeviceConfigException`
with `RetainedLineCount` 0. The option needs `CommitAfter`, `ExitConfigMode` on, a `ConfigOptions.ErrorPattern` of the
caller's own (a rejected line is found only through it; the driver's default is not used), at least one line, and no
commit command among the lines (rows 3, 5 and 7 of the table above).

It does not cover: a timeout, a lost prompt, a closed connection, an exceeded output limit, a commit whose outcome is
unknown and a cancellation (none of them discards anything, because the state of the device is unknown). A commit the
device refuses discards the candidate when the lines still read as pending; a reply without the success marker does
not prove that nothing has been applied, so a candidate that then reads as clean is not reported as discarded. Another administrator who changes the candidate between the read and the discard
has that change discarded too: the shared candidate has no lock. **The commands that read and discard the candidate
are unverified against a device**: they are exercised against scripted transcripts only (Junos: `show | compare` and
`rollback 0`; PAN-OS: `run show config diff` and `revert config`). A device that answers them differently makes the
send refuse (a reply that is not empty reads as a dirty candidate) or leaves the discard unconfirmed; it never reads
as success silently. On the other candidate platforms the option is refused because it is not needed: a `Session`
candidate is dropped by the device when the mode is left, and the `Persistent` candidate of `nokia_srl` is discarded
by the engine on entry and on exit.

**Step deadlines.** A workflow step carries two stop signals ([section 11.5](11b-conventions-failures-and-options.md#115-nettillerstepoptions)): the token the
workflow engine injects, which fires when the worker loses its lease or shuts down and is never a per-attempt deadline,
and the step's own `NetTillerStepOptions.StepTimeout`. When the engine token fires, the step rethrows an
`OperationCanceledException` instead of an `[NT:]` failure, so that the engine redelivers the work item. When only
`StepTimeout` elapses, the failure is `[NT:Timeout]` while no commit can have been sent (the deadline passed before
the session was open or before the last line was written) and `[NT:CommitOutcomeUnknown]` once one may have been
([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)); a command step whose commands are not declared as reading reports its limit as
`[NT:TimeoutAfterChange]` instead ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). A step body that never looks at its token is
abandoned once `NetTillerOptions.SessionCloseTimeout` has passed since the deadline, with the same failure; what the
abandoned body raises later is observed and dropped. The steps refuse a confirmed commit (`ConfirmedCommitMinutes`) with
`[NT:Unsupported]`.

### 8.3 `CommitOutcomeUnknown`

Once the commit line is written the device may act on it, whatever the client sees next.
`DeviceCommitOutcomeUnknownException` is thrown instead of the failure that occurred, so that a caller that retries
read failures does not retry a commit. It does **not** derive from `DeviceReadException`. It has two shapes, told
apart by `CommitConfirmed`:

| `CommitConfirmed` | Meaning | Caused by (the inner exception) | `FailureKind` / `IsRetriable` / `DeviceStateImpact` |
|---|---|---|---|
| `false` | the commit line is written and the device does not report the outcome; the change may or may not be applied | the commit wait elapses (`DeviceReadTimeoutException`); the output limit is reached (`DeviceOutputLimitExceededException`); the channel closes (`DeviceReadException`); a regular expression that reads or judges the reply (a question, an error pattern, a success pattern, a mode rule on the prompt) runs out of its match time (a `DeviceReadException` around a `RegexMatchTimeoutException`); the prompt does not return (`DevicePromptNotFoundException`); the connection is gone (`DeviceConnectionException` or `IOException`) when an answer, or the leaving of the mode, is written; leaving the mode inside the commit dialog fails (`DeviceModeException`: `paloalto_panos`, `huawei_vrpv8`) | `CommitOutcomeUnknown` / false / `Unknown` |
| `true` | the commit completes and a later step of the same send fails; the change is on the device | leaving the configuration mode, saving, or the check of the total output fails: a read timeout, a closed channel, a mode failure, an unsupported save (a host driver that refuses it only when it is asked to save), the output limit | `CommitOutcomeUnknown` / false / `Changed` |

Details:

- **The message is fixed text.** It holds no device output, no command and no comment, and not the message of the
  failure it wraps. The tail of the output received before the failure (at most 8192 characters, the secrets of the
  session masked) is in `PartialOutput`, when the failing read had one. It is device output: treat it as sensitive.
- **Where the line is.** A failure before the commit line is written is not wrapped: the echo of a line that never
  arrives, a prompt probe and entering the mode stay what they are (`DeviceReadTimeoutException`,
  `DeviceModeException`, ...). A connection that breaks while the commit line itself is written is also reported as
  the connection failure it is, not retriable, because the device may have received the line: read it back. On
  `paloalto_panos` and `huawei_vrpv8` the commit leaves the mode as part of the dialog, so the first write after the
  commit is still part of it and a failure there is `CommitConfirmed = false`; on the other candidate platforms it is
  a later step and the failure is `CommitConfirmed = true`.
- **A reply that was judged is not an unknown outcome.** A refused commit (an error pattern, no success marker, a
  declining question) is a `DeviceConfigException`: the device answered, and the session stays usable. Whether the
  candidate still holds the lines depends on the platform: a `Session` candidate is dropped when the session leaves
  the mode or ends, the `Persistent` one of `nokia_srl` is discarded by the engine, and a shared one is discarded by a
  send that discards on failure ([section 8.5](#85-automatic-rollback-on-junos-and-pan-os)) and stays pending otherwise. A
  send with `CommitAfter` leaves the mode itself ([section 8.2](#82-commitafter-and-committimeout)); after a refused
  `DeviceSession.CommitAsync` the session stays where it was, so call `ExitConfigModeAsync` to drop a `Session`
  candidate. A reply that could not be judged because a pattern ran out of time is unknown, even when the device answered; nothing is
  discarded then.
- **A check (`CommitRequest.Check`) is exempt**: it applies nothing, so its failures keep their plain types.
- **Cancellation is not wrapped.** An `OperationCanceledException` passes through as it is before, during and after
  the commit. A cancellation that arrives while the commit is in flight does not stop the device from acting on a
  commit line it has received. A caller that cancels a send with `CommitAfter` reads the device back like after an
  unknown outcome.
- **`IsRetriable` is false** for both shapes, so a retry policy built on it does not repeat a commit. The workflow
  steps report both shapes with the failure code `[NT:CommitOutcomeUnknown]` (never retried, never rolled back) and
  tell them apart by the failure reason ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).
- **The session gives up.** The failure comes from the channel, so `IsShellStateKnown` is false: the close skips the
  graceful logout and closes the transport, and a pool does not hand the session out again
  ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)). A later step that the device answered completely (a save it
  refused, a mode it would not leave) leaves the session usable.
- **Platforms covered.** `CommitConfirmedFailureTests` pins the cases above for all six candidate platforms (`vyos`,
  `nokia_srl`, `huawei_vrpv8`, `cisco_xr`, `juniper_junos`, `paloalto_panos`).

### 8.4 What callers must do

- **Never retry an unknown outcome, and never roll it back blindly.** Repeating the commit can apply the change twice,
  re-arm the rollback timer of a trial commit, or start a second commit job on PAN-OS. Sending the inverse lines can
  undo a change that never landed, or fight another administrator.
- **Read the device back first.** `INetTillerClient.GetConfigAsync` returns a snapshot with a hash for drift detection
  ([section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)). Take one **before** the push, so that the read-back has something to
  be compared with (the example below).
- **A shared candidate adds a second question.** After an unknown outcome on `juniper_junos` or `paloalto_panos` the
  lines may still be pending in the candidate, inactive. Check that too before the next commit by anyone activates
  them.
- **After a rejected line, read `DeviceConfigException.RetainedLineCount`**
  ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)): the number of leading lines the device still holds, as far as the
  driver knows. It is 0 when the candidate was dropped or discarded (`DiscardsAll` platforms after the mode is left, a
  confirmed discard of a shared candidate), the number of lines before the rejected one on a platform that keeps accepted
  lines (immediate platforms, a shared candidate that was not discarded) or when the send stays in the mode, and `null`
  when it cannot be established (a discard or leaving the mode failed; a commit line among the lines of a send whose
  candidate was dropped or discarded). `fortinet` counts by blocks ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)). The
  classification follows: 0 is `DeviceStateImpact.None`, more than 0 is `Changed`, `null` is `Unknown`. Undo only what
  the count says is on the device.
- **Let the guard do its work.** Do not catch the refusals of [section 8.1](#81-the-guard-rule) and retry with other
  options blindly: each message says which option to change. On a private-candidate platform commit in the same call;
  on a shared candidate either commit in the same call or stage on purpose.
- **A commit that exceeds its wait may still complete.** If large commits time out, raise `CommitTimeout` for the next
  send; do not repeat the commit.
- **Workflows follow the same rule.** The steps neither roll back nor retry a commit whose outcome is unknown;
  `Config/Push` and `Fleet/Push` read the configuration back on durable timers and end as `Applied`, `NotApplied`,
  `Unknown` or `RolledBack` ([section 12.4](12b-commit-model-fleet-port-down-and-planners.md#124-commit-model-flow-and-reconcile-outcomes),
  [section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).

The read-back as code:

```csharp
using GoldBull.NetTiller.Core;
using GoldBull.NetTiller.Core.Configuration;
using GoldBull.NetTiller.Core.Exceptions;
using GoldBull.NetTiller.Core.Sessions;

// Pushes lines with a commit and answers whether the change is on the device.
static async Task<bool> PushAsync(INetTillerClient client, DeviceTarget target, IReadOnlyList<string> lines, CancellationToken ct)
{
    ConfigSnapshot before = await client.GetConfigAsync(target, ConfigSource.Running, ct);
    try
    {
        ConfigResult result = await client.SendConfigAsync(target, lines, new ConfigOptions { CommitAfter = true }, ct);
        return result.Committed;
    }
    catch (DeviceCommitOutcomeUnknownException unknown)
    {
        if (unknown.CommitConfirmed)
        {
            return true; // the commit completed; only a later step failed
        }

        // The device never reported the outcome: read it back before anything is retried or undone.
        ConfigSnapshot after = await client.GetConfigAsync(target, ConfigSource.Running, ct);
        return after.Sha256 != before.Sha256; // changed: the commit (or another writer) landed
    }
}
```

A changed hash proves a change, not that it is yours. Where other writers exist, compare `ConfigSnapshot.Text` with
the expected lines instead. The read-back opens its own session; the one that failed is not reused.

### 8.5 Automatic rollback on Junos and PAN-OS

A send that commits on `juniper_junos` (`juniper`) or `paloalto_panos` and then fails in one of the ways below **discards
the lines it staged**, without the caller asking for it (`rollback 0` on Junos, `revert config` on PAN-OS). It is on by
default. After any other failure the lines stay pending. Every other platform is unchanged.

**When it applies.** All of these hold: the automatic rollback is on for the driver and the send (see "Turning it off");
`ConfigOptions.CommitAfter`, `EnterConfigMode` and `ExitConfigMode` are on; there is at least one line; no line is a
commit command; and the candidate reads as clean before the first line. The session reads it in configuration mode
(`show | compare` on Junos, `run show config diff` on PAN-OS), so such a send writes an Enter and that command ahead of
its lines, and a difference that is already pending reaches the session transcript. A candidate that holds changes, or
that cannot be read, is **not** refused and is never discarded: the lines of a failed send then stay pending. A read that
times out fails the send before the first line.

**What triggers it.** A rejected line (found by `ConfigOptions.ErrorPattern`, or by the default pattern of the driver
when that is `null`; `""` finds none), a line the write gate refuses, and a commit the device refuses while the lines
still read as pending. A timeout, a lost prompt, a closed connection, an output limit, a cancellation and a commit whose
outcome is unknown discard nothing.

**Result.** After a confirmed discard `DeviceConfigException.RetainedLineCount` is `0`, the impact is `None` and a later
commit no longer activates the lines. An unconfirmed discard is never reported as `0`.

**With and without rollback commands.** Rollback commands are the `RollbackCommands` of a
[`Config/Send` step](11a-registration-and-step-catalogue.md#112-step-catalogue) or [activity](durable-task/activities.md#configsend); a
direct `NetTiller.Core` caller has none. The table applies to a send that commits.

| Request | After a failed send on Junos or PAN-OS |
|---|---|
| No rollback commands | The automatic rollback above applies. |
| Rollback commands | The automatic discard applies as well, under the same conditions. A push that fails before any commit of it is known to have succeeded never sends or commits the commands. When Core confirmed a discard after a rejected line or a refused commit, the rollback reads as `NotNeeded`. Otherwise the lines may stay pending and the result is `Rollback = Unknown` with `RollbackAttempted = false`: read the candidate and discard it. This covers a read timeout, a lost prompt, a closed connection, a cancellation, the automatic rollback turned off, `StayInConfigMode`, a commit line that was not accepted, a candidate that already held changes, and a discard that is not confirmed. A line the write gate refuses reads the same way, because the step is not told whether Core discarded. After a commit that succeeded the commands are sent in the same session **and committed**: a refused or unconfirmed rollback commit reads as `Unknown`, a confirmed one as `RolledBack`, also when a later step failed. When the device accepted a `commit` line in the middle of the pushed lines and the push then fails, no command is sent, because the commands are written for the whole change. The lines before that commit stay live and the result is `Rollback = Unknown` with `RollbackAttempted = false`; read the running and the candidate configuration. A `commit` line as the last pushed line keeps the rules above. A commit whose outcome is unknown and a deadline run no rollback ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). |
| Rollback commands and `DiscardCandidateOnError` | The discard stays and **no rollback command is sent**, also when the discard is unconfirmed or the failure is a read timeout, which discards nothing. |

A send that does not commit (staged lines) is never rolled back automatically, and its rollback commands are not
committed.

**Turning it off.** The lines of a failed send then stay pending, as they did before this behaviour existed.

| Scope | How |
|---|---|
| Junos driver | `UpdateJuniperDriver(static options => options.AutomaticRollback = false)` |
| PAN-OS driver | `UpdatePaloAltoDriver(static options => options.AutomaticRollback = false)` |
| One send | `ConfigOptions.AutomaticRollback = false` (the step and activity requests have no member for it) |
| A driver of your own | leave `CommitSpec.AutomaticRollback` off (its default), or override `DeviceDriver.RollsBackFailedSends` |

**Upgrading.** A caller that relied on the lines staying pending after a failed send turns it off.

**Risks.**

- **The rollback commit activates everything pending in the shared candidate**: the changes of other administrators
  (deletions included) and accepted lines of the send that the rollback commands do not undo. It happens only after a
  commit that succeeded, never after a failure before the commit or partway between two commits.
- **Rollback commands are sent whole.** On a platform with no candidate, where the accepted lines are live, the inverse
  of a line that was never sent can delete configuration that was there before. On Junos and PAN-OS the same holds only
  for the post-commit rollback of a change that was fully applied, and a command that deletes a changed value removes it
  instead of restoring it.
- **Changes another administrator makes after the clean read are discarded** with the send. The shared candidate has
  no lock.
- **PAN-OS may report a rollback commit that changes nothing** against the running configuration ("no changes") as
  failed, which reads as `Unknown`.
- **The commands that read and discard the candidate are unverified against a device.** A device that answers the read
  differently gets no automatic rollback, without an error; a discard it answers differently stays unconfirmed.
