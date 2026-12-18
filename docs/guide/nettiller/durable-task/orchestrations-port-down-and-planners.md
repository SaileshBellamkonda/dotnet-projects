# NetTiller — NetTiller on DTFx: the port-down orchestration, planners and limits

### The port-down orchestration (O8)

`NetTiller/Port/Down` (`NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME`, `V2`; input `PortDownInputV2`, result
`PortDownResultV2`) reads the interfaces of **one** device, classifies each of them, collects read-only evidence for
those that are not up and, inside strict guardrails, bounces an interface whose link is down (shutdown, wait, no
shutdown, wait for it to come up, watch that it stays up). It follows the replay rules of [Replay
safety](orchestrations.md#replay-safety), and like the others it faults only for input that is wrong (an `ArgumentException` that lists
every problem, before any activity runs); everything the device does is a value in the result. Interfaces are processed
**one at a time** (a device holds one session by default). The order of events, the outcomes, the bounce, the
guardrails and the patterns that read the status output are the Workflow's ([Port-down diagnosis and
remediation](../12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)): the planners are separate copies of the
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
the device could not be reached, or the first status batch failed. It is `Succeeded` with `Unsupported = true` and no
interface entries when the platform of the resolved type has no profile (the terminal-server family, `generic`,
`cisco_ioswlc` and any type no driver of the worker's registry describes; no session is opened for a type that was
named, and a detection that matches no type ends the same way, without a profile read). `PortDownOutcome` has 16 members (`Unverifiable` to `Duplicate`);
the table of their meanings and of `RequiresOperator` is in the [Workflow
section](../12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown).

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
- **The bounce.** Two child `Config/Push` runs ([The push flow](orchestrations.md#the-push-flow-o6)), each with `BackupBeforeChange =
  false`, `CaptureAfterChange = false`, `SaveMode = None`, `CommitAfter` set when the profile has a commit model, and
  the verification window taken from `RecoveryTimeout` and `RecoveryInterval` (the verification keeps the
  `ConfigVerifyV2` defaults of 1.5 and 30 s for its backoff). The first sends the shutdown lines; its guard skips the
  push when the admin-down patterns already match, its verification requires them, and its rollback lines are the
  no-shutdown lines. After `BounceDelay` (a durable timer) the second sends the no-shutdown lines; its guard skips it
  when the interface is already up, and its verification forbids the admin-down patterns. The orchestration then reads
  the interface every `RecoveryInterval` until it is `Up` or `RecoveryTimeout` has passed, waits `StabilizationPeriod`
  and reads once more. A child that faults is read as an `Unknown` push. The child instance id is the parent's id plus
  `_` and a new GUID (the GUID alone when the parent's id is longer than 220 characters).
- **What goes wrong in a bounce** ends as follows.
  - The shutdown guard matches (the interface is already shut down): `SkippedAdminDown`, left as found,
    `RequiresOperator`.
  - The shutdown push is not `Applied`: `RemediationFailed`, and `RequiresOperator` when the push may have left the
    device changed (`PortDownPolicy.RequiresOperatorAfter` is true for an `Unknown` push and for a `Failed` one with
    `PartiallyApplied` or `ChangeApplied`).
  - The no-shutdown push ends `Unknown`: the interface is read once, nothing more is sent, and the result is
    `LeftShutdown`.
  - The no-shutdown push fails otherwise: the interface is read. `Up` or `OperDown` goes on to the recovery poll,
    `AdminDown` gets **one** guarded retry of the no shutdown, and anything else (or a second failure) is
    `LeftShutdown`.
  - The interface is not up when the recovery window ends: the next attempt (a new shutdown) follows, until
    `MaxBounceAttempts`, then `StillDown` (`Unverifiable` when the last read cannot be classified).
  - It is up but down again after the stabilization period: `Flapping`.
- **The pushes are not saved** (`SaveMode = None`), so on a platform without a commit model a `LeftShutdown` is a
  shutdown in the **running** configuration only, and the startup configuration still has the interface up (RouterOS keeps
  no separate startup configuration, so there is nothing to compare with).
- **Device type detection.** When `Target.DeviceType` is empty, the orchestration detects it once (the detection request
  names no type) and, from then on, **every** request names the detected type: the profile read, the status batch, the diagnostics, each
  re-read and the target of both child pushes. The profile and the driver therefore always agree; a credential domain
  that configures no device type works, and one that configures a different type is not run with a driver the profile
  did not choose. A type the caller supplied is sent exactly as supplied. Both depend on the worker honouring a
  per-request device type: with `AllowRequestConnectionOverride = false` ([Request-override
  policy](activities-conventions.md#request-override-policy)), a detected type that differs from the configured one is refused at the profile
  read and the device ends `Failed`. Detection returns a registered device type ([Device type
  detection](../04d-structured-chain-and-detection.md#45-device-type-detection)); a platform that detection does not return as such (an IOS XE
  device is `cisco_ios`) is reached through the type the caller names. A name with a protocol suffix
  is no device type: it has no driver and no profile, so the device ends as an
  unsupported device.
- **Platform coverage.** The profile of a platform is an extension of its descriptor (a `PortStateProfile` under the key
  `port-state`, [the profiles package](../02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)). Each vendor driver package puts the profile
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
  The simulated port-down matrices of the integration project (Testing, `docs/dev/nettiller/dtfx-testing.md`) run the real orchestration,
  activities and drivers against devices whose text is ours: they prove the flow, the drivers, the policy and the commit
  handling per vendor, not that a pattern matches what a real device prints.

### The planners

The branching of the push, the fleet loop, the input checks and the port-down orchestration lives in pure types under
`Planning/` (namespace `GoldBull.NetTiller.DTFx.Planning`, all `internal`) that take values and return decisions, with no
clock, no activity client and no engine. An orchestration body only runs the step a decision names, classifies what
happened and asks again, so each rule is unit-tested without a device or a replay. They are copies of the planners of
`NetTiller.Workflow` ([planners](../12b-commit-model-fleet-port-down-and-planners.md#129-the-planners-and-the-fleet-loop)), which the two layers cannot share;
only the name of the input validation class differs (`OrchestrationInputValidation` here).

| Type (`src/nettiller/DTFx/Planning`) | Decides | Tests (`test/nettiller/DTFx/Planning`) |
|---|---|---|
| `ConfigPushPolicy` with `ConfigPushPlan`, `ConfigPushPhase`, `ConfigPushStepKind`, `ConfigPushStepResult`, `ConfigPushDecision` | The next step of a push and how it ends, from the results of the steps that ran ([The push flow](orchestrations.md#the-push-flow-o6), [Commit-model flow](orchestrations.md#commit-model-flow-and-reconcile-outcomes)) | `ConfigPushPolicyTests`, `ConfigPushPolicyCommitTests` |
| `FleetWavePlanner`, `FleetWave` | The next wave: the canaries one at a time, then regular waves; whether a wave is preceded by the pause | `FleetWavePlannerTests` |
| `FailureBudget` | Whether the failed share of the whole fleet exceeds the budget; the abort sentence | `FailureBudgetTests` |
| `FleetSummary` | Start or resume the summary, append a wave, abort (bounded reason, `NotAttempted`), complete | `FleetSummaryTests` |
| `BackoffSchedule` | The delay after attempt N (initial delay times the coefficient, rounded to milliseconds, capped at the maximum, no jitter) and the delay cut to a deadline | `BackoffScheduleTests` |
| `PatternEvaluator` with `PatternVerdict`, `GuardVerdict` | The verdict of a verification or a guard over the output, the fail-closed rule for a cut output, and the validity of a pattern | `PatternEvaluatorTests`, `PatternEvaluatorCutOutputTests` |
| `OrchestrationInputValidation`, `FleetInputValidation`, `PortDownInputValidation`, `ValidationProblems` | The input checks ([Input checks](orchestrations.md#input-checks)) | `OrchestrationInputValidationTests`, `FleetInputValidationTests`, `FleetInputValidationCommitTests`, `PortDownInputValidationTests` |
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
clients and the retry options of the table in [Catalogue](orchestrations.md#catalogue), the failure reading, the 512-character bound on
stored messages, and the call that throws the input checks.

## Testing

Contributor material, moved to `docs/dev/nettiller/dtfx-testing.md`.

## Known limitations

The limits below belong to the activities of [Activity catalogue](activities.md#activity-catalogue) and the orchestrations of [The
push flow](orchestrations.md#the-push-flow-o6); the reference there is authoritative.

- 🔒 **Configuration lines are cleartext in orchestration history.** `ConfigChangeV2.Commands` and `RollbackCommands` are
  stored in the orchestration input and the activity request. Never put a secret in a command ([Secrets and output
  hygiene](governance-and-telemetry.md#secrets-and-output-hygiene), [Security model](../09-security-model.md#9-security-model)).
- ⚠️ **A change activity is never retried by an orchestration.** A timeout or a lost connection during `Config/Send` can
  leave a partial change. A connection that closes after a line was written fails the activity as
  `ConnectionLostAfterChange` or `ReadIncomplete` (neither retriable) with the partial token, no rollback takes effect,
  and the orchestration does not repeat it. The result says so with `PartiallyApplied`; read the device (`BeforeSha256` is the reference) before sending again ([The push
  flow](orchestrations.md#the-push-flow-o6)).
- ⚠️ **Rollback lines are sent whole.** The count of lines the device holds only decides whether the rollback runs. The
  rollback lines are never trimmed to it, so they must be safe to run when only a prefix of the change is on the device
  (on Junos and PAN-OS they are sent only after a commit that succeeded; [Config/Send](activities.md#configsend)).
- ⚠️ **A skip after a cut guard output cannot say whose change it is.** When the guard output was cut by the output limit,
  the applying activity's own guard decides, and its skip ends the push as `AlreadyApplied` without verification or
  save. Equal `BeforeSha256` and `AfterSha256` mean the change was there before the push. Different hashes mean the
  device changed meanwhile (an earlier delivery of the activity, or anyone else), so read it and save it if it should
  persist.
- **`Fleet/Backup` returns text only for a short list.** `FleetBackupInputV2.IncludeText` (also on
  `FleetScheduledBackupInputV2`) puts the redacted text of the first requested source into each entry, as
  `FleetDeviceEntryV2.Text`. The text of every device is stored in the history and travels through each `ContinueAsNew`,
  so a backup that asks for it accepts at most 25 devices (`MAX_FLEET_TEXT_TARGETS`) and refuses a longer list before
  anything is scheduled. For a larger fleet, take the hashes and read the text of the devices that changed.
- **The hashes are plain SHA-256 unless a backup asks for the keyed hash, and the worker holds the key.** A backup
  input carries only the flag `KeyedHash`; the key is the `ConfigHashKey` option of the activity worker (base64 text of
  at least 16 bytes), because an input is written to the orchestration history and would store the key in clear text.
  With the flag on and no key configured, the backup fails before any device is contacted with `[NT:Unsupported]` that
  names the option. The result says whether the hashes are keyed (`KeyedHash`), and hashes made with different keys, or
  one keyed and one plain, cannot be compared. The key can only be configured as text; reading it from a secret
  reference is not supported.
- ⚠️ **Concurrent rollouts that include one device are not serialized** by the orchestrations (a duplicate name inside one
  input is refused), and the device limit is kept by the lease coordinator of the container, shared by its credential
  domains. By default that coordinator counts in process, so two workers do not share it. A host can keep the leases in
  a store (`UseLeaseStore`), which workers that reach the same store share; the only store of the product is the
  in-memory one, local to one process, so a limit across processes needs a store of the host's own that keeps the
  contract of `IDeviceLeaseStore` ([Governance](governance-and-telemetry.md#governance), [Transport, sessions and
  leases](../15-known-limitations.md#152-transport-sessions-and-leases)).
- **A fleet entry says that a device is uncertain, not why.** `FleetDeviceEntryV2.Uncertain` is `true` when a child push
  ended `Unknown`, ended `Failed` with `PartiallyApplied`, or faulted with `CommitOutcomeUnknown` or the partial-change
  token, so a reader can tell the device from a clean failure. What to read before sending again is in the result of
  that child only.
- **The scrubber knows the secrets of the options only.** Credentials that a credential provider supplies per device,
  and the content of a key file that an option names by path, are protected by Core's own scrubbing only. Supply such
  secrets as option values where the worker must not rely on that ([Secrets and output
  hygiene](governance-and-telemetry.md#secrets-and-output-hygiene)).
- ⚠️ **Port/Down reads its profile from the worker that runs the activities.** The profiles of the vendor drivers that the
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
    ([dangerous command lists](../04h-governance-packages.md#417-dangerous-command-lists)).
- **A lockout is `AuthFailed` to an orchestration.** The kind `LockoutGuard` reaches a result only through
  `Device/Detect`; a raised failure carries the code alone, and `Connection/Test` reports `AuthenticationFailed`, so a
  refusal of a guard cannot be told from a refusal of the device by the code ([Failure taxonomy](activities-conventions.md#failure-taxonomy)).
- **The activities cannot plan.** The dry run of Core is not carried by any request, so no activity can report what it
  would send without sending it; the dry run of `Port/Down` is the orchestration's own.
- **The orchestrations emit no telemetry,** by design: the activities do. Core logs a failure it throws at Debug; the
  Warning comes from the activity layer ([Telemetry](governance-and-telemetry.md#telemetry)). The activity instruments have no description, and
  their `device.type` keeps the case as written ([Activity instruments](governance-and-telemetry.md#activity-instruments)).
