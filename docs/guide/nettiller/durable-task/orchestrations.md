# NetTiller on DTFx — Orchestrations

## Orchestrations

`NetTiller.DTFx` provides nine orchestrations on `OrchestrationBase<TIn,TOut>` (namespace
`GoldBull.NetTiller.DTFx.Orchestrations`, all `internal`), registered with `AddNetTillerOrchestrations()` (once for each
service collection, a repeat registers nothing; the activities of [Durable Task activities](activities.md#durable-task-activities)
are registered once per credential domain). Names and versions are constants in `NetTillerDTFxConstants`
(`ORCH_*_NAME`, `ORCH_*_VERSION`, all `V2`; the class is in `NetTiller.DTFx.Abstractions`), so a client can start one without referencing the implementation project;
every `[Orchestration]` attribute and every child start uses them. The orchestrations reference **only** the activity
interfaces (`INetTillerCommandActivities`, `INetTillerConfigActivities`): `NetTiller.DTFx` has no reference to
`NetTiller.DTFx.Activities`. They pick the credential domain from `DeviceTargetV2.ServiceKey`. Their input and result
types live in `NetTiller.DTFx.Abstractions` (namespace `GoldBull.NetTiller.DTFx`) and all carry the suffix `V2`.

The same flows exist as workflows in `NetTiller.Workflow` ([Workflows](../12-workflows.md#12-workflows)). The two layers
never reference each other ([the isolation rule](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/dtfx/internals.md#the-isolation-rule)), so each has its own DTOs, planners and
bodies, and the bodies differ only in the engine API they call. Where a flow behaves the same in both, this guide
describes what is specific to the Durable Task version and links to the workflow section for the rest. The engine, the
replay rules and the way an orchestration is written and registered are in [`dtfx/index.md`](../../dtfx/index.md) and
[`authoring.md`](../../dtfx/authoring.md).

An orchestration does not fault on what a device does: a device failure is a value in the result (`Outcome`,
`ErrorCode`), and the instance completes. It faults for an input that is wrong ([Input checks](#input-checks)). A client
starts one with the constants and reads the result with the typeless JSON converter that the activities and
orchestrations use (the `TaskHubClient` is built with it too, see
[`authoring.md`](../../dtfx/authoring.md#2-the-serialization-boundary)):

```csharp
using DurableTask.Core;
using GoldBull.NetTiller.DTFx;
using LLL.DurableTask.Core.Serializing;

static async Task<ConfigPushResultV2?> PushAsync(TaskHubClient hub, DeviceTargetV2 device, CancellationToken cancellationToken)
{
    ConfigChangeV2 change = new(["ntp server 10.0.0.1"])
    {
        Guard = new DeviceConfigGuardV2("show running-config | include ^ntp server", SkipIfMatches: @"^ntp server 10\.0\.0\.1$"),
        Verify = new ConfigVerifyV2(["show running-config | include ^ntp server"], [@"^ntp server 10\.0\.0\.1$"]),
        RollbackCommands = ["no ntp server 10.0.0.1"],
    };

    OrchestrationInstance instance = await hub.CreateOrchestrationInstanceAsync(
        NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME,
        NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION,
        $"ntp-{device.Name}",
        new ConfigPushInputV2(device, change));

    OrchestrationState? state = await hub.WaitForOrchestrationAsync(instance, TimeSpan.FromMinutes(5), cancellationToken);
    return state is { OrchestrationStatus: OrchestrationStatus.Completed, Output.Length: > 0 }
        ? new TypelessJsonDataConverter().Deserialize<ConfigPushResultV2>(state.Output)
        : null;   // the wait ran out, or the input was rejected: read state.Output for the ArgumentException message
}
```

The complete wiring of a client and a worker is the sample
[`samples/Web/NetTillerDTFxWorker`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/samples/Web/NetTillerDTFxWorker/README.md), whose scenarios use the labels of
the catalogue below (O2, O3, O4, O6).

### Catalogue

| Label | Constant (`NetTillerDTFxConstants`) | Name (`NetTiller/...`) | Input, output | Purpose |
|---|---|---|---|---|
| O1 | `ORCH_DEVICE_WAIT_*` | `Device/WaitUntilReachable` | `DeviceWaitInputV2(Target)` with `Timeout` (10 min; zero probes once), `Interval` (10 s), `BackoffCoefficient` (1.5), `MaxInterval` (1 min); `DeviceProbeResultV2` | Probes with `Connection/Test` and waits on durable timers between probes until the device is connected, the failure is not retriable (authentication, host key) or `Timeout` has passed: the last wait is cut to the time that is left, then one final probe runs. Returns the last probe with `Duration` set. A probe that the activity raised becomes a failed probe built from the failure: its code, the bounded message and `IsRetriable`, with `FailureKind` left `null` (a refused Telnet device type is a raised `[NT:Unsupported]`, so the probe has that code and `IsRetriable = false`, and the wait ends at the first probe); a failure raised without a code of the activity is waited on until the deadline. A refused or reset connection is `ConnectFailed`, which is retriable, so the loop keeps polling. |
| O2 | `ORCH_DEVICE_RUN_*` | `Device/RunCommands` | `DeviceRunInputV2(Target, Spec)` with `Retry`; `DeviceRunResultV2(DeviceName, Outcome)` with `ErrorCode`, `Error`, `Commands` | One `Command/SendBatch` under the input's retry policy; with the default `Spec.Intent` a failure that the library reports as not retriable after a command was sent is not retried (**Retries** below). `Succeeded` when every command succeeded; otherwise `Failed` with the code of the first failed command and the batch in `Commands`. A raised activity failure is `Failed` with its code and bounded message. |
| O3 | `ORCH_FLEET_RUN_*` | `Fleet/RunCommands` | `FleetRunInputV2(Targets, Spec)`; `FleetResultV2(Summary)` | O2 as a child orchestration per device (fleet mechanics below). Outputs are left out (`SkipOutput` is added to the options) unless `IncludeOutputs`. |
| O4 | `ORCH_CONFIG_BACKUP_*` | `Config/Backup` | `ConfigBackupInputV2(Target)` with `Sources` (`Running`), `PreviousSha256`, `IncludeText`, `Retry`; `ConfigBackupResultV2` | `Config/Get` per source, in order. `Snapshots` has one entry per source (`Source`, `Sha256`, `Length`, `Truncated`, and `Text` only with `IncludeText`). `Sha256` and `Changed` describe the **first** source: `Changed` is `true` unless `Sha256` equals `PreviousSha256` (ignoring case), so a first backup with no previous hash reports `Changed = true`. A failure of any source ends the backup `Failed` with its code and the snapshots read so far. A device that answers with no text, or with a rejection, fails `Config/Get` as `ConfigRejected` (never retried, [Failure taxonomy](activities.md#failure-taxonomy)), so an error message is never recorded as a configuration and never changes the hash. |
| O5a | `ORCH_FLEET_BACKUP_*` | `Fleet/Backup` | `FleetBackupInputV2(Targets)` with `Sources`, `PreviousHashes` (by device name, ignoring case); `FleetResultV2` | O4 per device. An entry holds `BeforeSha256` (the previous hash), `AfterSha256`, `Changed` (`null` for a failed device) and never text: the input has no `IncludeText`. |
| O5b | `ORCH_FLEET_SCHEDULED_BACKUP_*` | `Fleet/ScheduledBackup` | `FleetScheduledBackupInputV2(Targets)`: the members of O5a except `Progress`, plus `Interval` (1 day), `MaxIterations` (`null`) and `Iteration`; `FleetResultV2` | A loop: one O5a child, a durable timer of `Interval`, then `ContinueAsNew` carrying the latest hash of every device (a device whose backup failed keeps its earlier hash) and `Iteration + 1`. With `MaxIterations` the run that reaches it returns without waiting again; without it the loop is eternal, so terminate the instance to stop it. A child that faults counts as an aborted run (`AbortReason` "The backup run failed unexpectedly.", every device `NotAttempted`) and the loop continues. `ContinueAsNew` discards the return value of every execution but the last, so read the per-run results from the outputs of the `Fleet/Backup` child instances. |
| O6 | `ORCH_CONFIG_PUSH_*` | `Config/Push` | `ConfigPushInputV2(Target, Change)` with `Retry`; `ConfigPushResultV2` | The safe change of one device ([The push flow](#the-push-flow-o6)). |
| O7 | `ORCH_FLEET_PUSH_*` | `Fleet/Push` | `FleetPushInputV2(Targets, Change)`; `FleetPushResultV2(Summary, CanaryHalted)` | The rolling change: canaries, waves, pauses, failure budget, one O6 child per device ([Fleet push](#fleet-push-o7-canary-waves-budget)). |
| O8 | `ORCH_PORT_DOWN_*` | `Port/Down` | `PortDownInputV2(Target, Interfaces)`; `PortDownResultV2` | Classifies the interfaces of one device, collects diagnostics for those that are not up and, within guardrails, bounces an interface whose link is down, with two child O6 pushes per bounce ([The port-down orchestration](#the-port-down-orchestration-o8)). |

The labels are the catalogue numbers that the headings of this section use. Every orchestration checks its input first
(`OrchestrationInputValidation`, [Input checks](#input-checks)).

**Common shapes.** The inputs derive `BaseInput` and the results `BaseResult` (`DTFx.Core`); the shared parts are plain
records ([DTO conventions](activities.md#dto-conventions)).

| Type | Members and defaults |
|---|---|
| `DeviceTargetV2` | `Name` (correlates results; not a metric tag), `Host`, `Port?`, `DeviceType?`, `ServiceKey?` (the credential domain, never a credential), `Site?`, `Role?`, `Tags`, `EnterSequence?` (the Enter key of the device, characters or `CR`, `LF`, `CRLF`; [Enter sequence](../03-options.md#enter-sequence)). Credential-free. |
| `CommandRunSpecV2` | `Commands`; `Options` (`DeviceCommandOptions`, none), `ReadTimeout?`, `ErrorPattern?`, `StopOnError` (`true`), `Intent` (`DeviceCommandIntent`, `MayChange`). |
| `DeviceRetryPolicyV2` | `MaxAttempts` 3, `FirstInterval` 5 s, `BackoffCoefficient` 2.0, `MaxInterval` 1 min. |
| `DeviceOutcome` | `Succeeded`, `Failed`. |
| `FleetSummaryV2` | `Total`, `Devices` (a `FleetDeviceEntryV2` per device that ran), `Succeeded`, `Failed`, `NotAttempted`, `Aborted`, `AbortReason`, `WavesCompleted` (regular waves only; canaries are not counted). |
| `FleetDeviceEntryV2` | `Name`, `Outcome` (the text of the child's outcome), `Failed`, `ErrorCode`, `BeforeSha256`, `AfterSha256`, `Changed`, `Commands` (O3 with `IncludeOutputs` only). |
| Fleet inputs | `MaxParallel` (10; `WaveSize` for O7), `ContinueOnDeviceFailure` (`true`; O3, O5), `MaxFailurePercent` (100; 0 for O7), `Retry`, `ContinueAsNewEvery` (200), `Progress` (the summary carried across `ContinueAsNew`; not on O5b). O7 adds `CanaryCount` (1) and `PauseBetweenWaves` (30 s). |

**Retries.** A read-only call goes through `CreateRetryableClient` with `RetryOptions` built by
`NetTillerOrchestrationSupport.CreateRetryOptions` from `DeviceRetryPolicyV2` (`FirstInterval`, `MaxAttempts`,
`BackoffCoefficient`, `MaxRetryInterval` = `MaxInterval`) and `Handle = !NetTillerFailure.IsNonRetriable`, so a failure
with no recognized code is retried. The wait between two attempts is a durable timer. A `null` `Retry` on an input means
the defaults above; `MaxAttempts = 1` turns retrying off (a plain client is used); a code that a retry cannot fix, such
as `HostKeyRejected`, costs one attempt and creates no timer. The retrying client repeats a call that **raised**; a
failure that an activity **returns** inside its result (a rejected command, a failed probe) is not repeated by it. A
call that changes the device is never repeated by an orchestration. `OrchestrationRetryAuditTests` pins which calls are
retried and which never are. The calls and their clients:

| Orchestration | Activity call | Client | Why |
|---|---|---|---|
| `Device/WaitUntilReachable` | `Connection/Test` | plain | The loop is the retry (durable timers on the input's schedule, bounded by `Timeout`); a retrying client under it would multiply the attempts. |
| `Device/RunCommands` | `Command/SendBatch` | retrying | The command list is read-only or operational by contract; `Spec.Intent` decides what is repeated after a command was sent. |
| `Config/Backup` | `Config/Get` | retrying | Read-only. |
| `Config/Push` | the guard `Command/Send`; the verification and read-back `Command/SendBatch`; `Config/Get` for the backup and the read-back | retrying | Read-only. |
| `Config/Push` | `Config/Send` (apply and rollback), `Config/Save` | plain | A retried change could be applied twice. A redelivery by the host is made safe by the guard inside the activity's session ([The push flow](#the-push-flow-o6)). |
| `Config/Push` | `Config/Get` for `AfterSha256` | plain | One best-effort attempt after the outcome is decided; a slow device must not delay it. |
| `Port/Down` | `Device/Detect`, `Port/Profile` (one read per run, which reaches no device), `Command/SendBatch`, `Command/Send` | retrying | Read-only. The shutdown and the no shutdown run as child `Config/Push` instances. |
| Fleet orchestrations | none | | Children only. |

The guard check and the verification of `Config/Push` and the port reads of `Port/Down` read the device for the
orchestration itself and declare `DeviceCommandIntent.ReadOnly`. They also repeat a read that failed with
`[NT:PatternTimeout]` or `[NT:ReadIncomplete]`, and, for an input persisted without the intent, one that failed with
`[NT:TimeoutAfterChange]`, `[NT:ConnectionLostAfterChange]` or `[NT:PromptLostAfterChange]` (or
`[NT:ParseFailedAfterChange]` or `[NT:UnknownAfterChange]`, the same class): the
commands only read, the failure is never taken for a pass, and the repeats stay within the retry policy and the
verification window. A command list of the caller (`Device/RunCommands`, `Fleet/RunCommands`) gets no such extra
repeat.

A run does not tell a command that reads from one that changes the device by its text: the spec declares it
(`CommandRunSpecV2.Intent`). With the default `MayChange` a failure after a command was sent that the library reports as
not retriable carries a non-retriable code ([Failure taxonomy](activities.md#failure-taxonomy)), and so does a parse that
`OnErrorRaiseException` raises once the commands ran (`ParseFailedAfterChange`), so the retry policy does not run the
batch again after either. It does not run it again after the activity's own time limit (`TimeoutAfterChange`) or a
failure that nothing classifies (`UnknownAfterChange`) either, also where they came before the first command. With
`ReadOnly` such a failure keeps its retriable code (`ParseFailed` for the parse, `Timeout` for the limit) and the whole
command list is run again, within the attempts of the retry policy; declare it only when every command of the list only
reads. Whatever the intent, the batch is also run again after a failure that the library calls retriable (a connection
that fails or is too slow, no free session), after the codes that stay retriable after a send (`DeviceBusy`,
`TransferFailed`, `LeaseStoreUnavailable`) and after a foreign failure that a registered classifier gives a retriable
code other than `Timeout` or `Unknown`.

`Retry.MaxAttempts = 1` stops every repeat of the retry policy, but it does not make a batch run at most once. An
activity runs at least once: the message of a crashed worker is redelivered, and a work item that outlives the
storage's lock timeout is handed to a second dispatcher, whatever the retry policy and the intent say
([authoring guide](../../dtfx/authoring.md#8-idempotency-and-lock-timeout-redispatch),
[lock timeouts](../../dtfx/index.md#3-the-work-item-lock-timeout-must-be-set-for-long-activities)). A batch whose second run
would do harm needs more than the setting: make its commands safe to repeat, or make the change with `Config/Push` and
a guard whose `SkipIfMatches` matches the changed device, which keeps a change that was applied from being sent again
([Config/Send](activities.md#configsend)).

**How a failure is read.** The orchestrations decide from the data of a failure, never from its text. Where a result
describes a failure (a probe, a command result), the `IsRetriable` flag the activity reported wins; a failure of kind
`Unknown` and a result with no flag fall back to `NetTillerFailure.IsNonRetriableCode` of the code
(`NetTillerOrchestrationSupport.IsRetriable`). A raised failure is read with `NetTillerFailure` ([Failure
taxonomy](activities.md#failure-taxonomy)). The reading is the Workflow's ([Reading a
failure](../12-workflows.md#128-reading-a-failure)), with `TaskFailedException` and `SubOrchestrationFailedException` in
place of the workflow exceptions.

**Fleets.** `Fleet/RunCommands`, `Fleet/Backup` and `Fleet/Push` (and `Fleet/ScheduledBackup`, through its
`Fleet/Backup` child) share one executor, `FleetExecutor` (in `Orchestrations/`). Each device runs in a child
orchestration with its own history and an instance id from `context.NewGuid()`. Devices run in waves of `MaxParallel`
(`WaveSize`), after the canaries when there are any. After every wave the failed share of the **whole** fleet is
compared with `MaxFailurePercent` in integer arithmetic: the run aborts when `failed * 100` is greater than
`MaxFailurePercent * total`, or on any failure when `ContinueOnDeviceFailure` is `false`. An aborted run leaves the
remaining devices `NotAttempted`, sets `Aborted` and an `AbortReason` (at most 512 characters): `<n> of <total> devices
failed, more than the allowed <p>%.` or, without `ContinueOnDeviceFailure`, `<n> of <total> devices failed and the run
does not continue after a failure.` A child that faults is a failed entry with the code of its failure, so one bad child
never faults the `Task.WhenAll` of its wave. The parent keeps only a small entry per device and calls `ContinueAsNew`
once `ContinueAsNewEvery` devices (`DEFAULT_CONTINUE_AS_NEW_EVERY`, 200) have run in the current execution, carrying the
summary in `Progress`, so its history stays bounded. The count is checked between waves, so an execution can pass 200 by
up to one wave. `FleetExecutor` is the durable loop of these orchestrations and has nothing to do with the `FleetRunner` of
`NetTiller.Core`, a bounded fan-out of client calls that runs in the calling process with no durable state and that no
Durable Task project uses.

#### Input checks

Every body begins with one validation call (`OrchestrationInputValidation`, in `Planning/`) that **collects every
problem** of its input and fails the instance once with an `ArgumentException` whose message lists them: at most 20
problems (`MAX_VALIDATION_MESSAGES`), joined by `DeviceRequestValidation.Join` into at most 1,024 characters. No
activity, timer or child has run by then. A missing `Spec` or `Change` is one problem and its content is not judged.
`OrchestrationInputFailureTests` runs each of the nine orchestrations with an input that has several faults and checks
that it fails with one message that names them all. The checks:

| Area | Rule |
|---|---|
| Targets | A target has a name and a host. A fleet has at least one target and at most **500** (`MAX_FLEET_TARGETS`; more is one problem and the names are not compared), and the names are unique ignoring case (the name travels in the child input). |
| Commands | The command list of a run or change is not empty and has no blank line; rollback commands may be empty but have no blank line; the verification commands are not empty and have no blank line. |
| Durations | No negative duration. No wait, interval, pause, retry interval, timeout or reconcile timeout above 366 days (`MAX_TIMER_DAYS`). Polling and retry intervals are positive and the backoff coefficient is finite and at least 1. A read or commit timeout is not above `int.MaxValue` milliseconds (`MAX_DEVICE_TIMEOUT_MILLISECONDS`). |
| Wait | `Interval` and `MaxInterval` positive; `Timeout` from zero (one probe) to 366 days. |
| Patterns | Guard, expected and forbidden patterns are valid for the linear-time engine ([Replay safety](#replay-safety)); an expected pattern is never `null` (an empty string accepts any output); `ExpectPatterns` itself is present, but may be empty. A guard has a command. |
| Fleet shape | `MaxParallel` or `WaveSize` at least 1, canary count not negative, failure percentage 0 to 100, `ContinueAsNewEvery` at least 1, `PauseBetweenWaves` from zero to 366 days. |
| Retry | `MaxAttempts` at least 1, positive `FirstInterval` and `MaxInterval`, a finite `BackoffCoefficient` of at least 1. |
| Backups | At least one defined `Sources` entry; `PreviousHashes` without two device names that differ only by case; for the scheduled backup, `MaxIterations` `null` or at least 1 and a positive `Interval`. |
| Change | A defined `SaveMode`; `CommitReconcileTimeout` from zero to 366 days; `CommitTimeout` and every `ReadTimeout` within the device bound. |
| Port down | 1 to 48 interfaces with a safe name, bounce and polling numbers, the actions and the allow and deny patterns ([The port-down orchestration](#the-port-down-orchestration-o8)). |

Carried progress that does not match the targets (another total, or more entries than targets) faults the instance with
an `InvalidOperationException`.

### Replay safety

An orchestration body is re-executed from the start on every replay and must take the same decisions every time. The
rules themselves (the clock, identifiers, no I/O, no logging, `ConfigureAwait(true)`, linear-time regular expressions,
never retry a call that changes state) are in [`authoring.md`](../../dtfx/authoring.md#6-replay-rules); this section is how the
project applies and enforces them. `SourceHygieneTests` in `NetTiller.DTFx.Tests` scans every `.cs` file under
`src/nettiller/DTFx` except the nested `Activities` project (so the orchestrations, the planners, the worker-builder
extension and the `Abstractions/` contracts), comments stripped:

| Gate | Scope | Refuses |
|---|---|---|
| `Sources_UseNoForbiddenApis` | all scanned sources | The system clock (`DateTime.Now`, `UtcNow`, `Today`), `TimeProvider`, `Stopwatch`, `Guid.NewGuid`, `Task.Delay`, `Thread.Sleep`, random numbers, `Environment`, `File`, `Directory`, `Path`, stream readers and writers, `HttpClient`, sockets, thread-pool continuations (`Task.Run`, `Task.Factory`, `ThreadPool`, `RunContinuationsAsynchronously`), blocking waits (`.Wait()`, `.Result`, `GetAwaiter().GetResult()`), `ConfigureAwait(false)`, the tag names `execution.id` and `instance.id`, and logging or telemetry types (`ILogger`, `Meter`, `IMeterFactory`, counters, histograms, `ActivitySource`, `LoggerMessage`). |
| `Sources_DeclareNoMutableStaticState` | all scanned sources | A static field that is not `readonly`, and a static property with a setter. |
| `Orchestrations_AwaitOnlyWithConfigureAwaitTrue` | `Orchestrations/` | An `await` whose expression does not end in `.ConfigureAwait(true)` (judged per expression: multi-line calls, conditionals and nested lambdas included). |
| `Sources_CreateTimersOnlyFromTheOrchestrationClock` | all scanned sources | A `CreateTimer` whose fire time does not start from `CurrentUtcDateTime`. |
| `Sources_UseOnlyLinearTimeRegularExpressionsWithoutAMatchTimeout` | all scanned sources | A regular expression without an explicit `Regex.InfiniteMatchTimeout`, options without `NonBacktracking`, and `GeneratedRegex`. |
| `Sources_SpellTheNamesOnlyInTheConstants` | all scanned sources | An `[Orchestration]` attribute not written with the `ORCH_*` constants, and a `"NetTiller/` literal outside `NetTillerDTFxConstants.cs`; it also expects exactly nine attributes. |

Two further tests (`Gate_FindsTheSourcesAndItsPatternsMatchTheirTargets`, `Gate_ReplaySafetyScansRecognizeTheirSamples`)
check that every scan finds the sources and reports the sample it is meant to catch, so an empty result cannot come from
a broken scan. What the project adds to the general rules:

- **No metrics and no log lines** from a body (they would repeat on every replay); the activities carry the telemetry
  ([Telemetry](governance-and-telemetry.md#telemetry)).
- Catch specific exceptions only: activity failures arrive as DTFx `TaskFailedException` (aliased
  `DurableTaskFailedException` in the project sources) and child failures as `SubOrchestrationFailedException`; both
  carry the `[NT:Code]` reason. Per-device children (`Device/RunCommands`, `Config/Backup`, `Config/Push`) **catch**
  activity failures and **return** the outcome and code; the parents also map a faulted child to a failed entry.
- Guard, verification, allow and deny patterns are user-supplied, so the evaluators use `RegexOptions.NonBacktracking`
  with no match timeout (a wall-clock timeout would be nondeterministic on replay): guard and verification patterns are
  case-sensitive and multiline (`PatternEvaluator`), the allow and deny patterns of `Port/Down` ignore case
  (`PortDownPolicy`). The linear-time engine rejects backreferences, lookarounds, atomic groups, balancing groups and
  conditionals, which makes the pattern invalid input.
- The reader methods of `NetTillerFailure` that a body calls are linear scans, not regular expressions, for the same
  reason ([Failure taxonomy](activities.md#failure-taxonomy)).
- The version is the contract for instances in flight. A change in the behaviour of an orchestration after a release is
  a new `Version`, with the earlier one still registered while instances run; every orchestration of this release is
  `V2` (`OrchestrationCatalogTests` pins the names and versions).
- The orchestration tests replay every finished history ([Testing](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/dtfx-testing.md#testing)), so a body that decides differently on a
  replay fails there as well.

### The push flow (O6)

`Config/Push` changes one device safely: guard, backup, apply, verify, rollback on failure, save on success. The
device-side semantics are those of the Workflow's `Config/Push` ([the push
flow](../12-workflows.md#123-the-push-flow-configpush)): the guard and its cut-output rule, the three rollback states of a
failed apply, the advice, the result fields. This section gives the Durable Task specifics and the parts of the contract
that the result depends on.

`ConfigChangeV2` holds `Commands`, an optional `Guard` (`DeviceConfigGuardV2(Command, SkipIfMatches?,
RequireMatches?)`), an optional `Verify` (`ConfigVerifyV2`: `Commands`, `ExpectPatterns`, `ForbidPatterns`, `Timeout` 60
s, `Interval` 5 s, `BackoffCoefficient` 1.5, `MaxInterval` 30 s, `ReadTimeout`), `RollbackCommands`, `SaveMode`
(`ConfigPushSaveMode`: `Save` by default, `None`, `SaveIfSupported`), `BackupBeforeChange` (`true`),
`CaptureAfterChange` (`true`), `ErrorPattern`, `NoDefaultErrorPattern`, `ReadTimeout`, `CommitAfter`, `CommitTimeout`
and `CommitReconcileTimeout` (60 s). A rejected line is detected by the driver's own default pattern when `ErrorPattern`
names none; `NoDefaultErrorPattern` opts the push out of that default, for the apply and its in-session rollback alike.
A negative `ReadTimeout` or `CommitTimeout`, in the change or its verification, fails the input validation.

The decisions are a pure function of step results (`ConfigPushPolicy`, [The planners](#the-planners), unit-tested
exhaustively). `ConfigPushOrchestration` runs the step the policy names through the activity clients, classifies what
happened as a `ConfigPushStepResult`, feeds it back, and waits on a durable timer when the next decision carries a wait.

1. **Guard** (optional): `Command/Send` of the guard command through the retrying client. A match of `SkipIfMatches`
   ends the push as `AlreadyApplied`; a failed `RequireMatches` ends it as `Failed` with `VerifyFailed` and no rollback
   (nothing changed); a failed guard command ends it `Failed` with the command's code. **A cut output decides nothing**
   in either direction (`OutputTruncated`): it never fails the precondition, because the pattern may lie beyond the cut,
   and it never ends the push as `AlreadyApplied`, because a pattern that ends in `$`, `\b` or `\z` also matches where
   the text was cut and that verdict is final. The push goes on, and the applying activity repeats the guard over the
   **full** output inside its own session and decides there; a skip it reports after such a cut guard ends the push as
   `AlreadyApplied` as well, with no verification and no save (`ChangeApplied`, `Committed` and `Saved` stay `false`).
   That ending cannot tell a change that was already there from one that an earlier delivery of the same activity
   applied ([Known limitations](#known-limitations)); with a backup and `CaptureAfterChange`, equal `BeforeSha256` and
   `AfterSha256` mean the configuration did not change during the push. A guard command whose output is not cut (`show
   running-config | include ntp`) avoids the case altogether.
2. **Backup** (`BackupBeforeChange`): `Config/Get` through the retrying client; its hash is `BeforeSha256`. A failed
   backup ends the push `Failed` with its code: a change is never applied without the backup that was asked for.
3. **Apply**: one `Config/Send` through the **plain** client with `SkipOutput | OnErrorReturnOutput`, plus `CommitAfter`
   and `NoDefaultErrorPattern` when the change sets them, `RequireSaveSupport` when `SaveMode` is `Save`, the guard
   repeated inside the session, the `ErrorPattern`, the `ReadTimeout`, the `CommitTimeout` (with `CommitAfter` only) and the `RollbackCommands`, which the activity sends
   in-session only once the device has accepted at least one line ([Config/Send](activities.md#configsend)). A skip by the session's
   guard (an activity redelivered by the host, or a change that landed after the pre-check) goes on to verification and
   save as if it had applied, unless the guard step's output was cut (step 1); `Committed` stays `false` after such a
   skip, because the earlier delivery's commit was not seen. A redelivered activity sends no line twice when the change
   has a `Guard` whose `SkipIfMatches` matches the state after the change; a change without such a guard (none, a
   `RequireMatches`-only guard, or a skip pattern that the changed device does not match) sends its lines again. With
   `CommitAfter`, a result that is not committed, and a `CommitOutcomeUnknown` failure, go to the read-back of
   [Commit-model flow](#commit-model-flow-and-reconcile-outcomes) and are never retried.
4. **Verify** (optional): `Command/SendBatch` of the verification commands through the retrying client, with
   `ExpectPatterns` (all must match) and `ForbidPatterns` (none may match) evaluated by the orchestration over the
   outputs of the batch joined by line feeds. A mismatch or a retriable fault waits (`Interval`, `BackoffCoefficient`,
   `MaxInterval`) on **durable timers** and checks again until `Timeout` has passed (measured from the first check), so
   a slow-converging device is not rolled back early; a non-retriable fault stops re-checking. The patterns are judged
   on the output the worker returned, which it caps (`MaxOutputLength`, `MaxBatchOutputLength`). **A cut output fails
   closed.** If any verification result has `OutputTruncated` (a result whose text the batch budget dropped included),
   neither an absent pattern nor a matching one proves anything, so every check with a pattern to judge, expected or
   forbidden, is a non-retriable fault, `[NT:Unsupported]` ("The verification output was cut at the worker's output
   limit ..."), which stops re-checking at once and goes to the rollback (or ends as `Failed`). Only a verification with
   no pattern at all passes on a cut output. Narrow the verification commands (`show running-config | include ...`) or
   raise the limits. When the window ends and there are no `RollbackCommands`, the push ends `Failed` with
   `VerifyFailed` (or the fault's code) and `ChangeApplied = true`.
5. **Rollback** (verification never passed, `RollbackCommands` exist): a second `Config/Send` of the rollback lines
   through the plain client, with the same options, `CommitAfter` included (the change was already committed). Success
   ends the push as `RolledBack` with the reason code of the verification. A failed rollback ends it `Failed`, still
   with the verification's code, with `ChangeApplied = true`: `ErrorCode` keeps the verification's reason while `Error`
   carries the text of the rollback's own failure, and `RollbackAttempted` is `true` as soon as the policy decides to
   roll back, also when the rollback never reached the device. Read the device, not the pair.
6. **Save** (`SaveMode`): `Config/Save` through the plain client, once, only after verification. `None` skips it;
   `SaveIfSupported` accepts a device type with no save command (the result carries `SaveUnsupported = true`). On a push
   with `CommitAfter`, which IOS-XR, Junos and PAN-OS require because they persist by the commit, `Save`, the default, is
   refused by the applying activity before its first line ([`RequireSaveSupport`](activities.md#configsend)): the push ends `Failed`
   with `Unsupported` and nothing is applied. On another device type without a save command (`linux`, `fortinet`,
   `generic`, `mikrotik_routeros`) `Save` ends `Failed` with `Unsupported`, change applied and not saved.

**A failed apply** is read in three states (`NetTillerRollbackOutcome`: `NotNeeded`, `RolledBack`, `Unknown`), from
`DeviceConfigResultV2.Rollback` of a returned rejection or from the reason tokens of a raised failure
(`NetTillerFailure.GetRollbackOutcome`, `IsRollbackAttempted`, `IsPartiallyApplied`; [Failure
taxonomy](activities.md#failure-taxonomy)), never from text. `RolledBack` ends the push `RolledBack` (the code of the failure,
`ConfigRejected` for a rejection; `RollbackAttempted = true`, `ChangeApplied = false`). `NotNeeded` ends it `Failed`
with the code, flagged `PartiallyApplied` only by the partial token (a raised failure) or by the line counts (a returned
rejection): the worker reports `LinesSent` and, when it knows what the device still holds, `RetainedLineCount` (`0`
clears the flag, a positive count sets it, an unknown count falls back to `LinesSent`, where anything but exactly one
line sent counts as "earlier lines may be there"). `Unknown`, and a failure that carries **no code of the activity**
(the worker was lost, so nothing says what the device holds), end it `Failed` with `PartiallyApplied = true`. The most
cautious reading wins: `NotNeeded` never clears the partial token or the counts, an `Unknown` rollback beats the older
`RolledBack` flag of a result, and a `RolledBack` report is believed whatever the counts say. The table of the cases is
in [the Workflow section](../12-workflows.md#123-the-push-flow-configpush); the private-candidate platforms (IOS-XR, VyOS,
Huawei VRPv8, Nokia SR Linux) report `RetainedLineCount = 0` for a rejected line or a refused commit and run no
rollback, unless the push has a commit line of its own before the rejection ([Config/Send](activities.md#configsend)).

**The advice.** Whenever a push ends `Failed` and `PartiallyApplied` or `ChangeApplied` is `true`, the device is not
known to be in its pre-change state, and `Error` starts with "The device may not be in its pre-change state. Read its
configuration before sending anything to it again." The advice comes first, so that the 512-character bound on `Error`
keeps it. The two flags mean different things: `PartiallyApplied` is set by the apply (some lines were applied, or the
device may hold them, or a rollback is unconfirmed); `ChangeApplied` with `PartiallyApplied` false marks a change that
is still on the device after the apply (a change without rollback lines whose verification never passed, a rollback that
did not succeed, or a save that failed). `ConfigPushOutcome.Unknown` is separate: a commit the device did not confirm
and whose read-back proves nothing ([Commit-model flow](#commit-model-flow-and-reconcile-outcomes)).

**Reading the result.** `ConfigPushResultV2` has no rollback member; the state follows from these members:

| Result | State of the device |
|---|---|
| `Applied` | The change is in effect and verified (when `Verify` is set); saved unless `SaveMode` is `None` or `SaveUnsupported`. |
| `AlreadyApplied` | This push made no change as far as it can tell; after a cut guard output the evidence is the pair of hashes (step 1). |
| `RolledBack` | Back in its pre-change state. |
| `NotApplied`, with `CommitOutcomeUnknown` | The read-back at the end of the window equals `BeforeSha256`. |
| `Unknown`, with `CommitOutcomeUnknown` | Not known; review it. |
| `Failed`, `ChangeApplied` | The change is still on the device (verification never passed with no rollback lines, the rollback failed, or the save failed); the advice is in `Error`. |
| `Failed`, `PartiallyApplied` | Some lines were applied, or a rollback is unconfirmed: part of the change may be there; the advice is in `Error`. |
| `Failed`, neither flag | None of the change is known to be there (guard, backup, a rejected first line, a failure before the first line). |

`ConfigPushResultV2` has `Outcome` (`ConfigPushOutcome`: `Applied`, `AlreadyApplied`, `RolledBack`, `Failed`,
`NotApplied`, `Unknown`), `ErrorCode`, `Error` (bounded to 512 characters; `null` without a code), `BeforeSha256`,
`AfterSha256` (the hash of the last read-back, else read once, best effort, through the plain client, when
`CaptureAfterChange` and the apply was reached), `ChangeApplied`, `PartiallyApplied`, `Saved`, `RollbackAttempted`,
`VerifyAttempts` (a read-back's verification counts too), `Committed`, `CommitReconciled` and `SaveUnsupported`.

**When the device goes away during a push** (pinned by `SshdRestartContainerLabTests`, with an `sshd` that is stopped
and started again). A refused or reset connection is `[NT:ConnectFailed]`, a retriable fault, so verification keeps
polling on its durable timers through the outage. With the device back inside the window the push ends `Applied` after
the later checks. With the device still away when the window ends, the push ends `Failed` with `ConnectFailed` and
`ChangeApplied = true`; with `RollbackCommands`, the rollback could not connect either and `RollbackAttempted = true`.
The change is on the device and the result has no separate "needs an operator" field, so that combination is the sign.

### Commit-model flow and reconcile outcomes

Platforms with a commit model are supported through `ConfigChangeV2.CommitAfter` (and `CommitTimeout`,
`CommitReconcileTimeout`, default 60 s). The change is applied **and committed** by one `Config/Send`; a failed
verification is undone by a second `Config/Send` that sends the rollback lines **and commits them** (the change was
already committed). On Junos and PAN-OS an apply that commits and fails is discarded by the driver, or, when the change has
`RollbackCommands`, undone by those commands and a commit of its own ([section 8.5](../08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). That commit activates
whatever else is pending in the shared candidate.
Without `CommitAfter`, a push to a platform that has a commit model fails the commit-safety rule of
the activity with `[NT:ConfigRejected]`, before any connection ([Config/Send](activities.md#configsend); the platforms are in [Commit
and save modes](#configchangev2-commit-and-save-modes-per-platform)). The flow is the Workflow's ([commit-model
flow](../12-workflows.md#124-commit-model-flow-and-reconcile-outcomes)); the read-back is the policy phases `ReconcileApply`
and `ReconcileRollback`.

A commit the device does not confirm (`CommitOutcomeUnknown`, of either shape: an activity failure with that code, or a
returned result with `Committed = false` under `CommitAfter`) is never retried and never rolled back blindly. The
orchestration reads the device back with the retrying read-only clients (`Config/Get`, and the verification's
`Command/SendBatch`), on the verification's polling schedule (or 5 s, 1.5, 30 s without one), starting one interval
after the failure and continuing until `CommitReconcileTimeout`. Each read compares the configuration hash with
`BeforeSha256` first, then, after an apply, runs the verification. A verification whose output was cut proves nothing
about the commit, exactly like one that did not pass: the read-back stays inconclusive, so a cut output can end the push
as `Unknown` but never as `Applied`. It ends as:

| Outcome | When |
|---|---|
| `Applied` (continues to Save, or ends) | A verification passes on the read-back. |
| `NotApplied` (`ErrorCode = CommitOutcomeUnknown`) | The read-back configuration hash equals `BeforeSha256`; trusted only when the window ends, because an earlier read can be a commit that has not finished. A hash equal to the old one wins over a verification that passes. |
| `Unknown` (`ErrorCode = CommitOutcomeUnknown`) | No proof either way: no backup hash **and** no verification (nothing to read back against; decided at once, with no read); a configuration that differs from the old one when the change has no verification (decided at once); or, when the window ends, a configuration that differs and fails the verification, or a device that cannot be read. |
| `RolledBack` (the rollback's commit was unconfirmed) | The read-back hash equals `BeforeSha256`, accepted at once (only a backup hash can prove a rollback; without one the push ends as `Unknown`). If the window ends first it is `Unknown`. |

A fleet counts `NotApplied` and `Unknown` (with `RolledBack` and `Failed`) as failed devices, so an unknown outcome
halts a canary and counts against the budget. `CommitReconciled` in the result says a read-back happened. Without a
backup, only a passing verification is evidence that a change was applied. The texts of the two read-back endings are
fixed ("The device did not confirm the commit, and reading it back showed that the change was not applied." and "...
does not show whether the change is in effect. Review the device before sending the change again."), because the
activity's own message describes the commit, not what the read-back found.

### Fleet push (O7): canary, waves, budget

`FleetPushInputV2`: `Targets` (in rollout order), `Change`, `CanaryCount` (default 1), `WaveSize` (10),
`PauseBetweenWaves` (30 s, a durable timer before every regular wave except one that starts at the first device, so the
first wave after the canaries waits too), `MaxFailurePercent` (default 0), `Retry`, `ContinueAsNewEvery`, `Progress`.
The first `CanaryCount` devices are pushed **one at a time**; the rollout **halts at the first canary that does not end
as `Applied` or `AlreadyApplied`** (`RolledBack`, `Failed`, `NotApplied` and `Unknown` all count as failed;
`CanaryHalted = true`, the rest `NotAttempted`). The remaining devices follow in waves of `WaveSize` (`Task.WhenAll` of
child `Config/Push` orchestrations), and the rollout stops once the failed share **of the whole fleet** strictly exceeds
`MaxFailurePercent` (with the default 0, any failure after the canary stops the rollout after its wave). The result is a
`FleetSummaryV2` plus `CanaryHalted`. The abort reason reads `Canary device '<name>' failed with <code or outcome>.` for
a canary and `<n> of <total> devices failed, more than the allowed <p>%.` for the budget (with three devices and one
failure, a `MaxFailurePercent` of 33 aborts and 34 continues; `SshdRestartContainerLabTests` pins both against a node
that goes away). A device entry carries the outcome text, the error code and the two hashes. It does not carry the
rollback state: a child push that ended `Failed` and `PartiallyApplied` is a failed entry like a clean failure, and its
advice is in the result of that child only. Concurrent rollouts that include the same device are **not serialized**: the
per-device session limit is kept by the lease coordinator of the container (in process unless the host selects a lease
store, [Governance](governance-and-telemetry.md#governance)), and single-flight
instance ids are not used ([Known limitations](#known-limitations)). The flow is the Workflow's ([fleet
push](../12-workflows.md#125-fleet-push-canary-waves-budget)); starting one looks like this:

```csharp
FleetPushInputV2 rollout = new(devices, change) { CanaryCount = 1, WaveSize = 5, MaxFailurePercent = 20 };

OrchestrationInstance instance = await hub.CreateOrchestrationInstanceAsync(
    NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME,
    NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION,
    $"ntp-{Guid.NewGuid():N}",
    rollout);
```

### `ConfigChangeV2` commit and save modes per platform

Which platforms need `CommitAfter`, which refuse it, and which save how, is a property of the drivers and the same for
both layers: the table is in the Workflow section ([commit and save
modes](../12-workflows.md#126-configchangev2-commit-and-save-modes-per-platform)). In the Durable Task version:

- A `CommitAfter` that the platform cannot honour (`true` on a platform with no commit model) fails the `Config/Send`
  activity with `[NT:Unsupported]`, and a change without `CommitAfter` on a platform that requires one fails with
  `[NT:ConfigRejected]`, both before any connection ([Config/Send](activities.md#configsend)); the push ends `Failed` with that code.
- A configuration push to a device type whose driver has no configuration command also needs `BackupBeforeChange =
  false`, or the backup step fails `Unsupported` and ends the push.
- A `linux` push that has neither an `ErrorPattern` nor a `Verify` cannot tell a failed write from a successful one: the
  driver has no default error pattern, so a write the shell refuses (`echo v1 > /path` onto a directory) is reported
  `Applied`. Give the change an `ErrorPattern` or a verification command. For `linux` and `generic` set
  `BackupBeforeChange` and `CaptureAfterChange` to `false` unless a `RunningConfigCommand` is registered ([Linux, sudo
  and `RunningConfigCommand`](../07-driver-catalogue.md#73-linux-sudo-and-runningconfigcommand)).
- With `SaveIfSupported` the orchestration still calls `Config/Save`, which fails as `[NT:Unsupported]` (the activity
  logs it once as a Warning) before the result records `SaveUnsupported = true`; the outcome stays `Applied`.

### The port-down orchestration (O8)

`NetTiller/Port/Down` (`NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME`, `V2`; input `PortDownInputV2`, result
`PortDownResultV2`) reads the interfaces of **one** device, classifies each of them, collects read-only evidence for
those that are not up and, inside strict guardrails, bounces an interface whose link is down (shutdown, wait, no
shutdown, wait for it to come up, watch that it stays up). It follows the replay rules of [Replay
safety](#replay-safety), and like the others it faults only for input that is wrong (an `ArgumentException` that lists
every problem, before any activity runs); everything the device does is a value in the result. Interfaces are processed
**one at a time** (a device holds one session by default). The order of events, the outcomes, the bounce, the
guardrails and the patterns that read the status output are the Workflow's ([Port-down diagnosis and
remediation](../12-workflows.md#127-port-down-diagnosis-and-remediation-portdown)): the planners are separate copies of the
same code ([The planners](#the-planners)). So is the profile of the platform, which the orchestration reads through the
`Port/Profile` activity ([Port/Profile](activities.md#portprofile)) from the driver registry of the worker, as the workflow reads it
through its step. This section lists the Durable Task contract and what is specific to it.

```csharp
DeviceTargetV2 edge = new("edge-1", "10.0.0.1", DeviceType: "cisco_ios");

PortDownInputV2 plan = new(edge, ["GigabitEthernet0/1", "GigabitEthernet0/2"])
{
    DryRun = true,                                // report the commands, send nothing
    AllowPatterns = [@"^GigabitEthernet0/[12]$"], // remediation only for these names
    HoldDown = TimeSpan.FromSeconds(60),
};
```

`PortDownInputV2` (all time values are non-negative and at most 366 days; `MAX_TIMER_DAYS`):

| Member | Default | Meaning |
|---|---|---|
| `Target` | | The device (`DeviceTargetV2`). Its `DeviceType` may be empty: the type is then detected once (see below). |
| `Interfaces` | | 1 to 48 names (`MAX_PORT_INTERFACES`), unique ignoring case. A name starts with a letter or digit and continues with letters, digits and `/ . : _ -`, at most 64 characters, so no name can carry a second command. An abbreviation the device accepts (`Gi0/1`) is allowed; the status reads and the configuration lines use the name as supplied, the diagnostics the name the device reported when it reported one. |
| `Actions` | `DiagnoseAndRemediate` | `Diagnose` (read-only evidence, changes nothing), `Remediate`, or both. |
| `DryRun` | `false` | Report the commands remediation would send (`Planned`) and send nothing. No hold-down is waited. |
| `HoldDown` | 30 s | One wait per interface, before its first bounce, for the interface to recover by itself. Zero skips it. |
| `BounceDelay` | 5 s | Wait between the shutdown and the no shutdown of one bounce. |
| `MaxBounceAttempts` | 1 | Bounces per interface in one run, 1 to 3. |
| `RecoveryTimeout`, `RecoveryInterval` | 60 s, 5 s | How long, and how often (constant interval), the interface is read while it is expected to come up. Both positive. |
| `StabilizationPeriod` | 30 s | How long an interface that came up must stay up before the bounce counts as a fix. Zero skips the check. |
| `AllowPatterns`, `DenyPatterns` | `null` | Regular expressions an interface name must match (allow) or must not match (deny) for remediation. Diagnosis ignores them. |
| `UseBuiltInDenyList` | `true` | Applies the built-in deny list and the platform's own management-interface patterns. |
| `AllowSharedCandidateCommit` | `false` | The opt-in for a platform whose candidate configuration is shared between sessions (Junos). |
| `Retry` | the default policy | Retry policy of the read-only steps (detection, the profile read, the status batch, the diagnostics, the re-reads) and of the child pushes. |

`PortDownInputV2.GetInstanceId()` returns a deterministic `nt-port:<device name>:<16 hex characters>`. The hash is taken
over the service key of the target, `Actions`, `DryRun` and the interface names, trimmed and in upper case, in sorted
order, so the id is the same for the same target name, those three values and interface set, whatever the order or letter
case of the interface names (abbreviations are not expanded). It throws `InvalidOperationException` when `Interfaces` is
`null`. A caller can use it as the instance id to avoid a second run while one is in flight; the orchestration does not do
that by itself.

`PortDownResultV2` carries `DeviceName`, `Outcome` (`DeviceOutcome`), `DeviceType` and `DeviceTypeDetected`,
`Unsupported`, `ErrorCode`/`Error` for a device-level failure, and `Interfaces`: one `PortDownInterfaceResultV2` per
input name, in input order, with `Interface`, `DeviceInterface` (the name the device reports), `InitialState` and
`FinalState` (`PortState`: `Unknown`, `Up`, `OperDown`, `AdminDown`, `ErrDisabled`, `NotFound`), `Outcome`
(`PortDownOutcome`), `BounceAttempts`, `RequiresOperator`, `PlannedCommands`, `Diagnostics` (the results of the
read-only commands, `null` when diagnosis did not run, empty when the diagnostic batch itself failed) and
`ErrorCode`/`Error` (bounded, never device output). The device is `Failed` when the detection of its type could not
connect or failed, the profile read failed (or returned data the orchestration cannot compile, which is `Unsupported`),
the device could not be reached, or the first status batch failed; it is `Succeeded` with `Unsupported = true` and no
interface entries when the platform of the resolved type has no profile (the terminal-server family, `generic`,
`cisco_ioswlc` and any type no driver of the worker's registry describes; no session is opened for a type that was
named, and a detection that matches no type ends the same way, without a profile read). `PortDownOutcome` has 16 members (`Unverifiable` to `Duplicate`);
the table of their meanings and of `RequiresOperator` is in the [Workflow
section](../12-workflows.md#127-port-down-diagnosis-and-remediation-portdown).

**What is specific to the Durable Task version.**

- **Calls and clients.** `Device/Detect`, `Port/Profile`, the status batch (one `Command/SendBatch`, `StopOnError =
  false`), every single status read and the diagnostics go through the retrying client built from `Retry`; the configuration steps run
  in the child `NetTiller/Config/Push` orchestrations, which receive the same `Retry`. A diagnostics batch that raises
  leaves `Diagnostics` empty; a status read that raises is `Unknown`.
- **The profile read.** Once the device type is known (the target's own, or the detected one, which every later request
  then names), the orchestration calls `Port/Profile` **once**, before anything is read from the device, and compiles the
  data it returned on every run (`PortPlatformProfile.TryCreate`: the command templates become functions of the interface
  name, every pattern is checked and the name pattern is compiled with the linear-time engine, anchored at every line,
  with the invariant culture and no match timeout). A `null` profile ends the device `Unsupported`; an activity that
  faults ends it `Failed` with the code of the failure (a refusal of the override policy, a driver factory that throws);
  data the orchestration cannot compile (a pattern the linear-time engine rejects, no status command) ends it `Failed`
  with the code `Unsupported`, and nothing is read from or sent to the device after the profile read in any of the three cases. A detection that
  matched no type has no platform to ask about, so no profile is read. The result is recorded in the history like any
  other, so a replay is served the profile the run started with and never asks again, even when a later release of the
  driver changes its profile. The pushes of a bounce use the flags of the recorded profile (`CommitAfter`,
  `SharedCandidate`).
- **The bounce.** Two child `Config/Push` runs ([The push flow](#the-push-flow-o6)), each with `BackupBeforeChange =
  false`, `CaptureAfterChange = false`, `SaveMode = None`, `CommitAfter` set when the profile has a commit model, and
  the verification window taken from `RecoveryTimeout` and `RecoveryInterval` (the verification keeps the
  `ConfigVerifyV2` defaults of 1.5 and 30 s for its backoff). The first sends the shutdown lines; its guard skips the
  push when the admin-down patterns already match, its verification requires them, and its rollback lines are the
  no-shutdown lines. After `BounceDelay` (a durable timer) the second sends the no-shutdown lines; its guard skips it
  when the interface is already up, and its verification forbids the admin-down patterns. The orchestration then reads
  the interface every `RecoveryInterval` until it is `Up` or `RecoveryTimeout` has passed, waits `StabilizationPeriod`
  and reads once more. A child that faults is read as an `Unknown` push. The child instance id is the parent's id plus
  `_` and a new GUID (the GUID alone when the parent's id is longer than 220 characters).
- **What goes wrong in a bounce** ends as follows: the shutdown guard matches (the interface is already shut down):
  `SkippedAdminDown`, left as found, `RequiresOperator`; the shutdown push is not `Applied`: `RemediationFailed` (and
  `RequiresOperator` when the push may have left the device changed: `PortDownPolicy.RequiresOperatorAfter` is true for
  an `Unknown` push and for a `Failed` one with `PartiallyApplied` or `ChangeApplied`); the no-shutdown push ends
  `Unknown`: the interface is read once, nothing more is sent, and the result is `LeftShutdown`; the no-shutdown push
  fails otherwise: the interface is read, `Up` or `OperDown` goes on to the recovery poll, `AdminDown` gets **one**
  guarded retry of the no shutdown, anything else (or a second failure) is `LeftShutdown`; the interface is not up when
  the recovery window ends: the next attempt (a new shutdown), until `MaxBounceAttempts`, then `StillDown`
  (`Unverifiable` when the last read cannot be classified); it is up but down again after the stabilization period:
  `Flapping`.
- **The pushes are not saved** (`SaveMode = None`), so on a platform without a commit model a `LeftShutdown` is a
  shutdown in the **running** configuration only, and the startup configuration still has the interface up (RouterOS keeps
  no separate startup configuration, so there is nothing to compare with).
- **Device type detection.** When `Target.DeviceType` is empty, the orchestration detects it once (the detection request
  names no type) and, from then on, **every** request names the detected type: the profile read, the status batch, the diagnostics, each
  re-read and the target of both child pushes. The profile and the driver therefore always agree; a credential domain
  that configures no device type works, and one that configures a different type is not run with a driver the profile
  did not choose. A type the caller supplied is sent exactly as supplied. Both depend on the worker honouring a
  per-request device type: with `AllowRequestConnectionOverride = false` ([Request-override
  policy](activities.md#request-override-policy)), a detected type that differs from the configured one is refused at the profile
  read and the device ends `Failed`. Detection returns a registered device type ([Device type
  detection](../04b-parsing.md#45-device-type-detection)); a platform that detection does not return as such (an IOS XE
  device is `cisco_ios`) is reached through the type the caller names. A name with a protocol suffix
  is no device type: it has no driver and no profile, so the device ends as an
  unsupported device.
- **Platform coverage.** The profile of a platform is an extension of its descriptor (a `PortStateProfile` under the key
  `port-state`, [the profiles package](../02-projects-and-packages.md#the-profiles-package)). Each vendor driver package puts the profile
  of its platform on the platform description, so a profile exists exactly while its driver is registered; the profiles
  package holds no table of platforms. The orchestration reads it through the `Port/Profile` activity from the driver
  registry of the **worker** that runs the activities, so a platform that a host or a package registered takes part
  exactly like one of a vendor package. `registry.GetPortStateProfile(deviceType)` finds the profile of a device type:
  the device type is a registered key (a name with a protocol suffix names no platform and has none), an alias shares the
  profile of its platform, and a device type that the profile excludes (`PortStateProfile.ExceptDeviceTypes`:
  `cisco_ioswlc`) has none. A registry with the generic driver and every vendor driver has 24 device-type keys, and 20
  of them have a profile, of 15 platforms; VRPv8 takes the profile of VRP, so 14 distinct profiles are in use:
  `cisco_ios`/`cisco_xe`, `cisco_nxos`, `cisco_xr`, `cisco_asa`, `arista_eos`, `juniper`/`juniper_junos`,
  `huawei`/`huawei_vrp`/`huawei_vrpv8`, `vyos`/`vyatta_vyos`/`brocade_vyos`, `linux`, `frr`, `nokia_srl`,
  `mikrotik_routeros`, `paloalto_panos` and `fortinet`. PAN-OS and Fortinet
  have no state patterns, so every non-empty status output is `Unknown` and they stay diagnose-only. Any other device
  type (the terminal-server family, `generic`, `cisco_ioswlc`, a type no driver of the worker describes) has no profile
  and ends the device `Unsupported` without inspecting an interface. The commands, the patterns and the guardrails per
  profile are in the Workflow section. The orchestration builds the compiled profile from the recorded data on every run
  and caches nothing between runs; what that costs is measured in the Workflow section, and the cost is paid again
  whenever the body is replayed. The profiles of the vendor platforms are pinned by `PortPlatformCatalogTests` (reader
  of the profiles package, activity mapper, recorded data, compiled profile; in `test/nettiller/DTFx/Planning`, over a
  registry with every vendor driver) and by the tests of the vendor driver packages (`test/nettiller/Drivers`).
- **A platform that `Port/Down` should handle.** Give it a `PortStateProfile`: either put it on the descriptor of the
  driver (`descriptor.WithExtension(profile)`), or attach it from a package with `drivers.AddPortStateProfile(platform,
  profile)` inside `ConfigureDrivers`. A second, different profile is a start-up problem there, and a vendor platform
  holds one on its descriptor, so change such a profile with `UpdatePortStateProfile` (an attached profile wins over the
  entry of the descriptor). Register the driver with
  the worker that runs the activities (`ConfigureDrivers`, [section
  14.3](../14-adding-a-platform.md#143-adding-a-platform-from-a-host-application)); the orchestration and the activities do not
  change. The registry the activity reads is the worker's own, so the worker has to know the platform: a device type
  that it does not know ends the device `Unsupported`, and a host that registers the driver on a different worker than
  the one that runs the activities gets the same answer.
- **Where the patterns come from.** The wording of four platforms is verified against captured sessions: FRR 10.7.1,
  Nokia SR Linux 26.7.2, VyOS 2026.03 and RouterOS 7.23.8 (`FrrVtyshCaptures` and `MikroTikCaptures` in
  `NetTiller.TestKit`, `SrLinuxCaptures`, `VyosInterfaceCaptures` and `MikroTikInterfaceCaptures` in
  `test/nettiller/DTFx/Planning`), replayed by the classifier and orchestration tests (an up port, a peer-down port, an
  administratively down port, a missing port, and the line ends of the wire as well as plain line feeds). The FRR and SR
  Linux patterns are written from those captures; the VyOS and Linux patterns read the flag list of `ip link`, which the
  VyOS capture and the kernel-backed tier confirm; the RouterOS patterns read the flags between the item number and
  `name=` in the terse listing of one interface, and a missing interface is the empty reply (`EmptyReplyIsNotFound`, a
  member of `PortProfileV2`: the classifier reads empty output as `NotFound` for such a profile and as `Unknown` for every
  other, and output cut at the limit as `Unknown` for all). No live class runs the orchestration against a RouterOS node. Every other profile (Cisco, Arista,
  Junos, Huawei) follows the platform's documented wording and is authored text, and PAN-OS and Fortinet are
  diagnose-only because their commands were never verified against a device ([Known limitations](#known-limitations)).
  The simulated port-down matrices of the integration project ([Testing](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/dtfx-testing.md#testing)) run the real orchestration,
  activities and drivers against devices whose text is ours: they prove the flow, the drivers, the policy and the commit
  handling per vendor, not that a pattern matches what a real device prints.

### The planners

The branching of the push, the fleet loop, the input checks and the port-down orchestration lives in pure types under
`Planning/` (namespace `GoldBull.NetTiller.DTFx.Planning`, all `internal`) that take values and return decisions, with no
clock, no activity client and no engine. An orchestration body only runs the step a decision names, classifies what
happened and asks again, so each rule is unit-tested without a device or a replay. They are copies of the planners of
`NetTiller.Workflow` ([planners](../12-workflows.md#129-the-planners-and-the-fleet-loop)), which the two layers cannot share;
only the name of the input validation class differs (`OrchestrationInputValidation` here).

| Type (`src/nettiller/DTFx/Planning`) | Decides | Tests (`test/nettiller/DTFx/Planning`) |
|---|---|---|
| `ConfigPushPolicy` with `ConfigPushPlan`, `ConfigPushPhase`, `ConfigPushStepKind`, `ConfigPushStepResult`, `ConfigPushDecision` | The next step of a push and how it ends, from the results of the steps that ran ([The push flow](#the-push-flow-o6), [Commit-model flow](#commit-model-flow-and-reconcile-outcomes)) | `ConfigPushPolicyTests`, `ConfigPushPolicyCommitTests` |
| `FleetWavePlanner`, `FleetWave` | The next wave: the canaries one at a time, then regular waves; whether a wave is preceded by the pause | `FleetWavePlannerTests` |
| `FailureBudget` | Whether the failed share of the whole fleet exceeds the budget; the abort sentence | `FailureBudgetTests` |
| `FleetSummary` | Start or resume the summary, append a wave, abort (bounded reason, `NotAttempted`), complete | `FleetSummaryTests` |
| `BackoffSchedule` | The delay after attempt N (initial delay times the coefficient, rounded to milliseconds, capped at the maximum, no jitter) and the delay cut to a deadline | `BackoffScheduleTests` |
| `PatternEvaluator` with `PatternVerdict`, `GuardVerdict` | The verdict of a verification or a guard over the output, the fail-closed rule for a cut output, and the validity of a pattern | `PatternEvaluatorTests`, `PatternEvaluatorCutOutputTests` |
| `OrchestrationInputValidation`, `FleetInputValidation`, `PortDownInputValidation`, `ValidationProblems` | The input checks ([Input checks](#input-checks)) | `OrchestrationInputValidationTests`, `FleetInputValidationTests`, `FleetInputValidationCommitTests`, `PortDownInputValidationTests` |
| `PortDownPolicy` | The guardrails, the rendered shutdown and no-shutdown lines, the operator signal after a push | `PortDownPolicyTests` |
| `PortPlatformProfile` | The compiled form of the `PortProfileV2` data that the `Port/Profile` activity returns ([The port-down orchestration](#the-port-down-orchestration-o8)): the command templates as functions of the interface name, the name expression, the refusal of data that cannot be compiled | `PortPlatformProfileTests`, `PortPlatformCatalogTests` (the profiles of the 15 vendor platforms that have one, read with `GetPortStateProfile` from a registry with every vendor driver) |
| `PortStateClassifier` | The state of an interface from its status output | `PortStateClassifierTests`, `PortStateClassifierUnknownTests`, `PortStateClassifierVyosTests`, `PortStateClassifierMikroTikTests` |

The fleet orchestrations share one loop, `FleetExecutor` (in `Orchestrations/`), driven by the planners: resume or start
the `FleetSummaryV2`; ask `FleetWavePlanner` for the next wave; when the execution has processed `ContinueAsNewEvery`
devices, call `ContinueAsNew` with the summary as `Progress` and return; wait `PauseBetweenWaves` before a regular wave
that is not the first of the run; start the wave's children together and await them all; append their entries; stop when
a canary failed; stop when `FailureBudget` is exceeded; otherwise take the next wave, and complete when none is left.
The per-device work is a delegate that starts a child orchestration and always returns an entry, so a failed device
never faults the fleet. `NetTillerOrchestrationSupport` (in `Orchestrations/`) holds the shared helpers: the activity
clients and the retry options of the table in [Catalogue](#catalogue), the failure reading, the 512-character bound on
stored messages, and the call that throws the input checks.

## Testing

Contributor material, moved to [docs/dev/nettiller/dtfx-testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/dtfx-testing.md#testing).

## Known limitations

The limits below belong to the activities of [Activity catalogue](activities.md#activity-catalogue) and the orchestrations of [The
push flow](#the-push-flow-o6); the reference there is authoritative.

- **Configuration lines are cleartext in orchestration history.** `ConfigChangeV2.Commands` and `RollbackCommands` are
  stored in the orchestration input and the activity request. Never put a secret in a command ([Secrets and output
  hygiene](governance-and-telemetry.md#secrets-and-output-hygiene), [Security model](../09-security-model.md#9-security-model)).
- **A change activity is never retried by an orchestration.** A timeout or a lost connection during `Config/Send` can
  leave a partial change. A connection that closes after a line was written fails the activity as
  `ConnectionLostAfterChange` or `ReadIncomplete` (neither retriable) with the partial token, no rollback takes effect,
  and the orchestration does not repeat it. The result says so with `PartiallyApplied`; read the device (`BeforeSha256` is the reference) before sending again ([The push
  flow](#the-push-flow-o6)).
- **Rollback lines are sent whole.** The count of lines the device holds only decides whether the rollback runs. The
  rollback lines are never trimmed to it, so they must be safe to run when only a prefix of the change is on the device
  ([Config/Send](activities.md#configsend)).
- **A skip after a cut guard output cannot say whose change it is.** When the guard output was cut by the output limit,
  the applying activity's own guard decides, and its skip ends the push as `AlreadyApplied` without verification or
  save. Equal `BeforeSha256` and `AfterSha256` mean the change was there before the push. Different hashes mean the
  device changed meanwhile (an earlier delivery of the activity, or anyone else), so read it and save it if it should
  persist.
- **`Fleet/Backup` never returns text.** `FleetBackupInputV2` has no `IncludeText`, its child backups are started
  without it, and the fleet result carries hashes and a changed flag per device. The redaction of backup text can be
  observed only through a single `Config/Backup` with `IncludeText`.
- **The hashes are plain SHA-256.** The keyed hash (`ConfigRetrievalOptions.KeyedHash`) is a Core option that no V2
  request carries.
- **Concurrent rollouts that include one device are not serialized** by the orchestrations (a duplicate name inside one
  input is refused), and the device limit is kept by the lease coordinator of the container, shared by its credential
  domains. By default that coordinator counts in process, so two workers do not share it. A host can keep the leases in
  a store (`UseLeaseStore`), which workers that reach the same store share; the only store of the product is the
  in-memory one, local to one process, so a limit across processes needs a store of the host's own that keeps the
  contract of `IDeviceLeaseStore` ([Governance](governance-and-telemetry.md#governance), [Transport, sessions and
  leases](../15-known-limitations.md#152-transport-sessions-and-leases)).
- **A fleet entry does not carry the uncertain state.** `FleetDeviceEntryV2` has an outcome, a failed flag, an error
  code, the hashes and a changed flag; a child push that ended `Failed` and `PartiallyApplied` is a failed entry like a
  clean failure, and its advice is in the result of that child only.
- **The scrubber knows the secrets of the options only.** Credentials that a credential provider supplies per device,
  and the content of a key file that an option names by path, are protected by Core's own scrubbing only. Supply such
  secrets as option values where the worker must not rely on that ([Secrets and output
  hygiene](governance-and-telemetry.md#secrets-and-output-hygiene)).
- **Port/Down reads its profile from the worker that runs the activities.** The profiles of the vendor drivers that the
  worker added, and of a platform that a host or a package registers or attaches one to, are served by
  `registry.GetPortStateProfile`; a
  platform takes part in Port/Down once the worker registers its driver, and a worker that does not know the platform
  ends the device `Unsupported` ([The port-down orchestration](#the-port-down-orchestration-o8)). The profile is
  recorded in the history of each run: a driver that changes its profile does not change a run in flight. `Port/Down`
  stays `V2` and gains the `Port/Profile` activity in its history, so an instance that started before the upgrade cannot be
  replayed correctly by the new code (its recorded history lacks the activity the new body schedules first): let running
  `Port/Down` instances finish on the earlier worker (or terminate them) before the new version takes over.
- **The port-down profiles follow documented conventions.** Only `frr`, `nokia_srl`, `vyos` and `mikrotik_routeros` are checked against
  captured sessions (a lab runs the first three; no lab runs RouterOS); the status commands and wordings of the Cisco, Arista, Junos and Huawei profiles are not captures,
  and PAN-OS and Fortinet are diagnose-only because their link-state commands were not verified against a device ([The
  port-down orchestration](#the-port-down-orchestration-o8)).
- **The command policy does not judge the batch and push activities.** `Command/SendBatch` and `Config/Send` run inside
  `ExecuteAsync`, which no policy sees. Their text is judged by a session write gate (the packaged deny lists and policy
  engine register one), within these limits ([Governance](governance-and-telemetry.md#governance)):
  - a batch is not judged as a whole: the commands before a denied one have run;
  - a download, the probe, the detection, the default configuration read, the text that the engine writes by itself and
    the commands that carry out a transfer are not asked about, and the deny lists judge neither an upload nor a commit
    comment;
  - a text rule is not authorization: a device accepts abbreviations and aliases that a rule may not expect;
  - the commands of `Command/SendBatch` and `Config/Send`, `ConfigChangeV2.Commands` and `RollbackCommands` stay in the
    orchestration input and history in cleartext: a denial or an audit record does not remove them (the hash chain holds
    no command text, the history does);
  - a session built by hand is governed only if its author sets `DeviceConnectionOptions.WriteGate`;
  - the deny list of most platforms is a draft marked unverified
    ([dangerous command lists](../04d-governance-packages.md#417-dangerous-command-lists)).
- **A lockout is `AuthFailed` to an orchestration.** The kind `LockoutGuard` reaches a result only through
  `Device/Detect`; a raised failure carries the code alone, and `Connection/Test` reports `AuthenticationFailed`, so a
  refusal of a guard cannot be told from a refusal of the device by the code ([Failure taxonomy](activities.md#failure-taxonomy)).
- **The activities cannot plan.** The dry run of Core is not carried by any request, so no activity can report what it
  would send without sending it; the dry run of `Port/Down` is the orchestration's own.
- **The orchestrations emit no telemetry,** by design: the activities do. Core logs a failure it throws at Debug; the
  Warning comes from the activity layer ([Telemetry](governance-and-telemetry.md#telemetry)). The activity instruments have no description, and
  their `device.type` keeps the case as written ([Activity instruments](governance-and-telemetry.md#activity-instruments)).
