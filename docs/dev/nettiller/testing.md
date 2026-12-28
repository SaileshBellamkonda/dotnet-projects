# NetTiller — testing

## 13. Testing

This section covers the NetTiller test projects, which mirror the source layout (the samples under `samples/` are tested
under `test/nettiller/Samples`), the shared test libraries, the
[public testing package](../../guide/nettiller/13-testing-your-app.md#1310-the-public-testing-package-nettillertesting), the native-AOT smoke host and the repository's
architecture tests; the test projects of the Durable Task layer are described in [the DTFx guide](../../guide/dtfx/index.md). All
test projects use xunit v3 on the Microsoft.Testing.Platform runner (see `global.json`), the AAA structure and the naming
rules of [the code standards](../code-standards.md), and XML documentation on every test method.

| Project | Path | Covers |
|---|---|---|
| `NetTiller.Core.Tests` | `test/nettiller/Core` | The session engine, the drivers (including the driver tests that need core internals, [section 13.15](#1315-vendor-test-projects-and-the-aggregate-checks)), transport, client, options, configuration utilities, file transfer, the feature model, governance (policies, the actor, the session write gate, the connection guard, audit), the fleet runner, the lease coordinator over a store double, health counters, telemetry and DI; the structural comparison and snapshots (with seeded random trees); the contract tests of the seams ([section 13.2](#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)); and the Docker-tier classes that need Core internals against a real OpenSSH server ([section 13.5](#135-integration-tests-against-a-real-ssh-server)). |
| `NetTiller.Testing.Tests` | `test/nettiller/Testing` | The public testing package ([section 13.14](../../guide/nettiller/13-testing-your-app.md#1314-using-the-testing-package-in-your-own-tests)). |
| `NetTiller.Acme.Tests` | `test/nettiller/Acme` | The acceptance tests of the extension surface, written the way a third-party package writes its verbs and its driver (a stand-in package, Acme). It references `NetTiller.Core` and the TestKit only, and the core grants it nothing; it runs the feature-verb and driver contracts against Acme. |
| `NetTiller.Drivers.<Vendor>.Tests` | `test/nettiller/Drivers/<Vendor>` | One project for each of the eleven vendor packages (Arista, Cisco, Fortinet, Frr, Huawei, Juniper, Linux, MikroTik, Nokia, PaloAlto, Vyos). |
| `NetTiller.Drivers.Tests` | `test/nettiller/Drivers` | The umbrella verbs, detection across the vendor drivers and the aggregate checks of the vendor template folders ([section 13.15](#1315-vendor-test-projects-and-the-aggregate-checks)). |
| `NetTiller.Governance.<Name>.Tests` | `test/nettiller/Governance/<Name>` | Four projects (`PolicyEngine`, `DenyLists`, `Approval`, `AuditChain`): the verbs of the package and what they record, options validation at host start, the package's behaviour through the real client with the TestKit's scripted devices (`InternalsVisibleTo`), and the contract suites and feature-verb contract. `AuditChain` also tests the record format, the chain verifier and its tamper cases. |
| `NetTiller.Inventory.Tests` | `test/nettiller/Inventory` | The inventory package: the composite and cached sources over stub sources on a manual clock, the shared mapping, field rules, host allow list, server options and REST reader over a stub server, and the lifecycle sources and replacement report. |
| `NetTiller.Inventory.NetBox.Tests`, `NetTiller.Inventory.Nautobot.Tests` | `test/nettiller/Inventory/NetBox`, `.../Nautobot` | The NetBox and Nautobot inventory and lifecycle sources over a stub `HttpMessageHandler` and response fixtures, with the inventory source contract. No socket is opened and no server is needed. |
| `NetTiller.Health.Tests` | `test/nettiller/Health` | The health checks of the engine, pool, device slots, session closes and each credential domain, the checks a package contributes, the verbs, and end-to-end tests against a scripted device. |
| `NetTiller.Resilience.Tests` | `test/nettiller/Resilience` | The connect retry policy and the three connection guards (token bucket, circuit breaker, lockout): options, verbs, behaviour in a real client, telemetry, the contract suites, the pinned instrument catalogue and log messages (`ResilienceInstrumentsTests`, `ResilienceLogHygieneTests`), the scan for the outcome tag, and `GuardVerbCatalogTests` (each guard verb alone registers exactly its pinned services, and no aggregate verb exists in the package or the governance projects). |
| `NetTiller.Leasing.InMemory.Tests` | `test/nettiller/Leasing/InMemory` | The in-memory lease store: the store contract on a fake and a real clock, what is particular to the store, and its verb. |
| `NetTiller.Leasing.PostgreSQL.Tests` | `test/nettiller/Leasing/PostgreSQL` | The PostgreSQL lease store, all against a PostgreSQL container (`Category=Docker`): the schema script, the store and coordinator contracts, the schema check, the verb and the limit across two workers. |
| `NetTiller.Profiles.Tests` | `test/nettiller/Profiles` | The port-state profile (validation with fixed texts, rendering, content equality, defensive copies), the reader and its sources (an attachment, the entry of the platform description) and the flags it derives, the registration sugar through two credential domains, and the guards of the profiles the vendor platforms carry: which platforms have one, the frozen vectors of the 20 keys (`PortStateGolden.txt`, which the golden tests can rewrite on purpose), the guard that every diagnostic command is read-only (a verb allow-list plus forbidden shapes) and the entry of another type. |
| `NetTiller.Protocol.Ssh.Tests` | `test/nettiller/Protocol/Ssh` | The SSH package: the transport, `UseSshProtocol` and `UpdateSshProtocol`. A hermetic tier over an in-process server and a Docker tier over a real OpenSSH server run the same scenario classes (`Scenarios/`, which carry no xunit attribute); the contract suites of the transport, the channel provider and the capability provider, `SshChannelProviderTests`, the feature-verb contract for the protocol verbs of SSH and Telnet, chaos scenarios, and the tests of the TestKit servers (`ScriptedSshServerPortTests`, `ReplaySshServerTests`). |
| `NetTiller.Protocol.RestConf.Tests` | `test/nettiller/Protocol/RestConf` | The RESTCONF package: the client (open, read, write, patch, operations, capabilities, detection), the payload codec, resource paths and queries, authentication, server trust and TLS, error mapping, the options validator, transcripts, replay of a recorded session, log content and the endpoint contract. Two servers stand in for a device: the loopback server in `Loopback/` (below) and the Kestrel fixture in `Kestrel/` (below). `RestConfEndpointContractTests` is the adapter of the endpoint contract ([contract suites](#contract-suites)). |
| `NetTiller.Protocol.RestConf.Workflow.Steps.Tests` | `test/nettiller/Protocol/RestConf/Workflow/Steps` | The six RESTCONF workflow steps through a fake client and a fake device that keeps its data: the contract (names, versions, shape of each record), the committed golden JSON of each contract record (`Goldens/`), the failure cases shared with the activities (`Parity/RestConfParityCases.json`), idempotence on a second delivery, that no request or result can hold a credential, registration, the name policy as a package outside NetTiller meets it, that the facade of `NetTiller.Workflow.Steps` is enough, and the project closure of the pack read from the project files. References the step layer and `NetTiller.TestKit`. |
| `NetTiller.Protocol.RestConf.DTFx.Activities.Tests` | `test/nettiller/Protocol/RestConf/DTFx/Activities` | The six RESTCONF Durable Task activities, with the same shape of rows as the steps (contract, goldens, parity of failure codes, idempotence, secrets, registration, name policy, facade, project closure) and that an orchestration which uses them is replay safe. References the activity layer and `NetTiller.TestKit`; the in-memory Durable Task store is its one package. |
| `NetTiller.Protocol.NetConf.Tests` | `test/nettiller/Protocol/NetConf` | The NETCONF package: framing and XML (with property and fuzz tests), the session, the client, transactions and confirmed commit, the TLS connector and server trust, transcripts, replay of a recorded session, the guide samples and the endpoint contract (`NetConfEndpointContractTests`). The loopback server and the TLS fixture in `Loopback/` stand in for a device (below). |
| `NetTiller.Protocol.NetConf.Workflow.Steps.Tests` and `.DTFx.Activities.Tests` | `test/nettiller/Protocol/NetConf/Workflow/Steps`, `test/nettiller/Protocol/NetConf/DTFx/Activities` | The eight NETCONF workflow steps and the eight activities: contract, goldens, idempotence on a second delivery, secrets, registration, name policy and project closure; the activity tests also cover the orchestration. |
| `NetTiller.Protocol.Telnet.Tests` | `test/nettiller/Protocol/Telnet` | The Telnet package: the codec (with seeded property and fuzz tests, because it parses bytes from an untrusted device), the transport over a loopback socket that plays the device (including its XOFF and XON), the opt-in that keeps Telnet off, the verb and the transport contract suite. |
| `NetTiller.Templates.TextExtract.Tests` | `test/nettiller/Templates/TextExtract` | The template providers and packs, the parser adapter that runs a template through the TextExtract engine (with the typed values it puts on its records), the template suggester, `UseTextExtractTemplates` and its template verbs ([section 4.4](../../guide/nettiller/04b-parsing-templates.md#44-parsing-structured-output)) with the consumer extension points, the shared platform file (the engine embeds no template), and the conformance fixtures run through the adapter (the curated copy of 112 fixtures lives in this project's `Fixtures/`). The engine, the importer and the engine-level conformance gate are tested with the foundation project `TextExtract` ([TextExtract conformance](../textextract/spec-internals.md#11-conformance)). |
| `NetTiller.Sample.Tests` | `test/nettiller/Samples/NetTiller.Sample.Tests` | The sample under `samples/` ([a third-party package: the sample](../../guide/nettiller/02c-third-party-package-and-standalone-guarantee.md#a-third-party-package-the-sample)): the contract suites and the feature-verb contract run against it, the factory, its verbs with what they record in the catalog (owner, idempotence, replacement, a container verb called from a keyed builder; the gate and the guard are recorded by the verbs of the core under the owner of the core), the loopback device, the gate and the guard on their own, and the effect of each seam it supplies (port-state profile, file-transfer command set, template provider, line rules, sinks, approval hook, command policy, session write gate, connection guard, inventory source, secret decoders) through the real client. No socket and no container (the file decoder tests read a temporary directory). It references the sample and `NetTiller.TestKit` only. |
| `NetTiller.Sample.Workflow.Steps.Tests`, `NetTiller.Sample.DTFx.Activities.Tests` | `test/nettiller/Samples` | The workflow-step and Durable Task satellites of the sample pack, registered the way a host does it; each references its satellite and the TestKit only. |
| `NetTiller.ContainerLab.Tests` | `test/nettiller/ContainerLab` | The bridge between `ContainerLab` and NetTiller ([the NetTiller bridge](../../guide/containerlab/crash-safe-cleanup-bridge-and-integration-tier.md#9-the-nettiller-bridge)). |
| `NetTiller.Workflow.Tests` | `test/nettiller/Workflow` | The DTOs and contracts, the planners, the nine workflows on the replay harness ([section 13.4](#134-the-workflow-replay-harness-testnettillerworkflowharness)) and source hygiene ([section 12.2](../../guide/nettiller/12a-catalogue-replay-and-push-flow.md#122-replay-safety)). |
| `NetTiller.Workflow.Steps.Tests` | `test/nettiller/Workflow/Steps` | The steps, the failure mapper, the request checks and override policy, option validation, registration, output policy, secret scrubbing, logging and tracing ([section 13.3](#133-workflow-step-test-doubles)). |
| `NetTiller.Integration.Standalone.Tests` | `test/nettiller/Integration/Standalone` | The public API over real SSH and Telnet: an in-process scripted server for every SSH driver, a real OpenSSH server, the lab rows that reconfigure a real server on purpose, the governance rows, recorded session fixtures, the live tier against real routers, and the standalone-host proof ([section 13.6](integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone)). |
| `NetTiller.Integration.Workflow.Tests` | `test/nettiller/Integration/Workflow` | The workflow layer through its public surface, composed in one process over a real PostgreSQL-backed workflow store: the real workflows and steps against scripted devices and real servers, the `Port/Down` matrices, the deny-list rows and the ContainerLab tier ([section 13.7](integration-tiers.md#137-the-workflow-integration-project-testnettillerintegrationworkflow)). |
| `NetTiller.TestKit` | `test/nettiller/TestKit` | Not a test project but the library the test projects share: the transcript simulators, the scripted FxSsh server and its device catalogue, the OpenSSH target and lab fixtures, the replay SSH server, the live-tier helpers, shared fakes and the xunit adapters of the contract suites ([section 13.2](#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)). |
| `NetTiller.Integration.AotSmoke` | `test/nettiller/Integration/AotSmoke` | Not a test project but an executable: the native-AOT smoke host ([section 13.8](integration-tiers.md#138-the-native-aot-smoke-host)). |
| `Architecture.Tests` | `test/architecture` | Layering and tiers; the standalone rule (no workflow-engine or Durable Task project or package is reachable from `NetTiller.Core` or the other standalone NetTiller libraries, `NetTiller.Testing` included); the package-weight budgets and the shape of the AOT smoke host; the namespace rules; the banned time and sleep APIs in the read engine, the drivers, the governance, profiles, resilience and testing packages (`src/nettiller/Testing/Contracts` excluded, because the scenarios measure real time) and the step and activity layers; the no-reflection rule of the NetTiller libraries (including `Leasing` and `Testing`); the vendor-driver, feature-verb and feature-owner rules; the no-bind-mount rule of the live tier; the metric cardinality rule; CI test selection and timeouts; the coverage gate configuration; the rule that test projects link no source files; and the build-system invariants ([section 2](../../guide/nettiller/02a-layering-and-feature-model.md#2-projects-packages-and-layering)). |

`ContainerLab.Testing` (`test/foundation/ContainerLab/Testing`) is the second shared library: the Docker engine probe and
the machine-wide deploy lock that every Docker-backed test project uses ([ContainerLab testing](../containerlab/testing.md#11-testing)).
The tests of the Durable Task layer (`test/nettiller/DTFx`, `test/nettiller/Integration/DTFx`) are described in
[the DTFx guide](../../guide/dtfx/index.md).

### 13.1 Running the tests

From the solution root:

```bash
dotnet test                                                             # everything (see the note on CI scope in development-process.md)
dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj     # one project
dotnet test --project test/architecture/Architecture.Tests.csproj       # the layering rules
```

The default run of a unit-test project makes no network connection beyond loopback and starts no external process
(scripted transports, in-process servers and fakes stand in; the Git store of the configuration archive, below, is the
exception), and takes its time from a fake clock wherever the code under test accepts a `TimeProvider`. The workflow replay harness of
[section 13.4](#134-the-workflow-replay-harness-testnettillerworkflowharness) runs on a virtual
clock of its own: a timer jumps straight to its fire instant. The integration projects differ on purpose: their default
run opens loopback sockets (scripted SSH servers, Kestrel) and, when a Docker engine answers, starts containers. Every
test of `NetTiller.Integration.Workflow.Tests` that runs a workflow also needs the project's one shared PostgreSQL
container, because no in-memory workflow store exists ([section 13.7](integration-tiers.md#137-the-workflow-integration-project-testnettillerintegrationworkflow)).

Traits select the tiers. The runner takes `--filter-trait "Category=X"` (repeated options are alternatives) and
`--filter-not-trait "Category=X"` (each one excludes):

| Trait | Selects | Without a Docker engine |
|---|---|---|
| none of the below | The hermetic tests: scripted transports, loopback sockets, fakes. | Run, except the tests of `NetTiller.Integration.Workflow.Tests` that run a workflow: they need the shared PostgreSQL container and skip. |
| `Category=Docker` | Tests that start containers through Testcontainers (an OpenSSH server, a telnet server, the containerlab helper and its labs). | Skipped, with a reason. They **fail** when the engine answers but a container cannot be started. |
| `Category=Slow` | Tests that take long: the restart test and the port-down classes of the slow drivers in `NetTiller.Integration.Workflow.Tests` (which has a CI step for them) and in the Durable Task integration project, one SSH teardown test, the pattern-timeout test of the signature detector in `NetTiller.Core.Tests` (`SignatureDeviceTypeDetectorPatternTimeoutTests`, about 10 s, because a match-timeout seam does not exist yet), three large-input tests of the configuration diff and redactor in `NetTiller.Core.Tests` (`ConfigDiffTests.Compare_WithLargeIdenticalTexts_ReturnsEqualQuickly`, `ConfigRedactorTests.Redact_WithAdversarialLines_FinishesQuickly` and `ConfigRedactorTests.Redact_WithLargeConfiguration_FinishesQuicklyAndMasksEverySecret`), the session setup latency measurement (`SessionSetupLatencyTests`), and the measurements. | As the other traits of the test decide. |
| `Category=ContainerLab`, with `Lab=VyOS`, `Lab=Mixed`, `Lab=SrLinux`, `Lab=Frr`, `Lab=MikroTik` and the other families | The live lab classes: the `ContainerLab/` folder of `NetTiller.Integration.Workflow.Tests` and, with `Category=Docker`, the router classes of the live tier of the Standalone project. | Skipped with a reason; failed when an engine answers and the lab cannot be deployed. |
| `Category=Perf`, explicit | Measurements, run on request with `--filter-trait "Category=Perf" --explicit only`; the report files go to the directory named by `NETTILLER_LIVE_REPORT_DIR`. | Not run. |

There is no switch for the container tiers: each fixture asks the Docker engine itself ([the Docker-backed test tiers](../development-process.md#docker-backed-test-tiers)).
`--filter-not-trait "Category=Docker"` leaves the Docker tier out without touching Docker, and
`DOCKER_HOST=unix:///nonexistent.sock` makes no engine answer, so the tier skips. Where the Docker socket is exposed to
WSL by Rancher Desktop, set `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` first ([Rancher Desktop and WSL2](../containerlab/testing.md#15-rancher-desktop-and-wsl2)).

The tests of the Git store in `NetTiller.Management.Archive.Tests` run a real `git` (2.28 or later) in temporary
directories and fail when there is none. One of them plants hooks and a filter in such a directory, each of which only
writes a marker file, and checks that the store runs none of them. Its control runs plain `git` against the same traps,
to show that they are live. The control runs only when `NETTILLER_RUN_GIT_HOOK_CONTROL` is `1` and is skipped otherwise;
it needs a Unix shell.

CI runs each project and each tier as its own step from one Release build, with `--no-build` ([the CI pipeline](../ci.md#ci-pipeline)):

| Project | Job and steps |
|---|---|
| `NetTiller.Acme.Tests`, `NetTiller.ContainerLab.Tests`, the four governance test projects, `NetTiller.Health.Tests`, `NetTiller.Inventory.Tests`, `NetTiller.Inventory.NetBox.Tests`, `NetTiller.Inventory.Nautobot.Tests`, `NetTiller.Leasing.InMemory.Tests`, `NetTiller.Leasing.PostgreSQL.Tests`, `NetTiller.Profiles.Tests`, `NetTiller.Protocol.RestConf.Tests`, `NetTiller.Protocol.RestConf.Workflow.Steps.Tests`, `NetTiller.Protocol.RestConf.DTFx.Activities.Tests`, `NetTiller.Protocol.Telnet.Tests`, `NetTiller.Resilience.Tests`, `NetTiller.Templates.TextExtract.Tests` and `NetTiller.Testing.Tests` | `test-nettiller`: one step each (the steps that feed the [coverage gate](#139-the-coverage-gate) collect coverage). The `TextExtract` and converter tests run in `test-foundation`, `Architecture.Tests` in `test-architecture`. |
| The eleven vendor test projects and `NetTiller.Drivers.Tests` | `test-nettiller-drivers`: one step each. |
| The three sample test projects, `NetTiller.Workflow.Tests`, `NetTiller.Workflow.Steps.Tests`, `NetTiller.DTFx.Tests` and `NetTiller.DTFx.Activities.Tests` | `test-nettiller-engines`: one step each. |
| `NetTiller.Core.Tests`, `NetTiller.Protocol.Ssh.Tests` (and `ContainerLab.Tests`) | `test-nettiller`: a hermetic step (`--filter-not-trait Category=Docker`) and a Docker step (`--filter-trait Category=Docker`) for each; `ContainerLab.Tests` the same way in `test-foundation`. |
| `NetTiller.Integration.Standalone.Tests` | `test-nettiller-standalone`: a hermetic step and a Docker step (`--filter-trait Category=Docker --filter-not-trait Category=ContainerLab`); `test-live`: the live tier (`--filter-trait Category=ContainerLab`, the Gated tier excepted; legs `Lab=MikroTik` and `other`). |
| `NetTiller.Integration.Workflow.Tests` | `test-nettiller-workflow`: a hermetic step (`--filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab --filter-not-trait Category=Slow`), a Slow step (`--filter-trait Category=Slow --filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab`) in that job, and a Docker step (`--filter-trait Category=Docker --filter-not-trait Category=ContainerLab`) in `test-nettiller-workflow-docker`; `test-clab`: one leg per lab family (`Lab=VyOS`, `Lab=Mixed`, `Lab=SrLinux`, `Lab=MikroTik`, and `other` for the remaining `Category=ContainerLab` classes). |
| `NetTiller.Integration.AotSmoke` | `aot-smoke` ([section 13.8](integration-tiers.md#138-the-native-aot-smoke-host)). |

The hermetic step of `NetTiller.Integration.Workflow.Tests` starts the shared PostgreSQL container too, so `test-nettiller-workflow`,
`test-nettiller-workflow-docker` and the `test-clab` legs first require a Docker engine (the `docker info` step). Test counts drift as the suites grow,
so they are not listed here; the runner's `--list-tests` option with the filter of a step prints the current number.

### 13.2 Test doubles (`NetTiller.TestKit` and `test/nettiller/Core/TestDoubles`)

The engine is tested against **scripted devices**, never against mocks of the session, so the tests exercise the same
code path as production, from the bytes written to the channel to the parsed result.

The test code that more than one project needs lives in **`NetTiller.TestKit`** (`test/nettiller/TestKit`), a plain
library (not a test project) that the test projects that need it reference by project reference. Test code is never
shared by linking source files into each project (`Architecture.Tests` fails when a project file under `test/` links a
file), so there is one copy of every double and one set of statics. The shared fakes of `TestDoubles/` and `AllDrivers`,
`TestRegistries` and `ProbeDevices` of `Drivers/` are `public`, as are the fixtures that xunit injects into public test classes and the contract adapters; the
transcript simulators and the scripted servers stay `internal`, and the library grants `InternalsVisibleTo` to the test
assemblies that use them, each named in its project file. It references `NetTiller.Core`, `NetTiller.Testing`, the umbrella
`NetTiller.Drivers`, the two protocol packages, `ContainerLab.Testing`, FxSsh, Testcontainers, the DI container package and
the two xunit packages its fixtures need, and never the workflow engine, the Durable Task layer or ASP.NET Core, because
the standalone integration project reaches it ([section 2](../../guide/nettiller/02a-layering-and-feature-model.md#2-projects-packages-and-layering)). The registration of an
assembly fixture (`[assembly: AssemblyFixture]`) and an xunit collection definition stay in the project that owns the test
process. The doubles that need `NetTiller.Core` internals stay in `test/nettiller/Core/TestDoubles`.

| Folder of the TestKit | Content |
|---|---|
| `TestDoubles/` (namespace `GoldBull.NetTiller.TestKit.TestDoubles`) | The transcript simulators, the captures of real devices and the shared fakes (below). |
| `Drivers/` | `AllDrivers.Registry` (the registry of the umbrella verbs), `TestRegistries` (builds a registry; `AddNetTillerWithDefaultDrivers` in an options and a configuration-section form), `ProbeDevices` and `TestNormalizers` (the configuration normalizer that the container of a host with the default drivers hands out; one made with `new ConfigNormalizer()` does not apply the rules of the driver packages). |
| `Fixtures/` | `ScriptedSshServer` (an in-process FxSsh server) with `ScriptedDevice`, `ScriptedFault` and its device catalogue (`DeviceScenarios`), `ReplaySshServer`, the OpenSSH target and lab fixtures (`SshTargetFixture`, `SshLabFixture`, `SshLab`, `SshLabScripts`), `TestTime`, `ProtocolRegistrations`, and the names of test protocols: `TestProtocols.SSH` / `TELNET` and `TransportDescriptor.ForSshLike()`, `ForTelnetLike()` and `ForCustom(name)` (an invalid name fails with `ArgumentException`, `ParamName` `value`). The Docker engine probe (`DockerEngineProbe`) and the machine-wide deploy lock (`ContainerLabDeployLock`) come from `ContainerLab.Testing`. |
| `Live/` | `LiveNode`, `LiveClient` (with its `CreateRecording` methods) and `LiveMeasurement`: a real device or server of the live tier, described the way a consumer of the public API sees it; and the helpers of the RouterOS labs of the standalone, workflow and Durable Task integration projects: `RouterOsFirstLogin` (the password and the declined licence question of a fresh router), `RouterOsListing` (the flags of a terse listing) and `RefusedLoginRetryFactory` with `AddRefusedLoginRetry` (a login the router throttles is tried again, and counted). |
| `Contracts/`, `Adapters/` | The xunit adapters of the contract suites and the scenario sets built on TestKit doubles ([contract suites](#contract-suites)). |

| Type | Role |
|---|---|
| `ScriptedDeviceTransport` (TestKit) | An `IDeviceTransport` that answers writes from rules: `On(write, response)`, `OnRegex`, `Command(command, outputLines)`, a `Responder` callback, timed output with `EmitAfter`, `Close()` to simulate a remote close. With no rule it echoes the write and prints the prompt. `Writes` records everything the client sent. |
| `ManualTimeProvider` (`NetTiller.Testing`, public) | The one fake clock of every NetTiller test project, and the clock that the driver contract suite hands to the scripted device of a package's tests (`DriverSetupSample.OpenDevice`). Thread-safe (one lock over the clock and the timers), so the scripted transport and tests can use it from different threads. Advancing waits for no real time: `Advance` steps the clock from one due timer to the next, earliest first and, for the same due time, in the order the timers were armed, so a callback sees the clock at the time its timer was due and a 120 second commit timeout costs no wall-clock time; `AdvanceUntilCompletedAsync` drives a task to its end (when its step budget runs out it gives the task a few real seconds to finish on other threads, then throws `TimeoutException`), and `LocalTimeZone` is UTC. `LiveTimerCount` is the number of timers created and not disposed, and `CreateTimer`/`Change` refuse a negative due time or period other than `Timeout.InfiniteTimeSpan`, like the real `TimeProvider`. `ManualTimeProviderTests` and `ManualTimeProviderTimerTests` (in `NetTiller.Testing.Tests`) pin these semantics. `ScriptedDeviceTransport` also trips a fuse after six fake hours, so a wait loop that cannot end fails instead of hanging. |
| `InMemoryChannelPair`, `InMemoryChannelProvider`, `ChannelFaultPlan` (`NetTiller.Testing`, public, experimental `GBNP0005`) | A loopback for a package that talks over the neutral channel contract of Core (`IDeviceChannelProvider`), with no network. The pair has the `IDeviceChannel` of the code under test and the streams of the server, with half-close in both directions, a limit on unread data, latency on a `ManualTimeProvider`, `Exit` for a command and `LoseConnection`. The provider hands the request and the pair of each opening to a callback that plays the server, refuses the kinds its `Capabilities` switch off, holds the channel budget and counts the bytes the clients wrote. `ChannelFaultPlan` damages what the server writes: `DropMessage`, `DelayMessage`, `CloseMidMessage`, `Truncate` and `CorruptFraming`, on messages that are one write each or that end with a delimiter the test names. `InMemoryChannelPairTests` and `InMemoryChannelProviderTests` pin these semantics. |
| `CiscoIosScript`, `XrScript`, `NxosScript`, `AsaScript`, `EosScript`, `JunosScript`, `PanosScript`, `FortinetScript`, `HuaweiScript`, `VyosScript`, `NokiaSrlScript`, `FrrScript`, `MikroTikScript`, `LinuxShellScript` (TestKit) | A small stateful model per platform (prompt per mode, applied configuration, rejected lines, save count, commit behaviour). `Attach(time)` returns the transport. `NokiaSrlScript` keeps its candidates by name, its running configuration and its ports in the script, and the candidate a session is in with the session, so attaching the script twice models two SSH sessions, one after the other or at the same time; it lists and clears candidates and refuses one more than `MaxCandidates`, and does not model a commit comment, a conflict between two commits, or a failing `save startup`. |
| `NokiaSrlCaptures` (TestKit), `VyosCaptures` (Core tests) | Verbatim transcripts of real devices (SR Linux 26.7.2 and VyOS 2026.03, captured on 2026-10-09; the provenance is in the XML documentation) that the drivers, their simulators, the redaction corpus and the detection tests are written against. Not verbatim: secrets (replaced by made-up values of the same shape), the two PKI certificate lines of VyOS (cut), and the 511-character rule lines of SR Linux (abbreviated). `FrrScript` reproduces a captured `vtysh` session in the same way. The VyOS vendor test project holds its own copy of the VyOS transcripts (`VyosTranscripts`). |
| `MikroTikCaptures`, `MikroTikScript` (TestKit) | Verbatim transcripts of a RouterOS 7.23.8 (long-term) Cloud Hosted Router over SSH, captured on 2026-10-31 (the provenance is in the XML documentation), and the scripted device that plays them back: the one-line prompt with the identity, the sized login and the default login (which pages and draws the prompt twice), Safe Mode, the pager, the question a command leaves open when an argument is missing, an interface table that `disable` and `enable` change, the error replies and the export. Not verbatim: the system id (replaced by `XXXXXXXXXXX`). Not captured, so not modelled: the licence question of a first login, a login with no password set (the forced password change), the pager of the default login at the wide terminal, keys other than `q` at the pager prompt, paging of a command other than `/ip route print detail`, and the complete `/export verbose`; where a reply was not captured the script builds a labelled variant by substituting inside a captured member (the echoed command, the identity) or throws instead of printing text no device printed. RouterOS 6 could not be captured. |
| `FrrVtyshCaptures` (TestKit), `SrLinuxCaptures`, `VyosInterfaceCaptures`, `MikroTikInterfaceCaptures` (the last three in `test/nettiller/Workflow/Planning`, next to a copy of `FrrVtyshCaptures`) | The real status output of FRR 10.7.1, SR Linux 26.7.2, VyOS 2026.03 and RouterOS 7.23.8 for an up, a peer-down (RouterOS: an enabled tunnel that does not run), an administratively down and a missing port (RouterOS: the empty reply), for the classifier tests of the port-down profiles ([section 12.7](../../guide/nettiller/12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)). The simulated port-down matrix renders the FRR and SR Linux status text from these captures. |
| `TestSessions`, `DescriptorDriver`, `CandidateDevice` with `CandidateDescriptors`, `FakeDriverContext`, `SetupLatencyDevices` with `LatencyDevice`, `WallClockTransport` (TestKit, public) | Open a `DeviceSession` over a scripted transport (`TestSessions.OpenAsync(deviceType, transport, time)`, with `AllDrivers.Registry` unless a registry is passed; `TransportDescriptor.ForSshLike()` unless a test passes another protocol, `ForTelnetLike()` for a transport that logs in with a dialog), a platform of the test's own making, a device with a candidate configuration for the commit, save and discard flows, and a scripted device played on the real clock. `ScriptedDeviceTransport` and `ScriptChunk` are public too. |
| `ClientRig`, `FakeDeviceSessionFactory`, `ScriptedDeviceFarm`, `ScriptedTransportFactory`, `LinuxShell`, `VyosShell` (Core tests) | Build a client over the production session factory and scripted devices. The farm answers `frr` with `FrrScript`, `vyos` and its aliases with `VyosScript` and every other type with `LinuxShellScript`, and reads drivers from the registry of the umbrella verbs. The factory and the farm record every connection request, so client-level tests (gate, credentials, jump host settings) run without SSH. A client built with `AddNetTiller` needs a protocol verb (`UseSshLikeProtocol` in the Core tests). |
| `ModalDevice` (Core tests) | A scripted three-mode device (user, privileged, configuration). |
| `ControlledCloseTransport`, `GatedTransport` (Core tests) | A scripted device whose close a test controls (`CloseBehavior.Complete`, `Throw`, or `Hang` until completed or failed; an `IAbortableTransport` that counts `Abort` calls and can make them throw); a transport that holds a write or a read in flight. |
| `IosFileDevice`, `LinuxFileDevice`, `FileTransferRig`, `ScriptedFileTransferProvider` (in `test/nettiller/Core/Files/Devices`), `TempDirectory` (in `test/nettiller/Core/Files`) | The file-transfer tests: device file systems that answer the platform commands from a file table, a transfer provider whose device is a dictionary, a rig that runs a transfer the way the client does over a scripted session, and a self-deleting local directory. |
| `RecordingCredentialProvider`, `RecordingLeaseCoordinator`, `RecordingOperationFilter`, `RecordingPoolObserver`, `RecordingTranscriptSink`, `RecordingApprovalHook`, `RecordingAuditSink`, `RecordingCommandPolicy`, `RecordingSecretDecoder`, `CapturingLogger`, `TestMeterFactory`, `EventLog` (Core tests) | Record requests, releases, invocations, observations, entries, decisions and measurements; `EventLog` keeps the order in which the doubles of one test report. |

**Transcript style.** A driver test states the exact sequence of writes the driver must send and the prompts it expects,
for example `Assert.Equal(["\n", "\n", "set terminal width 512\n", "set terminal length 0\n"], transport.Writes)` for VyOS
session preparation. Keep transcripts in the driver's own test class and its script class; do not share mutable state
between tests.

#### Contract suites

The seams that a package supplies have framework-neutral scenario sets in the public testing package
(`GoldBull.NetTiller.Testing.Contracts`; no test framework, no reflection): each set lists `ContractScenario<THarness>`
values (`Name`, `Clause`, `RunAsync`). A broken clause throws `ContractViolationException`, a clause the harness cannot
exercise `ContractNotApplicableException`; `ContractCheck` is public, and `ContractProtocols` (`SshLike`, `TelnetLike`,
`Custom(name)`) describes the protocols a scenario uses when a harness names none. A package's test project can run a set
from `NetTiller.Testing` alone. `NetTiller.TestKit` adds an abstract xunit class in `Adapters/` for most seams (one `[Fact]`
per scenario named like it; a scenario the harness cannot exercise is reported as skipped, with the reason), and keeps
the three sets that need its doubles: the SSH channel provider, the session write gate and the connection guard.

| Seam (scenarios) | Abstract class | Derived in |
|---|---|---|
| `IDeviceTransport` (39) | `TransportContractTests` | `NetTiller.Core.Tests` (`ScriptedDeviceTransportContractTests`), `NetTiller.Protocol.Telnet.Tests` (`TelnetTransportContractTests`), `NetTiller.Protocol.Ssh.Tests` (`SshShellTransportContractTests`, the shell transport), `NetTiller.Sample.Tests` (`SampleTransportContractTests`, the transport of the sample package, every scenario run), `NetTiller.Testing.Tests` (`ReplayTransportContractTests`, [section 13.11](../../guide/nettiller/13-testing-your-app.md#1311-recording-and-replaying-a-session)) |
| `ISshChannelProvider` of the Ssh package (18, set in the TestKit) | `SshChannelProviderContractTests` | `NetTiller.Protocol.Ssh.Tests`: `InProcessSshChannelProviderContractTests` on the in-process server and, in the Docker tier, `OpenSshChannelProviderContractTests` on a real OpenSSH server |
| Device capability provider (9) | `DeviceCapabilityProviderContractTests<T>` | `NetTiller.Protocol.Ssh.Tests` (`SshChannelCapabilityProviderContractTests`, the SSH channel capability provider); `NetTiller.Testing.Tests` runs the set too. The harness builds a lease with `ContractCapabilityContext`, which takes a `TransportDescriptor` |
| Structured output parser (8) | `StructuredOutputParserContractTests` | `NetTiller.Core.Tests` (`CliOutputParserAdapterContractTests`, the parser adapter) |
| Feature verbs (the verbs of a package on its seams) | `FeatureVerbContractTests`, the xunit adapter of `FeatureVerbContractScenarios.All` | See below. The harness lists the verbs of a seam as a `FeatureVerbSet` and creates a builder for a credential domain. |
| Channel provider (`IDeviceChannelProvider`, experimental) (12) | `DeviceChannelProviderContractTests` | `NetTiller.Testing.Tests` (`InMemoryChannelProviderContractTests`, the in-memory provider); `NetTiller.Protocol.Ssh.Tests` (`SshDeviceChannelProviderContractTests`, the SSH provider over the in-process server, with no forward half-close and one reserved channel, the shell); `DeviceChannelProviderContractNegativeTests` breaks a provider in each place and requires the scenario of that place to fail with its name. The harness (`IDeviceChannelProviderContractHarness`) supplies the `Provider`, `BytesSent`, a `Request` for a kind and a behaviour of the remote end (`DeviceChannelContractRemote`), `LoseConnectionAsync` and `Capabilities` (`ForwardSupportsHalfClose`, `CanLoseConnection`, `ReservedChannels`). A carrier package derives `DeviceChannelProviderContractTests` and returns a new harness from `CreateHarnessAsync` |
| Transcript sink (`ISessionTranscriptSink`) (9) | `SessionTranscriptSinkContractTests` | `NetTiller.Core.Tests` (`FileSessionTranscriptSinkContractTests`, which reads the NDJSON files back; `MemorySessionTranscriptSinkContractTests`; `CompositeSessionTranscriptSinkContractTests`, the composite of several sinks) and `NetTiller.Sample.Tests` (`SampleTranscriptSinkContractTests`, the in-memory sink of the sample package). The harness hands over the sink, reads back what its store holds, and states `Capabilities` (`KeepsOrder`, `IsBounded`, `CanFailStore`, and the experimental `SupportsTypedMessages`); the scenarios cover the round trip, the correlation and operation name of typed messages, two sessions apart, use after disposal, concurrent appends, entries without text, a failing store, and cancellation. `SessionTranscriptSinkContractSuiteTests` breaks a sink on purpose in each place and requires the scenario of that place to fail with its name |
| Lease coordinator (`IDeviceLeaseCoordinator`) (29) | `LeaseCoordinatorContractTests` | `NetTiller.Core.Tests`: `InProcessDeviceLeaseCoordinatorContractTests` runs the scenarios on a fake clock and `InProcessDeviceLeaseCoordinatorRealTimeContractTests` on the real clock (the coordinator is internal, so the run lives in the core's tests); `NetTiller.Leasing.PostgreSQL.Tests` (`PostgreSqlLeaseCoordinatorContractTests`) runs the scenarios against the coordinator over the PostgreSQL store; `StoreBackedLeaseCoordinatorContractTests` runs the same scenarios against the coordinator over `SimpleLeaseStore`, a test-local store, on a fake clock and `StoreBackedLeaseCoordinatorContractRealTimeTests` on the real clock, with `HonoursTtl`, `HonoursFailurePolicy` and `CanLoseLease` on (the in-process run clears all three) and `IsSharedAcrossProcesses` cleared in both, so the three scenarios that pin the answers of the in-process coordinator are reported as not applicable there, and what that coordinator does with the time-to-live, the failure policy and a lost lease is pinned by its own tests (`StoreBackedDeviceLeaseCoordinatorTests`). `LeaseCoordinatorContractSuiteTests` runs the scenarios against the same coordinator with a fault added (grants beyond the capacity, case-sensitive keys, a constant fencing token, a wait that ends with another exception, a cancelled request that keeps its slot, ...) and checks that each fault fails the scenarios of its clause by name and that every scenario is the target of a fault of its own clause, except the two release-once scenarios, which `DeviceLease` guards itself (its own tests pin that). On the real clock the scenarios that let a wait limit run out also measure the wait and fail a request that ended before half of its limit; `LeaseCoordinatorWaitLimitSuiteTests` shows a coordinator that gives up on a finite wait at once failing them on the real clock and on the fake one. |
| Session write gate (`ISessionWriteGate`) (12, set in the TestKit) | `SessionWriteGateContractTests` | `NetTiller.Core.Tests` (`RegisteredSessionWriteGateContractTests`, one gate registered with the governance verb and handed to the sessions by the container; `ComposedSessionWriteGateContractTests`, two gates that split a deny list, so the composition is held to the contract as one gate is; `AllowingFirstSessionWriteGateContractTests`, a first gate that allows everything in front of one that denies), `NetTiller.Governance.PolicyEngine.Tests` (`PolicyEngineWriteGateContractTests`), `NetTiller.Governance.DenyLists.Tests` (`DenyListsWriteGateContractTests`) and `NetTiller.Sample.Tests` (`SampleWriteGateContractTests`, the gate of the sample). The harness (`ISessionWriteGateContractHarness`) hands over the `Gate`, the `Allowed` and `Denied` writes (`GatedWrite`), `CreateGateWithFailingDependencyAsync`, `CreateGateWithHangingDependencyAsync` and `Capabilities` (`DecidesPerWrite`, default `true`, cleared by a gate that keeps state; `CanFail`, default `false`, set when the harness can make the gate fail; `CallBound`, default `null`, the time bound the client puts on one call to the gate). Eleven scenarios drive a real `DeviceSession` over a scripted Cisco IOS device, with the gate handed in through `DeviceConnectionOptions.WriteGate`: an allowed write reaches the device unchanged, a denied write is refused before anything is written and the session stays usable, a refusal is not remembered, a configuration send is refused as a whole when any line, its configuration-mode command or its save is denied, the gate is told the kind and the text of each write and the whole list before the first line, an upload is asked once before anything is opened and is never allowed while the gate fails, a failing gate denies with fixed text, a gate that never answers is not let through at the bound (`CallBound`), a cancelled token never turns a denial into an allowance, and concurrent sessions each get the decision for their own write. `SessionWriteGateContractSuiteTests` breaks a gate on purpose in each place and requires the scenario of that place to fail with its name |
| Connection guard (`IConnectionGuard`) (16, set in the TestKit) | `ConnectionGuardContractTests` | `NetTiller.Core.Tests` (`RateLimitedConnectionGuardContractTests` and `LockingOutConnectionGuardContractTests`, one reference guard as a rate limit and as a lockout guard), `NetTiller.Resilience.Tests` (`TokenBucketGuardContractTests`, a bucket of five that does not refill during a scenario and refuses as `Busy`; `CircuitBreakerContractTests`; `LockoutGuardContractTests`) and `NetTiller.Sample.Tests` (`SampleConnectionGuardContractTests`, the guard of the sample). The scenarios run the guard inside a real client with a scripted device, registered through `AddConnectionGuard` and wrapped in a recorder that passes every call through. The harness (`IConnectionGuardContractHarness`) hands over the `Guard`, the `Clock` (a `ManualTimeProvider` that the scenarios advance to let the connect retry pass), `Capabilities` (`CanBeDrivenToRefusal`, default `true`; `Refusal`, `Busy` by default and `LockedOut` for a lockout guard; `KeepsStatePerDevice`, default `true`; `KeepsStatePerProtocol`, default `true`, cleared by a lockout guard; `CallBound`, default `null`) and `DriveToRefusalAsync(driver, device, ct)`, which brings the guard to refuse the next attempt for a device through a `ConnectionGuardContractDriver` (`ConnectAsync`, `ConnectAndFailAsync`), because the key of the credential fingerprint is random and belongs to the process, so a harness cannot build an attempt by hand. Sixteen scenarios: the first attempt is allowed, the first attempt of an endpoint is allowed, a refusal of the command line does not refuse another protocol, the connect retry asks once for every attempt, a guard driven to refuse refuses the call before anything is opened, a refusal names a reason code of its own and the declared kind, two devices are judged apart, the guard is told how each attempt ended and never throws while it learns, a failure while it learns changes nothing for the caller, an attempt that a later guard refused or that the caller canceled is told and gives back what it held, a guard that fails is refused with `guard.failed`, a later guard that never answers is refused at the bound (`CallBound`) and gives back what was held, the file channel of a transfer is an attempt of its own, and concurrent attempts are decided independently. `ConnectionGuardContractSuiteTests` breaks a guard in each place and requires the scenario of that place to fail with its name |
| Lease store (`IDeviceLeaseStore`) (27) | `LeaseStoreContractTests` | `NetTiller.Leasing.InMemory.Tests`: `InMemoryLeaseStoreContractTests` runs the scenarios on a fake clock that they advance and `InMemoryLeaseStoreContractRealTimeTests` on the real clock; `NetTiller.Testing.Tests` (`PublicInMemoryLeaseStoreContractTests`) runs them against the store that `UseInMemoryLeaseStore` registers, from the public surface only; `NetTiller.Leasing.PostgreSQL.Tests` (`PostgreSqlLeaseStoreContractTests`) runs them against the PostgreSQL store on the clock of the database; `LeaseStoreContractSuiteTests` (`NetTiller.Core.Tests`) checks the suite itself. The harness (`ILeaseStoreContractHarness`) supplies the `Store`, the `TimeProvider` its grants expire on and `Capabilities` (`IsSharedAcrossProcesses`, default `true`, which gives every call a longer bound; `ExpiresInRealTime`, default `true`, cleared by a store that keeps time on a `ManualTimeProvider`); 27 scenarios, a new device key in each, so a store in a shared system can run the suite more than once ([section 4.6](../../guide/nettiller/04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)) |
| Driver (a platform's descriptor and its registration) (9) | `DriverContractTests` | `NetTiller.Core.Tests`: `BuiltInDriverContractTests` runs every scenario for each of the 16 built-in platforms, `BuiltInLinuxDriverContractTests` derives the class; `NetTiller.Acme.Tests` (`AcmeDriverContractTests`) |

The eight seams below have no xunit adapter: a test class runs them as a theory over `All`.

| Seam (scenarios) | Set | Run in |
|---|---|---|
| Audit sink (3) | `AuditSinkContractScenarios` | `NetTiller.Core.Tests` (`CoreSeamContractTests`, `AuditSinkContractSuiteTests`), `NetTiller.Governance.AuditChain.Tests` (`HashChainedAuditContractTests`), `NetTiller.Sample.Tests` (`SampleSeamContractTests`) |
| Approval hook (6) | `ApprovalHookContractScenarios` | `NetTiller.Core.Tests` (`CoreSeamContractTests`, `ApprovalHookContractSuiteTests`), `NetTiller.Sample.Tests`. Not run against `CallbackApprovalHook` of the approval package, which has its own tests. |
| Command policy (6) | `CommandPolicyContractScenarios` | `NetTiller.Core.Tests` (`CoreSeamContractTests`, `CommandPolicyContractSuiteTests`), `NetTiller.Governance.PolicyEngine.Tests` (`PolicyEngineContractTests`), `NetTiller.Governance.DenyLists.Tests` (`DenyListsPolicyContractTests`), `NetTiller.Sample.Tests` |
| Endpoint operations over `IDeviceOperationRunner` (experimental) (35) | `EndpointContractScenarios` | `NetTiller.Core.Tests` (`RunnerEndpointContractTests` and `EchoEndpointContractTests` run the real runner; `StubRunnerEndpointContractTests` runs a runner that does the work and nothing else, which every scenario must fail with its name); `NetTiller.Protocol.Ssh.Tests` (`SshExecEndpointContractTests`, over SSH exec channels); `NetTiller.Protocol.RestConf.Tests` (`RestConfEndpointContractTests`, over `RestConfContractHarness`: the real runner as `AddNetTiller` and `UseRestConfProtocol` register it, over the loopback server; a scenario that does not apply to RESTCONF is skipped with its reason and `RestConfHarnessCapabilityTests` pins each of them). A protocol package derives the `EndpointContractTests` adapter and supplies an `IEndpointContractHarness`: the real runner over its client, the `RecordingSinks` and a `LoopbackDeviceBase` device. The redaction and transcript scenarios register `RecordingSinks.Transcripts`; a harness whose host records nothing sets `RecordsTranscripts` to `false`. The guard, lockout, engine and deny-list scenarios take what they need from `RunnerWithResilience`, `PolicyDenyingWrites` and `RunnerWithDenyLists`, which are `null` by default; `NetTiller.Resilience.Tests`, `NetTiller.Governance.PolicyEngine.Tests` and `NetTiller.Governance.DenyLists.Tests` each derive `MemoryLineEndpointContractHarness` of the TestKit and supply the one of their package. |
| Device credential provider (4) | `DeviceCredentialProviderContractScenarios` | `NetTiller.Core.Tests` (`DeviceCredentialProviderContractSuiteTests`, against test doubles) |
| Secret decoder (6) | `SecretDecoderContractScenarios` | `NetTiller.Core.Tests` (`CoreSeamContractTests`, `SecretDecoderContractSuiteTests`), `NetTiller.Sample.Tests` |
| Device inventory source (6) | `DeviceInventorySourceContractScenarios` | `NetTiller.Core.Tests` (`CoreSeamContractTests`, `DeviceInventorySourceContractSuiteTests`), `NetTiller.Sample.Tests`, `NetTiller.Inventory.Tests` (the composite and cached sources), `NetTiller.Inventory.NetBox.Tests`, `NetTiller.Inventory.Nautobot.Tests` |
| State source (3) | `StateSourceContractScenarios` | `NetTiller.Core.Tests` (`StateSourceContractSuiteTests`, against test doubles) |
| Template source (8) | `TemplateSourceContractScenarios` | `NetTiller.Core.Tests`: `CoreSeamContractTests` (an in-memory source), `TemplateSourceContractSuiteTests` and `EmbeddedTemplateSourceContractTests` (all eight on the built-in `EmbeddedTemplateSource`, behind a lock adapter). The sample has no template source. |

**Endpoint doubles.** `NetTiller.Testing` ships `LoopbackDeviceBase`, which counts the connections, requests and bytes
that reach a test device, so that "nothing was sent" is an assertion; `InMemoryEndpointDevice`, a message device whose
replies, faults and delays are scripted and run on a `ManualTimeProvider`; and `RecordingSinks`, the audit and
transcript sinks, logger, span and meter listeners, command policy, approval hook, write gate and connection guard that
record every call and can be told to refuse or throw.

**RESTCONF doubles.** The test project of the RESTCONF package (`test/nettiller/Protocol/RestConf`) carries two servers of its own, neither of them shipped.
`RestConfLoopbackServer` (`Loopback/`) is a RESTCONF server behind an `HttpMessageHandler`, so a test opens no socket: host-meta,
the root resource and the data resources of RFC 8040 sections 3 and 4 in JSON and XML, entity tags and preconditions, the `errors`
body of section 7 and faults on demand (`RestConfLoopbackFaults`). It reads no YANG schema, so a test declares its lists and
operations, and it counts what reaches it, so that "nothing was sent" is an assertion here too. `RestConfKestrelFixture`
(`Kestrel/`) is a RESTCONF service on a real Kestrel listener of a free loopback port, for what the handler cannot show: the TLS
handshake and its versions, a certificate of the server that the client must trust or pin, a client certificate that the listener
may require, a listener that speaks plain HTTP, and the limits on what a service sends. It makes a self-signed certificate
when a test gives none. This is why the test project references the ASP.NET Core shared framework; no shipped project does.

The `*ContractSuiteTests` classes break a double on purpose in each place and require the matching scenario to fail. An
approval hook or a command policy that throws, answers `null` or cancels itself is not failed for it: the interfaces
document that the client takes this as the denial `approval.failed` or `policy.failed`, and the suites judge what reaches
the caller. A call of several commands is sent only under the kinds that carry several (`SendCommands`, `SendConfig`).
`ApprovalHookContractCapabilities.AnswerBound` (default 30 seconds) bounds a hook's answer.

**NETCONF doubles.** The test project of the NETCONF package carries its own device, which is not shipped.
`NetConfLoopbackServer` (`Loopback/`) is a NETCONF server written from RFC 6241 and RFC 6242 that shares no class with the
client codec, so that one mistake cannot pass on both sides. It keeps datastores, locks and confirmed commits and injects
faults (`NetConfServerFaults`). `NetConfLoopbackConnector` puts it behind an in-memory channel pair in place of the TLS
connector, and `NetConfTlsLoopbackFixture` serves it on a TLS listener of a free loopback port, with a client certificate, for
what the pipe cannot show. `NetConfContractHarness` is the adapter of the endpoint contract.

**Feature verbs.** `FeatureVerbContractScenarios` reads the feature catalog of a host, which needs a container: the
harness builds it (`ReadCatalog(services)`), because the package references only the DI abstractions. Its lists:

| List | Scenarios | Checks |
|---|---|---|
| `All` | 6 | Exclusive selection, idempotent add, removing or updating an absent item, two credential domains, a container verb called from a keyed builder. The xunit adapter runs exactly these. |
| `ContainerSeams` | 6 | Exclusive selection of a seam of the whole container from the same and from another builder, the other overload (`FeatureVerbSet.AddOverload`; the first route registers the item once), two items in service-collection order whichever is added first, removing an item in force, and the owner (`FeatureVerbSet.Owner`) on every record and finding, including the problem of a second builder's selection. |
| `ScopeOpeners` | 1 | The verb that opens a scope builder with an empty callback changes nothing. |
| `DomainItems` | 1 | Adding and removing in one domain leaves the others alone. |
| `TemplateVerbs` | 4 | The template pack and template verbs (run by `TemplateVerbContractTests` of `NetTiller.Templates.TextExtract.Tests`). |
| `PackageSeams` | 1 | A reserved log-event block is free and holds the package's event ids. |

A package runs the lists beyond `All` with its own facts or theories over them (`FeatureVerbContractScenarios.Find`).
When a set supplies `FeatureVerbSet.Owns`, it is asked about each registration on its own. The consumers of the
contract include `NetTiller.Acme.Tests` and `NetTiller.Core.Tests` (each has its own `AcmeFeatureVerbHarness` and
`AcmeFeatureVerbContractTests`; the Acme project also runs `ContainerSeams` and the log-block scenario),
`NetTiller.Protocol.Ssh.Tests` (`SshProtocolContractTests`), `NetTiller.Sample.Tests` (`SampleFeatureVerbContractTests`:
five of the six of `All`, all but the update scenario, the scope opener and the six of `ContainerSeams`; the log-block
scenario is not applicable), `NetTiller.Resilience.Tests` (the three guards and the connect retry), the four governance
test projects, `NetTiller.Health.Tests`, `NetTiller.Leasing.InMemory.Tests` and `NetTiller.Profiles.Tests`
([checking a feature verb](../../guide/nettiller/02c-third-party-package-and-standalone-guarantee.md#checking-a-feature-verb)).

`NetTiller.Core.Tests` also runs the core's own verbs as a matrix, `FeatureVerbPairMatrixTests` with `FeatureVerbPairs`
(`Contracts/`): 27 pairs of verbs against the 14 scenarios of `All`, `ContainerSeams`, `ScopeOpeners` and `DomainItems`,
with a literal table of what applies. Everything not run is in one pinned list with a reason: whole verbs (for example
those with a harness of their own, those with no second item or nothing to record, and the four template verbs of the
templates scope, which only an engine implements and the project references none) and eight cells, three of them
expected failures of `UseOutputParser`, which records nothing in the
feature log.

**The lease coordinator harness.** `ILeaseCoordinatorContractHarness` supplies the `Coordinator`, the `TimeProvider` its
waits run on, and `Capabilities`: `WaitsInRealTime` (default `true`; a coordinator built on a `ManualTimeProvider` clears
it, and the scenarios advance that clock to let a wait limit run out, and report themselves as not applicable when the
provider is no `ManualTimeProvider`), `HonoursTtl`, `HonoursFailurePolicy`, `CanLoseLease` (all `true` by default, the
behaviour of a coordinator over a store; the in-process coordinator clears them, which turns on the scenarios that say its
leases outlive any time-to-live, that both failure policies behave alike, and that its lost token never fires) and
`IsSharedAcrossProcesses` (default `true`; gives every call a longer bound). Every scenario uses a new device key, bounds
every call so that a hung coordinator fails the scenario with a message, and receives a fresh harness.

**The driver contract suite is the way to check a driver.** `DriverContractScenarios` checks one platform, built-in or
from a package, through the public API only (the descriptor, `DeviceDriverRegistry.TryGetPlatform`,
`TryGetFileTransferCommandSet`, `DeviceDriver.GetTemplatePlatforms` and `DeviceSession`), so a package's test project
needs `NetTiller.Testing` and its driver, nothing of the library's internals. The harness (`IDriverContractHarness`)
supplies the `Descriptor`, the `Registry` that holds the driver, the declarations of `DriverContractCapabilities`, and
the scripted data of the scenarios that need it. Nine scenarios:

| Scenario | Checks |
|---|---|
| `Descriptor_Validated_ReportsNoViolation` | `PlatformDescriptor.Validate()` is empty. |
| `Keys_OfThePlatform_AreRegisteredAsTheNameAndTheAliases` | The registry holds the name and every alias of the platform as a key, and no other key stands for the platform: a key names a platform and no protocol, so no `_ssh` or `_telnet` variant is registered. |
| `Detection_OfThePlatform_HasCompilingSignaturesUnlessItIsGeneric` | A platform that can be recognized carries signatures, the generic one (`IsGeneric`) carries none, every pattern compiles and every priority is in range. |
| `Extensions_OfThePlatform_AreValidAndDeclared` | The platform extensions (`PlatformDescriptor.Extensions`) of the descriptor, and of the platform as the registry answers it (`TryGetPlatform`, which adds the ones attached in the registry), have no violation under `Extensions[`, and their keys are exactly the `ExtensionKeys` the capabilities declare, checked in both directions. A platform that carries no extension declares none; the profiles of the built-in platforms are held outside the descriptors, so the built-in harness declares none. |
| `FileTransfer_OfThePlatform_NamesACommandSetOfTheRegistryOrNone` | The command set that `FileTransferPlatform` names is held by the registry, or `HasFileTransfer` is `false` and none is named. |
| `Templates_OfThePlatform_ResolveOrAreDeclaredAbsent` | For every key, `GetTemplatePlatforms` starts with the driver's template platform, has no duplicate, and, when the harness knows the template platforms of the host (`TemplatePlatforms`), reaches templates exactly when `HasTemplates` is `true`. |
| `Prompt_OfThePlatform_ReadsTheSamplesOfTheDevice` | The prompt rules recognize every `DriverPromptSample` that is a prompt, read its mode, and take the others for output. Not applicable without samples. |
| `Protocols_OfAnyName_AreAcceptedByTheLoginStylesOfTheDescription` | A session opened with `DeviceSession.CreateAsync` over a protocol of any name is accepted by every key of the platform when the descriptor lists the login style of the protocol (`AcceptedLogins`), and refused when it does not: a platform is matched by how a protocol logs in, never by what it is called. |
| `Setup_OnTheFakeClock_StaysWithinTheExpectedBudget` | A session over each `DriverSetupSample` (a scripted device on `ManualTimeProvider`) stays within its `DriverSetupBudget`: open, first command, enter and leave the configuration mode, close. The budget is an input of the harness, per device type and session protocol (`cisco_ios` over Telnet costs more than over SSH; `DriverSetupSample.Protocol`, a `TransportDescriptor`, describes the protocol the scripted device stands in for), not a property of the descriptor: nothing in the library reads it. Not applicable without a scripted device. |

A part that a platform may leave out is declared, not skipped: the scenario fails a platform that declares a part
it does not carry (an extension key, templates, a file-transfer command set) and one that carries a part it does not declare. `DriverContractSuiteTests` makes a complete
platform of its own incomplete in one place for each scenario and checks the message. A package's test project runs the
scenarios from `NetTiller.Testing`, or derives `DriverContractTests` of the TestKit and gives it the harness of its
platform; the closure of `NetTiller.TestKit` is heavy (the SSH and Telnet packages, the vendor drivers, FxSsh and
Testcontainers).

### 13.3 Workflow step test doubles

`FakeNetTillerClient` records the high-level calls (`Commands`, `Configs`, `ConfigReads`, `Probes`, `Transfers`) and lets
a test return or throw whatever it wants. The steps open sessions through the internal `IDeviceRunner` and
`IDeviceOperations` seam, and `ClientDeviceRunner` adapts that seam to the fake client (a fake cannot produce a
`DeviceSession`); `SessionDeviceOperationsTests` covers the production implementation. `TestHarness` builds a step with
predictable options and exposes the secrets it configured (`PASSWORD`, `ENABLE_SECRET`), which the tests assert never
appear in any result, failure, log or metric tag. `FakeCliOutputParser` (a fake `ICliOutputParser`) stands in for the
parser, `CapturingLogger`, `CapturingLoggerFactory` and `TestMeterFactory` observe the logs and the instruments of one
test, and `RecordingStepWorkerBuilder` records the name and version of every step and workflow that a registration adds.
The step tests use the `ManualTimeProvider` of `NetTiller.Testing`
([section 13.10](../../guide/nettiller/13-testing-your-app.md#1310-the-public-testing-package-nettillertesting)) too: one fake clock with one set of
semantics (thread-safe, because a step under test creates and disposes timers on thread-pool threads while the test
advances the clock; `LiveTimerCount` proves that the step released its timers).

### 13.4 The workflow replay harness (`test/nettiller/Workflow/Harness`)

`NetTillerWorkflowHarness` runs the real NetTiller workflows against fake steps by driving `WorkflowReplayExecutor` turn by
turn on an in-process virtual clock: no workflow engine, no store and no real time. Every turn is a fresh executor that
replays the instance's whole history from scratch, so determinism is checked on every turn: a body that decided
differently on its Nth replay throws `NonDeterministicWorkflowException`, which the harness surfaces as a
`WorkflowStatus.Failed` completion before any result exists. Creating a timer jumps the virtual clock straight to its
fire instant and fires it in the same dispatch pass, so a workflow with minutes of backoff between steps runs in
milliseconds. The steps scheduled in a turn and the sub-workflows it creates are dispatched **concurrently** (with
`Task.Run`: a fake step can block its thread synchronously, for example on a `Barrier` that the devices of a fleet wave
meet at, before it reaches an await, and cooperative interleaving alone would not overlap a wave the way independent
workers do). A sub-workflow runs recursively to its own completion, following its own continue-as-new chain, on the same
fake fleet and step registrations as its parent, before the parent's turn loop resumes.

- `NetTillerWorkflowHarness.Start(HarnessOptions?)` builds a harness with `AddNetTillerWorkflows()` (or the subset named by
  `HarnessOptions.WorkflowTypes`) and `AddAnnotatedStepsFromInterface<T>` run against a recording
  `IWorkflowWorkerBuilder`, so the registration of names, versions and service keys is the production one;
  `HarnessOptions.Domains` registers fake steps for further keyed credential domains besides the default one.
  `RunAsync<TOutput>(name, version, input, cancellationToken)` starts an instance and runs it, with every
  continue-as-new generation and sub-workflow it creates, to a final status, and returns a `HarnessRun<TOutput>`
  (`Status`, `RawOutput`, `Output`, `FailureDetails`, and `Result`, which throws with a clear message when the run did
  not complete successfully). `GetHistory(instance)` and `GetExecutions(instanceId)` expose the recorded
  `WorkflowEvent`s per generation for assertions on the shape of the history (scheduled-step counts, timer counts).
- `FakeFleet`, `FakeDevice`, `FakePlatform`, `FakeCommitResult` and `FakeNetTillerSteps` model devices behind the command
  and configuration step interfaces: a running configuration, a candidate and a commit (per `FakePlatform`: classic,
  Cisco IOS-XR, Junos, PAN-OS, VyOS, Huawei VRPv8), a line containing `REJECT` that the device rejects, and injected
  failures, including an unconfirmed commit. Hooks script a device per call: `OnProbe`, `OnDetect`, `OnCommand`,
  `OutputCut`, `CommandError`, `OnGetConfig`, `OnSendConfig`, `OnSaveConfig`, `OnCommit` and `Latency`.
  `FakeNetTillerSteps` serves the interfaces per credential domain and reports failures the way the step implementation
  does: the failure kind and retry flag of a result and the three rollback outcomes. It answers the `Port/Profile` step from
  `FakeFleet.PortProfiles` (a platform of a package is a profile added there; a `null` value is a platform without one) and,
  for a device type that is not there, from the profiles of the platforms of `AllDrivers.Registry` through the reader of the profiles package and the mapper of the step;
  `FakeFleet.OnPortProfile` scripts the step (it throws to fail it), and `PortProfileCalls` counts its calls. The step
  reaches no device, so it is not one of the calls of `FakeFleet.Operations`. `FakeDevice.OnDetect` scripts the
  device type detection, so a test can see which device type every request named
  (`PortDown_DeviceTypeDetected_CarriesItOnEveryCommandCall` and `PortDown_DeviceTypeDetected_StartsBothChildPushesWithIt`
  prove that a detected type reaches the status batch, the diagnostics, the re-reads and both child pushes).
- `HarnessOptions.MaxTurnsPerGeneration` (default 1,000) is a **turn budget, not a wall-clock one**: nothing here runs on
  real time, so a workflow that never reaches a terminal status within it is a logic bug (an unbounded retry loop, most
  commonly), not something a longer timeout would resolve.
- `WorkflowReplayCoverageTests` runs each of the nine workflows, with every child it starts, against devices that answer
  with the current contract data (a failure category and retry flag, the three rollback states, an unclassified port
  state, the port-state profile of the platform) and requires the same decisions and the same result on every replay; `WorkflowRetryAuditTests` pins which step
  calls are retried and which are not ([section 12.1](../../guide/nettiller/12a-catalogue-replay-and-push-flow.md#121-catalogue)); `WorkflowInputFailureTests` checks that an input
  with several faults fails naming every problem before any step, timer or child exists; `ReplayHarnessTests` proves
  that the harness is sensitive to non-determinism.
- `SourceHygieneTests` scans the workflow sources for forbidden APIs ([section 12.2](../../guide/nettiller/12a-catalogue-replay-and-push-flow.md#122-replay-safety)); the planners
  (`Planning/`) have exhaustive pure unit tests; `WorkflowCatalogTests` and the DTO serialization tests
  (`DeviceDtoSerializationTests`, `WorkflowDtoSerializationTests`) pin the names, versions and DTO round-trips that
  running workflows depend on.

### 13.5 Integration tests against a real SSH server

Four classes in `test/nettiller/Core/Integration` (`LinuxDriverSshIntegrationTests`, `OpenLeaseSshIntegrationTests`,
`ScpSshIntegrationTests` and `ScpShellSyntaxNamesIntegrationTests`, all `[Trait("Category", "Docker")]`) run the whole
stack (DI, client, lease coordinator, session factory, SSH transport, session engine) against a real OpenSSH server using
the `linux` device type: commands and large outputs, the terminal, cancellation, remote close, session logs, host-key
policy, `sudo` elevation, the open lease, SCP transfers (including remote names made of shell syntax, which must stay
data) and jump hosts. The Docker tier of `NetTiller.Protocol.Ssh.Tests` (`Docker/`: authentication, channels, host
keys, jump host, probe, server limits, the channel-provider contract) composes the same TestKit fixture in
`OpenSshLabFixture`: one container for the collection, which the tests reconfigure and put back. They use real sockets
and the system clock.

They find their server the way the standalone integration project does, because they use its fixture: `SshTargetFixture`
comes from the TestKit (a project reference, not a copy; `NetTiller.Core.Tests` registers it as an assembly fixture in
`Integration/AssemblyFixtures.cs`), and `IntegrationEnvironment` is only a thin adapter that turns the
resolved `SshTarget` into client options. The resolution order, the environment variables (`NETTILLER_IT_HOST` and its
companions, `NETTILLER_IT_ALLOW_WRITES`, `NETTILLER_IT_OPENSSH_IMAGE`), the Docker engine probe, the pinned Strict host key,
the skip and failure reasons and the `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` hint are those of the OpenSSH tier in
[section 13.6](integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone); nothing is duplicated here.
The `Testcontainers` package reference of the project is test-only.

What differs from the standalone project:

- **Writes.** The tests that upload, overwrite or elevate (the SCP round trip, the refusal to overwrite, the Strict
  transfer, `sudo`) always run against the disposable container; against a bring-your-own host they run only with
  `NETTILLER_IT_ALLOW_WRITES=1`, and the `sudo` test also needs `NETTILLER_IT_SECRET`. The rest (commands, probe, host-key
  checks, the missing-file download) changes nothing on the server and also runs against a bring-your-own host.
- **Jump hosts.** The jump host tests use `BastionFixture`, a second assembly fixture that starts a second container
  of the same image and switches its `sshd` to `AllowTcpForwarding yes` (the image disables it; the reload happens once
  per run, in that container only, so it cannot disturb the other tests). The fixture is ready when a pinned connection
  through the bastion to its own `sshd` answers, not after a fixed pause (a connection right after the reload can still
  reach the old `sshd`): the poll is bounded, pauses 500 ms between attempts, retries connection-level errors only and
  ends at once on a host-key or login failure (`SshTargetFixture.PollUntilAnsweredAsync`). The container is its own
  bastion: the tests tunnel through it to `127.0.0.1:2222` and pin the two hops by `host:port`. They skip against a
  bring-your-own host, which is never reconfigured.
- **Lifetime.** One container per test run for the shared target and one for the bastion, started lazily by the first
  test that needs it, random names, labelled `goldbull.nettiller.it`, removed when the run ends (Testcontainers' reaper
  removes them even after a crash).

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # only where the reaper is unreachable (Rancher Desktop on WSL)
dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj                                          # everything; the Docker tier starts two containers
dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj --filter-not-trait "Category=Docker"     # hermetic only; no Docker is touched
DOCKER_HOST=unix:///nonexistent.sock dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj    # no engine answers: the Docker tier skips with a reason
NETTILLER_IT_HOST=127.0.0.1 NETTILLER_IT_PORT=2222 NETTILLER_IT_USER=tester NETTILLER_IT_PASSWORD='...' NETTILLER_IT_HOST_KEY='SHA256:...' \
    dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj --filter-trait "Category=Docker"     # your own server (read-only tests)
```

Any OpenSSH server works as the bring-your-own host if it provides `scp` (the legacy `scp -t`/`scp -f` exchange that
SSH.NET speaks), `sh`, `sha256sum`, `df`, `wc`, `test`, `stat` (`-L -c %a`, GNU or BusyBox), `chmod`, `mkdir` (`-m`),
`mv`, `rmdir`, `rm` (what the transfer runs), and `ls` (which the tests themselves use, with `mkdir`, `stat`, `chmod`
and `rm -rf`, to prepare and inspect the server), and a writable `/tmp`; a `linuxserver/openssh-server` container has
them. The tests create files under `/tmp` with random names and remove them. The host key is always pinned (the tests
never accept an unknown key), so `NETTILLER_IT_HOST_KEY` is required.

No workflow unit test needs a container. The live workflows run in `NetTiller.Integration.Workflow.Tests`
([section 13.7](integration-tiers.md#137-the-workflow-integration-project-testnettillerintegrationworkflow)) and by hand with the
`samples/Web/NetTillerWorker` sample ([section 1.5](../../guide/nettiller/01-standalone-use.md#15-samples)).

### 13.9 The coverage gate

CI gates line and branch coverage of the NetTiller libraries and of the TextExtract engine and converter they build on
(the same file also gates the other products and more foundation libraries, see [Coverage gate](../ci.md#coverage-gate)).
The `dotnet-test` steps with `coverage: true` (for NetTiller, the hermetic legs of the unit-test projects) collect
coverage with the `Microsoft.Testing.Extensions.CodeCoverage` extension that `test/Directory.Build.targets` gives every
`.Tests` project.
The `coverage-gate` job compares the Cobertura files they write with the minimums in `coverage-thresholds.json` through
`scripts/pwsh/Test-CoverageGate.ps1`. A missed minimum fails the run and blocks `pack`; on a pull request a minimum that
is lower than the one on the base branch fails too. The `build` job runs a self-test of the gate script first.

| Package | Fed by the legs |
|---|---|
| `GoldBull.NetTiller.Core` | `nettiller-core-hermetic` (`NetTiller.Core.Tests`, not the `Docker` tier), `nettiller-acme` and the eleven vendor legs `nettiller-drivers-<vendor>` |
| `GoldBull.NetTiller.Drivers` (line coverage only) | `nettiller-drivers` |
| `GoldBull.NetTiller.Drivers.Arista`, `.Cisco`, `.Fortinet`, `.Frr`, `.Huawei`, `.Juniper`, `.Linux`, `.MikroTik`, `.Nokia`, `.PaloAlto`, `.Vyos` | the leg `nettiller-drivers-<vendor>` of the vendor's own test project and `nettiller-core-hermetic` (`.Frr` and `.Nokia`: line coverage only) |
| `GoldBull.NetTiller.Governance.Approval`, `.AuditChain`, `.DenyLists`, `.PolicyEngine` | `nettiller-governance-approval`, `nettiller-governance-auditchain`, `nettiller-governance-denylists`, `nettiller-governance-policyengine` |
| `GoldBull.NetTiller.Health` | `nettiller-health` |
| `GoldBull.NetTiller.Inventory` | `nettiller-inventory` |
| `GoldBull.NetTiller.Inventory.Nautobot` | `nettiller-inventory-nautobot` |
| `GoldBull.NetTiller.Inventory.NetBox` | `nettiller-inventory-netbox` |
| `GoldBull.NetTiller.Leasing.InMemory` | `nettiller-leasing-inmemory` |
| `GoldBull.NetTiller.Profiles` | `nettiller-profiles` |
| `GoldBull.NetTiller.Protocol.NetConf` | `nettiller-netconf` (`NetTiller.Protocol.NetConf.Tests`) |
| `GoldBull.NetTiller.Protocol.RestConf` | `nettiller-restconf` (`NetTiller.Protocol.RestConf.Tests`) |
| `GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions`, `.Workflow.Steps` | `nettiller-restconf-workflow-steps` (`NetTiller.Protocol.RestConf.Workflow.Steps.Tests`) |
| `GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions`, `.DTFx.Activities` | `nettiller-restconf-dtfx-activities` (`NetTiller.Protocol.RestConf.DTFx.Activities.Tests`) |
| `GoldBull.NetTiller.Protocol.Ssh` | `nettiller-ssh-hermetic` (`NetTiller.Protocol.Ssh.Tests`, not the `Docker` tier) |
| `GoldBull.NetTiller.Protocol.Telnet` | `nettiller-telnet` |
| `GoldBull.NetTiller.Resilience` | `nettiller-resilience` |
| `GoldBull.NetTiller.Templates.TextExtract` | `nettiller-templates-textextract` |
| `GoldBull.NetTiller.Testing` | `nettiller-testing`, `nettiller-core-hermetic`, `nettiller-ssh-hermetic`, `nettiller-telnet`, `nettiller-leasing-inmemory`, `nettiller-templates-textextract`, `nettiller-acme` |
| `GoldBull.TextExtract` (the foundation engine) | `textextract-engine` (`TextExtract.Tests`) |
| `GoldBull.Apps.Cli.TextExtract` (the converter app and its importer) | `apps-cli-textextract` (`Apps.Cli.TextExtract.Tests`) |
| `GoldBull.NetTiller.Workflow` | `nettiller-workflow` (`NetTiller.Workflow.Tests`) |
| `GoldBull.NetTiller.Workflow.Abstractions` | `nettiller-workflow`, `nettiller-workflow-steps` |
| `GoldBull.NetTiller.Workflow.Steps` | `nettiller-workflow-steps` (`NetTiller.Workflow.Steps.Tests`) |
| `GoldBull.NetTiller.DTFx` | `nettiller-dtfx` (`NetTiller.DTFx.Tests`) |
| `GoldBull.NetTiller.DTFx.Abstractions` | `nettiller-dtfx`, `nettiller-dtfx-activities` |
| `GoldBull.NetTiller.DTFx.Activities` | `nettiller-dtfx-activities` (`NetTiller.DTFx.Activities.Tests`) |

A group entry (`NetTiller*`) also gates the NetTiller packages taken together. The Docker tiers, the ContainerLab tiers
and the integration projects (`NetTiller.Integration.Standalone.Tests`, `NetTiller.Integration.Workflow.Tests`,
`NetTiller.Integration.DTFx.Tests`) never feed the gate, so a NetTiller figure never depends on a container or a lab.
`GoldBull.NetTiller.TestKit` and `GoldBull.ContainerLab.Testing` are test libraries and are ignored;
`NetTiller.ContainerLab` is not gated. The thresholds file, the `-Update` and `-RatchetBaseline` options, the folder rule,
how to run the legs and the gate locally, and the ratchet in pull requests are described in
[Coverage gate](../ci.md#coverage-gate) of the workflow guidelines.

### 13.15 Vendor test projects and the aggregate checks

Each vendor package has its own test project, `test/nettiller/Drivers/<Vendor>/NetTiller.Drivers.<Vendor>.Tests`, which
references the vendor project and `NetTiller.TestKit` (the Cisco one also the template packages) and is the one assembly
the vendor package grants its internals to.
`NetTiller.Core` grants nothing to these projects: a vendor driver reaches the core only through its public and
`protected` surface, which the tests drive through scripted sessions. Driver tests that need core internals (session
state such as the base prompt or the config-mode check) stay in `NetTiller.Core.Tests` and reach the vendor drivers
through `AllDrivers.Registry`, the registry of the umbrella verbs; the stand-ins there (`LinuxShell`, `VyosShell`,
`ScriptedDeviceFarm`) read the same registry.

`NetTiller.Drivers.Tests` (`test/nettiller/Drivers`) tests the umbrella verbs, detection across the vendor drivers
(`Detection/`: a router fingerprint outranks the shared Linux one whichever subset of vendors a host adds), the
Arista/Cisco drift test and, in `Templates/`, the aggregate checks over the template folders of all vendors. These checks
rely on a layout convention:

- A vendor project is `src/nettiller/Drivers/<Vendor>/NetTiller.Drivers.<Vendor>.csproj`. It is found through the project
  closure of `NetTiller.Drivers.Tests`, so the umbrella project's reference is enough. A vendor project below
  `src/nettiller/Drivers` that the closure does not reach fails a test.
- Its templates are in `<project folder>/templates` with the catalog (`index.textextract-catalog`),
  `NTC_TEMPLATES_VERSION`, `LICENSE` and `bundle-platforms.txt`. The platform file must be inside `templates/` (one beside
  the folder is not read, and a folder without it fails, naming the vendor).
- The drivers of a vendor are the drivers of the default registry that its assembly
  (`GoldBull.NetTiller.Drivers.<Vendor>`) defines.
- The shared platform file, `src/nettiller/Templates/TextExtract/bundle-platforms.txt`, lists the platforms of the default
  registry's drivers whose assembly has no `templates` folder, all marked `no-templates`. The engine assembly embeds no
  template.

The built-in driver harness of `NetTiller.Core.Tests` reads the platforms that have templates from the shared file and
from every vendor's `templates/bundle-platforms.txt`, so a vendor that gains templates needs no list edit there.

### 16.12 Docker tiers and Rancher Desktop

The rules of the Docker-backed tiers are in [the Docker-backed test tiers](../development-process.md#docker-backed-test-tiers)
and [the Rancher Desktop and WSL2 notes](../containerlab/testing.md#15-rancher-desktop-and-wsl2); the rows below repeat only what they state. The
settings of a bring-your-own SSH host and of the image override are described in
[section 13.5](#135-integration-tests-against-a-real-ssh-server).

| Symptom (what the caller sees) | Cause | Fix |
|---|---|---|
| Every `Category=Docker` test is skipped | No Docker engine answers at the resolved endpoint; the skip reason says which. No environment variable switches the tier on | Start the engine, or point `DOCKER_HOST` at it ([Docker-backed test tiers](../development-process.md#docker-backed-test-tiers)) |
| A Docker-tier test fails, and does not skip, although an engine answers | The engine answered, but a container or lab could not be started, or a published port stays unreachable. It fails on purpose, so the tier cannot disappear unnoticed | Read the cause in the message, or leave the tier out with `--filter-not-trait "Category=Docker"` ([Docker-backed test tiers](../development-process.md#docker-backed-test-tiers)) |
| Testcontainers fails at the start of a fixture on Rancher Desktop with WSL2 (`ResourceReaperException: Initialization has been cancelled`) | The resource reaper (Ryuk) is reachable at the wrong host, which counts as a start failure | See [Testcontainers and Docker](../development-process.md#testcontainers-and-docker) and [Rancher Desktop and WSL2](../containerlab/testing.md#15-rancher-desktop-and-wsl2) |
| The VyOS classes of the ContainerLab tier are skipped on a machine with a Docker engine | The image `ghcr.io/gold-bull/vyos-stream:latest` is not present and the registry denies or does not know the pull | Pull the image, or name another one in `NETTILLER_IT_VYOS_IMAGE` ([the CI pipeline](../ci.md#ci-pipeline)) |
| A RouterOS class of the ContainerLab tiers is skipped on a machine with a Docker engine | The image `evilfreelancer/docker-routeros@sha256:f8a8...` is not present and the registry denies or does not know the pull | Pull the image, or name another one in `NETTILLER_IT_MIKROTIK_IMAGE` ([the RouterOS node](../containerlab/labs.md#108-the-routeros-node-of-the-standalone-live-tier)) |
| A RouterOS row fails with `DeviceAuthenticationException` although the password is right | The router refuses most logins after about twenty in a short time and accepts about one in ten seconds ([section 7.1](../../guide/nettiller/07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)); the rows of the live tier retry for 90 seconds, and so do the worker hosts of the workflow and Durable Task lab classes (`NetTillerDomain.RetriesRefusedLogins`); a caller of its own does not | Space the logins, or retry the connection with a pause of several seconds |
