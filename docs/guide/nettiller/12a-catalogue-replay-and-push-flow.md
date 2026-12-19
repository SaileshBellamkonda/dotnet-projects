# NetTiller — Workflows

## 12. Workflows

`NetTiller.Workflow` provides nine workflows (eight catalogue items; the scheduled-backup one is a two-part pair) on
`WorkflowBase<TInput, TResult>`, registered with `AddNetTillerWorkflows()` on the worker builder. Names and versions are
constants in `NetTillerWorkflowConstants` (`WORKFLOW_*_NAME`, `WORKFLOW_*_VERSION`, all `V2`; the class is in
`NetTiller.Workflow.Abstractions`) so a client can start one without referencing the implementation project. Workflows
reference **only** the step interfaces ([section 11](11a-registration-and-step-catalogue.md#11-workflow-steps)), never the step implementation project, and
pick the credential domain from `DeviceTargetV2.ServiceKey`. A workflow does not fault on what a device does: a device
failure is a value in the result (`Outcome`, `ErrorCode`) and the instance completes; it faults for an input that is
wrong ([input checks](#input-checks)). The Durable Task versions of these orchestrations (`NetTiller.DTFx*`) are a
separate layer, documented in [the DTFx guide](../dtfx/index.md) and [the DTFx authoring guide](../dtfx/authoring.md), not here.

A repeat of `AddNetTillerWorkflows()` on the same worker builder registers nothing (the engine refuses a name and version
that is registered twice when the worker is built); another worker builder (another worker key) registers its own. A
call that threw before it registered anything can be made again; after a throw part way through, the workflows
registered so far stay on the builder and a retry is not promised.

### 12.1 Catalogue

| # | Constant | Name (`NetTiller/...`) | Input, output | Purpose |
|---|---|---|---|---|
| 1 | `WORKFLOW_DEVICE_WAIT_*` | `Device/WaitUntilReachable` | `DeviceWaitInputV2`, `DeviceProbeResultV2` | Probe with `Connection/Test` and wait on a durable timer between probes (`Interval` 10 s, `BackoffCoefficient` 1.5, `MaxInterval` 1 min; the last wait is cut to the time that is left, then one final probe runs) until the device is connected or `Timeout` (10 min; zero probes once) has passed. A failure that a repeat cannot fix (authentication, host key, an unsupported request) ends the wait at once; the probe's own `IsRetriable` decides when it reports one ([section 12.8](12b-commit-model-fleet-port-down-and-planners.md#128-reading-a-failure)). Returns the last probe with `Duration` set; it does not fault on a device failure. A probe that the step raised becomes a failed probe built from the failure (its code, the bounded message and `IsRetriable`, with `FailureKind` left `null`); a failure raised without a step code is waited on until the deadline. A server that is gone behind a Docker-published port (the userland proxy keeps accepting TCP and closes before any banner) fails at once as `ConnectFailed`, never as a refusal or a timeout; it is retriable, so the workflow keeps polling. |
| 2 | `WORKFLOW_DEVICE_RUN_*` | `Device/RunCommands` | `DeviceRunInputV2`, `DeviceRunResultV2` | Run a command batch on one device (`Command/SendBatch`) under the input's retry policy; with the default `Spec.Intent` a failure that the library reports as not retriable after a command was sent is not retried (see **Which calls are retried** below for what is repeated anyway). Returns `{DeviceName, Outcome, ErrorCode, Error, Commands}`; never faults on a device-level failure. A command that fails inside the returned batch makes the run `Failed` with the code of the first failed command, and is not retried. |
| 3 | `WORKFLOW_FLEET_RUN_*` | `Fleet/RunCommands` | `FleetRunInputV2`, `FleetResultV2` | Fan out the device-run workflow as child workflows in waves of `MaxParallel` (`NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL`, 10) under a failure budget (`ContinueOnDeviceFailure` true, `MaxFailurePercent` 100; `ContinueOnDeviceFailure = false` stops after the first wave that contains a failure); outputs omitted unless `IncludeOutputs`. |
| 4 | `WORKFLOW_CONFIG_BACKUP_*` | `Config/Backup` | `ConfigBackupInputV2`, `ConfigBackupResultV2` | `Config/Get` per requested source (default: running), hash, and `Changed` versus `PreviousSha256` (a first backup, with no previous hash, reports `Changed = true`; a failed fleet entry reports `null`); the text is returned only with `IncludeText`, and the hashes are keyed (HMAC-SHA256, `KeyedHash` in the result) when the request sets `KeyedHash` and the worker holds the key `ConfigHashKey`. `Sha256` and `Changed` describe the **first** source in `Sources`; every source has an entry in `Snapshots`. A device that answers with no text, or with a rejection, ends the backup as `Failed` with `ConfigRejected` (not retried), so an error message is never recorded as a configuration and never flips the hash. |
| 5a | `WORKFLOW_FLEET_BACKUP_*` | `Fleet/Backup` | `FleetBackupInputV2`, `FleetResultV2` | Fleet-shaped fan-out of the config backup; each entry holds hashes and a changed flag, and the redacted text only with `IncludeText` (at most 25 devices); `PreviousHashes` by device name, compared ignoring case. |
| 5b | `WORKFLOW_FLEET_SCHEDULED_BACKUP_*` | `Fleet/ScheduledBackup` | `FleetScheduledBackupInputV2`, `FleetResultV2` | An eternal loop: one `Fleet/Backup` child, a durable timer (`Interval`, default 1 day), then `ContinueAsNew` carrying the latest hashes by device name (a device whose backup failed keeps its earlier hash) and the `Iteration` count; optional `MaxIterations` (the workflow then completes with the result of the last backup, without a final wait). Terminate the instance to stop it. A child that faults counts as an aborted run (`Aborted`, reason "The backup run failed unexpectedly.") and the loop continues. `ContinueAsNew` discards the return value of every iteration but the last, so read the per-run results from the outputs of the `Fleet/Backup` child instances. |
| 6 | `WORKFLOW_CONFIG_PUSH_*` | `Config/Push` | `ConfigPushInputV2`, `ConfigPushResultV2` | Safe change of one device ([section 12.3](#123-the-push-flow-configpush)). |
| 7 | `WORKFLOW_FLEET_PUSH_*` | `Fleet/Push` | `FleetPushInputV2`, `FleetPushResultV2` | Rolling change: canary, waves, pauses, failure budget ([section 12.5](12b-commit-model-fleet-port-down-and-planners.md#125-fleet-push-canary-waves-budget)), a child `Config/Push` per device. |
| 8 | `WORKFLOW_PORT_DOWN_*` | `Port/Down` | `PortDownInputV2`, `PortDownResultV2` | Diagnose and, optionally, bounce down interfaces on one device ([section 12.7](12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)); each bounce is two child `Config/Push` runs. |

Common shapes: `DeviceTargetV2(Name, Host, Port?, DeviceType?, ServiceKey?, Site?, Role?)` plus `Tags` and the init-only `EnterSequence?` (the Enter key of the device, [Enter sequence](03-options.md#enter-sequence); a value that differs from the configuration is a request override, so it is refused while `AllowRequestConnectionOverride` is off, [section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy));
`CommandRunSpecV2(Commands)` with `Options`, `ReadTimeout`, `ErrorPattern`, `StopOnError`, `Intent`
(`DeviceCommandIntent`, `MayChange` by default); `DeviceRetryPolicyV2`
(`MaxAttempts` 3, `FirstInterval` 5 s, `BackoffCoefficient` 2.0, `MaxInterval` 1 min; a `null` `Retry` on an input means
these defaults, and `MaxAttempts = 1` turns retrying off; the retry waits on a durable timer between attempts only, so
an exhausted chain of N attempts writes N-1 timers, and a non-retriable code such as `HostKeyRejected` costs one attempt
and no timer); `DeviceOutcome` (`Succeeded`, `Failed`); `FleetSummaryV2`/`FleetDeviceEntryV2` (`Total`, one entry per
device with its outcome name, failed flag, uncertain flag, error code, hashes and, for a backup with `IncludeText`, the text, and the counts `Succeeded`, `Failed`, `NotAttempted`,
`Aborted`, `AbortReason`, `WavesCompleted`). A target is turned into a credential-free connection override (host, port,
device type); the credentials come from the credential domain the `ServiceKey` selects
([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)).

**Which calls are retried.** Read-only steps go through `context.CreateRetryableClient<T>(policy, serviceKey)`. The
policy is a `StepRetryPolicy` built from the input's `DeviceRetryPolicyV2` (`FirstInterval`, `MaxAttempts`,
`BackoffCoefficient`, `MaxRetryInterval` = `MaxInterval`) whose `ShouldRetry` is
`!NetTillerFailure.IsNonRetriable(exception)`, so a failure with no recognized code is retried. The retrying client
repeats a step that **raised**; a failure that a step **returns** inside its result (a rejected command, a failed
probe) is not repeated by it. Steps that change a device use a plain `context.CreateClient<T>(serviceKey)` and are
**never retried by the workflow**, because a retried apply is made safe by the guard inside the step's session.

| Workflow | Retrying client | Plain client |
|---|---|---|
| `Device/WaitUntilReachable` | none | `Connection/Test`: the loop is the retry, with a durable timer between probes and the input's `Timeout` as the deadline |
| `Device/RunCommands`, `Fleet/RunCommands` | `Command/SendBatch` | none |
| `Config/Backup`, `Fleet/Backup`, `Fleet/ScheduledBackup` | `Config/Get` | none |
| `Config/Push` | the guard check (`Command/Send`), the backup and the read-back of an unconfirmed commit (`Config/Get`), the verification (`Command/SendBatch`) | the apply and the rollback (`Config/Send`), `Config/Save`, and the one best-effort `Config/Get` that reads the hash after the change |
| `Port/Down` | `Device/Detect`, `Port/Profile` (one read per run, which reaches no device), the status batch, every single status read, the diagnostics | none (the configuration steps run in the child `Config/Push`) |

The guard check and the verification of `Config/Push` and the port reads of `Port/Down` (the status batch, every single
status read, the diagnostics) read the device for the workflow itself and declare `DeviceCommandIntent.ReadOnly`. They
also repeat a read that failed with `[NT:PatternTimeout]` or `[NT:ReadIncomplete]`, and, for an input persisted without
the intent, one that failed with `[NT:TimeoutAfterChange]`, `[NT:ConnectionLostAfterChange]` or
`[NT:PromptLostAfterChange]` (or `[NT:ParseFailedAfterChange]` or `[NT:UnknownAfterChange]`, the same class): the
commands only read, the failure is
never taken for a pass, and the repeats stay within
the retry policy and the verification window. A command list of the caller (`Device/RunCommands`, `Fleet/RunCommands`)
gets no such extra repeat.

`WorkflowRetryAuditTests` pins which calls are retried and which never are. A run does not tell a command that reads
from one that changes the device by its text: the spec declares it (`CommandRunSpecV2.Intent`). With the default
`MayChange` a failure after a command was sent that the library reports as not retriable carries a non-retriable code
([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)), and so does a parse that `OnErrorRaiseException` raises once the commands ran
(`ParseFailedAfterChange`), so the retry policy does not run the batch again after either. It does not run it again
after the step's own time limit (`TimeoutAfterChange`) or a failure that nothing classifies (`UnknownAfterChange`)
either, also where they came before the first command. With `ReadOnly` such a failure keeps its retriable code
(`ParseFailed` for the parse, `Timeout` for the limit) and the whole command list is run again, within the attempts of
the retry policy; declare it only when every command of the list only reads. Whatever the intent, the batch is also run
again after a failure that the library calls retriable (a connection that fails or is too slow, no free session), after
the codes that stay retriable after a send (`DeviceBusy`, `TransferFailed`, `LeaseStoreUnavailable`,
[section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)) and after a foreign failure that a registered classifier gives a retriable code
other than `Timeout` or `Unknown`.

`Retry.MaxAttempts = 1` stops every repeat of the retry policy, but it does not make a batch run at most once. A step
runs at least once: after a lost worker or an expired lease the engine delivers it again, whatever the retry policy and
the intent say ([the workflow authoring guide](../workflow/authoring-guide.md#the-determinism-rule)). It does the same
when it cancels a step (a lost lease, a worker shutdown) that has passed its own time limit and is still closing
([section 11.1](11a-registration-and-step-catalogue.md#111-registration)). A batch whose second run would do harm needs more than the setting: make its
commands safe to repeat, or make the change with `Config/Push` and a guard whose `SkipIfMatches` matches the changed
device, which keeps a change that was applied from being sent again ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)).

**Bounds.** A fleet accepts at most **500 targets** (`NetTillerWorkflowConstants.MAX_FLEET_TARGETS`); more fails the
workflow before anything is scheduled. A fleet backup that asks for the configuration text (`IncludeText`) accepts at
most **25** (`MAX_FLEET_TEXT_TARGETS`), because the text of every device is carried through `ContinueAsNew`. Target names must be unique within a run, compared without regard to case (the
child instance ids come from `context.NewGuid().ToString("N")`; the name travels in the child input). The parent keeps
only a small entry per device and calls `context.ContinueAsNew(...)` once **200 devices**
(`FleetRunInputV2.ContinueAsNewEvery`, `NetTillerWorkflowConstants.DEFAULT_CONTINUE_AS_NEW_EVERY`) have run in the
current execution, carrying the summary so far in `Progress` (callers leave it `null`), so its history stays bounded
(the count is checked between waves, so an execution can pass 200 by up to one wave); each device runs in a child
instance with its own history. A child that faults for a reason other than a device failure is recorded as a failed
device carrying the code of its failure, so one bad child never faults the fleet.

**Child instances are hidden.** The children of the fleet workflows (the `Fleet/Backup` runs of the scheduled backup
among them) and of `Port/Down` are [sub-workflows](../workflow/authoring-guide.md#sub-workflows), which are hidden by
default: lists, counts, trends and recent runs leave them out unless they ask for hidden instances. Each is still
returned by its id and among the children of its parent.

#### Input checks

Every body begins with one validation call that **collects every problem** of its input and fails the instance once
with an `ArgumentException` whose message lists them: at most 20 problems (`MAX_VALIDATION_MESSAGES`), joined by
`DeviceRequestValidation.Join` into at most 1,024 characters. No step, timer or child has run by then. A missing `Spec`
or `Change` is one problem and its content is not judged. Device-level failures are values in the result, so an invalid
input is the way these workflows fault (a defect aside). The one other exception is carried `Progress` that does not
match the targets (another total, or more entries than targets), which throws an `InvalidOperationException`. The
checks:

| Area | Rule |
|---|---|
| Targets | A target has a name and a host. A fleet has at least one target and at most **500** (`MAX_FLEET_TARGETS`; more is one problem and the names are not compared; a backup with `IncludeText` takes at most **25**, `MAX_FLEET_TEXT_TARGETS`), and the names are unique ignoring case. |
| Commands | The command list of a run or a change is not empty and has no blank line; rollback commands may be empty but have no blank line; the verification commands are not empty and have no blank line. |
| Durations | No negative duration. No wait, interval, pause, retry interval, timeout or reconcile timeout above 366 days (`MAX_TIMER_DAYS`). Polling and retry intervals are positive and the backoff coefficient is finite and at least 1. A read or commit timeout is not negative and not above `int.MaxValue` milliseconds (`MAX_DEVICE_TIMEOUT_MILLISECONDS`). |
| Wait | `Interval` and `MaxInterval` positive; `Timeout` from zero (one probe) to 366 days. |
| Patterns | Guard, expected and forbidden patterns are valid for the linear-time engine ([section 12.2](#122-replay-safety)); `ExpectPatterns` itself is present but may be empty, and an expected pattern is never `null` (an empty string accepts any output). A guard has a command. |
| Fleet shape | `MaxParallel` or `WaveSize` at least 1, canary count not negative, failure percentage 0 to 100, `ContinueAsNewEvery` at least 1, `PauseBetweenWaves` from zero to 366 days. |
| Retry | `MaxAttempts` at least 1, positive `FirstInterval` and `MaxInterval`, a finite `BackoffCoefficient` of at least 1. |
| Backups | At least one defined `Sources` entry; `PreviousHashes` without two device names that differ only by case; for the scheduled backup, `MaxIterations` `null` or at least 1 and a positive `Interval`. |
| Change | A defined `SaveMode`; `CommitReconcileTimeout` from zero to 366 days; `CommitTimeout` and every `ReadTimeout` within the device bound. |
| Port down | [Section 12.7](12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown). |

#### Starting a workflow

A client starts a workflow with the constants, so it needs only `NetTiller.Workflow.Abstractions`, and reads the result
from the finished instance (`IWorkflowClient` and `IPayloadSerializer` come from the workflow engine;
`samples/Web/NetTillerWorker` shows the complete wiring):

```csharp
static async Task<FleetPushResultV2?> RollOutAsync(
    IWorkflowClient client,
    IPayloadSerializer serializer,
    IReadOnlyList<DeviceTargetV2> devices,
    CancellationToken cancellationToken)
{
    ConfigChangeV2 change = new(["ntp server 10.0.0.1"])
    {
        Guard = new DeviceConfigGuardV2(
            "show running-config | include ^ntp server",
            SkipIfMatches: @"^ntp server 10\.0\.0\.1$"),
        Verify = new ConfigVerifyV2(["show running-config | include ^ntp server"], [@"^ntp server 10\.0\.0\.1$"]),
        RollbackCommands = ["no ntp server 10.0.0.1"],
    };
    FleetPushInputV2 input = new(devices, change) { CanaryCount = 1, WaveSize = 5, MaxFailurePercent = 20 };

    string instanceId = $"ntp-{Guid.NewGuid():N}";
    _ = await client.StartWorkflowAsync(
        instanceId,
        NetTillerWorkflowConstants.WORKFLOW_FLEET_PUSH_NAME,
        NetTillerWorkflowConstants.WORKFLOW_FLEET_PUSH_VERSION,
        input,
        cancellationToken);

    WorkflowSnapshot? snapshot = await client.WaitForCompletionAsync(
        instanceId,
        executionId: null,
        TimeSpan.FromHours(1),
        cancellationToken);
    if (snapshot is null || snapshot.Status != WorkflowStatus.Completed || string.IsNullOrEmpty(snapshot.Output))
    {
        return null;   // a failed instance means the input was rejected: its failure lists every problem
    }

    return (FleetPushResultV2?)serializer.Deserialize(snapshot.Output, typeof(FleetPushResultV2));
}
```

### 12.2 Replay safety

A workflow body is re-executed from the start on every replay and must take the same decisions every time. The rules
the project follows are asserted by `SourceHygieneTests` (`NetTiller.Workflow.Tests`), which scans every source file
under `src/nettiller/Workflow` with its comments stripped: the workflows, the pure planners, the `Abstractions/`
contracts and the registration extension. Only the nested `Steps/` project, whose code runs once per step execution, is
left out.

- Time only from `context.CurrentUtcDateTime`; waits only with a durable timer, `context.CreateTimer(fireAt, state)`,
  and the scan requires the fire time of every timer to be computed from `CurrentUtcDateTime`; identifiers only from
  `context.NewGuid()`. No `DateTime.Now`/`UtcNow`/`Today`, `TimeProvider`, `Stopwatch`, `Guid.NewGuid`, `Task.Delay`,
  `Thread.Sleep`, `Random`/`RandomNumberGenerator`, `Environment.*`, file, directory or network I/O, and no mutable
  static fields or properties (a dedicated regex gate checks for `static` members that are not `readonly` or a
  `{ get; }`-only property).
- **No metrics, spans and log lines** from a body (they would repeat on every replay), so no `ILogger`, `Meter`,
  `IMeterFactory`, `Counter<`, `Histogram<`, `ActivitySource` or `LoggerMessage`, and no `"instance.id"` or
  `"execution.id"` literal (unbounded tag values). The steps carry the telemetry: the step instruments in
  [section 10.2](10a-instruments-and-logging.md#102-workflow-step-instruments), the step span in [section 10.4](10b-tracing-and-transcripts.md#104-tracing) and the log lines in
  [section 10.3](10a-instruments-and-logging.md#103-logging).
- No thread-pool continuations (`Task.Run`, `Task.Factory`, `ThreadPool`, `RunContinuationsAsynchronously`) and no
  blocking waits (`.Wait()`, `.Result`, `.GetAwaiter().GetResult()`).
- `ConfigureAwait(false)` is **forbidden** in this project: every `await` in `Workflows/` ends in
  `.ConfigureAwait(true)`, which keeps the workflow's replay synchronization context.
- Catch specific exceptions only: step failures arrive as `StepFailedException` and child-workflow failures as
  `SubWorkflowFailedException`; both carry a `FailureDetails` with the `[NT:Code]` reason. Per-device children
  (device-run, config-backup, config-push) **catch** step failures and **return** `{Outcome, ErrorCode}`; parents
  also map a faulted child to a failed entry, so one bad child never faults the fleet's fan-out.
- Guard, verification and port patterns are user-supplied, so the workflow evaluator uses
  `RegexOptions.Multiline | CultureInvariant | NonBacktracking` (case-sensitive) with `Regex.InfiniteMatchTimeout`
  (a wall-clock timeout would be nondeterministic on replay); the allow and deny patterns of `Port/Down` use
  `IgnoreCase | CultureInvariant | NonBacktracking` with the same infinite timeout. The scan requires every regular
  expression of the sources to be linear-time with an explicit infinite timeout and bans `GeneratedRegex`;
  backreferences, lookarounds, atomic groups, balancing groups and conditionals are rejected up front by the input
  checks.
- Names are written once: every `[Workflow]` attribute uses the `WORKFLOW_*` constants, no string literal outside
  `NetTillerWorkflowConstants.cs` spells a `NetTiller/` name, and the scan expects exactly nine attributes.
  `WorkflowCatalogTests` pins the nine names with their versions and requires every workflow class to be `internal`,
  `sealed`, derived from `WorkflowBase<,>`, constructible without arguments and free of mutable fields.
- A behaviour change after a release is a new workflow `Version` next to the old one, which stays registered while
  instances are in flight.

The replay harness (section 13.4 of `docs/dev/nettiller/testing.md`) replays every turn of
every workflow from the start, so a body that decides differently on a replay fails there as well.

### 12.3 The push flow (`Config/Push`)

The decisions are a pure function of step results (`ConfigPushPolicy`, in `Planning/`,
[section 12.9](12b-commit-model-fleet-port-down-and-planners.md#129-the-planners-and-the-fleet-loop)), unit-tested exhaustively; the workflow runs the step the policy
names.

1. **Guard** (optional `ConfigChangeV2.Guard`): the guard command is read with `Command/Send`. A `SkipIfMatches` match
   ends as `AlreadyApplied`; a failed precondition (`RequireMatches`) ends as `Failed` with `VerifyFailed` and no
   rollback (nothing changed); a guard command that fails ends as `Failed` with its code. This check is an early exit,
   judged on the worker's capped output, so a cut output (`OutputTruncated`) decides nothing in either direction: it
   never fails the precondition (the pattern may lie beyond the cut), and it never ends the push as `AlreadyApplied`
   either, because a pattern that ends in `$`, `\b` or `\z` also matches where the text was cut (a cut
   `ntp server 10.0.0.12` ends in `ntp server 10.0.0.1`, which `10\.0\.0\.1$` matches) and that verdict is final. The
   push goes on, and the applying step repeats the guard over the **full** output inside its own session and decides
   there; a skip it finds after such a cut guard ends the push as `AlreadyApplied` as well, with no verification and no
   save (`ChangeApplied`, `Committed` and `Saved` stay `false`). **That ending cannot tell a change that was already
   there from one that an earlier delivery of the same step applied** (an engine redelivery after a worker crash
   between the apply and its return): in the second case the device holds the change unverified and, with
   `SaveMode = Save`, unsaved. The push does not carry on to verification and save here (a skip after a guard step that
   decided does, see step 3), because verifying on a device whose guard output could not be read whole could roll back
   configuration that was there before the push. The result holds the evidence: with a backup and `CaptureAfterChange`,
   equal `BeforeSha256` and `AfterSha256` mean the configuration did not change during the push (the change was there
   before it), different hashes mean the device changed meanwhile, so read it and save it if it should persist.
   Narrowing the guard command (`show run | include ntp`) so its output is not cut avoids the case altogether.
2. **Backup** (`BackupBeforeChange`, default `true`): `Config/Get`; its hash is `BeforeSha256`. A failed backup ends the
   push as `Failed` with its code: a change is never applied without the backup that was asked for.
3. **Apply**: one `Config/Send` through the plain client (`SkipOutput | OnErrorReturnOutput`, plus `CommitAfter` when
   the change commits, `NoDefaultErrorPattern` when set, and `RequireSaveSupport` when `SaveMode` is `Save`) with the
   `Guard` repeated inside the session, the
   `ErrorPattern`, the `ReadTimeout`, the `CommitTimeout` (with `CommitAfter` only) and the `RollbackCommands`, which the
   step sends in-session only once the device had accepted at least one line
   ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). The push reads what the step reports in three states of the rollback
   (`NetTillerRollbackOutcome`: `NotNeeded`, `RolledBack`, `Unknown`), from the returned result or from the tokens of the
   failure reason, never from a message text:

   | The step reports | The push ends as | `PartiallyApplied` | `RollbackAttempted` |
   |---|---|---|---|
   | A rejected line, returned, with `Rollback = RolledBack` (or only the `RolledBack` flag set) | `RolledBack`, `ConfigRejected` | no | yes |
   | A rejected line, returned, with `Rollback = Unknown` | `Failed`, `ConfigRejected` | yes | as the step reports it |
   | A rejected line, returned, `Rollback = NotNeeded`, and earlier lines may be on the device | `Failed`, `ConfigRejected` | yes | as the step reports it |
   | A rejected line, returned, `Rollback = NotNeeded`, and the device holds none of the earlier lines | `Failed`, `ConfigRejected` | no | as the step reports it |
   | A failure raised with `[NT:Rollback=RolledBack]` | `RolledBack`, with the code of the failure | no | yes |
   | A failure raised with `[NT:Rollback=Unknown]` or `[NT:Rollback=Failed]` | `Failed`, with its code | yes | only with the `Failed` token |
   | A failure raised with `[NT:Partial=Yes]` and no rollback token | `Failed`, with its code | yes | no |
   | A failure raised with a step code and no token (nothing was sent, or nothing needs undoing) | `Failed`, with its code | no | no |
   | A failure raised with no step code (the worker was lost) | `Failed`, `Unknown` | yes | no |
   | `CommitOutcomeUnknown` raised, or a result under `CommitAfter` with `Committed = false` | the read-back of [section 12.4](12b-commit-model-fleet-port-down-and-planners.md#124-commit-model-flow-and-reconcile-outcomes) | | |

   `ChangeApplied` stays `false` in every row and is never set for a partial change. "Earlier lines may be on the
   device" is read from the worker's `RetainedLineCount` when it knows what the device still holds (`0` clears the
   flag, a positive count sets it); a count that is unknown falls back to `LinesSent`: anything but exactly one line
   sent counts as "earlier lines may be there", because the lines before the rejected one may be on the device (live, or
   staged in the candidate on a commit-model platform). The more cautious of the three-state report and the line counts
   wins, so a report of `NotNeeded` never clears what the counts say. On the private-candidate platforms (IOS-XR,
   VyOS, Huawei VRPv8, Nokia SR Linux) a rejected line, and a commit the device refuses, report `RetainedLineCount = 0`
   and run no rollback (`RollbackAttempted` stays `false`, the push ends `Failed` with `ConfigRejected` and is **not**
   partial), unless the push has a commit line of its own before the rejection, which keeps the conservative reading
   ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). `Port/Down`'s shutdown refused on such a platform therefore ends
   `RemediationFailed` without `RequiresOperator`.

   A raised failure carries `[NT:Partial=Yes]` when the device still holds lines it accepted, or may (no rollback is
   confirmed and no discard or abort took the lines off again): a raised rejection, a mid-push timeout or lost prompt,
   a connection that closed between two lines, a failure to leave configuration mode, and a `StepTimeout` of the whole
   step while the lines were being sent, as much as a returned rejection. No rollback runs past the deadline. None is
   attempted after a write that failed on a lost connection; after a channel that closed while a reply was read the
   rollback lines are still sent, and they fail. A timeout that hits before the first line was accepted is not flagged.
   With
   `CommitAfter`, a deadline while a line was still to be written is a plain `Timeout` (nothing was committed: the
   commit follows the last line), so the push ends as `Failed` and flagged instead of going to the read-back of
   [section 12.4](12b-commit-model-fleet-port-down-and-planners.md#124-commit-model-flow-and-reconcile-outcomes), which only a deadline after every line was written
   (`CommitOutcomeUnknown`) does. Read the device before retrying a flagged failure.

   If the in-session guard reports the change already present (a step redelivered by the engine, or a change that
   landed after the pre-check), the push carries on to verification and save as if it had applied, unless the guard
   step's output was cut (step 1), when it ends as `AlreadyApplied` instead. A redelivered step sends no line twice
   when the change has a `Guard` whose `SkipIfMatches` matches the state after the change (the check runs in the
   step's session before its first line is written; `Committed` stays `false` after such a skip, because the earlier
   delivery's commit was not seen); a change without such a guard (none, a `RequireMatches`-only guard, or a skip
   pattern that the changed device does not match) sends its lines again.
4. **Verify** (optional `ConfigVerifyV2`; `ExpectPatterns` is required but may be empty): run `Commands` as one batch
   and evaluate `ExpectPatterns` (all must match) and `ForbidPatterns` (none may) on the outputs joined by line breaks.
   A mismatch or a retriable fault waits (`Interval` 5 s, `BackoffCoefficient` 1.5, `MaxInterval` 30 s) on **durable
   timers** and re-checks until `Timeout` (60 s; zero checks once), so a slow-converging device is not rolled back
   early; the last wait is cut to the time that is left. A fault that a repeat cannot fix stops re-checking
   ([section 12.8](12b-commit-model-fleet-port-down-and-planners.md#128-reading-a-failure)): a rejected verification command (`CommandRejected`) is one. The patterns
   are judged here, on the output the worker returned, which it caps (`MaxOutputLength`, `MaxBatchOutputLength`).
   **A cut output fails closed.** If any verification result has `OutputTruncated` (including a result whose text the
   batch budget dropped), neither an absent pattern nor a matching one proves anything: a pattern that ends in `$`,
   `\b` or `\z` also matches where the text was cut, and one that can match a line break can match the break that joins
   two results of a batch, so a match in what is left is not a match in the whole. Every check with a pattern to judge,
   expected or forbidden, is therefore a non-retriable fault, `[NT:Unsupported]` ("the verification output was cut at
   the worker's output limit"), which stops re-checking at once and goes to the rollback (or ends as `Failed`) instead
   of passing or failing on a guess. Only a verification with no pattern at all (nothing a text could change) passes.
   Narrow the verification commands (`show run | include ...`) or raise the limits. When the window ends and there are
   no `RollbackCommands`, the push ends as `Failed` with `VerifyFailed` (or the fault's code) and `ChangeApplied = true`.
5. **Rollback** (on a verification that never passes, when `RollbackCommands` exist): a second `Config/Send` with the
   rollback lines (and `CommitAfter` when the change commits) through the plain client. Success ends as `RolledBack`
   with the reason code of the verification; a failed rollback ends as `Failed`, still with the verification's code,
   with `ChangeApplied = true`. The two fields then disagree: `ErrorCode` keeps the verification's reason, but `Error`
   carries the text of the rollback's own failure (a verification mismatch followed by a rollback that could not
   connect reads `VerifyFailed` with a connection-error text), and `RollbackAttempted` is `true` as soon as the policy
   decides to roll back, also when the rollback never reached the device. Read the device, not the pair.
6. **Save** (`SaveMode`, default `Save`) only after verification: `Config/Save`, once. `ConfigPushSaveMode.None` skips
   it; `SaveIfSupported` accepts a device type with no save command (the result carries `SaveUnsupported = true`, and
   the failed `Config/Save` step logs one Warning). On a push with `CommitAfter`, which IOS-XR, Junos and PAN-OS require
   because they persist by the commit, `Save`, the default, is refused by the applying step before its first line
   ([`RequireSaveSupport`](11a-registration-and-step-catalogue.md#112-step-catalogue)): the push ends as `Failed` with `Unsupported` and nothing is applied. On
   another device type without a save command (`linux`, `fortinet`, `generic`, `mikrotik_routeros`) `Save` ends as
   `Failed` with `Unsupported`, change applied and not saved. A save that the device refuses fails the step as
   `ConfigRejected`, and the text is worded for a configuration line ("The device rejected the configuration line '<save command>'"), which misleads: it
   is the save, after the change was applied and verified.

The result `ConfigPushResultV2`: `Outcome` (`ConfigPushOutcome`: `Applied`, `AlreadyApplied`, `RolledBack`, `Failed`,
`NotApplied`, `Unknown`), `ErrorCode`, `Error` (bounded to 512 characters), `BeforeSha256`, `AfterSha256` (read once,
best effort, when `CaptureAfterChange` and the applying step ran), `ChangeApplied`, `Saved`, `RollbackAttempted`,
`VerifyAttempts` (the read-back's verification counts too), `Committed`, `CommitReconciled`, `SaveUnsupported`,
`PartiallyApplied`.

**A device in an unknown state.** A `Failed` push whose device may not be in its pre-change state, by either marker
(`PartiallyApplied`, or `ChangeApplied`: a verification that never passed for a change without rollback lines, a
rollback that failed, a save that failed), starts its `Error` with a fixed advice, "The device may not be in its
pre-change state. Read its configuration before sending anything to it again.", so that the advice survives the bound
on the text; the message of the failure follows it. A `RolledBack` push, a `Failed` push that never touched the device,
and a successful one carry no advice; an `Unknown` push says in its own text that the device needs a review before the
change is sent again. `PortDownPolicy.RequiresOperatorAfter` reads the same markers: `Unknown`, or `Failed` with
`PartiallyApplied` or `ChangeApplied`.

`ConfigChangeV2` also has `ErrorPattern` and `ReadTimeout` (a negative `ReadTimeout` or `CommitTimeout`, in the change
or its verification, fails the input validation). A rejected line is detected by the device type driver's own default
pattern when `ErrorPattern` names none. `ConfigChangeV2.NoDefaultErrorPattern` (`bool`, default `false`) opts a push out
of that default, the same as `DeviceConfigOptions.NoDefaultErrorPattern` does for `Config/Send`; the config-push
workflow ORs the flag into the fixed `DeviceConfigOptions` combination it builds when the property is set, applying to
both the apply request and its in-session rollback. A fleet push onto a platform with a default pattern detects a
rejection unless its own `ErrorPattern` matches nothing on purpose, or `NoDefaultErrorPattern` is set. A push to a platform
with no default pattern (`linux`, `generic`, `generic_termserver`, `terminal_server`) needs one of the two and is refused
as `[NT:Unsupported]` before a line is sent otherwise.

**When the device goes away during a push** (pinned by `SshdRestartContainerLabTests`, with an `sshd` that is stopped
and started again). A refused or reset connection is `[NT:ConnectFailed]`, a retriable fault, so verification keeps
polling on its durable timers through the outage: with `sshd` back inside the window the push ends `Applied` after the
later verification attempts; with `sshd` still down when the window ends it ends `Failed` with `ConnectFailed`,
`ChangeApplied = true` and `RollbackAttempted = true` (the rollback could not connect): the change is on the device,
the `Error` starts with the advice above, and that combination is the sign that an operator has to look at the device.

### 12.4 Commit-model flow and reconcile outcomes

Moved to [Workflows: commit model, fleet push, port-down and planners](12b-commit-model-fleet-port-down-and-planners.md#124-commit-model-flow-and-reconcile-outcomes).

### 12.5 Fleet push: canary, waves, budget

Moved to [Workflows: commit model, fleet push, port-down and planners](12b-commit-model-fleet-port-down-and-planners.md#125-fleet-push-canary-waves-budget).

### 12.6 `ConfigChangeV2` commit and save modes per platform

Moved to [Workflows: commit model, fleet push, port-down and planners](12b-commit-model-fleet-port-down-and-planners.md#126-configchangev2-commit-and-save-modes-per-platform).

### 12.7 Port-down diagnosis and remediation (`Port/Down`)

Moved to [Workflows: commit model, fleet push, port-down and planners](12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown).

### 12.8 Reading a failure

Moved to [Workflows: commit model, fleet push, port-down and planners](12b-commit-model-fleet-port-down-and-planners.md#128-reading-a-failure).

### 12.9 The planners and the fleet loop

Moved to [Workflows: commit model, fleet push, port-down and planners](12b-commit-model-fleet-port-down-and-planners.md#129-the-planners-and-the-fleet-loop).
