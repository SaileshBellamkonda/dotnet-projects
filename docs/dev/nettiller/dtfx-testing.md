# NetTiller on DTFx — testing

## Testing

The Durable Task layer of NetTiller has three test projects and the RESTCONF and NETCONF satellites have one each, listed with the rest of the stack in
[the DTFx samples and tests](../dtfx/internals.md#samples-and-tests). The integration project uses the traits (`Docker`, `Slow`, `ContainerLab`,
`Lab`, `Perf`) and the skip-or-fail rule of the other NetTiller integration projects, which [Running the
tests](testing.md#131-running-the-tests) and [Docker-backed test
tiers](../development-process.md#docker-backed-test-tiers) describe; this section is what is specific to the Durable
Task projects. No test counts are listed here; the runner's `--list-tests` option with the filter of a step prints the
current number. The two unit-test projects run in the `test-nettiller-engines` job of CI, one step each; the integration project has
jobs of its own (below).

| Project | Path | Covers |
|---|---|---|
| `NetTiller.DTFx.Tests` | `test/nettiller/DTFx` | The contracts and their shapes, the planners, the nine orchestrations on the harness below, the failure reading and the source gates. Hermetic. |
| `NetTiller.DTFx.Activities.Tests` | `test/nettiller/DTFx/Activities` | The activities of [Durable Task activities](../../guide/nettiller/durable-task/activities.md#durable-task-activities): execution, request checks, failure mapping, output policy, scrubbing, logging and tracing, the `Port/Profile` activity with its mapper, the write gate through a real client and the runner (`SessionDeviceRunnerGovernanceTests`), the registration with its start-up checks and repeats, and the contributed activities, orchestrations and `DeviceActivityRunner`. |
| `NetTiller.Protocol.RestConf.DTFx.Activities.Tests` | `test/nettiller/Protocol/RestConf/DTFx/Activities` | The RESTCONF activities against a fake RESTCONF client and device: registration and name policy, facade sufficiency and project closure, the contract shapes and their JSON, the shared failure and idempotency cases that the step tests also run, the no-secret rules, and the replay of an orchestration over the activities on an in-process Durable Task engine (`RestConfOrchestrationReplayTests`). Hermetic. |
| `NetTiller.Protocol.NetConf.DTFx.Activities.Tests` | `test/nettiller/Protocol/NetConf/DTFx/Activities` | The NETCONF activities against a fake NETCONF client, with the same groups as the RESTCONF row, and the `NetConf/ApplyWithVerification` orchestration and its replay on an in-process Durable Task engine. Hermetic. |
| `NetTiller.Integration.DTFx.Tests` | `test/nettiller/Integration/DTFx` | The orchestrations and the activities composed end to end over a real Durable Task server, gRPC and SSH ([The integration project](#the-integration-project)). |

```bash
dotnet test --project test/nettiller/DTFx/NetTiller.DTFx.Tests.csproj
dotnet test --project test/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.Tests.csproj
```

### The orchestration harness

`NetTiller.DTFx.Tests` references `NetTiller.DTFx`, `NetTiller.DTFx.Abstractions`, `NetTiller.DTFx.Activities` and
`NetTiller.Profiles` (for the mapper of the `Port/Profile` activity, whose internals it sees, and the reader of the
profiles) and `NetTiller.TestKit` (for `FrrVtyshCaptures` and `AllDrivers`, a registry with every vendor driver), and
sees the internals of `NetTiller.DTFx` and of the activities (`InternalsVisibleTo`). Its orchestration tests run on
`NetTillerOrchestrationHarness` (`test/nettiller/DTFx/Harness`): the real, in-process Durable Task engine (LLL EF Core
in-memory storage and the LLL worker, `AddNetTillerOrchestrations()`) against **fake activities**.
`FakeNetTillerActivities` implements the command and configuration activity interfaces over a `FakeFleet` (the fake
devices by host, the ordered call log and the highest number of calls in flight), registered for the default credential
domain and for each key in `HarnessOptions.Domains`. It answers the `Port/Profile` activity from `FakeFleet.PortProfiles`
(a plug-in platform is a profile added there; a `null` value is a platform without one) and, for a device type that is
not there, from the vendor profiles of `AllDrivers.Registry` through the reader of the profiles package
(`GetPortStateProfile`) and the mapper of the activity (`BuiltInPortProfiles`, in `Planning/`);
`FakeFleet.OnPortProfile` scripts the activity (it throws to fail it), and
`PortProfileCalls` counts its calls. The activity reaches no device, so it is not one of the calls of
`FakeFleet.Operations`. A `FakeDevice` is scripted and stateful: running and startup
configuration as lines, a line that contains `REJECT` is rejected, hooks (`OnProbe`, `OnDetect`, `OnCommand`, ...)
script a result or throw a `NetTillerFailure`, and a `FakePlatform` (`Classic`, `CiscoXr`, `Junos`, `PanOs`, `VyOs`,
`HuaweiVrpV8`) gives it the commit model of the platform of that name (candidate, commit, discard at the end of the
session, a save command only where the platform has one). `HarnessOptions` has `Domains`, `OrchestrationTypes` (to
register test orchestrations instead of the NetTiller ones), `ReplayAfterRun` (`true`) and `RunTimeout` (60 s).

Timers, retry intervals and polling run in real time, so the inputs of the tests use milliseconds. The engine keeps a
running orchestration in memory, so a live run never replays its body; the replay is proven offline. After a run, the
harness feeds the finished history of every execution of the instance (every `ContinueAsNew` execution) and of every
child orchestration it started, recursively, to a fresh `TaskOrchestrationExecutor` and compares the replay with the
live run: the same final status and the same result (the output, the new input of a run that continued as new, the
failure message of a failed run). A body that took a different decision on replay makes the executor throw. The tests
that pin the harness and the replay:

| Test class | Pins |
|---|---|
| `HarnessReplayCheckTests` | The replay check covers every kind of final execution (completed, failed, continued as new, terminated) and fails a deliberately non-deterministic probe orchestration. |
| `ReplayHarnessTests` | The harness is sensitive to non-determinism, and what `IsReplaying`, `NewGuid` and `CurrentUtcDateTime` do on replay. |
| `OrchestrationReplayCoverageTests` | One run per orchestration whose history carries the activities' failure data (the failure category and retry flag of a result, the three-state rollback, an unclassified port state, the port-state profile of the platform) replays to the same decisions; the set of scenarios is compared with the `ORCH_*` constants, so an orchestration without a scenario fails. |
| `OrchestrationRetryAuditTests` | Which activity calls are retried and which never are ([Catalogue](../../guide/nettiller/durable-task/orchestrations.md#catalogue)), the read of the port-state profile included. |
| `PortDownPluginPlatformTests` | A platform that no built-in descriptor knows (`acme_os`, whose descriptor carries a `PortStateProfile` as an extension) runs the port-down orchestration with the profile the activity served, and the decisions are the same on every run and on every replay: the profile is asked for once and recorded. |
| `OrchestrationInputFailureTests` | Each orchestration fails with one `ArgumentException` that names every fault, before any call, timer or child ([Input checks](../../guide/nettiller/durable-task/orchestrations.md#input-checks)). |
| `HarnessDiscardModelTests` | The fake worker models `DiscardCandidateOnError` and the retained line count of a rejected line like the real one. |

The other classes of the project: `OrchestrationCatalogTests` (names, versions, conventions and registration),
`OrchestrationDtoSerializationTests` and `DeviceDtoSerializationTests` (round trips through the typeless converter and
the shape rule of [DTO conventions](../../guide/nettiller/durable-task/activities-conventions.md#dto-conventions)), `NetTillerActivityContractTests`, `NetTillerFailureTests`,
`NetTillerFailureSurfacingTests`, `DeviceRequestValidationTests`, `CommitPushDtoTests`, `CommitTimeoutContractTests`,
`OrchestrationRepeatedRegistrationTests`, the
orchestration classes of `Orchestrations/` (device and fleet runs, push, push output limit and rollback states, the
commit model, the wait, the port-down orchestration per platform family and through the failures of a bounce) and `SourceHygieneTests` ([Replay
safety](../../guide/nettiller/durable-task/orchestrations.md#replay-safety)).

### The integration project

`NetTiller.Integration.DTFx.Tests` (namespace `GoldBull.Integration.NetTiller.DTFx`, with the lab classes in
`GoldBull.Integration.NetTiller.ContainerLab`) runs the **real** `NetTiller.DTFx` orchestrations and
`NetTiller.DTFx.Activities` activities composed end to end in one test process, through their public surface only (no
`InternalsVisibleTo`, nothing from `samples/`): an in-process Kestrel (h2c, port 0) Durable Task gRPC server over EF
Core storage, a worker host that calls `AddNetTillerOrchestrations` and `AddNetTillerActivities` for three credential
domains (the default one, `lab` with its own account, and `badpin` with a host-key pin that never matches), a task-hub
client over real gRPC, the real Core client and SSH transport, and real SSH devices. It references `ContainerLab` and
`NetTiller.ContainerLab` (for the kernel-backed port-down suite and the lab classes), `NetTiller.Core`,
`NetTiller.Governance.DenyLists` (for the denial classes), `NetTiller.Templates.TextExtract`, `NetTiller.DTFx`,
`NetTiller.DTFx.Activities` and `NetTiller.TestKit`, which holds the scripted-server fixtures (the OpenSSH target and lab
fixtures included), the transcript simulators and the captured FRR status text; the Docker engine probe comes from
`ContainerLab.Testing`, which the TestKit references. Its test-only packages are FxSsh,
`LLL.DurableTask.EFCore.PostgreSQL` and the LLL in-memory, gRPC server and gRPC client packages; its containers come from
Berth. The TestKit grants the project access to the TestKit's own internals ([Test
doubles](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)). Both worker hosts add every
vendor driver and every template pack (`DtfxHost` with `AddEveryDriver`, the lab host `NetTillerWorkerHost` with the
TestKit's `AddNetTillerWithDefaultDrivers`), which is how the lab classes of FRR, VyOS and the other platforms get their
drivers.

| Folder | Content |
|---|---|
| `Fixtures/` | `DtfxHost` (server, worker, client; restartable worker and server; bounded polls) with `DtfxHostOptions` (`Domains`, `ConfigureCore`, `ConfigureSsh`, `AddTelnetDomain`, `ConfigureTelnet`, `ConfigureActivities`, `ConfigureServices`, `ExtraOrchestrations`, `WorkItemLockTimeout`, `PostgresConnectionString`, `LinuxRunningConfigCommand`, `StartWorker`), `DtfxFixture` (one host per test class), `ConfigStore` and `SimulatedDevices` (stateful devices), `DtfxHistory` and `SecretScan`, `PostgresFixture`, `TelnetGateFixture`, `ActivityProbeOrchestration` (a test-only orchestration that schedules one activity by itself), `Ports/` (the simulated port-down matrix), `Kernel/` (the kernel-backed port-down suite) and `AssemblyFixtures.cs`. `HoldLatch` and `BestEffortCleanup` (runs the cleanup of a test without letting its failure replace the failure of the test) are in `NetTiller.TestKit` (`Live/`). |
| `Orchestrations/` | **Hermetic** (no Docker): `Device/WaitUntilReachable` (`DeviceWaitOrchestrationTests`), `Device/RunCommands` (`DeviceRunOrchestrationTests`), `Fleet/RunCommands`, `Config/Backup` and `Fleet/Backup` (`ConfigBackupOrchestrationTests`), `Config/Push` (`PushOrchestrationTests`, `CommitPushOrchestrationTests`, `VyosCommitPushOrchestrationTests`, `NokiaSrlCommitPushOrchestrationTests`), `Fleet/Push`, the simulated port-down matrix (below), retry semantics (`RetrySemanticsTests`), keyed domains, the gate and the timeouts (`GateAndTimeoutOrchestrationTests`), the Telnet gate (`TelnetGateOrchestrationTests`), worker restart (`WorkerRestartOrchestrationTests`), and the secrecy and size checks (`HistoryHygieneOrchestrationTests`). The Docker-tier classes of this folder are `DirectActivityCallTests` (the activities that no product orchestration schedules, `File/Upload`, `File/Download` and `Config/Commit`, called through `ActivityProbeOrchestration` against a real OpenSSH server, with every refusal code and whether the refusal reached the server), `LabOrchestrationTests` (`Device/WaitUntilReachable` and `Device/RunCommands` against a lab server: a credential that stopped working or a host key that changed stops the orchestration after one attempt, a server that is merely full does not, and the failed logins in the log of `sshd` are the independent witness of how often the worker tried), the kernel-backed `PortDownKernel*Tests` and the denial classes: `GovernanceDenialOrchestrationTests` (the deny lists under a device run, a configuration push and a fleet push against a real OpenSSH server) and `PortDownGovernanceTests` (a denied bounce over the kernel-backed lab). Every denial row has a control worker whose list denies something else and runs the same input. |
| `Postgres/` | The Docker tier: `Device/RunCommands`, a fleet, worker restart and server restart over a real PostgreSQL container (`PostgresOrchestrationTests`), and `Device/RunCommands` and the `Config/Push` push against a real OpenSSH server (`OpenSshOrchestrationTests`); `PostgresFixtureTests` is hermetic. |
| `ContainerLab/` | The fixtures of the live lab tier (`ContainerLabNetTillerFixture`, `ClabLabs`, `NetTillerWorkerHost`, `ContainerLabCollectionDefinition`, the image and secret helpers) and the lab classes, one `Lab` trait per family (`VyOS`, `Mixed`, `SrLinux`, `Frr`, `MikroTik`, `PortDown`, `Fleet`, `FleetPins`, `JumpHost`, `Netem`, `SshdRestart`): fleets, jump hosts, network impairment, an `sshd` that restarts mid-orchestration, the deny lists against real nodes (`NokiaSrlGovernanceContainerLabTests`, `VyosGovernanceContainerLabTests`), explicit performance baselines of FRR, SR Linux and VyOS, the port-down orchestration against real nodes (a RouterOS node with no data link included, [`containerlab/labs.md` section 10.9](../containerlab/labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)). `NetTillerWorkerHost` takes a service-collection hook for a test that adds registrations. The fixtures and their own tests run in the hermetic leg. The Workflow project has a folder built the same way, which [The NetTiller integration tier](../containerlab/integration-tier.md#10-the-nettiller-integration-tier) describes (shared labs, one non-parallel collection, the deploy lock). |

**CI legs.** The project runs a hermetic and a Slow step in the `test-nettiller-dtfx` job, a Docker step in the
`test-nettiller-dtfx-docker` job, and five legs of the `test-clab-dtfx` job:

| Step or leg | Filter |
|---|---|
| hermetic | `--filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab --filter-not-trait Category=Slow` |
| Slow | `--filter-trait Category=Slow --filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab` |
| Docker | `--filter-trait Category=Docker --filter-not-trait Category=ContainerLab` |
| `test-clab-dtfx` (`vyos`, `mixed`, `srlinux`, `mikrotik`) | `--filter-trait Lab=VyOS`, `Lab=Mixed`, `Lab=SrLinux`, `Lab=MikroTik` |
| `test-clab-dtfx` (`other`) | `Category=ContainerLab` without those four labs and `Lab=Gated` |

The performance rows carry the `Slow`, `ContainerLab` and `Perf` traits and run only on request
(`--filter-trait "Category=Perf" --explicit only`). The Slow step excludes `Docker`, so the kernel-backed classes of the
slow drivers, which carry both traits, run in the Docker step.

What the tests establish that the in-process harness of `NetTiller.DTFx.Tests` cannot: the DTOs and results cross a real
gRPC wire; the keyed task names are `lab/NetTiller/...`; the failure data reaches the orchestrations as `[NT:Code]`
reasons and decides retries (`RetrySemanticsTests` count the `TaskScheduled` events of the history: `ConnectFailed` and
`Timeout` run the activity again up to the limit, permanent failures run it once, and a configuration the guard refuses
is sent at most once); the Telnet gate with Telnet switched off (a refusal after one attempt, and a wait that gives up at once with a final
failure); the commit-model flow (a change without `CommitAfter`
is refused as `ConfigRejected` before a device sees a line, and an unconfirmed commit is read back on durable timers
into `Applied`, `NotApplied` or `Unknown`); the per-device session limit serializes two orchestrations on one device and a slot
that stays taken fails as `DeviceBusy`, which is retried; the activity timeout ends a hung device as `Timeout`; a
single-device domain with request overrides off still runs its orchestrations; the unknown device state after a push
(the advice first, `Failed`) and an unclassified port state (`Unverifiable`, nothing sent); the histories, results and
logs of a mixed workload hold none of the configured passwords, enable secrets or private-key markers (every run is
scanned, and one test scans the whole tree of instances); and no history event grows with the device's output.

**The port-down matrices.** Two suites run the real `NetTiller/Port/Down` orchestration, the real activities and drivers
and a real SSH server; they differ in where the interface state lives.

- *Simulated devices* (`Fixtures/Ports`, the `PortDownSimulated*Tests` classes; no Docker). `SimulatedPortDevices` wraps
  the transcript simulators so that what one SSH session configures is what the next session reads: an `IInterfaceState`
  table (exists, administratively up, carrier, err-disabled) is rendered into each platform's status text
  (`PortStatusRenderer`) and changed by the platform's shutdown and no-shutdown lines. A commit-model platform stages a
  change per session and applies it only at the commit; `PortFaults` loses a commit before or after the device applies
  it (the SSH connection drops at the commit line), makes the device refuse the shutdown line with its own error text,
  or prints a status text of its own (`StatusText`). One class per platform (IOS, NX-OS, EOS, ASA, IOS-XR, Junos, Linux,
  Huawei VRP and VRPv8, VyOS, FRR, SR Linux, RouterOS; separate classes so that xunit runs them in parallel) runs the
  same scenarios: already up, not found, admin down, err-disabled where the profile has a pattern, diagnose only, restored,
  still down, flapping, recovered without action, planned, the built-in deny list, a deny pattern, an allow-list miss,
  the Linux allow requirement, the shared-candidate opt-in, a rejected shutdown, short names and duplicates, an
  unclassified status text, and a commit lost before or after the device applied it, on the shutdown or on the no
  shutdown. Further classes cover the diagnose-only platforms (PAN-OS, Fortinet), groups of device types that end
  without a bounce (no profile, which includes a name with a protocol suffix), and
  detection. `PortSimulationTests` fails when a
  platform case is run by no class or by two. RouterOS has no row for an abbreviated name or for err-disabled (it accepts
  the exact name only and has no such state). The honest limit: the status text is ours (FRR, SR Linux and RouterOS render
  their captured text), so the matrix proves the orchestration, the activities, the drivers, the configuration-mode wrapping,
  the commit handling and the policy for each vendor, not that a pattern matches what a real device prints.
- *Kernel-backed* (`Fixtures/Kernel`, the `PortDownKernel*Tests` classes in the Docker tier, and hermetic twins
  `PortDownKernelFake*Tests` over `FakeIpKernel`). The vendor CLI is still a simulator, but the interface state behind
  it is the link of a veth pair in a throwaway two-node Alpine lab (`alpine:3.20`, BusyBox `ip`): a shutdown line
  becomes `ip link set dev ... down` in the lab, the status text of the Linux case is what `ip link show` printed, and
  the end of a row is asserted on the kernel's own status of both ends. It proves that the orchestration reacts to real
  link changes (the carrier follows the peer). The rows skip when no engine answers and fail when the lab cannot be
  brought up on one that does. The state reads the kernel once per snapshot (300 ms by default) and a write discards the
  snapshot before it returns (`KernelSimulationTests`). The lab image has no `ethtool` and its BusyBox `ip` has no `-s`,
  so the diagnostics of the simulated platforms keep the simulators' marker text.

**Stateful devices.** Every activity opens a new SSH connection and the transcript simulators start from scratch on each
one, so what a push changed would be invisible to its own verification. `ConfigStore` keeps the state of one simulated
device across connections; `SimulatedDevices` wraps the simulators (the wrapper only refreshes their canned `show`
output before a line and copies their applied lines to the store afterwards) for a Linux host (a file with `cat`, `echo
>>` and `sed -i`, and a readiness probe, `cat /etc/app.ready`, that prints `pending` for the first
`ConfigStore.PendingReadinessReads` reads and `ready` after them), Cisco IOS (a configuration with secrets and lines
that change on every read), and Junos, IOS XR, VyOS and Nokia SR Linux (a candidate, and a store that only a commit
changes). `ConfigStore.Fault` (`CommitFault`) makes a commit fail to answer, either without executing it
(`NeverExecuted`, a hung session) or after executing it (`ExecutedButSilent`). `HoldLatch` keeps one command of a device
unanswered until the test releases it, to hold a session slot for exactly as long as a test needs.

**No sleeps.** Every wait is a poll with a deadline (`DtfxHost.PollAsync`, checked every 100 ms and ending as soon as
the condition holds); the one thing a poll cannot prove, that something does not happen, is `DtfxHost.HoldsAsync`, which
can only pass wrongly on a slow machine, never fail wrongly. Durable timers (retry intervals, verification intervals)
are real time, so every test shortens them to a few seconds and bounds its verification and reconcile windows. No test
asserts how many polls fit into a window, because that would depend on how long each connection takes. Each host and
each scripted server is disposed by its test, ports are always 0, and the Postgres tier gives every host its own
database.

**Many hosts at once.** xunit starts one test collection per core, so a whole run on a 32-core machine has about 32 hosts
(each a server, a worker, a client and scripted devices) at work within the same few seconds. Two settings of the test
process keep that burst from distorting the tests, and each has a hermetic test that guards it. The project runs on the
server garbage collector (`ServerGarbageCollection` in the project's `Directory.Build.props`, `ServerGarbageCollectionTests`): with the
workstation collector the process was paused for 5.6 s of its first 10.6 s and for 25 s of a 193 s run (about 1300 gen0
and 630 gen1 collections), which stretched the first probe of a refused connection from 0.15 s alone to 3.4 s, and the
server collector paused it for 4 s of the whole run. `ThreadPoolFloor` (an assembly fixture, `ThreadPoolFloorTests`)
raises the minimum of the thread pool to 1024 worker threads. Without it the burst left up to about 650 work items queued
for up to 10 s while a dedicated thread kept time and the CPU stayed below 51 %: the pool threads were waiting for
something other than the CPU, which is consistent with the synchronous waits of the SSH library on pool threads (not
proven), and above its minimum the pool adds a thread only about every half second. A test therefore must not assume a
window of a few seconds holds more than one round trip of a host; give a wait the time it needs, not the time it takes on
an idle machine.

**A failed run explains itself.** `DtfxRun.Completed` and `DtfxRun.Expect` fail with the history of the instance event
by event (the time, the type and the ids of each), what the worker and the server logged during the run (the dispatchers
of the framework at `Debug`, so a work item that is handed out twice shows as two fetches of one instance) and the stalls
of the process (`StallRecorder`: a thread or the pool that woke more than half a second late, and the pauses of the
garbage collector). A count or a value that depends on timing is asserted with `Expect`, so a failure shows the run and
not only the number.

**Slow platform and restart tests.** The `vyos` driver settles the channel after the prompt, so a session costs more
than on the three fast commit-model types, and the tests that would open many sessions use Junos, IOS XR and Nokia SR
Linux (`SimulatedDevices.FastCommitModelTypes`) and VyOS has a class of its own. A worker that is stopped (or dies)
while it holds an orchestration leaves that instance locked in storage until the lock expires, because the call that
releases the instance is one its own shutdown cancels. The restart tests therefore shorten the server's work-item locks
(`DtfxHostOptions.WorkItemLockTimeout`, which sets `EFCoreOrchestrationOptions.OrchestrationLockTimeout` and
`ActivtyLockTimeout`) and keep their own activities to a few seconds. Do not shorten the lock below the longest activity
of a test: the storage lets an activity's lock run out at the same setting, and an activity that outlives it is run
twice, which can corrupt the history of its orchestration. That is behaviour of the LLL storage, not of NetTiller, and a
production worker whose activity outlives the storage lock may meet the same thing
([the work-item lock timeout](../../guide/dtfx/index.md#3-the-work-item-lock-timeout-must-be-set-for-long-activities)); the port-down and lab hosts
therefore set the lock timeouts to ten minutes (`PortDownFixture` and `KernelPortDownFixture` through
`WorkItemLockTimeout`, `NetTillerWorkerHost` on the storage options directly).
The classes of the slow drivers and the commit-lost classes carry `[Trait("Category", "Slow")]`; `--filter-not-trait
"Category=Slow"` leaves them out.

**Run it.**

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # containerlab labs on Rancher Desktop/WSL
export GB_BERTH_HOST_OVERRIDE=127.0.0.1          # Berth containers, only if their ports are not reachable
P=test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj

dotnet test --project $P                                                                              # everything (Docker and lab tiers run when an engine answers)
dotnet test --project $P --filter-not-trait "Category=Docker" --filter-not-trait "Category=ContainerLab" --filter-not-trait "Category=Slow"   # hermetic
dotnet test --project $P --filter-trait "Category=Slow" --filter-not-trait "Category=Docker" --filter-not-trait "Category=ContainerLab"   # slow drivers and restart tests
dotnet test --project $P --filter-trait "Category=Docker" --filter-not-trait "Category=ContainerLab"  # Docker tier: PostgreSQL, OpenSSH, kernel-backed port-down
dotnet test --project $P --filter-trait "Lab=VyOS"                                                    # one lab family
DOCKER_HOST=unix:///nonexistent.sock dotnet test --project $P                                        # no engine answers: the Docker and lab tiers skip with a reason
```

The environment variables are those of the standalone project (`NETTILLER_IT_HOST` and its companions for the OpenSSH
tests, `NETTILLER_IT_OPENSSH_IMAGE`, `NETTILLER_IT_TRACE`, `GB_BERTH_HOST_OVERRIDE`, `TESTCONTAINERS_HOST_OVERRIDE`; [the standalone integration
project](integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone)) plus
`NETTILLER_IT_POSTGRES_IMAGE` (default `postgres:16-alpine`), `NETTILLER_IT_VYOS_IMAGE` and
`NETTILLER_IT_MIKROTIK_IMAGE` ([ContainerLab testing](../containerlab/testing.md#11-testing)). `PostgresFixture` starts one
PostgreSQL container per test run,
only when a Docker-tagged test asks for a database (the container carries the label
`goldbull.nettiller.it=dtfx-postgres-tests` and Berth's watchdog removes it), creates a database per host, and
never throws. It follows the skip-or-fail rule of the Docker tiers: when no Docker engine answers the tests skip with
the reason and the host override hint, and when the engine answers everything else fails them: a
container that cannot be created or started (or whose start exceeds its 120 second bound), and one that started but does
not accept a connection (retried for up to 30 seconds). So does a `NETTILLER_IT_POSTGRES_IMAGE` that is not a valid image
reference, decided before Docker is contacted (no container is created); a blank value means the default image and a
padded one is trimmed. The container, the connection probe and the timings come in through an internal constructor
(`IPostgresContainer`), so `PostgresFixtureTests` drives these rules with a fake container, without Docker or a server.
The provider creates its own schema in the empty database on first start. The OpenSSH tests write only files of their
own under `/tmp` and need `NETTILLER_IT_ALLOW_WRITES=1` against a bring-your-own host; the Linux push there logs in with
the container's `sudo` password as the enable secret, because the Linux driver enters configuration mode with `sudo -s`.
The command test that only reads never gets the secret and asserts it ran as the login user, so it does not elevate on a
host it may not write to.

Known limits of the simulated devices: the shared scripted server sends whatever is readable in one SSH data packet and
FxSsh refuses a packet of about 32 KB and more, so a command with a long output (`SimulatedDevices.Bulk`) is delivered
in pieces; the predicate of `ScriptedServerOptions.Stall` receives each line **with its terminator**; and a scripted
device proves the wiring and the flows, not a vendor's behaviour.
