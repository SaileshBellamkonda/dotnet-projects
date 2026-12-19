# NetTiller — Sessions and governance: connection guard, dry run and fleet runner

### 4.12 The connection guard

An `IConnectionGuard` decides, for **every attempt to connect** to a device, whether the attempt may be made, and learns how it
ended: the plug-in point for a rate limit, a circuit breaker or a **lockout guard** that stops a wrong password from being tried
again and again until the account is locked. The operation filter, the approval hook and the command policy judge a call; a guard
judges an attempt, so with a connect retry policy in force ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool); `NetTiller.Core`
alone makes one attempt) it is asked once for each repeat of one call.

**Where it is asked.** In the client, at the places where it opens a connection, **after it has taken the lease of the device and
before the transport is created**: the connect of every call (commands, configuration, reads, caller-defined operations,
detections, probes and the sessions that a caller holds open), the shell of a file transfer, and the connection that carries its
bytes (the file channel). A transfer on a platform that carries the file channel on the connection of the shell opens one
connection only, because an exec channel on an open connection is not a connect. The guard is placed in the client and not in
the session factory, so it also guards a factory that the application replaced and a factory of a test. A session that a caller
builds by hand is not a connect of the client and is not guarded, and a session that the pool hands out again is not a connect
either.

🧪 The [endpoint leases](04e-sessions-leases-and-filters.md#endpoint-leases) of the device operation runner ask the same
guards at each connect. A protocol whose descriptor sets `GuardEveryOperation` keeps no connection state that a guard could
limit, so the guards are also asked before each of its operations, as attempt 1 of 1, after the policies and the write gate
and before the work. They are told how the work ended, and a refusal sends nothing and leaves the connection usable. A
connect of such a protocol that succeeds is reported as `NotAttempted`, so it takes no token and clears no count; a failed
connect and a connection test are reported as they are.

**What a guard is given.** `ConnectionAttempt` (a sealed class with init-only members) carries:

| Member | Meaning |
|---|---|
| `Operation` | The `PolicyContext` of the call: the device (`Identity`, `DeviceKey`, `Host`, `Port`), the `DeviceType`, the `CredentialDomain`, the kind of call (probes and detections included) and the `Actor` |
| `Protocol` | 🧪 The key of the endpoint protocol; `null` for the command line |
| `Number`, `MaxAttempts` | The number of the attempt from 1, and the most the connect retry allows (1 when the connect is not repeated) |
| `Purpose` | `ConnectionPurpose.Session` (a session with a shell: the commands of a call, a probe, a detection, a lease a caller holds, the shell of a transfer) or `FileChannel` (the connection that carries the bytes of a transfer; a guard that counts connections tells the two apart); 🧪 `Endpoint` for an endpoint lease and for a guarded operation |
| `CredentialFingerprint` | An opaque text that lets a guard tell credentials apart without seeing them |

The fingerprint is a keyed hash of the user name, the password, the enable secret, the private key, the path of a private key file
and its passphrase, made by the same recipe as the hash that tells the credentials of a pooled session apart, but under a key of
its own, and it is computed whether or not the client keeps a session pool. The key is random, held in memory and shared by every
credential domain of the process, and it never leaves it: equal credentials give equal fingerprints in every domain for as long as
the process runs, a changed secret gives another one, and the text cannot be matched to a password offline. A key file that is
replaced in place keeps its path and so its fingerprint. The fingerprint is not stable across restarts, so a guard keeps it in
memory or hashes it again before it stores it, and it must not log it. The type prints no member.

**The two members.**

- `ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)` decides.
  `ConnectionGuardDecision.Allow()` lets the attempt run; `ConnectionGuardDecision.Deny(reasonCode, refusal)` refuses it. The
  reason code has the grammar of the code of a policy decision (lowercase letters and digits, single `.`, `-` or `_` between
  runs, at most 64 characters, refused with an `ArgumentException` otherwise), and it is the only thing a refusal tells the caller.
- `ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)` is told how an attempt that the guard
  allowed ended. It takes **no cancellation token, on purpose**: it also reports a cancellation and must run to the end after the
  caller has canceled, because a guard that missed it would keep whatever it reserved for the attempt (a token, the single probe of
  a half-open breaker). It is called exactly once for every guard that allowed the attempt, and it must not throw.

`ConnectionAttemptOutcome` (a record) says what happened and never why in words:

| Member | Meaning |
|---|---|
| `Result` (`ConnectionAttemptResult`) | `Connected` (0); `Failed` (1), the attempt reached the connect and it failed; `Cancelled` (2), the caller canceled while a later guard decided or while the connect ran, so nothing is known about what the device would have answered; `NotAttempted` (3), the guard allowed the attempt but a later guard refused it, so give back what you reserved |
| `FailureKind` | The `NetTillerFailureKind` of the failure when `Result` is `Failed` and the exception is classified (a NetTiller exception, or one that a failure classifier of the container knows); otherwise `null` |
| `IsDeviceRefusal` | `true` when the failure is a `DeviceAuthenticationException` with `IsDeviceRefusal` set, found in the exception or in the exceptions it wraps. This is the only failure that a lockout guard counts: a secret that could not be resolved, a login that timed out and a refusal by another guard are not |

**Refusals.** `ConnectionRefusal` says why a guard refuses, and decides the exception the client raises; the exception has fixed
text that holds the reason code and nothing else, and **no transport is created** (the lease is released):

| `ConnectionRefusal` | Exception | When |
|---|---|---|
| `Busy` (0, the default of `Deny`) | `DeviceBusyException`, kind `DeviceBusy`, retriable. *The connection was refused by a connection guard (reason code: `code`). No connection was opened to the device.* | The device, or the client, is not to be connected to now: a rate limit is used up, a circuit is open, a quota is spent. The connect retry does not repeat it |
| `LockedOut` (1) | `DeviceAuthenticationException` with the failure kind `LockoutGuard`, not retriable, and `IsDeviceRefusal` `false` on it, because the device was not contacted. *The connection was refused by a connection guard to protect the account from a lockout (reason code: `code`). The device was not contacted.* | Connecting would go on using credentials that the device refused, and could lock the account |

A probe (`TestConnectionAsync`) reports a refusal as data, like any other failure to connect. The `error.type` tag of the
telemetry for a lockout refusal is `lockout_guard` and its outcome tag stays `auth`, because the exception is an authentication
exception ([section 10.1](10a-instruments-and-logging.md#101-core-instruments)). An audit event records a refusal by a guard as **`Failed`** with the
classification `DeviceBusy` or `LockoutGuard`, not as `Denied`: a connection guard is an availability control and not a decision
about a request ([section 10.7](10c-health-and-audit.md#107-audit-events)).

**Several guards.** They are asked in registration order, all must allow, and **the first refusal stops the chain**: the guards after
it are not asked, and the guards that had allowed the attempt are told `NotAttempted` (or `Cancelled` when the caller canceled).
Otherwise the connect runs, and every guard that allowed it is told how it ended; the exception of a failed connect and the session
of a successful one are unchanged whatever the guards do.

**Fail closed.** A guard that **throws** or **answers `null`** refuses the attempt with the reason code `guard.failed` and
`ConnectionRefusal.Busy`; what it threw is neither in the message nor chained. That is a safety net and not a way to refuse: a guard
that means to refuse returns `Deny`. The cancellation of the caller is never a refusal: it reaches the caller as the
`OperationCanceledException` it is, and the wait for a decision ends at that cancellation even when the guard ignores its token.
By default the engine sets **no time bound** on a decision, so a guard that hangs while the caller never cancels holds the attempt
and the device slot; `NetTillerOptions.GovernanceCallTimeout` ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)) adds one, and an expiry
refuses the attempt as `Busy` with the reason code `governance.timeout`. A guard that calls another service must be quick and not
block its calling thread.

**Telling the guards.** The client starts every `ObserveAsync` of a chain in registration order and waits for all of them together,
at most as long as `NetTillerOptions.SessionCloseTimeout` **in total and not for each** (`GovernanceCallTimeout` does not apply to
it). A guard that throws, is canceled or has not answered at the bound is logged once as the Warning 11010
`ConnectionGuardObserveFailed` (the type of the exception, never its text, [section 10.3](10a-instruments-and-logging.md#103-logging)); the outcome of the
attempt, the session that was opened and the exception that is on its way to the caller are not changed.

**`IsDeviceRefusal`.** `DeviceAuthenticationException` also reports a secret that could not be resolved, a user name or credential
that is not configured, a login that did not finish in time, a device that closed the connection during the login and an
expired password, none of which means that the device said no. `IsDeviceRefusal` is `false` by default and is set only where an attempt
reached the device and the device refused the credentials it was given: the SSH server refused them (every authentication failure
of the SSH library, a keyboard-interactive responder included), a login dialog was refused or asked for the credentials again,
a firewall's login dialogue was not accepted. A code that counts failed attempts toward a lockout limit counts only those.

```csharp
// A guard that keeps a device off limits while its maintenance window is closed (IMaintenanceWindow is illustrative).
internal sealed class MaintenanceGuard(IMaintenanceWindow window) : IConnectionGuard
{
    public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) =>
        ValueTask.FromResult(window.IsClosed(attempt.Operation.Identity)
            ? ConnectionGuardDecision.Deny("maintenance.closed")                          // Busy: retriable, the device is not contacted
            : ConnectionGuardDecision.Allow());

    public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance.AddConnectionGuard<MaintenanceGuard>());
```

The sample has the other shape: `LoopbackConnectionGuard` counts, for each device and credential domain, the refusals by the device
for the credentials of the attempt (their fingerprint), clears the count when a connection is made, and answers
`ConnectionGuardDecision.Deny("sample.too-many-refusals", ConnectionRefusal.LockedOut)` after three in a row
([a third-party package: the sample](02c-third-party-package-and-standalone-guarantee.md#a-third-party-package-the-sample)).

**Registering.** `AddConnectionGuard<T>()` and `AddConnectionGuard(guard)` on `IGovernanceBuilder`, and `RemoveConnectionGuard<T>()` and
`RemoveConnectionGuard(guard)`. It is **opt-in**: `NetTiller.Core` ships the contract and no guard; `NetTiller.Resilience` ships a token
bucket, a circuit breaker and a lockout guard ([section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)). A guard is a singleton
shared by every credential domain and by all callers, so it must be safe for concurrent calls and keeps its state by device and
credential domain itself (`ConnectionAttempt.Operation` says which); it is kept once by type, and the verb records itself on the
`governance` seam for the whole container under the owner of NetTiller.Core, with the key `connection-guard.<type name>`. The
connection guard scenarios of `NetTiller.TestKit` check the contract above for any implementation, a rate limiter, a circuit breaker
or a lockout guard, each driven to its own refusal by its harness (the three guards of `NetTiller.Resilience` are checked with them;
section 13.2 of `docs/dev/nettiller/testing.md`).

### 4.13 Dry run

`CommandOptions.DryRun` and `ConfigOptions.DryRun` (both `false` by default) plan a call and stop before the first write: the call
goes through everything that comes before it, returns the text that a real send would have written, and the device sees no text of
the caller.

```csharp
CommandResult plan = await client.SendCommandAsync(target, "show   version  ", new CommandOptions { DryRun = true }, ct);
// plan.IsDryRun == true, plan.PlannedText == "show   version", plan.Output == ""

ConfigResult change = await client.SendConfigAsync(target, ["hostname lab1", "interface Gi0/1   "], new ConfigOptions { DryRun = true }, ct);
// change.IsDryRun == true, change.PlannedLines == ["hostname lab1", "interface Gi0/1"], change.Committed == false
```

| | `CommandOptions.DryRun` | `ConfigOptions.DryRun` |
|---|---|---|
| What runs | The input checks; the write gate of the session, asked about the command exactly as for a real send; the command policies of the client, which refuse it before a session is opened. A gate or a policy that denies the command denies the dry run, with the same `DeviceUnsupportedException` | The request is checked as for a real send (`SendConfigAsync` runs the input checks and also refuses a change that would not persist); the gate is asked about the whole list, the configuration-mode command of the caller, the commit and the save included; the command policies judge the text before a session is opened. A gate or a policy that denies the send denies the dry run |
| What does not run | The Enter that finds the prompt is not written, nothing is read, the command is not typed: the state of the shell does not change | Configuration mode is not entered, no line is written, nothing is committed or saved, the candidate configuration is not read (`DiscardCandidateOnError` has nothing to discard), and `ConfigLinesSent` stays `0` |
| Result | `CommandResult.IsDryRun` is `true`; `PlannedText` holds the text a real send would have written, which is the text the gate was asked about: the command without the white space at its end while `AppendEnter` is on, as it was passed while it is off, in both cases without the line terminator; `Output` is empty | `ConfigResult.IsDryRun` is `true`; `PlannedLines` lists the configuration lines, in order, each as the gate was asked about it (no white space at its end, no line terminator); the configuration-mode command, the commit and the save are not lines and are not part of the list; `Output` is empty and `Saved` and `Committed` are `false` whatever `SaveAfter` and `CommitAfter` say |
| Without effect | `ParseOutput`, `FailedWhenContains` and `ReplyEndPattern`, because nothing is read | |

`PlannedText` and `PlannedLines` are `null` when the call sent its text. A batch (`SendCommandsAsync` with `DryRun`) plans every
command: the policies judge the commands as they do for a send, and each result is the planned one. A send that has nothing of the
caller to write (no line, no configuration-mode command of the caller, no commit, no save) is not shown to the gate, planned or
not.

**A dry run still opens a session** when it goes through the `INetTillerClient`: it takes a lease, passes the connection checks (the
connection guards, [section 4.12](#412-the-connection-guard)), logs in, and enters enable mode when a secret is configured, because the
client does that before the command runs. Those lines are the engine's and not the caller's, so a dry run is no way to avoid the
connection itself; to plan without a device, judge the text in the policy or the gate.

**The audit records a dry run as an operation of its kind**, with the count of its commands and `AuditEvent.IsDryRun` set. Every
event of a `SendCommandAsync`, `SendCommandsAsync` or `SendConfigAsync` call made with `DryRun` carries the flag, the `Denied` event
of a refused request included, so a trail tells a plan from a change ([section 10.7](10c-health-and-audit.md#107-audit-events)). A dry run that a caller
asks for on a session it holds (inside `ExecuteAsync` or `OpenAsync`) is not marked, because the event of that call stands for the
whole call. The approval hooks and the operation filters are asked as for a real send; `DeviceOperationContext.IsDryRun` tells a dry
run from a change. The `DryRun` input of the Port/Down workflow
([section 12.7](12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)) is that workflow's own: it plans the bounce and does not set these options.

**A dry run of a typed operation is plan only** (experimental, `GBNP0003`). With `DeviceOperationSpec.DryRun`, the
command policies, the approval hooks, the operation filters and the write gate are asked as for a real run. Then the
runner returns `Executed = false` with the `PlannedText` of the spec. It opens no connection and does not call `work`,
so nothing checks the change on the device. A check by the device is a separate operation, governed like any other
([typed operations](04f-approval-actor-and-write-gate.md#typed-operations)).

### 4.14 The fleet runner

`FleetRunner` (namespace `GoldBull.NetTiller.Core`) runs one operation on many devices with a bounded number of them in flight at
a time, and returns one result for every target, whatever became of it. `AddNetTiller` registers one for each credential domain, as
the `fleet-runner` default group: a singleton over the `INetTillerClient` of the domain and the `TimeProvider` of the container, resolved as
`FleetRunner`, or with `[FromKeyedServices(key)]` for a keyed domain. A runner the host registered for a domain is kept, and
`RemoveDefaults()` takes out the runner the group registered for the domain of that builder only; the group writes nothing to the
feature log. A runner can also be built over any client by hand (`new FleetRunner(client)`, with an optional `TimeProvider` for the
times in the results and for the limit of a target); it does not dispose the client, holds no state of a run, and can be shared and
start several runs. The workflow layer has a fleet executor of its own ([section 12.5](12b-commit-model-fleet-port-down-and-planners.md#125-fleet-push-canary-waves-budget),
[section 12.9](12b-commit-model-fleet-port-down-and-planners.md#129-the-planners-and-the-fleet-loop)) that does not use it.

```csharp
FleetRunner runner = provider.GetRequiredService<FleetRunner>();    // or new FleetRunner(client)

Func<DeviceTarget, DeviceSession, CancellationToken, Task<string>> operation =
    async (target, session, ct) => (await session.SendCommandAsync("show version", cancellationToken: ct)).Output;
FleetOptions options = new() { MaxDegreeOfParallelism = 8, PerTargetTimeout = TimeSpan.FromMinutes(2) };

IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(
    targets,                                                              // IEnumerable<DeviceTarget>, read once before anything starts
    operation,
    options,
    cancellationToken);

foreach (FleetResult<string> failed in results.Where(static result => !result.Succeeded))
{
    logger.LogWarning("Target {Index} ended {Outcome} after {Duration}.", failed.Index, failed.Outcome, failed.Duration);
}

// Or read the results as the targets end; leaving the loop ends the run.
await foreach (FleetResult<string> result in runner.RunStreamingAsync(targets, operation, options, cancellationToken))
{
    Handle(result);
}
```

**What it does.** For each target the runner calls `INetTillerClient.ExecuteAsync<T>` once, so a target goes through everything a call
of the client goes through (the checks, the credentials, the filters, the slot of the device, the connection guards, the
connection with its write gate, the close), and the drivers come from the registry of the client: the runner names no driver and no
device type of its own. It adds the fleet: at most `MaxDegreeOfParallelism` targets in flight, an optional limit for each target,
and an option to stop starting targets after the first failure. A target that fails does not fail the run.

| Member | Meaning |
|---|---|
| `RunAsync<T>(targets, operation, options = null, ct)` | `Task<IReadOnlyList<FleetResult<T>>>`: the results in the order of the targets, when every target has one. An empty list gives an empty list |
| `RunStreamingAsync<T>(targets, operation, options = null, ct)` | `IAsyncEnumerable<FleetResult<T>>`: the results in the order the targets ended (`FleetResult<T>.Index` says which target). The run starts when the sequence is first enumerated, and every enumeration is a run of its own. A caller that stops reading, by leaving the loop or disposing the enumerator, ends the run: the targets in flight are cancelled, the others are never started, and the unread results are dropped |
| `operation` | `Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>>`: the target, its open session and a token. It is called from several threads at the same time, for different targets, and from a thread of the pool, never on the thread that called the runner, so it has to be safe for that and has to observe its token |

A `null` list or operation is an `ArgumentNullException` and a `null` entry in the list an `ArgumentException`, both thrown by the call
itself before anything starts. A call for a target that fails, in the operation or before it (a target the client refuses, a
connection that cannot be made, a slot that does not become free), is reported in the result of that target: the task is faulted only
by a problem with the arguments or by a defect of the runner. The same device may appear more than once, and each entry is a target of
its own.

**`FleetOptions`** is an immutable record (derive a variation with `with`):

| Option | Default | Meaning |
|---|---|---|
| `MaxDegreeOfParallelism` | 16 | The most targets in flight at the same time. At least 1 (`ArgumentOutOfRangeException` otherwise) |
| `PerTargetTimeout` | `null` | The longest a single target may take, counted from the start of the call for the target, so it includes the wait for the slot of the device, the connection and the operation. Positive and at most `int.MaxValue` milliseconds. When it runs out the token of the call is cancelled and the target gets `TimedOut` **once its call has ended**, so the session is closed and the slot released before the next target takes the place; only the slow target is affected. A target whose operation ignores the token keeps its place until the operation returns |
| `StopOnFirstFailure` | `false` | Start no further target once a target has ended `Failed` or `TimedOut`: no target is started once that result is recorded, so none starts after a consumer has seen it. The targets that were started before go on to the end (the call of one of them can still reach the client a moment after the failure became visible), and the others end `Skipped` |

**`FleetResult<T>`** (a record) has `Index`, `Target`, `Outcome`, `Value`, `Error`, `StartedAt` (`null` when the target was never
started), `Duration` (zero when never started), `CloseCancelled` and `Succeeded`. `FleetOutcome` says how a target ended:

| `FleetOutcome` | `Value` | `Error` | Meaning |
|---|---|---|---|
| `Succeeded` | What the operation returned | `null` | The operation returned on the target. `CloseCancelled` says that the run was cancelled while its call was still ending (see below) |
| `Failed` | default | The exception | The target could not be resolved or reached, or the operation threw |
| `TimedOut` | default | A `TimeoutException` | The target did not finish within `PerTargetTimeout` |
| `Cancelled` | default | `null` | The run was cancelled before the operation for the target returned, whether the call had been started or not; also a call that ended badly at that moment (see below) |
| `Skipped` | default | `null` | The target was not started because an earlier target failed and `StopOnFirstFailure` was set |

**Devices and slots.** How many sessions one device takes is not the business of the runner: the client takes the slots from its
lease coordinator, so targets that name one device (the same address, or the same `DeviceTarget.DeviceKey`) share
`NetTillerOptions.MaxConcurrentSessionsPerDevice` of the credential domain, whatever the degree of parallelism is. A target that has to
wait for a slot waits inside the client, up to `SessionAcquireTimeout`, **and holds one of the places of the run while it waits**, so a
fleet with many targets for one device needs a longer wait or fewer places. No setting of the runner limits the sessions of a device.

**The session pool.** A run **never pools its sessions**. Each target opens one session, runs the operation on it and closes it, and the
slot is free again when the target ends: the call of the runner is `ExecuteAsync`, which does not take part in the pool of the client,
and `FleetOptions` has no pool setting. With `SessionPoolEnabled` off, the default, a run creates no pool object, starts no timer for a
pool and keeps no state between targets. With it on, the pool is neither used nor fed by the run; a session that earlier calls left
idle in the pool holds the slot of its device, and the client closes it when a target of the run is refused that slot, as it does for
every call that does not use the pool.

**Cancelling is not an error.** When the token of the run is cancelled, `RunAsync` and `RunStreamingAsync` give **every target that
has no result yet its result at once, without waiting for the sessions**: `Succeeded` when its operation had already returned,
otherwise `Cancelled`.

- The calls that were in flight are cancelled, and **each of them closes its session and releases its slot on its own**, as a cancelled
  call of the client does, bounded by `NetTillerOptions.SessionCloseTimeout`. The closes that are still running when the run returns
  finish in the background within that bound, and the leases are released. The run has nothing to throw about them: the
  runner keeps reading the outcome of every call it started, so a call that fails after the run returned is read and
  dropped.
- Targets that were not started are never started after the cancellation. A token that is already cancelled gives a run in which
  every target is `Cancelled`; the streaming form goes on with a `Cancelled` result for every target without one, and ends.
- **A `Cancelled` target that has a `StartedAt` is not a promise that nothing happened on the device.** Its operation was running,
  or was cut short, and may have changed the device. A caller that runs operations that change devices treats such a target as
  unknown and checks the device.
- **A target whose operation had returned** while its call was still ending is `Succeeded`, with the value and `CloseCancelled`
  set. The flag covers everything between the return of the operation and the end of its call: the close of the session and the
  steps the client takes after the operation. The run does not wait for them, how they end is never reported, and the `Duration`
  of such a target ends at the cancellation. A call that had ended well but whose result was not yet recorded is `Succeeded`
  without the flag. A call that ended badly at that moment (the operation threw, a later step failed, or the call was cut short) is
  `Cancelled` with no value and no error, even when its operation had returned. The steps after the operation can
  observe the token of the run. Which of the three a target then gets depends on whether its call ended before the run
  reported it, so one cancellation can report such targets differently.
- **What the flag does not say.** `Value` is what the operation returned as the run saw it. A host `INetTillerOperationFilter` can
  replace the value after the operation returned, fail after the cancellation or run the operation again, and the run reports none
  of that.
- To report a value after a cancellation the run keeps one slot of `T` for each target, on a streaming run too, until the target has
  its result.
