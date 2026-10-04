# NetTiller — Projects and packages

## 2. Projects, packages and layering

NetTiller is a product of this repository (`src/nettiller/`): a project's tier follows from its path and name and is never
declared ([`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#tiers)). It has 32 projects, all packable: the 29 of the table below and
the three of the Durable Task layer. The package ID, assembly name and root namespace of a project are
`GoldBull.<project name>`; `NetTiller.Workflow.Abstractions` trims `.Abstractions` and uses the namespace
`GoldBull.NetTiller.Workflow` (its package ID stays `GoldBull.NetTiller.Workflow.Abstractions`). `NetTiller.Workflow.Abstractions` is a Contract-tier project and every other project of the
table is a Library-tier project. 25 of the 29 are built AOT-compatible (`IsAotCompatible=true`); `NetTiller.ContainerLab`
and the three projects of the workflow layer are not ([section 15.8](15-known-limitations.md#158-native-aot-and-trimming)).

| Project | Path under `src/nettiller` | Purpose | Depends on |
|---|---|---|---|
| `NetTiller.Core` | `Core` | The engine (descriptor-driven platforms, read engine, session state machine) with one built-in platform, `generic`, which also serves terminal servers; the client and session API; the fleet runner; the governance contracts and filters (operation filters, approval hooks, command policies with the reference policy and the actor of a call, session write gates, connection guards, audit sinks); the lease coordinator, the lease store seam and the connect retry seam; the session pool; configuration utilities; file transfer; device type detection; the structured-parser chain, the structural comparison and snapshot of parsed documents and the template engine seam; telemetry (with the secret masker and the transcript reader) and the health counters; the feature model; the standalone DI surface. No wire code and no vendor driver. Exercised by a native-AOT smoke host ([section 15.8](15-known-limitations.md#158-native-aot-and-trimming)). | `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Options.ConfigurationExtensions` |
| `NetTiller.Profiles` | `Profiles` | The typed, immutable per-platform profiles of the use cases built on NetTiller, one folder and one namespace per use case ([The profiles package](#the-profiles-package)). Today one use case, the port-state profile: `PortStateProfile`, the reader `GetPortStateProfile`, `AddPortStateProfile` and `UpdatePortStateProfile`. The vendor driver packages attach their own profiles. | `NetTiller.Core` |
| `NetTiller.Protocol.Ssh` | `Protocol/Ssh` | The SSH transport on SSH.NET: password, key and keyboard-interactive authentication, host-key pinning, jump host, bounded teardown, the channel provider (exec and port forwarding, `ISshChannelProvider`) and the SCP file-transfer provider. | `NetTiller.Core`, SSH.NET |
| `NetTiller.Protocol.Telnet` | `Protocol/Telnet` | The Telnet transport: an RFC 854/855 codec that refuses every option, bounded parsing of untrusted negotiation bytes, XON/XOFF of the device honoured as flow control for the writes, off until `TelnetOptions.Allow`. | `NetTiller.Core` |
| `NetTiller.Templates.TextExtract` | `Templates/TextExtract` | The template engine: the output parser that runs TextExtract templates from a directory, from template providers and from template packs, the verbs `UseTextExtractTemplates` and `AddTemplateProvider`, and the template suggester. It embeds no template. | `TextExtract` (foundation), `NetTiller.Core`, DI abstractions |
| `NetTiller.Drivers.<Vendor>` (11 projects) | `Drivers/<Vendor>` | `Arista`, `Cisco`, `Fortinet`, `Frr`, `Huawei` (experimental), `Juniper`, `Linux`, `MikroTik`, `Nokia`, `PaloAlto`, `Vyos`: the platform descriptors and drivers of one vendor, their port-state profiles and rules, and, except for `Frr` and `Nokia`, its templates ([the verbs](#vendor-driver-and-template-verbs)). | `NetTiller.Core`, `NetTiller.Profiles` |
| `NetTiller.Drivers` | `Drivers` | The umbrella package: verbs that add or remove the drivers and templates of every vendor at once ([The umbrella package](#the-umbrella-package)). | `NetTiller.Core`, the 11 vendor projects |
| `NetTiller.Health` | `Health` | The health checks of the engine and of the feature catalog ([section 10.6](10-telemetry-and-logging.md#106-health-checks)). | `NetTiller.Core`, `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions` |
| `NetTiller.Resilience` | `Resilience` | The connect retry policy, and the token bucket, circuit breaker and lockout guard (`CircuitBreaker`, `Lockout` and `TokenBucket` sub-namespaces). | `NetTiller.Core` |
| `NetTiller.Leasing.InMemory` | `Leasing/InMemory` | The in-memory lease store and `UseInMemoryLeaseStore`. | `NetTiller.Core` |
| `NetTiller.Governance.PolicyEngine` | `Governance/PolicyEngine` | A policy engine: a command policy and a session write gate over one compiled rule set. | `NetTiller.Core` |
| `NetTiller.Governance.DenyLists` | `Governance/DenyLists` | Lists of dangerous commands per platform, enforced by a command policy and a session write gate. | `NetTiller.Core` |
| `NetTiller.Governance.Approval` | `Governance/Approval` | An approval hook that calls a function of the host. | `NetTiller.Core` |
| `NetTiller.Governance.AuditChain` | `Governance/AuditChain` | A hash-chained audit sink and its verifier. | `NetTiller.Core` |
| `NetTiller.Testing` | `Testing` | Test support for hosts and packages: the replay and fake device protocols, the recording and fault-injection transport decorators, the in-memory device, a manual clock and 16 framework-neutral contract scenario sets (namespace `GoldBull.NetTiller.Testing.Contracts`). No test framework package. | `NetTiller.Core`, DI abstractions |
| `NetTiller.ContainerLab` | `ContainerLab` | One extension method that bridges a deployed [ContainerLab](../containerlab/index.md) node into a `NetTillerOptions` connection target. Used by tests. | `ContainerLab` (foundation), `NetTiller.Core` |
| `NetTiller.Workflow.Abstractions` | `Workflow/Abstractions` | The step interfaces (`INetTillerCommandSteps`, `INetTillerConfigSteps`, `INetTillerFileSteps`), the request, result and workflow input DTOs (`*V2`), the error codes and `NetTillerFailure`, the workflow and step names, versions and limits (`NetTillerWorkflowConstants`). | `Workflow` (sanctioned cross-product exception, see below) |
| `NetTiller.Workflow` | `Workflow` | The nine workflows (namespaces `.Workflows` and `.Planning`), the pure planners, `AddNetTillerWorkflows`. | `Workflow` (sanctioned exception), the Abstractions |
| `NetTiller.Workflow.Steps` | `Workflow/Steps` | Step implementations over `INetTillerClient`, `NetTillerStepOptions`, `AddNetTillerSteps`, and the public surface that lets a package add steps and workflows of its own: `ContributedStepsWorkerBuilderExtensions`, `ContributedWorkflowsWorkerBuilderExtensions`, `DeviceStepContext`, `DeviceStepRunOptions` and `DeviceStepRunner`. It references no protocol package: the secret scrubber asks the `ISecretsContributor` registrations of the credential domain for the secrets a protocol holds. | `Workflow` (sanctioned exception), the Abstractions, `NetTiller.Core`, `NetTiller.Profiles`, `NetTiller.Templates.TextExtract` |

The governance projects are one package per feature, with no aggregate verb. Like `NetTiller.Resilience`, each references
only `NetTiller.Core` and no package, and no other project under `src/` references any of them: a host adds the reference
and calls the verbs, and a host that calls none behaves as before ([the verbs](#the-seams)). The vendor projects and the
umbrella declare no package either.

The parsing engine is not a NetTiller project. `TextExtract` (`src/foundation/TextExtract`, package
`GoldBull.TextExtract`) is a foundation project with no package and no project reference
([`textextract/08-public-api.md`](../textextract/08-public-api.md#81-packaging-and-constraints)), which keeps the template package free of third-party
dependencies. The Durable Task layer (`NetTiller.DTFx.Abstractions`, `NetTiller.DTFx` and `NetTiller.DTFx.Activities` under
`src/nettiller/DTFx`) binds the same client to the Durable Task Framework; it is documented in
[`dtfx/index.md`](../dtfx/index.md) and not in this guide. The workflow layer and the Durable Task layer never reference
each other (`ProductArchitectureRuleTests`). A pack outside this repository adds its own engine layers as a satellite
(`NetTiller.<Pack>.Workflow.*`, `NetTiller.<Pack>.DTFx.*`) on the facade of `NetTiller.Workflow.Steps` and
`NetTiller.DTFx.Activities`; see [section 18](18-satellite-authoring.md#18-satellite-authoring-guide).

The 39 projects under `test/nettiller` mirror the sources:

- one project each for `NetTiller.Core`, the profiles package, the two protocol packages, the template package,
  `NetTiller.ContainerLab`, `NetTiller.Health`, `NetTiller.Resilience`, `NetTiller.Leasing.InMemory`, `NetTiller.Testing`
  (replay, fake device, the decorators with the recording transport and `AddRecording`, the contract scenario sets), the
  four governance packages, the workflow layer (`NetTiller.Workflow.Tests`, `NetTiller.Workflow.Steps.Tests`) and the
  Durable Task layer (`NetTiller.DTFx.Tests`, `NetTiller.DTFx.Activities.Tests`);
- the 11 vendor test projects and `NetTiller.Drivers.Tests`, the aggregate over all vendors;
- `NetTiller.Acme.Tests`, which has no source counterpart: it stands in for an external package;
- `NetTiller.Sample.Tests`, `NetTiller.Sample.Workflow.Steps.Tests` and `NetTiller.Sample.DTFx.Activities.Tests`
  (`test/nettiller/Samples`, the tests of the samples under `samples/`);
- four integration projects (`test/nettiller/Integration`, [section 13](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#13-testing));
- `NetTiller.TestKit`, a library shared by the tests (the transcript simulators, the scripted SSH server, xUnit
  adapters of some of the contract scenario sets and three further sets).

`ContainerLab.Testing` (`test/foundation/ContainerLab/Testing`, the Docker engine probe and the machine-wide deploy lock)
is shared too.

Each of the nine vendor packages that embed templates packs a `THIRD-PARTY-NOTICES.md` with the ntc-templates section,
and `NetTiller.Drivers.Huawei` also packs `THIRD-PARTY-NOTICES.Oxidized.md` for the rule it follows; the pack step
extracts both from the `THIRD-PARTY-NOTICES.md` of the repository (names and licences are in that file). No other
NetTiller package carries a notice. A vendor project may embed a `templates` folder (logical names `templates/...`); the
`templates/NTC_TEMPLATES_VERSION` file in it is what makes the build add the ntc-templates notice. Packing needs `pwsh`
on the `PATH` ([`development-process.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/development-process.md#standard-commands)).

### Why the device library is `NetTiller.Core*`

Contributor material, moved to [docs/dev/nettiller/architecture.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/architecture.md#why-the-device-library-is-nettillercore).

### The feature model

`NetTiller.Core` is the engine plus its contracts and cross-cutting filters. Everything the engine can use is a
**feature**, and a host selects a feature by calling a **verb**: an extension method on a builder that registers what the
feature needs in the service collection and records itself in a **feature log**. The wire protocols, the template engine,
the vendor drivers, health checks, resilience, lease stores, governance features and test support are packages that
build on `NetTiller.Core` and supply their verbs through the same public surface a third party uses. There is no plugin
type, no manifest, no contract version and no registry to add to: a host that does not call a verb
gets nothing of its feature, apart from the few features that `NetTiller.Core` puts in force itself
([default groups](#default-groups)), and a package that is not referenced takes no part. Nothing forwards a renamed or
removed name, no alias or `[Obsolete]` member is left behind, and a caller moves to the replacement in the same change.

**First-party and third-party verbs use the same public surface**: every verb is a public extension method of
`INetTillerBuilder` (or of a scope builder), every contract is a public type, and a package that stands on them needs
nothing of the library's internals. The public types a package builds on, beside the contracts of the
[seam table](#the-seams), are:

| For | Public types |
|---|---|
| Recording a feature and stating a need | `FeatureOperations`, `FeatureSeams`, `FeatureNames`, `RecordFeature`, `RecordFinding`, `FeatureRecording.Effective`, `RequireFeature` |
| Data of a platform | `DriverOperations` (platform extensions) |
| A template engine or pack | `TemplateEngineRegistration`, `ITemplatesBuilder`, `TemplatePack`, `TemplatePackGroups`, `EmbeddedTemplateSource` |
| A lease store | `AddStoreBackedCoordinator` |
| A block of log event ids of its own | `LogEventBlocks.Check(owner, block)`, which reserves the block and returns no violation, or says why it is refused ([section 10.3](10-telemetry-and-logging.md#103-logging)) |
| Steps, workflows, activities and orchestrations of its own | `ContributedNames`, `Contributions`, `ContributionKind` ([contributed names](#names-that-packages-contribute-to-the-engine-layers)) |

The transport primitives that the first-party transports are built from are public sealed types of the core (and one
interface): `TransportInbox`, the bounded, thread-safe hand-over from the receive thread of a transport to the engine (the
SSH and Telnet packages and the sample transport use it), with the bounded closer `BoundedCloser` and the ordered teardown
`DisposalSequence` (the SSH package and the sample transport use them; the Telnet package bounds its close with a wait of
its own on its receive loop), all in `GoldBull.NetTiller.Core.Transport`, and `IStartBoundedFileTransferProvider`, the file
transfer codec that also bounds the time a device takes to start answering (in `GoldBull.NetTiller.Core.Files`). Only what a
transport needs is public: the counters and test hooks of these types, and the helpers that only the core uses, stay
internal. The SSH channel types and the host-key pin lookup belong to the SSH package, not to the core.

`NetTiller.Core` grants `InternalsVisibleTo` to exactly one assembly, its own test project `NetTiller.Core.Tests`, which
tests the internals of the core: the engine, the registries and the fixed texts of its messages. No other package (the
sample, the protocol, driver, profile, template and governance packages included) and no test project of one has a grant
from the core, and none is needed: `TransportPrimitivesSurfaceTests` (`NetTiller.Core.Tests`) pins the public members of
the primitives and fails when a wire-protocol package or its tests appear among the grants, and the architecture suite
pins the references of the sample to the public packages
([the standalone guarantee](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/architecture.md#the-standalone-guarantee-and-the-rule-that-enforces-it)).

#### Builders and scopes

`INetTillerBuilder`, which `AddNetTiller` returns, is the root of a family of builders that derive from `IFeatureBuilder`
(namespace `GoldBull.NetTiller.Core.Features`). The base has two members: `Services`, the service collection, and `Name`,
the service key of the credential domain (`null` for the default one). A package that supplies items to an area writes
its verbs as extension methods on the member of the family that stands for the area, so it never references the package
that owns the area, and a host finds the verbs by completion on the builder.

| Builder | Opener | The area |
|---|---|---|
| `INetTillerBuilder` | none (the root, from `AddNetTiller`) | Verbs of exclusive seams, options-only seams and lone collections. Of the core: `UseCustomProtocol`, `UpdateCustomProtocol`, `UseLeaseCoordinator`, `UseInProcessLeases`, `UseLeaseStore`, `UseActorProvider`, `UseCredentialProvider<T>`, `AddSecretDecoder`, `RemoveSecretDecoder`, `UseDeviceTypeDetector<T>`, `UseSignatureDetector`, `UseSessionFactory<T>`, `UpdateSessionPool`, the failure classifier and structured parser verbs, `UseOutputParser<T>`, `RequireFeature` and `RemoveDefaults`. Of packages: `UseSshProtocol`, `UpdateSshProtocol`, `UseTelnetProtocol`, `UseReplayProtocol`, `UseFakeDeviceProtocol`, `UseConnectRetryPolicy`, `UpdateConnectRetry`, `UseInMemoryLeaseStore`, `UseTextExtractTemplates`, `AddTemplateProvider` |
| `IDriversBuilder` | `ConfigureDrivers` | Device drivers and the data attached to them |
| `IGovernanceBuilder` | `ConfigureGovernance` | Audit sinks, approval hooks, command policies, session write gates, connection guards, operation filters |
| `IConfigRulesBuilder` | `ConfigureConfigRules` (also on the drivers scope, for a vendor package) | Volatile-line, secret-line and family rules, config family switches, and the default group of built-in volatile-line rules |
| `IStateBuilder` | `ConfigureState` | State sources and inventory sources |
| `IObservabilityBuilder` | `ConfigureObservability` | Transcript sinks (the file sink of the session log directory is a default group) and health checks |
| `ICapabilitiesBuilder` | `ConfigureCapabilities` | Capability providers (management protocols as capabilities: the names are reserved, no code ships) |
| `IDecoratorsBuilder` | `ConfigureDecorators` | Transport decorators |
| `ITemplatesBuilder` (namespace `GoldBull.NetTiller.Core.Parsing`) | the callback of `UseTextExtractTemplates` | Template packs and single templates |

Two builders declare members, and only methods that add, update or remove (each taking the owner first) and read-only
properties: `IDriversBuilder` (`Add`, `Update`, `Remove`, `RemoveGroup`) and `ITemplatesBuilder` (`ReadableFormats`,
`AddPack`, `RemovePack`, `UpdateTemplate`, `RemoveTemplate`). The template engine implements `ITemplatesBuilder`, the core
does not. The other scope interfaces declare no members (each carries a justified `CA1040` suppression), and all their
implementations are internal. A `Configure<Area>(Action<I…Builder>)` opener only opens a scope: it records nothing and
registers nothing, and it runs the callback before it returns, with a scope builder over the same service collection and
the same service key as the builder it was called on (the templates scope belongs to the whole container and has no key).
An exception of the callback reaches the caller, and what the callback registered before it threw stays registered.
Builders are for configure time only: no member is thread-safe.

A verb checks its arguments first (a call that throws leaves the services as they were), records what it does, registers
what the item needs and returns the builder it was called on. The `owner` it records is a constant: the full name of the
assembly that defines the verb (`GoldBull.<project name>` for NetTiller's own), one to 64 letters, digits, dots, hyphens
or underscores. The verbs of the core record `GoldBull.NetTiller.Core`, and the verbs of a package record that package (`GoldBull.NetTiller.Health`,
`GoldBull.NetTiller.Resilience`, `GoldBull.NetTiller.Testing`, `GoldBull.NetTiller.Drivers.Juniper` and so on). A verb of
the core records the core also when a package calls it: the volatile-line rules, config family switches and file-transfer
command sets that a vendor package puts in force are listed under the core, while its driver is listed under the package.

`FeatureOperations` writes the record and the findings by the rules of [the four verbs](#the-four-verbs) and tells the
verb whether to act. A package writes its verbs on it:

```csharp
public static class ContosoGovernanceExtensions
{
    private const string OWNER = "Contoso.NetTiller.Audit";   // the full name of the assembly that defines the verb

    public static IGovernanceBuilder AddContosoAuditSink(this IGovernanceBuilder scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        // False when the item is there already, so that a second call registers nothing.
        if (FeatureOperations.Add(scope, OWNER, FeatureSeams.GOVERNANCE, "contoso-audit", FeatureScope.Container))
        {
            scope.Services.AddSingleton<IAuditSink, ContosoAuditSink>();
        }

        return scope;
    }
}

services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance.AddContosoAuditSink());   // the callback runs here, at once
```

| Method | Records | Returns `true` when | Otherwise |
|---|---|---|---|
| `Add(builder, owner, seam, key, scope)` | `Added` | the key was not in force | the same owner: nothing is recorded; another owner: a problem |
| `Remove(...)` | `Removed` | the key was in force | an information finding |
| `Update(...)` | `Updated` | the key was in force | a problem |
| `Select(...)` (returns nothing) | `Selected` or `Replaced`, with the finding | | |

A package picks its own feature key. Two registrations under one key count as one: the second one of the same owner is
ignored without a word. `FeatureRecording.Effective(builder)` lists the features in force while the host is still being
configured, and `RecordFeature` and `RecordFinding` write a record or finding directly, for what these four methods do
not cover. The [feature-verb contract](#checking-a-feature-verb) checks that a verb called twice changes nothing.

#### The four verbs

Four verbs have one meaning each on every seam; `Configure<Area>` is not one of them, it only opens a scope.

| Verb | Meaning | Target already there | Target absent |
|---|---|---|---|
| `Use*` | Selects the one active implementation of an exclusive seam; the previous selection, and what it owned, go | The selection replaces it and is recorded as `Replaced` (information, or a problem: see below) | Recorded as `Selected` |
| `Add*` | Registers one more item | The same package again changes nothing and records nothing; another package's item is a *problem* | Recorded as `Added` |
| `Remove*` | Deletes an item by key | Recorded as `Removed`, whichever package added it | *Information*, nothing removed |
| `Update*` | Changes an item that is in force, in place | Recorded as `Updated`; the item stays as it was put in force | A *problem*, nothing changed |

The seam says which verbs make sense. `FeatureSeams.KindOf(seam)` returns the kind of a seam: **exclusive** (exactly one
active, `Use`), **exclusive per key** (one active for each key: one session protocol for each credential domain, one
template engine for each format), **keyed** (one item for each key), **multi** (any number) or **ordered** (any number, in
registration order). The ids are public constants of `FeatureSeams`, and a verb records on the id of its seam.

| Feature | Seam id | Kind | Verbs | Scope of the record |
|---|---|---|---|---|
| Session protocol | `session-protocol` | exclusive per key | `UseSshProtocol`, `UseTelnetProtocol`, `UseReplayProtocol`, `UseFakeDeviceProtocol`, `UseCustomProtocol` select; `UpdateSshProtocol`, `UpdateCustomProtocol` update | the credential domain of the builder |
| Credential provider | `credential-provider` | exclusive | `UseCredentialProvider<T>` | the credential domain |
| Device type detector | `device-type-detector` | exclusive | `UseDeviceTypeDetector<T>`, `UseSignatureDetector` (the default group selects it) | the credential domain |
| Session factory | `session-factory` | exclusive | `UseSessionFactory<T>` | the credential domain |
| Connect retry policy | `connect-retry-policy` | exclusive | `UseConnectRetryPolicy`, `UseConnectRetryPolicy<T>` select; `UpdateConnectRetry` updates the built-in policy (`NetTiller.Resilience`) | the credential domain |
| Lease coordinator, and the store behind it | `lease-coordinator` | exclusive | `UseLeaseCoordinator<T>`, `UseLeaseCoordinator(coordinator)`, `UseInProcessLeases`; `UseLeaseStore<T>`, `UseLeaseStore(store)`; `UseInMemoryLeaseStore` (`NetTiller.Leasing.InMemory`) | the whole container |
| Actor provider | `actor-provider` | exclusive | `UseActorProvider<T>`, `UseActorProvider(provider)` | the whole container |
| Secret decoder | `secret-decoder` | keyed | `AddSecretDecoder<T>`, `AddSecretDecoder(decoder)`, `RemoveSecretDecoder(scheme)` | the whole container from the default builder, the credential domain from a keyed one |
| Template engine | `template-engine` | exclusive per key (the format) | `UseTextExtractTemplates` (`NetTiller.Templates.TextExtract`) | the whole container |
| Output parser | `output-parser` | exclusive | `UseOutputParser<T>` (records nothing in the catalog) | the domain of the builder |
| Structured parser | `structured-parser` | ordered | `AddStructuredOutputParser<T>`, `RemoveStructuredOutputParser<T>`; `UpdateStructuredParseLimits` updates the limits | the credential domain (the limits: the whole container) |
| Failure classifier | `failure-classifier` | ordered | `AddFailureClassifier<T>`, `RemoveFailureClassifier<T>`, `UpdateFailureClassifierOrder` | the whole container |
| Driver, platform data | `driver`, `platform-data` | keyed | the verbs of the drivers scope and of the [vendor packages](#vendor-driver-and-template-verbs) | the whole container |
| Configuration rule | `config-rule` | multi | `AddVolatileLineRule`, `AddSecretLineRule`, `AddStatefulSecretLineRule`, `AddFamilyVolatileLineRule` and their removals, `AddConfigFamilyName`, `AddConfigFamilyPrefix`; `AddBuiltInVolatileLineRules`, `RemoveBuiltInVolatileLineRules` for the default group | the whole container |
| Governance | `governance` | multi | `AddAuditSink`, `AddApprovalHook`, `AddCommandPolicy`, `AddSessionWriteGate`, `AddConnectionGuard`, `AddOperationFilter<T>` and their removals; the [verbs of the packages](#the-seams) | the whole container |
| Transcript sink | `transcript-sink` | multi | `AddTranscriptSink`, `RemoveTranscriptSink`, and `AddFileTranscriptSink`, `RemoveFileTranscriptSink` for the default group | the credential domain of the builder |
| State and inventory source | `state-source`, `inventory-source` | ordered | `AddStateSource<T>`, `RemoveStateSource<T>`, `UpdateStateSourceOrder`; `AddInventorySource`, `AddConfigurationInventorySource`, `RemoveInventorySource` | the whole container |
| Capability provider | `capability-provider` | multi | `AddCapabilityProvider<TCapability, TProvider>` | the whole container |
| Health check | `health-check` | multi | `AddHealthChecks`, `RemoveHealthChecks` (the checks of the engine) and `AddFeatureHealthCheck<T>` (the catalog check), all of `NetTiller.Health` | the credential domain for the engine checks, the whole container for the catalog check |
| Transport decorator | `transport-decorator` | ordered | `AddRecording`, `AddFaultInjection` (`NetTiller.Testing`) | the credential domain |
| Management capability | `management-capability` | multi | none ships | |

The seams of the lease store, the session write gate and the connection guard are open to packages; the only lease store
that ships is the in-memory one, and no management protocol ships.

#### Vendor driver and template verbs

`AddNetTiller` alone registers only the `generic` driver (aliases `generic_termserver` and `terminal_server`, protected, so
no verb removes it). A host adds the drivers of the vendors it talks to. Each vendor package has its own verbs on
`IDriversBuilder`, records under its own assembly name and puts its drivers in a driver group of its own name (`Arista`,
`Cisco`, `Fortinet`, `Frr`, `Huawei`, `Juniper`, `Linux`, `MikroTik`, `Nokia`, `PaloAlto`, `Vyos`):

| Package | Verbs (each `Add` has a `Remove`) |
|---|---|
| Arista, Fortinet, Frr, MikroTik, Nokia, Vyos | `Add<Vendor>Driver` |
| Juniper, PaloAlto | `Add<Vendor>Driver`; also `Update<Vendor>Driver(configure)` |
| Cisco | `AddCiscoIosDriver`, `AddCiscoXrDriver`, `AddCiscoNxosDriver`, `AddCiscoAsaDriver`; `AddCiscoDrivers` for all four |
| Huawei | `AddHuaweiDriver`, `AddHuaweiVrpv8Driver`; `AddHuaweiDrivers` for both |
| Linux | `AddLinuxDriver`; also `UpdateLinuxDriver(configure)` |

**Experimental** (Huawei drivers) — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
Using the package is a compile error until you opt in with `GBNP0001`:
[experimental drivers](07-driver-catalogue.md#74-experimental-drivers).

- Adding a driver again from the same package changes nothing. A key that another owner holds is a problem and the driver
  is not added, but the rest of the verb still runs: the configuration rules or alias switches of the vendor (Arista,
  Cisco, Fortinet, Huawei, Juniper, MikroTik, Vyos) are put in force and the file-transfer command set (Cisco IOS, Linux)
  is added. The problem fails the start of a host that runs start-up validation. A keyed builder may call the verbs; the
  drivers belong to the whole container, which an information finding says.
- A removal or update by key takes the driver whoever added it: the owner argument of `Remove`, `Update` and
  `RemoveGroup` records who asked. `RemoveDriver(key)` and `RemoveGroup(group)` are the shortcuts that record the core.
- A removal takes the data that hangs on the driver with it, and a template fallback of another driver that names a removed
  platform or alias is pruned for good: `RemoveHuaweiDriver` alone leaves the VRPv8 driver without the VRP templates.
  Template packs do not hang on a driver and stay added; a lookup by platform and command skips a pack for a platform
  that no registered driver lists ([template packs](04b-parsing.md#template-packs)).
- Rules that a vendor verb put in force (the configuration rules of Arista, Cisco, Fortinet, Huawei, Juniper and MikroTik)
  stay when the driver is removed by `Remove` or `RemoveGroup`; the vendor's own `Remove...` verb withdraws them
  (for Huawei, `RemoveHuaweiDrivers` only, because the VRPv8 driver may still need them).
- `UpdateLinuxDriver(configure)` sets `LinuxDriverOptions.RunningConfigCommand`, the command with which the driver reads
  the running configuration (it has no startup configuration). The callback runs at once, on options that start from
  their defaults at every call, so a second call replaces the first and a call that sets nothing clears the command. The
  driver keeps the command, not the options object. The command is trimmed; a blank one, or one with a line break or
  another control character, throws from the assignment before anything changes. Calling it while no Linux driver is in
  the drivers scope is a problem.
- `UpdateJuniperDriver(configure)` and `UpdatePaloAltoDriver(configure)` set `AutomaticRollback`, `true` by default
  ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). The same rules apply: the options start from their defaults at every call, and the driver
  has to be in the drivers scope.

The vendor package IDs are `GoldBull.NetTiller.Drivers.Arista`, `GoldBull.NetTiller.Drivers.Cisco`,
`GoldBull.NetTiller.Drivers.Fortinet`, `GoldBull.NetTiller.Drivers.Frr`, `GoldBull.NetTiller.Drivers.Huawei`,
`GoldBull.NetTiller.Drivers.Juniper`, `GoldBull.NetTiller.Drivers.Linux`, `GoldBull.NetTiller.Drivers.MikroTik`,
`GoldBull.NetTiller.Drivers.Nokia`, `GoldBull.NetTiller.Drivers.PaloAlto` and `GoldBull.NetTiller.Drivers.Vyos`.

The packages with templates (all vendors but Frr and Nokia) have verbs on `ITemplatesBuilder` too, called in the callback
of `UseTextExtractTemplates`: `Add<Vendor>Templates`, `Remove<Vendor>Templates`, `Update<Vendor>Template(name, content)`
and `Remove<Vendor>Template(name)`; for Cisco the four for each platform (`CiscoIos`, `CiscoXr`, `CiscoNxos`,
`CiscoAsa`), plus `AddCiscoTemplates` and `RemoveCiscoTemplates`. The `Add` verbs are `AddAristaTemplates`,
`AddCiscoIosTemplates`, `AddCiscoXrTemplates`, `AddCiscoNxosTemplates`, `AddCiscoAsaTemplates`, `AddFortinetTemplates`,
`AddHuaweiTemplates`, `AddJuniperTemplates`, `AddLinuxTemplates`, `AddMikroTikTemplates`, `AddPaloAltoTemplates` and
`AddVyosTemplates`. Their pack ids are `<vendor>-templates` (`paloalto-templates`,
`mikrotik-templates`) and `cisco-ios-templates`, `cisco-xr-templates`, `cisco-nxos-templates`, `cisco-asa-templates`
([section 4.4](04b-parsing.md#44-parsing-structured-output)). A driver does not bring its templates: a host that parses a vendor's
output adds the pack (or `AddDefaultTemplates`) to its template engine.

#### The umbrella package

`NetTiller.Drivers` (namespace `GoldBull.NetTiller.Drivers`) holds six verbs that call the vendor verbs; none records a
feature itself, so the records carry the vendor owners.

| Verb | Effect |
|---|---|
| `AddDefaultDrivers()` | Adds the drivers of 10 vendors (13 platforms), in the order MikroTik, Nokia, PaloAlto, Juniper, Fortinet, Linux, Frr, Vyos, Arista, Cisco; not the experimental Huawei |
| `RemoveDefaultDrivers()` | Removes the same, with the vendor `Remove` verbs; the generic driver stays |
| `AddLinuxDrivers()` | Adds the Linux, Frr and Vyos drivers |
| `RemoveLinuxDrivers()` | Removes the same, with the vendor `Remove` verbs |
| `AddDefaultTemplates()` | Adds the 11 template packs (MikroTik, PaloAlto, Juniper, Fortinet, Linux, Vyos, Arista, Cisco IOS, XR, NX-OS and ASA), each marked as a pack group; not that of Huawei |
| `RemoveDefaultTemplates()` | Removes the 11 packs |

The Huawei package is experimental, so no default verb adds or removes its drivers or templates. A host
adds them with `AddHuaweiDrivers` and `AddHuaweiTemplates` and opts in to
its diagnostic ([experimental drivers](07-driver-catalogue.md#74-experimental-drivers)).

A pack marked as a group (`TemplatePackGroups.Mark`) counts as content of the engine's own and not as an explicit claim of
its platforms, so a host that applies `AddDefaultTemplates()` to two engines gets no problem for it
([the template engine seam](#the-seams)).

#### Names that packages contribute to the engine layers

A package that adds steps, workflows, activities or orchestrations registers them through the helpers of
`NetTiller.Workflow.Steps` and `NetTiller.DTFx.Activities` ([section 18](18-satellite-authoring.md#18-satellite-authoring-guide)). The name policy and
the record of what was contributed are public types of the core. `ContributedNames.Validate(pack, name, version)` returns
the violations of a name, `IsReservedPack`, `FinalName(serviceKey, name)` (`<key>/<name>`) and `OperationFor(name)` (the
telemetry operation: lower case, `/` as `.`) give the derived names, and
`Contributions.TryRegister(services, scope, kind, pack, owner, credentialDomain, contract, names, register)` checks and
records a registration of a `ContributionKind` (`Step`, `Workflow`, `Activity`, `Orchestration`).

- A name is `<Pack>/<Segment>[/...]`, segments of ASCII letters and digits that start with a letter, at most 128
  characters, led by the pack. The first segment is not (ignoring case) one of the eight reserved words `NetTiller`, `ITSM`,
  `ServiceNow`, `Workflow`, `Orchestration`, `Database`, `Email` and `DTFx`; no later segment is `NetTiller`. `Ssh` and
  `Sftp` are not reserved, although first-party step names start with them. A version is `V` and a whole number without a
  leading zero. A credential domain key is `null`, or not blank, without `/` and not a reserved word.
- Per service collection, a pack has one owner, and two different names of steps or activities may not derive the same
  operation. Per scope (the object the caller passes), a kind, name and version is contributed once.
- `TryRegister` returns `false` for a repeat of the same registration, throws `ArgumentException` for a name the policy
  refuses and `InvalidOperationException` for a clash, and records only after `register` has returned. A refused call
  records and registers nothing.

#### Severities, the catalog and the start-up check

A verb that has something to say records a **finding** with a severity. *Information* is a catalog entry and one count in
the start-up log line, and it never fails anything. A *problem* is a mistake in the configuration: the validation of
`NetTillerOptions` fails with one fixed message for each problem (`NetTiller feature problem on the seam '<seam>' (key
'<key>'): <text>`, where the seam and the key are the only variables and passed the name grammar, so nothing that came
from a device or a user appears). The feature validator is registered with the first write to the log (the default groups
of the first `AddNetTiller` make one, so every host that calls it has the validator) and validated on start
(`ValidateOnStart`), so a Generic Host that records a problem fails to start with an `OptionsValidationException` that
lists every problem; a host that does not validate on start sees them when the options are first read. Every named and
unnamed instance of `NetTillerOptions` reports all the problems of the container.

| Situation | Severity |
|---|---|
| `Use` replaces an earlier selection of the same builder, made by this package or another | information |
| `Use` on a seam of the whole container, made from another builder than the earlier selection (the default builder and then a keyed one) | problem |
| A call that belongs to the whole container is made on the builder of a credential domain | information: "applies to every credential domain" |
| `Add` of a key that another package added | problem; nothing is changed |
| `Remove` of an item that is not there | information |
| `Update` of an item that is not there | problem; nothing is changed |
| A health check name that another package holds | problem; the first check is kept |
| A second callback approval with another callback, or a second hash-chained audit with another destination or head | problem; the first stays |
| Two template engines each hold a pack for one platform | problem (other overlaps of engines: information) |
| A template pack that no format of the engine reads, for a platform the engine has no content of its own for | problem, on the seam `template-pack` |
| A transport decorator that cannot be put in front of the transport | problem |
| `RequireFeature` that nothing satisfies | problem, reported by the options validation |

A few problems are settled by a later call: `UpdatePlatformExtension` settles a conflict on its key, and
`UseOutputParser<T>` on a keyed builder settles the finding that the domain's output parser was taken.

**The catalog.** `FeatureCatalog` is a public sealed singleton that `AddNetTiller` registers. It starts with the records of
the default groups ([default groups](#default-groups)) and grows with each verb that records. `Effective` lists the
features in force as `FeatureRecord(Seam, Key, Action, Scope, Domain, Owner)`: a `Removed` record takes an item out, an
`Updated` record changes nothing in the view, and a selection or replacement on an exclusive seam takes out the other
items of its partition. `History` lists every record in call order, `Findings` every
`FeatureFinding(Seam, Key, Domain, Severity, Text, Owner)`, `OpenProblems` the problems that nothing has settled (the
findings that fail the options validation), `KindOf(seam)` the kind of a seam, and `Has(seam, key, domain = null)` asks
whether a feature is in force: a feature of the whole container satisfies any domain, a feature of a domain only that
domain (`null` is the default domain). The native-AOT smoke host prints its catalog
([section 13.8](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/integration-tiers.md#138-the-native-aot-smoke-host)).

**`RequireFeature(seam, key)`** is how a package that sits on top of another says what it needs (`AddTemplateProvider`
requires the template engine this way). It registers nothing for the feature and records nothing in the history: it states
a requirement, which is checked when the options are validated, so the order of the calls does not matter. The call also
switches on validation at start for the options of the domain of the builder. A feature with the same seam and key in
force (compared ignoring case) satisfies it; when none does, the validation fails with
`The NetTiller feature '<key>' of the seam '<seam>' is required and is not registered. Call the verb of the package that supplies it, or remove the package that requires it.`
A requirement that is stated twice is reported once.

```csharp
services.AddNetTiller("NetTiller", validateOptionsOnStart: true)
    .RequireFeature(FeatureSeams.SESSION_PROTOCOL, SshOptions.PROTOCOL_KEY);   // the start fails unless the domain selected SSH
```

**Health.** `AddFeatureHealthCheck<T>(owner, name, failureStatus, tags)` on `IObservabilityBuilder` (`NetTiller.Health`)
adds a health check under a name (opt-in: nothing registers a check until the verb is called, and the host adds the
registrations of `FeatureHealthChecks.CreateRegistrations(services)` to its health check service). `FeatureHealthCheck` is
the check of the catalog: healthy while there is no open problem, degraded while there is one, never unhealthy, with the
seams and keys in force and the counts of the findings as data and no text of a finding in the result. The same owner
adding the same name again changes nothing; another owner adding a taken name is a problem. The checks of the engine are in
[section 10.6](10-telemetry-and-logging.md#106-health-checks).

**The start-up line.** A host that validates on start logs one Information line (`FeaturesInForce`, event id 10002) with
the number of features in force, the number of seams, the information findings and the open problems: no seam, key,
owner or credential domain appears in it ([section 10.3](10-telemetry-and-logging.md#103-logging)). The count includes the default groups.

#### Default groups

`NetTiller.Core` supplies a few features by itself, and the first `AddNetTiller` of a service collection puts them in force
as **default groups**, so that a client works without a verb for each of them and a host takes out or replaces a group
instead of building it. A group is what one feature of the core adds: registrations, and a record in the feature log where
the feature has one. A group belongs to the whole container and is applied once for the collection, or it belongs to a
credential domain and is applied once for each service key (the default domain is one of them). The groups are applied when
`AddNetTiller` runs, not when the container is built, by the first call for the collection, whichever package makes it. A
later call applies only the groups of a credential domain for a service key that has none yet, so the `AddNetTiller` that the
workflow steps and the Durable Task activities make themselves does not bring back a group that the host took out. The
generic driver is not a group but the content of the driver registry, which `RemoveDefaults()` leaves alone and the drivers
scope changes ([section 14](14-adding-a-platform.md#14-adding-a-driver)), and templates are what the host adds to `UseTextExtractTemplates`.

| Group | Put in force by | Scope | Record in the catalog (seam, key, action) | Taken out by |
|---|---|---|---|---|
| File transcript sink | `AddFileTranscriptSink()` | A credential domain, once for each key | `transcript-sink`, `file-transcript-sink`, `Added` | `RemoveFileTranscriptSink()` or `RemoveDefaults()` |
| Fleet runner | `AddNetTiller` (the `FleetRunner` over the client of the domain; one that the host registered is kept) | A credential domain, once for each key | none | `RemoveDefaults()` |
| Built-in volatile-line rules | `AddBuiltInVolatileLineRules()` | The whole container | `config-rule`, `built-in.volatile-line`, `Added` | `RemoveBuiltInVolatileLineRules()` or `RemoveDefaults()` |
| Built-in redaction rules | `AddNetTiller` | The whole container | `config-rule`, `built-in.redaction`, `Added` | Nothing |
| Signature detector | `UseSignatureDetector()` | The default domain; a keyed domain without a detector of its own reads it there | `device-type-detector`, `SignatureDeviceTypeDetector`, `Selected` | Nothing: exclusive, replaced by selecting another detector |
| In-process lease coordinator | A registration that fills the place only when nothing holds it (`UseInProcessLeases()` selects it again) | The whole container | `lease-coordinator`, `InProcessDeviceLeaseCoordinator`, `Selected`, listed as the choice of the library | Nothing: exclusive, replaced by selecting another coordinator |

Every record has the owner `GoldBull.NetTiller.Core`. A plain `AddNetTiller()` shows five features in force (the signature
detector, the in-process lease coordinator, the file sink of the default domain and the two rule groups; the fleet runner
records nothing), a further key adds the file sink of that key, and the `FeatureCount` of the start-up line counts them.
The lease coordinator is listed as the choice of the library and not as the selection of a builder: the first selection of
a coordinator that the host makes afterwards, from the default builder or from a keyed one, takes its place without a
finding, and it is not a selection from two builders, which a first selection from a keyed builder after one from the
default builder would otherwise be ([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities)). The catalog lists what was
recorded, so a detector or a coordinator that the host registered in the service collection before `AddNetTiller` keeps its
place and is not listed, and one registered directly in the collection afterwards is the one the container uses while the
catalog goes on listing the default (the feature log sees only the builder methods).

**The call-order rule.** The defaults are written first and the verbs of the host after them, in the order they are called,
so a verb of the host always acts on a container that already holds the defaults and wins over them, whichever package called
`AddNetTiller` first. `UseDeviceTypeDetector<T>()` replaces the signature detector and the catalog records `Replaced`
(information); `UseLeaseCoordinator<T>()` replaces the coordinator; `RemoveDefaults()` followed by
`AddBuiltInVolatileLineRules()` leaves the group in force, and the two calls in the other order leave it out. A service that
the host registered in the service collection before the first `AddNetTiller` outranks the two defaults that fill a place: an
`IDeviceLeaseCoordinator`, and an `IDeviceTypeDetector` registered without a service key (the detector group then selects
nothing and records nothing, and a detector registered for a key does not hold the place of the default domain). A
`ConfigNormalizer` registered before `AddNetTiller` outranks the volatile-line group, as it does the rules of packages.

```csharp
services.AddNetTiller("NetTiller", validateOptionsOnStart: true)
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)
    .RemoveDefaults()                                                       // file transcript sink, fleet runner, volatile-line rules go
    .ConfigureConfigRules(rules => rules.AddBuiltInVolatileLineRules())     // after the removal: the group is back in force
    .UseDeviceTypeDetector<InventoryDetector>();                            // replaces the signature detector (information)

FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
bool redaction = catalog.Has(FeatureSeams.CONFIG_RULE, "built-in.redaction");   // true: nothing takes the rules out
```

**`RemoveDefaults()`.** It is a flat verb of `INetTillerBuilder` that returns the builder. It records nothing itself: it asks
each removable group that was applied to remove itself, so every record and every finding comes from the remove verb of the
group. It asks the groups of the container and the groups of the credential domain of the builder: the default builder takes
out the file sink and the fleet runner of the default domain only, and a keyed builder those of its own key, whereas the
domains of other keys keep theirs. Called from a keyed builder it also takes out the groups of the container, and the
feature log records that the call applies to every credential domain. A group that is already gone reports that there was
nothing to remove (information), and a group that the host put back with its own verb is taken out again by a later call.

It does not take out what is not a removable group: the options and their validators, `TimeProvider`, the telemetry and the
health counters, the driver registry and its drivers, the exclusive defaults (the signature detector and the in-process
lease coordinator: select another), the built-in redaction rules, and anything that a package or the host added itself. The
inventory sources and the health checks are not groups at all.

**The removal verbs.**

- **File transcript sink** (`AddFileTranscriptSink()`, `RemoveFileTranscriptSink()` on `IObservabilityBuilder`, namespace
  `GoldBull.NetTiller.Core.Telemetry`). The sink is gated by `NetTillerOptions.SessionLogDirectory`: it is made from the options
  of the domain when the client is made and writes only when they name a directory, so the group is in force without a
  directory and writes nothing. It is not an `ISessionTranscriptSink` registration, so `RemoveTranscriptSink` of the type
  `FileSessionTranscriptSink` removes a sink that a package registered with a directory of its own and never this one, and as a
  member of a composite it comes last ([section 10.5](10-telemetry-and-logging.md#105-session-transcripts)). A call applies to the credential domain of
  the builder only; unlike `AddTranscriptSink`, the default builder does not reach the keyed domains. Adding a sink that is in
  force changes nothing and says nothing, and removing one that is not in force is information. **Removing the sink while the
  options of the domain name a directory is a failure of the validation of those options**, because a transcript is a record
  and a directory that no sink writes would lose it without a word: `SessionLogDirectory is set, but the file transcript sink
  was removed, so no transcript would be written. Add the sink with AddFileTranscriptSink, or leave SessionLogDirectory
  unset.`, with `[<key>] ` first for a keyed domain. The check is a validator of the options that `RemoveFileTranscriptSink()`
  registers, not a finding of the feature log, and it reads the options when they are validated, so it applies to
  `RemoveDefaults()` too: a host that sets a directory puts the sink back, or leaves the directory unset. It judges only a
  domain whose sink the log shows as removed, and adding the sink back clears it.
- **Built-in volatile-line rules** (`AddBuiltInVolatileLineRules()`, `RemoveBuiltInVolatileLineRules()` on
  `IConfigRulesBuilder`, namespace `GoldBull.NetTiller.Core.Configuration`). **Removing them changes every snapshot hash.**
  The built-in patterns drop the lines that a platform rewrites on every read (a clock stamp, a byte count, a change marker);
  without them such a line is part of the hash, so two reads of an unchanged configuration can hash differently and every hash
  stored before the removal differs from the hash made after it. Remove the group when the host normalizes the text itself or
  compares hashes of its own; putting it back restores the default hash, which changes the hashes stored in between once more.
  The group is a flag that the normalizer of the container reads when it is first resolved, so a call made after that is not
  seen, and the rules that the host added with `AddVolatileLineRule` stay and apply. A normalizer built by hand
  (`new ConfigNormalizer(options)`) has no group and keeps the built-in patterns unless
  `ConfigNormalizerOptions.UseBuiltInPatterns` is `false`. `ConfigHash.ComputeNormalized` and `ComputeKeyedNormalized`
  require a normalizer, so pass the one that `AddNetTiller` registers to get the hash of the container. The rules belong to
  the whole container, so a call from a keyed builder says that it applies to every domain.

**The built-in redaction rules** are a security group that stays: no verb takes them out, nor does `RemoveDefaults()` or a
second `AddNetTiller`. They are part of the core, the rows for vendor configuration included. A host or package only adds
rules (`AddSecretLineRule`, `AddStatefulSecretLineRule`), and the removal verbs of those take back only what was added. The
snapshot hash is not affected by redaction, because it covers the unredacted text
([section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)).

**The exclusive defaults.** The signature detector and the in-process lease coordinator have no remove verb: a seam that
needs exactly one implementation is changed by selecting another, and `RemoveDefaults()` leaves both in place.

- **Signature detector.** The group selects the detector with `UseSignatureDetector()` for the default domain, once for the
  collection, even when the first call is for a service key; a keyed domain without a detector of its own reads it there. It
  fills the place the way a `TryAdd` does: if an `IDeviceTypeDetector` without a service key is registered when `AddNetTiller`
  runs, that detector stays, nothing is selected and the catalog has no entry for the built-in one. A selection of the host
  afterwards (`UseDeviceTypeDetector<T>()`) replaces it and is recorded `Replaced`; a keyed builder selects for its own key
  and leaves the default selection in force ([section 4.5](04b-parsing.md#45-device-type-detection)). A detector registered directly in the
  service collection after `AddNetTiller` is used by the container but is not seen by the catalog, which goes on listing the
  built-in one. A client that `AddNetTiller` builds detects with the default.
- **In-process lease coordinator.** The group registers the coordinator as a factory that nothing creates until a client asks
  for it, and only when no `IDeviceLeaseCoordinator` is registered. A coordinator registered before `AddNetTiller` keeps its
  place and is not listed, and `UseLeaseCoordinator<T>()` removes the default, so a coordinator selected later replaces it and
  the default is never created. The catalog lists the default as the choice of the library, which a selection of the host
  takes the place of without a finding. `UseInProcessLeases()` selects it again after another selection, with the rules of
  `UseLeaseCoordinator<T>()` ([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities)).

**What stays opt-in.** Nothing in the governance, state, capability or decorator areas is a default group, and neither is
the following.

- **The file inventory source.** `FileDeviceInventorySource` needs a root and a path, so neither `AddNetTiller` nor
  `RemoveDefaults()` adds or removes it: it is absent from `InventorySourceRegistry` and from the catalog until
  `AddInventorySource` adds it.
- **The configuration inventory source.** `AddConfigurationInventorySource()`, or with
  `DeviceInventoryConfigurationOptions`, adds a source named `configuration` that reads the array under
  `NetTiller:Inventory` at every listing, so a reload is seen. Its entries hold no secret; a member outside the format
  refuses the whole inventory ([Inventory sources](#a-host-end-to-end)). The remove verbs do not take out a source that this
  verb registered; a host that wants that registers an instance with `AddInventorySource`.
- **The health checks.** `nettiller-engine`, `nettiller-pool`, `nettiller-leases`, `nettiller-closes` and
  `nettiller-domain-<domain>` exist only after `AddHealthChecks()` (`NetTiller.Health`), which `RemoveHealthChecks()`
  reverses; `AddNetTiller()` and `RemoveDefaults()` register and list none of them, and neither is the check of the feature
  catalog, which `AddFeatureHealthCheck<T>` adds ([section 10.6](10-telemetry-and-logging.md#106-health-checks)). The counters behind them stay in the
  core: `NetTillerHealth` gives them with `GetSnapshot()` and `GetSnapshot(TimeSpan window)`.

#### The seams

Each seam is one row of the table: what a package implements (the contract), the verb that registers it, whether the
registration is **shared** (one for the container, whichever credential domain adds it) or belongs to **a domain** (the
builder that adds it), what a second registration does (add, replace, or nothing when it is the same), and the contract
scenario set that checks an implementation (**none** where no set exists). The sets are framework-neutral classes of
`NetTiller.Testing` (namespace `GoldBull.NetTiller.Testing.Contracts`), except those of the SSH channel provider, the
session write gate and the connection guard, which live in the repository's test kit; the test kit also has xUnit adapters
(`*ContractTests`), and [section 13](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#13-testing) says which projects run them. A verb is called once on the builder of each credential domain it should serve, so a verb for a shared seam registers
with a form that recognizes what the container already holds, by type, by reference or by value; the
[feature-verb contract](#checking-a-feature-verb) checks that a verb called twice changes nothing.

| Seam | Contract | Registered with | Shared or per domain | Replace and duplicate semantics | Contract scenarios |
|---|---|---|---|---|---|
| Session protocol | `IDeviceTransportFactory` (`Name`, `CreateAsync(DeviceTransportRequest, ct)`) returning an `IDeviceTransport` (`WriteAsync`, `ReadAvailable`, `WaitForDataAsync`, `IsAlive`); `IAbortableTransport` when a blocked call can be freed from another thread; `TransportDescriptor` declares the protocol to the core; `ISecretsContributor` supplies the secrets the protocol holds | `UseSshProtocol`, `UseTelnetProtocol`, `UseReplayProtocol`, `UseFakeDeviceProtocol`, `UseCustomProtocol(owner, descriptor, factory)` | A factory and a descriptor for each domain: unkeyed in the default domain, keyed in a keyed one | One protocol per domain: a selection removes the factory, the descriptor and the secrets contributors the domain had, and the same verb again leaves one; calling the verb is all it takes to use a protocol; the catalog records `Selected` or `Replaced` | `TransportContractScenarios` for the transport, `FeatureVerbContractScenarios` for the verb |
| Protocol key and platform matching | `TransportDescriptor.Key`, a string of 1 to 32 lower-case letters, digits or hyphens that starts with a letter (`SshOptions.PROTOCOL_KEY`, `TelnetOptions.PROTOCOL_KEY`), and `TransportDescriptor.Login`, a `TransportLoginStyle` (`TransportAuthenticated` or `InBandDialog`; `Unspecified` is refused) | The descriptor of the protocol, and `PlatformDescriptor.AcceptedLogins` of the platform (default `TransportAuthenticated`) | Shared (the driver registry) | A call is accepted when the platform lists the login style of the protocol of its credential domain, and refused with a fixed text otherwise. `generic`, Cisco IOS, XR and NX-OS, Arista, Huawei VRP, PAN-OS and Junos also list `InBandDialog` ([A host, end to end](#a-host-end-to-end)) | `DriverContractScenarios` |
| Transport primitives | `TransportInbox`, `BoundedCloser`, `DisposalSequence`, `IStartBoundedFileTransferProvider` | Nothing: a transport uses them inside its own code | Not registered | Not applicable | `TransportContractScenarios` (a transport built on them passes it) |
| Capability provider | `IDeviceCapabilityProvider<T>` (`TryProvideAsync(DeviceCapabilityContext, ct)`; `DeviceCapabilityContext.Transport` is the descriptor of the protocol) | `AddCapabilityProvider<TCapability, TProvider>()`, on `ICapabilitiesBuilder` (`UseSshProtocol` adds the SSH channel, `ISshChannelProvider` of the SSH package, and SCP) | Shared; the provider tells alternatives apart by the transport of the lease | Additive: a provider type is registered once, from any domain; the lease asks in registration order and keeps the first answer for its lifetime ([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities)) | `DeviceCapabilityProviderContractScenarios`, and `SshChannelProviderContractScenarios` for the SSH channel |
| Driver | `DeviceDriver` over a `PlatformDescriptor`, added as a `DriverDefinition(Group, Platform, Factory)`; a driver in another assembly reaches the engine through the protected members of `DeviceDriver` and needs no internals | `ConfigureDrivers(drivers => drivers.Add(owner, definition))` and the other verbs of `IDriversBuilder`; the [vendor verbs](#vendor-driver-and-template-verbs) | One registry for the container, shared by every domain | The callbacks apply in one order, which is call order. A key that another owner holds is a problem and changes nothing; the same owner adding it again changes nothing; `Update` changes a driver in place and `Remove` takes the key with everything attached to it ([section 14](14-adding-a-platform.md#14-adding-a-driver)) | `DriverContractScenarios` |
| File-transfer command set | `FileTransferCommandSet`, selected by `PlatformDescriptor.FileTransferPlatform` | `drivers.AddFileTransferCommandSet(set)`, in the callback that adds the driver | Shared (the registry) | Held by name, compared exactly; a name held with another instance is a problem (remove it first with `RemoveFileTransferCommandSet`); a name that no set answers to is found at the transfer, not when the registry is built ([section 6](06-file-transfer.md#6-file-transfer)) | `DriverContractScenarios` (the descriptor names a set the registry holds) |
| Platform extension, such as the port-state profile | `IPlatformExtension` (`Key`, `Validate(path, violations)`), held in `PlatformDescriptor.Extensions`; `PortStateProfile` of `NetTiller.Profiles` | `descriptor.WithExtension(extension)`; `AddPlatformExtension`, `UpdatePlatformExtension`, `RemovePlatformExtension` (`AddPortStateProfile`, `UpdatePortStateProfile`) on the drivers scope; a package uses `DriverOperations.AddExtension(builder, owner, platform, extension, attachIfPresent)`, `UpdateExtension` and `RemoveExtension` | Shared: an attachment from a keyed builder is seen by every domain | The same value twice is one value; a key that holds another value is a problem, and `Update` replaces the value. With `attachIfPresent` the entry attaches only if a driver of the container answers to the platform name or an alias when the registry is built, and an entry that none takes is no problem (`Update` keeps this, and an equal add without it makes the entry strict); a host's own `AddPlatformExtension` that no driver takes stays a problem. The platform-data keys are `alias.<alias>`, `command-set.<name>`, `extension.<platform>.<extension key>` and `signature.<platform>.<fingerprint>` ([Platform extensions](#a-host-end-to-end)) | `DriverContractScenarios` (the extension keys a platform declares) |
| Template engine | `TemplateEngineRegistration(Format, Platforms, Owner, CreateParser)` and its `ITemplatesBuilder` | `UseTextExtractTemplates(templates => ..., options => ...)`; another engine package registers with `TemplateEngineRegistration.AddTo(builder, packs)` | Shared (the container); an engine added with a templates builder that carries a service key serves that credential domain | One engine for a format. A second selection of a format is information from one builder and a problem from two. An engine that holds a pack it reads for a platform answers it before an engine that only lists the platform; of two claims of one kind the later registration answers; two explicit claims on one platform are a problem (the findings of the claims are recorded under the core). The packs of one engine on one platform are tried in order and the first match wins. A single engine of the container answers every platform | none |
| Template pack | `TemplatePack(Id, Platforms, Variants)`, each `TemplateVariant(Format, FormatVersion, ITemplateSource)` | `templates.AddPack(owner, pack)`, `RemovePack`, `UpdateTemplate`, `RemoveTemplate`; the vendor verbs | Shared | A pack serves a platform only while a registered device type lists it: a pack follows the removal of a driver, a directory or a provider does not | `TemplateSourceContractScenarios` (the source) |
| Template provider | `ITextExtractTemplateProvider` (`Find`, `GetTemplate`) | `AddTemplateProvider(provider)` or `AddTemplateProvider<T>()` (package `NetTiller.Templates.TextExtract`); it requires the template engine, so the host also calls `UseTextExtractTemplates` | The default builder: every domain; a keyed builder: that domain only | Additive; the sources are asked in a fixed order: the template directory, the providers of the options, the added providers, then the packs. The same instance or type is added once for a domain; the first source with an entry for the command decides ([section 4.4](04b-parsing.md#44-parsing-structured-output)) | none |
| Output parser | `ICliOutputParser` | `UseOutputParser<T>()`; otherwise the router of the template engines | `UseOutputParser<T>()`: a keyed builder: that domain; the default builder: every domain without a parser of its own | Replaces, and wins over a template engine in either order. A keyed domain with a template provider of its own has a parser of its own; one with an engine of its own asks it first and the parser of the default domain for the other platforms; one with both a provider and an engine of its own is a problem | none |
| Structured parser | `IStructuredOutputParser` (`Name`, `Priority`, `TryParse`) | `AddStructuredOutputParser<T>()` | A keyed builder: the chain of its domain; the default builder: every chain | Additive, a parser type once in a chain (a type registered both without a key and for the key of a domain is asked once in that domain, in its keyed place); asked lowest priority first, equal priorities in registration order ([section 4.4](04b-parsing.md#44-parsing-structured-output)) | `StructuredOutputParserContractScenarios` |
| Configuration line rules | `VolatileLineRule`, `SecretLineRule`, `StatefulSecretLineRule` (a scan, `IStatefulSecretLineScan`, per call), `FamilyVolatileLineRule` | `AddVolatileLineRule`, `AddSecretLineRule`, `AddStatefulSecretLineRule`, `AddFamilyVolatileLineRule` and their `Remove` verbs, `AddConfigFamilyName`, `AddConfigFamilyPrefix`, on `IConfigRulesBuilder` | Shared, because the hash is a function of the device type and the text | Additive, added once; a pattern that is refused throws at the call. A family rule refuses the family `All`; a name or prefix switched to a second family is a problem. A scan can only mask: a result that does more (or `null`) masks the whole line, and an exception from it escapes the redaction, so no text is returned. A `ConfigNormalizer` that the host registered before `AddNetTiller` wins over the volatile-line rules ([section 5](05-configuration-utilities.md#5-configuration-utilities)) | none |
| Transcript sink | `ISessionTranscriptSink` (`OpenAsync(TranscriptSessionInfo, ct)`) returning an `ISessionTranscript` | `AddTranscriptSink<T>()` or `AddTranscriptSink(sink)`, `RemoveTranscriptSink`, on `IObservabilityBuilder`; `AddFileTranscriptSink()` and `RemoveFileTranscriptSink()` for the file sink | The default builder: every domain; a keyed builder: that domain only. The file sink: the domain of the builder only | Additive, fanned out in registration order and next to the file sink of `SessionLogDirectory`, a default group of each domain; one sink of each type for a domain ([section 10.5](10-telemetry-and-logging.md#105-session-transcripts), [default groups](#default-groups)) | `SessionTranscriptSinkContractScenarios` |
| Audit sink | `IAuditSink` (`WriteAsync(AuditEvent, ct)`) | `AddAuditSink<T>()` or `AddAuditSink(sink)`; `RemoveAuditSink<T>()` or `RemoveAuditSink(sink)` | Shared; each event names its credential domain | Additive; one sink of each type. A removal takes out every registration of that type ([section 10.7](10-telemetry-and-logging.md#107-audit-events)) | `AuditSinkContractScenarios` |
| Operation filter | `INetTillerOperationFilter` | `AddOperationFilter<T>()`, `RemoveOperationFilter<T>()` | Shared | Additive; the filters wrap an operation in registration order; a removal takes out every registration of the type ([section 4.8](04c-sessions-and-governance.md#48-operation-filters)) | none |
| Approval hook | `IApprovalHook` (`RequestAsync(DeviceOperationContext, ct)`) | `AddApprovalHook<T>()` or `AddApprovalHook(hook)`; `RemoveApprovalHook` | Shared | Additive; one hook of each type; asked in registration order, the first denial wins; a removal takes out the type ([section 4.9](04c-sessions-and-governance.md#49-approval-hooks-and-command-policies)) | `ApprovalHookContractScenarios` |
| Command policy | `ICommandPolicy` (`Evaluate(PolicyContext, commands)`), `CommandPolicyOptions` | `AddCommandPolicy(configure)`, `AddCommandPolicy<T>()` or `AddCommandPolicy(policy)`; `RemoveCommandPolicy` | Shared | Additive; any denial wins. The options form adds a policy on every call, so a verb called from two domains adds two equal ones; the other forms add one of each type. A removal takes out every registration of the type and leaves the policies of the options form ([section 4.9](04c-sessions-and-governance.md#49-approval-hooks-and-command-policies)) | `CommandPolicyContractScenarios` |
| Session write gate | `ISessionWriteGate` (`EvaluateAsync(WriteGateRequest, ct)`) over `GatedWrite` and `WriteKind` | `AddSessionWriteGate<T>()` or `AddSessionWriteGate(gate)`; `RemoveSessionWriteGate` | Shared | Additive and opt-in; one gate of each type; asked in registration order, all must allow, the first denial wins; a gate that fails denies; a removal takes out every registration of the type. An upload also asks once (`WriteKind.FileTransfer`), covering its staged move and clean-up deletes; a download is not asked ([section 4.11](04c-sessions-and-governance.md#411-the-session-write-gate)) | `SessionWriteGateContractScenarios` (test kit) |
| Connection guard | `IConnectionGuard` (`EvaluateAsync(ConnectionAttempt, ct)`, `ObserveAsync(attempt, outcome)`) over `ConnectionGuardDecision`, `ConnectionRefusal` and `ConnectionAttemptOutcome` | `AddConnectionGuard<T>()` or `AddConnectionGuard(guard)`; `RemoveConnectionGuard` | Shared | Additive and opt-in; one guard of each type; asked in registration order, all must allow, the first refusal stops the chain, and `ObserveAsync` goes to the guards that allowed the attempt; a guard that fails refuses; a removal takes out every registration of the type ([section 4.12](04c-sessions-and-governance.md#412-the-connection-guard)) | `ConnectionGuardContractScenarios` (test kit) |
| Lease coordinator | `IDeviceLeaseCoordinator` | `UseLeaseCoordinator<T>()` or `UseLeaseCoordinator(coordinator)`; `UseInProcessLeases()` selects the default again | One for the container | Replaces the default (the in-process coordinator, a default group that no verb removes); the last registration wins; a selection made from two builders is reported as a problem ([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities) also describes the older way, a registration in the service collection, which the feature log does not see) | `LeaseCoordinatorContractScenarios` |
| Lease store | `IDeviceLeaseStore` (`TryAcquireAsync`, `RenewAsync`, `ReleaseAsync`) over `DeviceLeaseClaim`, `DeviceLeaseGrant` and `DeviceLeaseAcquisition` | `UseLeaseStore<T>()` or `UseLeaseStore(store)`; `UseInMemoryLeaseStore()` of `NetTiller.Leasing.InMemory`. A store package writes its own verb and wires the coordinator with `AddStoreBackedCoordinator` | One for the container; it shares the `lease-coordinator` seam | Replaces the lease coordinator and any earlier store with a coordinator that keeps its leases in the store; the last registration wins; a selection made from two builders is reported as a problem ([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities)) | `LeaseStoreContractScenarios` |
| Actor provider | `IActorProvider` (`GetActor()`) | `UseActorProvider<T>()` or `UseActorProvider(provider)`, on `INetTillerBuilder` | One for the container | Exclusive: replaces the provider the container had (a provider the host registered in the service collection included); the last registration wins; a selection made from two builders is reported as a problem ([section 4.10](04c-sessions-and-governance.md#410-the-actor-of-a-call)) | none |
| Credential provider | `IDeviceCredentialProvider` | `UseCredentialProvider<T>()` | A keyed builder: that domain only, and a keyed client never falls back to the default provider | Replaces | `DeviceCredentialProviderContractScenarios` |
| Secret decoder | `ISecretDecoder` (`Scheme`, `DecodeAsync(reference, ct)`) | `AddSecretDecoder<T>()` or `AddSecretDecoder(decoder)` | The default builder: every domain; a keyed builder: that domain only, where it shadows a shared decoder of the same scheme | Additive; a type once for each key, an instance once by reference (two instances of one type are both registered, so give them different schemes); two decoders for one scheme in one place are reported when the options are validated, and neither answers until that is settled ([Secret references](01-standalone-use.md#secret-references)) | `SecretDecoderContractScenarios` |
| State source | `IStateSource` (`Name`) | `AddStateSource<T>()`, `RemoveStateSource<T>()` and `UpdateStateSourceOrder(deviceType, names...)`, on `IStateBuilder`; read through `StateSourceRegistry` | Shared | A source type once; one source for a name, the first registered wins; the last order list of a device type wins; ordering while no state source is registered is a problem ([State sources](#a-host-end-to-end)) | `StateSourceContractScenarios` |
| Inventory source | `IDeviceInventorySource` (`Name`, `ListAsync(ct)`) | `AddInventorySource<T>()`, `AddInventorySource(source)` or `AddConfigurationInventorySource(...)`; `RemoveInventorySource`; read through `InventorySourceRegistry` | Shared | A type once; an instance once by reference; one source for a name, the first registered wins ([Inventory sources](#a-host-end-to-end)) | `DeviceInventorySourceContractScenarios` |
| Device type detector | `IDeviceTypeDetector` (`DetectAsync(session, hintedDeviceType, options, ct)`) | `UseDeviceTypeDetector<T>()` or `UseSignatureDetector()` | A domain; a keyed domain without a detector of its own uses the one of the default builder | Exclusive: a selection replaces the detector the domain had and is read once, when the client is first resolved; `AddNetTiller` selects the signature detector for the default domain as a default group, and a later selection replaces it (information) ([section 4.5](04b-parsing.md#45-device-type-detection), [default groups](#default-groups)) | none |
| Session factory | `IDeviceSessionFactory` | `UseSessionFactory<T>()` | A domain; a factory selected on the default builder also serves the keyed domains that have none of their own | Exclusive; the built-in factory alone opens a connection without a shell, so a file transfer asks a replaced factory for a shell session ([section 6](06-file-transfer.md#6-file-transfer)) | none |
| Connect retry policy | `IConnectRetryPolicy` (`MaxAttempts`, `IsTransient`, `DelayAfter`) | `UseConnectRetryPolicy()` (with options) or `UseConnectRetryPolicy<T>()`, `UpdateConnectRetry(options => ...)`, all of `NetTiller.Resilience` | A domain; a domain never falls back to the policy of another | Exclusive; without a verb a client makes one attempt. The client keeps the loop and the policy only answers its questions. `UpdateConnectRetry` tunes the built-in policy, so it comes after `UseConnectRetryPolicy()`: called before, or after a policy of the host's own was selected, it is a problem ([section 4.7](04c-sessions-and-governance.md#47-connect-retry-and-the-session-pool)) | none |
| Failure classifier | `IFailureClassifier` (`Classify(exception)`) | `AddFailureClassifier<T>()`, `RemoveFailureClassifier<T>()`, `UpdateFailureClassifierOrder(types...)` | One chain for the container (`FailureClassifierChain`), shared by every domain | Ordered, in registration order with no numeric priority; a type once; the first classifier that returns a classification decides, and an exception of NetTiller classifies itself | none |
| Transport decorator | the transports of the session protocol of the domain | `AddRecording()`, `AddFaultInjection(FaultPlan)` (`NetTiller.Testing`), on `IDecoratorsBuilder` | A domain | Ordered: the decorator added first is the outermost; a second call of one for a domain changes nothing | none |

**Governance features of packages.** The governance packages and `NetTiller.Resilience` add items to the governance and
platform-data seams.

| Package | Verbs (on `IGovernanceBuilder` unless said) | Feature key | Registers | Configuration section |
|---|---|---|---|---|
| `NetTiller.Governance.PolicyEngine` | `AddPolicyEngine()`, `RemovePolicyEngine()`, `UpdatePolicyEngine(configure)` | `policy-engine` | a command policy and a session write gate over one rule set (`PolicyEngineOptions`) | `NetTiller:Governance:PolicyEngine` |
| `NetTiller.Governance.Approval` | `AddCallbackApproval(ApprovalCallback)`, `RemoveCallbackApproval()` | `callback-approval` | an approval hook | none |
| `NetTiller.Governance.AuditChain` | `AddHashChainedAudit(destination)` or `(destination, AuditChainHead)`, `RemoveHashChainedAudit()`; also `AuditChainVerifier`, `AuditChainVerification`, `AuditChainFailure`, `IAuditChainStatus` | `hash-chained-audit` | an audit sink and `IAuditChainStatus` (`AuditChainOptions.MaxPendingRecords` bounds the pending appends) | `NetTiller:Governance:AuditChain` |
| `NetTiller.Governance.DenyLists` | on `IDriversBuilder`: `AddDangerousCommandLists()`, `AddDangerousCommandLists(deviceType, list)`, `UpdateDangerousCommandLists(deviceType, list)`, `RemoveDangerousCommandLists(deviceType)` | the platform extension `extension.<platform>.dangerous-commands` | the lists; the first add also registers a command policy, a session write gate and `DenyListsOptions`, which stay when lists are removed | `NetTiller:Governance:DenyLists` |
| `NetTiller.Resilience` | `AddTokenBucket()`, `AddCircuitBreaker()`, `AddLockoutGuard()`, each with `Remove...` and `Update...(configure)` | `token-bucket`, `circuit-breaker`, `lockout-guard` | a connection guard each; the lockout guard also `ILockoutGuard` | none |

All of these verbs act on the whole container, so a call from a keyed builder applies to every credential domain, which an
information finding says. A second `Add` with the same arguments changes nothing (another list, callback, destination or
head is a problem), and an `Update` of an item that is not there is a problem. The items on the governance seam have fixed
keys and are internal types, so the `Remove...<T>()` verbs of the core do not take them out: the `Remove` verb of the
package takes out exactly what its `Add` and `Update` registered, whatever the feature log holds, except for the deny
lists, whose command policy and write gate stay once any list was added (an `Update` of a token bucket or circuit breaker
whose key another package holds changes nothing). A policy, gate, guard or hook of a package is
registered where its verb is called, so it is asked after the items added before it and before those added later: it has no
priority of its own, and because all must allow, the order only decides which refusal wins and which reason code is audited.

```csharp
services.AddNetTiller("NetTiller")
    .ConfigureGovernance(governance => governance
        .AddPolicyEngine()
        .AddCallbackApproval(approve)
        .AddHashChainedAudit(openAuditStream)
        .AddTokenBucket()
        .AddCircuitBreaker()
        .AddLockoutGuard())
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists());
```

**The test support of `NetTiller.Testing`.** `UseReplayProtocol` (key `replay`) and `UseFakeDeviceProtocol` (key `fake`)
are session protocols that stand in for a device on any platform that accepts `TransportAuthenticated`: no user name, no
secret, no file channel and no connection without a shell (nominal default port 22). The replay protocol answers from the
`ReplayRecordings` of the container, the fake from an `InMemoryDevice` of the host in `InMemoryDevices`; both need a
`ManualTimeProvider` as the `TimeProvider` of the container and refuse a connection otherwise. `AddRecording()` puts a
recording transport in front of every transport of the domain and writes under `SessionLogDirectory/recordings` (a
connection is refused without a directory, or with `RedactCommandOutput`); `AddFaultInjection(faults)` puts a
fault-injecting one there and needs the manual clock. With `AddRecording().AddFaultInjection(faults)` the recording holds the
faulted conversation; in the other order, the device as it was. Both decorators replace the session factory registration of
the domain in place by one that runs the original against a view with wrapped transport factories, whichever came first,
the decorator or the protocol. A `UseSessionFactory<T>()` called later replaces them, a session factory registered earlier
by type or instance is a problem, and a keyed domain whose factory does not take the transport factories of the domain
(it shares a factory of the default domain) fails with an `InvalidOperationException` when the factory is resolved
([section 13](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#13-testing)).

A package needs nothing of the core outside these rows and the [public types](#the-feature-model) above. What a seam does
not do, and what is absent, is in [section 15.7](15-known-limitations.md#157-extension-seams-and-absent-features).

#### A host, end to end

A host takes the packages whose verbs it calls (here `NetTiller.Core`, `NetTiller.Drivers`, `NetTiller.Protocol.Ssh`,
`NetTiller.Protocol.Telnet`, `NetTiller.Templates.TextExtract` and `NetTiller.Health`); the web sample
[`samples/Web/NetTiller`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/samples/Web/NetTiller/README.md) is a complete host with the same driver, SSH, template and
health verbs (both of its credential domains use SSH; it adds no Telnet package). `AddContosoAuditSink` and
`RedisLeaseCoordinator` below stand for a verb of a package and a coordinator of the host.

```csharp
services.AddNetTiller("NetTiller", validateOptionsOnStart: true)
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers())                  // the vendor drivers; without it only generic exists
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)              // exclusive for the domain: replaces a selected Telnet
    .UseTextExtractTemplates(templates => templates.AddDefaultTemplates())     // the template engine and the vendor template packs
    .ConfigureObservability(observability => observability.AddHealthChecks())  // NetTiller.Health (section 10.6)
    .ConfigureGovernance(governance => governance.AddContosoAuditSink())       // a verb of a package on a scope, run at once
    .UseLeaseCoordinator<RedisLeaseCoordinator>();                             // an exclusive seam of the whole container

// A second, keyed domain for the Telnet devices: a domain has one session protocol.
services.AddNetTiller("NetTiller:Legacy", serviceKey: "legacy", validateOptionsOnStart: true)
    .UseTelnetProtocol("NetTiller:Legacy:Telnet");

FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
foreach (FeatureRecord feature in catalog.Effective)
{
    Console.WriteLine($"{feature.Seam} {feature.Key} {feature.Scope} {feature.Domain ?? "-"} {feature.Owner}");
}

bool sshInDefaultDomain = catalog.Has(FeatureSeams.SESSION_PROTOCOL, SshOptions.PROTOCOL_KEY);   // domain: null is the default domain
```

`UseSshProtocol().UseTelnetProtocol()` on one builder leaves Telnet only and records `Replaced` (information). A mixed
SSH and Telnet fleet uses one keyed credential domain for each protocol, as above, and the caller resolves the client of
the domain that serves the device. Leaving a verb out disables its feature: a domain that never calls `UseTelnetProtocol`
never reaches a device over Telnet (which also stays off until `TelnetOptions.Allow` is set), and a host that never calls
`AddFeatureHealthCheck<T>` has no feature health check. The one exception is a default group of `NetTiller.Core`, which is
in force until `RemoveDefaults()` or its own remove verb takes it out ([default groups](#default-groups)). The health
checks also have to be added to the health check service of the host ([section 10.6](10-telemetry-and-logging.md#106-health-checks)).

**Capability providers** are unkeyed singletons shared by every domain; a provider tells alternatives apart by the
transport of the lease it is asked about, returns `null` when it does not apply, and must be safe for concurrent
calls. A lease takes the registered providers in registration order and keeps the first value for its lifetime (a
`null` answer is kept too, so a declined facility is asked once). A provider that throws, or whose creation fails,
surfaces to the requester as a `NetTillerException` with fixed text and the classification of the first NetTiller
failure in the chain; an `OperationCanceledException` of the caller's token passes through; a provider that asks,
directly or through others, for the facility it is providing gets an `InvalidOperationException`. A facility that
implements `IAsyncDisposable` or `IDisposable` is disposed when the lease ends, newest first, each within
`SessionCloseTimeout`. How a caller gets a facility is described in
[section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities).

**Device types, protocol keys and platforms.** A device type names a platform and never a protocol. `AddNetTiller` alone
registers the `generic` platform (the keys `generic`, `generic_termserver` and `terminal_server`);
`AddDefaultDrivers()` brings the registry to 21 keys, the names and aliases of 14 platforms (24 and 16 with the
experimental drivers added). No key carries a protocol: a
name with an `_ssh` or `_telnet` suffix is an unsupported device type in every lookup.

A **protocol key** is the `Key` of the `TransportDescriptor` of a protocol: a string of 1 to 32 lower-case ASCII
letters, digits or hyphens that starts with a letter (no underscore; the refusal never quotes the value). The first-party
protocol packages publish theirs as constants, `SshOptions.PROTOCOL_KEY` (`ssh`) and `TelnetOptions.PROTOCOL_KEY`
(`telnet`). The protocol of a call comes from its credential domain, which registered a descriptor when it selected the
protocol.

A platform accepts a protocol by the way the protocol logs in, not by its name. The descriptor states its
`TransportLoginStyle` (`Login`), and the platform lists the styles it accepts in `PlatformDescriptor.AcceptedLogins`
(default: `TransportAuthenticated` only). Every shipped platform accepts `TransportAuthenticated`. `generic`,
`cisco_ios`, `cisco_xr`, `cisco_nxos`, `arista_eos`, `huawei`, `juniper_junos` and `paloalto_panos` also accept
`InBandDialog` (14 of the 24 keys, aliases included); the others, `huawei_vrpv8` and `cisco_asa` among them, do not.
`cisco_ios` therefore connects over SSH in a domain that selected `UseSshProtocol` and over Telnet in a domain that
selected `UseTelnetProtocol`, and a protocol that a package adds and that authenticates while it connects is accepted by
every shipped platform. A platform needs at least one style, and a platform with a login dialog
(`PlatformDescriptor.DialogLogin`) has to accept `InBandDialog`; `Validate()` reports both.

A call is refused with a `DeviceUnsupportedException` in these cases. The device type is judged before the protocol, and
the protocol before the port.

| Situation | Text |
|---|---|
| The connection options carry no driver registry (only options that a caller built by hand for `DeviceSession.CreateAsync` or a session factory; judged first) | `The connection options carry no driver registry, so the device type cannot be resolved. Set DriverRegistry to the registry that the driver configuration of the host builds.` |
| The device type is not registered (a suffixed name included) | `Unsupported device type '<type>'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.` |
| The credential domain selected no protocol | `No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.` |
| The platform does not accept the login style of the protocol of the domain | `The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.` |

The **`TransportDescriptor`** (namespace `GoldBull.NetTiller.Core.Transport`) is how a protocol package tells the core what
it is without the core knowing the protocol: a sealed record with these members, validated when they are set. A violation
throws an `ArgumentException` (`DefaultPort` and `Login` throw its subclass `ArgumentOutOfRangeException`) with a fixed
text that never repeats the value.

| Member | Meaning |
|---|---|
| `Key` (required) | The identity: the protocol key, and the name the transport factory is registered under. |
| `DefaultPort` | The port used when neither the target nor `NetTillerOptions.Port` names one: 1 to 65535, or `null` (the default) for a protocol with no default port, which then needs a port to be given. |
| `RequiresUsername` (required) | Whether a missing or blank user name is refused before a connection is opened (`DeviceAuthenticationException`). |
| `AcceptedSecrets` (required) | The kinds of secret the protocol authenticates with (`TransportSecretKinds.Password`, `PrivateKey`; `None` makes no statement and leaves the check to the factory). One of the accepted kinds has to be configured (`DeviceAuthenticationException`), and a secret of a kind that is not accepted is refused (`DeviceUnsupportedException`). |
| `Login` (required) | A `TransportLoginStyle`: `TransportAuthenticated` (1) when the transport authenticates while it connects (the session starts at an authenticated shell and runs the `LoginAsync` hook of the driver), `InBandDialog` (2) when the login is a dialog in the session (the `DialogLoginAsync` hook, bounded by the connection timeout). `Unspecified` (0, the value of `default`) and any number outside the enumeration are refused. A platform has to accept the style (`AcceptedLogins`). |
| `SupportsFileChannel`, `SupportsShelllessConnection` (both `true` by default) | Whether a connection can carry a file channel next to its shell, and whether it can be opened without a shell. A protocol that cannot is refused before anything is opened, with a fixed text. |
| `TelemetryName` (`other`) | The value of the `network.protocol.name` attribute of the telemetry: any text of the protocol key grammar. Every value is a metric series, so a package uses a constant. An operation that has no descriptor reports the transport name when it fits the grammar, else `other`. |
| `SkipsConfigPreflight` (`false`) | Whether a configuration read goes straight to the transport, because the checks that look up the configuration command of the platform do not apply. |

The first-party descriptors: SSH has default port 22, requires a user name, accepts a password or a private key, is
`TransportAuthenticated`, carries a file channel and a connection without a shell, and reports `ssh`. Telnet has default
port 23, requires no user name, accepts a password only, is an `InBandDialog`, carries neither a file channel nor a
connection without a shell, skips the configuration pre-flight, and reports `telnet`. The core reads the descriptor of
the active protocol for the port, the credential rules, the file-transfer refusal, the login, the pre-flight and the
telemetry tag. The replay and fake protocols of `NetTiller.Testing` are described under [the seams](#the-seams).

`ISecretsContributor` (`IEnumerable<string?> GetSecrets()`) is the other half of the contract. A layer above the core that
returns text (the workflow steps and the Durable Task activities) scrubs the secrets of the options of the domain, and
asks the contributors of its own credential domain for the secrets a protocol holds, so it needs no reference to the
protocol package: the SSH package contributes the password, private key and key passphrase of the jump host, Telnet
contributes nothing. The verb that selects a protocol registers its contributor for the domain (unkeyed in the default
domain, keyed in a keyed one), and selecting another protocol removes the contributors of the domain together with the
factory and the descriptor. An implementation is registered as a singleton, so it is thread-safe; it returns whole, raw
values (a multi-line key as one string), reads the current values on every call, and never logs them. A layer calls it
when it creates the object that runs an operation (the step or activity executor), not at registration, and an exception
of `GetSecrets` reaches the caller.

A package that adds a protocol:

- selects the factory with a verb of its own that calls `UseCustomProtocol(owner, descriptor, factory)`, which records
  the selection on the session-protocol seam, and registers an `ISecretsContributor` for the domain when the protocol
  holds secrets that the layers above must scrub (after the call, because the call removes the contributors the domain
  had). A protocol whose default port the host can configure uses the overload that takes a function of the service
  provider for `int? defaultPort`: it runs once, when the descriptor is first resolved, and a returned `null` keeps the
  port of the descriptor;
- needs nothing from the platforms when it is `TransportAuthenticated`; an `InBandDialog` protocol reaches the platforms
  that accept the dialog, and a platform of the package's own states its styles in `AcceptedLogins` and is added with
  `drivers.Add(owner, new DriverDefinition(...))` ([section 14](14-adding-a-platform.md#14-adding-a-driver)).

Selecting a protocol with `UseCustomProtocol` is the consent of the host to use it: no option gates it and no name is
filtered, the factory is registered under the key of the descriptor, and a host can replace a first-party transport (a
test double, a hardened build) by selecting its own under the same key. A connection whose protocol key has no registered
factory (options built by hand) fails with `No transport is registered for the requested session protocol in this
credential domain. Select its session protocol with the matching Use...Protocol verb on the NetTiller builder.`

The core treats every protocol by its descriptor alone: the port is the one of the target or the options, else
`DefaultPort`, and a call that none of them gives a port is refused before anything is opened with the fixed message of
the port rule ([section 1.3](01-standalone-use.md#13-using-the-client)); the credentials are judged by `RequiresUsername` and
`AcceptedSecrets` (and not at all when the descriptor makes no statement: the factory validates what its protocol
needs); the session logs in as `Login` says. A file transfer is refused before anything is opened when
`SupportsFileChannel` is `false`; otherwise the connection is judged when it is open, and a connection without a file
channel ends the transfer with
`The connection to this device offers no file channel. Select a protocol that provides one with the matching Use...Protocol verb.`
unless an `IFileTransferProvider` capability provider serves the protocol (`DeviceCapabilityContext.Transport` is the
descriptor; the member is abstract, so a context of your own supplies it). A platform that is reached over such a
protocol and transfers files sets `SupportsMultipleChannels` so that the file channel rides the one connection.

**State sources.** `AddStateSource<TSource>()` and `RemoveStateSource<TSource>()` (on `IStateBuilder`) register a source
once, whichever domain adds it, and take it out; `UpdateStateSourceOrder(deviceType, names...)` replaces the order list
of a device type, so a host overrides what a package set by calling it after the package's verb (the last call for a
device type wins, whoever made it). A name that no registered source answers to is skipped when the list is used, and a
device type without a list tries every registered source in registration order; the verb reports a problem only when the
container holds no state source at all. The contract carries a name only; the records a source returns are not part of
this release.

A host reads the outcome from `StateSourceRegistry` (namespace `GoldBull.NetTiller.Core.State`), a public sealed singleton
with an internal constructor, shared by every credential domain: `All` lists the sources in registration order, one per
name, and `For(deviceType)` returns the sources of a platform in the order it prefers. `AddNetTiller` registers the
registry, empty, so it resolves before any source is registered or any preference is set, and it lists what is
registered later. When two sources share a name, ignoring case, the one registered first is used. Two sources of
*different types* under one name are also a problem, for state sources and for inventory sources alike: a host that
validates on start fails (`NetTiller feature problem on the seam '<seam>' (key '<name>'): Two different sources answer to
this name, so only the first one registered would be used. Give each source a name of its own.`). A source whose name is
not valid fails the registry with a fixed message. The registry only answers: nothing in the library calls a source.

*The key of a list.* A device type is compared ignoring case and the white space around it, and a list is found by
exactly the key it was set under, whatever the session protocol of the call is: a name with a protocol suffix is
another key, which no call looks up. Aliases are not expanded: a list set for a platform name does not apply to an alias
of that platform; list the alias too when a host needs it.

**Inventory sources.** `IDeviceInventorySource` (`Name` and `ListAsync(ct)`, an `IAsyncEnumerable<DeviceInventoryEntry>`)
lists the devices of a fleet that lives outside NetTiller. NetTiller keeps no inventory of its own, calls no source by
itself and merges nothing, so a host that wants one list from several sources enumerates them in the order it prefers.
Adapters for NetBox and Nautobot are not implemented ([section 17.6](17-design-guarantees.md#176-capabilities-not-yet-implemented)); each would
be one more implementation of the interface. The library ships two sources, one over a file and one over configuration.

- **The entry.** `DeviceInventoryEntry` is a sealed record with init-only members: `Name` and `Host` (required), `Port`,
  `DeviceType`, `CredentialDomain`, `DeviceKey` and `EnterSequence` (optional) and `Attributes`, a read-only map of free text pairs that is
  copied when it is assigned and that NetTiller never interprets. `ToTarget()` returns the `DeviceTarget` (`Name`, `Host`,
  `Port`, `DeviceType`, `DeviceKey` and `EnterSequence`, no credentials). A `DeviceTarget` has no place for a credential domain, so the
  host reads `CredentialDomain` from the entry and picks the keyed client (`null` is the default domain). An entry holds
  no password, key or token, and a source must not put one in `Attributes`. The identifying fields (name, host, type,
  domain, key) are not blank, have no white space at either end, no control character and no Unicode line or paragraph
  separator (U+2028, U+2029), so that a line break cannot forge a log line; a port is 1 to 65535 and a device key has at
  most 512 characters; `ToTarget()` refuses an entry that breaks this with an `InvalidOperationException` of fixed text,
  and the sources of the library list valid entries only. Two entries are equal when their fields and attribute pairs
  are.
- **Registering.** All on `IStateBuilder`. `AddInventorySource<TSource>()` registers a type once, whichever domain adds
  it. `AddInventorySource(source)` registers an instance, which is identified by its `Name`: two instances of one type
  (a source for each of two files) are both kept when their names differ, and a second source under a name already in
  force is not registered. `AddConfigurationInventorySource()` is below. `RemoveInventorySource<TSource>()` and
  `RemoveInventorySource(source)` take a type or an instance out. Sources are kept in registration order, and
  `InventorySourceRegistry` (`All`, `Find(name)`) is the public singleton a host reads, with the same rules as the state
  registry: `AddNetTiller` registers it, empty; it holds one source per name ignoring case, the first registered wins, and
  an invalid name fails it with a fixed message. It lists the unkeyed registrations only, so a source that the host
  registered under a service key is not one of its sources.
- **The file source.** `FileDeviceInventorySource` reads one `.json` or `.csv` file (the extension decides the format,
  ignoring case) that is confined to a root.

```csharp
// Registered once for every credential domain; the file is read again on every listing.
services.AddNetTiller(options => options.Username = "netops")
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers())
    .UseSshProtocol()
    .ConfigureState(state => state.AddInventorySource(new FileDeviceInventorySource(new DeviceInventoryFileOptions
    {
        Root = "/srv/nettiller/inventory",   // an absolute directory only trusted principals can write
        Path = "fleet.csv",                 // relative to the root (or absolute inside it)
        Name = "fleet",                     // 1 to 64 letters, digits, '.', '-', '_'; default "file"
    })));

InventorySourceRegistry inventory = provider.GetRequiredService<InventorySourceRegistry>();
foreach (IDeviceInventorySource source in inventory.All)
{
    await foreach (DeviceInventoryEntry entry in source.ListAsync(ct))
    {
        INetTillerClient client = entry.CredentialDomain is null
            ? provider.GetRequiredService<INetTillerClient>()
            : provider.GetRequiredKeyedService<INetTillerClient>(entry.CredentialDomain);
        await client.TestConnectionAsync(entry.ToTarget(), ct);
    }
}
```

*Format.* Both file formats carry the fields of the entry and nothing else, and a member or column that is not part of the
format is refused (so a `password` put in a file by mistake is an error, never a value that is quietly ignored). The member or column
`enterSequence` holds the Enter key of the device, as characters or as `CR`, `LF` or `CRLF` ([Enter sequence](03-options.md#enter-sequence));
an entry whose value is not valid is not valid either.

```json
[
  { "name": "edge-1", "host": "10.0.0.1", "port": 22, "deviceType": "cisco_ios", "credentialDomain": "lab",
    "deviceKey": "cmdb-1042", "attributes": { "site": "ams", "role": "edge" } },
  { "name": "edge-2", "host": "edge-2.example.net" }
]
```

```csv
name,host,port,deviceType,credentialDomain,deviceKey,attributes.site,attributes.role
edge-1,10.0.0.1,22,cisco_ios,lab,cmdb-1042,ams,edge
edge-2,edge-2.example.net,,,,,,
"edge, 3","10.0.0.3",,,,,"line 1
line 2",
```

- **JSON** is an array of objects, read with `JsonDocument` (no serializer and no reflection). Member names are matched
  ignoring case, a `null` optional member is a missing one, `port` is a whole number, `attributes` is an object whose
  values are strings. Comments, trailing commas, a repeated member (also in another letter case: `host` and `HOST`, or
  `attributes` twice) and nesting beyond the array, an entry and its attributes are refused, and so is a string, a
  member name or an attribute name with an escaped surrogate that has no partner (`\ud800` alone), all as invalid
  JSON.
- **CSV** follows RFC 4180: a record ends at CRLF, LF or CR, a quoted field may hold commas, line breaks and a doubled
  quote, a quote inside an unquoted field or text after a closing quote is refused, and spaces are part of the field. The
  header row names the columns, ignoring case and in any order: `name` and `host` are required, and each attribute is a
  column `attributes.<key>` (the key is case-sensitive, and it is checked when the header is read, so an over-long key
  or one with a control character is refused although every cell of its column is empty). A row with another number
  of fields than the header, a column twice and an unknown column are refused. An empty cell is a missing value, and a
  line with nothing on it is skipped. The port is digits only.
- **Empty files.** A file with nothing in it, with white space or a byte order mark only, an empty JSON array and a CSV
  file with only a header are inventories without entries, not errors. The text is strict UTF-8, with or without a byte
  order mark. Names are unique ignoring case; a repeated name refuses the file.
- **Limits.** The file is read whole into memory, so the limits bound what a listing costs. Each is an option, checked when
  the source is created.

| Option | Default | Range | A file over the limit |
|---|---|---|---|
| `MaxFileBytes` | 4 MiB | 64 bytes to 64 MiB | is not read (the size is taken from the open file, and only that many bytes are read) |
| `MaxEntries` | 10,000 | 1 to 1,000,000 | is refused |
| `MaxFieldChars` | 1,024 | 16 to 65,536 | is refused (a name, a host, an attribute key or value) |

- **Confinement.** The path goes through the guard of the local files of a file transfer ([section 6](06-file-transfer.md#6-file-transfer)):
  no `..` segment, null character, UNC or device form, and the canonical path (every symbolic link and junction
  resolved) must be strictly below the canonical root. A link that leaves the root, an absolute path outside it, a
  directory, a missing file and a file that cannot be opened are refused with the same `IOException`, which does not say
  which. The guard checks and then opens: it cannot stop another process from swapping a directory for a link in
  between, so give the root to a directory that only trusted principals can write.
- **Errors are fixed text.** The file is read and checked whole before the first entry is returned: a refusal is thrown
  from the first step of the enumeration and nothing was yielded, so a consumer never holds half an inventory. No message
  quotes the file, a path, a member name or a value, and no exception keeps an inner exception that could. A read that
  fails after the file was opened (a network share that drops, a named pipe in the root, which has no length) ends in
  the same `IOException` as a file that cannot be opened. Cancellation is observed before the read, during it, and
  between entries.

| Exception | Fixed message |
|---|---|
| `IOException` | `The inventory file cannot be read. It must be a file below the inventory root that this process may open.` |
| `InvalidDataException` | `The inventory file is larger than the size limit.` |
| `InvalidDataException` | `The inventory file is not valid JSON.` / `The inventory file is not valid CSV.` |
| `InvalidDataException` | `The inventory file does not have the documented shape. Its members or columns and the types of its values are fixed.` |
| `InvalidDataException` | `An inventory entry is not valid. It needs a name and a host; no identifying field may be blank, padded with white space or hold a control character; a port is from 1 to 65535; a device key has at most 512 characters.` |
| `InvalidDataException` | `The inventory file has more entries than the limit.` / `An inventory field is longer than the limit.` |
| `InvalidDataException` | `Two inventory entries have the same name. Names are compared ignoring case.` |

**The configuration source.** `AddConfigurationInventorySource()`, or with `DeviceInventoryConfigurationOptions`
(`SectionPath`, default `NetTiller:Inventory`; `Name`, default `configuration`; `MaxEntries` and `MaxFieldChars` with the
defaults and ranges of the file source), adds a `ConfigurationDeviceInventorySource` over the `IConfiguration` of the
container. It is opt-in, and `RemoveInventorySource` does not take it out; a host that wants that creates the source
itself and registers the instance.

- **Shape.** The section is an array: its children are the entries, under the keys `0`, `1`, `2`. An entry has the
  members of `DeviceInventoryEntry` and nothing else, matched ignoring case; `Name` and `Host` are required, `Port` is
  digits only, `Attributes` is a section of text pairs, and a member that holds no value is not there. A missing or empty
  section is an inventory without entries. As an environment variable a member is `NetTiller__Inventory__0__Name`.
- **No secrets.** A member that is not part of the format (a `Password`, a `Token`) refuses the whole inventory, and its
  value is never read. `Attributes` are free text that the source does not look into, so they must not hold a secret
  either. Credentials come from the credential provider or the options of the credential domain.
- **Reading and errors.** The section is read again on every call, so a reload is seen, and a listing is checked whole
  and taken as one snapshot before the first entry is returned. A reload that lands while the section is being read can
  give one listing that mixes old and new values. The entries are judged by the rules of the file source, and every
  refusal is an `InvalidDataException` with the fixed texts above (they speak of an inventory file whatever the source).
- **Raw configuration.** The source reads `IConfiguration` itself instead of bound options, because it needs the live
  section on every call and has to refuse the members that a binder would ignore.

**Configuration rules and sinks.** The line rules of configuration snapshots (`AddVolatileLineRule`,
`AddSecretLineRule`, `AddStatefulSecretLineRule`, `AddFamilyVolatileLineRule`, their removals, `AddConfigFamilyName` and
`AddConfigFamilyPrefix`, on `IConfigRulesBuilder`) are described in [section 5](05-configuration-utilities.md#5-configuration-utilities); the
transcript sinks in [section 10.5](10-telemetry-and-logging.md#105-session-transcripts) and the audit sinks in
[section 10.7](10-telemetry-and-logging.md#107-audit-events). Their registration and sharing rules are rows of [the seams](#the-seams).

**Platform extensions.** A package that builds a use case on NetTiller (a flow, a policy) needs data about a platform
that Core cannot interpret. It defines a sealed, immutable record that implements `IPlatformExtension` (`Key` and
`Validate(path, violations)`) and puts it on the platform; Core carries, validates and merges it and never reads what
it means. A reader asks for the type it knows with `descriptor.TryGetExtension<T>(key, out T? extension)`, a type
test that needs no reflection (a missing key, a `null` value and another type all answer `false`). The rules:

- **Key.** `[a-z][a-z0-9._-]{0,63}`: a lower-case letter, then at most 63 lower-case letters, digits, `.`, `-` and
  `_`. A package of this repository uses an undotted key; a third party prefixes its own name
  (`contoso.change-window`), so two packages never collide.
- **Validation.** `PlatformDescriptor.Validate()` checks the entries in ordinal order of the keys, after the detection
  signatures and before the agreement between the parts. A key that is not valid is reported by its position
  (`Extensions[0]`, the key is never quoted) and its value is not judged; a `null` value, and a value whose `Key` is
  not the key it is held under, are reported at `Extensions[<key>]`; then the extension validates itself under that
  path, so a bad member reads as `Extensions[<key>].Member[0]`. The `DeviceDriver` constructor throws an
  `ArgumentException` that lists the paths, so a driver with a bad extension fails when it is built. An extension's
  `Validate` is pure, uses fixed text, never quotes a value and never throws.
- **On the descriptor.** The dictionary is copied when it is assigned (a frozen dictionary that compares keys by exact
  text; `null` is empty), so the one a creator keeps cannot change a descriptor. `descriptor.WithExtension(extension)`
  returns a copy that holds one more entry or replaces the entry of the same key. A `with` expression shares the
  dictionary, so a derived descriptor inherits its extensions; one that must not assigns `Extensions` itself.
- **Attached from outside.** A package that does not own the descriptor attaches to a platform of the registry, by its
  name or an alias of its descriptor (letter case and surrounding white space do not matter). A host calls `AddPlatformExtension(platform,
  extension)`, `UpdatePlatformExtension(platform, extension)` and `RemovePlatformExtension(platform, key)` on the drivers
  scope; a package verb calls `DriverOperations.AddExtension(builder, owner, platform, extension)`, `UpdateExtension` and
  `RemoveExtension`, which record under the owner of the package. The feature key of the platform-data seam is
  `extension.<platform>.<extension key>`. A platform that another package registers before or after the call works too.
- **Add, update and remove.** For one platform and key, an add attaches when nothing holds the key; values that are the
  same instance or `Equals` are one value, and adding it again changes nothing. A different value under a key that an
  attachment holds, or any value (an equal one too) under a key that the description of the platform holds, is a problem
  of the feature log and nothing changes. An update replaces an attachment or the entry of the description (a problem when
  nothing holds the key); a removal takes out an attachment or hides the entry of the description (information when there
  is nothing to remove). A verb that is called from the builder of each credential domain attaches the same data more
  than once: a record that holds a list must therefore override `Equals` and `GetHashCode` to compare the list by content,
  because the equality a record generates compares a list by reference.
- **Attach if present.** `DriverOperations.AddExtension(builder, owner, platform, extension, attachIfPresent: true)` is
  for a package that supplies data for platforms it cannot know to be there. The extension reaches the registry only when
  a driver of the container answers to the platform name or an alias (one added with `AddAlias` included) when the
  registry is built, so the order of the calls does not matter, and one that no driver takes is left out without a
  problem. An update keeps the option, and an equal add without it makes the entry strict. Without the option, which is
  what `AddPlatformExtension` does, an extension that no driver takes stays a problem.
- **Eager checks.** The arguments are checked at the call, so the failing stack is the verb of the package:
  `null` arguments, a platform that is not a platform name (trimmed and lower-cased: letters, digits and underscores,
  starting with a letter), a key that breaks the grammar, and an extension whose `Validate` reports a problem (the message
  lists every path). The messages are fixed text and never quote the platform; the key is quoted only inside the
  `Extensions[key]` path of the message about an extension that is not valid, after the key has passed the grammar of a
  key.
- **Name-based, lazy application.** An attachment is applied when a descriptor is read; nothing is stored in a driver
  registration. An extension goes with its platform, so a driver that is removed and added again starts without one.
  Every key of a platform answers the same merged descriptor, `DeviceDriverRegistry.Default` never sees an attachment,
  `DeviceDriverRegistry.TryGetPlatform` returns the merged descriptor, and a driver that `Resolve` creates reports its own
  descriptor without them. An attachment that is in force wins over the entry the descriptor holds under the same key.
- **Order.** The verbs of the drivers scope and the `ConfigureDrivers` callbacks apply in call order.
- **Conflicts.** `DeviceDriverRegistry.VerifyExtensions()` returns a fixed message per problem: an attachment to a
  platform no driver is registered under; an attachment to a key whose driver describes another platform (the message
  names the platform to attach to; a strict attachment under an alias added with `AddAlias` is such a case); and two
  different values that reach one key of a platform under different names, for example an alias used before the driver
  was added and the platform name (the last one is used meanwhile). The validation of `NetTillerOptions` reports them
  through the same channel as the problems of the feature log: `ValidateOnStart` fails the start of the host, otherwise
  the first use of the client throws an `OptionsValidationException`. The problem that an add with another value records
  is settled with `UpdatePlatformExtension`.
- **Keyed domains.** The registry is one for the container, so an attachment from a keyed builder is seen by every
  credential domain, exactly like a driver added there. The same data from two domains is no conflict.
- **A registry the application registered.** It is used as it is and the verbs of the drivers scope are not applied to it.
  An operation would be lost without a trace, so the validation of the options fails with `N driver operation(s) were
  recorded, but the DeviceDriverRegistry in this container was registered by the application and is used as it is, so none
  of them applies. Remove that registration, or build that registry with the same drivers.` The extensions of such a
  registry are verified like any other.
- **Compatibility.** A package that calls an extension verb against an older `NetTiller.Core` fails when it binds the
  method; the version range of its package reference is the guard.

#### A third-party package: the sample

[`samples/NetTiller.Sample`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/samples/NetTiller.Sample/NetTiller.Sample.csproj)
is a set of verbs written the way a package outside this repository writes them, to prove that the public surface of the
product is enough for the seams it shows and to show the shape. It references `NetTiller.Core`, `NetTiller.Profiles` and
`NetTiller.Templates.TextExtract` (the core and the two packages whose seams it uses) and nothing else, declares no package
(the architecture suite pins both), grants no `InternalsVisibleTo`, and is a library that is not packed. It adds a
transport named `sample` that connects to an in-memory `LoopbackDevice` (no socket) and a platform `loopback`, so its
device type is `loopback`. The platform lists no protocol: it accepts the login style of the transport
(`TransportAuthenticated`, the default of `AcceptedLogins`). The descriptor of the transport declares no default port, so
a request still needs a port from 1 to 65535 (a call without one is refused with the fixed text of the port rule), and
the sample is shaped like a TCP service and not like a serial line. The samples that add workflow steps and Durable Task
activities on top of it are described in [section 18](18-satellite-authoring.md#18-satellite-authoring-guide).

Every record that a verb of the sample writes itself carries one owner, `SampleNames.OWNER` (`GoldBull.NetTiller.Sample`,
the full name of the assembly; a test compares it with the assembly name). The records of the secret decoders, of the
write gate and of the connection guard are written by the verbs of the core that those verbs call, so they carry the
owner of the core (`GoldBull.NetTiller.Core`) and a key made of the kind of the item and the name of its type
(`session-write-gate.LoopbackWriteGate`, `connection-guard.LoopbackConnectionGuard`, on the `governance` seam). The verbs
sit on the root builder (`SampleBuilderExtensions`) and on two scope builders (`SampleScopeBuilderExtensions`), and
`AddSample(...)` does nothing but call the others, in this order: the protocol, the driver, the templates, the
configuration rules, the transcript sink, the governance verbs (audit sink, approval hook, command policy, write gate,
connection guard), the inventory source and the decoders. A host that wants part of the sample calls the verbs it wants:

| Verb | Registers | Seam of the table |
|---|---|---|
| `UseSampleProtocol(device)` | `UseCustomProtocol(OWNER, SampleTransportFactory.Descriptor, new SampleTransportFactory(device))`. The descriptor needs no user name and no secret (the loopback device has no login), authenticates in the transport, keeps the defaults of carrying a file channel and a connection without a shell, declares no default port and reports `other` to the telemetry. A domain has one session protocol, so a second call, for example with another device, replaces the first and the catalog shows the replacement as information. | Session protocol |
| `AddSampleDriver()` | In one `ConfigureDrivers` callback: `Add(OWNER, new DriverDefinition("Sample", SamplePlatform.Descriptor, factory))` and `AddFileTransferCommandSet(new LoopbackFileTransferCommandSet())`. The descriptor of the platform names the command set (`FileTransferPlatform = "loopback"`), names the command that shows the configuration (`Retrieval`) and carries a `PortStateProfile` that it attaches with `WithExtension`, because the sample owns the descriptor; a package that adds a profile to a platform it does not own calls `AddPortStateProfile`. | Driver, file-transfer command set, platform extension |
| `AddSampleTemplates()` | `AddTemplateProvider(provider)` for `show version`: a `TemplateLibrary` built from a catalog and a template held in strings. The host must also call `UseTextExtractTemplates`, which no verb of the sample calls, because a later call replaces the sources of an earlier one; without it the options validation fails and says that the template engine is required. | Template provider |
| `AddSampleConfigRules()` | `AddVolatileLineRule(...)` for the clock comment the loopback device prints, limited to the device type `loopback` (a rule without a device type would change the hash of every platform of the host), and `AddSecretLineRule(...)` for the token line, whose pattern names the loopback device because secret rules apply to every device type. | Configuration line rules |
| `AddSampleInventorySource()` | `AddInventorySource<LoopbackInventorySource>()`, which lists the one loopback device. | Inventory source |
| `AddSampleEnvironmentSecrets(decoder)`, `AddSampleFileSecrets(decoder)` | `AddSecretDecoder(decoder)` for an `EnvironmentSecretDecoder` (`env`) always, and for a `FileSecretDecoder` (`file`) only when the host gives one: what a decoder may read is the host's decision, so there is no default directory. The decoders are registered as instances, so the same instances given to a second credential domain are registered again by reference and under that domain's key, and no domain holds two decoders for a scheme. The environment is read through the `Func<string, string?>` that the constructor of the decoder takes (the environment of the process by default) so that a test never touches the real one. | Secret decoder |
| `AddSampleTranscriptSink(sink)` on `IObservabilityBuilder` | A `RecordingTranscriptSink` that keeps the sessions in memory. A sink of the default builder is shared by every domain, one of a keyed builder serves that domain only. | Transcript sink |
| `AddSampleAuditSink(sink)` on `IGovernanceBuilder` | A `RecordingAuditSink`. | Audit sink |
| `AddSampleApprovalHook(hook)` on `IGovernanceBuilder` | A `RecordingApprovalHook` that allows everything and records the kinds it was asked about. | Approval hook |
| `AddSampleCommandPolicy()` on `IGovernanceBuilder` | A policy that refuses the command the loopback device does not support (`reload`) before anything is sent. | Command policy |
| `AddSampleWriteGate()` on `IGovernanceBuilder` | `AddSessionWriteGate<LoopbackWriteGate>()`. The gate refuses the text of a dangerous command (`reload`, `erase`, `format`, `delete` and `write erase`, by the first word of a line, ignoring case) on every session of every credential domain, so it also covers what the policy cannot: the commands a caller sends on a session it holds. It answers with the reason code `sample.dangerous-command` and never with the text. | Session write gate |
| `AddSampleConnectionGuard()` on `IGovernanceBuilder` | `AddConnectionGuard<LoopbackConnectionGuard>()`. The guard counts, for each device and credential domain, the attempts that ended with a refusal of the credentials by the device (`IsDeviceRefusal`), for the credentials the attempts used (their fingerprint); after three in a row it refuses further attempts as locked out (`sample.too-many-refusals`, `ConnectionRefusal.LockedOut`). A connection clears the count of its credentials; other credentials have a count of their own, so they are not locked and the lock of the old ones stays; `Reset(identity, credentialDomain)` clears every count of a device by hand. It keeps no clock, so a guard for production adds a cooldown. | Connection guard |

A template provider has no seam of its own yet, so `AddSampleTemplates` records on `structured-parser`, the seam whose
chain the templates feed, under the key `SampleNames.TEMPLATES_KEY`; a host that reads the catalog finds the provider
there.

A verb claims its item once (calling it again changes nothing and records nothing) and records itself with the public
helper `RecordFeature`, except the verbs that call a verb of the core, which records the item itself: the secret
decoders, the write gate and the connection guard. A new package can instead write its verbs on `FeatureOperations` with
an owner of its own, which decides what a call means and writes the record and the finding
([Builders and scopes](#builders-and-scopes)). An item of the whole container that is added from the builder of a
credential domain applies to every domain and says so as information. The sinks and the hook are passed in and owned by
the caller (`AddSample` creates new ones when none is given), the way `Device` is, so that a test reads back what the
client did; the gate and the guard take no argument and are registered by their type, so they are one item of the
container however many domains call the verb. The sample supplies no lease coordinator (it replaces the one of the whole
container, which is for the host to choose), no state source (the contract carries a name and nothing reads more), no
capability provider, and no operation filter, credential provider or parser, which would repeat what the rows above show.

| Piece | What it shows |
|---|---|
| `SampleBuilderExtensions`, `SampleScopeBuilderExtensions`, `SampleNames` | The verbs listed above and the constants (the owner, the device type, the keys of the items). A host calls `AddSample(...)` or the verbs one by one, and calls `UseTextExtractTemplates`. |
| `SampleTransportFactory` | An `IDeviceTransportFactory`, with the `TransportDescriptor` of the sample transport (`Descriptor`), that refuses, before it connects, what the transport cannot serve: a connection without a shell (`DeviceUnsupportedException`) and an invalid request such as a port outside 1 to 65535 (`ArgumentException`), both with fixed text that quotes no value. |
| `SampleTransport` | An `IDeviceTransport` and `IAbortableTransport` built on the public primitives: a `TransportInbox` for the bounded, ordered text, a `BoundedCloser` that runs a `DisposalSequence` to release the connection for at most the close limit, a write gate, a `DeviceConnectionException` for a write after a close, and a `DisposeAsync` that every caller shares. |
| `SampleDriver`, `SamplePlatform` | A platform description (a prompt that ends in `#`, `>`, `$` or `%`, no modes, no setup, `exit` to log out, the retrieval command, the name of the command set and the port-state profile) and a driver that overrides `PrepareAsync` to show how a driver in another assembly uses `RunSetupAsync` and `RequireComplete`. |
| `LoopbackFileTransferCommandSet` | The smallest `FileTransferCommandSet`: one file system, `mem:`, and a rule that no path climbs out of it. It judges a request before anything is opened; it moves no bytes, because the loopback transport provides no file channel. |
| `LoopbackTemplates` | An `ITextExtractTemplateProvider` that delegates to a `TemplateLibrary` held in memory. |
| `RecordingTranscriptSink`, `RecordedTranscript`, `RecordingAuditSink`, `RecordingApprovalHook` | The smallest implementations of the three contracts, public so that a test reads them. |
| `LoopbackWriteGate` | An `ISessionWriteGate` over a list of dangerous commands. It keeps no state, answers at once, reads each line of each pending write (a raw write can hold several), and refuses with a fixed reason code. A gate judges text and is not authorization: a device accepts abbreviations that a list of written forms does not hold. |
| `LoopbackConnectionGuard` | An `IConnectionGuard` that locks a device out after repeated refusals of the same credentials by the device. State is a table guarded by a lock, bounded at 1024 entries (past that a refusal is not counted, which is the guard failing open rather than growing without limit); the calls never wait. |
| `LoopbackInventorySource` | An `IDeviceInventorySource` with one entry. |
| `EnvironmentSecretDecoder`, `FileSecretDecoder` | Two `ISecretDecoder`s, samples and not a recommendation: what a decoder may read is the host's decision. The first reads the variables whose name starts with a prefix, the second the files of one directory by name ([Secret references](01-standalone-use.md#secret-references)). Both are sealed and thread-safe, keep no value, and never put a reference or a value in a log or an exception message. `FileSecretDecoder` refuses a symbolic link with a check of the link (`FileSystemInfo.LinkTarget`) that a link swapped in between the check and the read defeats; a host that cannot accept that reads files another way. |
| `LoopbackDevice` | The device: a shell that echoes each line, prints the output scripted with `Respond(command, output)` and the prompt, and ends the connection on `exit`; or, made with a `null` prompt, a raw wire driven with `Send`, `Close`, `Drop` and `StopReading` (a device that stops reading fills a window of `WINDOW_WRITES` writes, after which the next write waits). `Commands`, `Received` and `OpenConnections` let a test see what the transport did. |

```csharp
LoopbackDevice device = new();
device.Respond("show version", "Loopback OS 1.0\nUptime: 3 days");

services.AddNetTiller()
    .UseTextExtractTemplates(static _ => { })   // the template engine the provider of the sample joins: the host's call
    .AddSample(device);                          // selecting the sample protocol is the consent to use it

CommandResult result = await client.SendCommandAsync(
    new DeviceTarget("loopback.example.com", Port: 4000, DeviceType: SampleNames.DEVICE_TYPE), "show version",
    new CommandOptions { ParseOutput = true });          // result.Parsed: version = "1.0", uptime = "3 days"
```

The tests are [`NetTiller.Sample.Tests`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/test/nettiller/Samples/NetTiller.Sample.Tests/NetTiller.Sample.Tests.csproj),
which references the sample and `NetTiller.TestKit` only, and has two halves.

- **The contract suites.** `SampleTransportContractTests` derives the transport contract
  ([section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)) and runs every scenario; none is
  skipped, because the harness clears no capability. `SampleFeatureVerbContractTests` runs feature-verb scenarios by name
  ([below](#checking-a-feature-verb)) against the protocol verb, the governance verbs, the transcript sink and the
  inventory source, the scenarios of the container seams (the actor provider of the core, the write gate and the guard)
  and the scope-opener scenario; the scenario about `Update` is not run, because the sample offers no such verb, and the
  log-block scenario is not applicable. `SampleTranscriptSinkContractTests` derives the transcript sink contract for
  `RecordingTranscriptSink` (the failing store is skipped, which memory cannot have), `SampleWriteGateContractTests` the
  write gate contract for `LoopbackWriteGate` ([section 4.11](04c-sessions-and-governance.md#411-the-session-write-gate); the gate has nothing that can
  fail, so that scenario is skipped), and `SampleConnectionGuardContractTests` the connection guard contract for
  `LoopbackConnectionGuard` ([section 4.12](04c-sessions-and-governance.md#412-the-connection-guard)). `SampleSeamContractTests` runs the suites of the
  audit sink, approval hook, command policy, secret decoders and inventory source.
- **The effect of every seam, through the client or the registry a host reads.** `SampleDriverSeamTests` (the port-state
  profile, the command set, a transfer refused before anything is opened and one that ends at the transport, the
  retrieval command), `SampleTemplateSeamTests` (the record of `show version`, a keyed domain, and the failure of the
  client without `UseTextExtractTemplates`), `SampleConfigRuleSeamTests` (two reads that differ only in the clock line
  have one hash, the token is masked), `SampleSinkSeamTests`, `SampleGovernanceSeamTests` (the kinds the hook was asked
  about, `reload` refused by the policy before a connection, one audit event, `Denied` with the reason code
  `policy.denied`), `SampleWriteGateSeamTests`, `SampleConnectionGuardSeamTests`, `SampleInventorySeamTests` and
  `SampleSecretSeamTests` (`env` always and `file` only with a directory, a password given as `secret:env:<NAME>` or
  `secret:file:<name>` that reaches the transport factory decoded, a decoded value that the transcript never holds).
  `LoginStyleMatchingTests` shows that a shipped platform accepts a protocol the library never heard of by its login
  style, and `SampleClientEndToEndTests` runs commands through the real client with no option set. The decoders, the gate,
  the guard, the factory, the transport, the device and the verbs (`SampleVerbTests`, `SampleFeatureCatalogTests`) are
  also tested on their own.

#### Checking a feature verb

`NetTiller.Testing` holds the feature-verb contract suite, `FeatureVerbContractScenarios` (namespace
`GoldBull.NetTiller.Testing.Contracts`): framework-neutral lists of named scenarios that use no reflection and no
`InternalsVisibleTo`, so a package outside this repository runs them from the package. The test kit of the repository
adds the xunit adapter `FeatureVerbContractTests` (namespace `GoldBull.NetTiller.TestKit.Adapters`, not packaged), with one
test per scenario, named like it. A package derives a test class and gives it a harness that lists its verbs by seam;
every scenario then builds service collections of its own and reads only the public catalog (and the service collection,
for the probes of a set):

```csharp
internal sealed class ContosoFeatureVerbHarness : IFeatureVerbContractHarness
{
    public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
    [
        new()
        {
            Seam = FeatureSeams.GOVERNANCE,
            Scope = FeatureScope.Container,
            Keys = ["contoso-audit", "contoso-approval"],              // two different items the verbs accept
            Add = static (builder, key) => builder.ConfigureGovernance(scope => scope.AddContosoItem(key)),
            Remove = static (builder, key) => builder.ConfigureGovernance(scope => scope.RemoveContosoItem(key)),
            Update = static (builder, key) => builder.ConfigureGovernance(scope => scope.UpdateContosoItem(key)),
        },
    ];

    public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

    public FeatureCatalog ReadCatalog(IServiceCollection services) => services.BuildServiceProvider().GetRequiredService<FeatureCatalog>();
}

public sealed class ContosoFeatureVerbContractTests : FeatureVerbContractTests
{
    protected override IFeatureVerbContractHarness CreateHarness() => new ContosoFeatureVerbHarness();
}
```

A package outside this repository has no adapter: it writes one test per scenario that calls
`FeatureVerbContractScenarios.Find(name).RunAsync(harness, cancellationToken)` and treats a
`ContractNotApplicableException` as skipped.

A `FeatureVerbSet` names the seam, the scope of the records (`Domain` or `Container`), at least two keys, and the verbs
the package supplies on that seam. A delegate takes the root builder and a key, so it opens the scope builder where the
verb lives; a verb left `null` is not tested.

| Member | Meaning |
|---|---|
| `Seam`, `Scope`, `Keys` (required) | The seam id, the scope of every record, and the keys of two different items. |
| `Use`, `Add`, `Remove`, `Update` | The verbs. `Use` belongs to an exclusive seam, `Add` and `Remove` to a keyed, multiple or ordered one (the suite checks the kind of the seam); `Update` changes an item in force. |
| `Owns` | A probe of the service collection (services, key, domain). With it the suite also checks what a verb registers and drops; without it, the catalog only. |
| `AddOverload`, `Owner` | The second route of `Add` (for example the instance overload) and the owner that every record and finding of the set carries. Optional. |
| `Configure` | The call that opens the scope builder of the seam with a callback that does nothing. Optional. |
| `LogBlock`, `LogEventIds` | The block of log event ids that the package reserves and the ids of its log methods. Optional. |

The adapter runs the six scenarios of `FeatureVerbContractScenarios.All`:

| Scenario | What it checks |
|---|---|
| `Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned` | A second selection replaces the first: only the new one is in force, the history keeps both, and (with `Owns`) the registrations of the first are gone. |
| `Add_TheSameItemTwice_ChangesNothingTheSecondTime` | An item added again by the same package to the same builder changes nothing in force, adds no registration and no record. |
| `Remove_OfAnAbsentItem_RecordsInformationNotAProblem` | Removing an item that was never added leaves nothing in force and records information, not a problem. |
| `Update_OfAnAbsentItem_RecordsAProblem` | Updating an item that was never added puts nothing in force and records a problem, because a verb that was called must not do nothing without saying so. |
| `Use_InTwoKeyedDomains_LeavesEachDomainsSelectionAlone` | A selection in one credential domain does not displace the selection of another, and a second selection in a domain replaces only that domain's. |
| `ContainerVerb_FromAKeyedBuilder_RecordsInformation` | A verb of the whole container called on the builder of a credential domain records information ("applies to every domain") and its effect is in force. |

The class is partial and has further lists that the adapter does not run. A test class runs them by name with
`FeatureVerbContractScenarios.Find`, which searches every list:

| List | Scenarios | For sets that |
|---|---|---|
| `ContainerSeams` | `Use_OnAnExclusiveSeamOfTheContainer_FromTheSameBuilder_ReplacesAndRecordsInformation`, `Use_OnAnExclusiveSeamOfTheContainer_FromAnotherBuilder_RecordsAProblem`, `Add_TheSameItemThroughItsOtherOverload_ChangesNothing`, `Add_TwoItems_AreInForceInTheOrderTheyWereAdded`, `Remove_OfAnItemInForce_DropsItsRegistrationsAndKeepsTheOthers`, `Verbs_OfASetThatNamesItsOwner_RecordThatOwnerOnEveryRecordAndFinding` | cover seams of the whole container (`AddOverload` and `Owner` for the scenarios that need them) |
| `PackageSeams` | `LogBlock_OfAPackage_IsFreeAndHoldsTheEventIdsOfThePackage` | state `LogBlock` |
| `ScopeOpeners` | `Configure_WithAnEmptyCallback_LeavesTheFeatureLogUnchanged` | state `Configure` |
| `DomainItems` | `Add_AndRemove_InOneDomain_LeaveTheDefaultAndTheOtherDomainsAlone` | have `Add` and `Remove` with the `Domain` scope |
| `TemplateVerbs` | `AddPack_TheSamePackTwice_ChangesNothingTheSecondTime`, `RemovePack_OfAnAbsentPack_RecordsInformationNotAProblem`, `UpdateTemplate_OfAnAbsentTemplate_RecordsAProblem`, `RemoveTemplate_OfAnAbsentTemplate_RecordsInformationNotAProblem` | sit on the `template-engine` seam: a set of packs (`Add` and `Remove`, the key is the pack id) or of templates (`Update` and `Remove`, the key is the platform, a dot and the template), each verb one call of the engine verb whose templates callback does the operation; run by `TemplateVerbContractTests` in the TextExtract tests |

Every scenario filters the catalog by the seam, the key and the credential domain it is about, so a package that records
features of its own does not disturb it. A scenario is applied to each verb set it fits and is not applicable (the
adapter reports it as skipped, with the reason) only when no set fits.

`NetTiller.Acme.Tests` (`test/nettiller/Acme`) stands in for an external package and is the pattern to copy: it references
only `NetTiller.Core` and `NetTiller.TestKit` (the architecture suite pins that, and the core grants it nothing), writes its
verbs on `FeatureOperations` with an owner constant of its own, runs the six scenarios of the adapter plus the container
seam and log-block scenarios, none of which may be not applicable to it, and covers each seam it can extend. The sample
and the test projects of the core, the SSH protocol, the template engine, health, resilience, in-memory leasing, the
profiles and the four governance packages also run scenarios of the contract ([section 13](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#contract-suites)).
`NetTiller.Resilience.Tests` also runs `ConnectionGuardContractTests` for its token bucket, circuit breaker and lockout
guard.
`FeatureVerbContractSuiteTests` runs the scenarios against harnesses that are broken on purpose, to prove that each one
fails when it should. The suite checks the rules that every verb shares; whether a seam does what it should is the job of
the contract suite of that seam (the last column of [the seams](#the-seams)) and of the tests of the package.

### The profiles package

`NetTiller.Profiles` is the one shared project that holds the words of the use cases built on NetTiller, so that
`NetTiller.Core` can stay generic: Core carries, validates and merges `IPlatformExtension` values and never reads what
they mean, while the typed data of a use case, the way to read it and the sugar to add it live here, in a folder and a
namespace of their own for each use case (`Port/`, namespace `GoldBull.NetTiller.Profiles.Port`). The step and activity
layers of the workflow and Durable Task products reference the package and hand the result to the workflow body or the
orchestration as plain data; a body or an orchestration references neither `NetTiller.Core` nor `NetTiller.Profiles`. The
package references `NetTiller.Core` only, declares no package, and reaches the core through its public surface alone: the
descriptor checks of `DescriptorChecks` (`Add`, `Command`, `Pattern`, `Copy`) and `DriverOperations.AddExtension` and
`UpdateExtension` under its own owner, `GoldBull.NetTiller.Profiles`. The core grants it no internals
(`CoreBoundaryTests`). The core keeps no word of a use case: `UseCaseFreeSurfaceTests` (`NetTiller.Core.Tests`) fails
when a public type or member of `NetTiller.Core` is named for the port-state profile, or when `DeviceDriver.Platform` is
public again (the registry's `TryGetPlatform` is the one public read of a platform's data).

The first use case is `Port`, the data the Port/Down flow needs about a platform:

- **`PortStateProfile`** is a sealed, immutable record that implements `IPlatformExtension` under the key
  `PortStateProfile.KEY` (`"port-state"`): the status and diagnostic commands, the lines that shut an interface down and
  bring it back, the patterns that read the output (admin down, operationally up and down, error-disabled, not found),
  the management-interface and name patterns, `RequiresExplicitAllow`, `SupportsRemediation`, `EmptyReplyIsNotFound`
  (whether a status read that prints nothing means that the device has no such interface; `false` unless the profile
  says so) and `ExceptDeviceTypes`. Lists are copied when assigned and compared by content, so equal profiles from two
  packages or two credential domains are no conflict. `Validate` reports under `Extensions[port-state]` with fixed texts
  that never quote a value.
- **Putting a profile on a platform.** A driver that owns its descriptor holds it with `descriptor.WithExtension(profile)`
  (the `DeviceDriver` constructor then validates it). A package that does not own the platform calls
  `AddPortStateProfile(platform, profile)` or `UpdatePortStateProfile(platform, profile)` from a verb on the drivers
  scope, with the same checks, order and conflict rules as a [platform extension](#a-host-end-to-end). Because an add on a
  key that the description of an already added driver holds is a problem, a host changes the profile of a vendor platform
  with `UpdatePortStateProfile`, after the driver verb (an add made before the driver verb is recorded and replaces the
  entry of the description).
- **The profiles of the vendor platforms.** Every vendor platform carries its own profile on its descriptor, in its vendor
  package; `huawei_vrpv8` derives its descriptor from `huawei` and so has the same one. The profiles package holds no
  table of them, and `generic` has none by design. With all vendor drivers, the experimental ones included, 20 of the 24 keys have a profile (the three
  of `generic` and `cisco_ioswlc` do not).
- **Reading it.** `registry.GetPortStateProfile(deviceType)` returns a `ResolvedPortStateProfile(Profile, CommitAfter,
  SharedCandidate)` or `null`. It finds the platform with `TryGetPlatform` (so an attachment counts) and takes the entry
  under `port-state`. The answer is `null` for a blank or unknown device type, a platform without the entry, an entry of
  another type, and a device type named in `ExceptDeviceTypes` (compared after trimming, ignoring case: `cisco_ioswlc`
  has no profile, `cisco_xe` has the one of `cisco_ios`). The two flags are derived from the descriptor of the platform:
  `CommitAfter` is `Commit.Model == Candidate` and `SharedCandidate` is that and `Commit.Lifetime == Shared`, so a
  profile cannot contradict the commit model. The method is named so that no instance member of `DeviceDriverRegistry`
  can shadow it.

**The rule for the next use case.** Add a folder `Profiles/<UseCase>/` with the namespace
`GoldBull.NetTiller.Profiles.<UseCase>` (and its `<Using>` in the project file and in `build/Project.props`). Give the
value type a `public const string KEY` (undotted in this repository, `owner.name` for a third party) and make it a sealed
immutable record that implements `IPlatformExtension`: init-only members, lists copied on assignment, `Equals` and
`GetHashCode` over the lists by content, a `Validate` with fixed text and member paths, no reflection, no product prefix
in a type name. Write a reader `Resolved<X>? Get<X>(this DeviceDriverRegistry, string? deviceType)` that takes the entry
under the key (another type answers `null`), checks applicability and derives what it can from the descriptor, named so
that no instance member shadows it, with an optional one-line `Add<X>` / `Update<X>` on the drivers scope. Keep no
built-in table: a vendor declares its data on its descriptor. Test it in `test/nettiller/Profiles/<UseCase>` and give it
a folder entry in `coverage-thresholds.json`. A new key, type, folder, sugar method or test project is never a reason for
a second shared project; one is justified only when the contract must be referenced by a project that may not reference
`NetTiller.Core` (a workflow or Durable Task body, an Abstractions project, the AOT smoke host, an app), when it needs a
reference the profiles package must not carry, when its release cadence or owner differs (a third party that ships its
own `IPlatformExtension` types included), when it holds interfaces for packages to implement (then a `.Abstractions`
Contract-tier project), or when it would otherwise create a project cycle.

### The standalone guarantee and the rule that enforces it

Contributor material, moved to [docs/dev/nettiller/architecture.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/architecture.md#the-standalone-guarantee-and-the-rule-that-enforces-it).

#### Package map

References point towards `NetTiller.Core`, which references no NetTiller project. What each project declares is in the
[project table](#2-projects-packages-and-layering) at the start of this section. Most names below leave out the
`NetTiller.` prefix.

```text
NetTiller.Core
  <- Profiles, Protocol.Ssh, Protocol.Telnet, Health, Resilience, Leasing.InMemory,
     the four Governance.* packages, Testing
  <- Templates.TextExtract   (also references the foundation TextExtract)
  <- ContainerLab            (also references the foundation ContainerLab)
NetTiller.Core + NetTiller.Profiles
  <- Drivers.<Vendor>        (11)
NetTiller.Core + Drivers.<Vendor>
  <- Drivers                 (the umbrella; under src/ referenced by Apps.* only)
NetTiller.Core + Profiles + Templates.TextExtract
  <- Workflow.Steps          (also NetTiller.Workflow.Abstractions and the workflow engine)
  <- DTFx.Activities         (also NetTiller.DTFx.Abstractions and the DTFx.Core project of the repository)
NetTiller.Workflow.Abstractions <- NetTiller.Workflow     (no NetTiller.Core)
NetTiller.DTFx.Abstractions     <- NetTiller.DTFx         (no NetTiller.Core)
```

#### Core boundary

Contributor material, moved to [docs/dev/nettiller/architecture.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/architecture.md#core-boundary).

#### Package weights

Each budget below is pinned by `test/architecture` (the repository's other budgets are in
[`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#package-weight-budget)).

| Project | May reference | Declared packages |
|---|---|---|
| `NetTiller.Core` | no NetTiller project | `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Options.ConfigurationExtensions`; no SSH library |
| `NetTiller.Protocol.Ssh` | `NetTiller.Core` | `SSH.NET`; it is the only NetTiller project that declares it |
| `NetTiller.Protocol.Telnet` | `NetTiller.Core` | none |
| `NetTiller.Profiles`, `NetTiller.Resilience`, `NetTiller.Leasing.InMemory`, the four `NetTiller.Governance.*` | `NetTiller.Core` only | none |
| `NetTiller.Health` | `NetTiller.Core` only | exactly `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions` |
| `NetTiller.Testing` | `NetTiller.Core` only | exactly `Microsoft.Extensions.DependencyInjection.Abstractions`; no framework reference and no test framework |
| `NetTiller.Drivers.<Vendor>` | `NetTiller.Core` (required) and `NetTiller.Profiles` | none (`VendorDriverRuleTests`) |
| `NetTiller.Drivers` | `NetTiller.Core` and vendor projects | none; under `src/` only an `Apps.*` project may reference it |
| `samples/NetTiller.Sample` | exactly `NetTiller.Core`, `NetTiller.Profiles`, `NetTiller.Templates.TextExtract` | none |

#### InternalsVisibleTo grants

Contributor material, moved to [docs/dev/nettiller/architecture.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/architecture.md#internalsvisibleto-grants).
