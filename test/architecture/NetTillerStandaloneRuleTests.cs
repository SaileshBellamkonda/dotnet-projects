// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces that <c>NetTiller.Core</c> and <c>NetTiller.Templates.TextExtract</c> (with the engine <c>TextExtract</c> behind it) work with plain dependency
/// injection, the Generic Host and ASP.NET Core, and never need the workflow engine.
/// </summary>
/// <remarks>
/// <para>
/// The product-first rules in <see cref="ProductArchitectureRuleTests"/> allow a sanctioned nettiller -> workflow edge
/// for the product's own <c>NetTiller.Workflow*</c> siblings, so a stray reference from the standalone trio itself
/// would pass every other rule while quietly making it depend on the workflow engine. These rules close that gap:
/// </para>
/// <list type="bullet">
/// <item>the transitive project closure of every standalone NetTiller project holds no <c>Workflow</c> or <c>Workflow.*</c> project;</item>
/// <item>no project in that closure (and no shared build file) declares a package whose id names the workflow engine;</item>
/// <item>the engine <c>TextExtract</c> behind the template package declares no package at all and knows nothing of <c>NetTiller</c>;</item>
/// <item>no project in the closure references ASP.NET Core or the concrete generic host, only the DI/Options/Logging abstractions;</item>
/// <item>the standalone integration test project (<c>test/nettiller/Integration/Standalone</c>, which proves this by hosting a real ASP.NET Core application and a Generic Host
/// worker) references only <c>NetTiller.Core</c>, <c>NetTiller.Templates.TextExtract</c>, the lab library <c>ContainerLab</c> (its live tier deploys the router labs with it) and the shared test library
/// <c>NetTiller.TestKit</c>, and passes the forbidden-project and forbidden-package rules over its whole closure, lab library and test library included; it legitimately references the ASP.NET Core shared framework and the
/// container library that its tests use, so the web-host rule (d) does not apply to it;</item>
/// <item>the shared test library (<c>test/nettiller/TestKit</c>) is a plain library that references only <c>NetTiller.Core</c>, the umbrella package of the device drivers (<c>NetTiller.Drivers</c>), the two transport packages (its live tier
/// and its probes build a real client) and the shared Docker test library, and passes rules (a), (b) and (d) itself, so no project that uses it can reach the workflow engine, the DTFx product or ASP.NET Core
/// through it; a project that uses it also reaches the SSH package, which is why the Telnet package, not the Telnet test project, is the subject of the rule that keeps SSH out of a
/// Telnet-only deployment;</item>
/// <item>the wire-protocol plugin packages (<c>NetTiller.Protocol.*</c>) reference only <c>NetTiller.Core</c>, are reached by no standalone NetTiller project but their own
/// tests (so the core and the plugins depend on one another in one direction only), and the SSH library is declared by the SSH package alone; the Telnet package declares no package;</item>
/// <item>the test project of a plugin references only that plugin and the shared test library and passes the forbidden-project and forbidden-package rules over its
/// whole closure;</item>
/// <item>the gNMI package (<c>NetTiller.Protocol.Gnmi</c>) references only <c>NetTiller.Core</c> and declares exactly three packages, those of gRPC and protobuf, and keeps the code generator private; its test project may also
/// reference the deny lists (<c>NetTiller.Governance.DenyLists</c>), to prove that installed deny lists refuse a device operation;</item>
/// <item>the use-case profiles package (<c>NetTiller.Profiles</c>) is a standalone project like the others, references only <c>NetTiller.Core</c> and declares no package, so what it adds to
/// the weight of a consumer is itself (rule (h));</item>
/// <item>the inventory package (<c>NetTiller.Inventory</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares no package, so it adds nothing to the weight of a consumer that the core does not already carry;</item>
/// <item>the Nautobot inventory source (<c>NetTiller.Inventory.Nautobot</c>) references only <c>NetTiller.Core</c> and <c>NetTiller.Inventory</c> and declares no package;</item>
/// <item>the NetBox inventory source (<c>NetTiller.Inventory.NetBox</c>) references only <c>NetTiller.Core</c> and <c>NetTiller.Inventory</c> and declares no package;</item>
/// <item>the in-memory lease store package (<c>NetTiller.Leasing.InMemory</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares no package, so it adds nothing to the weight of a consumer that the core does not already carry;</item>
/// <item>the configuration archive package (<c>NetTiller.Management.Archive</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares no package, so archiving needs no database and no engine;</item>
/// <item>the PostgreSQL lease store package (<c>NetTiller.Leasing.PostgreSQL</c>) is a standalone project too, references only <c>NetTiller.Core</c> and the foundation <c>PostgreSQL</c> project and declares no package of its own;</item>
/// <item>the PostgreSQL store of the configuration archive (<c>NetTiller.Management.Archive.PostgreSQL</c>) is a standalone project too, references only <c>NetTiller.Core</c>, the archive package and the foundation <c>PostgreSQL</c> project and declares no package of its own;</item>
/// <item>the compliance package (<c>NetTiller.Management.Compliance</c>) is a standalone project too, references only <c>NetTiller.Core</c> and the archive package and declares no package, so checking a configuration needs no database, engine or parser library;</item>
/// <item>the baseline rules package (<c>NetTiller.Management.Compliance.Baselines</c>) is a standalone project too, references only the compliance package and declares no package, so the rules are a choice of the consumer and add nothing else;</item>
/// <item>the health package (<c>NetTiller.Health</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares exactly one package, the abstractions of the health checks, so a consumer that does not add it does not carry that package;</item>
/// <item>the resilience package (<c>NetTiller.Resilience</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares no package, so it adds nothing to the weight of a consumer that the core does not already carry;</item>
/// <item>the test-support package (<c>NetTiller.Testing</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares exactly one package, the abstractions of dependency injection, so a test project that adds it carries no test framework, protocol package or wire library;</item>
/// <item>each governance package (<c>NetTiller.Governance.*</c>, found by name below <c>src/nettiller</c>) is a standalone project too: it references only <c>NetTiller.Core</c>, so never another governance package, and declares no package;</item>
/// <item>the bodies of the workflow and Durable Task layers, found by name (a <c>NetTiller</c> project with a <c>Workflow</c> or <c>DTFx</c> segment that is not a <c>.Steps</c> or <c>.Activities</c> layer: <c>NetTiller.Workflow</c>,
/// <c>NetTiller.Workflow.Abstractions</c>, <c>NetTiller.DTFx</c>, <c>NetTiller.DTFx.Abstractions</c> and the same layers of every pack, a protocol pack included; only the step layer and the activity layer of a protocol pack, which rule (g) governs, are no bodies), reach neither <c>NetTiller.Core</c>
/// nor <c>NetTiller.Profiles</c> nor the core of a pack nor a step or activity layer: they work from plain data that the step and activity layers serve (rule (i));</item>
/// <item>the sample third-party plugin (<c>samples/NetTiller/ThirdPartyExtension</c>), which proves that a plugin written outside the product stands on the public surface of the product alone, references exactly
/// <c>NetTiller.Core</c>, <c>NetTiller.Profiles</c> and <c>NetTiller.Templates.TextExtract</c> (the core and the two packages whose seams it uses) and declares no package, and its test project references only the sample and the
/// shared test library and passes the same closure rules as the tests of the two protocol plugins (rule (j)).</item>
/// </list>
/// <para>
/// The rules read what project files declare and cannot see a NuGet package's own dependencies; the restore-graph half of
/// the guarantee is proven by <c>dotnet list package --include-transitive</c>, <c>obj/project.assets.json</c> and the
/// packed nuspecs. Each rule also has a negative control below that feeds a synthetic graph holding a deliberate
/// violation, so a rule that silently stopped matching would turn the suite red instead of passing vacuously.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class NetTillerStandaloneRuleTests
{
	private const string INTEGRATION_PROJECT_PATH = "test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj";

	private const string TEST_KIT_PROJECT_PATH = "test/nettiller/TestKit/NetTiller.TestKit.csproj";

	private const string TEST_KIT_PROJECT_NAME = "NetTiller.TestKit";

	private const string SSH_PROTOCOL_NAME = "NetTiller.Protocol.Ssh";

	private const string TELNET_PROTOCOL_NAME = "NetTiller.Protocol.Telnet";

	private const string SSH_PROTOCOL_TESTS_PATH = "test/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.Tests.csproj";

	private const string TELNET_PROTOCOL_TESTS_PATH = "test/nettiller/Protocol/Telnet/NetTiller.Protocol.Telnet.Tests.csproj";

	private const string SSH_LIBRARY_PACKAGE = "SSH.NET";

	private const string TESTING_PROJECT_NAME = "NetTiller.Testing";

	private const string DEPENDENCY_INJECTION_PACKAGE = "Microsoft.Extensions.DependencyInjection.Abstractions";

	private const string SSH_SERVER_PACKAGE = "FxSsh";

	private const string PROFILES_PROJECT_NAME = "NetTiller.Profiles";

	private const string LEASING_IN_MEMORY_PROJECT_NAME = "NetTiller.Leasing.InMemory";

	private const string LEASING_POSTGRESQL_PROJECT_NAME = "NetTiller.Leasing.PostgreSQL";

	private const string CONFIG_ARCHIVE_PROJECT_NAME = "NetTiller.Management.Archive";

	private const string CONFIG_ARCHIVE_POSTGRESQL_PROJECT_NAME = "NetTiller.Management.Archive.PostgreSQL";

	private const string COMPLIANCE_PROJECT_NAME = "NetTiller.Management.Compliance";

	private const string COMPLIANCE_BASELINES_PROJECT_NAME = "NetTiller.Management.Compliance.Baselines";

	private const string COMPLIANCE_WORKFLOW_PROJECT_NAME = "NetTiller.Management.Compliance.Workflow";

	private const string COMPLIANCE_DTFX_PROJECT_NAME = "NetTiller.Management.Compliance.DTFx";

	private const string HEALTH_PROJECT_NAME = "NetTiller.Health";

	private const string INVENTORY_PROJECT_NAME = "NetTiller.Inventory";

	private const string INVENTORY_NAUTOBOT_PROJECT_NAME = "NetTiller.Inventory.Nautobot";

	private const string INVENTORY_NETBOX_PROJECT_NAME = "NetTiller.Inventory.NetBox";

	private const string RESILIENCE_PROJECT_NAME = "NetTiller.Resilience";

	private const string APPROVAL_PROJECT_NAME = "NetTiller.Governance.Approval";

	private const string AUDIT_CHAIN_PROJECT_NAME = "NetTiller.Governance.AuditChain";

	private const string DENY_LISTS_PROJECT_NAME = "NetTiller.Governance.DenyLists";

	private const string POLICY_ENGINE_PROJECT_NAME = "NetTiller.Governance.PolicyEngine";

	private const string HEALTH_CHECKS_PACKAGE = "Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions";

	private const string TEMPLATES_PROJECT_NAME = "NetTiller.Templates.TextExtract";

	private const string SAMPLE_NAME = "NetTiller.Sample";

	private const string SAMPLE_PROJECT_PATH = "samples/NetTiller/ThirdPartyExtension/NetTiller.Sample.csproj";

	private const string SAMPLE_TESTS_PATH = "test/nettiller/Samples/NetTiller.Sample.Tests/NetTiller.Sample.Tests.csproj";

	private const string ACME_TESTS_NAME = "NetTiller.Acme.Tests";

	private const string ACME_TESTS_PATH = "test/nettiller/Acme/NetTiller.Acme.Tests.csproj";

	private static readonly ImmutableArray<string> AllowedProfilesReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedLeasingInMemoryReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedLeasingPostgreSqlReferences = ["NetTiller.Core", "PostgreSQL"];

	private static readonly ImmutableArray<string> AllowedConfigArchiveReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedConfigArchivePostgreSqlReferences = ["NetTiller.Core", CONFIG_ARCHIVE_PROJECT_NAME, "PostgreSQL"];

	private static readonly ImmutableArray<string> AllowedComplianceReferences = ["NetTiller.Core", CONFIG_ARCHIVE_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedComplianceBaselinesReferences = [COMPLIANCE_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedComplianceWorkflowAbstractionsReferences = ["NetTiller.Workflow.Abstractions"];

	private static readonly ImmutableArray<string> AllowedComplianceWorkflowReferences = [COMPLIANCE_WORKFLOW_PROJECT_NAME + ".Abstractions", "Workflow"];

	private static readonly ImmutableArray<string> AllowedComplianceWorkflowStepsReferences =
	[
		COMPLIANCE_PROJECT_NAME, COMPLIANCE_WORKFLOW_PROJECT_NAME, COMPLIANCE_WORKFLOW_PROJECT_NAME + ".Abstractions", "NetTiller.Core", "NetTiller.Workflow.Abstractions", "NetTiller.Workflow.Steps", "Workflow",
	];

	private static readonly ImmutableArray<string> AllowedComplianceDtfxAbstractionsReferences = ["DTFx.Core", "NetTiller.DTFx.Abstractions"];

	private static readonly ImmutableArray<string> AllowedComplianceDtfxReferences = [COMPLIANCE_DTFX_PROJECT_NAME + ".Abstractions", "DTFx.Core"];

	private static readonly ImmutableArray<string> AllowedComplianceDtfxActivitiesReferences =
	[
		COMPLIANCE_PROJECT_NAME, COMPLIANCE_DTFX_PROJECT_NAME, COMPLIANCE_DTFX_PROJECT_NAME + ".Abstractions", "NetTiller.Core", "NetTiller.DTFx.Abstractions", "NetTiller.DTFx.Activities", "DTFx.Core",
	];

	private static readonly ImmutableArray<string> AllowedHealthReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedInventoryReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedInventoryNautobotReferences = ["NetTiller.Core", "NetTiller.Inventory"];

	private static readonly ImmutableArray<string> AllowedInventoryNetBoxReferences = ["NetTiller.Core", "NetTiller.Inventory"];

	private static readonly ImmutableArray<string> AllowedResilienceReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedTestingReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedGovernanceReferences = ["NetTiller.Core"];

	/// <summary>
	/// The governance packages, written out: the rule finds them by name, so these are the names it must find, and no other.
	/// </summary>
	private static readonly ImmutableArray<string> GovernanceProjectNames = [APPROVAL_PROJECT_NAME, AUDIT_CHAIN_PROJECT_NAME, DENY_LISTS_PROJECT_NAME, POLICY_ENGINE_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedSampleReferences = ["NetTiller.Core", PROFILES_PROJECT_NAME, TEMPLATES_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedSampleTestsReferences = [SAMPLE_NAME, TEST_KIT_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedAcmeTestsReferences = ["NetTiller.Core", TEST_KIT_PROJECT_NAME];

	/// <summary>
	/// The bodies of the built-in layers, written out: the rule finds bodies by name, so these are the names it must find at least.
	/// </summary>
	private static readonly ImmutableArray<string> BodyProjectNames = ["NetTiller.Workflow", "NetTiller.Workflow.Abstractions", "NetTiller.DTFx", "NetTiller.DTFx.Abstractions"];

	private static readonly ImmutableArray<string> AllowedProtocolReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedGnmiPackages = ["Google.Protobuf", "Grpc.Net.Client", "Grpc.Tools"];

	private static readonly ImmutableArray<string> AllowedSshProtocolTestsReferences = ["Berth", SSH_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedTelnetProtocolTestsReferences = [TELNET_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME];

	// One project more than the other protocol test projects: the deny lists are a governance package on the core alone, and the gNMI tests use them to prove that a reboot is refused when they are installed.
	private static readonly ImmutableArray<string> AllowedGnmiProtocolTestsReferences = [GNMI_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, DENY_LISTS_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedIntegrationReferences = ["Berth", "ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract", TEST_KIT_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedTestKitReferences = ["Berth", "ContainerLab.Testing", "NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Drivers", TESTING_PROJECT_NAME, "Ssh.Server"];

	/// <summary>
	/// Verifies that the standalone NetTiller projects are derived from the project files: at least the core, the health package, the inventory package, the in-memory and PostgreSQL lease store packages, the compliance package and its baseline rules, the configuration archive package, the profiles package, the template package, the two protocol plugins, the container-lab
	/// bridge, the test-support package, the governance packages, and none of the engine-facing projects. Without this guard, a rename or a move would leave every rule below iterating an empty set and passing vacuously.
	/// </summary>
	[Fact]
	public void NetTillerProjects_ShouldBeDiscovered()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		string[] required = ["NetTiller.Core", HEALTH_PROJECT_NAME, INVENTORY_PROJECT_NAME, INVENTORY_NAUTOBOT_PROJECT_NAME, INVENTORY_NETBOX_PROJECT_NAME, RESILIENCE_PROJECT_NAME, APPROVAL_PROJECT_NAME, AUDIT_CHAIN_PROJECT_NAME, DENY_LISTS_PROJECT_NAME, POLICY_ENGINE_PROJECT_NAME, LEASING_IN_MEMORY_PROJECT_NAME, LEASING_POSTGRESQL_PROJECT_NAME, CONFIG_ARCHIVE_PROJECT_NAME, COMPLIANCE_PROJECT_NAME, COMPLIANCE_BASELINES_PROJECT_NAME, PROFILES_PROJECT_NAME, TEMPLATES_PROJECT_NAME, SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME, "NetTiller.ContainerLab", TESTING_PROJECT_NAME];
		List<string> violations =
		[
			.. required
				.Where(static name => !NetTillerStandaloneRules.NetTillerProjects.Contains(name, StringComparer.Ordinal))
				.Select(static name => $"{name} was not derived from the project files under src/nettiller"),
			.. NetTillerStandaloneRules.NetTillerProjects
				.Where(name => graph.Find(name) is null)
				.Select(static name => $"{name} was not found under src/"),
			.. NetTillerStandaloneRules.NetTillerProjects
				.Where(static name => name.Contains(".Workflow", StringComparison.Ordinal) || name.Contains(".DTFx", StringComparison.Ordinal))
				.Select(static name => $"{name} is an engine-facing project and must not be derived as standalone"),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Standalone NetTiller projects missing from the graph", violations));
	}

	/// <summary>
	/// Verifies the derivation on fixtures: a project file below <c>src/nettiller</c> is picked up by its file name (an upper-case extension too), and the ones below a <c>Workflow</c> or <c>DTFx</c> folder, with such a name segment, outside
	/// <c>src/nettiller</c> or not project files are not. A folder or a name segment that only differs in case from an engine one is not an engine one, a folder without a project file counts for nothing, and the order is ordinal without repeats.
	/// </summary>
	[Fact]
	public void DeriveNetTillerProjects_OnFixtures_PicksUpExtrasAndExcludesTheEngineFacingOnes()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Drivers/NetTiller.Drivers.csproj",
			"src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj",
			"src/nettiller/Governance/NetTiller.Governance.csproj",
			"src/nettiller/Management/State/NetTiller.Management.State.csproj",
			"src/nettiller/Workflowish/NetTiller.Workflowish.csproj",
			"src/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.csproj",
			"src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj",
			"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
			"src/nettiller/Protocol/NetConf/Workflow/Steps/NetTiller.Protocol.NetConf.Workflow.Steps.csproj",
			"src/nettiller/Odd/NetTiller.Odd.DTFx.csproj",
			"src/nettiller/Core/Workflow/NetTiller.Core.Helper.csproj",
			"src/nettiller/Quiet/workflow/NetTiller.Quiet.Helper.csproj",
			"src/nettiller/Quiet/NetTiller.Quiet.workflow.csproj",
			"src/nettiller/Upper/NetTiller.Upper.CSPROJ",
			"src/nettiller/NetTiller/bin/Release/readme.txt",
			"src/nettiller\\Protocol\\Ssh\\NetTiller.Protocol.Ssh.csproj",
			"src/workflow/Workflow/Workflow.csproj",
			"samples/NetTiller/ThirdPartyExtension/NetTiller.Sample.csproj",
			"src/nettiller/Core/NetTiller.Core.csproj",
		];

		// Act
		ImmutableArray<string> projects = NetTillerStandaloneRules.DeriveNetTillerProjects(paths);

		// Assert
		Assert.Equal(["NetTiller.Core", "NetTiller.Drivers", "NetTiller.Drivers.Acme", "NetTiller.Governance", "NetTiller.Management.State", "NetTiller.Protocol.Ssh", "NetTiller.Quiet.Helper", "NetTiller.Quiet.workflow", "NetTiller.Upper", "NetTiller.Workflowish"], projects);
	}

	/// <summary>
	/// Verifies that the standalone projects derived from the tree hold the umbrella package of the drivers and every vendor driver project, and no other project that starts like them, so the rules that iterate the derived list hold the drivers to the
	/// same budget as the core. The derivation is by path; the exact set (the umbrella and eleven vendors) is pinned here so that a project that silently dropped out of the list is a finding.
	/// </summary>
	[Fact]
	public void NetTillerProjects_ShouldHoldTheUmbrellaAndEveryVendorDriverProject()
	{
		// Act
		string[] drivers = [.. NetTillerStandaloneRules.NetTillerProjects.Where(static name => name.StartsWith("NetTiller.Drivers", StringComparison.Ordinal))];

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers",
				"NetTiller.Drivers.Arista",
				"NetTiller.Drivers.Cisco",
				"NetTiller.Drivers.Fortinet",
				"NetTiller.Drivers.Frr",
				"NetTiller.Drivers.Huawei",
				"NetTiller.Drivers.Juniper",
				"NetTiller.Drivers.Linux",
				"NetTiller.Drivers.MikroTik",
				"NetTiller.Drivers.Nokia",
				"NetTiller.Drivers.PaloAlto",
				"NetTiller.Drivers.Vyos",
			],
			drivers);
	}

	/// <summary>
	/// Verifies that the engine folders of the project files below <c>src/nettiller</c> and the engine segments of their names agree, on the tree and on fixtures: a project below a <c>Workflow</c> or <c>DTFx</c> folder
	/// has an engine segment in its name, a project with an engine segment in its name sits below such a folder, the engine folder of a pack sits directly under a folder that holds a project (the core of the pack, not an
	/// ancestor of it), and the built-in engine folders hold the built-in layers (<c>NetTiller.Workflow[.*]</c>, <c>NetTiller.DTFx[.*]</c>) and no pack. This is what lets the derivation of the standalone projects exclude by folder or by name alike.
	/// </summary>
	[Fact]
	public void EngineFolderRule_ShouldFlagAFolderAndANameThatDisagreeAndAMisplacedEngineFolder()
	{
		// Arrange
		string[] clean =
		[
			"src/nettiller/Workflow/NetTiller.Workflow.csproj",
			"src/nettiller/Workflow/Abstractions/NetTiller.Workflow.Abstractions.csproj",
			"src/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.csproj",
			"src/nettiller/DTFx/NetTiller.DTFx.csproj",
			"src/nettiller/DTFx/Abstractions/NetTiller.DTFx.Abstractions.csproj",
			"src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj",
			"src/nettiller/Governance/NetTiller.Governance.csproj",
			"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
			"src/nettiller/Management/State/NetTiller.Management.State.csproj",
			"src/nettiller/Management/State/DTFx/Activities/NetTiller.Management.State.DTFx.Activities.csproj",
			"src/nettiller\\Protocol\\NetConf\\NetTiller.Protocol.NetConf.csproj",
			"src/nettiller/Protocol/NetConf/Workflow/NetTiller.Protocol.NetConf.Workflow.csproj",
			"src/nettiller/Quiet/workflow/NetTiller.Quiet.workflow.csproj",
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Core/bin/Release/readme.txt",
			"src/other/Workflow/NetTiller.Other.csproj",
		];
		string[] dirty =
		[
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Core/Workflow/NetTiller.Core.Helper.csproj",
			"src/nettiller/Core/Deep/Workflow/NetTiller.Core.Deep.Workflow.csproj",
			"src/nettiller/DTFx/NetTiller.Workflow.Odd.csproj",
			"src/nettiller/Odd/NetTiller.Odd.Workflow.csproj",
			"src/nettiller/Odd/NetTiller.Odd.Workflow.csproj",
			"src/nettiller/Orphan/Sub/DTFx/NetTiller.Orphan.Sub.DTFx.csproj",
			"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj",
			"src/nettiller/Workflow/Governance/NetTiller.Governance.Workflow.Steps.csproj",
			"src/nettiller/Workflow/NetTiller.Odd.csproj",
			"src/nettiller/Workflow/NetTiller.Workflowish.csproj",
		];

		// Act
		List<string> onTree = NetTillerStandaloneRules.FindEngineFolderMismatches(RepositoryFiles.Enumerate(ProjectReferenceGraph.Instance.RepositoryRoot, "src/nettiller"));
		List<string> forClean = NetTillerStandaloneRules.FindEngineFolderMismatches(clean);
		List<string> forDirty = NetTillerStandaloneRules.FindEngineFolderMismatches(dirty);

		// Assert
		Assert.True(onTree.Count == 0, ViolationMessage.Describe("Project files whose engine folder and engine name segment disagree", onTree));
		Assert.Empty(forClean);
		AssertLines(
			[
				"src/nettiller/Core/Deep/Workflow/NetTiller.Core.Deep.Workflow.csproj: the Workflow folder is not directly under src/nettiller or under a folder that holds a project",
				"src/nettiller/Core/Workflow/NetTiller.Core.Helper.csproj: sits below the Workflow folder but its name has no Workflow or DTFx segment",
				"src/nettiller/DTFx/NetTiller.Workflow.Odd.csproj: below the built-in DTFx folder only NetTiller.DTFx and its layers (NetTiller.DTFx.*) belong",
				"src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj: the Workflow folder is not directly under src/nettiller or under a folder that holds a project",
				"src/nettiller/Odd/NetTiller.Odd.Workflow.csproj: has a Workflow or DTFx name segment but sits outside a Workflow or DTFx folder",
				"src/nettiller/Orphan/Sub/DTFx/NetTiller.Orphan.Sub.DTFx.csproj: the DTFx folder is not directly under src/nettiller or under a folder that holds a project",
				"src/nettiller/Workflow/Governance/NetTiller.Governance.Workflow.Steps.csproj: below the built-in Workflow folder only NetTiller.Workflow and its layers (NetTiller.Workflow.*) belong",
				"src/nettiller/Workflow/NetTiller.Odd.csproj: sits below the Workflow folder but its name has no Workflow or DTFx segment",
				"src/nettiller/Workflow/NetTiller.Odd.csproj: below the built-in Workflow folder only NetTiller.Workflow and its layers (NetTiller.Workflow.*) belong",
				"src/nettiller/Workflow/NetTiller.Workflowish.csproj: sits below the Workflow folder but its name has no Workflow or DTFx segment",
				"src/nettiller/Workflow/NetTiller.Workflowish.csproj: below the built-in Workflow folder only NetTiller.Workflow and its layers (NetTiller.Workflow.*) belong",
			],
			forDirty);
	}

	/// <summary>
	/// Verifies that the closure walk actually reaches what the projects depend on. An empty closure would make rule
	/// (a) below vacuous for <c>NetTiller.Templates.TextExtract</c>, the only standalone project with a <c>ProjectReference</c> at all.
	/// </summary>
	[Fact]
	public void NetTillerTemplatesClosure_ShouldContainTheProjectsItDeclares()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		CentralReferences central = LoadCentralReferences(graph);

		// Act
		HashSet<string> templates = NamesOf(NetTillerStandaloneRules.ClosureOf(graph, graph.Find("NetTiller.Templates.TextExtract")!, central));

		// Assert
		Assert.Contains("NetTiller.Core", templates);
		Assert.Contains("TextExtract", templates);
	}

	/// <summary>
	/// Everything a closure rule needs to examine one project that lives outside <c>src/</c>: the graph holding it and the <c>test/</c> projects it reaches next to the <c>src/</c> projects,
	/// the project itself, the shared build file items that apply to them and the manifests of every project.
	/// </summary>
	/// <param name="Graph">The graph of <c>src/</c> plus the loaded <c>test/</c> projects.</param>
	/// <param name="Root">The project the closure starts from.</param>
	/// <param name="Central">The centrally injected items of the loaded <c>test/</c> projects' ancestry and of the shared build files.</param>
	/// <param name="Manifests">The manifests keyed by project name.</param>
	private sealed record TestProjectClosure(ProjectReferenceGraph Graph, ProjectNode Root, CentralReferences Central, IReadOnlyDictionary<string, ProjectManifest> Manifests);

	private static TestProjectClosure LoadTestProjectClosure(string projectPath)
	{
		ProjectReferenceGraph srcGraph = ProjectReferenceGraph.Instance;
		string repositoryRoot = srcGraph.RepositoryRoot;
		List<ProjectNode> tree = NetTillerStandaloneRules.LoadTestProjectTree(repositoryRoot, projectPath);
		ProjectNode root = tree.Single(project => string.Equals(project.RelativePath, projectPath, StringComparison.Ordinal));
		List<string> projectFiles = [.. tree.Select(project => Path.Combine(repositoryRoot, project.RelativePath))];
		Dictionary<string, ProjectManifest> manifests = new(NetTillerStandaloneRules.LoadManifests(srcGraph), StringComparer.Ordinal);

		foreach (ProjectNode project in tree)
		{
			manifests[project.Name] = NetTillerStandaloneRules.LoadManifest(Path.Combine(repositoryRoot, project.RelativePath));
		}

		return new TestProjectClosure(
			ProjectReferenceGraph.Create(repositoryRoot, [.. srcGraph.Projects, .. tree]),
			root,
			NetTillerStandaloneRules.LoadCentralReferences(repositoryRoot, projectFiles),
			manifests);
	}

	/// <summary>
	/// What a closure rule needs to examine a project that references the sample plugin or is the sample plugin: the graph of <c>src/</c> and the <c>test/</c> projects it reaches plus the sample, the project the closure
	/// starts from, the shared build file items that apply to them and the manifests of every project.
	/// </summary>
	/// <param name="Graph">The graph of <c>src/</c>, the loaded <c>test/</c> projects and the sample.</param>
	/// <param name="Root">The project the closure starts from.</param>
	/// <param name="Central">The centrally injected items of the ancestry of the loaded projects and of the shared build files.</param>
	/// <param name="Manifests">The manifests keyed by project name.</param>
	private sealed record SampleClosure(ProjectReferenceGraph Graph, ProjectNode Root, CentralReferences Central, IReadOnlyDictionary<string, ProjectManifest> Manifests);

	// The loader of the test projects follows the references that point below test/, so the sample under samples/ is loaded here and added to the graph: without it the walk would stop at the edge to the sample.
	private static SampleClosure LoadSampleClosure(string rootPath)
	{
		ProjectReferenceGraph srcGraph = ProjectReferenceGraph.Instance;
		string repositoryRoot = srcGraph.RepositoryRoot;
		List<ProjectNode> tree = NetTillerStandaloneRules.LoadTestProjectTree(repositoryRoot, SAMPLE_TESTS_PATH);
		ProjectNode sample = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SAMPLE_PROJECT_PATH);
		List<ProjectNode> loaded = [.. tree, sample];
		Dictionary<string, ProjectManifest> manifests = new(NetTillerStandaloneRules.LoadManifests(srcGraph), StringComparer.Ordinal);

		foreach (ProjectNode project in loaded)
		{
			manifests[project.Name] = NetTillerStandaloneRules.LoadManifest(Path.Combine(repositoryRoot, project.RelativePath));
		}

		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(repositoryRoot, [.. srcGraph.Projects, .. loaded]);
		ProjectNode root = loaded.Single(project => string.Equals(project.RelativePath, rootPath, StringComparison.Ordinal));
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(repositoryRoot, loaded.Select(project => Path.Combine(repositoryRoot, project.RelativePath)));

		return new SampleClosure(graph, root, central, manifests);
	}

	private static IEnumerable<ProjectNode> NetTillerProjects(ProjectReferenceGraph graph) =>
		graph.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name));

	private static IEnumerable<ProjectNode> ProtocolPackages(ProjectReferenceGraph graph) =>
		graph.Projects.Where(static project => NetTillerStandaloneRules.IsProtocolProject(project.Name));

	private static CentralReferences LoadCentralReferences(ProjectReferenceGraph graph) =>
		NetTillerStandaloneRules.LoadCentralReferences(
			graph.RepositoryRoot,
			NetTillerProjects(graph).Select(project => Path.Combine(graph.RepositoryRoot, project.RelativePath)));

	private static HashSet<string> NamesOf(IEnumerable<ProjectNode> projects) =>
		new(projects.Select(static project => project.Name), StringComparer.Ordinal);

	/// <summary>
	/// Asserts that the lines that a rule produced are the expected lines, in the same order and with the same repeats. A failure names every line that is missing and every line that is unexpected and, always, the order the rule produced.
	/// </summary>
	/// <param name="expected">The expected lines, in the order the rule orders them.</param>
	/// <param name="actual">The lines that the rule produced.</param>
	private static void AssertLines(IEnumerable<string> expected, IEnumerable<string> actual)
	{
		List<string> expectedLines = [.. expected];
		List<string> actualLines = [.. actual];
		List<string> missing = [.. expectedLines.Except(actualLines, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		List<string> unexpected = [.. actualLines.Except(expectedLines, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		Assert.True(
			expectedLines.SequenceEqual(actualLines, StringComparer.Ordinal),
			$"{ViolationMessage.Describe("Expected lines that are missing", missing)}{Environment.NewLine}{ViolationMessage.Describe("Lines that are not expected", unexpected)}{Environment.NewLine}{ViolationMessage.Describe("Lines the rule produced, in order", actualLines)}");
	}

	private static ProjectNode Node(string name, params IEnumerable<string> references) =>
		new(
			name,
			$"src/synthetic/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static ProjectReferenceGraph GraphOf(params IEnumerable<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", [.. nodes]);

	private static ProjectManifest Packages(params IEnumerable<string> packageIds) => new([.. packageIds], [], null);

	private static List<string> FindForbiddenPackages(ProjectReferenceGraph graph, ProjectNode root, Dictionary<string, ProjectManifest> manifests) =>
		NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [root], CentralReferences.None, manifests);

	private static List<string> FindWebHost(ProjectReferenceGraph graph, ProjectNode root, Dictionary<string, ProjectManifest> manifests) =>
		NetTillerStandaloneRules.FindWebHostReferences(graph, [root], CentralReferences.None, manifests);
}
