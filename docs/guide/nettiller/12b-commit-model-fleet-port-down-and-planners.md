# NetTiller — Workflows: commit model, fleet push, port-down and planners

### 12.4 Commit-model flow and reconcile outcomes

Platforms with a commit model are supported through `ConfigChangeV2.CommitAfter` (and `CommitTimeout`,
`CommitReconcileTimeout`, default 60 s). The change is applied **and committed** by one step call; a failed
verification is undone by a second `Config/Send` that sends the rollback lines **and commits them** (the change was
already committed). On Junos and PAN-OS the driver discards a failed apply only after a rejected line, a line the write
gate refuses or a refused commit, and only where its automatic rollback applies; otherwise the lines may stay pending and
the outcome is unknown. The rollback lines of the change are never sent for an apply that fails before its commit is
known to have succeeded; they are sent and committed only after a commit that succeeded
([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). That commit activates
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
serialized**: the per-device session gate protects a device only within one service provider (or among the processes that share a lease store, [section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)), and single-flight
instance ids are not used ([section 15.9](15-known-limitations.md#159-the-workflow-layer)).

### 12.6 `ConfigChangeV2` commit and save modes per platform

| Platform (device type) | `CommitAfter` | `SaveMode` |
|---|---|---|
| `cisco_ios`, `cisco_ioswlc`, `cisco_xe`, `cisco_nxos`, `cisco_asa`, `arista_eos`, `huawei`, `huawei_vrp`, `frr` | `false` (no commit model; `true` fails `Unsupported`, before any connection) | `Save` (default) saves after verification |
| `cisco_xr`, `juniper`, `juniper_junos`, `paloalto_panos` | **`true`** (required) | `None` or `SaveIfSupported`: there is no save command, the commit persists (`Save`, the default, is refused as `Unsupported` before the first line, [section 12.3](12a-catalogue-replay-and-push-flow.md#123-the-push-flow-configpush)) |
| `vyos`, `vyatta_vyos`, `brocade_vyos`, `huawei_vrpv8`, `nokia_srl` | **`true`** (required) | `Save` works (a fresh session saves the running configuration; VyOS 2026.03 prints nothing on success, Nokia SR Linux sends `save startup`) |
| `fortinet`, `mikrotik_routeros` | not applicable (no configuration mode or commit) | `None` or `SaveIfSupported` |
| `linux`, `generic` | not applicable | `None` or `SaveIfSupported`; set `BackupBeforeChange` and `CaptureAfterChange` to `false` unless a `RunningConfigCommand` is set (`UpdateLinuxDriver`) |

A configuration push to a device type whose driver has no configuration command also needs `BackupBeforeChange = false`,
or the backup step fails `Unsupported` and ends the push.

A `linux` push has no default error pattern to fall back on, so it is refused as `[NT:Unsupported]` before a line is sent
unless the change has an `ErrorPattern` (the live fleet tests use `Is a directory`) or sets `NoDefaultErrorPattern`. With the
opt-out and no `Verify`, a write the shell refuses (`echo v1 > /path` onto a directory) is reported `Applied`, so add a
verification command. With
`SaveIfSupported` the workflow still calls `Config/Save`, which fails as `[NT:Unsupported]` before the result records
`SaveUnsupported = true`; the outcome stays `Applied`.

### 12.7 Port-down diagnosis and remediation (`Port/Down`)

`PortDownWorkflow` (`NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME`, `V2`; input `PortDownInputV2`, result
`PortDownResultV2`) diagnoses and, optionally, remediates down interfaces on **one** device: resolve the device type
(`PortDownInputV2.Target`'s own, or one `Device/Detect`), read the profile of its platform with one `Port/Profile`
step ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)), read every interface's status in one batch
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
[section 12.2](12a-catalogue-replay-and-push-flow.md#122-replay-safety) and never faults on a device- or interface-level failure - only invalid input (an
`ArgumentException`) fails it before any step runs; everything the device does is a value in the result.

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

**The bounce.** A bounce is two child `Config/Push` runs ([section 12.3](12a-catalogue-replay-and-push-flow.md#123-the-push-flow-configpush)), each with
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
   needs root; the remediation push opts out of rejection detection for Linux on purpose, because the state read back by the
   verification decides, not the reply to a line);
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
([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection); the detection request names no type) and, from then on, **every** request
names the detected type: the profile read, the status batch, the diagnostics, each re-read and the target of both child pushes. The
profile and the driver therefore always agree; a credential domain that configures no device type works, and one that
configures a different type is not run with a driver the profile did not choose. A type the caller supplied is sent
exactly as supplied. Both depend on the worker honouring a per-request device type: with
`AllowRequestConnectionOverride = false` ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)), a detected type that differs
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
`port-state`, [the profiles package](02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)). The profiles package holds no table: each vendor driver
package puts the profile of its platform on the platform description, so a profile exists exactly while its driver is
registered. The workflow reads it through the `Port/Profile` step
([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)) from the driver registry of the **worker** that runs the steps, so a platform that a
host or a package registered takes part exactly like one of a vendor package, and the workflow holds no table of
platforms. `registry.GetPortStateProfile(deviceType)` finds the profile of a device type: the device type is a
registered key (a name with a protocol suffix names no platform and has none), an alias shares the profile of its
platform, and a device type that the profile excludes (`PortStateProfile.ExceptDeviceTypes`: `cisco_ioswlc`) has none. A
registry with the generic driver and every vendor driver has 25 device-type keys, and 20 of them have a profile: they
name 15 platforms (a key that is an alias shares the profile of its platform), and VRPv8 takes the profile of VRP, so 14
distinct profiles are in use. `AddNetTiller()` alone registers only the two built-in drivers, which have none. Any other device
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
  session with `sudo -s` ([section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)), reads included, so the status read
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
section 13.2 of `docs/dev/nettiller/testing.md`). For all four the live classes of
`NetTiller.Integration.Workflow.Tests` (`PortDownWorkflowContainerLabTests` for Linux, `FrrContainerLabTests`,
`NokiaSrlContainerLabTests` and `VyosContainerLabTests`, in `ContainerLab/`,
section 13.7 of `docs/dev/nettiller/integration-tiers.md`) classify a peer-down port, run
the real diagnostics, and bounce it to `Restored` (the peer comes back during the recovery) and to `StillDown` (it does
not); on Linux, FRR and SR Linux they also cover the admin-down, dry-run and deny-pattern paths, on Linux `Flapping`,
`RecoveredWithoutAction`, detection and a login without sudo rights (`RemediationFailed`), and on VyOS the detected
driver and the missing interface. The status wording of RouterOS 7.23.8 is captured too (`MikroTikInterfaceCaptures`
in `test/nettiller/Workflow/Planning` and `MikroTikCaptures` in the TestKit, taken from a Cloud Hosted Router), and the simulated matrix has a RouterOS class
(`PortDownSimulatedMikroTikTests`). `MikroTikContainerLabTests` (the workflow and the Durable Task project,
`containerlab/labs.md` section 10.9 (`docs/dev/containerlab/labs.md`)) runs the Port/Down flow against a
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
([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy) lists the codes):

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
| How an apply ended | the three-state rollback and the partial flag of the result or the tokens (the table of [section 12.3](12a-catalogue-replay-and-push-flow.md#123-the-push-flow-configpush)) |

Nothing in these decisions reads a message text. A bound on a long message cannot cut a token off, because the tokens
follow the code at the front of the reason.

### 12.9 The planners and the fleet loop

The branching of the push, the fleet loop and the port-down workflow lives in pure types under `Planning/` that take
values and return decisions, with no clock, no step client and no engine. A workflow body only runs the step a decision
names, classifies what happened and asks again, so each rule can be unit-tested without a device or a replay.

| Type (`src/nettiller/Workflow/Planning`) | Decides | Tests (`test/nettiller/Workflow/Planning`) |
|---|---|---|
| `ConfigPushPolicy` with `ConfigPushPlan`, `ConfigPushPhase`, `ConfigPushStepKind`, `ConfigPushStepResult`, `ConfigPushDecision` | The next step of a push and how it ends, from the results of the steps that ran ([section 12.3](12a-catalogue-replay-and-push-flow.md#123-the-push-flow-configpush), [12.4](#124-commit-model-flow-and-reconcile-outcomes)) | `ConfigPushPolicyTests`, `ConfigPushPolicyCommitTests` |
| `FleetWavePlanner`, `FleetWave` | The next wave: the canaries one at a time, then regular waves; whether a wave is preceded by the pause | `FleetWavePlannerTests` |
| `FailureBudget` | Whether the failed share of the whole fleet exceeds the budget; the abort sentence | `FailureBudgetTests` |
| `FleetSummary` | Start or resume the summary, append a wave, abort (bounded reason, `NotAttempted`), complete | `FleetSummaryTests` |
| `BackoffSchedule` | The delay after attempt N (initial delay times the coefficient, rounded to milliseconds, capped at the maximum) and the delay cut to a deadline | `BackoffScheduleTests` |
| `PatternEvaluator` with `PatternVerdict`, `GuardVerdict` | The verdict of a verification or a guard over the output, the fail-closed rule for a cut output, and the validity of a pattern | `PatternEvaluatorTests`, `PatternEvaluatorCutOutputTests` |
| `WorkflowInputValidation`, `FleetInputValidation`, `PortDownInputValidation`, `ValidationProblems` | The input checks ([section 12.1](12a-catalogue-replay-and-push-flow.md#input-checks)) | `WorkflowInputValidationTests`, `FleetInputValidationTests`, `FleetInputValidationCommitTests`, `PortDownInputValidationTests` |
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
the table in [section 12.1](12a-catalogue-replay-and-push-flow.md#121-catalogue), the failure reading of [section 12.8](#128-reading-a-failure), the
512-character bound on stored messages, and the call that throws the input checks.
