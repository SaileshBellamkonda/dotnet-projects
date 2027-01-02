# NetTiller — Projects and packages

## 2. Projects, packages and layering

NetTiller is a product of this repository (`src/nettiller/`): a project's tier follows from its path and name and is never
declared (`docs/dev/architecture.md#tiers`). It has 57 projects, all packable: the 54 of the table below (the four engine layers of the RESTCONF package share one row, as do the five of the NETCONF package)
and the three of the Durable Task layer. The package ID, assembly name and root namespace of a project are
`GoldBull.<project name>`; `NetTiller.Workflow.Abstractions` trims `.Abstractions` and uses the namespace
`GoldBull.NetTiller.Workflow` (its package ID stays `GoldBull.NetTiller.Workflow.Abstractions`). `NetTiller.Workflow.Abstractions` is a Contract-tier project, like the other `.Abstractions` projects of the table, and every other project of the
table is a Library-tier project. 35 of the 54 are built AOT-compatible (`IsAotCompatible=true`); `NetTiller.ContainerLab`,
the three projects of the workflow layer, the engine layers of the RESTCONF and NETCONF packages and the six engine layers of the compliance pack are not ([section 15.8](15-known-limitations.md#158-native-aot-and-trimming)).

| Project | Path under `src/nettiller` | Purpose | Depends on |
|---|---|---|---|
| `NetTiller.Core` | `Core` | The engine (descriptor-driven platforms, read engine, session state machine) with one built-in platform, `generic`, which also serves terminal servers; the client and session API; the fleet runner; the governance contracts and filters (operation filters, approval hooks, command policies with the reference policy and the actor of a call, session write gates, connection guards, audit sinks); the lease coordinator, the lease store seam and the connect retry seam; the session pool; configuration utilities; file transfer; device type detection; the structured-parser chain, the structural comparison and snapshot of parsed documents and the template engine seam; telemetry (with the secret masker and the transcript reader) and the health counters; the feature model; the standalone DI surface. No wire code and no vendor driver. Exercised by a native-AOT smoke host ([section 15.8](15-known-limitations.md#158-native-aot-and-trimming)). | `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Options.ConfigurationExtensions` |
| `NetTiller.Profiles` | `Profiles` | The typed, immutable per-platform profiles of the use cases built on NetTiller, one folder and one namespace per use case ([The profiles package](02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)). Today one use case, the port-state profile: `PortStateProfile`, the reader `GetPortStateProfile`, `AddPortStateProfile` and `UpdatePortStateProfile`. The vendor driver packages attach their own profiles. | `NetTiller.Core` |
| `NetTiller.Protocol.Ssh` | `Protocol/Ssh` | The SSH transport on the `GoldBull.Ssh.Client` library: password, key and keyboard-interactive authentication, host-key pinning, jump host, bounded teardown, the channel provider (exec and port forwarding, `ISshChannelProvider`) and the SCP file-transfer provider. | `NetTiller.Core`, SSH.NET |
| `NetTiller.Protocol.Telnet` | `Protocol/Telnet` | The Telnet transport: an RFC 854/855 codec that refuses every option, bounded parsing of untrusted negotiation bytes, XON/XOFF of the device honoured as flow control for the writes, off until `TelnetOptions.Allow`. | `NetTiller.Core` |
| `NetTiller.Protocol.RestConf` | `Protocol/RestConf` | The RESTCONF (RFC 8040) client, the first endpoint protocol ([chapter 19](19-restconf.md)): typed `IRestConfClient` verbs over HTTPS with certificate, bearer or basic authentication, pinned or system trust, and YANG Patch (RFC 8072). It is carried by `System.Net.Http` and registers through `UseRestConfProtocol`. | `NetTiller.Core` |
| `NetTiller.Protocol.RestConf.Workflow.Abstractions`, `.Workflow.Steps`, `.DTFx.Abstractions`, `.DTFx.Activities` | `Protocol/RestConf/Workflow`, `Protocol/RestConf/DTFx` | The step and activity layers of the RESTCONF package (satellites, [section 18](18-satellite-authoring.md#18-satellite-authoring-guide)): the `RestConf/*` steps and the RESTCONF Durable Task activities. | `NetTiller.Protocol.RestConf`, the engine layers they extend |
| `NetTiller.Protocol.NetConf` | `Protocol/NetConf` | The NETCONF (RFC 6241) client over TLS ([chapter 22](22a-netconf.md)): typed `INetConfClient` operations, transactions and confirmed commit, registered through `UseNetConfProtocol`. It is carried by `System.Net.Security`. | `NetTiller.Core` |
| `NetTiller.Protocol.NetConf.Workflow.Abstractions`, `.Workflow.Steps`, `.DTFx.Abstractions`, `.DTFx.Activities`, `.DTFx` | `Protocol/NetConf/Workflow`, `Protocol/NetConf/DTFx` | The step, activity and orchestration layers of the NETCONF package: the `NetConf/*` steps and activities and `NetConf/ApplyWithVerification`. | `NetTiller.Protocol.NetConf` (the steps and activities), the engine layers they extend |
| `NetTiller.Templates.TextExtract` | `Templates/TextExtract` | The template engine: the output parser that runs TextExtract templates from a directory, from template providers and from template packs, the verbs `UseTextExtractTemplates` and `AddTemplateProvider`, and the template suggester. It embeds no template. | `TextExtract` (foundation), `NetTiller.Core`, DI abstractions |
| `NetTiller.Drivers.<Vendor>` (11 projects) | `Drivers/<Vendor>` | `Arista`, `Cisco`, `Fortinet`, `Frr`, `Huawei` (experimental), `Juniper`, `Linux`, `MikroTik`, `Nokia`, `PaloAlto`, `Vyos`: the platform descriptors and drivers of one vendor, their port-state profiles and rules, and, except for `Frr` and `Nokia`, its templates ([the verbs](#vendor-driver-and-template-verbs)). | `NetTiller.Core`, `NetTiller.Profiles` |
| `NetTiller.Drivers` | `Drivers` | The umbrella package: verbs that add or remove the drivers and templates of every vendor at once ([The umbrella package](#the-umbrella-package)). | `NetTiller.Core`, the 11 vendor projects |
| `NetTiller.Inventory` | `Inventory` | Merging and caching of inventory sources, the lifecycle sources' contract and file source, and the hardware replacement report ([chapter 20](20-inventory.md)). | `NetTiller.Core` |
| `NetTiller.Inventory.NetBox` | `Inventory/NetBox` | The inventory source for NetBox and the lifecycle source for its netbox-lifecycle plugin. | `NetTiller.Core`, `NetTiller.Inventory` |
| `NetTiller.Inventory.Nautobot` | `Inventory/Nautobot` | The inventory source for Nautobot and the lifecycle source for its Device Lifecycle app. | `NetTiller.Core`, `NetTiller.Inventory` |
| `NetTiller.Management.Archive` | `Management/Archive` | The configuration archive with its Git store, and drift ([chapter 21](21-archive-and-compliance.md)). | `NetTiller.Core` |
| `NetTiller.Management.Archive.PostgreSQL` | `Management/Archive/PostgreSQL` | The PostgreSQL store of the archive. | `NetTiller.Core`, the archive, the foundation `PostgreSQL` project |
| `NetTiller.Management.Compliance` | `Management/Compliance` | Rule packs, the evaluator, reports and scan sinks ([section 22](21-archive-and-compliance.md#22-compliance-and-fleet-scans)). | `NetTiller.Core`, the archive |
| `NetTiller.Management.Compliance.Baselines` | `Management/Compliance/Baselines` | The shipped hardening rules. | the compliance package |
| `NetTiller.Management.Compliance.Workflow.Abstractions`, `.Workflow`, `.Workflow.Steps` | `Management/Compliance/Workflow` | The compliance steps and scan workflows. | the compliance package, the workflow layers, `Workflow` |
| `NetTiller.Management.Compliance.DTFx.Abstractions`, `.DTFx`, `.DTFx.Activities` | `Management/Compliance/DTFx` | The compliance activities and scan orchestrations. | the compliance package, the Durable Task layers, `DTFx.Core` |
| `NetTiller.Health` | `Health` | The health checks of the engine and of the feature catalog ([section 10.6](10c-health-and-audit.md#106-health-checks)). | `NetTiller.Core`, `Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions` |
| `NetTiller.Resilience` | `Resilience` | The connect retry policy, and the token bucket, circuit breaker and lockout guard (`CircuitBreaker`, `Lockout` and `TokenBucket` sub-namespaces). | `NetTiller.Core` |
| `NetTiller.Leasing.InMemory` | `Leasing/InMemory` | The in-memory lease store and `UseInMemoryLeaseStore`. | `NetTiller.Core` |
| `NetTiller.Leasing.PostgreSQL` | `Leasing/PostgreSQL` | The PostgreSQL lease store and `UsePostgreSqlLeaseStore`. | `NetTiller.Core`, the foundation `PostgreSQL` project |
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
and calls the verbs, and a host that calls none behaves as it would without them ([the verbs](02b-seams-and-a-host.md#the-seams)). The vendor projects and the
umbrella declare no package either.

The parsing engine is not a NetTiller project. `TextExtract` (`src/foundation/TextExtract`, package
`GoldBull.TextExtract`) is a foundation project with no package and no project reference
([TextExtract packaging and constraints](../textextract/08a-public-api.md#81-packaging-and-constraints)), which keeps the template package free of third-party
dependencies. The Durable Task layer (`NetTiller.DTFx.Abstractions`, `NetTiller.DTFx` and `NetTiller.DTFx.Activities` under
`src/nettiller/DTFx`) binds the same client to the Durable Task Framework; it is documented in
[the DTFx guide](../dtfx/index.md) and not in this guide. The workflow layer and the Durable Task layer never reference
each other (`ProductArchitectureRuleTests`). A pack outside this repository adds its own engine layers as a satellite
(`NetTiller.<Pack>.Workflow.*`, `NetTiller.<Pack>.DTFx.*`) on the facade of `NetTiller.Workflow.Steps` and
`NetTiller.DTFx.Activities`; see [section 18](18-satellite-authoring.md#18-satellite-authoring-guide).

The 56 projects under `test/nettiller` mirror the sources:

- one project each for `NetTiller.Core`, the profiles package, the four protocol packages, the template package,
  `NetTiller.ContainerLab`, `NetTiller.Health`, `NetTiller.Resilience`, `NetTiller.Leasing.InMemory`, `NetTiller.Leasing.PostgreSQL`, `NetTiller.Testing`
  (replay, fake device, the decorators with the recording transport and `AddRecording`, the contract scenario sets), the
  four governance packages, the workflow layer (`NetTiller.Workflow.Tests`, `NetTiller.Workflow.Steps.Tests`) and the
  Durable Task layer (`NetTiller.DTFx.Tests`, `NetTiller.DTFx.Activities.Tests`), and the step and activity layers of the
  RESTCONF package (`NetTiller.Protocol.RestConf.Workflow.Steps.Tests`, `NetTiller.Protocol.RestConf.DTFx.Activities.Tests`) and of the
  NETCONF package (`NetTiller.Protocol.NetConf.Workflow.Steps.Tests`, `NetTiller.Protocol.NetConf.DTFx.Activities.Tests`);
- three inventory test projects: the package and its NetBox and Nautobot sources (`NetTiller.Inventory*.Tests`);
- six Management test projects: the archive and its PostgreSQL store, the compliance package and its baselines, and the
  compliance steps and activities (`NetTiller.Management.*.Tests`);
- `NetTiller.Protocol.RestConf.Live.Tests`, against real RESTCONF servers;
- the 11 vendor test projects and `NetTiller.Drivers.Tests`, the aggregate over all vendors;
- `NetTiller.Acme.Tests`, which has no source counterpart: it stands in for an external package;
- `NetTiller.Sample.Tests`, `NetTiller.Sample.Workflow.Steps.Tests` and `NetTiller.Sample.DTFx.Activities.Tests`
  (`test/nettiller/Samples`, the tests of the samples under `samples/`);
- four integration projects (`test/nettiller/Integration`, section 13 of `docs/dev/nettiller/testing.md`);
- `NetTiller.TestKit`, a library shared by the tests (the transcript simulators, the scripted SSH server, xUnit
  adapters of some of the contract scenario sets and three further sets).

`ContainerLab.Testing` (`test/foundation/ContainerLab/Testing`, the Docker engine probe and the machine-wide deploy lock)
is shared too.

Each of the nine vendor packages that embed templates packs a `THIRD-PARTY-NOTICES.md` with the ntc-templates section,
and `NetTiller.Drivers.Huawei` also packs `THIRD-PARTY-NOTICES.Oxidized.md` for the rule it follows; the pack step
extracts both from the `THIRD-PARTY-NOTICES.md` of the repository (names and licences are in that file). No other
NetTiller package carries a notice. A vendor project may embed a `templates` folder (logical names `templates/...`); the
`templates/NTC_TEMPLATES_VERSION` file in it is what makes the build add the ntc-templates notice. Packing needs `pwsh`
on the `PATH` (`docs/dev/development-process.md#standard-commands`).

### Why the device library is `NetTiller.Core*`

Contributor material, moved to `docs/dev/nettiller/architecture.md`.

### The feature model

`NetTiller.Core` is the engine plus its contracts and cross-cutting filters. Everything the engine can use is a
**feature**, and a host selects a feature by calling a **verb**: an extension method on a builder that registers what the
feature needs in the service collection and records itself in a **feature log**. The wire protocols, the template engine,
the vendor drivers, health checks, resilience, lease stores, governance features and test support are packages that
build on `NetTiller.Core` and supply their verbs through the same public surface a third party uses. There is no plugin
type, no manifest, no contract version and no registry to add to. A host that does not call a verb gets nothing of its
feature, apart from the few features that `NetTiller.Core` puts in force itself
([default groups](#default-groups)), and a package that is not referenced takes no part. Nothing forwards a renamed or
removed name, no alias or `[Obsolete]` member is left behind, and a caller moves to the replacement in the same change.

**First-party and third-party verbs use the same public surface**: every verb is a public extension method of
`INetTillerBuilder` (or of a scope builder), every contract is a public type, and a package that stands on them needs
nothing of the library's internals. The public types a package builds on, beside the contracts of the
[seam table](02b-seams-and-a-host.md#the-seams), are:

| For | Public types |
|---|---|
| Recording a feature and stating a need | `FeatureOperations`, `FeatureSeams`, `FeatureNames`, `RecordFeature`, `RecordFinding`, `FeatureRecording.Effective`, `RequireFeature` |
| Data of a platform | `DriverOperations` (platform extensions) |
| A template engine or pack | `TemplateEngineRegistration`, `ITemplatesBuilder`, `TemplatePack`, `TemplatePackGroups`, `EmbeddedTemplateSource` |
| A lease store | `AddStoreBackedCoordinator` |
| A block of log event ids of its own | `LogEventBlocks.Check(owner, block)`, which reserves the block and returns no violation, or says why it is refused ([section 10.3](10a-instruments-and-logging.md#103-logging)) |
| Steps, workflows, activities and orchestrations of its own | `ContributedNames`, `Contributions`, `ContributionKind` ([contributed names](#names-that-packages-contribute-to-the-engine-layers)) |

The first-party transports are built from primitives that are public sealed types of the core (and one interface).
`GoldBull.NetTiller.Core.Transport` holds `TransportInbox`, the bounded, thread-safe hand-over from the receive thread
of a transport to the engine, which the SSH and Telnet packages and the sample transport use. It also holds the bounded
closer `BoundedCloser` and the ordered teardown `DisposalSequence`, which the SSH package and the sample transport use;
the Telnet package bounds its close with a wait of its own on its receive loop. `IStartBoundedFileTransferProvider`, in
`GoldBull.NetTiller.Core.Files`, is the file transfer codec that also bounds the time a device takes to start answering.
Only what a
transport needs is public: the counters and test hooks of these types, and the helpers that only the core uses, stay
internal. The SSH channel types and the host-key pin lookup belong to the SSH package, not to the core.

`NetTiller.Core` grants `InternalsVisibleTo` to exactly one assembly, its own test project `NetTiller.Core.Tests`, which
tests the internals of the core: the engine, the registries and the fixed texts of its messages. No other package (the
sample, the protocol, driver, profile, template and governance packages included) and no test project of one has a grant
from the core, and none is needed: `TransportPrimitivesSurfaceTests` (`NetTiller.Core.Tests`) pins the public members of
the primitives and fails when a wire-protocol package or its tests appear among the grants, and the architecture suite
pins the references of the sample to the public packages
(the standalone guarantee, `docs/dev/nettiller/architecture.md`).

#### Builders and scopes

`INetTillerBuilder`, which `AddNetTiller` returns, is the root of a family of builders that derive from `IFeatureBuilder`
(namespace `GoldBull.NetTiller.Core.Features`). The base has two members: `Services`, the service collection, and `Name`,
the service key of the credential domain (`null` for the default one). A package that supplies items to an area writes
its verbs as extension methods on the member of the family that stands for the area, so it never references the package
that owns the area, and a host finds the verbs by completion on the builder.

| Builder | Opener | The area |
|---|---|---|
| `INetTillerBuilder` | none (the root, from `AddNetTiller`) | Verbs of exclusive seams, options-only seams and lone collections. Of the core: `UseCustomProtocol`, `UpdateCustomProtocol`, `UseLeaseCoordinator`, `UseInProcessLeases`, `UseLeaseStore`, `UseActorProvider`, `UseCredentialProvider<T>`, `AddSecretDecoder`, `RemoveSecretDecoder`, `UseDeviceTypeDetector<T>`, `UseSignatureDetector`, `UseSessionFactory<T>`, `UpdateSessionPool`, the failure classifier and structured parser verbs, the experimental endpoint protocol verbs `AddEndpointProtocol`, `UpdateEndpointProtocol` and `RemoveEndpointProtocol`, `UseOutputParser<T>`, `RequireFeature` and `RemoveDefaults`. Of packages: `UseSshProtocol`, `UpdateSshProtocol`, `UseTelnetProtocol`, `UseReplayProtocol`, `UseFakeDeviceProtocol`, `UseConnectRetryPolicy`, `UpdateConnectRetry`, `UseInMemoryLeaseStore`, `UseTextExtractTemplates`, `AddTemplateProvider` |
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
One verb of the core records the owner it is given: `UseLeaseStore(owner, factory)`, so a package writes the verb of its
store as one call of it.

`FeatureOperations` writes the record and the findings by the rules of [the four verbs](#the-four-verbs) and tells the
verb whether to act. A package writes its verbs on it:

```csharp
public static class ContosoGovernanceExtensions
{
    private const string OWNER = "Contoso.NetTiller.Audit";   // the full name of the assembly that defines the verb

    public static IGovernanceBuilder AddContosoAuditSink(this IGovernanceBuilder scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        FeatureOperations.RequireContract(scope, OWNER, 1);   // the NetTiller contract this package was built for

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
not cover. The [feature-verb contract](02c-third-party-package-and-standalone-guarantee.md#checking-a-feature-verb) checks that a verb called twice changes nothing.

A verb that removes an item takes out what the item registered and nothing else. Derive a marker type for the item from
`FeatureRegistrations`, make the registrations inside `marker.Record(services, added => ...)`, then register the marker
under its own type. `FeatureRegistrations.Find<TMarker>(services)` tells whether the item is registered, and
`FeatureRegistrations.Remove<TMarker>(services)` removes the recorded services and the marker. The options
infrastructure and the start-up validator that every package shares are not recorded, so they stay.

#### The contract a package was built for

`CoreContract.Current` is the contract of the `NetTiller.Core` that is loaded. It rises only with a breaking change
of the public surface of the core, which takes a new major version, so it is 1 for the whole 3.x line. A package states the
contract it was built for in each verb a host can call, as a literal or a constant of its own next to its owner:
`FeatureOperations.RequireContract(builder, OWNER, 1)`. A call with the loaded contract does nothing. Any other value is a
problem of the features that names the package and both contracts, recorded once for each package on the seam `contract`,
so the host fails at start. A package never passes `CoreContract.Current`, which would always match.

The guard covers a package built for another contract of a core that has it. A package that calls a member the loaded core
lacks fails with the runtime's missing-method error, which can come before the guard runs, so the version range of the
package reference stays the first guard. The packages of this repository do not call it: they are built with the core and
shipped in one version range. `NetTiller.Sample` shows the call.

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
| Lease coordinator, and the store behind it | `lease-coordinator` | exclusive | `UseLeaseCoordinator<T>`, `UseLeaseCoordinator(coordinator)`, `UseInProcessLeases`; `UseLeaseStore<T>`, `UseLeaseStore(store)`, `UseLeaseStore(owner, factory)`; `UseInMemoryLeaseStore` (`NetTiller.Leasing.InMemory`), `UsePostgreSqlLeaseStore` (`NetTiller.Leasing.PostgreSQL`) | the whole container |
| Actor provider | `actor-provider` | exclusive | `UseActorProvider<T>`, `UseActorProvider(provider)` | the whole container |
| Secret decoder | `secret-decoder` | keyed | `AddSecretDecoder<T>`, `AddSecretDecoder(decoder)`, `RemoveSecretDecoder(scheme)` | the whole container from the default builder, the credential domain from a keyed one |
| Template engine | `template-engine` | exclusive per key (the format) | `UseTextExtractTemplates` (`NetTiller.Templates.TextExtract`) | the whole container |
| Output parser | `output-parser` | exclusive | `UseOutputParser<T>` (records nothing in the catalog) | the domain of the builder |
| Structured parser | `structured-parser` | ordered | `AddStructuredOutputParser<T>`, `RemoveStructuredOutputParser<T>`; `UpdateStructuredParseLimits` updates the limits | the credential domain (the limits: the whole container) |
| Failure classifier | `failure-classifier` | ordered | `AddFailureClassifier<T>`, `RemoveFailureClassifier<T>`, `UpdateFailureClassifierOrder` | the whole container |
| Driver, platform data | `driver`, `platform-data` | keyed | the verbs of the drivers scope and of the [vendor packages](#vendor-driver-and-template-verbs) | the whole container |
| Configuration rule | `config-rule` | multi | `AddVolatileLineRule`, `AddSecretLineRule`, `AddStatefulSecretLineRule`, `AddFamilyVolatileLineRule` and their removals, `AddConfigFamilyName`, `AddConfigFamilyPrefix`; `AddBuiltInVolatileLineRules`, `RemoveBuiltInVolatileLineRules` for the default group | the whole container |
| Governance | `governance` | multi | `AddAuditSink`, `AddApprovalHook`, `AddCommandPolicy`, `AddSessionWriteGate`, `AddConnectionGuard`, `AddOperationFilter<T>` and their removals; the [verbs of the packages](02b-seams-and-a-host.md#the-seams) | the whole container |
| Transcript sink | `transcript-sink` | multi | `AddTranscriptSink`, `RemoveTranscriptSink`, and `AddFileTranscriptSink`, `RemoveFileTranscriptSink` for the default group | the credential domain of the builder |
| State and inventory source | `state-source`, `inventory-source` | ordered | `AddStateSource<T>`, `RemoveStateSource<T>`, `UpdateStateSourceOrder`; `AddInventorySource`, `AddConfigurationInventorySource`, `RemoveInventorySource`; `AddNetBoxInventorySource` (`NetTiller.Inventory.NetBox`), `AddNautobotInventorySource` (`NetTiller.Inventory.Nautobot`) | the whole container |
| Capability provider | `capability-provider` | multi | `AddCapabilityProvider<TCapability, TProvider>` | the whole container |
| Health check | `health-check` | multi | `AddHealthChecks`, `RemoveHealthChecks` (the checks of the engine) and `AddFeatureHealthCheck<T>` (the catalog check), all of `NetTiller.Health` | the credential domain for the engine checks, the whole container for the catalog check |
| Transport decorator | `transport-decorator` | ordered | `AddRecording`, `AddFaultInjection` (`NetTiller.Testing`) | the credential domain |
| Management capability | `management-capability` | multi | `AddEndpointProtocol`, `UpdateEndpointProtocol`, `RemoveEndpointProtocol` (the last two experimental, `GBNP0003`); `NetTiller.Protocol.RestConf` (`UseRestConfProtocol`) and `NetTiller.Protocol.NetConf` (`UseNetConfProtocol`) ship an endpoint protocol each | the credential domain of the builder |

The seams of the lease store, the session write gate and the connection guard are open to packages; the only lease store
that ships is the in-memory one, and the management protocols that ship are RESTCONF and NETCONF.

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

**Experimental** (Huawei drivers): the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
The status ends after a [lab capture](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers).
Using the package is a compile error until you opt in with `GBNP0001`:
[experimental drivers](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers).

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
  that no registered driver lists ([template packs](04b-parsing-templates.md#template-packs)).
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
([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). A driver does not bring its templates: a host that parses a vendor's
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
its diagnostic ([experimental drivers](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)).

A pack marked as a group (`TemplatePackGroups.Mark`) counts as content of the engine's own and not as an explicit claim of
its platforms, so a host that applies `AddDefaultTemplates()` to two engines gets no problem for it
([the template engine seam](02b-seams-and-a-host.md#the-seams)).

#### Names that packages contribute to the engine layers

A package that adds steps, workflows, activities or orchestrations registers them through the helpers of
`NetTiller.Workflow.Steps` and `NetTiller.DTFx.Activities` ([section 18](18-satellite-authoring.md#18-satellite-authoring-guide)). The name policy and
the record of what was contributed are public types of the core. `ContributedNames.Validate(pack, name, version)` returns
the violations of a name, `IsReservedPack`, `FinalName(serviceKey, name)` (`<key>/<name>`) and `OperationFor(name)` (the
telemetry operation: lower case, `/` as `.`) give the derived names, and
`Contributions.TryRegister(services, scope, kind, pack, owner, credentialDomain, contract, names, register)` checks and
records a registration of a `ContributionKind` (`Step`, `Workflow`, `Activity`, `Orchestration`).

- A name is `<Pack>/<Segment>[/...]`, segments of ASCII letters and digits that start with a letter, at most 128
  characters, led by the pack. The first segment is not (ignoring case) one of the thirty-nine reserved words `NetTiller`, `ITSM`,
  `ServiceNow`, `Workflow`, `Orchestration`, `Database`, `Email`, `DTFx`, `Connections`, `Http`, `OpsRotaPlus`, `Rest`, `RestPublished`, `Transform`,
  `Files`, `Ftp`, `Script`, `Crypto`, `Webhook`, `Slack`, `Teams`, `GitHub`, `GitLab`, `AzureDevOps`, `Jira`,
  `JiraServiceDesk`, `PowerShell`, `Terraform`, `Kubernetes`, `Ldap`, `Entra`, `Ansible`, `Container`, `RabbitMq`, `S3`, `AzureBlob`, `Kafka`, `Sqs` and `ServiceBus`, so a pack of another party cannot be named after one of them; no later segment is `NetTiller`. `Ssh` and `Sftp` are not reserved, although first-party step names start with them. A version is `V` and a
  whole number without a leading zero. A credential domain key is `null`, or not blank, without `/` and not a reserved word.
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
from a device or a user appears). The feature validator is registered with the first write to the log (the default
groups of the first `AddNetTiller` make one, so every host that calls it has the validator) and validated on start
(`ValidateOnStart`). A Generic Host that records a problem therefore fails to start with an `OptionsValidationException`
that lists every problem; a host that does not validate on start sees them when the options are first read. Every named
and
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
(section 13.8 of `docs/dev/nettiller/integration-tiers.md`).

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
[section 10.6](10c-health-and-audit.md#106-health-checks).

**The start-up line.** A host that validates on start logs one Information line (`FeaturesInForce`, event id 10002) with
the number of features in force, the number of seams, the information findings and the open problems: no seam, key,
owner or credential domain appears in it ([section 10.3](10a-instruments-and-logging.md#103-logging)). The count includes the default groups.

#### Default groups

`NetTiller.Core` supplies a few features by itself, and the first `AddNetTiller` of a service collection puts them in force
as **default groups**, so that a client works without a verb for each of them and a host takes out or replaces a group
instead of building it. A group is what one feature of the core adds: registrations, and a record in the feature log where
the feature has one. A group belongs to the whole container and is applied once for the collection, or it belongs to a
credential domain and is applied once for each service key (the default domain is one of them). The groups are applied when
`AddNetTiller` runs, not when the container is built, by the first call for the collection, whichever package makes it. A
later call applies only the groups of a credential domain for a service key that has none yet, so the `AddNetTiller` that the
workflow steps and the Durable Task activities make themselves does not bring back a group that the host took out. The
generic driver is not a group. It is content of the driver registry, which the drivers scope changes and
`RemoveDefaults()` leaves alone ([section 14](14-adding-a-platform.md#14-adding-a-driver)). Templates are not a group
either: the host adds them to `UseTextExtractTemplates`.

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
The lease coordinator is listed as the choice of the library and not as the selection of a builder. The first
coordinator that the host selects afterwards, from the default builder or from a keyed one, takes its place without a
finding. It does not count as a selection from two builders, as a selection from a keyed builder after one from the
default builder would ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)). The
catalog lists only what was recorded, because the feature log sees only the builder methods. A detector or a coordinator
that the host registered in the service collection before `AddNetTiller` keeps its place and is not listed. One
registered directly in the collection afterwards is the one the container uses, while the catalog goes on listing the
default.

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
  member of a composite it comes last ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)). A call applies to the credential domain of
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
  and leaves the default selection in force ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection)). A detector registered directly in the
  service collection after `AddNetTiller` is used by the container but is not seen by the catalog, which goes on listing the
  built-in one. A client that `AddNetTiller` builds detects with the default.
- **In-process lease coordinator.** The group registers the coordinator as a factory that nothing creates until a client asks
  for it, and only when no `IDeviceLeaseCoordinator` is registered. A coordinator registered before `AddNetTiller` keeps its
  place and is not listed, and `UseLeaseCoordinator<T>()` removes the default, so a coordinator selected later replaces it and
  the default is never created. The catalog lists the default as the choice of the library, which a selection of the host
  takes the place of without a finding. `UseInProcessLeases()` selects it again after another selection, with the rules of
  `UseLeaseCoordinator<T>()` ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).

**What stays opt-in.** Nothing in the governance, state, capability or decorator areas is a default group, and neither is
the following.

- **The file inventory source.** `FileDeviceInventorySource` needs a root and a path, so neither `AddNetTiller` nor
  `RemoveDefaults()` adds or removes it: it is absent from `InventorySourceRegistry` and from the catalog until
  `AddInventorySource` adds it.
- **The configuration inventory source.** `AddConfigurationInventorySource()`, or with
  `DeviceInventoryConfigurationOptions`, adds a source named `configuration` that reads the array under
  `NetTiller:Inventory` at every listing, so a reload is seen. Its entries hold no secret; a member outside the format
  refuses the whole inventory ([Inventory sources](02b-seams-and-a-host.md#a-host-end-to-end)). The remove verbs do not take out a source that this
  verb registered; a host that wants that registers an instance with `AddInventorySource`.
- **The health checks.** `nettiller-engine`, `nettiller-pool`, `nettiller-leases`, `nettiller-closes` and
  `nettiller-domain-<domain>` exist only after `AddHealthChecks()` (`NetTiller.Health`), which `RemoveHealthChecks()`
  reverses; `AddNetTiller()` and `RemoveDefaults()` register and list none of them, and neither is the check of the feature
  catalog, which `AddFeatureHealthCheck<T>` adds ([section 10.6](10c-health-and-audit.md#106-health-checks)). The counters behind them stay in the
  core: `NetTillerHealth` gives them with `GetSnapshot()` and `GetSnapshot(TimeSpan window)`.

#### The seams

Moved to [Projects and packages: seams and a host end to end](02b-seams-and-a-host.md#the-seams).

#### A host, end to end

Moved to [Projects and packages: seams and a host end to end](02b-seams-and-a-host.md#a-host-end-to-end).

#### A third-party package: the sample

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#a-third-party-package-the-sample).

#### Checking a feature verb

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#checking-a-feature-verb).

### The profiles package

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#the-profiles-package).

### The standalone guarantee and the rule that enforces it

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#the-standalone-guarantee-and-the-rule-that-enforces-it).

#### Package map

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#package-map).

#### Core boundary

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#core-boundary).

#### Package weights

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#package-weights).

#### InternalsVisibleTo grants

Moved to [Projects and packages: a third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md#internalsvisibleto-grants).
