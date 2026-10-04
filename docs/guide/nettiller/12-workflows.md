# NetTiller — Workflows

## 12. Workflows

`NetTiller.Workflow` provides nine workflows (eight catalogue items; the scheduled-backup one is a two-part pair) on
`WorkflowBase<TInput, TResult>`, registered with `AddNetTillerWorkflows()` on the worker builder. Names and versions are
constants in `NetTillerWorkflowConstants` (`WORKFLOW_*_NAME`, `WORKFLOW_*_VERSION`, all `V2`; the class is in
`NetTiller.Workflow.Abstractions`) so a client can start one without referencing the implementation project. Workflows
reference **only** the step interfaces ([section 11](11-workflow-steps.md#11-workflow-steps)), never the step implementation project, and
pick the credential domain from `DeviceTargetV2.ServiceKey`. A workflow does not fault on what a device does: a device
failure is a value in the result (`Outcome`, `ErrorCode`) and the instance completes; it faults for an input that is
wrong ([input checks](#input-checks)). The Durable Task versions of these orchestrations (`NetTiller.DTFx*`) are a
separate layer, documented in [`dtfx/index.md`](../dtfx/index.md) and [`dtfx/authoring.md`](../dtfx/authoring.md), not here.

A repeat of `AddNetTillerWorkflows()` on the same worker builder registers nothing (the engine refuses a name and version
that is registered twice when the worker is built); another worker builder (another worker key) registers its own. A
call that threw before it registered anything can be made again; after a throw part way through, the workflows
registered so far stay on the builder and a retry is not promised.

### 12.1 Catalogue

| # | Constant | Name (`NetTiller/...`) | Input, output | Purpose |
|---|---|---|---|---|
| 1 | `WORKFLOW_DEVICE_WAIT_*` | `Device/WaitUntilReachable` | `DeviceWaitInputV2`, `DeviceProbeResultV2` | Probe with `Connection/Test` and wait on a durable timer between probes (`Interval` 10 s, `BackoffCoefficient` 1.5, `MaxInterval` 1 min; the last wait is cut to the time that is left, then one final probe runs) until the device is connected or `Timeout` (10 min; zero probes once) has passed. A failure that a repeat cannot fix (authentication, host key, an unsupported request) ends the wait at once; the probe's own `IsRetriable` decides when it reports one ([section 12.8](#128-reading-a-failure)). Returns the last probe with `Duration` set; it does not fault on a device failure. A probe that the step raised becomes a failed probe built from the failure (its code, the bounded message and `IsRetriable`, with `FailureKind` left `null`); a failure raised without a step code is waited on until the deadline. A server that is gone behind a Docker-published port (the userland proxy keeps accepting TCP and closes before any banner) fails at once as `ConnectFailed`, never as a refusal or a timeout; it is retriable, so the workflow keeps polling. |
| 2 | `WORKFLOW_DEVICE_RUN_*` | `Device/RunCommands` | `DeviceRunInputV2`, `DeviceRunResultV2` | Run a command batch on one device (`Command/SendBatch`) under the input's retry policy; with the default `Spec.Intent` a failure that the library reports as not retriable after a command was sent is not retried (see **Which calls are retried** below for what is repeated anyway). Returns `{DeviceName, Outcome, ErrorCode, Error, Commands}`; never faults on a device-level failure. A command that fails inside the returned batch makes the run `Failed` with the code of the first failed command, and is not retried. |
| 3 | `WORKFLOW_FLEET_RUN_*` | `Fleet/RunCommands` | `FleetRunInputV2`, `FleetResultV2` | Fan out the device-run workflow as child workflows in waves of `MaxParallel` (`NetTillerWorkflowConstants.DEFAULT_MAX_PARALLEL`, 10) under a failure budget (`ContinueOnDeviceFailure` true, `MaxFailurePercent` 100; `ContinueOnDeviceFailure = false` stops after the first wave that contains a failure); outputs omitted unless `IncludeOutputs`. |
| 4 | `WORKFLOW_CONFIG_BACKUP_*` | `Config/Backup` | `ConfigBackupInputV2`, `ConfigBackupResultV2` | `Config/Get` per requested source (default: running), hash, and `Changed` versus `PreviousSha256` (a first backup, with no previous hash, reports `Changed = true`; a failed fleet entry reports `null`); the text is returned only with `IncludeText`. `Sha256` and `Changed` describe the **first** source in `Sources`; every source has an entry in `Snapshots`. A device that answers with no text, or with a rejection, ends the backup as `Failed` with `ConfigRejected` (not retried), so an error message is never recorded as a configuration and never flips the hash. |
| 5a | `WORKFLOW_FLEET_BACKUP_*` | `Fleet/Backup` | `FleetBackupInputV2`, `FleetResultV2` | Fleet-shaped fan-out of the config backup; each entry holds hashes and a changed flag, never text (`FleetBackupInputV2` has no `IncludeText`); `PreviousHashes` by device name, compared ignoring case. |
| 5b | `WORKFLOW_FLEET_SCHEDULED_BACKUP_*` | `Fleet/ScheduledBackup` | `FleetScheduledBackupInputV2`, `FleetResultV2` | An eternal loop: one `Fleet/Backup` child, a durable timer (`Interval`, default 1 day), then `ContinueAsNew` carrying the latest hashes by device name (a device whose backup failed keeps its earlier hash) and the `Iteration` count; optional `MaxIterations` (the workflow then completes with the result of the last backup, without a final wait). Terminate the instance to stop it. A child that faults counts as an aborted run (`Aborted`, reason "The backup run failed unexpectedly.") and the loop continues. `ContinueAsNew` discards the return value of every iteration but the last, so read the per-run results from the outputs of the `Fleet/Backup` child instances. |
| 6 | `WORKFLOW_CONFIG_PUSH_*` | `Config/Push` | `ConfigPushInputV2`, `ConfigPushResultV2` | Safe change of one device ([section 12.3](#123-the-push-flow-configpush)). |
| 7 | `WORKFLOW_FLEET_PUSH_*` | `Fleet/Push` | `FleetPushInputV2`, `FleetPushResultV2` | Rolling change: canary, waves, pauses, failure budget ([section 12.5](#125-fleet-push-canary-waves-budget)), a child `Config/Push` per device. |
| 8 | `WORKFLOW_PORT_DOWN_*` | `Port/Down` | `PortDownInputV2`, `PortDownResultV2` | Diagnose and, optionally, bounce down interfaces on one device ([section 12.7](#127-port-down-diagnosis-and-remediation-portdown)); each bounce is two child `Config/Push` runs. |

Common shapes: `DeviceTargetV2(Name, Host, Port?, DeviceType?, ServiceKey?, Site?, Role?)` plus `Tags` and the init-only `EnterSequence?` (the Enter key of the device, [Enter sequence](03-options.md#enter-sequence); a value that differs from the configuration is a request override, so it is refused while `AllowRequestConnectionOverride` is off, [section 11.6](11-workflow-steps.md#116-request-override-policy));
`CommandRunSpecV2(Commands)` with `Options`, `ReadTimeout`, `ErrorPattern`, `StopOnError`, `Intent`
(`DeviceCommandIntent`, `MayChange` by default); `DeviceRetryPolicyV2`
(`MaxAttempts` 3, `FirstInterval` 5 s, `BackoffCoefficient` 2.0, `MaxInterval` 1 min; a `null` `Retry` on an input means
these defaults, and `MaxAttempts = 1` turns retrying off; the retry waits on a durable timer between attempts only, so
an exhausted chain of N attempts writes N-1 timers, and a non-retriable code such as `HostKeyRejected` costs one attempt
and no timer); `DeviceOutcome` (`Succeeded`, `Failed`); `FleetSummaryV2`/`FleetDeviceEntryV2` (`Total`, one entry per
device with its outcome name, failed flag, error code and hashes, and the counts `Succeeded`, `Failed`, `NotAttempted`,
`Aborted`, `AbortReason`, `WavesCompleted`). A target is turned into a credential-free connection override (host, port,
device type); the credentials come from the credential domain the `ServiceKey` selects
([section 11.6](11-workflow-steps.md#116-request-override-policy)).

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
([section 11.4](11-workflow-steps.md#114-failure-taxonomy)), and so does a parse that `OnErrorRaiseException` raises once the commands ran
(`ParseFailedAfterChange`), so the retry policy does not run the batch again after either. It does not run it again
after the step's own time limit (`TimeoutAfterChange`) or a failure that nothing classifies (`UnknownAfterChange`)
either, also where they came before the first command. With `ReadOnly` such a failure keeps its retriable code
(`ParseFailed` for the parse, `Timeout` for the limit) and the whole command list is run again, within the attempts of
the retry policy; declare it only when every command of the list only reads. Whatever the intent, the batch is also run
again after a failure that the library calls retriable (a connection that fails or is too slow, no free session), after
the codes that stay retriable after a send (`DeviceBusy`, `TransferFailed`, `LeaseStoreUnavailable`,
[section 11.4](11-workflow-steps.md#114-failure-taxonomy)) and after a foreign failure that a registered classifier gives a retriable code
other than `Timeout` or `Unknown`.

`Retry.MaxAttempts = 1` stops every repeat of the retry policy, but it does not make a batch run at most once. A step
runs at least once: after a lost worker or an expired lease the engine delivers it again, whatever the retry policy and
the intent say ([the workflow authoring guide](../workflow/authoring-guide.md#the-determinism-rule)). It does the same
when it cancels a step (a lost lease, a worker shutdown) that has passed its own time limit and is still closing
([section 11.1](11-workflow-steps.md#111-registration)). A batch whose second run would do harm needs more than the setting: make its
commands safe to repeat, or make the change with `Config/Push` and a guard whose `SkipIfMatches` matches the changed
device, which keeps a change that was applied from being sent again ([section 11.2](11-workflow-steps.md#112-step-catalogue)).

**Bounds.** A fleet accepts at most **500 targets** (`NetTillerWorkflowConstants.MAX_FLEET_TARGETS`); more fails the
workflow before anything is scheduled. Target names must be unique within a run, compared without regard to case (the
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
| Targets | A target has a name and a host. A fleet has at least one target and at most **500** (`MAX_FLEET_TARGETS`; more is one problem and the names are not compared), and the names are unique ignoring case. |
| Commands | The command list of a run or a change is not empty and has no blank line; rollback commands may be empty but have no blank line; the verification commands are not empty and have no blank line. |
| Durations | No negative duration. No wait, interval, pause, retry interval, timeout or reconcile timeout above 366 days (`MAX_TIMER_DAYS`). Polling and retry intervals are positive and the backoff coefficient is finite and at least 1. A read or commit timeout is not negative and not above `int.MaxValue` milliseconds (`MAX_DEVICE_TIMEOUT_MILLISECONDS`). |
| Wait | `Interval` and `MaxInterval` positive; `Timeout` from zero (one probe) to 366 days. |
| Patterns | Guard, expected and forbidden patterns are valid for the linear-time engine ([section 12.2](#122-replay-safety)); `ExpectPatterns` itself is present but may be empty, and an expected pattern is never `null` (an empty string accepts any output). A guard has a command. |
| Fleet shape | `MaxParallel` or `WaveSize` at least 1, canary count not negative, failure percentage 0 to 100, `ContinueAsNewEvery` at least 1, `PauseBetweenWaves` from zero to 366 days. |
| Retry | `MaxAttempts` at least 1, positive `FirstInterval` and `MaxInterval`, a finite `BackoffCoefficient` of at least 1. |
| Backups | At least one defined `Sources` entry; `PreviousHashes` without two device names that differ only by case; for the scheduled backup, `MaxIterations` `null` or at least 1 and a positive `Interval`. |
| Change | A defined `SaveMode`; `CommitReconcileTimeout` from zero to 366 days; `CommitTimeout` and every `ReadTimeout` within the device bound. |
| Port down | [Section 12.7](#127-port-down-diagnosis-and-remediation-portdown). |

#### Starting a workflow

A client starts a workflow with the constants, so it needs only `NetTiller.Workflow.Abstractions`, and reads the result
from the finished instance (`IWorkflowClient` and `IPayloadSerializer` come from the workflow engine;
[`samples/Web/NetTillerWorker`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/samples/Web/NetTillerWorker/README.md) shows the complete wiring):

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
  [section 10.2](10-telemetry-and-logging.md#102-workflow-step-instruments), the step span in [section 10.4](10-telemetry-and-logging.md#104-tracing) and the log lines in
  [section 10.3](10-telemetry-and-logging.md#103-logging).
- No thread-pool continuations (`Task.Run`, `Task.Factory`, `ThreadPool`, `RunContinuationsAsynchronously`) and no
  blocking waits (`.Wait()`, `.Result`, `.GetAwaiter().GetResult()`).
- `ConfigureAwait(false)` is **forbidden** in this project: every `await` in `Workflows/` ends in
  `.ConfigureAwait(true)`, which keeps the workflow's replay synchronization context.
- Catch specific exceptions only: step failures arrive as `StepFailedException` and child-workflow failures as
  `SubWorkflowFailedException`; both carry a `FailureDetails` with the `[NT:Code]` reason. Per-device children
  (device-run, config-backup, config-push) **catch** step failures and **return** `{Outcome, ErrorCode}`; parents
  additionally map a faulted child to a failed entry, so one bad child never faults the fleet's fan-out.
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

The replay harness ([section 13.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#134-the-workflow-replay-harness-testnettillerworkflowharness)) replays every turn of
every workflow from the start, so a body that decides differently on a replay fails there as well.

### 12.3 The push flow (`Config/Push`)

The decisions are a pure function of step results (`ConfigPushPolicy`, in `Planning/`,
[section 12.9](#129-the-planners-and-the-fleet-loop)), unit-tested exhaustively; the workflow runs the step the policy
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
   ([section 11.2](11-workflow-steps.md#112-step-catalogue)). The push reads what the step reports in three states of the rollback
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
   | `CommitOutcomeUnknown` raised, or a result under `CommitAfter` with `Committed = false` | the read-back of [section 12.4](#124-commit-model-flow-and-reconcile-outcomes) | | |

   `ChangeApplied` stays `false` in every row and is never set for a partial change. "Earlier lines may be on the
   device" is read from the worker's `RetainedLineCount` when it knows what the device still holds (`0` clears the
   flag, a positive count sets it); a count that is unknown falls back to `LinesSent`: anything but exactly one line
   sent counts as "earlier lines may be there", because the lines before the rejected one may be on the device (live, or
   staged in the candidate on a commit-model platform). The more cautious of the three-state report and the line counts
   wins, so a report of `NotNeeded` never clears what the counts say. On the private-candidate platforms (IOS-XR,
   VyOS, Huawei VRPv8, Nokia SR Linux) a rejected line, and a commit the device refuses, report `RetainedLineCount = 0`
   and run no rollback (`RollbackAttempted` stays `false`, the push ends `Failed` with `ConfigRejected` and is **not**
   partial), unless the push has a commit line of its own before the rejection, which keeps the conservative reading
   ([section 11.2](11-workflow-steps.md#112-step-catalogue)). `Port/Down`'s shutdown refused on such a platform therefore ends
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
   [section 12.4](#124-commit-model-flow-and-reconcile-outcomes), which only a deadline after every line was written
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
   ([section 12.8](#128-reading-a-failure)): a rejected verification command (`CommandRejected`) is one. The patterns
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
   ([`RequireSaveSupport`](11-workflow-steps.md#112-step-catalogue)): the push ends as `Failed` with `Unsupported` and nothing is applied. On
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
rejection unless its own `ErrorPattern` matches nothing on purpose, or `NoDefaultErrorPattern` is set.

**When the device goes away during a push** (pinned by `SshdRestartContainerLabTests`, with an `sshd` that is stopped
and started again). A refused or reset connection is `[NT:ConnectFailed]`, a retriable fault, so verification keeps
polling on its durable timers through the outage: with `sshd` back inside the window the push ends `Applied` after the
later verification attempts; with `sshd` still down when the window ends it ends `Failed` with `ConnectFailed`,
`ChangeApplied = true` and `RollbackAttempted = true` (the rollback could not connect): the change is on the device,
the `Error` starts with the advice above, and that combination is the sign that an operator has to look at the device.

### 12.4 Commit-model flow and reconcile outcomes

Platforms with a commit model are supported through `ConfigChangeV2.CommitAfter` (and `CommitTimeout`,
`CommitReconcileTimeout`, default 60 s). The change is applied **and committed** by one step call; a failed
verification is undone by a second `Config/Send` that sends the rollback lines **and commits them** (the change was
already committed). On Junos and PAN-OS an apply that commits and fails is discarded by the driver, or, when the change has
`RollbackCommands`, undone by those commands and a commit of its own ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). That commit activates
whatever else is pending in the shared candidate.
Without `CommitAfter`, a push to XR, Junos, PAN-OS, VyOS, VRPv8 or Nokia SR Linux fails the
pre-flight guard with `[NT:ConfigRejected]`.

A commit the device does not confirm (`CommitOutcomeUnknown`, of either shape: a step failure with that code, or a
returned result with `Committed = false` under `CommitAfter`) is never retried and never rolled back blindly. The
workflow reads the device back with the retrying read-only clients, on the verification's polling schedule (or 5 s,
1.5, 30 s without one), starting one interval after the failure and continuing until `CommitReconcileTimeout`. Each
read compares the configuration hash with `BeforeSha256` first, then, after an apply, runs the verification (a
verification whose output was cut proves nothing about the commit, exactly like one that did not pass: the read-back
stays inconclusive, so a cut output can end the push as `Unknown` but never as `Applied`). It ends as:

| Outcome | When |
|---|---|
| `Applied` (continues to Save, or ends) | A verification passes on the read-back. |
| `NotApplied` (`ErrorCode = CommitOutcomeUnknown`) | The read-back configuration hash equals `BeforeSha256`; trusted only when the window ends, because an earlier read can be a commit that has not finished. A hash equal to the old one wins over a verification that passes. On Junos and PAN-OS the lines of such a push may still be pending in the shared candidate configuration, which the running configuration does not show. |
| `Unknown` (`ErrorCode = CommitOutcomeUnknown`) | No proof either way: no backup hash **and** no verification (nothing to read back against; decided at once, with no read); a configuration that differs from the old one when the change has no verification (decided at once); or, when the window ends, a configuration that differs and fails the verification, or a device that cannot be read. |
| `RolledBack` (the rollback's commit was unconfirmed) | The read-back hash equals `BeforeSha256`, accepted at once (only a backup hash can prove a rollback; without one the push ends as `Unknown`). If the window ends first it is `Unknown`. |

`CommitOutcomeUnknown` from a step call of either shape goes through this read-back. A fleet counts `NotApplied`
and `Unknown` (with `RolledBack` and `Failed`) as failed devices, so an unknown outcome halts a canary and counts
against the budget. `CommitReconciled` in the result says a read-back happened. Without a backup, only a passing
verification is evidence that a change was applied.

### 12.5 Fleet push: canary, waves, budget

`FleetPushInputV2`: `Targets` (in rollout order), `Change`, `CanaryCount` (default 1), `WaveSize` (10),
`PauseBetweenWaves` (30 s, a durable timer before every regular wave except one that starts at the first device, so the
first wave after the canaries waits too), `MaxFailurePercent` (default 0), `Retry`, `ContinueAsNewEvery`. The first
`CanaryCount` devices are pushed **one at a time**; the rollout **halts at the first canary that does not end as
`Applied` or `AlreadyApplied`** (`RolledBack`, `Failed`, `NotApplied` and `Unknown` all count as failed;
`CanaryHalted = true`, the rest `NotAttempted`). The remaining devices follow in waves of `WaveSize` (fanned out
concurrently, one child `Config/Push` per device), and the rollout stops once the failed share **of the whole fleet**
strictly exceeds `MaxFailurePercent` (integer arithmetic, checked after every canary and every wave; with the default 0,
any failure after the canary stops the rollout). The result is a `FleetSummaryV2` plus `CanaryHalted`. Each entry holds
the `ConfigPushOutcome` name, the failed flag, the error code and the two hashes. The abort reason reads
`Canary device '<name>' failed with <code or outcome>.` for a canary and `<n> of <total> devices failed, more than the
allowed <p>%.` for the budget (with three devices and one failure, a `MaxFailurePercent` of 33 aborts and 34 continues;
`SshdRestartContainerLabTests` pins both against a node that goes away). A fleet run or backup with
`ContinueOnDeviceFailure = false` aborts after the first wave that contains a failure, with `<n> of <total> devices
failed and the run does not continue after a failure.` Concurrent rollouts that include the same device are **not
serialized**: the per-device session gate protects a device only within one service provider (or among the processes that share a lease store, [section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities)), and single-flight
instance ids are not used ([section 15.9](15-known-limitations.md#159-the-workflow-layer)).

### 12.6 `ConfigChangeV2` commit and save modes per platform

| Platform (device type) | `CommitAfter` | `SaveMode` |
|---|---|---|
| `cisco_ios`, `cisco_ioswlc`, `cisco_xe`, `cisco_nxos`, `cisco_asa`, `arista_eos`, `huawei`, `huawei_vrp`, `frr` | `false` (no commit model; `true` fails `Unsupported`, before any connection) | `Save` (default) saves after verification |
| `cisco_xr`, `juniper`, `juniper_junos`, `paloalto_panos` | **`true`** (required) | `None` or `SaveIfSupported`: there is no save command, the commit persists (`Save`, the default, is refused as `Unsupported` before the first line, [section 12.3](#123-the-push-flow-configpush)) |
| `vyos`, `vyatta_vyos`, `brocade_vyos`, `huawei_vrpv8`, `nokia_srl` | **`true`** (required) | `Save` works (a fresh session saves the running configuration; VyOS 2026.03 prints nothing on success, Nokia SR Linux sends `save startup`) |
| `fortinet`, `mikrotik_routeros` | not applicable (no configuration mode or commit) | `None` or `SaveIfSupported` |
| `linux`, `generic` | not applicable | `None` or `SaveIfSupported`; set `BackupBeforeChange` and `CaptureAfterChange` to `false` unless a `RunningConfigCommand` is set (`UpdateLinuxDriver`) |

A configuration push to a device type whose driver has no configuration command also needs `BackupBeforeChange = false`,
or the backup step fails `Unsupported` and ends the push.

A `linux` push that has neither an `ErrorPattern` nor a `Verify` cannot tell a failed write from a successful one: the
driver has no default error pattern, so a write the shell refuses (`echo v1 > /path` onto a directory) is reported
`Applied`. Give the change an `ErrorPattern` (the live fleet tests use `Is a directory`) or a verification command. With
`SaveIfSupported` the workflow still calls `Config/Save`, which fails as `[NT:Unsupported]` before the result records
`SaveUnsupported = true`; the outcome stays `Applied`.

### 12.7 Port-down diagnosis and remediation (`Port/Down`)

`PortDownWorkflow` (`NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME`, `V2`; input `PortDownInputV2`, result
`PortDownResultV2`) diagnoses and, optionally, remediates down interfaces on **one** device: resolve the device type
(`PortDownInputV2.Target`'s own, or one `Device/Detect`), read the profile of its platform with one `Port/Profile`
step ([section 11.2](11-workflow-steps.md#112-step-catalogue)), read every interface's status in one batch
(the profile's status command), classify each one with `PortStateClassifier` (in order: cut or empty output, not found,
err-disabled, administratively down, then a positive match of the operationally-up or the operationally-down patterns;
output that matches neither, or both, is `Unknown`), run the diagnostic bundle for an interface that is not up when
`Actions` includes `Diagnose`, and, for an interface still `OperDown` when `Actions` includes `Remediate`, apply
`PortDownPolicy`, wait out `HoldDown` (skipped in a dry run), and bounce it. A bounce is two guarded, verified child
`Config/Push` runs - shutdown, wait `BounceDelay`, no-shutdown - each guarded to skip a line already in effect and
verified against the platform's own state patterns, so a concurrent change or a retried child never sends a line twice.
A shutdown push that finds the interface already shut down (someone else's change since the last read) leaves it as
found and ends the interface as `SkippedAdminDown` for an operator to review, instead of continuing the bounce; a
no-shutdown push that does not confirm gets one guarded retry before it ends as `LeftShutdown`. Interfaces run one at a
time (a device holds one session by default). The workflow follows the replay rules of
[section 12.2](#122-replay-safety) and never faults on a device- or interface-level failure - only invalid input (an
`ArgumentException`) fails it before any step runs; everything the device does is a value in the result. Most of this
section is about what it refuses to do.

**Input defaults and limits.** Every time value is non-negative and at most 366 days
(`NetTillerWorkflowConstants.MAX_TIMER_DAYS`):

| Member | Default | Meaning |
|---|---|---|
| `Target` | | The device (`DeviceTargetV2`). Its `DeviceType` may be empty: the type is then detected once (see "Device type detection" below). |
| `Interfaces` | | 1 to 48 names (`NetTillerWorkflowConstants.MAX_PORT_INTERFACES`), unique ignoring case, each matching the injection-safe grammar `^[A-Za-z0-9][A-Za-z0-9/.:_-]{0,63}\z` (`\z` is the very end of the text, so a trailing line feed is refused too), so no name can carry a second command. An abbreviation the device accepts (`Gi0/1`) is allowed; commands are sent with the name as supplied. |
| `Actions` | `DiagnoseAndRemediate` | `Diagnose` (read-only evidence, changes nothing), `Remediate`, or both. |
| `DryRun` | `false` | Report the commands remediation would send (`Planned`) and send nothing. No hold-down is waited. |
| `HoldDown` | 30 s | One wait, before the first bounce, for the interface to recover by itself. Zero skips it. |
| `BounceDelay` | 5 s | Wait between the shutdown and the no shutdown of one bounce. |
| `MaxBounceAttempts` | 1 | Bounces per interface in one run, 1 to 3. |
| `RecoveryTimeout`, `RecoveryInterval` | 60 s, 5 s | How long, and how often (constant interval), the interface is read while it is expected to come up. Both positive. |
| `StabilizationPeriod` | 30 s | How long an interface that came up must stay up before the bounce counts as a fix. Zero skips the check. |
| `AllowPatterns`, `DenyPatterns` | `null` | Regular expressions an interface name must match (allow) or must not match (deny) for remediation. Diagnosis ignores them. |
| `UseBuiltInDenyList` | `true` | Applies the built-in deny list and the platform's own management-interface patterns (see "Guardrails" below). |
| `AllowSharedCandidateCommit` | `false` | The opt-in for a platform whose candidate configuration is shared between sessions (Junos). |
| `Retry` | the default policy | Retry policy of the read-only steps (the detection, the profile read, the status batch, the diagnostics, the re-reads, and the read-only steps of the child pushes). |

`GetInstanceId()` returns a deterministic `nt-port:{target name}:{16 hex characters}` that is the same for the same
target name, service key of the target, `Actions`, `DryRun` and interface set, whatever the order or letter case of the
interface names. The id has to satisfy the workflow instance id rule, so each character of the target name that the rule
does not allow (anything other than a letter, a combining mark, a digit, `-`, `_`, `:` or `@`) is replaced by `_`, one
`_` for each character even when it is an emoji, and the name part is cut at 200 UTF-16 code units, never inside a
character. An empty name gives an empty name part. Two names that map alike still get different ids, because the hash is
computed from the original name: `r1/a` and `r1_a` do not collide. Abbreviations are not expanded, so `Gi0/1` and
`GigabitEthernet0/1` yield different ids. It throws
`InvalidOperationException` when `Interfaces` is `null`. A caller can use it as the instance id to avoid starting a
second run while one is already in flight; the workflow does not do that by itself.

**The result.** `PortDownResultV2` carries `DeviceName`, `Outcome` (`DeviceOutcome`), `DeviceType` and
`DeviceTypeDetected`, `Unsupported`, `ErrorCode`/`Error` for a device-level failure, and `Interfaces`: one
`PortDownInterfaceResultV2` per input name, in input order, with `Interface`, `DeviceInterface` (the name the device
reports), `InitialState` and `FinalState` (`PortState`: `Unknown`, `Up`, `OperDown`, `AdminDown`, `ErrDisabled`,
`NotFound`), `Outcome` (`PortDownOutcome`), `BounceAttempts`, `RequiresOperator`, `PlannedCommands`, `Diagnostics` (the
results of the read-only commands, `null` when diagnosis did not run, empty when the diagnostic batch itself failed) and
`ErrorCode`/`Error` (bounded, never device output). The device is `DeviceOutcome.Failed` only when it could not be
inspected: the detection of its type could not connect or failed, the profile read failed (or returned data the workflow
cannot compile, which is `Unsupported`), the device could not be reached, or the first status batch failed. Otherwise it is `Succeeded`, whatever each interface's own outcome turned out to be, and `Succeeded` with
`Unsupported = true` and no interface entries when the platform of the resolved type has no profile (the terminal-server
family, `generic`, `cisco_ioswlc` and any type no driver of the worker's registry describes; no session is opened for a
type that was named, and a detection that matches no type ends the same way, without a profile read).

**What it does, in order.**

1. **Resolve the device type**: the target's own, or one `Device/Detect` when the target names none. No match means an
   unsupported device; a detection that cannot connect fails the device with the connect code.
2. **Read the profile of the platform**: one `Port/Profile` step with the resolved type, once per run and before anything
   is read from the device. No profile means an unsupported device; a step that fails (the override policy refuses the
   request, a driver factory throws) fails the device with its code, and data the workflow cannot compile (a pattern the
   linear-time engine rejects) fails it with `Unsupported`. The workflow compiles the profile from the recorded result on
   every run, so a replay is served the same profile and never asks again.
3. **Read every status in one `Command/SendBatch`** (one session, `StopOnError = false`, read-only retry). A batch that
   fails fails the device; one status command that fails leaves that interface `Unknown`. Each output is classified by
   the profile's patterns (see "Platform coverage" below).
4. **For each interface**, in this order (the first rule that applies decides):
   1. `Up` ends as `AlreadyUp`, `NotFound` as `NotFound`; nothing else is read or sent.
   2. With `Diagnose`, the profile's diagnostic bundle runs for the interface (one batch of read-only commands, scoped
      to the interface and continuing past a command the device does not know; the name the device reported is used
      when there is one).
   3. Without `Remediate`, the interface ends as `Diagnosed`.
   4. `AdminDown` ends as `SkippedAdminDown` (an operator's shutdown is never undone), `ErrDisabled` as `ErrDisabled`
      (reported, never cleared: the cause, a BPDU guard for example, would recur), `Unknown` as `Unverifiable`. Only
      `OperDown` goes on.
   5. The policy (see "Guardrails" below) can end it as `SkippedByPolicy` or `SkippedRequiresOptIn`. In a dry run the
      planned commands are attached to `SkippedRequiresOptIn` only.
   6. Unless it is a dry run, the `HoldDown` timer runs and the interface is read again: `Up` ends as
      `RecoveredWithoutAction`; `AdminDown`, `ErrDisabled` and `Unknown` end as in item 4, `NotFound` as `NotFound`;
      `OperDown` goes on.
   7. A dry run ends as `Planned`, with the shutdown and no-shutdown lines in `PlannedCommands`.
   8. Otherwise the interface is bounced (see "The bounce" below).

**Outcomes** (`PortDownOutcome`, on `PortDownInterfaceResultV2.Outcome`):

| `PortDownOutcome` | Meaning | `RequiresOperator` |
|---|---|---|
| `Unverifiable` | The state could not be classified: empty, cut or unrecognized output, a status command that failed, or a diagnostics-only platform when remediation was requested. Also the ending when the read after a bounce cannot be classified: the last recovery read of the attempts, or the stabilization read (a port that was never seen to be down again is not reported as still down, and one that cannot be read is neither flapping nor restored). | no |
| `AlreadyUp` | Up at the first read. | no |
| `Diagnosed` | `Diagnose` only: the interface was not up, evidence was collected, nothing was changed. | no |
| `SkippedAdminDown` | Administratively down at a read, or found already shut down by the guard of the bounce's shutdown (someone else's change since the last read: left as found, with `Error` saying so). | only for the guard case |
| `SkippedByPolicy` | The built-in deny list (or a profile's management-interface pattern), `DenyPatterns`, `AllowPatterns`, the Linux allow requirement, or a platform whose remediation is not trusted blocked remediation. | no |
| `SkippedRequiresOptIn` | A shared-candidate platform (Junos) and `AllowSharedCandidateCommit` is not set. | no |
| `ErrDisabled` | The platform disabled the interface itself. | yes |
| `NotFound` | The device reported that the interface does not exist (an abbreviation the device cannot resolve, `% Ambiguous command` or `% Incomplete command`, included), or, on a platform whose profile sets `EmptyReplyIsNotFound` (RouterOS), the status read printed nothing. | no |
| `Planned` | `DryRun`: the commands are reported, nothing was changed. | no |
| `RecoveredWithoutAction` | Up again during the hold-down, before any bounce. | no |
| `Restored` | A bounce brought it up and it stayed up through the stabilization check. | no |
| `StillDown` | Every bounce attempt ran and the last read shows the interface still not up. | no |
| `Flapping` | A bounce brought it up, and the stabilization read shows it not up again. | no |
| `RemediationFailed` | The shutdown push failed (rejected, or its outcome unconfirmed). | when the push may have left the device changed (`PortDownPolicy.RequiresOperatorAfter`: an unknown outcome, a partial apply, or a change that stayed on the device) |
| `LeftShutdown` | The interface was shut down and the no shutdown never succeeded, even after a guarded retry. | yes |
| `Duplicate` | Another name for an interface earlier in the list (`Gi0/1` and `GigabitEthernet0/1`); not processed twice. | no |

**The bounce.** A bounce is two child `Config/Push` runs ([section 12.3](#123-the-push-flow-configpush)), each with
`BackupBeforeChange = false`, `CaptureAfterChange = false`, `SaveMode = None`, `CommitAfter` set when the profile has a
commit model, and the verification window taken from `RecoveryTimeout` and `RecoveryInterval`. The first sends the
shutdown lines; its guard skips the push when the admin-down patterns already match, its verification requires them,
and its rollback lines are the no-shutdown lines. After `BounceDelay` (a durable timer) the second sends the
no-shutdown lines; its guard skips it when the interface is already up, and its verification forbids the admin-down
patterns. The workflow then reads the interface every `RecoveryInterval` until it is `Up` or `RecoveryTimeout` has
passed, waits `StabilizationPeriod` and reads once more. What goes wrong ends as follows:

- the shutdown guard matches (the interface is already shut down): `SkippedAdminDown`, left as found, `RequiresOperator`;
- the shutdown push is not `Applied`: `RemediationFailed` (and `RequiresOperator` when `RequiresOperatorAfter` holds
  for its result);
- the no-shutdown push ends `Unknown` (a child that faults counts as `Unknown`): the interface is read once, nothing
  more is sent, and the result is `LeftShutdown`;
- the no-shutdown push fails otherwise: the interface is read; `Up` or `OperDown` goes on to the recovery poll,
  `AdminDown` gets **one** guarded retry of the no shutdown, anything else (or a second failure) is `LeftShutdown`;
- the interface is not up when the recovery window ends: the next attempt (a new shutdown), until `MaxBounceAttempts`,
  then `StillDown` (`Unverifiable` when that last read could not be classified); it is up but read as down again after
  the stabilization period: `Flapping` (`Unverifiable` when that read could not be classified).

The pushes are not saved (`SaveMode = None`), so on a platform without a commit model a `LeftShutdown` is a shutdown in
the **running** configuration only, and the startup configuration still has the interface up (RouterOS keeps no separate
startup configuration, so there is nothing to compare with). A child's instance id is
the parent's instance id, `_` and a new `context.NewGuid()` (the new GUID alone when the parent's id is longer than 220
characters).

**Guardrails.** Only remediation is gated; diagnosis always runs. The checks run in this order, and the first that
applies decides (`PortDownPolicy`):

1. the platform's remediation is trusted at all (`SupportsRemediation` of the profile; PAN-OS and Fortinet are
   not, and never get this far, see "Platform coverage");
2. the built-in deny list, and the platform's own management-interface patterns, unless `UseBuiltInDenyList` is `false`;
3. `DenyPatterns`;
4. `AllowPatterns`: when supplied, the interface has to match one of them;
5. Linux needs an explicit allow: a `linux` target with no `AllowPatterns` ends `SkippedByPolicy` for every interface
   (Linux has no reliable way to tell a data interface from the one the workflow itself depends on, and bouncing it
   needs root);
6. the shared-candidate opt-in (`SkippedRequiresOptIn` for Junos without `AllowSharedCandidateCommit`: committing the
   candidate could commit someone else's pending, unrelated change as well). PAN-OS shares its candidate too, but never
   reaches this check: its profile has no state patterns, so every interface classifies as `Unknown` and ends as
   `Diagnosed` or `Unverifiable` first.

Steps 1 to 5 end as `SkippedByPolicy`. The patterns are evaluated case-insensitively with the linear-time engine
(`RegexOptions.NonBacktracking`), against the name as supplied **and** the name the device reports (where the profile
can read it), so an abbreviation cannot slip past a pattern written for the full name; an invalid pattern fails the
input validation. The built-in deny list names what a fleet cannot afford to have bounced by mistake: management
interfaces (names that start with `mgmt`, `management` or `meth`, `Ma` and `Mg` followed by a digit, `fxp`, `em`, `me`
and `vme` with a number), loopbacks, VLAN, SVI and IRB interfaces (`Vlan`, `Vlanif`, `Vl`, `BDI` with a number, `irb`,
`vlan`), tunnels (`Tunnel`, `Tu`, `st`, `nve`, and the Junos `gr-`, `ip-` and `lt-` interfaces), port-channel and
aggregate names (`Port-channel`, `Po`, `ae`, `Bundle-Ether`, `BE`, `Eth-Trunk`) and `Null` (`Nu`); a trailing
sub-interface unit such as `.100` is blocked along with its parent for the names that can carry one. A profile can add
**management-interface patterns of its own** (`ManagementInterfacePatterns` of the profile, also switched off by
`UseBuiltInDenyList = false`) for a name that is the SSH path on one platform and an ordinary data port on another: FRR
protects `eth0` (and its sub-interfaces) and Nokia SR Linux `mgmt0` and `system0`. A policy decision is only taken for
an interface that is `OperDown`: an interface that is up (`mgmt0` on a healthy device) is `AlreadyUp` and never reaches
the policy. In a dry run, an interface blocked by the policy reports its planned commands only when the
shared-candidate opt-in is what blocked it.

**Device type detection.** When `Target.DeviceType` is empty, the workflow detects it once
([section 4.5](04b-parsing.md#45-device-type-detection); the detection request names no type) and, from then on, **every** request
names the detected type: the profile read, the status batch, the diagnostics, each re-read and the target of both child pushes. The
profile and the driver therefore always agree; a credential domain that configures no device type works, and one that
configures a different type is not run with a driver the profile did not choose. A type the caller supplied is sent
exactly as supplied. Both depend on the worker honouring a per-request device type: with
`AllowRequestConnectionOverride = false` ([section 11.6](11-workflow-steps.md#116-request-override-policy)), a detected type that differs
from the configured one is refused at the profile read and the device ends `Failed`. Detection can reach every
platform of a registered driver that has a detection signature, `frr` and `nokia_srl` included when their driver
packages are registered (the signatures come with the drivers); a device that matches no signature ends
`Unsupported`, so name its type. A name with a protocol suffix is no device type: it has
no driver and no profile, so the device ends as an unsupported device.

**Short interface names.** An interface may be given in its abbreviated form (`Gi0/1`). Status and configuration commands
keep the name as supplied, since the platforms accept abbreviations. The full name the device reports in the status
output (`GigabitEthernet0/1`, read by `PortStateClassifier.ReadDeviceName` and only used when it passes the same
injection-safe grammar) is recorded in `PortDownInterfaceResultV2.DeviceInterface` and used for three things: two inputs
the device reports under one name are one port, so the second ends as `Duplicate` without contacting the device; the
allow and deny lists, and the built-in deny list, are checked against both names, so a pattern written for the full name
also blocks its abbreviation; and the diagnostic commands run with it, so a log search finds lines written with the full
name. Platforms whose status output does not lead with the interface name (VyOS, Linux, PAN-OS, Fortinet, RouterOS)
report no device name. An abbreviation the device cannot resolve (`% Ambiguous command`, `% Incomplete command`) ends as `NotFound`.

**Platform coverage.** The profile of a platform is an extension of its descriptor (a `PortStateProfile` under the key
`port-state`, [the profiles package](02-projects-and-packages.md#the-profiles-package)). The profiles package holds no table: each vendor driver
package puts the profile of its platform on the platform description, so a profile exists exactly while its driver is
registered. The workflow reads it through the `Port/Profile` step
([section 11.2](11-workflow-steps.md#112-step-catalogue)) from the driver registry of the **worker** that runs the steps, so a platform that a
host or a package registered takes part exactly like one of a vendor package, and the workflow holds no table of
platforms. `registry.GetPortStateProfile(deviceType)` finds the profile of a device type: the device type is a
registered key (a name with a protocol suffix names no platform and has none), an alias shares the profile of its
platform, and a device type that the profile excludes (`PortStateProfile.ExceptDeviceTypes`: `cisco_ioswlc`) has none. A
registry with the generic driver and every vendor driver has 24 device-type keys, and 20 of them have a profile: they
name 15 platforms (a key that is an alias shares the profile of its platform), and VRPv8 takes the profile of VRP, so 14
distinct profiles are in use. `AddNetTiller()` alone registers only the generic driver, which has none. Any other device
type - the terminal-server family, `generic`, `cisco_ioswlc`, and a type no driver of the worker describes - has no
profile and ends the device `Unsupported` without inspecting an interface. A profile holds the status command, the
read-only diagnostic commands (all scoped to the interface), the shutdown and no-shutdown lines, whether a change needs
a commit, and the patterns that read the status output; the command lines are templates with the placeholder
`{interface}`. The workflow builds the profile that the step returned on every run: it checks every pattern and compiles
the name pattern with the linear-time engine (`RegexOptions.NonBacktracking`, no match timeout, like every pattern of
the planners), which a measurement of the profiles of the vendor packages (5 to 9 patterns each, on a machine under
load) put at about 8 to 16 milliseconds for a profile (one construction of such an expression costs one to two
milliseconds, as for any `PortStateProfile` pattern), paid again on every replay turn of the body, so it scales with the
number of turns of a run and not with the number of runs. Nothing is cached between runs, so the workflow holds no
state. The profiles of the vendor platforms are pinned by `PortPlatformCatalogTests` (reader of the profiles package,
step mapper, recorded data, compiled profile; in `test/nettiller/Workflow/Planning`) and by the tests of the profiles
package (`PortStateGoldenTests`, `VendorPortStateProfileTests`).

| Device types | Status command | Shutdown, no shutdown | `CommitAfter` | Diagnostics | Reads its name |
|---|---|---|---|---|---|
| `cisco_ios`, `cisco_xe` | `show interfaces <n>` | `interface <n>` then `shutdown`, `no shutdown` | no | 9 | yes |
| `cisco_nxos` | `show interface <n>` | as IOS | no | 8 | yes |
| `cisco_xr` | `show interfaces <n>` | as IOS | yes | 5 | yes |
| `cisco_asa` | `show interface <n>` | as IOS | no | 3 | yes |
| `arista_eos` | `show interfaces <n>` | as IOS | no | 8 | yes |
| `juniper`, `juniper_junos` | `show interfaces <n>` | `set interfaces <n> disable`, `delete interfaces <n> disable` | yes, **shared candidate** (remediation needs `AllowSharedCandidateCommit`) | 7 | yes |
| `huawei`, `huawei_vrp` (experimental) | `display interface <n>` | `interface <n>` then `shutdown`, `undo shutdown` | no | 6 | yes |
| `huawei_vrpv8` (experimental) | as `huawei` | as `huawei` | yes | 6 | yes |
| `vyos`, `vyatta_vyos`, `brocade_vyos` | `show interfaces ethernet <n>` | `set interfaces ethernet <n> disable`, `delete interfaces ethernet <n> disable` | yes (private candidate) | 4 | no |
| `linux` | `ip link show <n>` | `ip link set dev <n> down`, `ip link set dev <n> up` | not applicable (remediation needs a matching `AllowPatterns` entry) | 4 | no |
| `frr` | `show interface <n>` | `interface <n>` then `shutdown`, `no shutdown` | no | 1 | yes |
| `nokia_srl` | `show interface <n>` | `set / interface <n> admin-state disable`, `set / interface <n> admin-state enable` | yes (`commit stay`, private candidate) | 4 | yes |
| `mikrotik_routeros` | `/interface print terse without-paging where name=<n>` | `/interface disable <n>`, `/interface enable <n>` | no (a command takes effect when entered) | 2 | no |
| `paloalto_panos` | `show interface <n>` | none: diagnostics only | not applicable (no remediation) | 3 | no |
| `fortinet` | `get system interface physical <n>` | none: diagnostics only | not applicable (no remediation) | 2 | no |

"Reads its name" means the profile has a pattern that reads the full interface name from the status output; only those
profiles can report `DeviceInterface`, match the allow and deny lists against the device's own spelling, and detect a
`Duplicate`. `Duplicate` is therefore unreachable on Linux, VyOS, PAN-OS, Fortinet and RouterOS. The diagnostic count is the number
of read-only commands in the bundle (FRR has one: only the status command is interface-scoped there; RouterOS has two, the terse listing of the status read and the listing in table form). PAN-OS and
Fortinet are diagnostics only (`SupportsRemediation` is `false`) because their exact link-state commands were not
verified against a real device.

**A platform that `Port/Down` should handle.** Give it a `PortStateProfile`: either put it on the descriptor of the
driver (`descriptor.WithExtension(profile)`), or attach it from a package, in `ConfigureDrivers`, with
`drivers.AddPortStateProfile(platform, profile)` for a platform that has none. Call both profile verbs after the verb
that adds the driver. `AddPortStateProfile` is then a start-up problem for a platform whose description already holds a
profile (the platforms of the table above), where `drivers.UpdatePortStateProfile(platform, profile)` replaces it. An
add that runs before its driver is added records no such problem, and its profile replaces the one of the description.
`AddPortStateProfile` for a platform that no registered driver answers to is a start-up problem too, as is
`UpdatePortStateProfile` of a platform that holds no profile at the time of the call.
Register the driver with the worker that runs the steps (`ConfigureDrivers`,
[section 14.3](14-adding-a-platform.md#143-adding-a-platform-from-a-host-application)); the Workflow and the DTFx projects do not change. The
registry read by the step is the worker's own, so the worker has to know the platform:
a device type that it does not know ends the device `Unsupported`, and a host that registers the driver on a
different worker than the one that runs the steps gets the same answer. The recorded `Port/Profile` result is in the
history of every run, so a replay is served the profile that the run started with, even when a later release of the
driver changes it.

How the status output is classified (`PortStateClassifier`; every pattern is case-sensitive, multiline, and runs on the
linear-time engine). The checks run in a fixed order and the first that matches decides: output that was cut at the
worker's limit, or that is empty or only white space, is `Unknown` (never classified from what is left; the one
exception is a profile with `EmptyReplyIsNotFound`, whose empty or white-space reply is `NotFound`, because a pattern
never runs on empty output: RouterOS prints nothing for an interface it does not have, and cut output stays `Unknown`
whatever the flag says); then the profile's not-found patterns, then its err-disabled patterns, then its admin-down patterns; after those the link is
read from the operationally-up and operationally-down patterns, and **a state is only ever reported from a positive
match**: output that matches an up pattern only is `Up`, one that matches a down pattern only is `OperDown`, and one
that matches both or neither is `Unknown`. A profile with no state patterns (PAN-OS, which has a not-found pattern only, and
Fortinet, which has none) therefore classifies every other non-empty output as `Unknown` and stays diagnostics-only:
`Diagnosed` when only `Diagnose` was requested, `Unverifiable` when remediation was requested too.

| Profile | Administratively down | Operationally up | Operationally down | Err-disabled | Not found |
|---|---|---|---|---|---|
| IOS, IOS-XE | `is administratively down` | `line protocol is up` | `line protocol is down` | `err-disabled` | `Invalid interface`, `% Invalid input detected`, `% Ambiguous command`, `% Incomplete command` |
| NX-OS | `Administratively down` (either case of the A) | the header line `<n> is up` | the header line `<n> is down` | `err-disabled` | `Invalid interface`, `Invalid range`, ambiguous or incomplete command |
| IOS-XR | `administratively down` | `line protocol is up` | `line protocol is down` | none | as IOS |
| ASA | `is administratively down` | `line protocol is up` | `line protocol is down` | none | as IOS |
| Arista EOS | `is administratively down` | `line protocol is up` | `line protocol is down` or `line protocol is notpresent` | `err-disabled` (the spelling `errdisabled` is unconfirmed) | as IOS |
| PAN-OS | none | none | none | none | `Server error : Interface '<n>' not found` |
| Junos | `Physical interface: <n>, Disabled` or `Administratively down` | `Physical link is Up` | `Physical link is Down` | none | `error: device ... not found`, `is not a valid interface name` |
| Huawei VRP, VRPv8 | `current state : Administratively DOWN` | `Line protocol current state : UP` | `Line protocol current state : DOWN` | `current state : ERROR DOWN` | `Wrong parameter found`, `Unrecognized command found` |
| VyOS, Linux | the flag list of `ip link` (`<...>`) has no `UP` flag | the `LOWER_UP` flag | the `UP` flag without `LOWER_UP` | none | `does not exist`, `Cannot find device`; Linux also `can't find device` (BusyBox) |
| FRR | the header `Interface <n> is down` (FRR never prints "administratively") | `line protocol is up` | `line protocol is down` | none | `% Can't find interface`, `% Unknown command`, `% Command incomplete`, ambiguous or incomplete command |
| Nokia SR Linux | `<n> is down, reason port-admin-disabled` | the header `<n> is up` | the header `<n> is down` (any other reason) | none | output that is only the two rule lines (a port the device does not have), `Parsing error:` |
| MikroTik RouterOS | the flags between the item number and `name=` hold `X` (`4 X name=vlan-lab ...`) | the flags hold `R` (`4 R name=vlan-lab ...`) | the line has no flags, or flags other than `R` and `X` (`2 name=eoip-lab ...`) | none | none: an empty reply is `NotFound` (`EmptyReplyIsNotFound`) |

An enabled port whose peer is gone (no carrier) matches none of the admin-down patterns and one operationally-down
pattern, which is what makes it `OperDown`. In the captured status texts: on Linux and VyOS the `UP` flag is present
without `LOWER_UP` (`NO-CARRIER`), on FRR the header reads `Interface eth1 is up, line protocol is down`, and on SR
Linux `ethernet-1/1 is down, reason lower-layer-down`. On RouterOS an enabled interface that does not run (an EoIP
tunnel whose peer does not answer) has no flag at all, so it is `OperDown`; the patterns read the flags between the item
number and `name=` only, so a value that holds an `R` or an `X` (a comment) cannot change the state.

**What to watch for.**

- **A reply the profile does not recognize reads as `Unknown`, not as down.** The status reads run with no error
  pattern, so the text of a rejected command that no not-found pattern lists (another release's wording, a login that
  landed in a restricted shell) reaches the classifier as ordinary output. It is `OperDown` only when it also holds an
  operationally-down pattern, and `Unknown` otherwise (`Diagnosed` or `Unverifiable`, nothing is sent). A wording that
  a profile does read as down is bounced, subject to the policy: run a `DryRun` first and keep `AllowPatterns` as
  narrow as the job allows.
- **VyOS prints nothing for an interface that does not exist** (2026.03), so a missing `eth9` is `Unknown`
  (`Unverifiable`), not `NotFound`; the `does not exist` and `Cannot find device` patterns never fire there.
- **RouterOS reads a missing interface from silence.** The status command filters the listing by name
  (`where name=<n>`) and the device prints one line for an interface it has and neither a line nor an error for one it
  does not, so the profile lists no not-found pattern and sets `EmptyReplyIsNotFound`: a status read that printed
  nothing is `NotFound`. Any empty reply is read that way, whatever caused it; output that was cut at the limit stays
  `Unknown`. RouterOS accepts the exact name only, so an
  abbreviation is not resolved (it reads as `NotFound`), and a rejected command prints a plain line of text that
  matches no state pattern, which reads as `Unknown`. The `lo` loopback is on the built-in deny list; the profile names
  no management interface, because RouterOS carries the session on whichever interface the operator reaches it by.
  RouterOS has no err-disabled state.
- **SR Linux recognizes a missing port only by its rule lines** (two runs of `=` with nothing between them, which is
  also what a sub-interface name prints) and by `Parsing error:`. BusyBox `ip` says `ip: can't find device 'eth99'`
  instead of `does not exist`; the Linux profile matches both.
- **Linux**: remediation needs an `AllowPatterns` entry; and a credential domain with a `PrivilegedModeSecret` elevates every Linux
  session with `sudo -s` ([section 7.3](07-driver-catalogue.md#73-linux-sudo-and-runningconfigcommand)), reads included, so the status read
  runs as root.
- **The management interface of a platform without a profile pattern is not protected.** `eth0` on Linux and VyOS is a
  data port on many hosts and the management port of a containerlab node; the built-in lists deliberately leave it
  alone (Linux still needs an allow entry, VyOS does not). Put it in `DenyPatterns` for VyOS. For FRR and SR Linux the
  protection is in the profile; it matters only when the management interface is `OperDown` (an interface that is up
  never reaches the policy), which the FRR live tests exercise with a down sub-interface named `eth0.7`; it is not
  exercised on SR Linux.
- **The `errdisabled` spelling of Arista EOS (and NX-OS) is unconfirmed.** The profiles match `err-disabled`; a device
  that prints `errdisabled` instead is read as `OperDown` (both profiles read a header that says the link is down) and
  would be bounced (subject to the policy) instead of reported.

**Real devices and simulators.** The status wording of four platforms comes from real software run in containerlab:
Linux (OpenSSH server nodes), FRR 10.7.1, Nokia SR Linux 26.7.2 and VyOS 2026.03 (the captures `FrrVtyshCaptures`,
`SrLinuxCaptures` and `VyosInterfaceCaptures` in `test/nettiller/Workflow/Planning`,
[section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)). For all four the live classes of
`NetTiller.Integration.Workflow.Tests` (`PortDownWorkflowContainerLabTests` for Linux, `FrrContainerLabTests`,
`NokiaSrlContainerLabTests` and `VyosContainerLabTests`, in `ContainerLab/`,
[section 13.7](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/integration-tiers.md#137-the-workflow-integration-project-testnettillerintegrationworkflow)) classify a peer-down port, run
the real diagnostics, and bounce it to `Restored` (the peer comes back during the recovery) and to `StillDown` (it does
not); on Linux, FRR and SR Linux they also cover the admin-down, dry-run and deny-pattern paths, on Linux `Flapping`,
`RecoveredWithoutAction`, detection and a login without sudo rights (`RemediationFailed`), and on VyOS the detected
driver and the missing interface. The status wording of RouterOS 7.23.8 is captured too (`MikroTikInterfaceCaptures`
in `test/nettiller/Workflow/Planning` and `MikroTikCaptures` in the TestKit, taken from a Cloud Hosted Router), and the simulated matrix has a RouterOS class
(`PortDownSimulatedMikroTikTests`). `MikroTikContainerLabTests` (the workflow and the Durable Task project,
[`containerlab/labs.md` section 10.9](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)) runs the Port/Down flow against a
real RouterOS node that has no data link, so the states are those the node can create itself: a running bridge and `lo` (`AlreadyUp`), an unknown name (`NotFound`),
a disabled bridge (`SkippedAdminDown`), an EoIP tunnel that never runs (`Diagnosed`, `Planned`, `StillDown`, and `SkippedByPolicy` when it is named
`tunnel7`) and a VLAN on a disabled bridge, which runs once the bridge is enabled during the bounce (`Restored`). A link-down caused by a peer, carrier and
flapping cannot be made on that node. The standalone RouterOS class (`MikroTikLiveTests`) sends the commands of the profile to a
router, on a bridge and a VLAN that it creates, and reads the flags `R` and `X` itself; it does not run the classifier
or the workflow. Every other profile (Cisco, Arista, Junos, Huawei) is written from the platform's
documented wording and is not a capture, and PAN-OS and Fortinet are diagnostics-only because their commands were never
verified against a device. The simulated `Port/Down` matrix (same section) runs the real workflow, steps and drivers
against devices whose text is ours: it proves the flow, the drivers, the policy and the commit handling per vendor, not
that a pattern matches what a real device prints.

### 12.8 Reading a failure

A step reports a failure in one of two shapes, and the workflows read each one the same way everywhere
([section 11.4](11-workflow-steps.md#114-failure-taxonomy) lists the codes):

- **Raised**: a `StepFailedException` (or, one level up, a `SubWorkflowFailedException`) whose reason starts with
  `[NT:<Code>]`. `NetTillerFailure.TryGetCode` reads the code; `GetRollbackOutcome`, `IsRollbackAttempted` and
  `IsPartiallyApplied` read the tokens `[NT:Rollback=RolledBack]`, `[NT:Rollback=Unknown]`, `[NT:Rollback=Failed]`
  and `[NT:Partial=Yes]` that follow the code (`Failed` reads as `Unknown` plus an attempted rollback; no token reads as
  `NotNeeded`). Whether a repeat can help is `!NetTillerFailure.IsNonRetriable(exception)`: the fifteen non-retriable
  codes are `AuthFailed`, `HostKeyRejected`, `Unsupported`, `ConfigRejected`, `CommandRejected`, `TemplateNotFound`,
  `CommitOutcomeUnknown`, `OutputLimitExceeded`, `PatternTimeout`, `ReadIncomplete`, `TimeoutAfterChange`,
  `ConnectionLostAfterChange`, `PromptLostAfterChange`, `ParseFailedAfterChange` and `UnknownAfterChange`; a failure that carries any other
  code, or none, is
  retriable.
- **Returned**: a result with `ErrorCode`, `Error` and, on a failed command, probe, detection or configuration result,
  `FailureKind` (`DeviceFailureKind`, null when the step raised instead of returned) and `IsRetriable`. A workflow asks
  `NetTillerWorkflowSupport.IsRetriable(isRetriable, kind, code)`: the step's own `IsRetriable` when it reports one,
  except that a kind of `Unknown` (a failure of the library that no category covers, which the library does not call
  retriable) is decided by the code like a result with no flag.

| Decision | Reads |
|---|---|
| The wait loop probes again | the probe's `IsRetriable` and `FailureKind`; a raised failure by its code |
| A verification check is repeated (or ends the push) | the failed command's `IsRetriable` and `FailureKind`, or the code of the raised failure; a cut output is the non-retriable `Unsupported` |
| The retrying clients repeat a step | the raised failure's code only (`ShouldRetry`) |
| How an apply ended | the three-state rollback and the partial flag of the result or the tokens (the table of [section 12.3](#123-the-push-flow-configpush)) |

Nothing in these decisions reads a message text. A bound on a long message cannot cut a token off, because the tokens
follow the code at the front of the reason.

### 12.9 The planners and the fleet loop

The branching of the push, the fleet loop and the port-down workflow lives in pure types under `Planning/` that take
values and return decisions, with no clock, no step client and no engine. A workflow body only runs the step a decision
names, classifies what happened and asks again, so each rule can be unit-tested without a device or a replay.

| Type (`src/nettiller/Workflow/Planning`) | Decides | Tests (`test/nettiller/Workflow/Planning`) |
|---|---|---|
| `ConfigPushPolicy` with `ConfigPushPlan`, `ConfigPushPhase`, `ConfigPushStepKind`, `ConfigPushStepResult`, `ConfigPushDecision` | The next step of a push and how it ends, from the results of the steps that ran ([section 12.3](#123-the-push-flow-configpush), [12.4](#124-commit-model-flow-and-reconcile-outcomes)) | `ConfigPushPolicyTests`, `ConfigPushPolicyCommitTests` |
| `FleetWavePlanner`, `FleetWave` | The next wave: the canaries one at a time, then regular waves; whether a wave is preceded by the pause | `FleetWavePlannerTests` |
| `FailureBudget` | Whether the failed share of the whole fleet exceeds the budget; the abort sentence | `FailureBudgetTests` |
| `FleetSummary` | Start or resume the summary, append a wave, abort (bounded reason, `NotAttempted`), complete | `FleetSummaryTests` |
| `BackoffSchedule` | The delay after attempt N (initial delay times the coefficient, rounded to milliseconds, capped at the maximum) and the delay cut to a deadline | `BackoffScheduleTests` |
| `PatternEvaluator` with `PatternVerdict`, `GuardVerdict` | The verdict of a verification or a guard over the output, the fail-closed rule for a cut output, and the validity of a pattern | `PatternEvaluatorTests`, `PatternEvaluatorCutOutputTests` |
| `WorkflowInputValidation`, `FleetInputValidation`, `PortDownInputValidation`, `ValidationProblems` | The input checks ([section 12.1](#input-checks)) | `WorkflowInputValidationTests`, `FleetInputValidationTests`, `FleetInputValidationCommitTests`, `PortDownInputValidationTests` |
| `PortDownPolicy` | The guardrails, the rendered shutdown and no-shutdown lines, the operator signal after a push | `PortDownPolicyTests` |
| `PortPlatformProfile` | The compiled form of the `PortProfileV2` data that the `Port/Profile` step returns ([section 12.7](#127-port-down-diagnosis-and-remediation-portdown)): the command templates as functions of the interface name, the name expression, the refusal of data that cannot be compiled | `PortPlatformProfileTests`, `PortPlatformCatalogTests` (the profiles of the 15 vendor platforms that carry one, read with `GetPortStateProfile` from a registry of every driver) |
| `PortStateClassifier` | The state of an interface from its status output | `PortStateClassifierTests`, `PortStateClassifierUnknownTests`, `PortStateClassifierVyosTests`, `PortStateClassifierMikroTikTests` |

The fleet workflows share one loop, `FleetExecutor` (in `Workflows/`), driven by the planners: resume or start the
`FleetSummaryV2`; ask `FleetWavePlanner` for the next wave; when the execution has processed `ContinueAsNewEvery`
devices, call `ContinueAsNew` with the summary as `Progress` and return; wait `PauseBetweenWaves` before a regular wave
that is not the first of the run; start the wave's children together and await them all; append their entries; stop
when a canary failed; stop when `FailureBudget` is exceeded; otherwise take the next wave, and complete when none is
left. The per-device work is a delegate that starts a child workflow and always returns an entry, so a failed device
never faults the fleet. `NetTillerWorkflowSupport` holds the shared helpers: the step clients and the retry policy of
the table in [section 12.1](#121-catalogue), the failure reading of [section 12.8](#128-reading-a-failure), the
512-character bound on stored messages, and the call that throws the input checks.
