# Development process

> **Scope**: The developer process and recommendations for working with the GoldBull .NET solution.

## Table of Contents
1. [Before Writing Code](#before-writing-code)
2. [While Writing Code](#while-writing-code)
3. [After Writing Code](#after-writing-code)
4. [Build Commands](#build-commands)
5. [Committed-content boundaries](#committed-content-boundaries)
6. [Quick Reference by Task](#quick-reference-by-task)

---

## Before Writing Code

### 1. Read Architectural Context

- Review [Architecture Guidelines](architecture.md) to understand product and tier responsibilities.
- Identify which product (`foundation`, `workflow`, `dtfx`, `opsrotaplus`, `logmgmt`, `servicenow`, `nettiller`, `sap`, or
  `apps`) and tier your code belongs in.

### 2. Identify the Correct Product and Tier

Tier is derived from a project's path and name, never hand-declared per project:

| Tier | Rule | Responsibility |
|------|------|---------------|
| Foundation | Project sits under `src/foundation/` | Cross-cutting utilities with no product knowledge; referenceable from every product |
| Contract | Project name ends `.Abstractions` | Interfaces the product's implementation satisfies |
| Library | Everything else | Concrete implementation within one product, including that product's presentation projects |
| App | Project sits under `src/apps/` | Composition root: DI configuration, infrastructure selection |

### 3. Verify Dependencies

Check the product/tier dependency rules before adding any `using` statements or project references:

```
foundation/     → foundation/ only                    ✅  the dependency sink; never reaches back into a product
any project     → foundation/                         ✅  always allowed, from every product and tier
within product  → any tier ↔ any tier                 ✅  e.g. Workflow → Workflow.Abstractions
across products → ❌ forbidden, except foundation/ and the sanctioned exceptions
Apps.* (App)    → anything                            ✅  exempt — composition roots wire DI across products
```

See [Architecture Guidelines > Dependency Rules](architecture.md#dependency--layering-conventions) and
[the sanctioned cross-product exceptions](architecture.md#the-sanctioned-cross-product-exceptions).

### 4. Find Existing Patterns

Before implementing new functionality, locate similar implementations in the codebase:

- Search the `src/` directory for related class names, patterns, or interfaces.
- Review [Code Standards > Implementation Patterns](code-standards.md#implementation-patterns) for the relevant domain.
- Follow existing patterns exactly; do not introduce new conventions without discussion.

### 5. Review Code Standards

Before writing any code, be familiar with:

- [Naming conventions](code-standards.md#naming-conventions) for your tier and element type.
- [Implementation patterns](code-standards.md#implementation-patterns) specific to your domain (Workflow, HTTP clients, repositories, etc.).
- [Code quality standards](code-standards.md#code-quality-standards).

---

## While Writing Code

General C# conventions (naming, guard clauses, cancellation, visibility) and the XML documentation profile follow the
`dotnet:csharp` skill; what this repository adds is in [Code Standards](code-standards.md).

### 1. Document as You Code

**Do NOT** write code first and add documentation later.

### 2. Use Established Patterns

Follow existing patterns for consistency:

- **Workflows**: Inherit from `WorkflowBase<TInput, TResult>`
- **Steps**: Annotate interface methods with `[Step]` and implement the interface
- **HTTP clients**: Use Refit generated clients
- **Repositories**: Use primary constructors with DI
- **Extension methods**: Use `static partial class` with proper naming

See [Code Standards > Implementation Patterns](code-standards.md#implementation-patterns).

---

## After Writing Code

### 1. Validate Layering Dependencies

Review every added `using` statement and project reference:

- No cross-product reference except to `foundation/` or one of
  [the sanctioned cross-product exceptions](architecture.md#the-sanctioned-cross-product-exceptions).
- `foundation/` projects remain standalone, never reaching back into a product.

### 2. Run `dotnet build` from Solution Root

**ALWAYS** build from the solution root to catch all errors:

```bash
# Run from solution root
dotnet build
```

Address any:
- Compilation errors
- Analyzer warnings
- Nullable reference warnings
- Missing XML documentation warnings

---

## Build Commands

**ALWAYS run from solution root**:

A command without a project builds the whole solution, `Sap.NCo` included, which fails without the SAP NCo binaries
([`build/ref/`](../../build/ref/README.md)). Without them, name the CI solution filter of your platform, `dotnet-projects.linux.slnf` or
`dotnet-projects.windows-ci.slnf`; with them, `dotnet-projects.windows.slnf` builds everything on Windows.

### Skills for these commands

An agent with the `dotnet` plugin runs the commands below under its skills: `dotnet:msbuild` through its build gate
(`dotnet package list` takes `--class build`, see [Other Useful Commands](#other-useful-commands)), `dotnet format`
under `dotnet:csharp`. CI and developers run them directly.

An agent never runs tests through [`Invoke-Tests.ps1`](#running-a-tier-with-invoke-testsps1); it uses
`dotnet test [options] --project <csproj>` (or `--solution <solution>`).

### Standard Commands

```bash
# Build all projects and run analyzers
dotnet build

# Restore NuGet packages
dotnet restore

# Clean build artifacts
dotnet clean

# Local optimized build: Release compile settings, packages not copied, nothing packed
dotnet build -c ReleaseLocal

# Build for release (creates NuGet packages)
dotnet build -c Release
```

### Configurations

Build and test locally in `Debug` or `ReleaseLocal`. `Release` is for publishing, packing and CI.

| Configuration | Compile settings | NuGet package assets | Packs on build |
|---|---|---|---|
| `Debug` | not optimized, `DEBUG` | resolved from the global packages folder | no |
| `ReleaseLocal` | optimized, `RELEASE` | resolved from the global packages folder | no |
| `Release` | optimized, `RELEASE` | copied to the output folder of applications and test projects (SDK default) | packable projects |

- **Package copies.** `Debug` and `ReleaseLocal` set `CopyLocalLockFileAssemblies` to `false` and write
  `<name>.runtimeconfig.dev.json` (`build/AfterMicrosoftNetSdkProps.props`); the `dotnet:msbuild` skill describes the
  mechanism and what the output then depends on.
- **File version.** Only `Release` stamps the build time into `FileVersion`. The other configurations use
  `<major>.<minor>.<patch>.0`, so that an unchanged project is not compiled again.
- **Packing on build** applies to the packable projects of a `Release` build, publish or run. `dotnet pack` keeps its
  usual behaviour (it builds first, unless given `--no-build`): packing on build is off while it runs.

**Packing prerequisite: PowerShell 7 (`pwsh`) on `PATH`.** A package that carries a third-party notice extracts it from
`THIRD-PARTY-NOTICES.md` with `pwsh -File scripts/pwsh/New-PackageThirdPartyNotices.ps1`, run by a target of
`build/PackageThirdPartyNotices.targets`:

| Packages | Section | File in the package |
|---|---|---|
| The nine NetTiller vendor driver packages that embed converted templates (`NetTiller.Drivers.{Arista,Cisco,Fortinet,Huawei,Juniper,Linux,MikroTik,PaloAlto,Vyos}`; a project joins by holding `templates/NTC_TEMPLATES_VERSION`) | `ntc-templates` | `THIRD-PARTY-NOTICES.md` |
| `NetTiller.Drivers.Huawei`, in addition | `Oxidized` | `THIRD-PARTY-NOTICES.Oxidized.md` |
| `Ui.Shell`, for its fonts (Inter and JetBrains Mono) | `Fonts` | `THIRD-PARTY-NOTICES.Fonts.md` |
| The SAP project `Sap.NCo` | SAP NCo | `THIRD-PARTY-NOTICES.md` |

Some vendored templates were changed by hand (`templates/LOCAL_TEMPLATES`): after a template sync run the MikroTik driver
tests, which name the changes to apply again, and the architecture tests
([locally changed templates](nettiller/adding-a-driver.md)).

The targets run when one of those packages is produced: by `dotnet pack` (the CI `build-linux` job) or by any build with
`GeneratePackageOnBuild` turned on, which `Release` sets ([Configurations](#configurations)). A `Release` build, publish
or run that includes one of those projects, directly or through a reference, therefore needs `pwsh`; without it the step
fails with `error MSB3073: The command "pwsh ..."`. The tool is not probed first. `Debug` and `ReleaseLocal` never run
it.

### Testing Commands

```bash
# Run all tests (the Linux and macOS filter; on Windows name dotnet-projects.windows-ci.slnf)
dotnet test --solution dotnet-projects.linux.slnf

# Run with detailed output
dotnet test --solution dotnet-projects.linux.slnf --output Detailed

# Run tests for a specific project
dotnet test --project test/foundation/Utils/Utils.Tests.csproj

# Run only the Docker-backed tests of one project, or everything except them
# (see "Docker-backed test tiers" below; they detect the Docker engine themselves)
dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj --filter-trait "Category=Docker"
dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj --filter-not-trait "Category=Docker"

# Run only the rule that keeps NetTiller.Core vendor- and protocol-neutral, for example after merging changes to Core
dotnet test --project test/architecture/Architecture.Tests.csproj --filter-class "*CorePurity*"

# Report mode of that rule: also write the allow-list entries that the current tree needs to the named file
mkdir -p artifacts
CORE_PURITY_REPORT="$PWD/artifacts/core-purity.txt" \
  dotnet test --project test/architecture/Architecture.Tests.csproj --filter-class "*CorePurity*"
```

`CORE_PURITY_REPORT` takes a file path; the report test writes the entries, the totals and the budgets there and asserts
nothing about them, so the allow-list (`test/architecture/CorePurityAllowList.cs`) can be regenerated while the enforcing
tests are red.

#### Running a tier with `Invoke-Tests.ps1`

For a developer running all the tests by hand. Agents do not run it: they use `dotnet test` as described in
[Skills for these commands](#skills-for-these-commands).

[`Invoke-Tests.ps1`](../../scripts/pwsh/Invoke-Tests.ps1) (PowerShell 7) builds `dotnet-projects.linux.slnf` once, runs the test
projects of a tier with the filters of the CI steps (`dotnet test --project <project> --no-build`) and prints a summary. Exit code: 0 all
runs passed, 1 the build or a run failed, 2 the environment is missing something (no container engine for an Integration run, `dotnet`).

```bash
pwsh scripts/pwsh/Invoke-Tests.ps1                                    # Unit, Debug
pwsh scripts/pwsh/Invoke-Tests.ps1 -Configuration ReleaseLocal        # Unit, optimized local build
pwsh scripts/pwsh/Invoke-Tests.ps1 -Configuration Release             # Unit, Release
pwsh scripts/pwsh/Invoke-Tests.ps1 -Tier Integration                  # Integration, Debug (needs a container engine)
pwsh scripts/pwsh/Invoke-Tests.ps1 -Tier All -Configuration Release   # Unit, then Integration, one build
pwsh scripts/pwsh/Invoke-Tests.ps1 -Tier All -WhatIf                  # print the exact commands, run nothing
```

- **Tiers.** Unit runs every test project except the container-bound and the browser projects, with
  `--filter-not-trait Category=Docker --filter-not-trait Category=ContainerLab`. Integration runs each project that has
  `Category=Docker` tests with `--filter-trait Category=Docker --filter-not-trait Category=ContainerLab` and each container-bound
  project whole with `--filter-not-trait Category=ContainerLab` (repeated `--filter-trait` options are alternatives, each
  `--filter-not-trait` excludes: [CI pipeline](#ci-pipeline)).
- **Container-bound projects** are left out of Unit and run whole in Integration:
  `NetTiller.Integration.Workflow.Tests`, `Workflow.Store.PostgreSQL.Tests`, `Workflow.Store.Http.Tests`, `Workflow.Api.Tests`,
  `OpsRotaPlus.PostgreSQL.Tests` and the three sample agents' integration projects (`Agent.General.Tests`, `Agent.Test.Tests`,
  `Agent.DTFx.Test.Tests`). The script lists them by name at its top.
- **Not run.** The five browser projects (they need Chrome and run `dotnet` themselves; CI runs them in `browser` and
  `browser-wasm`), the
  ContainerLab labs and the Gated tier (run them directly with `dotnet test --project <project> --filter-trait Category=ContainerLab`,
  see [Docker-backed test tiers](#docker-backed-test-tiers)), and the projects outside the Linux solution filter (`Sap.NCo`, the SAP tests,
  `WinNative.Tests`, the native-AOT smoke hosts). The script ends with this list.
- **Container engine.** An Integration run first runs `docker info` and stops with exit code 2, before it builds, when no engine
  answers, because a missing engine would otherwise show as skipped (green) tests. On WSL with `TESTCONTAINERS_HOST_OVERRIDE` unset it
  prints a warning ([Testcontainers and Docker](#testcontainers-and-docker)) and never sets the variable.

### Benchmarks

The projects under `benchmark/` ([layout](architecture.md#project-naming-conventions)) are run by hand, in `Release`,
through the build gate, on an otherwise idle machine. CI compiles them and never runs them.

```bash
# Every benchmark of one project; arguments after -- go to BenchmarkDotNet
dotnet run -c Release --project benchmark/nettiller/Core/NetTiller.Core.Benchmarks.csproj -- --filter "*"

# A short job, to see that a benchmark runs; its numbers are not for comparison
dotnet run -c Release --project benchmark/nettiller/Core/NetTiller.Core.Benchmarks.csproj -- --filter "*" --job short
```

BenchmarkDotNet searches the folders below the solution for the project file, so it needs a checkout that holds no second
copy of the repository inside it.

BenchmarkDotNet writes its reports to `BenchmarkDotNet.Artifacts/`, which git ignores. Inputs are written by the
benchmark; never take a value from a device recording.

### Docker-backed test tiers

Tests that need containers (through [Berth](../guide/berth/index.md): OpenSSH, PostgreSQL, a telnet server; through
`ContainerLab`: containerlab labs) carry
`[Trait("Category", "Docker")]`. The live classes that deploy real labs carry `[Trait("Category", "ContainerLab")]` and
one `[Trait("Lab", ...)]` naming their lab family instead: the `ContainerLab/` folders of
`NetTiller.Integration.Workflow.Tests` and `NetTiller.Integration.DTFx.Tests`, and the router classes of the `Live/`
folder of `NetTiller.Integration.Standalone.Tests` (which carry `Docker` as well). Each fixture asks the Docker engine
itself (`DockerEngineProbe` in the test library `ContainerLab.Testing`, `test/foundation/ContainerLab/Testing/`, which
the Docker-backed test projects reference, directly, through `NetTiller.TestKit` or through the fixture of
`Workflow.Store.PostgreSQL.Tests`) and follows the container skip-or-fail rule of the `dotnet:csharp` testing recipe: no engine answers, the tests skip with a reason; an engine
answers but a container or lab cannot be started, or a published port stays unreachable, they fail. The optional
prerequisites that skip although an engine answers are images that are optional on purpose and unavailable: the VyOS and
RouterOS images that the registry denies or does not know, and the image of a **Gated** class (`Lab=Gated`) that is
absent from the local image store, as are the images of the RESTCONF smoke classes. The skip carries the reason (for a Gated class: the tag, the instructions to import
or build the image, and the variable that names another tag).

| Project | What its Docker-backed tests start |
|---|---|
| `Ssh.Interop.Tests` (`test/ssh/Interop`) | An OpenSSH container as the peer of the interoperability tests (`OpenSshServerFixture`), with keys made for each run |
| `NetTiller.Core.Tests` (`test/nettiller/Core`) | An OpenSSH container for the `Docker` classes of its `Integration/` folder |
| `NetTiller.Protocol.Ssh.Tests` (`test/nettiller/Protocol/Ssh`) | An OpenSSH container for the classes of its `Docker/` folder (authentication, channels, host keys, jump host, probe, server limits, the channel-provider contract) |
| `NetTiller.Integration.Standalone.Tests` (`test/nettiller/Integration/Standalone`) | OpenSSH and telnet containers (`Docker/` folder, the governance rows included: denied commands, the `linux` deny list, the lockout row of the authentication matrix), and in its `Live/` folder a real Linux sshd and, one lab per router class, a real FRRouting, Nokia SR Linux, VyOS or RouterOS node that ContainerLab deploys, and, in the opt-in Gated tier, an Arista cEOS or Cisco IOL node from an image the user supplies |
| `NetTiller.Integration.Workflow.Tests` (`test/nettiller/Integration/Workflow`) | One PostgreSQL container for the whole assembly (`NetTillerPostgreSqlFixture`), OpenSSH containers (the governance denial workflows included), the containerlab lab of the kernel-backed Port/Down tier (with its deny-gate rows), and the labs of the `ContainerLab/` folder (deny-list checks on real routers included) |
| `NetTiller.Integration.DTFx.Tests` (`test/nettiller/Integration/DTFx`) | A PostgreSQL container for `PostgresOrchestrationTests` (`PostgresFixture`, started on first use), OpenSSH containers (the governance denial orchestrations included), the containerlab lab of the kernel-backed Port/Down tier (with its deny-gate rows), and the labs of the `ContainerLab/` folder |
| `NetTiller.Protocol.NetConf.Live.Tests` (`test/nettiller/Protocol/NetConf/Live`) | A Netopeer2 server (`Category=Docker`); the image is not pulled ([NETCONF test tiers](nettiller/integration-tiers.md#the-netconf-test-tiers-testnettillerprotocolnetconf)) |
| `NetTiller.Protocol.RestConf.Live.Tests` (`test/nettiller/Protocol/RestConf/Live`) | A Clixon example server (`Category=Docker`) and, in the opt-in Gated tier, an Arista cEOS node that ContainerLab deploys; neither image is pulled ([RESTCONF test tiers](nettiller/integration-tiers.md#the-restconf-test-tiers-testnettillerprotocolrestconf)) |
| `Apps.Cli.Database.Tests` (`test/apps/Cli/Database`) | A PostgreSQL container for the classes that deploy the scripts (`DatabaseServerFixture`) |
| `ContainerLab.Tests` (`test/foundation/ContainerLab`) | The privileged `clab` helper container and throwaway topologies |
| `PostgreSQL.Tests` (`test/foundation/PostgreSQL`) | A PostgreSQL container without a schema script (`PostgreSqlContainerFixture`) |
| `Ui.DashboardHost.Selenium.Tests` (`test/samples/Ui/DashboardHost`) | A PostgreSQL container for the security journeys (`DashboardSecurityTests`), which also need Chrome; the other classes need no container |
| `Ui.ShellApp.Selenium.Tests` (`test/samples/Ui/ShellApp`) | A PostgreSQL container for the approval demo of the samples (`ShellApprovalTests`), which also needs Chrome; the other classes need no container |
| `Workflow.Store.PostgreSQL.Tests` (`test/workflow/Store/PostgreSQL`) | One PostgreSQL container with the core and workflow schemas (`PostgreSqlContainerFixture`) |
| `Workflow.Steps.Container.Tests` (`test/workflow/Steps/Container`) | Containers of a small Alpine image that the container step runs and removes; a GoldBull.Berth container brings the image to the engine |
| `Workflow.Steps.Data.Tests` (`test/workflow/Steps/Data`) | A PostgreSQL container without a schema script (`PostgreSqlServerFixture`) for the transaction step |
| `Workflow.Steps.Ftp.Tests` (`test/workflow/Steps/Ftp`) | A pure-ftpd container (`PureFtpdFixture`) and a vsftpd container (`VsftpdFixture`), whose image is built on the first run, which needs the network |
| `Workflow.Steps.Kubernetes.Tests` (`test/workflow/Steps/Kubernetes`) | A privileged k3s container (`K3sFixture`); the cluster tests skip with the reason where the host refuses a privileged container, and the job test where it cannot start a pod inside k3s |
| `Workflow.Steps.Ldap.Tests` (`test/workflow/Steps/Ldap`) | An OpenLDAP container (`LdapServerFixture`), whose image is built on the first run, which needs the network |
| `Workflow.Steps.Mail.MailKit.Tests` (`test/workflow/Steps/Mail/MailKit`) | A GreenMail IMAP server container (`GreenMailFixture`) for the mailbox steps |
| `Workflow.Steps.PowerShell.Tests` (`test/workflow/Steps/PowerShell`) | A container with an SSH server that offers the PowerShell subsystem (`PowerShellSshServerFixture`), whose image is built on the first run, which needs the network |
| `Workflow.Steps.RabbitMq.Tests` (`test/workflow/Steps/RabbitMq`) | A RabbitMQ container (`RabbitMqBrokerFixture`) for the publish step and the consumer |
| `Workflow.Steps.ServiceBus.Tests` (`test/workflow/Steps/ServiceBus`) | The Service Bus emulator with its SQL Server container (`ServiceBusEmulatorFixture`, entities in `emulator-config.json`) for the send step and the consumer |
| `Workflow.Steps.Kafka.Tests` (`test/workflow/Steps/Kafka`) | An Apache Kafka container (`KafkaBrokerFixture`) for the produce step and the consumer |
| `Workflow.Steps.Sqs.Tests` (`test/workflow/Steps/Sqs`) | An ElasticMQ container (`ElasticMqFixture`) for the send step and the consumer |
| `Workflow.Steps.S3.Tests` (`test/workflow/Steps/S3`) | A SeaweedFS container with its S3 gateway (`SeaweedFsEmulator`, in the library `Workflow.Steps.Emulators`) |
| `Workflow.Steps.AzureBlob.Tests` (`test/workflow/Steps/AzureBlob`) | An Azurite container (`AzuriteEmulator`, in the same library) |
| `Workflow.Steps.Ssh.Tests` (`test/workflow/Steps/Ssh`) | An OpenSSH container (`SftpServerFixture`) for the SFTP file steps |
| `Workflow.Store.Http.Tests` (`test/workflow/Store/Http`) | A PostgreSQL container (`PostgreSqlContainerFixture`) behind an in-process workflow API |
| `Workflow.Api.Tests` (`test/workflow/Api`) | A PostgreSQL container (`PostgreSqlContainerFixture`) for the round-trip classes of its `Integration/` folder |
| `OpsRotaPlus.PostgreSQL.Tests` (`test/opsrotaplus/PostgreSQL`) | A PostgreSQL container with the OpsRotaPlus schema (`OpsRotaPlusPostgreSqlContainerFixture`) |
| `LogMgmt.PostgreSQL.Tests` (`test/logmgmt/PostgreSQL`) | A PostgreSQL container with the logging schema (`LogMgmtPostgreSqlContainerFixture`) |
| `Agent.General.Tests` (`test/samples/Agents/General`) | A PostgreSQL container (`PostgreSqlContainerFixture`) for the sample agent's integration tests |
| `Agent.Test.Tests` (`test/samples/Agents/Test`) | A PostgreSQL container (`PostgreSqlContainerFixture`) for the sample agent's integration tests |
| `Agent.DTFx.Test.Tests` (`test/samples/DTFx/Agents/Test`) | A PostgreSQL container for the sample agent's database tests (`PostgreSqlFixture`) |
| `Web.WorkflowDemo.Tests` (`test/samples/Web/WorkflowDemo`) | The PostgreSQL container the workflow demo starts for itself, with the demo's two web apps run in the test process (`DemoFixture`) |

**Recording the session fixtures.** The live classes of the standalone project for Linux, FRRouting, Nokia SR Linux, VyOS
and MikroTik RouterOS also record the committed session fixtures, only when `NETTILLER_IT_RECORD` names a folder
([`nettiller/integration-tiers.md` section 13.6](nettiller/integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone)).
Record one live class per `dotnet test` call, then commit the two files of the platform (`<platform>.session.ndjson` and
`<platform>.results.ndjson`) and mark the platform committed in `RecordedPlatforms`:

```bash
NETTILLER_IT_RECORD="$PWD/test/nettiller/Integration/Standalone/Fixtures/Transcripts" \
  dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj \
  --filter-class "*LinuxLiveTests"
```

`NetTiller.Integration.Workflow.Tests` has no in-memory workflow store, so every test of it that runs a workflow needs the
PostgreSQL container and follows the same rule, trait or not: `--filter-not-trait "Category=Docker"` does not make that
project Docker-free. A bring-your-own SSH host (`NETTILLER_IT_HOST` and its siblings, see
[`nettiller/testing.md` section 13.5](nettiller/testing.md#135-integration-tests-against-a-real-ssh-server)) replaces the OpenSSH
container where a fixture supports it; it is a target, not a switch.

**The Gated tier** (`Lab=Gated`: `AristaEosLiveTests` on cEOS and `CiscoIosLiveTests` on IOL) is the one tier that CI never
runs: its images come from a vendor account and are imported or built by the user into the local image store under a tag of this
repository's naming (`NETTILLER_IT_CEOS_IMAGE`, default `nt-it-ceos:local`; `NETTILLER_IT_IOL_IMAGE`, default `nt-it-iol:local`),
and are never pulled. An absent tag skips the class with the instructions; a present image whose lab fails fails it. The RESTCONF
smoke class `CeosRestConfLiveTests` of `NetTiller.Protocol.RestConf.Live.Tests` belongs to the tier too. Run the router classes by hand
with `dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-trait "Lab=Gated"`.
The classes were written from the drivers and the vendor documentation and have not been run against a real image; how to
prepare the images and what is unverified: [`containerlab/labs.md` section 10.10](containerlab/labs.md#1010-the-gated-tier-ceos-and-cisco-iol).

On a WSL kernel the router classes of the `Live/` folder **fail** at once unless `TESTCONTAINERS_HOST_OVERRIDE` is set
([Testcontainers and Docker](#testcontainers-and-docker)); it is never a skip.
`dotnet test --filter-trait "Category=Docker"` from the repository root matches every Docker-tier class of the solution at once; scope it with `--project` to run one project's
tier, as in the commands above.

### Testcontainers and Docker

The tests no longer use Testcontainers. Two libraries start their containers, and each has settings of its own:

| Containers | Started by | Host of a published port |
|---|---|---|
| Test fixtures (PostgreSQL, OpenSSH, telnet and other servers), the workflow demo and the store benchmark | [Berth](../guide/berth/index.md) (`src/berth`) | `GB_BERTH_HOST_OVERRIDE`; else the host of an engine reached over the network; else what the runtime reports (for Docker on a local socket outside a container, `127.0.0.1`) |
| The containerlab helper, and so every lab | `ContainerLab`, through `ContainerRuntimes` | `TESTCONTAINERS_HOST_OVERRIDE`; else the host of a `DOCKER_HOST` over the network (with the `docker` command); else `127.0.0.1` |

The PostgreSQL test projects (the foundation `PostgreSQL`, workflow store, workflow API, database steps, OpsRotaPlus,
LogMgmt and sample agent projects) start a real `postgres:16-alpine` container through Berth's PostgreSql module, and
need a working Docker daemon to do it. They follow the [Docker-backed test tiers](#docker-backed-test-tiers) rule: their
container classes carry `Category=Docker` and their fixtures ask the engine first, so without a Docker engine those
tests **skip** with the reason, and with an engine that cannot start the container they **fail**.
(`NetTiller.Integration.Workflow.Tests` starts its own PostgreSQL container in `NetTillerPostgreSqlFixture`, which
follows the same rule.) See [CI pipeline](#ci-pipeline) for how CI runs them.

The Service Bus emulator is licensed for development and test use only
([licence](https://github.com/Azure/azure-service-bus-emulator-installer/blob/main/EMULATOR_EULA.txt)). Its fixture
accepts that licence, and Berth accepts the SQL Server licence for the database container beside it, so running these
tests accepts both.

Berth runs no Ryuk container: [a watchdog process](../guide/berth/runtimes.md#cleanup) removes what a test run leaves,
and `GB_BERTH_CLEANUP_DISABLED` turns that off. `ContainerLab` has no automatic cleanup after a killed process
([crash-safe cleanup](../guide/containerlab/crash-safe-cleanup-bridge-and-integration-tier.md#8-crash-safe-cleanup)).

**On Rancher Desktop on WSL2** neither library picks the Docker bridge gateway outside a container, so a local socket
needs no override for a published port to resolve; this has not been re-measured there. Two things still ask for one:

- The router classes of the `Live/` folder fail at once on a WSL kernel without `TESTCONTAINERS_HOST_OVERRIDE`, and the
  failure and skip reasons of the NetTiller and `ContainerLab` fixtures name that variable, also where the container is
  Berth's, which does not read it.
- If a published port is not reachable, set the variable of the library that started the container:

```bash
export GB_BERTH_HOST_OVERRIDE=127.0.0.1        # Berth containers
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1  # containerlab labs
```

**Suites that start many in-process hosts** (for example `NetTiller.Integration.Workflow.Tests` and `Workflow.Api.Tests`) also
start many file watchers. On a Linux host where `fs.inotify.max_user_instances` is at its default of 128, hosts then fail
to start with "The configured user limit (128) on the number of inotify instances has been reached". Set
`DOTNET_USE_POLLING_FILE_WATCHER=1` in the environment for those runs, or raise the limit of the host; the tests set neither.

### Tests that need root

SSH tests that change accounts or read other processes carry `[Trait("Category", "Root")]`. Without root they skip, so an
ordinary `dotnet test` does not run them. Run them with the script, which needs a Docker engine and network access:

```bash
./scripts/pwsh/Invoke-SshRootTests.ps1                              # every SSH test project that has such a test
./scripts/pwsh/Invoke-SshRootTests.ps1 -Filter "*IdentityDrop*"     # one test class
```

It copies the repository into a `mcr.microsoft.com/dotnet/sdk` container, publishes the test projects there and runs them
as root with `--fail-skips on`, so a skip is a failure. A `container-setup.sh` beside a test project prepares accounts and
files in the container. Nothing changes on the host. `DOCKER` names the docker command when it is not on the path. CI runs
the script in the `ssh-root` test group ([test groups](ci.md#test-groups)).

### ContainerLab tiers

`test/foundation/ContainerLab` (`ContainerLab.Tests`) has its own Docker-backed tier (`[Trait("Category", "Docker")]`,
the same trait name NetTiller's own Docker tests use). It starts a privileged `ghcr.io/srl-labs/clab` helper container
and deploys throwaway topologies. The `ContainerLab/` folder of `test/nettiller/Integration/Workflow`
(`NetTiller.Integration.Workflow.Tests`, `[Trait("Category", "ContainerLab")]`) runs real NetTiller workflows against real
containerlab-deployed nodes (Linux hosts and real FRRouting, Nokia SR Linux, VyOS and MikroTik RouterOS routers) in labs shared per test
class, with deploys across test processes serialized by a machine-wide lock (`ContainerLabDeployLock`, in the test
library `ContainerLab.Testing` next to `DockerEngineProbe`); the router images dominate its run time. The same lab
families exist as Durable Task orchestrations in the `ContainerLab/` folder of `NetTiller.Integration.DTFx.Tests`, and the
router classes of the `Live/` folder of `NetTiller.Integration.Standalone.Tests` deploy one router per class through the
public API alone. Its Gated classes (cEOS, IOL) deploy only when the user has put the image in the local image store, and CI never selects them. All follow the [Docker-backed test tiers](#docker-backed-test-tiers) rule: no environment variable
gates any of them, so an unfiltered `dotnet test` runs them whenever a Docker engine answers. CI runs the
`ContainerLab` tier of the workflow project as parallel `clab-*` legs, one lab family per runner (`clab-dtfx-*` for
the DTFx project, `live-*` for the standalone router classes; [CI pipeline](#ci-pipeline)). See
[`containerlab/testing.md` section 11](containerlab/testing.md#11-testing) for the skip-vs-fail discipline and how to run each tier,
and [`containerlab/integration-tier.md` section 10](containerlab/integration-tier.md#10-the-nettiller-integration-tier) for the lab classes.

### Other Useful Commands

```bash
# Format code per .editorconfig
dotnet format

# List outdated packages (an agent runs it through the gate with `--class build`: the .NET 10 SDK restores first)
dotnet package list --outdated

# Add package to a project
dotnet package add <package-name> --project <project>
```

### CI Build Scope

Moved to [the CI build scope](ci.md#ci-build-scope).

### CI pipeline

Moved to [the CI pipeline](ci.md#ci-pipeline).

### Native-AOT smoke host

Moved to [the native-AOT smoke host](ci.md#native-aot-smoke-host).

### Coverage gate

Moved to [the coverage gate](ci.md#coverage-gate).

## Committed-content boundaries

Everything that is committed (source, tests, docs, scripts, build files, commit messages) follows the committed-content
rule of the `workflow` skills: it stands alone. This section lists what this repository's scan treats as out of bounds,
its exemptions and how it is enforced.

### What is out of bounds

| Kind | Examples |
|------|----------|
| Git-ignored or local paths | a `plans/`, `memory/` or `worktrees/` folder inside a hidden tool folder, `TestResults/`, local notes and scratch files |
| Paths outside the repository | absolute paths and home directories (`/home/<user>/...`, `C:\Users\<user>\...`), sibling clones (for example an older clone of this repository) |
| Paths that no longer exist | the pre-product-first layout (`src/core/...`, `src/dom/...`, `src/ifx/...`, `test/integration/...`) |
| Identifiers from local plans | decision, ledger, mandate, milestone, work-package, phase and task identifiers of a plan that is not committed, and the forms that name its folders and groups: plan-folder paths, dotted group keys and group-folder names |
| Documentation pages that are not there | a path under `docs/` ending in `.md` that names no tracked file, for example the old path of a page that moved, or a published-site address of a guide page that is not tracked |

Plan identifiers are never cited as identifiers: restate the idea they named ("the state/transport split", "the standalone
guarantee: NetTiller never needs the workflow engine"), or drop the clause if it only pointed at history.

### Exemptions

These are allowed because they are not a dependency on local content:

1. `.gitignore` itself (it names the ignored paths).
2. Tool configuration that points at local tooling, such as `.claude/settings.json`.
3. Documented local-install directories, for example `build/ref/` for the proprietary SAP binaries.
4. CI and user cache paths, for example `~/.nuget/packages`.
5. Example command-line arguments that show how to call a tool (`~/src/ntc-templates` as a placeholder).
6. Opt-in environment variables that point at an external checkout (for example `NTC_TEMPLATES_TESTS_DIR`): the
   variable is named, the path is never baked in, and the test skips when it is unset.
7. Device output captured in test fixtures (the `*Captures.cs` files under `test/nettiller` and
   `test/nettiller/Templates/TextExtract/Fixtures/`) and vendored third-party data (the `templates` folders of the NetTiller
   vendor driver packages, listed in `ThirdPartyNoticeRules.VendoredTemplateFolders`), which are verbatim by design and may
   contain paths from the device they were captured on.

The files that document this rule (`CLAUDE.md`, this document) and the scan's own sources name the forbidden paths in
order to forbid them.

### Commit messages

A commit message follows the same boundary, as the commit rules of `workflow:plan-execute` state: it describes the
change itself and never names an uncommitted plan, its path or its identifiers.

### Enforcement

`CommittedReferenceRuleTests` (in `test/architecture`) scans the files that git tracks. The file list comes from
`git ls-files`, never from a disk walk, so local ignored files and nested worktrees neither trigger nor mask a violation.
It reports a citation of an ignored local path, an absolute or sibling-clone path, a path of the pre-product-first layout,
an identifier of a local plan, a relative Markdown link whose target is not a tracked file or folder or whose `#anchor` names no
heading of the target page, and a documentation page path that names no tracked file. The exemptions
above are an explicit table in the scan's source, each with a reason, and an exemption that matches no tracked file is
itself reported. Commit messages cannot be scanned from the tree; they are checked by review and by whatever local commit
hook a contributor has installed.

---

## Quick Reference by Task

### Creating New Code

1. Check the product & tier → [Architecture > Tiers](architecture.md#tiers)
2. Verify dependencies → [Architecture > Dependency Rules](architecture.md#dependency--layering-conventions)
3. Follow naming → [Code Standards > Naming Conventions](code-standards.md#naming-conventions)
4. Implement pattern → [Code Standards > Implementation Patterns](code-standards.md#implementation-patterns)
5. Document code → the XML documentation profile of the `dotnet:csharp` skill
6. Run `dotnet build`

### Reviewing Code

1. Validate architecture → [Architecture > Dependency Rules](architecture.md#dependency--layering-conventions)
2. Check quality → [Code Standards > Code Quality Standards](code-standards.md#code-quality-standards)
3. Verify documentation → the XML documentation profile of the `dotnet:csharp` skill

### Implementing Workflow Steps

1. Declare the operations on an interface, each annotated `[Step(Name, Version)]`
2. Implement the interface in an `internal` class
3. Register using extension method pattern (`AddAnnotatedStepsFromInterface<T>`)
4. Guard any non-idempotent effect: steps run at least once

See [Code Standards > Workflow Patterns](code-standards.md#workflow-patterns).

### Implementing HTTP Clients

1. Use a Refit generated client; support both strongly-typed and `JsonNode` overloads
2. Register using the keyed services extension method

See [Code Standards > HTTP Client Patterns](code-standards.md#http-client-patterns-refit).

### Implementing Repositories

1. Define the interface in the product's Contract (`.Abstractions`) project
2. Implement in the product's Library project, as an `internal` class

See [Code Standards > Infrastructure Patterns](code-standards.md#infrastructure-implementation-patterns).

### Adding a New Project

1. Choose the correct product folder under `src/<product>/`. There is no prefix to pick; tier
   (Foundation/Contract/Library/App) is derived from the project's path and name, not declared
2. Follow `dotnet:msbuild` for package versions, `build/Project.props` and namespace overrides. This repository makes a
   `<Using>` per public folder mandatory (`NamespaceExportRuleTests`; [Architecture > Rule
   3](architecture.md#rule-3-global-usings-for-public-folders))
3. Add the project to `dotnet-projects.slnx` and the `linux`, `windows` and `windows-ci` solution filters
   (`BuildSystemInvariantTests`; [CI Build Scope](#ci-build-scope))
4. A Durable Task project (`DTFx.*`, or a `*.DTFx*` project of another product) needs no `IsAotCompatible` setting:
   `Directory.Build.props` forces it to `false` by name segment (see
   [the DTFx known constraints](../guide/dtfx/index.md#known-constraints))
5. A new NetTiller vendor driver project (`NetTiller.Drivers.<Vendor>`) follows
   [`nettiller/adding-a-driver.md` section 14.2](nettiller/adding-a-driver.md#142-steps-in-the-library) and also updates the pins that count the vendors: the
   vendor count in `NetTillerAotSmokeRuleTests`, `BannedApiScanTests` and `ReflectionScanTests`, the project list of
   `NetTillerStandaloneRuleTests.NetTillerProjects_ShouldHoldTheUmbrellaAndEveryVendorDriverProject`, and the vendor names
   in `VendorFolderExcludesTests` (`NetTiller.Drivers.Tests`). In CI
   ([CI Build Scope](#ci-build-scope)) its test project gets a run with `coverage` in the `nettiller-drivers` group of
   `.github/ci/test-groups.json` and a `coverage-thresholds.json` entry. A package with templates also adds its `templates` folder to the lint list, to
   `ThirdPartyNoticeRules.VendoredTemplateFolders` and to the folder items of `TextExtract.Tests` and
   `Apps.Cli.TextExtract.Tests` (`ThirdPartyNoticeRules.ConformanceProjects`)
6. A new package of a product that the coverage gate measures needs an entry in `coverage-thresholds.json`, and the CI
   run of its test project sets `coverage` ([Coverage gate](ci.md#coverage-gate))

See [Code Standards > Namespace Configuration Rules](code-standards.md#namespace-configuration-rules) and [Architecture
> Namespace Conventions](architecture.md#namespace-conventions).

---

*For architecture details, see [the architecture page](architecture.md)*  
*For code patterns, see [the code standards](code-standards.md)*
