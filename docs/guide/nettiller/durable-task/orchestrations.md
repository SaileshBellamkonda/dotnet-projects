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

The same flows exist as workflows in `NetTiller.Workflow` ([Workflows](../12a-catalogue-replay-and-push-flow.md#12-workflows)). The two layers
never reference each other (the isolation rule, `docs/dev/dtfx/internals.md`), so each has its own DTOs, planners and
bodies, and the bodies differ only in the engine API they call. Where a flow behaves the same in both, this guide
describes what is specific to the Durable Task version and links to the workflow section for the rest. The engine, the
replay rules and the way an orchestration is written and registered are in [the DTFx guide](../../dtfx/index.md) and
[the DTFx authoring guide](../../dtfx/authoring.md).

An orchestration does not fault on what a device does: a device failure is a value in the result (`Outcome`,
`ErrorCode`), and the instance completes. It faults for an input that is wrong ([Input checks](#input-checks)). A client
starts one with the constants and reads the result with the typeless JSON converter that the activities and
orchestrations use (the `TaskHubClient` is built with it too, see
[the serialization boundary](../../dtfx/authoring.md#2-the-serialization-boundary)):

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
`samples/Web/NetTillerDTFxWorker`, whose scenarios use the labels of
the catalogue below (O2, O3, O4, O6).

**The NETCONF orchestration.** The package `GoldBull.NetTiller.Protocol.NetConf.DTFx` ships `NetConf/ApplyWithVerification`
(`V1`), registered with `AddNetTillerNetConfOrchestrations()` beside `AddNetTillerNetConfActivities()`. Its input
(`NetConfApplyWithVerificationInputV1`) holds the change (`ConfigXml`), and optionally `Connection`, `ExpectedConfigXml`,
`DefaultOperation`, `Validate`, `ConfirmTimeoutSeconds` (120), `IdempotencyKey` and `ServiceKey`. It applies the change with
`NetConf/ApplyConfirmed`, reads the running configuration with `NetConf/GetConfig` (three attempts for a failure that may be
retried), and calls `NetConf/ConfirmCommit` when the data is there or `NetConf/CancelCommit` when it is not. An orchestration
that stops in between leaves a commit that the device reverts at its timeout. The data is compared element by element, so
every element needs a namespace and only `merge` and `create` can be proven: a change that uses `delete`, `remove` or
`replace` names the expected configuration in `ExpectedConfigXml`. An input that cannot be verified fails before anything is
sent. The history holds the change and the persist id.

| `Outcome` | Meaning |
|---|---|
| `Confirmed` | The running configuration showed the change and the commit is confirmed. |
| `NotApplied` | `ApplyConfirmed` failed; `Code` holds its code. After `CommitOutcomeUnknown` a commit may be pending, which the device reverts at its timeout. |
| `Cancelled` | The read-back failed (`Code`) or did not show the change, and the device reverted the commit. |
| `Unresolved` | The confirmation (`Code`) or the cancel (`CancelCode`) failed. Read the device: a commit that is still pending reverts at its timeout. |

### Catalogue

| Label | Constant (`NetTillerDTFxConstants`) | Name (`NetTiller/...`) | Input, output | Purpose |
|---|---|---|---|---|
| O1 | `ORCH_DEVICE_WAIT_*` | `Device/WaitUntilReachable` | `DeviceWaitInputV2(Target)` with `Timeout` (10 min; zero probes once), `Interval` (10 s), `BackoffCoefficient` (1.5), `MaxInterval` (1 min); `DeviceProbeResultV2` | Probes with `Connection/Test` and waits on durable timers between probes until the device is connected, the failure is not retriable (authentication, host key) or `Timeout` has passed: the last wait is cut to the time that is left, then one final probe runs. Returns the last probe with `Duration` set. A probe that the activity raised becomes a failed probe built from the failure: its code, the bounded message and `IsRetriable`, with `FailureKind` left `null` (a refused Telnet device type is a raised `[NT:Unsupported]`, so the probe has that code and `IsRetriable = false`, and the wait ends at the first probe); a failure raised without a code of the activity is waited on until the deadline. A refused or reset connection is `ConnectFailed`, which is retriable, so the loop keeps polling. |
| O2 | `ORCH_DEVICE_RUN_*` | `Device/RunCommands` | `DeviceRunInputV2(Target, Spec)` with `Retry`; `DeviceRunResultV2(DeviceName, Outcome)` with `ErrorCode`, `Error`, `Commands` | One `Command/SendBatch` under the input's retry policy; with the default `Spec.Intent` a failure that the library reports as not retriable after a command was sent is not retried (**Retries** below). `Succeeded` when every command succeeded; otherwise `Failed` with the code of the first failed command and the batch in `Commands`. A raised activity failure is `Failed` with its code and bounded message. |
| O3 | `ORCH_FLEET_RUN_*` | `Fleet/RunCommands` | `FleetRunInputV2(Targets, Spec)`; `FleetResultV2(Summary)` | O2 as a child orchestration per device (fleet mechanics below). Outputs are left out (`SkipOutput` is added to the options) unless `IncludeOutputs`. |
| O4 | `ORCH_CONFIG_BACKUP_*` | `Config/Backup` | `ConfigBackupInputV2(Target)` with `Sources` (`Running`), `PreviousSha256`, `IncludeText`, `KeyedHash` (`false`), `Retry`; `ConfigBackupResultV2` | `Config/Get` per source, in order. `Snapshots` has one entry per source (`Source`, `Sha256`, `Length`, `Truncated`, and `Text` only with `IncludeText`). `Sha256` and `Changed` describe the **first** source: `Changed` is `true` unless `Sha256` equals `PreviousSha256` (ignoring case), so a first backup with no previous hash reports `Changed = true`. A failure of any source ends the backup `Failed` with its code and the snapshots read so far. A device that answers with no text, or with a rejection, fails `Config/Get` as `ConfigRejected` (never retried, [Failure taxonomy](activities-conventions.md#failure-taxonomy)), so an error message is never recorded as a configuration and never changes the hash. |
| O5a | `ORCH_FLEET_BACKUP_*` | `Fleet/Backup` | `FleetBackupInputV2(Targets)` with `Sources`, `IncludeText` (`false`), `KeyedHash` (`false`), `PreviousHashes` (by device name, ignoring case); `FleetResultV2` | O4 per device. An entry holds `BeforeSha256` (the previous hash), `AfterSha256`, `Changed` (`null` for a failed device) and, only with `IncludeText`, `Text` (the redacted text of the first source). With `IncludeText` the list is limited to 25 devices (`MAX_FLEET_TEXT_TARGETS`), because the text of every device is stored in the history and carried through `ContinueAsNew`. |
| O5b | `ORCH_FLEET_SCHEDULED_BACKUP_*` | `Fleet/ScheduledBackup` | `FleetScheduledBackupInputV2(Targets)`: the members of O5a except `Progress`, plus `Interval` (1 day), `MaxIterations` (`null`) and `Iteration`; `FleetResultV2` | A loop: one O5a child, a durable timer of `Interval`, then `ContinueAsNew` carrying the latest hash of every device (a device whose backup failed keeps its earlier hash) and `Iteration + 1`. With `MaxIterations` the run that reaches it returns without waiting again; without it the loop is eternal, so terminate the instance to stop it. A child that faults counts as an aborted run (`AbortReason` "The backup run failed unexpectedly.", every device `NotAttempted`) and the loop continues. `ContinueAsNew` discards the return value of every execution but the last, so read the per-run results from the outputs of the `Fleet/Backup` child instances. |
| O6 | `ORCH_CONFIG_PUSH_*` | `Config/Push` | `ConfigPushInputV2(Target, Change)` with `Retry`; `ConfigPushResultV2` | The safe change of one device ([The push flow](#the-push-flow-o6)). |
| O7 | `ORCH_FLEET_PUSH_*` | `Fleet/Push` | `FleetPushInputV2(Targets, Change)`; `FleetPushResultV2(Summary, CanaryHalted)` | The rolling change: canaries, waves, pauses, failure budget, one O6 child per device ([Fleet push](#fleet-push-o7-canary-waves-budget)). |
| O8 | `ORCH_PORT_DOWN_*` | `Port/Down` | `PortDownInputV2(Target, Interfaces)`; `PortDownResultV2` | Classifies the interfaces of one device, collects diagnostics for those that are not up and, within guardrails, bounces an interface whose link is down, with two child O6 pushes per bounce ([The port-down orchestration](orchestrations-port-down-and-planners.md#the-port-down-orchestration-o8)). |

The labels are the catalogue numbers that the headings of this section use. Every orchestration checks its input first
(`OrchestrationInputValidation`, [Input checks](#input-checks)).

**Common shapes.** The inputs derive `BaseInput` and the results `BaseResult` (`DTFx.Core`); the shared parts are plain
records ([DTO conventions](activities-conventions.md#dto-conventions)).

| Type | Members and defaults |
|---|---|
| `DeviceTargetV2` | `Name` (correlates results; not a metric tag), `Host`, `Port?`, `DeviceType?`, `ServiceKey?` (the credential domain, never a credential), `Site?`, `Role?`, `Tags`, `EnterSequence?` (the Enter key of the device, characters or `CR`, `LF`, `CRLF`; [Enter sequence](../03-options.md#enter-sequence)). Credential-free. |
| `CommandRunSpecV2` | `Commands`; `Options` (`DeviceCommandOptions`, none), `ReadTimeout?`, `ErrorPattern?`, `StopOnError` (`true`), `Intent` (`DeviceCommandIntent`, `MayChange`). |
| `DeviceRetryPolicyV2` | `MaxAttempts` 3, `FirstInterval` 5 s, `BackoffCoefficient` 2.0, `MaxInterval` 1 min. |
| `DeviceOutcome` | `Succeeded`, `Failed`. |
| `FleetSummaryV2` | `Total`, `Devices` (a `FleetDeviceEntryV2` per device that ran), `Succeeded`, `Failed`, `NotAttempted`, `Aborted`, `AbortReason`, `WavesCompleted` (regular waves only; canaries are not counted). |
| `FleetDeviceEntryV2` | `Name`, `Outcome` (the text of the child's outcome), `Failed`, `ErrorCode`, `BeforeSha256`, `AfterSha256`, `Changed`, `Text` (O5 with `IncludeText` only), `KeyedHash` (`true` when the hashes are keyed), `Uncertain` (`true` when a push ended `Unknown`, ended `Failed` with `PartiallyApplied`, or faulted with `CommitOutcomeUnknown` or the partial-change token), `Commands` (O3 with `IncludeOutputs` only). |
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
not retriable carries a non-retriable code ([Failure taxonomy](activities-conventions.md#failure-taxonomy)), and so does a parse that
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
taxonomy](activities-conventions.md#failure-taxonomy)). The reading is the Workflow's ([Reading a
failure](../12b-commit-model-fleet-port-down-and-planners.md#128-reading-a-failure)), with `TaskFailedException` and `SubOrchestrationFailedException` in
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
| Targets | A target has a name and a host. A fleet has at least one target and at most **500** (`MAX_FLEET_TARGETS`; more is one problem and the names are not compared; a backup with `IncludeText` takes at most **25**, `MAX_FLEET_TEXT_TARGETS`), and the names are unique ignoring case (the name travels in the child input). |
| Commands | The command list of a run or change is not empty and has no blank line; rollback commands may be empty but have no blank line; the verification commands are not empty and have no blank line. |
| Durations | No negative duration. No wait, interval, pause, retry interval, timeout or reconcile timeout above 366 days (`MAX_TIMER_DAYS`). Polling and retry intervals are positive and the backoff coefficient is finite and at least 1. A read or commit timeout is not above `int.MaxValue` milliseconds (`MAX_DEVICE_TIMEOUT_MILLISECONDS`). |
| Wait | `Interval` and `MaxInterval` positive; `Timeout` from zero (one probe) to 366 days. |
| Patterns | Guard, expected and forbidden patterns are valid for the linear-time engine ([Replay safety](#replay-safety)); an expected pattern is never `null` (an empty string accepts any output); `ExpectPatterns` itself is present, but may be empty. A guard has a command. |
| Fleet shape | `MaxParallel` or `WaveSize` at least 1, canary count not negative, failure percentage 0 to 100, `ContinueAsNewEvery` at least 1, `PauseBetweenWaves` from zero to 366 days. |
| Retry | `MaxAttempts` at least 1, positive `FirstInterval` and `MaxInterval`, a finite `BackoffCoefficient` of at least 1. |
| Backups | At least one defined `Sources` entry; `PreviousHashes` without two device names that differ only by case; for the scheduled backup, `MaxIterations` `null` or at least 1 and a positive `Interval`. |
| Change | A defined `SaveMode`; `CommitReconcileTimeout` from zero to 366 days; `CommitTimeout` and every `ReadTimeout` within the device bound. |
| Port down | 1 to 48 interfaces with a safe name, bounce and polling numbers, the actions and the allow and deny patterns ([The port-down orchestration](orchestrations-port-down-and-planners.md#the-port-down-orchestration-o8)). |

Carried progress that does not match the targets (another total, or more entries than targets) faults the instance with
an `InvalidOperationException`.

### Replay safety

An orchestration body is re-executed from the start on every replay and must take the same decisions every time. The
rules themselves (the clock, identifiers, no I/O, no logging, `ConfigureAwait(true)`, linear-time regular expressions,
never retry a call that changes state) are in [the replay rules](../../dtfx/authoring.md#6-replay-rules); this section is how the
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
  reason ([Failure taxonomy](activities-conventions.md#failure-taxonomy)).
- The version is the contract for instances in flight. A change in the behaviour of an orchestration after a release is
  a new `Version`, with the earlier one still registered while instances run; every orchestration of this release is
  `V2` (`OrchestrationCatalogTests` pins the names and versions).
- The orchestration tests replay every finished history (Testing, `docs/dev/nettiller/dtfx-testing.md`), so a body that decides differently on a
  replay fails there as well.

### The push flow (O6)

`Config/Push` changes one device safely: guard, backup, apply, verify, rollback on failure, save on success. The
device-side semantics are those of the Workflow's `Config/Push` ([the push
flow](../12a-catalogue-replay-and-push-flow.md#123-the-push-flow-configpush)): the guard and its cut-output rule, the three rollback states of a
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

The decisions are a pure function of step results (`ConfigPushPolicy`, [The planners](orchestrations-port-down-and-planners.md#the-planners), unit-tested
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
   applied ([Known limitations](orchestrations-port-down-and-planners.md#known-limitations)); with a backup and `CaptureAfterChange`, equal `BeforeSha256` and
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
taxonomy](activities-conventions.md#failure-taxonomy)), never from text. `RolledBack` ends the push `RolledBack` (the code of the failure,
`ConfigRejected` for a rejection; `RollbackAttempted = true`, `ChangeApplied = false`). `NotNeeded` ends it `Failed`
with the code, flagged `PartiallyApplied` only by the partial token (a raised failure) or by the line counts (a returned
rejection): the worker reports `LinesSent` and, when it knows what the device still holds, `RetainedLineCount` (`0`
clears the flag, a positive count sets it, an unknown count falls back to `LinesSent`, where anything but exactly one
line sent counts as "earlier lines may be there"). `Unknown`, and a failure that carries **no code of the activity**
(the worker was lost, so nothing says what the device holds), end it `Failed` with `PartiallyApplied = true`. The most
cautious reading wins: `NotNeeded` never clears the partial token or the counts, an `Unknown` rollback beats the older
`RolledBack` flag of a result, and a `RolledBack` report is believed whatever the counts say. The table of the cases is
in [the Workflow section](../12a-catalogue-replay-and-push-flow.md#123-the-push-flow-configpush); the private-candidate platforms (IOS-XR, VyOS,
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
already committed). On Junos and PAN-OS the driver discards a failed apply only after a rejected line, a line the write
gate refuses or a refused commit, and only where its automatic rollback applies; otherwise the lines may stay pending and
the outcome is unknown. The rollback lines of the change are never sent for an apply that fails before its commit is
known to have succeeded; they are sent and committed only after a commit that succeeded. An apply that fails after a
`commit` line in the middle of its lines rolls back nothing. That part stays live and the outcome is unknown
([section 8.5](../08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). That commit activates
whatever else is pending in the shared candidate.
Without `CommitAfter`, a push to a platform that has a commit model fails the commit-safety rule of
the activity with `[NT:ConfigRejected]`, before any connection ([Config/Send](activities.md#configsend); the platforms are in [Commit
and save modes](#configchangev2-commit-and-save-modes-per-platform)). The flow is the Workflow's ([commit-model
flow](../12b-commit-model-fleet-port-down-and-planners.md#124-commit-model-flow-and-reconcile-outcomes)); the read-back is the policy phases `ReconcileApply`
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
instance ids are not used ([Known limitations](orchestrations-port-down-and-planners.md#known-limitations)). The flow is the Workflow's ([fleet
push](../12b-commit-model-fleet-port-down-and-planners.md#125-fleet-push-canary-waves-budget)); starting one looks like this:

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
modes](../12b-commit-model-fleet-port-down-and-planners.md#126-configchangev2-commit-and-save-modes-per-platform)). In the Durable Task version:

- A `CommitAfter` that the platform cannot honour (`true` on a platform with no commit model) fails the `Config/Send`
  activity with `[NT:Unsupported]`, and a change without `CommitAfter` on a platform that requires one fails with
  `[NT:ConfigRejected]`, both before any connection ([Config/Send](activities.md#configsend)); the push ends `Failed` with that code.
- A configuration push to a device type whose driver has no configuration command also needs `BackupBeforeChange =
  false`, or the backup step fails `Unsupported` and ends the push.
- A `linux` push has no default error pattern to fall back on, so it is refused as `[NT:Unsupported]` before a line is sent
  unless the change has an `ErrorPattern` or sets `NoDefaultErrorPattern`. With the opt-out and no `Verify`, a write the
  shell refuses (`echo v1 > /path` onto a directory) is reported `Applied`, so add a verification command. For `linux` and `generic` set
  `BackupBeforeChange` and `CaptureAfterChange` to `false` unless a `RunningConfigCommand` is registered ([Linux, sudo
  and `RunningConfigCommand`](../07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)).
- With `SaveIfSupported` the orchestration still calls `Config/Save`, which fails as `[NT:Unsupported]` (the activity
  logs it once as a Warning) before the result records `SaveUnsupported = true`; the outcome stays `Applied`.

### The port-down orchestration (O8)

Moved to [NetTiller on DTFx: the port-down orchestration, planners and limits](orchestrations-port-down-and-planners.md#the-port-down-orchestration-o8).

### The planners

Moved to [NetTiller on DTFx: the port-down orchestration, planners and limits](orchestrations-port-down-and-planners.md#the-planners).

## Testing

Moved to [NetTiller on DTFx: the port-down orchestration, planners and limits](orchestrations-port-down-and-planners.md#testing).

## Known limitations

Moved to [NetTiller on DTFx: the port-down orchestration, planners and limits](orchestrations-port-down-and-planners.md#known-limitations).

## Compliance scans

The compliance package adds the orchestrations `ManagementCompliance/DeviceScan`, `FleetScan` and `FleetScheduledScan`
([section 22.5](../21-archive-and-compliance.md#225-scan-on-an-engine)).
