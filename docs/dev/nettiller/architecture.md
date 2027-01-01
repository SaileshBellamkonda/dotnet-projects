# NetTiller — architecture

### Why the device library is `NetTiller.Core*`

NetTiller follows the product-first layout of the repository: one folder, `src/nettiller/`, owns the contracts,
implementations and extension packages of the product, and a small set of dependency rules, not a layer stack, keeps it
apart from the other products ([the repository architecture](../architecture.md#product-first-architecture--solution-structure)).
`NetTiller.Core` and the extension packages around it (profiles, protocols, templates, drivers, governance, resilience,
health, leasing, testing and ContainerLab) are the engine-agnostic Library tier of the product. Beyond the product itself
they reach only foundation projects and never the workflow product, so they run in any host, exactly as
`ServiceNow.Api.Client` runs without the workflow engine. `NetTiller.Core` also names no vendor and no protocol, with one
lasting exception, the built-in redaction rules; the architecture tests pin its folders, its four package references and
its one `InternalsVisibleTo` grant
([the standalone guarantee](#the-standalone-guarantee-and-the-rule-that-enforces-it)).

The workflow layer is split Contract/Library the same way `src/servicenow/Workflow/` is: contracts in the Contract-tier
project `NetTiller.Workflow.Abstractions`, implementations in the Library-tier projects `NetTiller.Workflow` and
`NetTiller.Workflow.Steps`. All three need the workflow engine's `[Step]` and `[Workflow]` attributes, `StepResponse<T>`
and worker-builder types, which live in another product (`workflow/`); their three edges into it are among the
sanctioned cross-product exceptions ([the sanctioned cross-product exceptions](../architecture.md#the-sanctioned-cross-product-exceptions)). The
Durable Task layer is built the same way on the Durable Task base library. A protocol pack follows the same pattern: the
RESTCONF package `NetTiller.Protocol.RestConf` is a standalone project, and its engine-facing layers are projects below its
folder, `Workflow/Abstractions`, `Workflow/Steps`, `DTFx/Abstractions` and `DTFx/Activities`, which the package never
references. The NETCONF package `NetTiller.Protocol.NetConf` is laid out the same way and has a fifth project, the
orchestrations in `DTFx`. The gNMI package `NetTiller.Protocol.Gnmi` is a standalone project with no layers of its own.
It registers gNMI as an endpoint protocol and generates internal code from vendored definitions
([its dependencies](gnmi-dependencies.md)); a client is planned. The SNMP package `NetTiller.Protocol.Snmp` is a
standalone project too: it registers SNMP as an endpoint protocol, declares no package, and a client is planned.

Namespaces follow the project names (`GoldBull.NetTiller.Core`, `GoldBull.NetTiller.Protocol.Ssh`, ...). The
sub-namespaces of `NetTiller.Core` come from its top-level folders; the folders that hold only internal types (`Engine`,
and `Drivers/Platforms` with the generic and terminal-server platforms) export no namespace. The vendor platforms and
drivers are in the `NetTiller.Drivers.<Vendor>` packages. The Abstractions and the implementation project of the workflow
layer share `GoldBull.NetTiller.Workflow` (by [Rule 1](../architecture.md#rule-1-abstractions-project-namespace-trimming) and
by the `MSBuildProjectNameForNamespace` override in `src/nettiller/Workflow/Directory.Build.props`), and the steps use
`GoldBull.NetTiller.Workflow.Steps`.

### The standalone guarantee and the rule that enforces it

Guarantee: no standalone NetTiller project references the workflow engine (`Workflow` or a `Workflow.*` project), a
Durable Task project (`DTFx`, `DTFx.*` or any project with a `.DTFx` segment), a package of the workflow engine or the
Durable Task stack (`GoldBull.Workflow*`, `GoldBull.DTFx*`, `DurableTask`, `LLL.`), ASP.NET Core, or the concrete
`Microsoft.Extensions.Hosting` packages, directly or transitively. The standalone projects are all projects under
`src/nettiller` outside the `Workflow` and `DTFx` layers (38 today: the core, profiles, the six protocol packages, the
template engine, the 11 vendor packages and the umbrella, health, inventory and its Nautobot and NetBox sources, resilience,
both lease stores, the configuration archive, its PostgreSQL store, compliance and its baseline rules, the four
governance packages, testing and ContainerLab). The `Workflow` and `DTFx` projects of the RESTCONF and NETCONF packs are not among them. The list is derived from the project files, so a new package is held to the rules without
anyone editing a list, and a rule requires that a project's folder and name agree on whether it belongs to an engine
layer (`Workflow` or `DTFx`).

The product rules ([dependency and layering conventions](../architecture.md#dependency--layering-conventions)) forbid cross-product
references except to `foundation/` and the sanctioned edges. The standalone guarantee is narrower and is checked by
name: it covers the product's own workflow and Durable Task layers, which belong to the same product as `NetTiller.Core`,
and it covers ASP.NET Core and the concrete host. It is enforced by `test/architecture/NetTillerStandaloneRuleTests`
(with `NetTillerStandaloneRules` and `MSBuildConditionEvaluator`), which fail the build when:

- the transitive `ProjectReference` closure of any standalone project holds a workflow or Durable Task project (the
  closure also follows the references that the shared build files inject centrally; the product's own
  `NetTiller.Workflow*` projects are caught through the engine project they reference);
- any project in that closure, or any shared build file, declares a package whose id contains `GoldBull.Workflow`,
  `GoldBull.DTFx`, `DurableTask` or `LLL.`, ignoring case;
- the foundation engine `TextExtract` behind the template package declares a package, or its closure reaches a
  standalone NetTiller project (the engine knows nothing of `NetTiller.Core`);
- any project in the closure references `Microsoft.AspNetCore.*`, the ASP.NET shared framework, a web, Razor, Blazor
  WebAssembly or worker SDK, or a concrete `Microsoft.Extensions.Hosting*` package (the `.Abstractions` packages are
  allowed);
- a protocol package (`NetTiller.Protocol.*`) references anything but `NetTiller.Core`, or a standalone project reaches a
  protocol package other than itself, so the dependency between a package and the core points one way and the packages do
  not depend on one another; under `src/`, a protocol package `NetTiller.Protocol.<X>` is referenced only by the `Apps.*`
  composition roots and by the step layer and the activity layer of its own pack
  (`NetTiller.Protocol.<X>.Workflow.Steps`, `NetTiller.Protocol.<X>.DTFx.Activities`,
  [section 18](../../guide/nettiller/18-satellite-authoring.md#18-satellite-authoring-guide)); `NetTiller.Workflow.Steps` and `NetTiller.DTFx.Activities` reference no
  protocol package;
- a standalone project, or a project it reaches, declares `SSH.NET`, or
  `NetTiller.Protocol.Telnet` declares a package, or `NetTiller.Protocol.RestConf`, `NetTiller.Protocol.NetConf` or
  `NetTiller.Protocol.Snmp` declares a package or sets `IsAotCompatible` to anything but `true` (each keeps the claim that the root build file gives every project, so the trim
  and native-AOT analyzers run over it);
- `NetTiller.Protocol.Gnmi` declares other than `Grpc.Net.Client`, `Google.Protobuf` and `Grpc.Tools`, leaves
  `Grpc.Tools` public, declares a framework reference, or does not set `IsAotCompatible` to `false`;
- the test project of a protocol package references anything but that package and the shared test library
  `NetTiller.TestKit` (the RESTCONF and NETCONF ones may also reference `NetTiller.Testing`, the gNMI one `NetTiller.Governance.DenyLists`), or its closure holds a workflow or
  Durable Task project or package;
- the workflow layers or the Durable Task layers of the RESTCONF pack leave their seam. Workflow side:
  `NetTiller.Protocol.RestConf.Workflow.Abstractions` references `NetTiller.Workflow.Abstractions` and may reference
  `Workflow`; `NetTiller.Protocol.RestConf.Workflow.Steps` references exactly its own Abstractions,
  `NetTiller.Protocol.RestConf`, `NetTiller.Workflow.Steps`, `NetTiller.Workflow.Abstractions`, `NetTiller.Core` and
  `Workflow`. Durable Task side: `NetTiller.Protocol.RestConf.DTFx.Abstractions` references `DTFx.Core` and may reference
  `NetTiller.DTFx.Abstractions`; `NetTiller.Protocol.RestConf.DTFx.Activities` references exactly its own Abstractions,
  `NetTiller.Protocol.RestConf`, `NetTiller.DTFx.Activities`, `NetTiller.DTFx.Abstractions`, `NetTiller.Core` and
  `DTFx.Core`. None of the four reaches a project with a segment of the other engine or another protocol package, and
  the two Abstractions projects reach neither `NetTiller.Core` nor `NetTiller.Protocol.RestConf`;
- the layers of the NETCONF pack leave the same seam, with `NetTiller.Protocol.NetConf` in place of the RESTCONF package:
  the two Abstractions, `.Workflow.Steps` and `.DTFx.Activities` projects have the references of the list above, and
  `NetTiller.Protocol.NetConf.DTFx`, the orchestrations, references exactly `NetTiller.Protocol.NetConf.DTFx.Abstractions`
  and `DTFx.Core` and reaches neither `NetTiller.Core` nor the package;
- a package breaks its [weight budget](../../guide/nettiller/02c-third-party-package-and-standalone-guarantee.md#package-weights);
- a body of the workflow or Durable Task layers, built in or of a pack, reaches `NetTiller.Core`, the profiles package, a
  protocol package, the core of a pack, a template package or a step or activity layer, directly or through any chain of
  projects. A body is any `NetTiller` project with a `Workflow` or `DTFx` name segment that is not a step layer (`.Steps`)
  or an activity layer (`.Activities`); inside a protocol pack only its `.Workflow.Steps` and `.DTFx.Activities`
  projects are not bodies. Bodies work from plain data that the step and activity layers serve;
- the sample package `samples/NetTiller/ThirdPartyExtension` references anything but `NetTiller.Core`, `NetTiller.Profiles` and
  `NetTiller.Templates.TextExtract`, leaves one of the three out, or declares a package, or its closure holds another
  NetTiller project, a workflow or Durable Task project, or such a package; its test project references anything but the
  sample and the shared test library, and the `NetTiller.Acme.Tests` project anything but `NetTiller.Core` and the test
  library. The sample is not one of the standalone projects and sits outside the graph of `src/`, so these rules are
  written for it, with a negative control that flags an extra reference, a missing one and a package;
- the standalone integration project `test/nettiller/Integration/Standalone` (which hosts a real ASP.NET Core
  application and a Generic Host worker to prove the guarantee,
  [section 13.6](integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone)) references anything other
  than `NetTiller.Core`, the four governance packages, `NetTiller.Resilience`, the template package, the foundation lab
  library `ContainerLab` and the shared test library, or reaches the forbidden set (through the test library too). It
  legitimately references the ASP.NET Core shared framework, so the
  web-host rule does not apply to it;
- the test library `NetTiller.TestKit` references anything but `NetTiller.Core`, the SSH and Telnet packages (not the
  RESTCONF package), `NetTiller.Drivers`, `NetTiller.Testing`, `ContainerLab.Testing` and `Ssh.Server` (besides other `ssh` projects, which it may take), or reaches the forbidden set or ASP.NET Core, or
  declares a package that would turn it into a test host (`xunit.v3.mtp-v2`, `Microsoft.Testing.*`);
- any project declares the third-party SSH server package FxSsh, or any build file pins it.

A second rule set pins the native-AOT smoke host (`NetTillerAotSmokeRuleTests`): it references exactly `NetTiller.Core`,
`NetTiller.Drivers`, `NetTiller.Health`, `NetTiller.Leasing.InMemory`, `NetTiller.Protocol.NetConf`, `NetTiller.Protocol.RestConf`,
`NetTiller.Protocol.Ssh`, `NetTiller.Protocol.Telnet`, `NetTiller.Resilience` and the four governance packages; it reaches the vendor packages only
through the umbrella and calls no vendor verb; nothing it reaches is a workflow, Durable Task or template-parsing
project; and it is published native with warnings fatal ([section 13.8](integration-tiers.md#138-the-native-aot-smoke-host)). Two
repository-wide rules complete the picture: nothing under `src/` may reference a project under `samples/`
(`ProductArchitectureRuleTests`), and a project file under `test/` compiles no source file by link (shared test code is
shared through the test library instead; `BuildSystemInvariantTests`).

The rules read what project files declare; the restore graph half of the promise is proven by
`dotnet list test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj package --include-transitive | grep -i -E 'GoldBull\.Workflow|GoldBull\.DTFx|durabletask|LLL\.'`
(which prints nothing), by inspecting the packed nuspecs, and at run time by the integration project, which asserts
that no assembly of the workflow engine or of the Durable Task stack is loaded into a process that served requests. Each
rule has a negative control that feeds a synthetic violation, so a rule that stopped matching turns the suite red instead
of passing vacuously.

#### Core boundary

`NetTiller.Core` holds the engine and the contracts: capability contexts, the experimental neutral channel contract
(`Endpoints`), configuration utilities, connections, device
type detection, the driver kernel with the one built-in platform `generic` (which also serves terminal servers), the read
engine, exceptions, the feature model, file-transfer contracts, governance seams, health counters, parsing seams,
sessions, state and inventory sources, structured data, telemetry and the transport contracts and primitives. Wire
protocols, vendor drivers and their data, the template engine, use-case profiles, health checks, resilience, lease
stores, governance features and test support are in packages of their own.

A protocol package reaches the connection that another package opened only through the neutral channel contract. The
reference rule between protocol packages is unchanged: each references `NetTiller.Core` and no other protocol package.
The purity words include `gnoi` and `grpc`, so the core names neither: a management protocol belongs to a protocol
package.

SSH and Telnet are session transports; a protocol package that is not one, RESTCONF and NETCONF today, is an endpoint protocol, and
three more rules apply to it: a public `Use...Protocol` verb reaches `AddEndpointProtocol` with the owner constant of the
package (`EndpointRegistrationRuleTests`); its log event ids lie in a block of its own inside 7000 to 7399, which is 7200 to
7299 for RESTCONF and 7100 to 7199 for NETCONF (`ProtocolLogRangeRuleTests`); and a type that can put bytes on the wire is named only in a class whose
name ends in `Exchange`, `Connection` or `Connector`, in a package that names `IDeviceOperationRunner` and calls `RunAsync`
(`GovernedOperationRuleTests`).

The `Endpoints` folder holds the neutral channel contract (`IDeviceChannelProvider`, `IDeviceChannel` and their request,
exit and capability types), which is experimental (`GBNP0005`), and the endpoint model. Of the model,
`EndpointProtocolOptions` and `EndpointLeaseGroups` stay experimental (`GBNP0003`), and so do `UpdateEndpointProtocol`,
`RemoveEndpointProtocol` and the `Endpoint` properties of the lease, the operation scope and the capability context
(`ResolvedEndpoint` itself and the `Endpoint` of the connect context are stable):

- public: `DeviceEndpointDescriptor`, `DeviceEndpointRequest`, `DeviceEndpointConnect` and its context and connection,
  `DeviceEndpointInfo`, `DeviceEndpointLease`, `IDeviceLeaseHandle`, `IDeviceEndpointRegistry`, `ResolvedEndpoint`,
  `EndpointBuilderExtensions`, `EndpointPoolOptions`, `EndpointProtocolOptions`, `EndpointLeaseGroups` and the enums;
- internal: `EndpointLeaseOpener`, `EndpointPool`, `EndpointSession`, `EndpointLeaseKey`, `EndpointPoolKey`,
  `EndpointIdentityTracker`, `DeviceEndpointRegistry`, `InertDeviceTransport` and the options validator.

The `Operations` folder is the device operation runner: the public `IDeviceOperationRunner`,
`DeviceOperationSpec`, `DeviceWriteIntent`, `DeviceOperationOutcome<T>`, `DeviceOperationScope` and `DeviceIntentText`,
and the internal `DeviceOperationRunner`. The runner owns one `EndpointLeaseOpener` per credential domain, so the
container disposes the pooled connections with it. It validates the spec, asks the command policies before the pipeline
and binds the write gate to the context as its admission, which the pipeline runs after the filters. A dry run ends
there. `DeviceIntentText` builds and checks the intent grammar `protocol verb [target] key=value ...`: a protocol key,
a lower-case verb, a target without white space, quotes, `?`, `#` or a user part in a URL, and named values with spaces,
quotes, `=` and `%` percent-encoded, at most 2048 ASCII characters. The spec itself only requires each intent to be one
line.

A stream (`OpenStreamAsync`, experimental, `GBNP0004`) has no governance path of its own. It is the work of one pipeline
pass that lasts as long as the stream: the work calls `open`, starts the `DeviceEventStream<TEvent>`, hands it out and
waits for the end of the events, so audit end, span end, health counts, connection guard, transcript flush and the
lost-lease mapping are those of a unary operation. `DeviceOperationContext.IsStream` makes the audit filter write
`Started` in either failure mode. The lease keeps its open streams and ends them before it is disposed. A source that
ignores its token blocks that disposal with no time limit.

`EndpointLeaseOpener` is the counterpart of `NetTillerClient.AcquireAndConnectAsync` for endpoints. Both take a slot from
the `IDeviceLeaseCoordinator` before they connect, under the connection guards and the connect retry policy. The opener
runs the delegate of the protocol in place of opening a session and pools in `EndpointPool`. The opener runs no operation
filters; the runner does. The one `InternalsVisibleTo` grant of Core, to `NetTiller.Core.Tests`, is unchanged.

Tests check the boundary, most of them in `test/architecture`:

- `CorePurityRuleTests` fails when a declared identifier or a string literal of the core holds the name of a vendor or of
  a protocol. The only exceptions are two files that keep the built-in redaction rules of vendor configuration
  (`Configuration/BuiltInRedactionRules.cs` and `Configuration/ConfigRedactor.cs`), each with a fixed budget of hits.
- The same allow list (`CorePurityAllowList`) pins the folders of the core, its four package references and its one
  `InternalsVisibleTo` grant.
- `CorePortRuleTests` fails on a literal `22` or `23` used as a port: a default port belongs to a protocol descriptor.
- `UseCaseFreeSurfaceTests` and `TransportPrimitivesSurfaceTests` (`NetTiller.Core.Tests`) pin that no public type or
  member of the core is named for the port-state profile and that the transport primitives are public, with no grant to a
  protocol package or its tests.

#### InternalsVisibleTo grants

A NetTiller project that grants access to its internals grants it to its own `.Tests` project. Two projects grant a second
test project: `NetTiller.DTFx.Activities` also grants `NetTiller.DTFx.Tests`, and `NetTiller.Workflow.Steps` also grants
`NetTiller.Workflow.Tests`. `NetTiller.Drivers`, `NetTiller.Testing`, the two `.Abstractions` projects and the samples grant
nothing. No project grants anything to another source project, so a package, a third party's included, builds on the
public surface. Two sets of grants are pinned by `test/architecture`: the core has exactly one (`NetTiller.Core.Tests`),
and each vendor project exactly one, to its own tests.
