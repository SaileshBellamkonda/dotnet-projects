# NetTiller — integration tiers

### 13.6 The standalone integration project (`test/nettiller/Integration/Standalone`)

`NetTiller.Integration.Standalone.Tests` tests the standalone product (no workflow engine) through its **public API
only**, over real SSH. It references only `NetTiller.Core`, `NetTiller.Templates.TextExtract`, the four
`NetTiller.Governance` projects and `NetTiller.Resilience`, the lab library `ContainerLab` (the router labs of the live
tier) and the shared test library `NetTiller.TestKit` (which brings the SSH and Telnet transport packages, the umbrella
`NetTiller.Drivers`, `NetTiller.Testing` and `ContainerLab.Testing`), plus the ASP.NET Core shared framework and the
test-only package FxSsh (MIT), and has no `InternalsVisibleTo` access to any product project;
the test library grants it access to the test library's own internals. `Architecture.Tests` asserts that this list of
nine projects stays exactly as it is and that no workflow-engine or Durable Task project or package is reachable through
any of them. It runs in
the default `dotnet test` and in CI (the `nettiller-standalone` test group runs its hermetic part and its Docker tier as
separate steps and `live-*` runs its live tier; see [the CI pipeline](../ci.md#ci-pipeline)).

| Folder | Content |
|---|---|
| `Fixtures/` | `StandaloneApp` and its fixture, the clients and rigs of the tests (`ScriptedClient`, `ScriptedRig`, `TargetClient`, `LabClient`, `LeakRig`), the Telnet lab (`TelnetLabFixture`, `TelnetLabImage`), the jump host bastion fixture, `RegisteredScenarios`, small helpers (`Eventually`), the recorder, scrubber, replay and checks of the [recorded session fixtures](#recorded-session-fixtures) (with their committed files under `Transcripts/`), and the hermetic `MikroTikCaptureParsingTests` (the MikroTik templates of the default templates against the captured RouterOS 7.23.8 output, over a scripted transport and without SSH). `ScriptedSshServer`, `DeviceScenarios`, `SshTargetFixture` and the lab fixtures (`SshLab`, `SshLabFixture`, `SshLabScripts`) are TestKit types, as are the transcript simulators; `DockerEngineProbe` comes from `ContainerLab.Testing`. |
| `Ssh/` | **Scripted-tier** tests: connect, probe, host-key pinning, credential domains, commands, large output, enable, detection, configuration (`Families/` has a class per platform), file channels, snapshots and session safety for every SSH driver, the output-flood and the device-text leak proofs (below), and `RecordedFixtureSshReplayTests` (a recorded fixture served over real SSH). |
| `Telnet/` | The scripted tier over Telnet: `ScriptedTelnetServer` plays the transcript simulators behind a Telnet login, for the Telnet login, commands, session log and transfer, and for the refusal when a domain does not opt in. |
| `Docker/` | **OpenSSH-tier** tests against a real OpenSSH server (`[Trait("Category", "Docker")]`: commands, writes, detection and the deny-list denials), and the lab rows (below). |
| `Governance/` | The governance projects combined in one host, and the unverified marks of the deny lists ([governance rows](#governance-rows)). |
| `Hosting/` | The standalone-host proof: a real `WebApplication` and a Generic Host worker. |
| `Live/` | The live tier, Core and `ContainerLab` only: `LinuxLiveTests` (the whole life of a session against a real `sshd`) and one class per router lab (`VyosLiveTests`, `FrrLiveTests`, `SrlLiveTests`, `MikroTikLiveTests`: open and a show command, a configuration set read back, the commit model of the platform, a rejected command, detection without a hint (not for RouterOS), a cancellation within a second, close and two sessions to one node; `MikroTikLiveTests` adds the identity and its prompt, the export, listings and port flags, the lines after a rejected line, a cancelled command and the question of a missing argument; traits `Category=Docker`, `Category=ContainerLab` and `Lab=`, guarded by `LiveTraitCoverageTests`), and the explicit performance baselines (`LinuxPerfBaselineTests`, `Category=Perf`). The router classes run in the `live-*` job of CI, one leg per lab family (`Lab=MikroTik`, and `other`). `AristaEosLiveTests` (cEOS) and `CiscoIosLiveTests` (IOL) are the opt-in Gated tier (`Lab=Gated`, images supplied by the user and never pulled, never selected by CI, written from the drivers and not yet run against a real image; [`containerlab/labs.md` section 10.10](../containerlab/labs.md#1010-the-gated-tier-ceos-and-cisco-iol)). The Gated rows take their output parser from a container with the default drivers and templates, and their configuration normalizer from one with the default drivers (`TestNormalizers`). |

The transcript simulators (`*Script.cs`, `ScriptedDeviceTransport`, `ScriptChunk`) and the scripted-server fixtures are
not part of this project: they live in `NetTiller.TestKit` ([section 13.2](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)),
which this project references; the manual clock, `ManualTimeProvider`, is in `NetTiller.Testing`. The project registers the `SshTargetFixture` and the jump host bastion fixture as assembly fixtures
(`Fixtures/AssemblyFixtures.cs`, `Fixtures/JumpHostBastionFixture.cs`).

**Scripted tier: the scripted device over real SSH.** `ScriptedSshServer` is an in-process FxSsh server on a free
loopback port, with password authentication, one ECDSA host key and a shell channel played by one of the simulators.
FxSsh cannot bind port 0 and report the port, so the server asks the system for a free port with a throwaway listener,
releases it and starts FxSsh on it. A bind failure is retried on a new port with a fresh server instance, up to five
attempts, and a process-wide set of the ports the running servers hold keeps parallel test classes from picking the same
one; a collision with another process's FxSsh server would be silent (`ScriptedSshServer` remarks). A new simulator instance serves every
connection, and a test can inspect what each device received (`Applied`, `Running`, `Commits`, `SaveCount`). The
simulators run on a fake clock that the server advances, so delayed transcript chunks cost no real time, but the driver
under test runs in real time. FxSsh has no keyboard-interactive login, no Ed25519 host key, no server that offers only
legacy key exchange and no SCP, so those paths stay in the hermetic tests or in the OpenSSH tier. The server sends an
answer larger than 16 KB in several channel-data packets (FxSsh refuses one of about 32 KB and more), answers the
client's channel close with its own like a real server (otherwise SSH.NET waits its one-second `ChannelCloseTimeout` on
every client-initiated close), and hands its `Stall` predicate each line with the `\n` terminator (see
`ScriptedServerOptions.Stall`). `DeviceScenarios` maps every device type of `AllDrivers.Registry` whose platform accepts
the transport-authenticated login (`AcceptedLogins`) to a simulator; `ScriptedDeviceCatalogueTests` fails when such a
device type is registered that has no scenario, so a new driver cannot silently miss the suite. Add the scenario there.
The server and the channel-data tap that keeps what a client sent (it reads a private field of FxSsh, for which there is
no public API) stay internal to the TestKit.

**Playing a recording over SSH.** The shell pump drives any `IDeviceTransport`: `ScriptedSshServer.Over(transportFactory,
options)` starts a server whose shells are played by the transports a factory makes, and `ReplaySshServer` uses it to
serve a recorded transcript (one `ReplayTransport` per accepted shell, so every connection replays the recording from its
start; tolerant mode by default; the pump window is raised to cover the longest recorded delay, up to 15 minutes). A line
the recording does not expect ends only that channel; its masked diff is in `Mismatches`, not on the wire and not in
`Errors`. The passwords of the accounts and the secrets the caller names mask the client's text. Only whole lines reach
the transport (a write without a line end is held), strict mode cannot match a recording that holds a carriage return,
and a recorded close does not hang up the channel.

Every wait in a test is bounded: each test has a hard `Timeout` and a linked cancellation source, the server stops its
pumps on dispose, and its shutdown is bounded. Set `NETTILLER_IT_TRACE=<file>` to append every typed line and every chunk
the simulated device printed, with time stamps, to a file (run with `--max-threads 1` to keep the trace of one test
together).

**Floods and device text.** `ScriptedOutputLimitTests` floods a session with more output than `MaxBufferedOutputLength`
allows (limits of 2 048 and 8 192 characters; the scripted server sends 16 KB packets, so the transport overflows on the
first packet and no pause is needed to leave the output unread): the call fails with a
`DeviceOutputLimitExceededException` whose `Limit` is the limit and whose message and `ToString()` hold none of the
output, promptly; the connection is closed and the device slot released (the next command runs); a normal command passes
at the same limit first; and a connection limit lower than the limit of one command is still enforced by the transport,
which is the proof that the option reaches the SSH transport (the transcript tests have no SSH transport).
`OpenSshTargetTests` has the same flood test against a real OpenSSH server (`Docker/`: a read-only command that prints
256 KiB without a line break, so it is safe on a bring-your-own host). `ScriptedDeviceTextLeakTests` is the integration
proof of the exception and log hygiene of [section 9](../../guide/nettiller/09-security-model.md#9-security-model): the in-process server plays a device that
sends a marker string in an SSH disconnect message (right after the key exchange, right after the login, on the jump
host too, and on an exec request), in an SCP error line, and as a disconnect on an open shell, and the tests assert that
the marker is in neither the message nor `ToString()` (inner exceptions included) of what NetTiller throws nor in any
captured log entry. Each connect, SCP and jump-host test carries two proofs that it can fail: a plain SSH.NET client
shows that the marker really reaches the SSH stack, and the server records that the fault happened. What FxSsh cannot do
is not proven here: it cannot send the reason of a refused channel (the unit tests of `NetTiller.Protocol.Ssh.Tests` cover that
text), and the description of a disconnect message that arrives on an open shell never surfaces in SSH.NET 2026.0.0 at
all (its write and read fail with `Client not connected.` or an `ObjectDisposedException`), so the two open-shell tests
are regression guards, not leak detectors.

A client call returns as soon as the client is done, which can be before the scripted server has processed the last
bytes the client sent, so a test never asserts a server-side effect of the client's last write (the device saw the
logout, a connection closed) at once: it polls with `Eventually.TrueAsync` (or `ScriptedSshServer.WaitUntilIdleAsync`)
up to `TestTime.Soon`. Effects that precede the reply (a configuration line applied, a commit executed, a login) are
deterministic and asserted directly. Wall-clock upper bounds are generous (several times the typical duration; the
cancellation regression uses 15 s against about 2 s, because it has to tell that from a 40 s read timeout); anything
that must be exact is tested on the fake clock in `NetTiller.Core.Tests`.

**OpenSSH tier: a real OpenSSH server.** `SshTargetFixture` is an assembly fixture that does nothing until a Docker-tagged test
asks for the server. It lives in the TestKit, which `NetTiller.Core.Tests`
([section 13.5](testing.md#135-integration-tests-against-a-real-ssh-server)), `NetTiller.Protocol.Ssh.Tests` and
`NetTiller.Integration.Workflow.Tests` reference too, so all of them resolve their server the same way. It resolves it in this
order:

1. **Bring your own**: `NETTILLER_IT_HOST` is set. The required settings are `NETTILLER_IT_HOST_KEY`
   (the SHA-256 fingerprint, for example the output of `ssh-keygen -lf <host key>.pub`; the tests always pin it and
   never accept an unknown key),
   `NETTILLER_IT_USER` and `NETTILLER_IT_PASSWORD`. The optional ones are `NETTILLER_IT_PORT` (22), `NETTILLER_IT_SECRET`
   (the `sudo` or enable secret), `NETTILLER_IT_DEVICE_TYPE` (`linux`). Only the read-only tests run against it unless
   `NETTILLER_IT_ALLOW_WRITES=1` (SCP upload and overwrite, `sudo` elevation, anything that changes the host; the jump
   host test, which reconfigures `sshd`, never runs against it, and against a container it uses one of its own,
   `JumpHostBastionFixture`, never the shared server, and ready by the same bounded poll through the bastion). A host
   that is set but unusable fails the tests instead of skipping them: incomplete settings, a `NETTILLER_IT_PORT` that is
   not a port number (1 to 65535), no answer within 20 seconds, a rejected pin or login, and an exception while probing
   it. Connection-level errors are retried for a moment; a rejected host key or login is not, because it cannot heal and
   repeated login failures count against the source address on OpenSSH 10.3.
2. **Berth container**: `lscr.io/linuxserver/openssh-server` at a pinned tag (replace it with
   `NETTILLER_IT_OPENSSH_IMAGE`), with `SUDO_ACCESS=true`. The host-key fingerprint comes from
   `ssh-keygen -lf /config/ssh_host_keys/ssh_host_ed25519_key.pub` run inside the container and is cross-checked against
   what `TestConnectionAsync` reports.
3. **Skip**: only when no Docker engine answers and no host was named, with the reason as the skip message.

**There is no switch for the container tier: the Docker engine is detected.** `DockerEngineProbe` (in
`ContainerLab.Testing`) pings the engine once per process with a 5 second limit, using the same `DockerClientBuilder`
client as the `ContainerLab` tests, so it follows `DOCKER_HOST` and the active Docker context (the answer is cached per
value of `DOCKER_HOST`). The fixture never throws, and it tells a skip from a failure. The order is: a bring-your-own
host (any problem with it is a failure); a `NETTILLER_IT_OPENSSH_IMAGE` that is not a valid container image reference (a
failure, decided before Docker is contacted: parsing a reference needs no daemon, and a skip would hide the mistake; a
blank value means the default image); the engine probe (**no answer is the one skip**); the container start, bounded at
60 seconds; the pinned connection with the container's own host key. Once the engine has answered, everything that goes
wrong is a **failure**: no image that can be pulled, a start that times out, a container
that started and cannot be reached with its own host key or whose key cannot be read, because a skip would let the whole
Docker tier disappear unnoticed. The PostgreSQL container of the workflow integration project and the lab fixtures below
follow the same rule. To leave the tier out on purpose, use `--filter-not-trait "Category=Docker"`, or point
`DOCKER_HOST` at a socket that does not exist (no engine answers, so the tier skips).

| Variable | Meaning |
|---|---|
| `NETTILLER_IT_HOST`, `NETTILLER_IT_HOST_KEY`, `NETTILLER_IT_USER`, `NETTILLER_IT_PASSWORD` | Bring-your-own host (all four required). |
| `NETTILLER_IT_PORT`, `NETTILLER_IT_SECRET`, `NETTILLER_IT_DEVICE_TYPE` | Optional settings of the bring-your-own host. |
| `NETTILLER_IT_ALLOW_WRITES` | `1` allows the tests that change a bring-your-own host. |
| `NETTILLER_IT_OPENSSH_IMAGE` | Replaces the pinned OpenSSH image. A blank value means the default; a value that is not a valid image reference fails the tests, and so does a well-formed image that cannot be pulled (a start failure on an engine that answers). |
| `NETTILLER_IT_VYOS_IMAGE` | Replaces the VyOS image of the live tier (`ghcr.io/gold-bull/vyos-stream:latest` by default). An image that the registry denies or does not know skips the VyOS class; any other pull failure fails it. |
| `NETTILLER_IT_MIKROTIK_IMAGE` | Replaces the RouterOS image of the live tier and of the workflow and Durable Task lab tiers (`evilfreelancer/docker-routeros@sha256:f8a8...`, RouterOS 7.23.8, pinned by digest, by default). A blank value means the default. An image that the registry denies or does not know skips the RouterOS classes; any other pull failure fails them. The exact-version assertion applies to the default image only. |
| `NETTILLER_IT_TRACE` | A file that receives the scripted server's line-by-line trace. |
| `NETTILLER_IT_RECORD` | A directory that receives the recorded session fixtures of the live tier ([recorded session fixtures](#recorded-session-fixtures)); unset writes nothing. |
| `GB_BERTH_HOST_OVERRIDE` | A Berth setting: the host of the published ports of the OpenSSH, telnet and PostgreSQL containers. Never set by the code; see below. |
| `TESTCONTAINERS_HOST_OVERRIDE` | The same for the containerlab helper and its labs (`ContainerLab` reads it). Never set by the code; see below. |

**Rancher Desktop and WSL.** A published port is looked up on the local host unless an override or a network engine
says otherwise ([Testcontainers and Docker](../development-process.md#testcontainers-and-docker)). The router classes of
the live tier fail at once on a WSL kernel without `TESTCONTAINERS_HOST_OVERRIDE`, and the failure reasons name that
variable; a Berth container reads `GB_BERTH_HOST_OVERRIDE` instead. Rancher
also forwards only Docker-assigned host ports to WSL, which the lab fixtures account for
([forwarded host ports](../containerlab/testing.md#151-only-docker-assigned-host-ports-are-forwarded)).

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # containerlab labs on Rancher Desktop/WSL
export GB_BERTH_HOST_OVERRIDE=127.0.0.1          # Berth containers, only if their ports are not reachable
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj                                   # everything
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-trait "Category=Docker"      # only the Docker tier
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-not-trait "Category=Docker"  # everything but the Docker tier (no Docker is touched)
DOCKER_HOST=unix:///nonexistent.sock dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj   # no engine answers: Docker tests skip
```

**Lab rows: a server that is changed on purpose.** Five classes of `Docker/` run against a server that the class alone owns,
and each puts back what it changed (in a `finally` block), so a failed test cannot poison the next.
`SshLabFixture` wraps a `SshTargetFixture` that nobody else shares (so it follows the gating above and skips a
bring-your-own host); `SshLab` changes the `sshd` of the `linuxserver` image with commands run in the container
(configuration, host keys, which live in `/config/ssh_host_keys` and not in `/etc/ssh`, the account password, authorized
keys, processes) and ends every wait on an observed fact (a log line, the key the port serves) instead of a pause. Every
configuration it applies carries `PerSourcePenalties no`, because OpenSSH 10.3 penalizes a source address for failed
logins and these rows fail on purpose from one address. The four `sshd` classes share `SshLabCollection`, so two lab
containers are never up at once and the timing-sensitive rows do not run under their neighbours' load.

| Class | What it establishes |
|---|---|
| `AuthMatrixTests` | Public-key authentication (ed25519 and RSA, OpenSSH and PEM format, inline and from a file, with and without a passphrase); a key the server does not know is refused and the configured password is used instead; a password against a keys-only server is refused; keyboard-interactive only; a rotated password; an expired password (the open fails at once as an authentication failure; a keyboard-interactive login answers only the first prompt and is refused); and the lockout guard of `NetTiller.Resilience` (after the refusals it allows, the next attempt is refused without a new connection, read from the log of `sshd`). |
| `HostKeyRotationTests` | Replaced host keys are refused with the new fingerprint, before any credential is sent, and the original pin works again once the keys are restored; the new key is accepted once pinned; a replaced key of a type that was never negotiated does not matter; `AcceptAny` after a rotation connects and logs the fingerprint as unverified. |
| `ServerLimitsTests` | A server that is full (`MaxStartups`) drops new connections before the banner, each is a `DeviceConnectionException` and the slots come back; an idle command against the server's keep-alive window; a server whose session processes are frozen (`SIGSTOP`) fails in `ReadTimeout`, the close is not abandoned (`nettiller.session.dispose.abandoned` stays 0) and the slot is released. |
| `DenyListLabTests` | Every entry of the default `linux` deny list, resolved from the registry as an application registers it and sent through a session, is refused by the write gate and leaves no trace on the server. |
| `RealTelnetTests` | The Telnet transport and the Cisco-style login against a real BusyBox `telnetd` behind a pseudo-terminal: the option negotiation the server opens with is refused, line endings are the real `CR LF` (`CR CR LF` in the greeting), a refused login is an authentication failure, a close and a drop in the middle of a command free the slot, and a login whose password prompt trails the echo of the user name by 1.5 s, five times in a row. The image is built from a Dockerfile once per change (building needs the network for `apk add`), uses a login program of its own so that the other rows are deterministic, and sets the password at run time, so no credential is baked in. |

**The standalone-host proof lives here, not in the sample.** `StandaloneWebHostFixture` starts a real `WebApplication` on
`http://127.0.0.1:0` (Kestrel; the tests use an `HttpClient` against the address it bound, no
`Microsoft.AspNetCore.Mvc.Testing`) with
`AddNetTiller("NetTiller", validateOptionsOnStart: true).ConfigureDrivers(d => d.AddDefaultDrivers()).UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true).UseTextExtractTemplates(t => t.AddDefaultTemplates())`
bound from in-memory configuration (pins in the `host@port` form, because `:` is the configuration path separator), a
keyed domain `lab`, and endpoints for health, the driver list, a parsed `show version` (a Cisco IOS `show version`
parsed by the default templates end to end), the keyed route with `[FromKeyedServices("lab")]`, a redacted
configuration snapshot, a probe and a command that never finishes. The tests assert the responses, that the two
credential domains log in with their own accounts and refuse each other's, that aborting the HTTP request cancels the
operation and releases the device slot, that `ValidateOnStart` failures surface at host start with the `[lab] ` key
prefix, and that no workflow-engine or Durable Task assembly is loaded after all of that
(`AfterServingRequests_NoWorkflowOrDurableTaskEngineAssemblyIsLoaded`). A second class runs a `BackgroundService` in a
plain Generic Host and proves that stopping the host cancels its operation. The sample's own HTTP endpoints are **not**
smoke-tested by any of this.

#### Governance rows

The governance packages never reference each other, so the project that references all of them is where they meet.
`GovernanceCombinationTests` (`Governance/`, real SSH to an in-process scripted device) has the policy engine ask for an
approval that the callback adapter answers, and records a policy denial in the hash-chained audit file, which the chain
verifier then walks. `OpenSshDenialTests` proves that a command a deny list refuses leaves no trace on a real OpenSSH
server (read from inside the container), with a control client whose list denies something else, so that the gate is
registered and asked. `DenyListMarksTests` pins which lists carry the unverified mark in a host that registers them the
way an application does.

#### Recorded session fixtures

Five platforms (Linux, FRR, Nokia SR Linux, VyOS and MikroTik RouterOS) have a scenario of read-only commands on one
session that is recorded on the live node through the recording decorator and replayed afterwards without a device. The
committed fixtures are `Fixtures/Transcripts/<platform>.session.ndjson` (the scrubbed transcript, with a fixed session
id) and `<platform>.results.ndjson` (the results of the live run), copied to the output folder by the project file.

- **Recording.** The test `Record_TheScrubbedFixture_WhenTheRecordSwitchIsOn` of each live class writes the two files
  only when the environment variable `NETTILLER_IT_RECORD` names a directory (unset by default, so CI and the plain
  Docker tier write nothing). The TestKit's `LiveClient.CreateRecording` (an `SshTarget` or a lab node) builds the
  recording client, with the recordings folder of a session log directory and, for MikroTik, the retry of a refused
  login; `LiveClient.RECORD_VARIABLE` and `LiveClient.RecordDirectory` name the switch.
- **Replay gate.** `RecordedFixtureReplayTests` (hermetic) replays each committed fixture through the real driver, the
  default templates and the replay protocol on the manual clock, and requires the results of the live run.
  `RecordedFixtureSshReplayTests` replays the Linux and VyOS fixtures over a real SSH connection against
  `ReplaySshServer` and requires no mismatch and no server error. The VyOS row runs the driver of the product; the
  Linux row runs a test-local driver on the description of the platform with `ModeCheckSettle` widened to 10 seconds,
  because the close of a session writes a bare Enter unless its last prompt is younger than that window, the recording
  has none, and a pause of the process between the last command and the close would otherwise fail the row (the row
  asserts that the wide window is the one the session used; the product's Linux driver is covered by the hermetic gate).
- **Scan.** `RecordedFixtureScrubTests` runs `FixtureChecks` on the committed files: the scrub rules of `FixtureScrubber`
  find nothing left to replace (both masks, `********` and `<redacted>`, are accepted), no lab password literal remains,
  and `SecretMasker.MaskConfig` changes nothing in the text the device sent.
- A platform that is not marked committed in `RecordedPlatforms` skips with the reason; a committed one without its file
  fails.

### 13.7 The workflow integration project (`test/nettiller/Integration/Workflow`)

`NetTiller.Integration.Workflow.Tests` runs the **real** `NetTiller.Workflow` workflows and `NetTiller.Workflow.Steps`
steps composed end to end in one test process, through their public surface only (no `InternalsVisibleTo`, nothing
from `samples/`): a real PostgreSQL-backed workflow store (`AddPostgreSqlWorkflowStore`), an in-process worker host
(`AddWorkflowWorker`, with `AddNetTillerWorkflows` and one `AddNetTillerSteps(serviceKey: ...)` per credential domain) and
a client (`AddWorkflowClient`) sharing the same database, the real Core client and SSH.NET transport, and real SSH
devices. It references `NetTiller.Core`, `NetTiller.Workflow.Abstractions`, `NetTiller.Workflow`,
`NetTiller.Workflow.Steps`, `NetTiller.Governance.DenyLists`, the workflow engine (`Workflow`), its PostgreSQL store
(`Workflow.Store.PostgreSQL`) and the test project of that store (`Workflow.Store.PostgreSQL.Tests`), `ContainerLab` and
`NetTiller.ContainerLab` (for the kernel-backed `Port/Down` suite and the `ContainerLab/` folder) and
`NetTiller.TestKit`, which holds the scripted-server and lab fixtures, the transcript simulators, the captured FRR
status text and the captured RouterOS 7 sessions. The test-only packages are FxSsh and Npgsql; its containers come from Berth. The TestKit grants the project access
to the TestKit's own internals ([section 13.2](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)). The
root namespace is `GoldBull.Integration.NetTiller.Workflow`.

**One PostgreSQL container for the assembly.** `NetTillerPostgreSqlFixture` is an xunit assembly fixture (`[assembly:
AssemblyFixture]` in `Fixtures/WorkflowAssemblyFixtures.cs`) over a throwaway `postgres:16-alpine` container
(`NETTILLER_IT_POSTGRES_IMAGE` replaces the image; the `core` then the `workflow` scripts of `database/postgresql` are
applied). Its `InitializeAsync` is empty, so a run that filters the Docker tiers out never touches Docker; the first
test that needs a database starts the one container, and every later caller shares it. Each `WorkflowIntegrationHost`
gets a hub of its own (`nt-it-<guid>`), never a database per test, so tests cannot see each other's workflows. The
fixture never throws and follows the rule of [section
13.6](#136-the-standalone-integration-project-testnettillerintegrationstandalone): when no Docker engine answers the
tests **skip** with the probe's reason (the only skip), and when an engine answers, a container that cannot be started
or prepared within its 120 second bound **fails** them, as does a probe that throws and an image setting that is not a
valid image reference (decided before Docker is contacted; a blank value means the default and a padded one is trimmed).
A test class either takes `NetTillerPostgreSqlFixture` and starts its host in its own `InitializeAsync` (where it may
skip), or uses a class fixture derived from `PostgreSqlHostFixture` (`WorkflowFixture`, `PortDownFixture`,
`KernelPortDownFixture`) or the Telnet gate fixture; such a class fixture cannot skip in its own `InitializeAsync`
(xunit reports that as a failure), so its `Host` getter raises the skip or the failure inside the test. The server and
the probe come in through an internal constructor, so `NetTillerPostgreSqlFixtureTests` drives these rules without
Docker: no engine is a skip that names `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` and creates no server; a server that
cannot start, a start that times out and a probe that throws are failures; several resolutions share one start;
disposing disposes only a server that was created.

**Parallelism.** The `Port/Down` matrix classes (`PortDown/PortDown{Simulated,Kernel}*Tests`) run in parallel on the one
container. The classes that must run one after the other keep the serial `NetTillerWorkflowPostgreSqlCollection`;
`DirectStepCallTests` and `LabWorkflowTests` share the `SshLab` collection (`SshLabCollection.NAME`, from the TestKit), so
their lab servers are never up at once; and every class of the `ContainerLab/` folder shares the non-parallel
`ContainerLabCollectionDefinition` (`CollectionCoverageTests` fails when one does not).

**Leases.** `WorkflowHostOptions.LeaseDuration` is how long the store keeps a claimed workflow or step work item locked
(the provider default is two minutes). A worker that is stopped leaves its instance locked until the lease expires,
because the call that releases the instance is one that its own shutdown cancels, so `WorkerRestartWorkflowTests`
shortens the lease to 15 s and a new worker picks the instance up without waiting for the default. A test keeps the
lease well above its longest step, because a step that outlives its lease can be delivered again.
`WorkflowHostOptions.StepTimeout` (60 s by default; 180 s on the lab host) and `RunDeadline` (the wait for one run;
`WorkflowIntegrationHost.WorkflowDeadline`, 120 s, when unset) are the other time limits; a host that talks to a real
device keeps `StepTimeout` above the 120 second commit read timeout of the config steps, or a cut-off commit would end as
`CommitOutcomeUnknown` instead of its real result.

| File | Content |
|---|---|
| `Fixtures/WorkflowIntegrationHost.cs`, `WorkflowHostOptions.cs` | The composition root each test builds: a client-side `ServiceProvider` (never restarted) plus `StartWorkerAsync`/`StopWorkerAsync` for a separate worker `IHost` built and torn down independently, which is what makes the worker-restart tests possible. `RunAsync`/`WaitAsync` start a workflow and wait for it, then run a `SecretScan.AssertClean` pass over history, input, output and custom status. `WorkflowHostOptions`: `LeaseDuration`, `Domains` (by default the three credential domains of `WorkflowDomain.Defaults`: the default one, `lab` with its own account, and `badpin` with a host-key pin that never matches), `LinuxRunningConfigCommand`, `StepTimeout`, `RunDeadline`, `ExtraWorkflows` (test-only workflows, registered with `AddAnnotatedWorkflowsFrom`), `PrivateKeyMarkers`, `ConfigureCore`, `ConfigureSsh`, `AddTelnetDomain`, `ConfigureTelnet`, `ConfigureSteps`, `ConfigureServices` (a hook on the worker's service collection after the NetTiller services, for example to add a deny list), `StartWorker`. |
| `Fixtures/NetTillerPostgreSqlFixture.cs`, `PostgreSqlHostFixture.cs`, `WorkflowFixture.cs`, `TelnetGateFixture.cs`, `WorkflowAssemblyFixtures.cs` | The shared PostgreSQL container and the class fixtures over it (above). |
| `Fixtures/WorkflowHistory.cs`, `WorkflowOperations.cs`, `WorkflowRun.cs` | `WorkflowHistory` parses the history envelopes of the store into `WorkflowEvent` records plus a flat `Entries` view, with `Scheduled(operation)`, `Completed(operation)`, `ChildrenFinished(workflow)`, `Count<T>()`, `FailedCount()`, `TimerCreatedCount()`, `PlainTimerCount()` and `FromEvents` helpers for history-count assertions, and raw `EventJsons`/`Json` for the secret scan and `LargestEventLength` for size-limit tests; `WorkflowOperations` holds the step names as history shows them and typed calls for each workflow; `WorkflowRun` is a finished execution (its final snapshot, its result and its parsed history). |
| `Fixtures/WorkflowDomain.cs`, `ConfigStore.cs`, `SimulatedDevices.cs` | The credential domains and the stateful devices of the scripted tier: `ConfigStore` keeps one simulated device's state (applied lines, commits, save count, a readiness probe) across the fresh SSH connection every step opens; `SimulatedDevices` wraps the transcript simulators for Linux, Cisco IOS and the commit-model platforms (Junos, IOS-XR, VyOS, Nokia SR Linux: a candidate, and a store that only a commit changes). |
| `Fixtures/StepProbeWorkflow.cs` | A test-only workflow that schedules one step by itself (`File/Upload`, `File/Download` or `Config/Commit`, the steps no product workflow schedules), registered through `WorkflowHostOptions.ExtraWorkflows`. |
| `Fixtures/Ports/`, `Fixtures/Kernel/` | The simulated and the kernel-backed `Port/Down` matrices (below). |
| `Fixtures/SecretScan.cs`, `CapturingLoggerProvider.cs`; `HoldLatch` and `BestEffortCleanup` of `NetTiller.TestKit` (`Live/`) | `HoldLatch` keeps one command of a device unanswered until the test releases it; `BestEffortCleanup` runs the cleanup of a test without letting its failure replace the failure of the test; `SecretScan` fails on a configured credential or a private-key marker; `CapturingLoggerProvider` captures what the worker logs. |
| `Fixtures/NetTillerWorkflowPostgreSqlCollection.cs` | `[CollectionDefinition]` of the classes that must run one after the other (`[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]`). |

**Test files**, one per concern: `DeviceRunWorkflowTests.cs`, `DeviceWaitWorkflowTests.cs`,
`ConfigBackupWorkflowTests.cs`, `FleetRunWorkflowTests.cs`, `FleetPushWorkflowTests.cs`, `PushWorkflowTests.cs`,
`CommitPushWorkflowTests.cs`, `NokiaSrlCommitPushWorkflowTests.cs`, `VyosCommitPushWorkflowTests.cs`
(`[Trait("Category", "Slow")]`), `RetrySemanticsTests.cs`, `GateAndTimeoutWorkflowTests.cs`,
`HistoryHygieneWorkflowTests.cs`, `KeyedDomainWorkflowTests.cs`, `TelnetGateWorkflowTests.cs`,
`WorkerRestartWorkflowTests.cs` (its restart test is `[Trait("Category", "Slow")]`), `OpenSshWorkflowTests.cs`
(`[Trait("Category", "Docker")]`, against a real OpenSSH container rather than the scripted servers) and
`GovernanceDenialWorkflowTests.cs` (Docker; below). Together they
establish what the workflow-layer unit tests of `NetTiller.Workflow.Tests` and `NetTiller.Workflow.Steps.Tests` (over the
replay harness) cannot: the DTOs and results cross the real store; every scheduled step of a keyed domain carries the
domain key as a prefix (`lab/`); the failure taxonomy reaches the workflows as `[NT:Code]` and decides retries
(`RetrySemanticsTests` count the `StepScheduled` events of the history: `ConnectFailed` and `Timeout` run the step again
up to the limit, permanent failures run it once, and a configuration the guard refuses is sent at most once); the Telnet
gate in both states of the package (a refusal after one attempt, with no connection and no timer); the commit-model flow
(a change without `CommitAfter` is refused as `ConfigRejected` before a device sees a line, and an unconfirmed commit is
read back on durable timers into `Applied`, `NotApplied` or `Unknown`); the per-device gate serializes two workflows on
one device; the step timeout ends a hung device as `TimeoutAfterChange` for a command not declared as reading (`Timeout` for a declared read); a single-device domain with request overrides off still
runs its workflows; a worker that stops mid-instance and restarts resumes it once its lease expires; the histories,
results and logs of a mixed workload hold none of the configured passwords, enable secrets or private-key markers (every
run is scanned, children included); and no history event grows with the device's output. Two further Docker-tier classes
run against a lab server of their own (`SshLabFixture`,
[section 13.6](#136-the-standalone-integration-project-testnettillerintegrationstandalone)): `DirectStepCallTests` (the steps that
no product workflow schedules, `File/Upload`, `File/Download` and `Config/Commit`, called through `StepProbeWorkflow`,
with every refusal code and whether the refusal reached the server) and `LabWorkflowTests` (`Device/WaitUntilReachable`
and `Device/RunCommands` against a lab server: a credential that stopped working or a host key that changed stops the
workflow after one attempt, a server that is merely full does not, and the failed logins in the log of `sshd` are the
independent witness of how often the worker tried).

**The `Port/Down` matrices.** Two suites run the real `NetTiller/Port/Down` workflow, the real steps and drivers and a
real SSH server ([section 12.7](../../guide/nettiller/12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)); they differ in where the interface
state lives.

- *Simulated devices* (`Fixtures/Ports`, the `PortDown/PortDownSimulated*Tests` classes; no container beyond the shared
  PostgreSQL one). `SimulatedPortDevices` wraps the transcript simulators so that what one SSH session configures is what
  the next session reads: an `IInterfaceState` table (exists, administratively up, carrier, err-disabled) is rendered
  into each platform's status text (`PortStatusRenderer`) and changed by the platform's shutdown and no-shutdown lines. A
  commit-model platform stages a change per session and applies it only at the commit; `PortFaults` loses a commit before
  or after the device applies it (the SSH connection drops at the commit line), makes the device refuse the shutdown
  line with its own error text, or prints a status text of its own (`StatusText`). One class per platform (IOS, NX-OS,
  EOS, ASA, IOS-XR, Junos, Linux, Huawei VRP and VRPv8, VyOS, FRR, SR Linux, RouterOS; separate classes so that xunit runs
  them in parallel) runs the same scenarios (`PortDownScenarios`): already up, not found, admin down, err-disabled where the
  profile has a pattern, diagnose only, restored, still down, flapping, recovered without action, planned, the built-in
  deny list, a deny pattern, an allow-list miss, the Linux allow requirement, the shared-candidate opt-in, a rejected
  shutdown, short names and duplicates, an unclassified status text, and a commit lost before or after the device applied
  it, on the shutdown or on the no shutdown. RouterOS has no row for an abbreviated name or for err-disabled (it accepts the
  exact name only and has no such state); its simulated device accepts options after the account name, as the driver sends
  them. Further classes cover the diagnose-only platforms (PAN-OS, Fortinet), the
  device types that end without an interface being inspected (no profile, which includes a name with a protocol suffix), and detection
  (`PortDownSimulatedDetectTests`: a target that names no device type, on the platforms with a detection command).
  `PortSimulationTests` fails when a platform case is run by no class or by two. The honest limit: the status text is
  ours (FRR, SR Linux and RouterOS render their captured text), so the matrix proves the workflow, the steps, the drivers, the
  configuration-mode wrapping, the commit handling and the policy for each vendor, not that a pattern matches what a
  real device prints. Not covered: `StillDown`, `Flapping` and `RecoveredWithoutAction` on Huawei, VRPv8 and VyOS (their
  bounces are slow and the logic is vendor-independent; `PortDownSimulatedSlowPlatformRestoreTests` runs `Restored` on
  them).
- *Kernel-backed* (`Fixtures/Kernel`, the `PortDown/PortDownKernel*Tests` classes in the Docker tier, and hermetic twins
  `PortDownKernelFake*Tests` over `FakeIpKernel`). The vendor CLI is still a simulator, but the interface state behind it
  is the link of a veth pair in a throwaway two-node Alpine lab (`ContainerLab`, BusyBox `ip`): `KernelLabFixture`, an
  assembly fixture, deploys it once per run under the machine-wide `ContainerLabDeployLock` and gives every test a link
  of its own; a shutdown line becomes `ip link set dev ... down` in the lab, the status text of the Linux case is what
  `ip link show` printed, and the end of a row is asserted on the kernel's own status of both ends. It proves that the
  workflow reacts to real link changes (the carrier follows the peer). The rows skip when no engine answers and fail when
  the lab cannot be brought up on one that does. Huawei, VRPv8 and VyOS are also `Slow`. Reads share a snapshot of the
  node's links for 300 ms (`ContainerLabInterfaceState`); a write throws it away before the vendor CLI prints its prompt,
  so the next guard or verification read sees the change, and the twins over `FakeIpKernel` prove that plumbing without a
  lab. The read timeouts of the suite are 30 s (`KernelPortDownFixture`) against a 25 second cap on one lab command.

**Deny lists under the workflows.** The `NetTiller.Governance.DenyLists` rows prove that a denied line never reaches the
device, and each has a control host whose list denies something else, so that the gate is registered, asked and lets the
command through. `GovernanceDenialWorkflowTests` covers a device run, a configuration push and a fleet push (which halts
at the canary) against a real OpenSSH server, reading the trace from inside the container. `PortDownGovernanceTests`
(Docker, with `DenyingKernelPortDownFixture`, `UnrelatedListKernelPortDownFixture` and `GovernedKernelOptions`) runs
`Port/Down` over the kernel lab, where only the session write gate sees the commands the profile builds at run time. In
the `ContainerLab/` folder, `NokiaSrlGovernanceContainerLabTests` and `VyosGovernanceContainerLabTests` check the
default deny lists against real nodes (`GovernanceLab`).

**Slow classes.** `[Trait("Category", "Slow")]` marks `VyosCommitPushWorkflowTests`, the worker-restart test, the
`Port/Down` classes of the slow drivers (`PortDownSimulatedHuaweiTests`, `PortDownSimulatedVrpV8Tests`,
`PortDownSimulatedVyosTests`, `PortDownSimulatedSlowPlatformRestoreTests`), the four commit-lost classes (a lost commit
is read back for a minute) and the kernel-backed classes of Huawei, VRPv8 and VyOS; `--filter-not-trait
"Category=Slow"` leaves them out. The tests that would open many sessions use Junos, IOS-XR and Nokia SR Linux
(`SimulatedDevices.FastCommitModelTypes`), and VyOS has a class of its own.

**No sleeps.** Every wait is a poll with a deadline (`WorkflowIntegrationHost.PollAsync`, checked every 100 ms and ending
as soon as the condition holds); the one thing a poll cannot prove, that something does not happen, is
`WorkflowIntegrationHost.HoldsAsync`, which can only pass wrongly on a slow machine, never fail wrongly. Durable timers
(retry intervals, verification intervals) run in real time, so a test shortens them to a few seconds and bounds its
verification and reconcile windows. No test asserts how many polls fit into a window, because that would depend on how
long each connection takes. Each host and each scripted server is disposed by its test, and ports are always 0.

**The `ContainerLab/` folder** (namespace `GoldBull.Integration.NetTiller.ContainerLab`) runs the real workflows against
labs that containerlab deploys: `PortDownWorkflowContainerLabTests`, `FleetContainerLabTests`,
`FleetPinsContainerLabTests`, `JumpHostContainerLabTests`, `NetemContainerLabTests`, `SshdRestartContainerLabTests`,
`FrrContainerLabTests`, `NokiaSrlGovernanceContainerLabTests`, `VyosGovernanceContainerLabTests`, `NokiaSrlContainerLabTests`, `VyosContainerLabTests`, `MikroTikContainerLabTests`, `MixedContainerLabTests` (several vendors
in one lab and one run) and the explicit `PerfBaselineContainerLabTests`. Each carries `[Trait("Category", "ContainerLab")]` and one `Lab` trait naming its lab
(`LabTraitCoverageTests` enforces both). A lab fixture (`ClabLabFixture`) deploys its lab lazily under
`ContainerLabDeployLock`: no Docker engine is a skip, an engine that answers but cannot deploy the lab is a failure.
`NetTillerWorkerHost` is a thin layer over `WorkflowIntegrationHost` on the assembly's PostgreSQL fixture, with a
`StepTimeout` of 180 s (an overload of `StartAsync` takes a hook on the service collection); test-only workflows are registered with `WorkflowHostOptions.ExtraWorkflows`, and the
cross-vendor link-fault parent (`LinkFaultWorkflow`) receives its external event with
`WorkflowRunContext.ReceiveEvent<T>`, which races a durable timer. The helper container needs `--privileged` plus host
network and host PID; the fixtures, the scenarios and the run commands are in
[the NetTiller integration tier](../containerlab/integration-tier.md#10-the-nettiller-integration-tier) and
[ContainerLab testing](../containerlab/testing.md#11-testing).

**Environment and run commands.** No environment variable switches a Docker tier of this project: the engine probe
decides ([section 13.6](#136-the-standalone-integration-project-testnettillerintegrationstandalone)). The variables are
those of the standalone project for the OpenSSH side (`NETTILLER_IT_HOST` and its companions for
`OpenSshWorkflowTests.cs`, `NETTILLER_IT_OPENSSH_IMAGE`, `NETTILLER_IT_TRACE`, `NETTILLER_IT_VYOS_IMAGE` for the VyOS image
of the labs) plus `NETTILLER_IT_POSTGRES_IMAGE` (default `postgres:16-alpine`). On WSL2 with Rancher Desktop, see
[Testcontainers and Docker](../development-process.md#testcontainers-and-docker) for the host overrides.

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # containerlab labs on Rancher Desktop/WSL
export GB_BERTH_HOST_OVERRIDE=127.0.0.1          # Berth containers, only if their ports are not reachable
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj                                          # everything (a Docker engine runs the workflows)
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-not-trait "Category=Slow"         # without the slow classes
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-not-trait "Category=ContainerLab" # without the containerlab labs
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-trait "Category=Docker"           # only the OpenSSH, lab-server and kernel-backed classes
DOCKER_HOST=unix:///nonexistent.sock dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj      # no engine answers: the Docker-backed tests skip with a reason
```

### 13.8 The native-AOT smoke host

`NetTiller.Integration.AotSmoke` (`test/nettiller/Integration/AotSmoke`) is a console program that wires the libraries the
way an application does and drives them against a scripted Telnet device that the host itself serves on the loopback
interface (no external process, no Docker). It references exactly thirteen NetTiller projects: `NetTiller.Core`, the umbrella
`NetTiller.Drivers`, `NetTiller.Protocol.NetConf`, `NetTiller.Protocol.RestConf`, `NetTiller.Protocol.Ssh`, `NetTiller.Protocol.Telnet`,
`NetTiller.Health`, `NetTiller.Leasing.InMemory`, `NetTiller.Resilience` and the four `NetTiller.Governance` projects. It reaches the vendor driver projects only through the
umbrella verbs (`AddDefaultDrivers`, `AddDefaultTemplates`), and the experimental Huawei package,
which no umbrella verb adds, through its own verbs, and registers the governance projects through their
individual verbs (`AddPolicyEngine`, `AddHashChainedAudit` with a file destination, `AddCallbackApproval`,
`AddDangerousCommandLists`).

It has 19 steps: `drivers`, `options`, `commands`, `config`, `detect`, `text`, `parsers`, `structured`, `embedded`,
`health`, `telemetry`, `features`, `seams`, `lease`, `files`, `restconf`, `netconf`, `transcripts` and `ssh`. They cover the code paths
that are risky under trimming and ahead-of-time compilation: dependency injection of the client and the protocol verbs, options
bound by the source-generated binder and validated by the source-generated validators, the driver registry, regular
expressions, the transcript sink, health checks, the structured parser chain, the comparison and snapshot of structured
documents, telemetry, JSON, the feature catalog, a verb of the host with its capability providers and state sources, the
session lease and the pool probe path. The `drivers` step pins 22 device types (3 generic, `endpoint_only` and 18 vendor: 9
over SSH only and 9 over SSH and Telnet; 12 reachable over Telnet) and reads a template and its catalog from each of the 12
template packs. The `embedded` step reads two embedded resources of the host (`Resources/alpha.txt` and
`Resources/bravo.txt`, logical names `smoke-resources/<file>`) through the embedded template source. The SSH package is
exercised on its non-network paths and up to the start of the handshake; the carrier against a real `sshd` is not part of
the host. The `restconf` step uses a credential domain of its own and reads a resource in JSON and in XML, replaces it and
reads one that is not there, over an in-memory HTTP handler that the host passes to the exchange of the package (the package
grants its internals to the host for this). The client code runs native; the TLS and socket handler is compiled and analysed
but not run, because the host opens no socket for it. The workflow engine, the Durable Task layer and the template
package with the TextExtract engine behind it are not part of the host either.

The program prints deterministic text only (no port, path, time, duration or identifier), and the same lines in every
build mode: the lines of `expected-output.txt`, which change only when a step is changed on purpose. The `features`
step lists the `FeatureCatalog` of the host: the number of features in force, then each seam with its kind and its count
and, under it, one line per feature (key, scope, credential domain and owner), and last the number of information and
problem findings; seams, keys, domains and owners come in ordinal order and the scopes in the order of `FeatureScope` (the
credential domain before the whole container), so the listing is the same in every build mode. It includes the default groups
that `AddNetTiller` records. The `seams` step shows what the verbs of the host registered in the container. Its exit code
is `0` when every check held, `1` when a check failed or a step threw, `2` when the 4-minute deadline ended the run, and
`3` when the argument `expect-native` was given and dynamic code is supported (the program is not native).
`NetTillerAotSmokeRuleTests` in `Architecture.Tests` fails if a workflow, Durable Task or template-parsing project is
reachable from the host, if its NetTiller references differ from the allowed list, if it references a vendor driver project
directly or calls a vendor verb, or if it stops being an executable that is published native with fatal trimming and AOT
warnings that are listed one by one.

The project is not part of the Linux solution filter; the native-AOT jobs build it. The Linux job checks that `clang` and the
zlib headers exist, publishes the host native for `linux-x64` with `-p:ContinuousIntegrationBuild=true` (every trimming
or AOT warning is an error), runs it with `expect-native`, builds and runs the same program as managed code
(`-p:PublishAot=false`), and compares both outputs with the expected file and with each other, which tells a stale
expected file from a divergence of the native build ([the CI pipeline](../ci.md#ci-pipeline)).
The expected file is stored with CRLF line endings, so a local comparison ignores the carriage returns:

```bash
dotnet publish test/nettiller/Integration/AotSmoke -c Release -f net10.0 -r linux-x64 -o artifacts/aot-smoke    # needs clang and the zlib headers
artifacts/aot-smoke/GoldBull.NetTiller.Integration.AotSmoke expect-native > actual.txt
diff --strip-trailing-cr test/nettiller/Integration/AotSmoke/expected-output.txt actual.txt
```
The `netconf` step exchanges the hello, reads a configuration and runs a confirmed commit with its confirmation through a
pair of pipes that replaces the TLS connector, so it opens no socket.

The findings about native AOT are in [section 15.8](../../guide/nettiller/15-known-limitations.md#158-native-aot-and-trimming).

### The RESTCONF test tiers (`test/nettiller/Protocol/RestConf`)

The RESTCONF package has no integration project. Its own test project, `NetTiller.Protocol.RestConf.Tests`, holds two tiers, and
neither needs Docker, a lab or an external process. No test of the project carries a `Category` trait, so the whole project runs in
the default `dotnet test` and in the CI leg `nettiller-restconf` ([the CI pipeline](../ci.md#ci-pipeline)).

| Tier | Where | What stands in for the device | Network |
|---|---|---|---|
| Handler | `Loopback/` and the `RestConf*Tests` of the project | `RestConfLoopbackServer`, behind an `HttpMessageHandler` that the exchange of the package is given | None: no socket is opened. This is also how the endpoint contract runs: `RestConfEndpointContractTests` takes `RestConfContractHarness`, which builds the real runner and the client of the package over that handler ([contract suites](testing.md#contract-suites)). |
| Kestrel | `Kestrel/` | `RestConfKestrelFixture`, a RESTCONF service on a real Kestrel listener | Loopback sockets on a free port, with TLS (a self-signed certificate that the fixture makes, a pinned certificate, a client certificate), plain HTTP and the limits on what a service sends. The fixture has tests of its own with a plain client (`RestConfKestrelFixtureTests`), so that what a later test sees is not the fixture's doing. |

The doubles are described under [RESTCONF doubles](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles). The Kestrel tier is
the reason the test project references the ASP.NET Core shared framework; the architecture rules still hold the closure of the
project free of any workflow or Durable Task project and package ([the standalone guarantee](architecture.md#the-standalone-guarantee-and-the-rule-that-enforces-it)).
The workflow and Durable Task layers of the pack have no integration tier: `NetTiller.Protocol.RestConf.Workflow.Steps.Tests` and
`NetTiller.Protocol.RestConf.DTFx.Activities.Tests` run their steps and activities against a fake client and a fake device that
keeps its data, in the process, with no socket. The native-AOT smoke host reads, replaces and misses a resource over an
in-memory handler in its `restconf` step ([section 13.8](#138-the-native-aot-smoke-host)).

**Smoke tests against a real server or device** are a project of their own, `NetTiller.Protocol.RestConf.Live.Tests`
(`Live/`), which uses the public API over pinned TLS: probe, root and YANG library, a read, and a write that is planned as a
dry run, sent, read and deleted, with the audit and the transcript checked for secrets. CI runs only its trait guards. No
image is pulled; a class whose image is not in the local image store is skipped with the instructions.

| Class | Target | Traits | Image (variable that replaces it) |
|---|---|---|---|
| `ClixonRestConfLiveTests` | The Clixon example server, one container that Berth starts, with certificates made for the run | `Category=Docker`, `Lab=Clixon` | `clixon/hello`, by digest (`NETTILLER_IT_CLIXON_IMAGE`) |
| `CeosRestConfLiveTests` | An Arista cEOS node that containerlab deploys | `Category=Docker`, `Category=ContainerLab`, `Lab=Gated` | `nt-it-ceos:local` (`NETTILLER_IT_CEOS_IMAGE`), as the [Gated router tier](../containerlab/labs.md#1010-the-gated-tier-ceos-and-cisco-iol) |

```bash
dotnet test --project test/nettiller/Protocol/RestConf/Live/NetTiller.Protocol.RestConf.Live.Tests.csproj
```

The Clixon class has been run against the image; the cEOS class was written from the vendor documentation and has **not been
run**. The Clixon server has only what the tests need on top of the example: a TLS socket, client-certificate authentication
and the certificates of the run. As the example ships it, it closes a TLS connection that offers no ALPN, so the client names
`http/1.1` there, and it answers the read of its capabilities with status 400 and the tag `unknown-element`, which the client
takes for a server that announces none. Clixon does not implement YANG Patch, so that row skips.

### The NETCONF test tiers (`test/nettiller/Protocol/NetConf`)

The NETCONF package has no integration project. Its test project holds two tiers, neither of which needs Docker, a lab or
an external process, and no test carries a `Category` trait that excludes it from the default run.

| Tier | Where | What stands in for the device | Network |
|---|---|---|---|
| In memory | `Loopback/` and the `NetConf*Tests` of the project | `NetConfLoopbackServer` behind `NetConfLoopbackConnector` | None. This is also how the endpoint contract runs, with `NetConfContractHarness`. |
| TLS | `Loopback/NetConfTlsLoopbackFixture.cs` | The same server on a TLS listener, with a client certificate | Loopback sockets on a free port. |

The doubles are described under [NETCONF doubles](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles).
The workflow and Durable Task layers have no integration tier: their test projects run against fakes in the process.

**Smoke tests against a real server** are a project of their own, `NetTiller.Protocol.NetConf.Live.Tests` (`Live/`), which
uses the public API over pinned TLS: probe, capabilities, a read, and a confirmed commit of one leaf that is planned as a
dry run, applied, read back and confirmed. CI runs only its trait guard. No image is pulled; without a Docker engine or
without the image in the local image store the class is skipped with the instructions.

| Class | Target | Traits | Image (variable that replaces it) |
|---|---|---|---|
| `Netopeer2NetConfLiveTests` | A Netopeer2 server, one container that Berth starts, with certificates made for the run | `Category=Docker`, `Category=ContainerLab`, `Lab=Netopeer2` | `sysrepo/netopeer2`, by digest (`NETTILLER_IT_NETOPEER2_IMAGE`) |

```bash
dotnet test --project test/nettiller/Protocol/NetConf/Live/NetTiller.Protocol.NetConf.Live.Tests.csproj
```

All its rows passed against the pinned image, the expiry row included. The image holds the built server without a
prepared datastore, so the fixture runs the server's setup script, installs a module of its own for the write rows and merges a TLS listen
configuration before it starts the server. The row that waits for a confirmed commit to expire runs only with
`NETTILLER_IT_NETCONF_REVERT=true`.
