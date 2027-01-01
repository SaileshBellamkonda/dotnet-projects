# Solution Architecture and Layering Guidelines

> **Scope**: These architectural guidelines apply to ALL code generation, modification, and documentation tasks in this repository.

## Table of Contents
1. [Product-First Architecture & Solution Structure](#product-first-architecture--solution-structure)
2. [Tiers](#tiers)
3. [Project Naming Conventions](#project-naming-conventions)
4. [Namespace Conventions](#namespace-conventions)
5. [Dependency & Layering Conventions](#dependency--layering-conventions)
6. [Plug-in Pattern](#plug-in-pattern)
7. [Build & Package Management](#build--package-management)
8. [Berth and Its Upstream](#berth-and-its-upstream)

---

## Product-First Architecture & Solution Structure

**Architecture Style**: Multi-project .NET 10 solution, organized **product-first**: one folder per product,
not per architectural layer. Each product owns its own contracts, implementations, and (where it has one)
presentation code; a small set of dependency rules, not a layer stack, keeps products from leaking into each
other.

### Solution Layout

```
src/
├── foundation/    # Dependency-sink, feature-agnostic utilities — the one thing every product may reach
├── workflow/      # The workflow product: engine, REST API/client, step libraries, storage, frontends
├── dtfx/          # The DTFx product: the Durable Task Framework stack (core library, generic activities)
├── opsrotaplus/   # The OpsRotaPlus product: on-call rota domain, PostgreSQL store, notification adapters
├── logmgmt/       # The LogMgmt product: gRPC hosting, PostgreSQL store, Serilog sink
├── servicenow/    # The ServiceNow product: standalone REST client + workflow-step and Durable Task contracts/implementation
├── nettiller/      # The NetTiller product: network-device automation (engine core, vendor driver, transport and extension packages), workflow steps/workflows, Durable Task orchestrations
├── sap/           # The SAP product: SAP GUI scripting and SAP .NET Connector helpers
├── ssh/           # The SSH product: SSH-2 client and server libraries written from specifications (under development)
├── berth/         # The Berth product: throwaway test containers driven through an engine's command line
├── agentdotnet/   # The AgentDotNet product: build and test feedback on C# solutions (under development)
└── apps/          # Composition roots only — every project here is runnable (a hosted browser client counts)

samples/           # Demo hosts (Web, Ui: an application on the UI shell), NetTiller and SSH samples (console programs and libraries of verbs)
                   # NetTiller.Sample.Workflow and NetTiller.Sample.DTFx (Abstractions plus Steps or Activities) — not packaged, not part of src/ layering
test/              # Mirrors src/ 1:1, plus test/architecture — the suite that enforces every rule in this document
benchmark/         # Mirrors test/: benchmarks of the libraries, run by hand
```

`src/foundation/` holds every project with no product knowledge: `Cli`, `CodeTools`, `Compliance.Abstractions`,
`Connections` (with `Connections.Abstractions` and `Connections.PostgreSQL`), `ContainerLab`, `ContainerRuntimes`, `Http`, `Json`, `Logging.Abstractions`, `Lode`, `Lode.Generators`, `Lode.Expressions`, `Lode.Schema`, `Lode.AspNetCore`, `Lode.Http`, `PostgreSQL`,
`TextExtract`, `Ui`, `Ui.Abstractions`, `Ui.Shell`, `Ui.Shell.Server`, `Utils`, `WinNative`. Each of the ten
product folders holds that product's own contracts, implementations, and (where applicable) presentation
projects. For example, `src/workflow/` alone contains the engine (`Workflow`, `Workflow.Abstractions`), its REST
API and client (`Workflow.Api`, `Workflow.Api.Client`), the step libraries
(`Workflow.Steps.{AzureDevOps,Connections,Crypto,Data,Files,Ftp,GitHub,GitLab,Http,Jira,Mail,Script,Slack,Ssh,Teams,Transform,Webhook}`), three storage providers (`Workflow.Store.{PostgreSQL,Http,InMemory}`, plus the
test-only `Workflow.Store.ConformanceKit`, a shared behavioural-contract suite run against each, not a provider
itself), and two presentation projects (`Workflow.Ui`, the Blazor screens as a UI module for any shell, and
`Workflow.Ui.Approvals`, the approval inbox that a host adds explicitly).

`src/sap/` holds `Sap.GuiScripting`, which automates SAP GUI for Windows, and `Sap.NCo`, helpers over SAP's .NET Connector.

`src/ssh/` holds the SSH-2 libraries: the core (`Abstractions`, `Protocol`, and `Client` and `Server`, each of the last
two with a nested `Abstractions` project) and the packages around it for SFTP, tunnels, carriers, authentication,
signers, audit and server operations. Each project and what it references is listed in [the SSH libraries](ssh/README.md).

`src/berth/` holds the core `Berth` (in `Core/`), one `Berth.Modules.<Name>` project per module under `Modules/`, and
the xunit helpers `Berth.Xunit` and `Berth.XunitV3`. It is a modified copy of Testcontainers for .NET
([Berth and its upstream](#berth-and-its-upstream)); how to use it is in [the Berth guide](../guide/berth/index.md).

`src/foundation/AnalyzerSources/` is not a project: it holds the source files with which Roslyn analyzers recognise what
code uses (the clock, random values, files, the network, databases, processes, the console and environment, static
state). An analyzer package declares no dependency, so each analyzer compiles the files in with a linked `Compile` item;
their types are internal, in the namespace `GoldBull.AnalyzerSources`.

`src/agentdotnet/` holds the AgentDotNet libraries: `Abstractions`, `Annotations`, `Analyzers`, `Concurrency`,
`Execution`, `Mcp`, `Verification` and `Workspace`. Its command line tool is `src/apps/Cli/AgentDotNet`. The projects are
still skeletons; [the AgentDotNet design](agentdotnet/README.md) says what each one is to hold.

The engines are driven by the foundation library `ContainerRuntimes` (`src/foundation/ContainerRuntimes`), which other
foundation projects and products can use without Berth: `IContainerRuntime` and its operations, one class per runtime, the
models, and `ContainerRuntime`, which chooses a runtime by name or required capabilities. Berth keeps what its containers
need on top: builders, wait strategies, cleanup, compose, port forwarding, its settings and the move from `wslc` to
`wsl` (`Runtimes/Selection` in the core). The library grants Berth access to its internals. `ContainerLab` drives its helper container through it too.

`src/nettiller/` holds a core and the packages around it: `Core` (the engine), `Profiles`, `Protocol/{NetConf,RestConf,Ssh,Telnet}`,
`Templates/TextExtract`, `Drivers` (the umbrella `NetTiller.Drivers`, with one `Drivers/<Vendor>` project for each of the
eleven vendors), `Inventory` (with `Inventory/{NetBox,Nautobot}`), `Management/{Archive,Compliance}`, `Health`, `Resilience`, `Leasing/{InMemory,PostgreSQL}`, `Governance/{Approval,AuditChain,DenyLists,PolicyEngine}`,
`Testing`, `ContainerLab`, and the engine-facing layers under `Workflow/` and `DTFx/`. The RESTCONF package also keeps its
own pair of layers, in `Protocol/RestConf/Workflow/` and `Protocol/RestConf/DTFx/`, and so does the NETCONF package, in
`Protocol/NetConf/`. What each package does is in
[the NetTiller guide](../guide/nettiller/index.md). The tests of the samples are in `test/nettiller/Samples`.

---

## Tiers

Every project resolves to one of four tiers, **derived from its path and name**, never hand-declared per
project. This is enforced in code by `test/architecture/ProjectReferenceGraph.cs`'s `ClassifyTier`:

| Tier | Rule | Purpose |
|------|------|---------|
| **Foundation** | Project sits under `src/foundation/` | A dependency-sink utility with no product knowledge. Referenceable from every product, and itself referencing only other Foundation projects. |
| **Contract** | Project name ends `.Abstractions` | Holds the interfaces its product's implementation satisfies, e.g. `Workflow.Abstractions` (the workflow product's storage SPI, and the shared infrastructure meter the storage providers and step libraries report on). |
| **App** | Project sits under `src/apps/` | A runnable composition root. Not published, with three exceptions: the converter application `Apps.Cli.TextExtract` ships as the .NET tool `textextract`, the database deployment application `Apps.Cli.Database` as the .NET tool `goldbull-db` and the AgentDotNet application `Apps.Cli.AgentDotNet` as the .NET tool `agentdotnet` ([Package Management Rules](#package-management-rules)). Exempt from the cross-product rule every other tier enforces, since wiring DI across products is exactly what a composition root is for. A hosted browser client (the Blazor WebAssembly half that its server host serves, such as `Apps.Workflow.Wasm`) counts as runnable: it is the composition root of what runs in the browser, although it is not started on its own. |
| **Library** | Everything else | A concrete implementation within one product, including that product's presentation projects. |

Deriving the tier this way, rather than declaring `<ProjectTier>` per project, means an unclassified project is
structurally impossible: every `.csproj` lives somewhere under `src/<product>/`, and the classifier only needs
that path plus the `.Abstractions` name suffix, which is already load-bearing elsewhere (it drives `RootNamespace`
trimming; see [Rule 1](#rule-1-abstractions-project-namespace-trimming) below).

---

## Project Naming Conventions

**Package ID = assembly name = root namespace = `GoldBull.<Product>[.<Component>]`.** There is no per-layer
prefix. **`Apps.*` is the one prefix-like name**, and it is a shipping claim, not a layer claim: a class library is never named `Apps.*`, even
one only an `Apps.*` host consumes.

| Product | Example projects |
|---------|-------------------|
| `foundation` | `Http`, `Json`, `PostgreSQL`, `Utils`, `WinNative`: bare names, no product segment |
| `workflow` | `Workflow`, `Workflow.Abstractions`, `Workflow.Api`, `Workflow.Api.Client`, `Workflow.Steps.Http`, `Workflow.Store.PostgreSQL`, `Workflow.Ui`, `Workflow.Ui.Approvals` |
| `dtfx` | `DTFx.Core`, `DTFx.Activities.Data`, `DTFx.Activities.Http`, `DTFx.Activities.Mail`, `DTFx.Activities.Ssh` |
| `opsrotaplus` | `OpsRotaPlus.Abstractions`, `OpsRotaPlus.PostgreSQL`, `OpsRotaPlus.Notifications.Twilio` |
| `logmgmt` | `LogMgmt.Abstractions`, `LogMgmt.Grpc`, `LogMgmt.PostgreSQL`, `LogMgmt.Serilog` |
| `servicenow` | `ServiceNow.Api.Client`, `ServiceNow.Workflow`, `ServiceNow.Workflow.Abstractions`, `ServiceNow.DTFx`, `ServiceNow.DTFx.Abstractions` |
| `nettiller` | `NetTiller.Core`, `NetTiller.Profiles`, `NetTiller.Protocol.{NetConf,RestConf,Ssh,Telnet}`, `NetTiller.Templates.TextExtract`, `NetTiller.Drivers`, `NetTiller.Drivers.{Arista,Cisco,Fortinet,Frr,Huawei,Juniper,Linux,MikroTik,Nokia,PaloAlto,Vyos}`, `NetTiller.Health`, `NetTiller.Inventory`, `NetTiller.Inventory.Nautobot`, `NetTiller.Inventory.NetBox`, `NetTiller.Resilience`, `NetTiller.Leasing.InMemory`, `NetTiller.Leasing.PostgreSQL`, `NetTiller.Management.Archive`, `NetTiller.Management.Archive.PostgreSQL`, `NetTiller.Management.Compliance`, `NetTiller.Management.Compliance.Baselines`, `NetTiller.Management.Compliance.Workflow`, `NetTiller.Management.Compliance.Workflow.{Abstractions,Steps}`, `NetTiller.Management.Compliance.DTFx`, `NetTiller.Management.Compliance.DTFx.{Abstractions,Activities}`, `NetTiller.Governance.{Approval,AuditChain,DenyLists,PolicyEngine}`, `NetTiller.Testing`, `NetTiller.ContainerLab`, `NetTiller.Workflow`, `NetTiller.Workflow.Abstractions`, `NetTiller.Workflow.Steps`, `NetTiller.DTFx`, `NetTiller.DTFx.Abstractions`, `NetTiller.DTFx.Activities`, `NetTiller.Protocol.RestConf.Workflow.{Abstractions,Steps}`, `NetTiller.Protocol.RestConf.DTFx.{Abstractions,Activities}` |
| `berth` | `Berth`, `Berth.Modules.<Name>`, `Berth.Xunit`, `Berth.XunitV3` |
| `ssh` | `Ssh.Abstractions`, `Ssh.Protocol`, `Ssh.Client`, `Ssh.Server`, `Ssh.Sftp.Client`, `Ssh.Tunnels.Tcp`, `Ssh.Carriers.Tls`, `Ssh.Server.Policy` ([all of them](ssh/README.md)) |
| `agentdotnet` | `AgentDotNet.Abstractions`, `AgentDotNet.Annotations`, `AgentDotNet.Analyzers`, `AgentDotNet.Concurrency`, `AgentDotNet.Execution`, `AgentDotNet.Mcp`, `AgentDotNet.Verification`, `AgentDotNet.Workspace` |
| `apps` | `Apps.Cli.MemoryCleaner`, `Apps.Cli.TextExtract`, `Apps.OpsRotaPlus.Server`, `Apps.Workflow.Server`, `Apps.Workflow.Wasm` |

Inside `nettiller`, a project that belongs to a family is named `NetTiller.<Area>.<Name>`: `NetTiller.Protocol.<Name>`,
`NetTiller.Drivers.<Vendor>`, `NetTiller.Governance.<Feature>`, `NetTiller.Leasing.<Store>`,
`NetTiller.Management.<Feature>`, `NetTiller.Templates.<Format>`. The layout of the vendor driver projects is pinned by a test (`VendorDriverRuleTests`).
A pack outside the core names its engine layers `NetTiller.<Pack>.Workflow.Abstractions`,
`NetTiller.<Pack>.Workflow.Steps`, `NetTiller.<Pack>.DTFx.Abstractions` and `NetTiller.<Pack>.DTFx.Activities`; the
satellite authoring guide is section 18 of [the NetTiller guide](../guide/nettiller/index.md).

**Test Projects**: Mirror the source project name with a `.Tests` suffix.
- Example: `Utils` → `Utils.Tests`
- A shared test library is a plain library, not a test project: its name has no `.Tests` suffix, so the shared build
  files give it neither a test host nor an xunit runner, and test projects share code through it by project reference
  (a project file under `test/` never compiles a source file by link; `BuildSystemInvariantTests` enforces it). The
  NetTiller product uses `NetTiller.TestKit` (`test/nettiller/TestKit`, namespace `GoldBull.NetTiller.TestKit`) and
  `ContainerLab.Testing` (`test/foundation/ContainerLab/Testing`, namespace `GoldBull.ContainerLab.Testing`); the DTFx
  product has `DTFx.Testing` (`test/dtfx/Testing`), the ServiceNow product has `ServiceNow.Testing`
  (`test/servicenow/Testing`) and Berth has `Berth.Testing` (`test/berth/Testing`). What they hold and who uses them:
  [the NetTiller test doubles](nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles) and
  [the ContainerLab projects and layering](../guide/containerlab/index.md#2-projects-packages-and-layering). In the foundation,
  `Logging.Testing` (`test/foundation/Logging/Testing`) holds the logging test doubles that `CodeTools.Tests` and
  `Logging.Abstractions.Tests` share.
- `NetTiller.Testing` (`src/nettiller/Testing`) is a shipped `src/` package, not a test library: test support for hosts
  and third-party packages, with a manual clock, a fake and an in-memory device, recording and replay transports
  (`RecordingTransport`, `ReplayTransport`, `ReplayMode`, `ReplayRecordings`, `ReplayMismatchException`), fault
  injection and framework-neutral contract scenario sets (`GoldBull.NetTiller.Testing.Contracts`). `NetTiller.TestKit`
  builds on it; the scripted and replay SSH servers are fixtures of `NetTiller.TestKit`.
- Under `test/nettiller`, each vendor's tests are in `Drivers/<Vendor>`, next to the aggregate `NetTiller.Drivers.Tests`;
  `NetTiller.Acme.Tests` has no source counterpart and stands in for an external package; `Samples/` holds the tests of
  the samples; `Integration/` holds the standalone, workflow and DTFx integration test projects and the smoke host.
- `NetTiller.Integration.AotSmoke` (`test/nettiller/Integration/AotSmoke`) is an executable, not a test project: the
  native-AOT smoke host that the CI native-AOT jobs publish and run
  ([the native-AOT smoke host in CI](ci.md#native-aot-smoke-host)).
- `Ssh.AotSmoke` (`test/ssh/AotSmoke`) is the same kind of program for the SSH libraries; CI publishes and runs it on
  Linux and Windows (the native-AOT jobs).
- `Lode.AspNetCore.AotSmoke` (`test/foundation/LodeAspNetCoreAotSmoke`) does the same for `Lode.AspNetCore`: it listens
  on a loopback port and calls its own endpoints.
- `Lode.AotSmoke` (`test/foundation/LodeAotSmoke`) is the same kind of program for `Lode`. The native-AOT jobs publish and
  run both on Linux and Windows.

**Benchmark Projects**: `benchmark/` mirrors `test/`. The benchmarks of the library that
`test/<folder>/<Project>.Tests.csproj` tests are in `benchmark/<folder>/<Project>.Benchmarks.csproj`, and the
`.Benchmarks` suffix is trimmed from the root namespace as `.Tests` is. `benchmark/Directory.Build.props` and
`Directory.Build.targets` make each project an executable that is not packed and give it BenchmarkDotNet. Every project is
in the solution and in the solution filters, so CI compiles it; CI never runs one. Its assembly name is the project name,
without the `GoldBull.` prefix, because BenchmarkDotNet looks for a project file named after the assembly. `BenchmarkLayoutRuleTests` enforces the
layout. How to run them: [the benchmarks section](development-process.md#benchmarks).

---

## Namespace Conventions

**Pattern**: `GoldBull.<Product>[.<Component>]`, with two structural exceptions handled automatically by
`build/AfterMicrosoftCommonProps.props` (Rules 1–2 below).

**Examples**:
- `GoldBull.Http`: a foundation project; bare, no product segment
- `GoldBull.OpsRotaPlus`: the OpsRotaPlus product's own root namespace (its `Abstractions` and plain-product projects)
- `GoldBull.OpsRotaPlus.Notifications`: every `OpsRotaPlus.Notifications.<Vendor>` adapter shares this one namespace
- `GoldBull.Workflow.Ui`: the workflow product's Razor class library of Blazor screens
- `GoldBull.Berth`, `GoldBull.Berth.Modules.<Name>`: the core, whose sub-folders add a segment
  (`GoldBull.Berth.Builders`), and each module
- `GoldBull.NetTiller.Core`: the NetTiller engine; its sub-namespaces follow its top-level folders
  (`GoldBull.NetTiller.Core.Sessions`, `GoldBull.NetTiller.Core.Transport`, ...)
- `GoldBull.NetTiller.Protocol.Ssh`, `GoldBull.NetTiller.Protocol.Telnet`, `GoldBull.NetTiller.Protocol.RestConf`,
  `GoldBull.NetTiller.Protocol.NetConf`: each
  protocol package has a namespace of its own, equal to its project name (no override)
- `GoldBull.NetTiller.Protocol.RestConf.Workflow` (shared by `...Workflow.Abstractions` through Rule 1),
  `GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps`, `GoldBull.NetTiller.Protocol.RestConf.DTFx` (shared by
  `...DTFx.Abstractions`) and `GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities`: the layers of the RESTCONF pack, equal
  to their project names with `.Abstractions` dropped (no override)
- the layers of the NETCONF pack are named the same way below `GoldBull.NetTiller.Protocol.NetConf`; its orchestration
  project shares `...NetConf.DTFx` with `...DTFx.Abstractions` (no override)
- `GoldBull.NetTiller.Management.Compliance.Workflow` (shared by `...Workflow.Abstractions` through Rule 1) and
  `GoldBull.NetTiller.Management.Compliance.Workflow.Steps`: the workflow layers of the compliance pack (no override)
- `GoldBull.NetTiller.Management.Compliance.DTFx` (shared by `...DTFx.Abstractions` through Rule 1) and
  `GoldBull.NetTiller.Management.Compliance.DTFx.Activities`: the Durable Task layers of the compliance pack (no override)
- `GoldBull.NetTiller.Drivers`, `GoldBull.NetTiller.Drivers.<Vendor>`: the umbrella and each vendor driver project; the
  namespace is derived from the project name (no override)
- `GoldBull.NetTiller.Testing.Contracts`, `GoldBull.NetTiller.Profiles.Port`: a sub-folder of a package adds a segment,
  as in the engine
- `GoldBull.NetTiller.Workflow`: shared by `NetTiller.Workflow` and `NetTiller.Workflow.Abstractions`
  ([Rule 1](#rule-1-abstractions-project-namespace-trimming) and
  [Rule 2](#rule-2-msbuildprojectnamefornamespace-overrides)); `NetTiller.Workflow.Steps` keeps `GoldBull.NetTiller.Workflow.Steps`

### Rule 1: Abstractions Project Namespace Trimming

A project ending in `.Abstractions` has "Abstractions" trimmed from its root namespace: `Workflow.Abstractions` has the
root namespace `GoldBull.Workflow`, *not* `GoldBull.Workflow.Abstractions`.
[`AfterMicrosoftCommonProps.props`](../../build/AfterMicrosoftCommonProps.props) does this, and strips `.Tests` and
`.Benchmarks` the same way.

### Rule 2: `MSBuildProjectNameForNamespace` Overrides

A project that needs a namespace which is not just a `.Tests`/`.Abstractions` suffix away from its project name
overrides `MSBuildProjectNameForNamespace`, **never** `RootNamespace` directly, and **only in a `Directory.Build.props`,
never in a `.csproj` body**: `RootNamespace` is already computed (`build/AfterMicrosoftCommonProps.props`) by the time
the project body evaluates, so the value there silently does nothing (the derivation is described in the
`dotnet:msbuild` naming reference). This is not hypothetical: it shipped `OpsRotaPlus.PostgreSQL` with the wrong
`RootNamespace` once in this repo's own history, until caught and fixed.

- **Family default**: `OpsRotaPlus.Notifications.Twilio` → all twelve vendor adapters share
  `GoldBull.OpsRotaPlus.Notifications`, set once in `src/opsrotaplus/Notifications/Directory.Build.props`.
- **Single-project override**: `OpsRotaPlus.PostgreSQL` → `GoldBull.OpsRotaPlus.Store`, set in its own
  `src/opsrotaplus/PostgreSQL/Directory.Build.props`.
- **Sub-product default**: `NetTiller.Workflow` and `NetTiller.Workflow.Abstractions` → `GoldBull.NetTiller.Workflow`, set in
  `src/nettiller/Workflow/Directory.Build.props`, which leaves `NetTiller.Workflow.Steps` out so that it keeps its own
  `.Steps` segment.
- **Test projects**: the three NetTiller integration test projects put `Integration` first:
  `NetTiller.Integration.Standalone.Tests` → `GoldBull.Integration.NetTiller.Standalone`, and likewise `...Workflow.Tests` and
  `...DTFx.Tests`. Each is set in the `Directory.Build.props` of its own folder under `test/nettiller/Integration/`.

### Rule 3: Global Usings for Public Folders

For every folder that contains public types, add a `<Using>` for its namespace to the project's `build/Project.props`.
This is machine-enforced by `test/architecture`'s `NamespaceExportRuleTests` for every non-`Apps.*` project; the file
layout follows the `dotnet:msbuild` usings reference.

A Razor class library's `build/Project.props` also imports `Microsoft.AspNetCore.StaticWebAssets.props` and
`Microsoft.AspNetCore.StaticWebAssetEndpoints.props` from the package's `build/` folder, as the existing ones do;
`build/BeforeMicrosoftNETSdkTargets.props` switches the SDK's own copies of those two files off
(`BuildSystemInvariantTests`).

---

## Dependency & Layering Conventions

These rules are strictly enforced; no code may violate them. They are also **machine-checked**,
not just documented; see [Enforcement](#enforcement) below.

### Allowed Dependencies

```
Graph acyclic                                              unchanged by product/tier — no cycle, anywhere, ever

foundation/
 └─> foundation/ only                                       the dependency sink; never reaches back into a product

any project
 └─> foundation/                                             always allowed, from every product and every tier

within one product
 any tier ─> any tier                                        Contract ↔ Library inside one product is ordinary —
                                                               e.g. Workflow referencing Workflow.Abstractions

across products
 ❌ forbidden, except:
   -> foundation/                                             always allowed (see above)
   -> the sanctioned exceptions below

Apps.* (App tier)
 └─> anything                                                exempt from the cross-product rule — a composition
                                                               root wires DI across products by design
```

### The Sanctioned Cross-Product Exceptions

No list of edges is kept. Besides `foundation/` (and the exempt `Apps.*` composition roots), the only cross-product
edges allowed are those of `berth` into [`ssh`](#the-ssh-product), of `NetTiller.Protocol.Ssh` to `Ssh.Client`, and the edges of an **engine layer** into its engine, decided by the name and the folder of the referring
project (`ProductArchitectureRuleTests.SanctionedEngineTarget`, consulted by both the direct-edge rule and the transitive
rule):

- A project of the `nettiller`, `servicenow` or `opsrotaplus` product whose name has a `Workflow` segment and which sits
  below a `Workflow` folder may reference `Workflow`.
- A project of the `nettiller` or `servicenow` product whose name has a `DTFx` segment and which sits below a `DTFx`
  folder may reference `DTFx.Core`. `opsrotaplus` has no edge to the Durable Task engine.
- Both the name segment and the folder are needed. A project that qualifies for both engines reaches neither.
- The sanction covers that engine project and what the engine itself reaches. A direct edge to another project of an
  engine, such as `Workflow.Abstractions`, is still refused.
- A project of any other product with such a name is judged like any other project.
- A project that may reference `Workflow` by the first rule may also run `Workflow.Analyzers`, and only as an analyzer:
  `OutputItemType="Analyzer"`, `ReferenceOutputAssembly="false"` and `PrivateAssets="all"`
  (`ProductArchitectureRuleTests.IsSanctionedAnalyzer`). Such a reference is no dependency: the package budgets do not count
  it and the published package does not name it. The same reference without that form is refused, and so is the analyzer in
  a Durable Task layer. Every project under `src/` with workflow code takes it, the testing package excepted
  (`WorkflowAnalyzerReferenceRuleTests`).

The layers of a new pack (`NetTiller.<Pack>.Workflow.*`, `NetTiller.<Pack>.DTFx.*`) are therefore covered without editing
the rule. The edges exist because each product's workflow-step contracts and implementations need the workflow engine's
`[Step]`/`[Workflow]` attributes, `StepResponse<T>` and worker-builder types, and its Durable Task contracts and
orchestrations need the activity and orchestration base classes of `DTFx.Core`. Every edge points the same way, from
the product into an engine: the product-specific knowledge belongs to that product, the step, workflow and activity
machinery to the engine.

Inside the `nettiller` product a related rule governs protocol packages: `NetTiller.Protocol.<X>.Workflow.Steps` and
`NetTiller.Protocol.<X>.DTFx.Activities` may reference `NetTiller.Protocol.<X>`, and no other protocol package
(`NetTillerStandaloneRuleTests`). Today `NetTiller.Protocol.RestConf` and `NetTiller.Protocol.NetConf` are the protocol
packages with such layers.

### The Two Engines Stay Apart

The workflow engine and the Durable Task Framework stack are alternatives, so a product that offers both
(`NetTiller.Workflow` next to `NetTiller.DTFx`, `ServiceNow.Workflow` next to `ServiceNow.DTFx`) keeps each layer on its
own engine: no project whose name has a `DTFx` segment reaches a project whose name has a `Workflow` segment, and the
other way round, directly or through any chain of projects (composition roots excepted). The two families therefore
carry parallel copies of the contracts they share conceptually; see [the DTFx guide](../guide/dtfx/index.md) for how to
choose between the engines.

`ProductArchitectureRuleTests` in `test/architecture` holds the rules:

- `DTFxAndWorkflow_ShouldNeverReferenceEachOther`: no project whose name has a `DTFx` segment reaches a project whose
  name has a `Workflow` segment, or the other way round, directly or through any chain. Composition roots (the App tier)
  are exempt, and both families must exist so the rule cannot pass on an empty set.
- `NonAppProjects_ShouldNotDeclareAnUnsanctionedCrossProductReference` and its transitive twin: the only cross-product
  edge a Durable Task project may have besides `foundation/` is the engine edge: a `nettiller` or `servicenow` project
  with a `DTFx` name segment below a `DTFx` folder into `DTFx.Core`. The rule decides it by name and folder
  (`SanctionedEngineTarget`) and keeps no list ([the exceptions](#the-sanctioned-cross-product-exceptions)).
- `ServiceNow_ShouldNeverReferenceAnEngineProduct`: `ServiceNow.Api.Client` reaches neither engine.
- `SrcProjects_ShouldNotDependOnSamples`: nothing under `src/` references `samples/`.

The standalone NetTiller rules keep the stack out of the library: in `NetTillerStandaloneRuleTests`, the closure of
`NetTiller.Core`, the profiles package `NetTiller.Profiles`, the template package (with the foundation `TextExtract` engine behind it) and the three protocol packages
holds no DTFx project and declares no package whose id names `DurableTask`, `LLL.` or `GoldBull.DTFx`, and under `src/`
a protocol package `NetTiller.Protocol.<X>` may be referenced only by the `Apps.*` roots and by its own
`NetTiller.Protocol.<X>.Workflow.Steps` and `NetTiller.Protocol.<X>.DTFx.Activities`.
`NetTillerAotSmokeRuleTests` keeps the native-AOT smoke host from reaching any workflow or Durable Task project.

### The ssh product

The `ssh` product has stricter rules than the others (`SshProductRuleTests`):

- An `ssh` project references only `ssh` and `foundation` projects, and no other product references `ssh`. Apps are
  exempt, as everywhere, and so is `berth`, which forwards host ports to its containers with `Ssh.Client` and
  `Ssh.Tunnels.Tcp`.
- Under `src/nettiller`, only `NetTiller.Protocol.Ssh` may declare a reference to an `ssh` project, and only to
  `Ssh.Client`. The package and every project that references it may reach `Ssh.Client` and what `Ssh.Client` reaches,
  and nothing more. A project under `test/nettiller` may reference any `ssh` project.
- A `.Abstractions` project under `src/ssh/` references no `ssh` code project, only other contracts and `foundation`, and
  declares no `PackageReference` of its own, in its project file, its `build/` folder or a `Directory.Build` file below
  `src/ssh/`.
- No project under `src/ssh/` or `test/ssh/` takes an SSH library package, and no source there uses the namespace of one.
- No project under `src/ssh/` takes a third-party cryptography package, `BouncyCastle.Cryptography` included, and no
  source there uses its namespace. The algorithms come from .NET; samples and tests may use one.
- The one exception is `src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj`
  (`GoldBull.Ssh.Algorithms.BouncyCastle`), which plugs BouncyCastle in: it may take `BouncyCastle.Cryptography` and its
  sources may use the namespace. Another `ssh` project that references it takes the package too, which is refused.

Inside `Ssh.Server` a connection is split into a protocol side and an authority (`Authority/`, internal types). The
protocol side reads the network bytes. The authority holds the host keys, the session identifier, the login record and
the running programs and forwarding sockets, names them by identifiers it issues, and applies the policies. It is written
to take nothing on trust from the protocol side, so that the protocol side can run as an unprivileged process. A server
without separation runs both in one process.

Operating system calls for accounts (PAM, the account database, key files) are in `Ssh.Server.Accounts`, behind public
contracts of `Ssh.Server.Abstractions`; the monitor, the remote authority and the process modes stay in `Ssh.Server`,
whose authority interface is internal. A server with accounts is always separated ([network process](ssh/separation.md)).

Why, and what else is checked for this product: [the SSH libraries](ssh/README.md).

### The agentdotnet product

The `agentdotnet` product follows the general rules, with no sanctioned exception:

- An `agentdotnet` project references only `agentdotnet` and `foundation` projects.
- No project of another product references an `agentdotnet` project, not even as an analyzer. Apps are exempt, as
  everywhere.
- `AgentDotNet.Annotations` and `AgentDotNet.Analyzers` are meant for the product's own projects and samples only.

`ProductArchitectureRuleTests` refuses the cross-product references. It does not judge apps or samples.

### Blazor UI Layering

`src/foundation/Ui` holds the component kit (`Ui`), the contracts that UI modules and shells share
(`Ui.Abstractions`), the default shell (`Ui.Shell`) and the server half of that shell (`Ui.Shell.Server`). These
rules apply to them, to `Workflow.Ui` and to `Workflow.Ui.Approvals` (`UiLayeringRuleTests`); the workflow API
projects are not judged. How to build on them is in [the UI shell guide](../guide/ui/shell.md).

- `Ui`, `Ui.Abstractions`, `Workflow.Ui` and `Workflow.Ui.Approvals` never reach `Ui.Shell` or a project below it, so
  any shell can host a UI module.
- `Ui.Shell.Server` references `Ui.Abstractions` and nothing else, so another shell can reuse it.
- Of these projects only `Ui.Shell.Server` takes the ASP.NET Core shared framework, which a browser build cannot take:
  no other one gets it from a `FrameworkReference`, the web SDK, a package that brings it or a referenced project.
- `Workflow.Ui` references exactly `Ui`, `Ui.Abstractions` and `Workflow.Api.Client`.
- `Workflow.Ui.Approvals` references no project besides those three and `Workflow.Ui`. Nothing among `Ui`,
  `Ui.Abstractions` and `Workflow.Ui` reaches it: a host routes every page of an assembly it loads, so only a separate
  project leaves the [approval inbox](../guide/ui/workflow-screens.md#approval-inbox-opt-in) out of a host that did not add it.
- The server and browser halves of a host agree through `Ui.Abstractions` only (`UiHostEndpoints`,
  `UiRenderModeSetting`): the browser half lives in `Ui`, the server half in `Ui.Shell.Server`, and neither references
  the other. The browser never holds a token, and calls the APIs through the host's forwarder
  ([sign-in and API calls](../guide/ui/shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls)).
- What the forwarder passes on, what several APIs behind one sign-in need and when a sign-in ends are behaviour of the
  shell, described in [sign-in and API calls](../guide/ui/shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls).
- `Ui`, `Workflow.Ui` and `Workflow.Ui.Approvals` name no colour or font and build no theme, so any shell can style
  them; see the [theming contract](../guide/ui/design-tokens.md#6-theming-contract-of-the-component-kit) (`UiThemingRuleTests`).

A project folder nested in another project's folder (`Ui/Shell` inside `Ui`) is removed from every default item glob of
the outer project, in `src/` and in `test/`.

### Package-Weight Budget

- `Workflow.Abstractions`, `TextExtract`, `Lode`, `Lode.Expressions`, `Lode.Schema`, `NetTiller.Protocol.Telnet`,
  `NetTiller.Protocol.RestConf` and `NetTiller.Protocol.NetConf` declare **zero** `PackageReference`: all seven must stay trivially embeddable regardless of a consumer's own package graph.
- `Connections.Abstractions` declares **no** `PackageReference` and no `ProjectReference`, so that a step library takes
  the contracts alone (no test checks this).
- `AgentDotNet.Abstractions` and `AgentDotNet.Annotations` declare **no** `PackageReference`, so that the contracts and
  the attributes bring no package with them (`ProductArchitectureRuleTests`).
- `Ui.Abstractions` declares **no** `PackageReference`, `ProjectReference` or `FrameworkReference` of its own: UI modules
  and shells share it, on the server and in the browser (`UiLayeringRuleTests`).
- Each `OpsRotaPlus.Notifications.<Vendor>` reaches **at most one** distinguishing vendor SDK package (a vendor
  integrated over generic HTTP/SMTP legitimately reaches zero). The count is of the `PackageReference` items of the
  project file; `Microsoft.Extensions.*`, `Refit*`, `System.*` and `Azure.Identity` (a credential helper that the Azure
  SDKs share) are shared plumbing and are not counted.
- `ServiceNow.Api.Client` never references the workflow or the DTFx product, keeping it usable without pulling in either
  engine.
- `Workflow.Api.Client` and `OpsRotaPlus.Api.Client` declare **no** `ProjectReference` at all: thin, independently
  publishable Refit clients.
- No project under `src/berth` or `test/berth` reaches a `Docker.DotNet` or `Testcontainers` package
  (`BerthClientRuleTests`).
- A database client whose licence is not permissive is reached by test projects only (`RestrictedClientRuleTests`).
- `Logging.Abstractions` and `Compliance.Abstractions` each declare **exactly one** `PackageReference`
  (`Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.Compliance.Abstractions`) and **no**
  `ProjectReference` of their own, so the log-message generator's runtime support and the redaction taxonomy stay cheap to
  take. They are read from the project file alone: `CodeTools` is injected into every project, so the
  resolved graph is no basis for this rule (`ProductArchitectureRuleTests`).
- The `nettiller` packages have the budgets below, checked by `NetTillerStandaloneRuleTests`, `VendorDriverRuleTests`
  and `CorePurityRuleTests`:

| Project | May reference | Declared packages |
|---|---|---|
| `NetTiller.Core` | no NetTiller project | exactly four: `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Options.ConfigurationExtensions`; no SSH library |
| `NetTiller.Protocol.Ssh` | `NetTiller.Core`, and `Ssh.Client` of [`ssh`](#the-ssh-product) | none |
| `NetTiller.Protocol.Telnet` | `NetTiller.Core` | none |
| `NetTiller.Protocol.RestConf` | `NetTiller.Core` only, so no other protocol package | none; the project file never sets `IsAotCompatible` to anything but `true`, so the trim and AOT analyzers run over it |
| `NetTiller.Protocol.NetConf` | `NetTiller.Core` only, so no other protocol package | none; the project file never sets `IsAotCompatible` to anything but `true` |
| `NetTiller.Profiles`, `NetTiller.Resilience`, `NetTiller.Inventory`, `NetTiller.Leasing.InMemory`, `NetTiller.Management.Archive` | `NetTiller.Core` only | none |
| `NetTiller.Inventory.Nautobot`, `NetTiller.Inventory.NetBox` | `NetTiller.Core` and `NetTiller.Inventory` only | none |
| `NetTiller.Leasing.PostgreSQL` | `NetTiller.Core` and the foundation `PostgreSQL` project | none |
| `NetTiller.Management.Archive.PostgreSQL` | `NetTiller.Core`, `NetTiller.Management.Archive` and the foundation `PostgreSQL` project | none |
| `NetTiller.Management.Compliance` | `NetTiller.Core` and `NetTiller.Management.Archive` | none |
| `NetTiller.Management.Compliance.Baselines` | `NetTiller.Management.Compliance` only | none |
| `NetTiller.Management.Compliance.Workflow.Abstractions` | `NetTiller.Workflow.Abstractions` | none |
| `NetTiller.Management.Compliance.Workflow` | its own Abstractions and `Workflow`; the analyzer-only reference to `Workflow.Analyzers` is not counted | none |
| `NetTiller.Management.Compliance.Workflow.Steps` | the two projects above, `NetTiller.Management.Compliance`, `NetTiller.Core`, `NetTiller.Workflow.Steps`, `NetTiller.Workflow.Abstractions` and `Workflow` | none |
| `NetTiller.Management.Compliance.DTFx.Abstractions` | `DTFx.Core` and `NetTiller.DTFx.Abstractions` | none |
| `NetTiller.Management.Compliance.DTFx` | its own Abstractions and `DTFx.Core` | none |
| `NetTiller.Management.Compliance.DTFx.Activities` | the two projects above, `NetTiller.Management.Compliance`, `NetTiller.Core`, `NetTiller.DTFx.Activities`, `NetTiller.DTFx.Abstractions` and `DTFx.Core` | none |
| `NetTiller.Governance.{Approval,AuditChain,DenyLists,PolicyEngine}` | `NetTiller.Core` only, so no other governance project | none |
| `NetTiller.Health` | `NetTiller.Core` only | exactly `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions` |
| `NetTiller.Testing` | `NetTiller.Core` only | exactly `Microsoft.Extensions.DependencyInjection.Abstractions`; no framework reference, so no test framework |
| `NetTiller.Drivers.<Vendor>` | `NetTiller.Core` (required) and `NetTiller.Profiles` | none |
| `NetTiller.Drivers` (umbrella) | `NetTiller.Core` (required) and vendor projects | none |
| `samples/NetTiller/ThirdPartyExtension` | exactly `NetTiller.Core`, `NetTiller.Profiles`, `NetTiller.Templates.TextExtract` | none |

- `NetTiller.Templates.TextExtract` references `NetTiller.Core` and the foundation `TextExtract` engine, declares one
  package (`Microsoft.Extensions.DependencyInjection.Abstractions`) and embeds no template: the templates are in the
  vendor driver packages.
- A vendor driver project references no `TextExtract` project, protocol package, other vendor or engine-facing project,
  uses no web SDK or ASP.NET Core framework reference, and grants `InternalsVisibleTo` exactly once, to
  `NetTiller.Drivers.<Vendor>.Tests`. It may embed a `templates` folder (logical names `templates/...`); the format id
  `textextract` is a literal in its code. Below `src/nettiller/Drivers` only the umbrella and
  `<Vendor>/NetTiller.Drivers.<Vendor>.csproj` projects are allowed, so a vendor has no helper project of its own.
  References that build files add are judged too, and under `src/` only `Apps.*` composition roots may reference the
  umbrella (`VendorDriverRuleTests`).
- The bodies of the workflow and Durable Task layers, built in or of a pack (`NetTiller` projects with a `Workflow` or
  `DTFx` name segment that are not a `.Steps` or `.Activities` layer; in a protocol pack, every such project but its
  `.Workflow.Steps` and `.DTFx.Activities`), reach no `NetTiller` project without such a segment (`NetTiller.Core`,
  `NetTiller.Profiles`, the driver, protocol, template and other packages, the core of a pack) and no step or activity
  layer: the step and activity layers read the profiles and hand the body plain data (`NetTillerStandaloneRuleTests`).
- A step or activity layer of a pack (`NetTiller.<Pack>.Workflow.Steps`, `NetTiller.<Pack>.DTFx.Activities`) references only
  the pack core, the pack's abstractions and workflow or orchestration project for that engine, the built-in step or
  activity layer, the NetTiller abstractions of the engine, the engine itself, `NetTiller.Core` and foundation projects
  (`EngineSeamRuleTests`).
- The sample third-party package (`samples/NetTiller/ThirdPartyExtension`) stands on the public surface of the product alone, the
  surface a package outside this repository has: no other NetTiller project is in its closure, and its test project
  references only the sample and `NetTiller.TestKit` (`NetTillerStandaloneRuleTests`).
- Under `src/`, a protocol package `NetTiller.Protocol.<X>` is referenced only by `Apps.*` composition roots and by the
  step and activity layers of its own pack. `NetTiller.Workflow.Steps` and `NetTiller.DTFx.Activities` reference no
  protocol package, and no step or activity layer reaches one other than its own pack's, because the host selects the
  session protocol (`NetTillerStandaloneRuleTests`, `EngineSeamRuleTests`).
- The layers of the RESTCONF pack keep to a seam that `NetTillerStandaloneRuleTests` pins project by project:
  `NetTiller.Protocol.RestConf.Workflow.Abstractions` references `NetTiller.Workflow.Abstractions` and may reference
  `Workflow`, nothing else; `NetTiller.Protocol.RestConf.Workflow.Steps` references exactly its own Abstractions,
  `NetTiller.Protocol.RestConf`, `NetTiller.Workflow.Steps`, `NetTiller.Workflow.Abstractions`, `NetTiller.Core` and
  `Workflow`. On the Durable Task side `NetTiller.Protocol.RestConf.DTFx.Abstractions` references `DTFx.Core` and may
  reference `NetTiller.DTFx.Abstractions`, nothing else; `NetTiller.Protocol.RestConf.DTFx.Activities` references exactly
  its own Abstractions, `NetTiller.Protocol.RestConf`, `NetTiller.DTFx.Activities`, `NetTiller.DTFx.Abstractions`,
  `NetTiller.Core` and `DTFx.Core`. No layer of the pack reaches a project of the other engine (a `DTFx` segment for the
  workflow layers, a `Workflow` segment for the Durable Task layers) or another protocol package, and the two Abstractions
  projects reach neither `NetTiller.Core` nor `NetTiller.Protocol.RestConf`. The step and activity layers of a pack record
  their features under the owner of the pack core, which is `NetTiller.Protocol.RestConf` here (`FeatureOwnerRuleTests`).
- The layers of the NETCONF pack keep to the same seam, with `NetTiller.Protocol.NetConf` in place of the RESTCONF
  package. Its fifth project, the orchestrations in `NetTiller.Protocol.NetConf.DTFx`, references exactly
  `NetTiller.Protocol.NetConf.DTFx.Abstractions` and `DTFx.Core`, and reaches neither `NetTiller.Core` nor the package.
- A protocol package that is not a session transport (SSH and Telnet are the session transports; RESTCONF and NETCONF are
  endpoint protocols) obeys three more rules. It exposes a public `Use...Protocol` verb that reaches
  `AddEndpointProtocol` with the owner constant of the package (`EndpointRegistrationRuleTests`). Its log event ids lie in
  one block of its own inside 7000 to 7399, with no id shared between two blocks; NETCONF holds 7100 to 7199 and RESTCONF
  7200 to 7299 (`ProtocolLogRangeRuleTests`). It names a type that can put bytes on the wire (`HttpClient`, `HttpClientHandler`,
  `HttpMessageInvoker`, `HttpWebRequest`, `WebRequest`, `IHttpClientFactory`, `Socket`, `TcpClient`, `UdpClient`,
  `NetworkStream`, `SslStream`, `QuicConnection`, `QuicStream`, `ClientWebSocket`) only inside a class whose name ends in
  `Exchange`, `Connection` or `Connector`, and it names `IDeviceOperationRunner` and calls `RunAsync`, so a typed operation
  passes the governance of the runner (`GovernedOperationRuleTests`).
- No NetTiller project declares SSH.NET: `NetTiller.Protocol.Ssh` alone references `Ssh.Client`, and `NetTiller.Core`
  reaches no SSH library. `NetTiller.Protocol.Telnet` declares **no** `PackageReference` and does not reach the SSH
  package, so a Telnet-only deployment carries no SSH code (`NetTillerStandaloneRuleTests`).
- A protocol package (`NetTiller.Protocol.*`) references only `NetTiller.Core`, and no standalone NetTiller project reaches a
  protocol package other than itself: the dependency between a protocol package and the core points one way, and the protocol packages do not
  depend on one another (`NetTillerStandaloneRuleTests`).
- The shared test library `NetTiller.TestKit` references only `NetTiller.Core`, `NetTiller.Drivers`, `NetTiller.Testing`, the
  SSH and Telnet packages (not the RESTCONF or NETCONF package), `ContainerLab.Testing` and the SSH server of
  [`ssh`](#the-ssh-product), from which its in-process servers are built, and declares no test-host package (`xunit.v3.mtp-v2`,
  `Microsoft.Testing.*`), so a test project that uses it, the standalone integration project included, cannot reach the
  workflow engine, the DTFx product or ASP.NET Core through it (`NetTillerStandaloneRuleTests`).
- The in-process SSH servers of the tests are built on `Ssh.Server`. No project declares the third-party server package
  `FxSsh`, and `Directory.Packages.props` does not pin it (`NetTillerStandaloneRuleTests`).
- Every project whose name has a `DTFx` segment (`DTFx.*` and the `*.DTFx*` projects of other products) is not
  AOT-compatible, because the Durable Task stack rides on Castle proxies and the Newtonsoft wire format. The root
  `Directory.Build.props` forces `IsAotCompatible=false` for them, so a per-project setting is redundant, and none may
  set it back to `true` (`ProductArchitectureRuleTests`).

### Enforcement

These rules are machine-enforced by `test/architecture/Architecture.Tests.csproj`, which parses the
`ProjectReference` graph under `src/` directly from the `.csproj` files on disk. Many rows below also read the C#
sources, build files, test and sample projects or the CI workflow:

| Test class | Guards |
|------------|--------|
| `ProductArchitectureRuleTests` | The product/tier rules above: acyclic graph, foundation-as-sink, no unsanctioned cross-product edge (direct or transitive), the repository-wide package-weight budget, the isolation of the Durable Task and workflow families (`DTFxAndWorkflow_ShouldNeverReferenceEachOther`), that no Durable Task project is AOT-compatible, that an AOT-compatible library references only AOT-compatible projects, that no `src/` project depends on a sample, and that every `GBLOG` diagnostic is described in [the logging guide](../guide/logging.md). |
| `DTFxTracingScanTests` | No code of the DTFx projects, of the Durable Task layers of the products (`src/*/DTFx`) or of the samples names the engine's distributed-tracing correlation setting (`CorrelationSettings`, `EnableDistributedTracing`), so the setting stays off: the scan fails on any mention in code, ignores comments and strings, and checks that the scanned folders hold Durable Task sources. |
| `BuildSystemInvariantTests` | Every centrally-injected `ProjectReference` (from `build/BeforeMicrosoftNETSdkTargets.props`) targets only `foundation/`; every declared reference resolves to a real file; `src/` on disk exactly matches the `.slnx` registration; each of the three solution filters equals the solution minus its declared exclusion set and references nothing in it; no project file under `test/` compiles a source file by link (shared test code goes through a test library, see [Project Naming Conventions](#project-naming-conventions)); `CodeTools` packs as an analyzer package with no dependency and ships its `.resx` target; every Razor class library with a `build/Project.props` imports its static web asset lists there. |
| `NamespaceExportRuleTests` | Rule 3 above: every namespace containing a public type is exported via `build/Project.props`. |
| `CommittedReferenceRuleTests` | The committed-content boundary: tracked files (listed by `git ls-files`, never a disk walk) do not cite git-ignored or out-of-repo paths, paths of the pre-product-first layout or identifiers of local plans, and their relative Markdown links resolve. |
| `PackageDescriptionRuleTests` | Every packable project overrides the generic solution-wide `Description` fallback with text specific to that project, and has a `README.md`. |
| `PackageMetadataRuleTests` | Package metadata comes from the shared build files ([Package Management Rules](#package-management-rules)). The license expression matches the title of `LICENSE`. No packable project outside `src/apps` sets the license, tag or project address. `PackageProjectUrl` is only the fallback to the repository address. |
| `PackageContentRuleTests` | `package-content.json` names every static file and read-me of the UI libraries as their projects hold them, and the CI workflow checks the packages before it uploads them. |
| `CredentialLoggingRuleTests` | A named HTTP client that a library registers makes an explicit logging choice, so none keeps the factory's default loggers by accident ([HTTP client logging](../guide/logging.md#18-http-client-logging)). |
| `CiJobTests` | Every test run of `.github/ci/test-groups.json` sits in a group of its product; every test project of the Linux solution filter has a run on Linux; the SSH, `NetTiller.Core`, RestConf and NetConf tests also run on Windows; a project that only the Windows CI filter holds runs from the Windows build unless declared otherwise; the job matrices are wired and `publish` waits for every job ([test groups](ci.md#test-groups)). |
| `WorkflowActionPinRuleTests` | Every action in `.github/workflows` and `.github/actions` is pinned by its full commit, followed by a version comment. Local actions are exempt ([Releases and publishing](ci.md#releases-and-publishing)). |
| `UiLibraryRuleTests` | No package pin, project, source, style or script file names the UI component library that was removed. |
| `UiLayeringRuleTests` | The [Blazor UI layering](#blazor-ui-layering) rules and the dependency-free `Ui.Abstractions`. |
| `UiThemingRuleTests` | The [theming contract](../guide/ui/design-tokens.md#6-theming-contract-of-the-component-kit): `Ui`, `Workflow.Ui` and `Workflow.Ui.Approvals` take every colour and font from the theme. No file is exempt; one exempted by name must exist and need it. |
| `NetTillerStandaloneRuleTests` | The standalone NetTiller projects, derived from the project files (every project under `src/nettiller` outside the `Workflow` and `DTFx` layers, 36 today), never reach the workflow engine, a Durable Task project or package, ASP.NET Core or a concrete host, and the foundation engine `TextExtract` declares no package. A project's folder and name agree on its engine layer; among the `NetTiller.Drivers*` projects the list holds exactly the umbrella and the eleven vendors. The package, protocol, body, sample and test-library budgets above, and the seam of the workflow and Durable Task layers of the RESTCONF and NETCONF packs. The standalone integration project references only `ContainerLab`, `NetTiller.Core`, the four governance projects, `NetTiller.Resilience`, `NetTiller.Templates.TextExtract` and `NetTiller.TestKit`; `NetTiller.Acme.Tests` only `NetTiller.Core` and `NetTiller.TestKit`; the test project of a protocol package only that package and `NetTiller.TestKit` (the RESTCONF one may also reference `NetTiller.Testing`). |
| `VendorDriverRuleTests` | The shape of the vendor driver projects and of the umbrella described under [Package-Weight Budget](#package-weight-budget): references (also those added by build files), no packages, the one `InternalsVisibleTo` grant, the layout below `src/nettiller/Drivers`, the referrers of the umbrella, and that the drivers folder is a required root of the reflection and banned-API scans while a vendor project exists. |
| `EngineSeamRuleTests` | The reference set of the step and activity layers of a pack (project-file references; foundation projects are not judged); no step or activity layer, the sample satellites included, reaches a protocol package other than its own pack's; the `InternalsVisibleTo` grants of `NetTiller.Workflow.Steps`, `NetTiller.DTFx.Activities` and `NetTiller.DTFx` equal a literal list of their test assemblies; and the exported surface of the two layers and of the core's contribution types is pinned, with no type of an `Internal` namespace in a public signature of the layers and no C# 14 extension block in a pinned assembly. |
| `SatelliteBypassRuleTests` | The step and activity layers of packs, under `src/nettiller` and `samples/`, do not go around the facade of the built-in layer: they create no failure exception and no `DeviceTarget`, copy no `DeviceTarget` with `with`, pass every failure message through `runner.SafeMessage` and declare no member of that name. |
| `ThirdPartyNoticeRuleTests` | The third-party notices stay consistent: the section headings of `THIRD-PARTY-NOTICES.md` are unique, every packaged section has exactly one target in `build/PackageThirdPartyNotices.targets` and every target extracts exactly one section, a repository-only section has no target, and no line of source, test, documentation, sample, script or build text claims to be ported, translated, derived, reimplemented, adapted, informed, inspired or based on one of five named third-party projects without a notice section for it; the notices file itself and the TextFSM template format name are exempt. A section that several packages ship is packed by one target gated on a family property: `EmbedsVendoredTemplates`, which `build/AfterMicrosoftNetSdkProps.props` sets to `true` from `Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION')` and from nothing else. A second family, `EmbedsTestcontainersSource`, covers every project below `src/berth` and packs the testcontainers-dotnet notice. The vendored template folders (nine) are listed once; each holds that version file (a tracked one elsewhere, or a listed folder without it, is a finding), gets a committed-reference exemption from the list, and is listed by the conformance test projects, which bake the list in one fixed form; every project that bakes it is named by the rule. Targets that match one package write and pack different files, and the `Oxidized` notice is shipped by `NetTiller.Drivers.Huawei` alone. |
| `NetTillerAotSmokeRuleTests` | The native-AOT smoke host (`test/nettiller/Integration/AotSmoke`) references exactly `NetTiller.Core`, `NetTiller.Drivers`, `NetTiller.Health`, `NetTiller.Leasing.InMemory`, `NetTiller.Protocol.NetConf`, `NetTiller.Protocol.RestConf`, `NetTiller.Protocol.Ssh`, `NetTiller.Protocol.Telnet`, `NetTiller.Resilience` and the four governance projects. All eleven vendor projects reach it through the umbrella alone, and its sources call no verb of a vendor project (the verbs are read from the public extension methods of the public static classes below a vendor folder). It reaches no workflow, Durable Task or template-parsing project and no workflow-engine or Durable Task package, and stays an executable (not a `.Tests` project, no xunit package) that is published native (`PublishAot`, `InvariantGlobalization`) with every trimming and AOT warning fatal (`IlcTreatWarningsAsErrors`) and listed one by one (`TrimmerSingleWarn=false`), next to its `expected-output.txt`. |
| `BerthClientRuleTests` | No project under `src/berth` or `test/berth` reaches a `Docker.DotNet` or `Testcontainers` package, directly, through project references or through shared build files. |
| `RestrictedClientRuleTests` | No project under `src/`, `samples/` or `benchmark/` reaches a database client package whose licence is not permissive (the Db2, Oracle, Kusto and Firebird clients and `Microsoft.Data.SqlClient`), directly, through project references or through shared build files. |
| `ExpectedSkipListRuleTests` | Every line of `test/berth/expected-skips.txt` names an existing test, a runtime and a reason, and appears once ([Berth tests](ci.md#berth-tests-and-expected-skips)). |
| `BannedApiScanTests` | The engine and driver folders of the core (`src/nettiller/Core/Engine`, `src/nettiller/Core/Drivers`), the driver projects (`src/nettiller/Drivers`, every vendor must have a scanned file), the four governance projects, `Inventory`, `Management`, `Profiles`, `Resilience`, `Testing` (except `Testing/Contracts`, whose scenarios time real implementations) and every `Workflow/Steps` and `DTFx/Activities` folder below `src/nettiller` never sleep and never read the system clock: no `Task.Delay`, `Thread.Sleep`, `DateTime`/`DateTimeOffset` `Now`/`UtcNow`/`Today`, `Environment.TickCount`, `Timer`, `PeriodicTimer` or `Stopwatch`. Waits go to the transport, time to the injected `TimeProvider`. |
| `ReflectionScanTests` | `Core`, `Drivers` (every vendor must have a scanned file), the four governance projects, `Health`, `Inventory`, `Leasing`, `Management`, `Profiles`, `Protocol`, `Resilience` and `Testing` under `src/nettiller`, `src/foundation/TextExtract`, and `src/foundation/Lode` without its `Generators`, `AspNetCore` and `Http` folders, use no reflection, so they stay trim- and native-AOT-clean: no `System.Reflection` (not even as a project-level using), `Activator.CreateInstance`, `ActivatorUtilities`, `Type.GetType`, `MakeGenericType`/`MakeGenericMethod`, `Assembly.Load*`, `AssemblyLoadContext`, `AppDomain`, `dynamic`, expression trees, `Reflection.Emit`, member lookup by name, `DynamicInvoke` or the manifest-resource calls (`GetManifestResourceStream`/`Names`/`Info`). Folders of engine-facing projects are skipped. The allow-list has one entry, `Core/Parsing/EmbeddedTemplateSource.cs`, the one reader of embedded templates; an entry needs a reason, names a scanned file that still uses the construct, and goes when the need goes. |
| `FeatureVerbRuleTests` | The verbs of the NetTiller feature model: every public static extension method on a feature builder (`INetTillerBuilder` or a scope builder, found by derivation from `IFeatureBuilder`) starts with `Use`, `Add`, `Remove`, `Update` or `Configure`; `Configure<Area>` takes exactly one `Action` of a builder interface and returns its receiver; a verb on a scope returns the scope; `Use` records only exclusive seams and `Add`/`Remove` only keyed, multi or ordered ones; no two projects define one verb name on one receiver. Names that still break a rule are listed with the change that removes them, and a list entry no verb needs any more fails the rule. The methods of the collection builders (`IDriversBuilder`, `ITemplatesBuilder`) start with `Add`, `Remove` or `Update` and their properties are read-only. The verbs of the umbrella and vendor projects are read by the same scan. |
| `EndpointRegistrationRuleTests` | Every endpoint protocol package (a protocol package that is not a session transport; `NetTiller.Protocol.Ssh` and `NetTiller.Protocol.Telnet` are the two session transports, listed by name) that has C# sources declares a public `Use...Protocol` extension verb that reaches `AddEndpointProtocol` with the owner constant of the package. The scan reads the sources from disk and checks that RESTCONF's verb was found, so the rule cannot pass for lack of input. |
| `ProtocolLogRangeRuleTests` | Each endpoint protocol package keeps the event ids of its `[LoggerMessage]` and `[LocalizedLoggerMessage]` methods, and the bounds of a `LogEventRange` it declares, inside its own block of the allotment table in the test (NETCONF: 7100 to 7199, RESTCONF: 7200 to 7299), and the blocks lie inside 7000 to 7399 and share no id. An id that cannot be read is a finding, not a skip. |
| `GovernedOperationRuleTests` | The way to the wire of an endpoint protocol package stays behind the operation runner: the wire types are named only in classes ending in `Exchange`, `Connection` or `Connector`, and a package that names one also names `IDeviceOperationRunner` and calls `RunAsync`. The rule reads names, not calls that run; the endpoint contract suite checks that a refused operation sends nothing. |
| `LibraryVerbRuleTests` | Every library of the nettiller product exposes at least one builder verb; `NetTiller.Core`, `NetTiller.ContainerLab` and the projects with a `Workflow` or `DTFx` name segment are exempt. |
| `FeatureOwnerRuleTests` | Every owner constant of the nettiller product, which a verb records in the feature log, equals the name of the assembly that declares it; in the step layer and the activity layer of a pack it equals the name of the core assembly of the pack (`NetTiller.Protocol.RestConf` for the RESTCONF layers, `NetTiller.Protocol.NetConf` for the NETCONF layers), because the feature they register belongs to the pack. |
| `TypeNamePrefixRuleTests` | No new public type of the nettiller product carries the product prefix in its name; the existing names are grandfathered as 42 (name, project folder) pairs, so the list can only shrink. |
| `ClientConstructorRuleTests` | The constructor of `NetTillerClient` creates no service that it is given and no implementation of a contract that it takes. Seven recorded allowances (the connection guard chain, the connection resolver, the transcript-sink fallback, the operation pipeline, the session pool, its telemetry and the client's own telemetry filter) shrink as those creations move behind a seam. |
| `DefaultGroupRuleTests` | Each default group of the core records itself in the feature catalog; the one group that registers a service and records nothing is allowed by name. |
| `CorePortRuleTests` | `NetTiller.Core` holds no default protocol port: no literal 22 or 23 is assigned to, returned as or compared with a name ending in `Port`. |
| `CorePurityRuleTests` | `NetTiller.Core` names no vendor and no protocol in a declared identifier or string literal. The two exceptions stay for good: the files of the built-in redaction rules (`Configuration/BuiltInRedactionRules.cs`, `Configuration/ConfigRedactor.cs`), each with a recorded number of hits. The folders of the core, its four package references and its one `InternalsVisibleTo` grant are recorded sets. Every entry may only shrink: a new hit, folder, package or grant fails, and so does an entry that no longer applies. |
| `ReservedNameDriftTests` | Every first-party step, activity, workflow and orchestration name under `src/` starts with one of the sixteen first segments that the core name policy reserves, or is listed by kind and exact name among 34 grandfathered names (those under `Ssh`, `Sftp` and `RestConf`, which the core cannot hold, and bare names that no pack leads). The test also compares the core's word table with its own copy. |
| `ProductNameScanTests` | No third-party product or library name appears in the code, comments, strings, data or file names under `src/` and `test/` outside the recorded allow-list. |
| `CoverageGateConfigurationTests` | `coverage-thresholds.json`, the coverage gate script and the CI workflow stay consistent with one another and with the source tree. |
| `LabBindMountScanTests` | No NetTiller source or test (`src/nettiller`, `test/nettiller`) adds a bind, volume or tmpfs mount to a lab (`ExtraBindMounts`, `BindMounts`, `WithBindMount`, `WithVolumeMount`, `WithMount`, `WithTmpfsMount`, `Binds`): live labs publish a Docker-assigned port and mount nothing. The `ContainerLab` library, which owns the mounts of its helper container, is out of scope. |
| `CiTimeoutTests` | Every test group ends after 1 to 30 minutes and every workflow job is bounded; only the lab groups select the lab tier, on Linux only; each tier is split by lab family with no gap or overlap, and no run selects a family that CI never runs (`NeverSelectedFamilies`). |
| `CiTestSelectionTests` | No run of the lab projects selects a class of a family that CI never runs, SSH runs exclude `Category=Pending`, no Windows run selects `Category=Docker` or `Category=ContainerLab` (a group with a Windows runtime may run `Category=Docker`, but no lab tier), and no workflow calls `dotnet test` itself. A filter that holds an option the rule does not evaluate is reported. |
| `SealedClassRuleTests` | Every public class under `src/` is sealed, abstract, static, a record, an exception or listed with a reason in `SealedClassRules.Allowances`, and every listed class is still open. Partial classes of the Blazor component folders are not judged. |
| `SshProductRuleTests` | [The `ssh` product rules](#the-ssh-product): references, contract projects, and no SSH library, and no third-party cryptography library outside the BouncyCastle project. |
| `SshCitationRuleTests`, `SshNameRuleTests`, `SshExperimentalRuleTests`, `SshSourceRuleTests`, `SshProvenanceRuleTests`, `SshTestCaseRuleTests` | Source, naming, marking and test-case rules of the `ssh` product ([what each checks](ssh/README.md#architecture-checks)). |
| `LodeTestCaseRuleTests` | The case documents of `docs/dev/lode/test-cases/` are well formed and match the tests under `test/foundation/Lode/` (the rules of `SshTestCaseRuleTests`, without exempt folders). |
| `WorkflowAnalyzerReferenceRuleTests` | Every project under `src/` with workflow code (a `WorkflowRunContext` parameter, or a class based on `WorkflowBase` or `WorkflowDefinition`) references `Workflow.Analyzers` as a private analyzer. The workflow testing package is exempt. |
| `TelemetryCardinalityRuleTests` | A separate, unrelated rule guarding metric-tag cardinality. Not part of the product/tier model. |

The complete list of what the standalone rules pin is in
[the NetTiller standalone guarantee](nettiller/architecture.md#the-standalone-guarantee-and-the-rule-that-enforces-it).

Adding a vendor driver project means changing these in the same commit: a reference from the umbrella (the smoke host
reaches the vendors only through it), the vendor count in `NetTillerAotSmokeRuleTests`, `BannedApiScanTests` and
`ReflectionScanTests` (`Assert.Equal(11, ...)`), the twelve-name array in
`NetTillerStandaloneRuleTests.NetTillerProjects_ShouldHoldTheUmbrellaAndEveryVendorDriverProject`, and the compile
excludes of the new folder in the umbrella and `NetTiller.Drivers.Tests` projects together with the vendor names listed in
`VendorFolderExcludesTests`, which checks them. A vendor that embeds templates also joins
`ThirdPartyNoticeRules.VendoredTemplateFolders` and the folder item list of both conformance test projects
(`test/foundation/TextExtract`, `test/apps/Cli/TextExtract`). All the steps of adding a driver are in
[`nettiller/adding-a-driver.md` section 14.2](nettiller/adding-a-driver.md#142-steps-in-the-library).

Run `dotnet test --project test/architecture/Architecture.Tests.csproj` after changing a project reference or namespace;
the failure names every offending edge.

### Violation Examples

**Not allowed: a product reaching into another product directly**
```csharp
// WRONG — only an engine layer of a sanctioned product may reach an engine
using GoldBull.Workflow;
```

### Correct Dependency Examples

**Allowed: a product's Library referencing its own Contract**
```csharp
using GoldBull.OpsRotaPlus;
```

**Allowed: an implementation satisfying its own product's Contract**
```csharp
using GoldBull.OpsRotaPlus;

namespace GoldBull.OpsRotaPlus.Store;

internal sealed class OpsRotaPlusDataOperations(
    NpgsqlDataSource dataSource,
    ILogger<OpsRotaPlusDataOperations>? logger)
    : IOpsRotaPlusDataOperations
{
    public async Task<User?> GetUserByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        // Implementation: User comes from the Contract project
    }
}
```

**Allowed: an App selecting an implementation**
```csharp
// Registers the PostgreSQL implementation of IOpsRotaPlusDataOperations as a singleton.
services.AddOpsRotaPlusPostgreSQL();
```

---

## Plug-in Pattern

**Philosophy**: an implementation is always pluggable and swappable via dependency injection.

### Key Principles

1. **Interfaces in a product's Contract project**: every repository/adapter interface a product exposes is
   defined in that product's own `.Abstractions` project.
2. **Implementations in that product's Library project(s)**: each is a separate, swappable adapter.
3. **Apps select implementations**: applications wire up concrete implementations at startup.

### Implementation Example

**Contract** (`OpsRotaPlus.Abstractions`):
```csharp
namespace GoldBull.OpsRotaPlus;

public interface IOpsRotaPlusDataOperations
{
    Task<User?> GetUserByIdAsync(Guid id, CancellationToken cancellationToken = default);

    // ... the other users, groups, rosters, escalation and automation-rule operations
}
```

**Library implementation** (`OpsRotaPlus.PostgreSQL`):
```csharp
namespace GoldBull.OpsRotaPlus.Store;

internal sealed class OpsRotaPlusDataOperations(
    NpgsqlDataSource dataSource,
    ILogger<OpsRotaPlusDataOperations>? logger)
    : IOpsRotaPlusDataOperations
{
    // Implementation
}
```

**App Registration** (`Program.cs`): the implementation is `internal`, so the app selects it through the library's
registration method.
```csharp
services.AddOpsRotaPlusPostgreSQL();
```

### The workflow engine's storage SPI

The dependency rules above are product-scoped, not tier-scoped: a Contract project consumed by its own
product's Library project(s) is completely ordinary. The workflow product's storage SPI is the clearest example:
`Workflow.Abstractions` declares `IWorkflowStore` (+ `IWorkflowStoreLifecycle`, `IWorkflowStoreMaintenance`); the
engine (`Workflow`) consumes it; `Workflow.Store.PostgreSQL` implements it (`PostgreSqlWorkflowStore`); an
`Apps.*` host selects it via `services.AddPostgreSqlWorkflowStore(...)`. Every property of the plug-in pattern
still holds: the implementation is `internal sealed`, swappable, and selected by the App at startup, because
`Workflow.Abstractions` and `Workflow` are both the workflow product.

---

## Build & Package Management

### Centralized Build Configuration

Build settings are centralized in these files; a `.csproj` carries neither package versions nor duplicated metadata
(`dotnet:msbuild`).

| File | Purpose |
|------|---------|
| [`Directory.Build.props`](../../Directory.Build.props) | Root namespace prefix, shared properties |
| [`AfterMicrosoftCommonProps.props`](../../build/AfterMicrosoftCommonProps.props) | Post-SDK property overrides (namespace trimming, etc.) |
| [`AfterMicrosoftCommonProps.targets`](../../build/AfterMicrosoftCommonProps.targets) | Targets-side counterpart: imports the generated `ProjectReferenceImports.g.props`/`.g.targets` |
| [`AfterMicrosoftNetSdkProps.props`](../../build/AfterMicrosoftNetSdkProps.props) | Versioning (time-stamped `FileVersion` in `Release` only), per-configuration defaults (`GeneratePackageOnBuild`, package resolution of `Debug`/`ReleaseLocal`), package metadata and audit settings, the notice-family properties |
| [`BeforeMicrosoftNETSdkTargets.props`](../../build/BeforeMicrosoftNETSdkTargets.props) | Target frameworks, centrally injected references and analyzers, SourceLink, `appsettings` copying, the Razor static-web-assets switches |
| [`PackageInternalDependencyRanges.targets`](../../build/PackageInternalDependencyRanges.targets) | Bounded version ranges for internal `GoldBull.*` package dependencies |
| [`PackageThirdPartyNotices.targets`](../../build/PackageThirdPartyNotices.targets) | Per-package third-party notice extraction ([the configurations](development-process.md#configurations)) |
| [`Directory.Packages.props`](../../Directory.Packages.props) | Centralized NuGet package version management |
| [`Directory.Build.targets`](../../Directory.Build.targets) | Build targets and clean behavior |

`Directory.Build.props` makes every project AOT-compatible by default and forces `IsAotCompatible=false` for the
projects with a `DTFx` name segment (see [Package-Weight Budget](#package-weight-budget)).
`src/workflow/Directory.Build.props` also forces `IsAotCompatible=false` for the workflow product, whose step proxies,
reflective step and workflow scanning, Refit proxies and reflective serialising need it, and
`src/nettiller/Workflow/Directory.Build.props` for the NetTiller workflow layer, which builds on it. `src/berth/Directory.Build.props` does so for Berth, whose copied code
serializes its configuration with reflection. Other projects set their own value in their project file.

A package keeps the claim only where it was measured clean:

- An opt-out has a comment that gives the reason. Where the project's own code is clean, it keeps `EnableTrimAnalyzer`
  and `EnableAotAnalyzer` on.
- A library that claims it references only projects that claim it (`ProductArchitectureRuleTests`; apps are exempt, and
  an exception needs an entry with a reason in the test's allow list).
- No test checks a package reference against the claim. For a new one, publish a console application with `PublishAot=true`,
  `TrimmerSingleWarn=false` and a `TrimmerRootAssembly` item that names the referencing library, and read the warnings.
  The missing marker alone (`VerifyReferenceAotCompatibility`, IL3058) shows neither a defect nor its absence.
- `Ui` and `Ui.Shell` keep the claim although that analysis reports warnings from Lumeo and Blazor
  ([the UI shell projects](../guide/ui/shell.md#1-projects)).

### Build Commands

The build, test and pack commands, and the configurations (`Debug` and `ReleaseLocal` for local builds, `Release` for
publish, pack and CI): [the build commands](development-process.md#build-commands) and
[the configurations](development-process.md#configurations).

### Package Management Rules

- `Release` builds are packable and pack on build (`GeneratePackageOnBuild`); `Debug` and `ReleaseLocal` do not.
- A package carries the portable PDB of each of its assemblies beside it, with the generated (untracked) sources
  embedded and a SourceLink map for the rest; no symbol package (`.snupkg`) is produced. A project that packs an assembly
  by an item of its own packs the PDB by that item too. A build with `ContinuousIntegrationBuild=true` fails for a
  packable project without a SourceLink map. Every project, packable or not, references `Microsoft.SourceLink.GitHub`
  (`build/BeforeMicrosoftNETSdkTargets.props`): the SourceLink bundled in the SDK 10.0.x rejects the commit hash of a
  SHA-256 repository. Only such a build also maps the paths of the build machine out of the
  assemblies and PDBs, except in the embedded generated source of a Razor component, which names its `.razor` file by
  full path.
- Three applications are packed, each as a .NET tool: `Apps.Cli.TextExtract` as `textextract` (package
  `GoldBull.Apps.Cli.TextExtract`), `Apps.Cli.Database` as `goldbull-db` (package `GoldBull.Apps.Cli.Database`) and
  `Apps.Cli.AgentDotNet` as `agentdotnet` (package `GoldBull.Apps.Cli.AgentDotNet`). Each sets `IsPackable` in the
  `Directory.Build.props` of its folder, not in the project file.
- Every packable project sets its own `<Description>`, not the generic fallback of the root `Directory.Build.props`;
  `PackageDescriptionRuleTests` fails the build otherwise.
- The `README.md` in a packable project's folder is packed as the package's read-me
  (`build/BeforeMicrosoftNETSdkTargets.props`); a project that sets `PackageReadmeFile` itself packs its own item.
  `PackageDescriptionRuleTests` and `Test-PackageContent.ps1` fail for a package without one.
- Every packable project also packs `build/package-icon.png` as its package icon (`PackageIcon`, set in the same props
  file); a project that sets `PackageIcon` itself packs its own file. `PackageIconRuleTests` guards the file and the
  wiring, and `Test-PackageContent.ps1` fails for a package without the icon.
- Every package declares its license as the SPDX expression `MIT` and ships the `LICENSE` file at its root. NuGet takes
  one license declaration, so the file is content and not metadata. `Test-PackageContent.ps1` fails for a package
  without either.
- `PackageTags` is `GoldBull` and a product tag derived from the project's path: the folder below `src/`, the folder below
  `foundation/` for a foundation library, and the project folder name for a packed app. Project files do not set it.
  `PackageMetadataRuleTests` guards the license and tag properties.
- The three PostgreSQL store packages carry their schema scripts under `database/postgresql/<schema>/` (their own
  schema and `core`), linked from the repository's folders by their project files and listed in `package-content.json`.
- A package that patches a third-party library through reflection bounds that library to the minor version it was
  written for, with a version range in its central `PackageVersion` entry of `Directory.Packages.props`, and
  `package-content.json` lists the range for the pack check. `DTFx.Core` does so for `LLL.DurableTask.Worker` and `Microsoft.Azure.DurableTask.Core`;
  `PatchedDependencyBoundRuleTests` guards it.
- All projects include the shared analyzers Roslynator and Microsoft.VisualStudio.Threading.Analyzers.
- Internal `GoldBull.*` package dependencies generated from a `ProjectReference` are bounded to
  `[currentVersion,nextMajor.0.0)` by `build/PackageInternalDependencyRanges.targets` (its header comment holds the
  mechanism and the build-failing guard); the upper bound is stable, because nuget.org rejects a prerelease one (the pack fails on it), so
  the range also admits prereleases of the next major. It needs no per-project changes, and all packable projects share
  one solution-wide version. The `GoldBull.Lode*` packages depend on each other with the exact version
  `[currentVersion]`, opted in by `src/foundation/Lode/Directory.Build.props`.
- `CodeTools` (the log-message generator) is an **analyzer package**, `GoldBull.CodeTools`: a development dependency whose
  assembly and PDB are packed to `analyzers/dotnet/cs` (no `lib/`), with no dependency of its own, and with its
  `build/Project.targets` packed as `build/GoldBull.CodeTools.targets`. Inside this repository it reaches every project as the
  injected `Analyzer` reference and never as a package; the injected reference declares no package dependency, so no other
  `GoldBull.*` package depends on it. A project outside the repository references it with `PrivateAssets="all"` next to
  `GoldBull.Logging.Abstractions` ([logging outside this repository](../guide/logging.md#outside-this-repository)). `BuildSystemInvariantTests` pins the layout.
- `Lode.Generators` (the Lode serializer generator) is an analyzer package of the same shape, `GoldBull.Lode.Generators`.
  It is opt-in: no reference to it is injected, and a project that wants it declares an `Analyzer` reference of its own.

---

## Berth and Its Upstream

`src/berth/` and `test/berth/` are a modified copy of
[testcontainers-dotnet](https://github.com/testcontainers/testcontainers-dotnet) (MIT), release `4.17.0`, commit
`5edbe99a009d1d3bafaeec4ff4f45b85745b291f`. No tool follows upstream: a new release is merged by hand.

A copied `.cs` or `.xml` file says `Copied from Testcontainers for .NET 4.17.0 and changed` in its header. A `.cs` file
without that line was written for Berth and has no upstream counterpart. A few copied types are in
`src/foundation/ContainerRuntimes` (`ExecResult`, `FilterByProperty`, `Platform`), whose package ships the notice too.

### Where upstream files are

| Upstream | Here |
|---|---|
| `src/Testcontainers` | `src/berth/Core` |
| `src/Testcontainers.<Name>` | `src/berth/Modules/<Name>` |
| `src/Testcontainers.Xunit` | `src/berth/Xunit`, also compiled by `src/berth/XunitV3` |
| `tests/Testcontainers.Tests` | `test/berth/Core` |
| `tests/Testcontainers.Platform.Linux.Tests`, `...Windows.Tests` | `test/berth/Core/Platform/Linux`, `.../Windows` |
| `tests/Testcontainers.Commons` | `test/berth/Testing` |
| `tests/Testcontainers.<Name>.Tests` | `test/berth/Modules/<Name>` |
| `tests/Testcontainers.Xunit.Tests` | `test/berth/XunitV3` |

### What the copy changes

- Namespaces: `DotNet.Testcontainers` is `GoldBull.Berth`, `Testcontainers.<Name>` is `GoldBull.Berth.Modules.<Name>`
  and `Testcontainers.Xunit` is `GoldBull.Berth.Xunit`.
- Only `net10.0` is built, so `#if` blocks for other frameworks are resolved.
- The repository rules apply: tabs, CRLF, nullable annotations, XML documentation and the analyzers. A suppression
  with its reason stays only where the fix would be worse than the finding. The test assets keep LF line endings
  (`test/berth/Core/Assets/.gitattributes`), and the shell scripts among them are executable.
- What upstream marks `[Obsolete]` is left out: a builder always takes an image, and the xunit base classes have an
  abstract `Configure()`.
- Upstream's `Usings.cs` files are `Using` items in the project files and `{src,test}/berth/Directory.Build.props`.
- `Docker.DotNet` is gone. `src/foundation/ContainerRuntimes` drives each engine through its command line, and its
  `Models/` holds own types with
  the names that `Docker.DotNet.Models` had, so copied code that only reads them changes its `using` lines alone.
- `WithRuntime` replaces `WithDockerEndpoint` and the endpoint authentication providers.
- A watchdog script (`Cleanup/`) replaces the Ryuk container, and `Compose/` replaces the compose container.
- `WithPauseSupport` and the network across engines (`Networking/`) are additions.

Not copied: the endpoint authentication providers and TLS credentials with their tests and fixtures, the Docker API
client, the compose container, the resource reaper's state, exception and events, `Polyfills`, the strong name key,
`src/Templates`, and the test projects `Testcontainers.Databases.Tests`, `Testcontainers.Oracle11.Tests`,
`...Oracle18.Tests`, `...Oracle21.Tests`, `...Oracle23.Tests` and `Testcontainers.ResourceReaper.Tests`.

### Merging a release

1. Clone upstream outside this repository and list what changed between the release named above and the new one:
   `git diff --stat 4.17.0 <new> -- src tests Directory.Packages.props LICENSE`.
2. Apply each change to its counterpart by the table and rules above. Changes to files that were not copied need no
   merge, unless they add behaviour that Berth implements itself: then write it in Berth's own code.
3. A change that reaches `Docker.DotNet` (a new API call, or a model property that is newly read or set) has to be
   implemented for every runtime under `src/foundation/ContainerRuntimes`.
4. Follow upstream's versions of the packages that Berth references, in `Directory.Packages.props` and
   `build/dependabot/DependabotDiscovery.csproj`, after checking their licences.
5. Change the release number in the headers of all copied files, in the `testcontainers-dotnet` section of
   `THIRD-PARTY-NOTICES.md` (with the licence text and copyright years), in
   [the Berth guide](../guide/berth/index.md) and in this section, with the new commit.
6. Run the architecture tests and the Berth tests, and push a `feature/**` branch for the other runtimes
   ([Berth tests](ci.md#berth-tests-and-expected-skips)). List each new skip in `test/berth/expected-skips.txt`.

A module that is new upstream also needs:

- the projects `src/berth/Modules/<Name>` (with `README.md` and `build/Project.props`) and `test/berth/Modules/<Name>`,
  in the solution and its filters;
- an entry in `package-content.json` that lists the notice file;
- its CI steps and legs ([Berth tests](ci.md#berth-tests-and-expected-skips));
- a row in [the module tables](../guide/berth/modules.md).

A client whose licence is not permissive stays in the test project. CI never runs an image whose terms do not allow its
use for test runs, such as one that needs a purchase or limits tests: the project is listed in `CiJobRules` as one that
never runs. Accepting a licence agreement alone does not put an image there. When the terms are unclear, the owner of the
repository decides.

---

## Summary

1. **Product-first structure**: one folder per product, not per layer
2. **Pluggable implementations** for testability and flexibility
3. **Strict, machine-checked dependency rules** preventing architectural violations
4. **Centralized build configuration** for consistency across all projects

**Core Takeaways**:
- Always verify product/tier dependencies before adding references
- Foundation stays feature-agnostic; a product's implementation stays behind its own Contract
- Use the plug-in pattern for every swappable implementation
- Follow naming conventions strictly (`GoldBull.<Product>[.<Component>]`; `Apps.*` for composition roots only)

---

*For implementation patterns and code quality standards, see [the code standards](code-standards.md)*
