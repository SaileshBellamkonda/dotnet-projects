# ContainerLab — NetTiller integration tier

## 10. The NetTiller integration tier

The `ContainerLab/` folder of `NetTiller.Integration.Workflow.Tests` (`test/nettiller/Integration/Workflow/ContainerLab`,
namespace `GoldBull.Integration.NetTiller.ContainerLab[.Fixtures]`, trait `Category=ContainerLab`) runs the real
`NetTiller.Workflow`/`NetTiller.Workflow.Steps` **workflows** (`Port/Down`, `Config/Push`, `Config/Backup`, the fleet
workflows (`Fleet/RunCommands`, `Fleet/Push`, `Fleet/Backup`, `Fleet/ScheduledBackup`), `Device/RunCommands` and
`Device/WaitUntilReachable`, plus the `Device/Detect` step through a test-only workflow) against real
containerlab-deployed nodes: OpenSSH Linux servers, plain Alpine peers, and real FRRouting, Nokia SR Linux, VyOS and
MikroTik RouterOS routers, singly and, in Part M, several vendors in one lab ([section 10.7](labs.md#107-mixed-nos-labs-part-m)). Not a mock,
not a scripted SSH server. The names and versions come from `NetTillerWorkflowConstants` in
`src/nettiller/Workflow/Abstractions/NetTillerWorkflowConstants.cs` (for example `WORKFLOW_PORT_DOWN_NAME`/
`WORKFLOW_PORT_DOWN_VERSION`, `"NetTiller/Port/Down"`/`"V2"`), and every run goes through the project's own workflow
engine over the real PostgreSQL-backed store every other test of the project uses (see
[`nettiller/integration-tiers.md`'s Workflow integration project section](../nettiller/integration-tiers.md#137-the-workflow-integration-project-testnettillerintegrationworkflow)).

The lab classes run on the workflow engine, through a thin layer over this project's workflow harness
([section 10.2](#102-the-workflow-host)). The `ContainerLab/` folder of `NetTiller.Integration.DTFx.Tests`
mirrors this one with the same lab families, over a Durable Task host instead of the workflow engine
([the DTFx guide](../../guide/dtfx/index.md)); CI runs it as `test-clab-dtfx`. A smaller, separate live tier, the `Live/` folder of
`NetTiller.Integration.Standalone.Tests`, deploys one real router per class and drives it through the public NetTiller API
without either engine ([`nettiller/integration-tiers.md` section 13.6](../nettiller/integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone));
CI runs it as `test-live`, one leg per lab family ([section 10.8](labs.md#108-the-routeros-node-of-the-standalone-live-tier)).

**Status.** With an earlier state of the code the lab classes were observed passing on the reference dev box
([section 15](testing.md#15-rancher-desktop-and-wsl2)) once the two environment causes that had blocked them were fixed: the
helper-container "mount race" (absent bind sources, [section 15](testing.md#15-rancher-desktop-and-wsl2)) and the unreachable
published port ([section 5](../../guide/containerlab/index.md#5-reaching-deployed-nodes)). No run of the tier on the code as it stands is recorded in this
document, locally or in CI, and no cost of it has been measured ([section 10.5](#105-measured-costs)).

### 10.1 Shared labs, one collection, one deploy lock

A lab is expensive to deploy ([section 10.5](#105-measured-costs)), so labs are **shared by the tests of a class**, not
deployed per test:

- **`ClabLabFixture`** (`ContainerLab/Fixtures`) is the base of a class fixture. A derived fixture overrides
  `BuildTopology()` (or `BuildTopologyAsync`) to describe the lab and optionally `PrepareAsync` to make it ready (wait
  for SSH, set addresses). Nothing is deployed until a test calls `RequireAsync()`; the first caller deploys, the rest
  share the result, and the fixture disposes the lab when the class is done. The deploy and the preparation run on their
  own ten-minute token, not the first test's, so one cancelled test cannot poison the lab for the others.
- **Tests share state, so each owns disjoint resources**: its own link (`n1:ethK` to `n2:ethK`, one per test), its own
  files, its own interface. A test never depends on another's order and restores what it changed.
- **One non-parallel collection.** Every test class of the `ContainerLab/` folder (the self-tests too) carries
  `[Collection(ContainerLabCollectionDefinition.NAME)]` (`"NetTiller ContainerLab"`), and that collection disables
  parallelization, so lab fixtures are created and disposed one class at a time. `CollectionCoverageTests` fails a
  class of the folder that forgets the attribute. The rest of the assembly is deliberately not in that collection: the
  Port/Down matrix classes (simulated and kernel-backed) and the `WorkflowFixture` classes run in parallel, the
  original workflow classes keep the serial `NetTillerWorkflowPostgreSqlCollection`, and xUnit runs a collection that
  disables parallelization on its own, after the parallel ones, so a lab never overlaps them.
- **A machine-wide deploy lock** (`ContainerLabDeployLock`) wraps only the *deploy call*, never a test body, because
  `ContainerLab.Tests`, `NetTiller.Integration.Workflow.Tests` (its `ContainerLab/` folder and its kernel-backed tier),
  `NetTiller.Integration.DTFx.Tests` and the `Live/` router classes of `NetTiller.Integration.Standalone.Tests` run as
  separate processes that deploy labs on the same Docker daemon, which no xUnit collection can serialize. The
  lock is the file `/tmp/goldbull-containerlab.deploy.lock` (a fixed `/tmp` path on Unix, so a changed `TMPDIR` cannot
  split it), opened with `FileShare.None` (an advisory `flock`): the holder's process ending releases it, so a crash
  never leaves a stale lock, and the file is never deleted. It is **not** inside the shared workdir base because the
  Docker daemon creates `/tmp/goldbull-containerlab/` as root and an unprivileged test process cannot create files
  there. If the file cannot be used at all, a named mutex (`goldbull-containerlab-deploy`) serves instead. Waiting for
  it times out after 20 minutes. The class lives in the test library `ContainerLab.Testing`
  ([section 2](../../guide/containerlab/index.md#2-projects-packages-and-layering)).

  The lock is kept as serialization insurance: the root-cause fix in [section 15](testing.md#15-rancher-desktop-and-wsl2) removed
  the helper-container flake in the measurement, but simultaneous SR Linux or VyOS deploys still compete for one
  daemon's CPU and memory.

Skip-or-fail follows [section 11.2](testing.md#112-skip-vs-fail-discipline): when no engine answers, every test of the class is
skipped with the probe's reason; when an engine answers but the lab cannot be deployed or prepared, or a published port
never answers, every test of the class fails with the message (the failure is cached; the lab is not redeployed per
test). A lab test also starts a workflow host, which needs the assembly's PostgreSQL container
([section 10.2](#102-the-workflow-host)) and follows the same rule.

### 10.2 The workflow host

`NetTillerWorkerHost` (`ContainerLab/Fixtures`) is the workflow stack of the tier, in one process: a worker that
registers the real `NetTiller.Workflow` workflows and the real `NetTiller.Workflow.Steps` steps for one or more credential
domains, and a client. It is a **thin layer over `WorkflowIntegrationHost`**, the composition root every other test of
the project uses, over the project's one shared PostgreSQL container, the xUnit assembly fixture
`NetTillerPostgreSqlFixture` (a `postgres:16-alpine` Testcontainers container, or the image named by
`NETTILLER_IT_POSTGRES_IMAGE`, with the `core` and `workflow` scripts of `database/postgresql` applied). Each host
gets a hub name of its own over that database, so tests never see each other's workflows. There is no in-memory
workflow store, so every test that starts a host needs Docker: the host asks the assembly fixture for the database when
it starts, and a test is skipped when no Docker engine answers and failed when an engine answers but the container
cannot be used.

The layer gives the lab tests the shape they need: credential domains described by full NetTiller options
(`NetTillerDomain(Key, Core)`, copied property by property by `CopyOptions`; the SSH settings kept for them in
`LabSshSettings`, host-key policy, pins and jump host included, are copied by `CopySshOptions`,
[section 9](../../guide/containerlab/crash-safe-cleanup-bridge-and-integration-tier.md#9-the-nettiller-bridge)) rather than by a user name and a password, test-only workflows, a `linux`
running-configuration command, reads of a whole workflow tree by instance id, and a secrecy scan that covers every
child workflow.

The worker hosts of both projects register every built-in driver (`AddEveryDriver` of the TestKit; the Durable Task host through
`AddNetTillerWithDefaultDrivers`) and every template pack (`UseTextExtractTemplates` with
`AddEveryTemplate()`), so a lab run can drive any platform and parse its output. The clients that the lab helpers open
themselves register every driver without templates.

- `StartAsync(NetTillerOptions)` serves the common single-device case; `StartAsync(domains, extraWorkflows,
  linuxRunningConfigCommand)` serves several credential domains (one per vendor in a mixed lab), test-only workflows
  (`[Workflow]`-annotated types, registered next to the real ones through `WorkflowHostOptions.ExtraWorkflows`, which
  calls `AddAnnotatedWorkflowsFrom`), and the running-configuration command the `linux` driver does not have built in.
- A test starts a workflow with `StartWorkflowAsync`, finishes it with `WaitAsync` (or both with `RunAsync`), and
  watches meanwhile with `GetHistoryAsync`/`WaitForHistoryAsync` and `GetTreeAsync`/`WaitForTreeAsync`;
  `RaiseEventAsync` delivers an external event to a workflow that waits for it with `ReceiveEvent<T>`
  ([section 10.6](#106-writing-a-new-live-test)). `Inner` exposes the underlying `WorkflowIntegrationHost` for a test
  that needs the store or the client themselves. Every wait is a bounded poll that ends as soon as its condition holds.
- `WorkflowHistory` parses a history: typed `WorkflowEvent` records plus a flat `Entries` view, and the helpers
  `Scheduled`, `Completed`, `Count<T>`, `ChildInstanceIds`, `ChildrenFinished`, `FailedCount`, `TimerCreatedCount`,
  `PlainTimerCount` and `FromEvents`. The real step that carries a batch of commands is named
  `NetTiller/Command/SendBatch`.

Timeouts, each for a reason: `StepTimeout` is **180 s** (the harness default, `WorkflowHostOptions.StepTimeout`, is
60 s), above the 120 s commit read timeout of the config steps; a shorter one would turn a cut-off commit into
`CommitOutcomeUnknown` instead of its real result; `WorkflowDeadline` (the host's `RunDeadline`) is **300 s**, above
that, so a cut-off step surfaces as a Failed workflow rather than the host's own timeout. The host raises no work-item
lock timeout, because the store renews the lease of a work item while its step or turn runs.

Every finished run is **secret-scanned**: neither the history, the input, the output nor the status of the run, nor of
any child workflow it created, may contain a configured credential of any domain; a leak fails the test.

### 10.3 The lab classes

Every live class carries `[Trait("Category","ContainerLab")]`, exactly one `[Trait("Lab", ...)]` naming its lab
family (`LabTraitCoverageTests` enforces it; CI splits the tier by it, [section 11.3](testing.md#113-running-each-tier)), and the
shared collection.

| Test class | `Lab` | Shared lab | What it exercises |
|---|---|---|---|
| `PortDownWorkflowContainerLabTests` | `PortDown` | `PortDownLab`: `n1` (OpenSSH, published, `NET_ADMIN`), `n2` (`alpine:3.20` peer), `n3` (OpenSSH, user with no `sudo` rights); one veth link per test | The `Port/Down` matrix on a real Linux host: diagnose-only, diagnose-and-remediate (the fault is on the peer, so bouncing `n1`'s end cannot fix it: `StillDown`, `BounceAttempts = 1`), already up, a missing interface (`NotFound`), an administratively shut port (`SkippedAdminDown`), policy skips (no allow pattern, a deny pattern), dry run, a down and an up interface in one request, a repeated name (refused by validation), device-type detection (`linux`, and the detected type used for the whole bounce), restored / flapping / recovered-without-action, and `RemediationFailed` (the `n3` user has no `sudo` rights and the domain no enable secret: the status read works, the change cannot elevate) |
| `JumpHostContainerLabTests` | `JumpHost` | `JumpHostLab` (`BastionLab`): a published `bastion` and an unpublished `dev`, joined by four data links, each on its own `192.0.2.x/30` | `Device/RunCommands` and `WaitUntilReachable` through a jump host with both hops pinned `Strict`; a data link cut before the run (`ConnectFailed`, no hang); a link restored after a failed probe; a wrong pin (`HostKeyRejected` after exactly one probe, long before its timeout) |
| `NetemContainerLabTests` | `Netem` | `NetemLab` (`BastionLab` with three links; one is the capability probe's) | A real `netem` delay on the device's side of a link: a moderate delay only slows the run; a delay above the connection and read timeouts fails with the `Timeout` code. Skips with the probe's reason when the host kernel cannot impair a link ([section 7](../../guide/containerlab/index.md#7-netem-and-exec)) |
| `FleetContainerLabTests` | `Fleet` | `FleetLab`: three published OpenSSH nodes, no links, one shared login | `Fleet/RunCommands` with a closed port, retries (three attempts, a retry timer between attempts), waves; `Fleet/Push` canary-then-wave; a rejecting canary halting the rollout; `Fleet/Backup` change detection |
| `FleetPinsContainerLabTests` | `FleetPins` | `FleetPinsLab`: four published OpenSSH nodes (`n4` reserved for host-key rotation) | Strict host-key pins per `host:port` endpoint, a wrong or missing pin failing only that node (`HostKeyRejected`, non-retriable), backups and scheduled backups, a canary rejecting a push in a strict domain, host keys rotated on one node |
| `SshdRestartContainerLabTests` | `SshdRestart` | `SshdRestartLab`: four OpenSSH nodes | `sshd` taken down and brought back **while a workflow runs**: `WaitUntilReachable` recovering, `Config/Push` verification polling through the refusals (applied), a verification that never passes (rolled back on the live device), `sshd` down past the window (`Failed`, change still on the device), and the fleet failure budget (33 percent stops the rollout, 34 percent continues) |
| `NokiaSrlContainerLabTests` | `SrLinux` | `NokiaSrlLab`: a real SR Linux `srl1` plus an Alpine `peer`, one data link per port (`srl1:e1-N` linked to `peer:ethN`; the pair is `ethernet-1/N`) | Reachability and identity, command output and rejected commands, device-type detection, `Config/Push` with commit, rejected set, refused commit, staged changes discarded at session end, lines another operator left in the shared candidate neither committed nor discarded, save to the startup configuration, backups, and the PortDown matrix on a real router |
| `FrrContainerLabTests` | `Frr` | `FrrLab`: a real FRRouting `frr1` plus an Alpine `peer`, one data link per port (`eth0` is the management interface) | Reachability, command output and real error texts, detection (no candidate), `Config/Push` including the "applied with notes" line, rollback and partial apply, save to the saved configuration files, backups, and the PortDown matrix including the management-interface deny rule |
| `NokiaSrlGovernanceContainerLabTests` | `SrLinux` | `NokiaSrlLab` | The default dangerous-command list of `nokia_srl` against the real node (below) |
| `VyosGovernanceContainerLabTests` | `VyOS` | `VyosLab` | The default dangerous-command list of `vyos` against the real node (below) |
| `VyosContainerLabTests` | `VyOS` | `VyosLab`: a real VyOS `n1` plus an Alpine peer `n2`, one veth link per PortDown test | The image that ran recorded; invalid `set` detection, the private candidate dropped on disconnect, `CommitOutcomeUnknown` reconciliation (including a cut-off in the pre-commit hook), commit with verify and rollback, backups and redaction, detection (`vyos`), `save` (and a save whose file cannot be written), connection timing, and PortDown (diagnosed, autodetected, missing interface unverifiable, still down, restored) |
| `MikroTikContainerLabTests` | `MikroTik` | `MikroTikLab`: a real RouterOS 7 Cloud Hosted Router `n1` (a virtual machine in QEMU inside the container), no peer and no link: a data link never reaches the guest | The image that ran recorded; the probe, `Device/RunCommands` with the text of a rejected command, a one-line `Config/Push` with its read-back, a guarded repeat and a rejected line (rolled back, and left partly applied without rollback commands), the hash of the export that ignores its date header, and the PortDown matrix on interfaces the tests create themselves: `AlreadyUp`, `NotFound`, `SkippedAdminDown`, `SkippedByPolicy`, `Diagnosed`, `Planned`, `StillDown` and `Restored` ([section 10.9](labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)) |
| `MixedContainerLabTests` (a partial class of seven files) | `Mixed` | `MixedLab`: SR Linux `srl`, FRR `frr`, two OpenSSH hosts `h1` and `h2` and, when its image resolves, VyOS `vyos`, on a line of three (four) addressed links; one lab for the whole class | Part M, several vendors through one multi-domain host: a mixed `Fleet/Backup` (hash stability, change sensitivity, redaction), per-vendor `Fleet/Push`, a mixed command run, reachability and the credential-domain negatives, cross-vendor link cause and effect, BGP convergence and rollback, and a traffic check over static routes ([section 10.7](labs.md#107-mixed-nos-labs-part-m)) |

**The deny-list checks** (`GovernanceLab`, in the Workflow and in the Durable Task folder). The worker registers the
library's dangerous-command lists the way an application does, with a recording decorator in front of its transport.
Before anything destructive can be sent, the list that the worker's container resolves for the device type must equal the
entries written out in the class and carry no unverified mark, the session write gates of that container are asked about
every entry and one of them must refuse it with the code of the lists, and a harmless command must run and appear in the
recording. Then each entry is sent as the one command of a device run, and the loop stops at the first entry that is not
refused. The check requires every recording to end with the close of its session, no entry among the recorded writes, the
same init process on the node before and after, and a node that still answers. No run of these checks is recorded in this
document. The lists of `linux` (checked by `DenyListLabTests` of the standalone `Docker/` tier against an OpenSSH
server), `nokia_srl` and `vyos` are not marked unverified; the other eleven are, `mikrotik_routeros` included, which has
a lab but no test that checks its list there ([`nettiller/04h-governance-packages.md` section 4.17](../../guide/nettiller/04h-governance-packages.md#417-dangerous-command-lists)).

`PerfBaselineContainerLabTests.cs` holds one more class per router platform (FRR, SR Linux, VyOS; `Lab` trait of the
platform) that times 20 sessions on a real router and probes it for native JSON. They carry `Category=ContainerLab`,
`Slow` and `Perf` and are explicit tests: they run only when asked for (`--filter-trait "Category=Perf" --explicit only`),
so CI neither deploys their labs nor spends their minutes, and they write their reports to the directory named by
`NETTILLER_LIVE_REPORT_DIR`.

The folder's self-tests (`NetemProbeTests`, `SshdRestartHistoryTests`, `ClabLabsTests`, `ClabLabFixtureTests`,
`ClabImagesTests`, `ContainerLabDeployLockTests`, `ContainerLabNetTillerFixtureTests`, `MixedLabTests`,
`NetTillerWorkerHostTests`, `CollectionCoverageTests`, `LabTraitCoverageTests`) carry no trait, deploy no lab, and test
the helpers the live classes are built from. Most need no Docker; the cases that start a workflow host
(`NetTillerWorkerHostTests`' host mechanics, one case of `MixedLabTests`) need the PostgreSQL container like every
workflow test of the project.

The same library backs a second, separate consumer in the same project: **Part H**, the kernel-backed Port/Down tier
(`test/nettiller/Integration/Workflow/Fixtures/Kernel`, classes `PortDown/PortDownKernel*Tests`). Its `KernelLabFixture`
is an *assembly* fixture (registered in `KernelLabAssemblyFixture.cs`): one lab of two `alpine:3.20` nodes (`n1`, the
device, and `n2`, its peer) with `NET_ADMIN`, **no published ports** and 64 veth links, deployed lazily under the
deploy lock and reached only through `DeployedContainerLab.ExecAsync`. The vendor CLI is still played by an in-process
scripted SSH server on `127.0.0.1` (`KernelPortRig`), but the interface state behind it is the real kernel's
(`ContainerLabInterfaceState`, over `ip link`), so a Port/Down run for each platform is judged against what the kernel
really did, read back by an independent command. Each test takes a link of its own. The live classes
(`[Trait("Category","Docker")]`) cover ASA, EOS, IOS (and the IOS XE alias), Junos, Linux, NX-OS and IOS XR with the
full set of rows (`PortDownKernelBounceTests`), Huawei VRP and VRPv8 with a smaller set (`PortDownKernelClassifyTests`),
and VyOS with the complete bounce once (`PortDownKernelRestoreTests`); their host is `KernelPortDownFixture`, which
raises the client's read timeouts because a simulated command runs a command in a lab node. Hermetic twins run the same
rigs and scenarios over a fake kernel without Docker (`FakeIpKernel`; `PortDownKernelFake{Ios,Linux,CommitModel}Tests`,
`KernelSimulationTests`, `KernelLabFixtureTests`). See
[`nettiller/integration-tiers.md`'s Workflow integration project section](../nettiller/integration-tiers.md#137-the-workflow-integration-project-testnettillerintegrationworkflow)
for the project as a whole.

### 10.4 Images, credentials, and node facts

Every image is pinned by tag or by digest, except the VyOS image (`:latest`), whose digest the lab records.

| Node | Image | Kind | Published | Login | Facts |
|---|---|---|---|---|---|
| OpenSSH Linux host | `lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237` | `linux` | container port 2222 | user `nt`, a random per-lab password (`ClabLabs.NewPassword()`); `sudo` uses the same password (the image has no `NOPASSWD`), so it is configured as the enable secret | Runs under s6-overlay; host keys live in `/config/ssh_host_keys` (not `/etc/ssh`); `sshd` is the supervised service `svc-openssh-server`. A node created with `sudo: false`, driven by a credential domain with no enable secret, is the deterministic `RemediationFailed` trigger (with a secret, every Linux session, reads included, runs `sudo -s` first and would fail before any change) |
| Alpine peer | `alpine:3.20` (`ClabLabs` and the kernel tier; the generic `ContainerLab.Tests` Docker tests still use `alpine:latest`) | `linux` | none | none | The far end of a link: `ip link set ethN down` on it cuts the carrier of the device's end |
| FRRouting | `quay.io/frrouting/frr:containerlab-10.7.1` | `linux` (capabilities `NET_ADMIN`, `SYS_ADMIN`, `NET_RAW`) | container port 22 | `admin`, login shell `vtysh`, password **locked** until `PrepareFrrAsync` sets one with `chpasswd` (letters and digits only) | The image deletes the default route at start, so a published port hangs for a source outside the management subnet; `PrepareFrrAsync` re-adds it through the management network's gateway and must run **before** the SSH wait. Prompt `<node># `, config prompts `<node>(config)# `. `eth0` is the management interface |
| Nokia SR Linux | `ghcr.io/nokia/srlinux:26.7.2` (anonymously pullable) | `nokia_srlinux`, no `cmd` | container port 22 | `admin` / `NokiaSrl1!` (the image's default); the host key is generated per deployment, so any key is accepted | `deploy` blocks until the CLI is ready. Data port `ethernet-1/N` is the link endpoint `e1-N`; SR Linux enables only ports that have a link. `mgmt0` is the SSH path. The `admin` private candidate persists across SSH sessions; NetTiller enters a named candidate per session (`nettiller-<id>`), listed by `info from state / system configuration candidate *`. `sr_cli` run through `ExecAsync` runs as root and sees `private-root`, not `private-admin`: to inspect the admin candidate use `su admin -s /bin/bash -c 'sr_cli < script'` |
| MikroTik RouterOS (the standalone live tier, and the Workflow and DTFx lab tiers) | `evilfreelancer/docker-routeros@sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9` (RouterOS 7.23.8, anonymously pullable); override with `NETTILLER_IT_MIKROTIK_IMAGE` | `linux`, no `cmd`, no capabilities | container port 22 | `admin`, empty password until the lab sets a random one ([section 10.8](labs.md#108-the-routeros-node-of-the-standalone-live-tier), [section 10.9](labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)) | A virtual machine in QEMU inside the container, with a single network card: a data link never reaches it. A fresh router needs its password set and its licence question declined before NetTiller connects. A pull the registry denies or does not know skips the tests; the lab records the id and digest of the image that ran |
| VyOS | `ghcr.io/gold-bull/vyos-stream:latest`; override with `NETTILLER_IT_VYOS_IMAGE` | `vyosnetworks_vyos`, no `cmd`, no capabilities, management network `Ipv6Subnet = "auto"` | container port 22 | `admin` / `admin` | Booted on Rancher Desktop/WSL2 without KVM. The password `admin` is a substring of ordinary output (`admin@n1`, `admin-state`), so its credential domain sets `ScannedSecrets = []`. A pull the registry denies or does not know skips the tests; a malformed override or an image that will not boot fails them. `:latest` moves, so the lab records the id and digest of the image that really ran |

Facts that hold for the `linux`-kind nodes here, observed on the reference box and built into the helpers:

- **BusyBox userland.** The OpenSSH and Alpine images have BusyBox `ip`, `ping` and `nc`, and **no `tc` and no
  `ethtool`**. A peer-down port shows `<NO-CARRIER,BROADCAST,MULTICAST,UP>` in `ip -o link`; a missing interface prints
  `ip: can't find device 'X'` (this is a NotFound pattern of the Linux PortDown profile); `ip -s link show` prints usage.
- **Privileged by default.** The `linux` kind needs no capability for `ip link set` ([section 3](../../guide/containerlab/index.md#3-building-a-topology)).
- **Docker's userland proxy accepts, then closes.** When a node's `sshd` is stopped (`s6-svc -d`), the published port
  keeps accepting TCP and closes before any SSH banner, so NetTiller sees `ConnectFailed` (a connection reset), never a
  TCP refusal or timeout; it is retriable. The state of `sshd` is therefore read where it is true: inside the node
  (`s6-svstat`, `nc -z`) for "down", and from the test process's side of the published port, by reading the SSH
  banner, for "up". `s6-svc -u` brings it back with the same host keys.
- **Host-key rotation** on the OpenSSH image: remove `ssh_host_*` under `/config/ssh_host_keys`, run `ssh-keygen` for
  ed25519, RSA and ECDSA, `chown nt:users`, signal `sshd` with `kill -HUP` of the pid in `/config/sshd.pid`, and wait
  with `ssh-keyscan`.
- **Detection is weak on the router images.** Device-type detection on SR Linux never answers `nokia_srl`: it finds no
  candidate or, depending on timing, a false `linux`; FRR finds no candidate. On the OpenSSH Linux host it answers
  `linux`; VyOS is detected as `vyos`.

### 10.5 Measured costs

No cost of this tier has been measured yet; record the measurements here once they are taken. The shape of the cost
is why labs are shared per class and the tier is split by lab family:

- a Linux-only lab deploys in seconds; the router images (SR Linux, VyOS, FRR the first time it is extracted) take much
  longer, and SR Linux and VyOS sessions are much slower than Linux and FRR sessions;
- a full run of the tier is therefore minutes, not seconds, and dominated by the router images: in the earlier measured
  run the mixed lab was the longest class, ahead of SR Linux and VyOS;
- every `ExecAsync` is a process start inside the helper ([section 7](../../guide/containerlab/index.md#7-netem-and-exec)), and every figure stretches
  under CPU load, including load from other tiers running at the same time ([section 11.3](testing.md#113-running-each-tier)).

`MixedLab` records its own deploy and setup durations (`DeployDuration`, which includes any wait for the deploy lock,
and `PrepareDuration`), and `Lab_RecordsTheImageThatRanAndWhatTheDeployCost` writes them to the run log, so a run
reports its own figures.

The CI timeouts of the lab jobs are starting values, to be tuned from real runs, and not measurements of this tier:
`test-clab` and `test-clab-dtfx` allow 30 minutes to the VyOS, Mixed and SR Linux legs and to the `other` leg, and 25
to the RouterOS leg (the Workflow class took 7 min 14 s and 7 min 35 s, and the Durable Task class 7 min 1 s and 6 min 55 s, on the reference box, boot of the lab included,
[section 10.9](labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers); the limit is double that plus the image
pulls), and `test-live` allows 25 to each of its two legs ([the lab job timeouts](../ci.md#timeouts-of-the-lab-jobs)).

### 10.6 Writing a new live test

- Derive one `public sealed` fixture per test class from `ClabLabFixture`; give the test class
  `[Trait("Category","ContainerLab")]`, one `[Trait("Lab", "<family>")]` and
  `[Collection(ContainerLabCollectionDefinition.NAME)]`, and take the fixture as an `IClassFixture<>`. Call
  `await fixture.RequireAsync()` first in every test.
- Build nodes with the `ClabLabs` factories: `AddOpenSshNode`, `AddAlpineNode`, `AddFrrNode`, `AddSrlNode`,
  `AddVyosNode(image)` (which also sets the IPv6 management network, `ClabLabs.VyosMgmt`). Map a node to NetTiller options with
  `DeviceOptions`, `FrrDeviceOptions`, `SrlDeviceOptions` or `VyosDeviceOptions`, and to a workflow target with
  `Target`. Helpers: `WaitForSshAsync`, `SetLinkAsync`, `WaitForInterfaceAsync` (a regex over the node's own view),
  `ReadFingerprintAsync`, `PrepareFrrAsync` (before `WaitForSshAsync`), and `ResolveVyosImageAsync` (skips on a denied
  or unknown image, fails on anything else).
- Wait on a condition you read from the device or the workflow's history (`WaitForHistoryAsync`, `WaitForTreeAsync`,
  `NetTillerWorkerHost.PollAsync`), never on a sleep.
- Set `ScannedSecrets = []` on a credential domain whose password is a substring of ordinary device output (VyOS).
- **A test-only parent workflow** is a `[Workflow(Name = ..., Version = ...)]` class deriving from
  `WorkflowBase<TInput, TResult>`, passed in `extraWorkflows` of `NetTillerWorkerHost.StartAsync`. It schedules the
  real workflows by name with `context.CreateSubWorkflow<T>(name, version, instanceId, input)` and fixed child instance
  ids, and waits only on durable timers (`context.CreateTimer`). To wait for the test, it calls
  `context.ReceiveEvent<T>(eventName, timeout)`, which races the wait against a durable timer of its own (an
  `EventReceiveTimeoutException` when the timer wins) and buffers an event that arrives before the wait starts; the test
  raises the event with `NetTillerWorkerHost.RaiseEventAsync(instanceId, eventName, payload)` (the payload must not be
  `null`). `LinkFaultWorkflow` is the worked example.
- Do not mutate a node another test of the class owns; do not rely on the lab being fresh.
