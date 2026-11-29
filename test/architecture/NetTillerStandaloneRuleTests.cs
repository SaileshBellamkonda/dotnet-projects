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
/// <c>NetTiller.TestKit</c>, and passes the forbidden-project and forbidden-package rules over its whole closure, lab library and test library included; it legitimately references the ASP.NET Core shared framework and the FxSsh and
/// Testcontainers packages that its tests use, so the web-host rule (d) does not apply to it;</item>
/// <item>the shared test library (<c>test/nettiller/TestKit</c>) is a plain library that references only <c>NetTiller.Core</c>, the umbrella package of the device drivers (<c>NetTiller.Drivers</c>), the two transport packages (its live tier
/// and its probes build a real client) and the shared Docker test library, and passes rules (a), (b) and (d) itself, so no project that uses it can reach the workflow engine, the DTFx product or ASP.NET Core
/// through it; a project that uses it also reaches the SSH package, which is why the Telnet package, not the Telnet test project, is the subject of the rule that keeps SSH out of a
/// Telnet-only deployment;</item>
/// <item>the wire-protocol plugin packages (<c>NetTiller.Protocol.*</c>) reference only <c>NetTiller.Core</c>, are reached by no standalone NetTiller project but their own
/// tests (so the core and the plugins depend on one another in one direction only), and the SSH library is declared by the SSH package alone; the Telnet package declares no package;</item>
/// <item>the test project of a plugin references only that plugin and the shared test library and passes the forbidden-project and forbidden-package rules over its
/// whole closure;</item>
/// <item>the use-case profiles package (<c>NetTiller.Profiles</c>) is a standalone project like the others, references only <c>NetTiller.Core</c> and declares no package, so what it adds to
/// the weight of a consumer is itself (rule (h));</item>
/// <item>the in-memory lease store package (<c>NetTiller.Leasing.InMemory</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares no package, so it adds nothing to the weight of a consumer that the core does not already carry;</item>
/// <item>the health package (<c>NetTiller.Health</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares exactly one package, the abstractions of the health checks, so a consumer that does not add it does not carry that package;</item>
/// <item>the resilience package (<c>NetTiller.Resilience</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares no package, so it adds nothing to the weight of a consumer that the core does not already carry;</item>
/// <item>the test-support package (<c>NetTiller.Testing</c>) is a standalone project too, references only <c>NetTiller.Core</c> and declares exactly one package, the abstractions of dependency injection, so a test project that adds it carries no test framework, protocol package or wire library;</item>
/// <item>each governance package (<c>NetTiller.Governance.*</c>, found by name below <c>src/nettiller</c>) is a standalone project too: it references only <c>NetTiller.Core</c>, so never another governance package, and declares no package;</item>
/// <item>the bodies of the workflow and Durable Task layers, found by name (a <c>NetTiller</c> project with a <c>Workflow</c> or <c>DTFx</c> segment that is not a <c>.Steps</c> or <c>.Activities</c> layer: <c>NetTiller.Workflow</c>,
/// <c>NetTiller.Workflow.Abstractions</c>, <c>NetTiller.DTFx</c>, <c>NetTiller.DTFx.Abstractions</c> and the same layers of every pack, a protocol pack included; only the step layer and the activity layer of a protocol pack, which rule (g) governs, are no bodies), reach neither <c>NetTiller.Core</c>
/// nor <c>NetTiller.Profiles</c> nor the core of a pack nor a step or activity layer: they work from plain data that the step and activity layers serve (rule (i));</item>
/// <item>the sample third-party plugin (<c>samples/NetTiller.Sample</c>), which proves that a plugin written outside the product stands on the public surface of the product alone, references exactly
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
public class NetTillerStandaloneRuleTests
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

	private const string HEALTH_PROJECT_NAME = "NetTiller.Health";

	private const string RESILIENCE_PROJECT_NAME = "NetTiller.Resilience";

	private const string APPROVAL_PROJECT_NAME = "NetTiller.Governance.Approval";

	private const string AUDIT_CHAIN_PROJECT_NAME = "NetTiller.Governance.AuditChain";

	private const string DENY_LISTS_PROJECT_NAME = "NetTiller.Governance.DenyLists";

	private const string POLICY_ENGINE_PROJECT_NAME = "NetTiller.Governance.PolicyEngine";

	private const string HEALTH_CHECKS_PACKAGE = "Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions";

	private const string TEMPLATES_PROJECT_NAME = "NetTiller.Templates.TextExtract";

	private const string SAMPLE_NAME = "NetTiller.Sample";

	private const string SAMPLE_PROJECT_PATH = "samples/NetTiller.Sample/NetTiller.Sample.csproj";

	private const string SAMPLE_TESTS_PATH = "test/nettiller/Samples/NetTiller.Sample.Tests/NetTiller.Sample.Tests.csproj";

	private const string ACME_TESTS_NAME = "NetTiller.Acme.Tests";

	private const string ACME_TESTS_PATH = "test/nettiller/Acme/NetTiller.Acme.Tests.csproj";

	private static readonly ImmutableArray<string> AllowedProfilesReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedLeasingInMemoryReferences = ["NetTiller.Core"];

	private static readonly ImmutableArray<string> AllowedHealthReferences = ["NetTiller.Core"];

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

	private static readonly ImmutableArray<string> AllowedSshProtocolTestsReferences = [SSH_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedTelnetProtocolTestsReferences = [TELNET_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedIntegrationReferences = ["ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract", TEST_KIT_PROJECT_NAME];

	private static readonly ImmutableArray<string> AllowedTestKitReferences = ["ContainerLab.Testing", "NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Drivers", TESTING_PROJECT_NAME];

	/// <summary>
	/// Verifies that the standalone NetTiller projects are derived from the project files: at least the core, the health package, the in-memory lease store package, the profiles package, the template package, the two protocol plugins, the container-lab
	/// bridge, the test-support package, the governance packages, and none of the engine-facing projects. Without this guard, a rename or a move would leave every rule below iterating an empty set and passing vacuously.
	/// </summary>
	[Fact]
	public void NetTillerProjects_ShouldBeDiscovered()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		string[] required = ["NetTiller.Core", HEALTH_PROJECT_NAME, RESILIENCE_PROJECT_NAME, APPROVAL_PROJECT_NAME, AUDIT_CHAIN_PROJECT_NAME, DENY_LISTS_PROJECT_NAME, POLICY_ENGINE_PROJECT_NAME, LEASING_IN_MEMORY_PROJECT_NAME, PROFILES_PROJECT_NAME, TEMPLATES_PROJECT_NAME, SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME, "NetTiller.ContainerLab", TESTING_PROJECT_NAME];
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
			"samples/NetTiller.Sample/NetTiller.Sample.csproj",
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
	/// Verifies rule (a): the transitive <c>ProjectReference</c> closure of every standalone NetTiller project contains
	/// no <c>Workflow</c> or <c>Workflow.*</c> project.
	/// </summary>
	[Fact]
	public void NetTillerProjects_ShouldNotTransitivelyReferenceTheWorkflowProduct()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, NetTillerProjects(graph), LoadCentralReferences(graph));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Standalone NetTiller projects reaching the workflow product", violations));
	}

	/// <summary>
	/// Verifies rule (b): no project in the closure, and no shared build file, declares a package whose id names the
	/// workflow engine.
	/// </summary>
	[Fact]
	public void NetTillerProjects_ShouldDeclareNoWorkflowEnginePackagesInTheirClosure()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenPackageReferences(
			graph,
			NetTillerProjects(graph),
			LoadCentralReferences(graph),
			NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine packages reachable from the standalone NetTiller projects", violations));
	}

	/// <summary>
	/// Verifies rule (c): the engine <c>TextExtract</c> behind the template package declares no <c>PackageReference</c>. It has
	/// no package dependencies of its own, and a package there would silently widen what every consumer of the parser has to restore.
	/// </summary>
	[Fact]
	public void TextExtractEngine_ShouldDeclareNoPackageReferences()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode engine = graph.Find("TextExtract")!;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindDeclaredPackageReferences([engine], NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Package references declared by TextExtract", violations));
	}

	/// <summary>
	/// Verifies that the engine <c>TextExtract</c> stays standalone and knows nothing of the session library that
	/// consumes it.
	/// </summary>
	[Fact]
	public void TextExtractEngine_ShouldNotReferenceOtherNetTillerProjects()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode engine = graph.Find("TextExtract")!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.ClosureOf(graph, engine, LoadCentralReferences(graph))
				.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name))
				.Select(static project => $"TextExtract reaches {project.Name}")
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("TextExtract reaching other NetTiller projects", violations));
	}

	/// <summary>
	/// Verifies rule (d): no project in the closure references <c>Microsoft.AspNetCore.*</c> or the concrete
	/// <c>Microsoft.Extensions.Hosting</c> packages, nor the ASP.NET shared framework, nor a web or worker SDK. Only the
	/// DI, Options and Logging abstractions are allowed, so the libraries run in every host.
	/// </summary>
	[Fact]
	public void NetTillerProjects_ShouldNotReferenceAspNetCoreOrTheConcreteHost()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindWebHostReferences(
			graph,
			NetTillerProjects(graph),
			LoadCentralReferences(graph),
			NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("ASP.NET Core or Generic Host references reachable from the standalone NetTiller projects", violations));
	}

	/// <summary>
	/// Verifies that the standalone integration test project proves the standalone claim with only <c>NetTiller.Core</c>, <c>NetTiller.Templates.TextExtract</c>, the lab library <c>ContainerLab</c> and the shared
	/// test library, declaring no other project reference.
	/// </summary>
	[Fact]
	public void StandaloneIntegrationProject_ShouldReferenceOnlyTheStandaloneNetTillerProjectsTheLabLibraryAndTheTestKit()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, INTEGRATION_PROJECT_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedIntegrationReferences);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Standalone integration project references out of line with the standalone claim", violations));
	}

	/// <summary>
	/// Verifies that the standalone integration test project's own closure is clean: no <c>Workflow</c> or <c>Workflow.*</c> project
	/// and no workflow-engine package, declared or centrally injected, in the project or in the shared test library it references. Its test packages (FxSsh, Testcontainers)
	/// are not on the forbidden list. The test library is loaded into the graph, because a closure walk does not enter a project that the graph does not hold.
	/// </summary>
	[Fact]
	public void StandaloneIntegrationProject_ShouldNotReachTheWorkflowProduct()
	{
		// Arrange
		TestProjectClosure closure = LoadTestProjectClosure(INTEGRATION_PROJECT_PATH);

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(closure.Graph, [closure.Root], closure.Central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine reachable from the standalone integration project", violations));
	}

	/// <summary>
	/// Verifies that the closure walk of the standalone integration project really enters the shared test library and, through it, <c>NetTiller.Core</c>, and the lab library: without the
	/// library nodes in the graph the walk would stop at their names and the rule above would pass on an unexamined closure.
	/// </summary>
	[Fact]
	public void StandaloneIntegrationProject_ShouldReachTheTestKitAndItsDependenciesInTheClosure()
	{
		// Arrange
		TestProjectClosure closure = LoadTestProjectClosure(INTEGRATION_PROJECT_PATH);

		// Act
		HashSet<string> reached = NamesOf(NetTillerStandaloneRules.ClosureOf(closure.Graph, closure.Root, closure.Central));

		// Assert
		Assert.NotNull(closure.Graph.Find(TEST_KIT_PROJECT_NAME));
		Assert.Contains(TEST_KIT_PROJECT_NAME, reached);
		Assert.Contains("ContainerLab", reached);
		Assert.Contains("NetTiller.Core", reached);
	}

	/// <summary>
	/// Verifies that the standalone integration project is discovered on disk and really is what the two rules above assume: it declares the packages the
	/// suite needs (FxSsh, Testcontainers) and the ASP.NET Core framework reference, so a rename or a move cannot make the rules pass on an empty or wrong project.
	/// </summary>
	[Fact]
	public void StandaloneIntegrationProject_ShouldBeDiscoveredWithItsPackagesAndTheAspNetFramework()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		string projectFile = Path.Combine(repositoryRoot, INTEGRATION_PROJECT_PATH);

		// Act
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, INTEGRATION_PROJECT_PATH);
		ProjectManifest manifest = NetTillerStandaloneRules.LoadManifest(projectFile);

		// Assert
		Assert.Equal("NetTiller.Integration.Standalone.Tests", project.Name);
		Assert.Equal(AllowedIntegrationReferences.Order(StringComparer.Ordinal), project.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.Contains("FxSsh", manifest.PackageReferences);
		Assert.Contains("Testcontainers", manifest.PackageReferences);
		Assert.Contains("Microsoft.AspNetCore.App", manifest.FrameworkReferences);
	}

	/// <summary>
	/// Verifies that the shared test library references only <c>NetTiller.Core</c>, the test-support package (the fake clock), the umbrella package of the device drivers, its two transport packages (a real client needs a transport) and the shared Docker test library: it must not grow a reference to a project
	/// that the standalone integration project, which reaches the library, may not reach itself.
	/// </summary>
	[Fact]
	public void TestKitProject_ShouldReferenceOnlyCoreNetTillerAndItsTransportPackages()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, TEST_KIT_PROJECT_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedTestKitReferences);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Shared test library references out of line with the standalone rule", violations));
	}

	/// <summary>
	/// Verifies that the shared test library never reaches the workflow engine or the DTFx product, declares or has injected no workflow-engine or Durable Task package and references neither
	/// ASP.NET Core nor the concrete generic host, so the standalone integration project can use it without losing its standalone proof. The ASP.NET rule applies to the library
	/// (unlike to the integration project, which hosts a real application) because nothing in it hosts anything.
	/// </summary>
	[Fact]
	public void TestKitProject_ShouldNotReachDurableTaskDomainInfrastructureOrAspNetCore()
	{
		// Arrange
		TestProjectClosure closure = LoadTestProjectClosure(TEST_KIT_PROJECT_PATH);

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(closure.Graph, [closure.Root], closure.Central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
			.. NetTillerStandaloneRules.FindWebHostReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine, DTFx or ASP.NET Core reachable from the shared test library", violations));
	}

	/// <summary>
	/// Verifies that the shared test library is discovered on disk and is what the two rules above assume: a plain library (its name does not end in <c>.Tests</c> and is not
	/// an application host, so the shared build files inject neither the test host nor an application's references), with the packages its fixtures need, the two xunit packages
	/// that make it usable without becoming a test project, and none of the packages that would turn it into one.
	/// </summary>
	[Fact]
	public void TestKitProject_ShouldBeDiscoveredAsAPlainLibraryWithItsPackages()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		string projectFile = Path.Combine(repositoryRoot, TEST_KIT_PROJECT_PATH);

		// Act
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, TEST_KIT_PROJECT_PATH);
		ProjectManifest manifest = NetTillerStandaloneRules.LoadManifest(projectFile);

		// Assert
		Assert.Equal(TEST_KIT_PROJECT_NAME, project.Name);
		Assert.False(project.Name.EndsWith(".Tests", StringComparison.Ordinal));
		Assert.False(project.Name.StartsWith("Apps.Cli.", StringComparison.Ordinal));
		Assert.Equal("Microsoft.NET.Sdk", manifest.Sdk);
		Assert.Empty(manifest.FrameworkReferences);
		Assert.Contains("FxSsh", manifest.PackageReferences);
		Assert.Contains("Testcontainers", manifest.PackageReferences);
		Assert.Contains("xunit.v3.extensibility.core", manifest.PackageReferences);
		Assert.Contains("xunit.v3.assert", manifest.PackageReferences);
		Assert.DoesNotContain(manifest.PackageReferences, static id => id.StartsWith("xunit.v3.mtp", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "xunit.v3", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(manifest.PackageReferences, static id => id.StartsWith("Microsoft.Testing.", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Verifies that every wire-protocol plugin package references only <c>NetTiller.Core</c>: the plugin implements the transport contracts of the core and nothing else, so it
	/// cannot grow a dependency on another plugin, the template packages, Durable Task, the domain or the infrastructure.
	/// </summary>
	[Fact]
	public void ProtocolPackages_ShouldReferenceOnlyCoreNetTiller()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations =
		[
			.. ProtocolPackages(graph).SelectMany(project => NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedProtocolReferences))
		];

		// Assert
		Assert.Equal(2, ProtocolPackages(graph).Count());
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol packages referencing more or less than NetTiller.Core", violations));
	}

	/// <summary>
	/// Verifies rule (e): no <c>NetTiller.Core*</c> project reaches a protocol package other than itself, so the dependency points from the plugin to the core and never back,
	/// and the plugins do not depend on one another.
	/// </summary>
	[Fact]
	public void NetTillerProjects_ShouldNotReachAProtocolPackageOtherThanThemselves()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindProtocolPackageReaches(graph, NetTillerProjects(graph), LoadCentralReferences(graph));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol packages reachable from NetTiller.Core*", violations));
	}

	/// <summary>
	/// Verifies rule (g): under <c>src/</c> a protocol package is referenced only by the <c>Apps.*</c> composition roots and by the step layer and the activity layer of the pack that the package is the core of
	/// (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> and <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c> for <c>NetTiller.Protocol.&lt;X&gt;</c>), so a transport never leaks into the core, the built-in workflow steps, the
	/// DTFx activities, an orchestration, a planner, a contract project, the contracts or bodies of a protocol pack, another pack or another product; the built-in engine layers learn the secrets of a protocol from the contributors it registers.
	/// </summary>
	[Fact]
	public void ProtocolPackages_ShouldBeReferencedOnlyByTheirTransportConsumers()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(graph);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol packages referenced by a project that is not an Apps.* composition root", violations));
	}

	/// <summary>
	/// Verifies rule (f): the SSH library is declared by the SSH protocol package and by no other <c>NetTiller.Core*</c> project or anything they reach, so the core, the template
	/// packages and the Telnet package are free of a wire library. The SSH package must declare it, or the rule would pass on a package that lost its library.
	/// </summary>
	[Fact]
	public void SshLibrary_ShouldBeDeclaredOnlyByTheSshProtocolPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		IReadOnlyDictionary<string, ProjectManifest> manifests = NetTillerStandaloneRules.LoadManifests(graph);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindPackageInClosure(
			graph,
			NetTillerProjects(graph).Where(static project => !string.Equals(project.Name, SSH_PROTOCOL_NAME, StringComparison.Ordinal)),
			LoadCentralReferences(graph),
			manifests,
			SSH_LIBRARY_PACKAGE);

		// Assert
		Assert.Contains(SSH_LIBRARY_PACKAGE, manifests[SSH_PROTOCOL_NAME].PackageReferences);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The SSH library declared outside the SSH protocol package", violations));
	}

	/// <summary>
	/// Verifies that the Telnet protocol package declares no <c>PackageReference</c>: the codec and the transport sit on the framework and the core alone, so a package there would
	/// widen what every consumer of the plugin has to restore.
	/// </summary>
	[Fact]
	public void TelnetProtocolPackage_ShouldDeclareNoPackageReferences()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode telnet = graph.Find(TELNET_PROTOCOL_NAME)!;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindDeclaredPackageReferences([telnet], NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Package references declared by NetTiller.Protocol.Telnet", violations));
	}

	/// <summary>
	/// Verifies that the test project of each protocol plugin references exactly the projects it is allowed to: the plugin and the shared test library (the transport contract suite of
	/// <c>NetTiller.TestKit</c> runs against every transport). A test project
	/// that reached for another plugin or for the template packages would stop proving that the plugin stands on the core alone.
	/// </summary>
	/// <param name="projectPath">The test project file, relative to the repository root.</param>
	/// <param name="pluginName">The name of the plugin the test project belongs to.</param>
	[Theory]
	[InlineData(SSH_PROTOCOL_TESTS_PATH, SSH_PROTOCOL_NAME)]
	[InlineData(TELNET_PROTOCOL_TESTS_PATH, TELNET_PROTOCOL_NAME)]
	public void ProtocolTestProjects_ShouldReferenceOnlyTheirPluginAndTheTestKit(string projectPath, string pluginName)
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, projectPath);
		ImmutableArray<string> allowed = string.Equals(pluginName, SSH_PROTOCOL_NAME, StringComparison.Ordinal) ? AllowedSshProtocolTestsReferences : AllowedTelnetProtocolTestsReferences;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, allowed);

		// Assert
		Assert.Equal(projectPath.Split('/')[^1], project.Name + ".csproj");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol test project references out of line with the standalone rule", violations));
	}

	/// <summary>
	/// Verifies that the closure of each protocol test project is clean: no workflow or DTFx project and no workflow-engine or Durable Task package, declared or centrally
	/// injected, and that the walk really enters the plugin and, through it, the core: an unexamined closure would pass vacuously. The web-host rule does not apply: the tests of
	/// the SSH plugin run a Generic Host to prove that option validation fails host start.
	/// </summary>
	/// <param name="projectPath">The test project file, relative to the repository root.</param>
	/// <param name="pluginName">The name of the plugin the test project must reach.</param>
	[Theory]
	[InlineData(SSH_PROTOCOL_TESTS_PATH, SSH_PROTOCOL_NAME)]
	[InlineData(TELNET_PROTOCOL_TESTS_PATH, TELNET_PROTOCOL_NAME)]
	public void ProtocolTestProjects_ShouldReachTheirPluginAndNotDurableTaskDomainOrInfrastructure(string projectPath, string pluginName)
	{
		// Arrange
		TestProjectClosure closure = LoadTestProjectClosure(projectPath);

		// Act
		HashSet<string> reached = NamesOf(NetTillerStandaloneRules.ClosureOf(closure.Graph, closure.Root, closure.Central));
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(closure.Graph, [closure.Root], closure.Central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
		];

		// Assert
		Assert.Contains(pluginName, reached);
		Assert.Contains("NetTiller.Core", reached);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine or DTFx reachable from a protocol test project", violations));
	}

	/// <summary>
	/// Verifies that the Telnet package does not reach the SSH package or its library: a Telnet-only deployment carries no SSH code. The test project is not the subject of this rule,
	/// because it reaches the shared test library, which hosts the live tier of the SSH package.
	/// </summary>
	[Fact]
	public void TelnetProtocolPackage_ShouldNotReachTheSshPackageOrItsLibrary()
	{
		// Arrange
		TestProjectClosure closure = LoadTestProjectClosure(TELNET_PROTOCOL_TESTS_PATH);
		ProjectNode package = closure.Graph.Find(TELNET_PROTOCOL_NAME)!;

		// Act
		HashSet<string> reached = NamesOf(NetTillerStandaloneRules.ClosureOf(closure.Graph, package, closure.Central));
		List<string> library = NetTillerStandaloneRules.FindPackageInClosure(closure.Graph, [package], closure.Central, closure.Manifests, SSH_LIBRARY_PACKAGE);

		// Assert
		Assert.DoesNotContain(SSH_PROTOCOL_NAME, reached);
		Assert.True(library.Count == 0, ViolationMessage.Describe("The SSH library reachable from the Telnet package", library));
	}

	/// <summary>
	/// Verifies that the in-process SSH server library is a test dependency only: its version is pinned in the test dependencies of the central package file and in no other group, and no project below <c>src</c> declares it, so no package that ships depends on it.
	/// </summary>
	[Fact]
	public void SshServerLibrary_ShouldBePinnedAsATestDependencyAndDeclaredByNoShippedProject()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string packagesFile = Path.Combine(graph.RepositoryRoot, "Directory.Packages.props");

		// Act
		IEnumerable<XElement> pins = XDocument.Load(packagesFile).Descendants("PackageVersion").Where(static pin => string.Equals((string?)pin.Attribute("Include"), SSH_SERVER_PACKAGE, StringComparison.Ordinal));
		string[] groups = [.. pins.Select(static pin => (string?)pin.Parent!.Attribute("Label") ?? string.Empty)];
		string[] shipped =
		[
			.. NetTillerStandaloneRules.LoadManifests(graph)
				.Where(static manifest => manifest.Value.PackageReferences.Contains(SSH_SERVER_PACKAGE, StringComparer.Ordinal))
				.Select(static manifest => manifest.Key),
		];

		// Assert
		Assert.Equal(["Test Dependencies"], groups);
		Assert.Empty(shipped);
	}

	/// <summary>
	/// Verifies rule (j), first half: the sample third-party plugin references exactly <c>NetTiller.Core</c>, <c>NetTiller.Profiles</c> and <c>NetTiller.Templates.TextExtract</c> and declares no <c>PackageReference</c>, so
	/// everything it builds on is the public surface of the product, the same surface a plugin written outside this repository has. It must reference all three, or the rule would pass on a sample that stopped using a seam.
	/// </summary>
	[Fact]
	public void SampleProject_ShouldReferenceOnlyTheCoreTheProfilesAndTheTemplatePackageAndDeclareNoPackage()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode sample = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SAMPLE_PROJECT_PATH);
		Dictionary<string, ProjectManifest> manifests = new() { [sample.Name] = NetTillerStandaloneRules.LoadManifest(Path.Combine(repositoryRoot, SAMPLE_PROJECT_PATH)) };

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(sample, AllowedSampleReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([sample], manifests),
		];

		// Assert
		Assert.Equal(SAMPLE_NAME, sample.Name);
		Assert.Equal(AllowedSampleReferences.Order(StringComparer.Ordinal), sample.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The sample plugin references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies rule (j), second half: the closure of the sample plugin holds <c>NetTiller.Core</c>, <c>NetTiller.Profiles</c> and <c>NetTiller.Templates.TextExtract</c> as the only NetTiller projects (no protocol plugin), no
	/// workflow or DTFx project and no workflow-engine or Durable Task package, declared or centrally injected, so a plugin built the way the sample is built weighs what those three weigh.
	/// </summary>
	[Fact]
	public void SampleProject_ShouldReachNoNetTillerProjectButTheThreeItReferencesAndNotDurableTaskDomainOrInfrastructure()
	{
		// Arrange
		SampleClosure closure = LoadSampleClosure(SAMPLE_PROJECT_PATH);

		// Act
		HashSet<string> reached = NamesOf(NetTillerStandaloneRules.ClosureOf(closure.Graph, closure.Root, closure.Central));
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(closure.Graph, [closure.Root], closure.Central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
		];

		// Assert
		Assert.Equal(
			AllowedSampleReferences.Order(StringComparer.Ordinal),
			reached.Where(static name => NetTillerStandaloneRules.IsNetTillerProject(name)).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine or DTFx reachable from the sample plugin", violations));
	}

	/// <summary>
	/// Verifies rule (j), third half: the test project of the sample references exactly the sample and the shared test library, like the test project of each protocol plugin references its plugin and the test library.
	/// This is a case of its own and not a row of <see cref="ProtocolTestProjects_ShouldReferenceOnlyTheirPluginAndTheTestKit"/>, which picks the allowed references of the two protocol plugins by name.
	/// </summary>
	[Fact]
	public void SampleTestProject_ShouldReferenceOnlyTheSampleAndTheTestKit()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SAMPLE_TESTS_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedSampleTestsReferences);

		// Assert
		Assert.Equal(SAMPLE_TESTS_PATH.Split('/')[^1], project.Name + ".csproj");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Sample plugin test project references out of line with the standalone rule", violations));
	}

	/// <summary>
	/// Verifies that the Acme test project, which proves that a package outside the product extends the core through its public surface alone, references exactly <c>NetTiller.Core</c> and the shared test library: no other
	/// NetTiller project, so that what it sees is what a package sees. The core grants it no <c>InternalsVisibleTo</c> (see the core purity rules).
	/// </summary>
	[Fact]
	public void AcmeTestProject_ShouldReferenceExactlyTheCoreAndTheTestKit()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, ACME_TESTS_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedAcmeTestsReferences);

		// Assert
		Assert.Equal(ACME_TESTS_NAME, project.Name);
		Assert.Equal(AllowedAcmeTestsReferences.Order(StringComparer.Ordinal), project.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Acme test project references out of line with the extension-surface rule", violations));
	}

	/// <summary>
	/// Negative control for the Acme rule: a test project that references a driver, a protocol package or the sample next to the two it may use, or that lacks one of the two, is flagged, and the exact pair is not.
	/// </summary>
	[Fact]
	public void AcmeRule_ShouldFlagAnExtraAndAMissingReference()
	{
		// Arrange
		ProjectNode extra = Node(ACME_TESTS_NAME, "NetTiller.Core", TEST_KIT_PROJECT_NAME, "NetTiller.Protocol.Ssh");
		ProjectNode missing = Node(ACME_TESTS_NAME, "NetTiller.Core");
		ProjectNode exact = Node(ACME_TESTS_NAME, "NetTiller.Core", TEST_KIT_PROJECT_NAME);

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedAcmeTestsReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedAcmeTestsReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedAcmeTestsReferences);

		// Assert
		Assert.NotEmpty(forExtra);
		Assert.NotEmpty(forMissing);
		Assert.Empty(forExact);
	}

	/// <summary>
	/// Verifies rule (j), last half: the closure of the sample's test project is clean (no workflow or DTFx project and no workflow-engine or Durable Task package, declared or centrally injected), and the walk really
	/// enters the sample and, through it, the core: an unexamined closure would pass vacuously. The sample lives under <c>samples/</c>, which the loader of the test projects does not follow, so it is loaded next to them.
	/// </summary>
	[Fact]
	public void SampleTestProject_ShouldReachTheSampleAndNotDurableTaskDomainOrInfrastructure()
	{
		// Arrange
		SampleClosure closure = LoadSampleClosure(SAMPLE_TESTS_PATH);

		// Act
		HashSet<string> reached = NamesOf(NetTillerStandaloneRules.ClosureOf(closure.Graph, closure.Root, closure.Central));
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(closure.Graph, [closure.Root], closure.Central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(closure.Graph, [closure.Root], closure.Central, closure.Manifests),
		];

		// Assert
		Assert.Contains(SAMPLE_NAME, reached);
		Assert.Contains("NetTiller.Core", reached);
		Assert.Contains(TEST_KIT_PROJECT_NAME, reached);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow engine or DTFx reachable from the sample plugin test project", violations));
	}

	/// <summary>
	/// Negative control for rule (j): a sample that references a project outside the three it may use (here a protocol plugin), lacks any of the three, or declares a package is flagged, and the exact set with no package is
	/// not; a sample test project that reaches for a protocol plugin or lacks the test library is flagged, and the exact set is not. The sample is not one of the standalone NetTiller projects, so it is not subject to the rules of those.
	/// </summary>
	[Fact]
	public void SampleRule_ShouldFlagAnExtraAMissingReferenceAndAnyPackage()
	{
		// Arrange
		ProjectNode extra = Node(SAMPLE_NAME, "NetTiller.Core", PROFILES_PROJECT_NAME, TEMPLATES_PROJECT_NAME, "NetTiller.Protocol.Telnet");
		ProjectNode missing = Node(SAMPLE_NAME);
		ProjectNode coreOnly = Node(SAMPLE_NAME, "NetTiller.Core");
		ProjectNode exact = Node(SAMPLE_NAME, "NetTiller.Core", PROFILES_PROJECT_NAME, TEMPLATES_PROJECT_NAME);
		ProjectNode testsExtra = Node("NetTiller.Sample.Tests", SAMPLE_NAME, TEST_KIT_PROJECT_NAME, "NetTiller.Protocol.Telnet");
		ProjectNode testsMissing = Node("NetTiller.Sample.Tests", SAMPLE_NAME);
		ProjectNode testsExact = Node("NetTiller.Sample.Tests", SAMPLE_NAME, TEST_KIT_PROJECT_NAME);
		Dictionary<string, ProjectManifest> withPackage = new() { [SAMPLE_NAME] = Packages("Microsoft.Extensions.Logging.Abstractions") };

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedSampleReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedSampleReferences);
		List<string> forCoreOnly = NetTillerStandaloneRules.FindUnexpectedReferences(coreOnly, AllowedSampleReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedSampleReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forTestsExtra = NetTillerStandaloneRules.FindUnexpectedReferences(testsExtra, AllowedSampleTestsReferences);
		List<string> forTestsMissing = NetTillerStandaloneRules.FindUnexpectedReferences(testsMissing, AllowedSampleTestsReferences);
		List<string> forTestsExact = NetTillerStandaloneRules.FindUnexpectedReferences(testsExact, AllowedSampleTestsReferences);

		// Assert
		Assert.Equal([$"{SAMPLE_NAME} references NetTiller.Protocol.Telnet"], forExtra);
		Assert.Equal(
			[
				$"{SAMPLE_NAME} does not reference NetTiller.Core",
				$"{SAMPLE_NAME} does not reference {PROFILES_PROJECT_NAME}",
				$"{SAMPLE_NAME} does not reference {TEMPLATES_PROJECT_NAME}",
			],
			forMissing);
		Assert.Equal([$"{SAMPLE_NAME} does not reference {PROFILES_PROJECT_NAME}", $"{SAMPLE_NAME} does not reference {TEMPLATES_PROJECT_NAME}"], forCoreOnly);
		Assert.Empty(forExact);
		Assert.Equal([$"{SAMPLE_NAME} declares package Microsoft.Extensions.Logging.Abstractions"], forPackage);
		Assert.Equal(["NetTiller.Sample.Tests references NetTiller.Protocol.Telnet"], forTestsExtra);
		Assert.Equal(["NetTiller.Sample.Tests does not reference NetTiller.TestKit"], forTestsMissing);
		Assert.Empty(forTestsExact);
		Assert.False(NetTillerStandaloneRules.IsNetTillerProject(SAMPLE_NAME));
	}

	/// <summary>
	/// Verifies rule (h): the profiles package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not
	/// already carry. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void ProfilesPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode profiles = graph.Find(PROFILES_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(profiles, AllowedProfilesReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([profiles], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedProfilesReferences.Order(StringComparer.Ordinal), profiles.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The profiles package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the in-memory lease store package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not already
	/// carry. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void LeasingInMemoryPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode leasing = graph.Find(LEASING_IN_MEMORY_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(leasing, AllowedLeasingInMemoryReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([leasing], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedLeasingInMemoryReferences.Order(StringComparer.Ordinal), leasing.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The in-memory lease store package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the health package references only <c>NetTiller.Core</c> and declares exactly one <c>PackageReference</c>, the abstractions of the health checks, so a consumer that does not add the package does not carry
	/// the health check package. It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void HealthPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareExactlyTheHealthChecksAbstractions()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode health = graph.Find(HEALTH_PROJECT_NAME)!;

		// Act
		List<string> unexpected = NetTillerStandaloneRules.FindUnexpectedReferences(health, AllowedHealthReferences);
		List<string> declared = NetTillerStandaloneRules.FindDeclaredPackageReferences([health], NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.Equal(AllowedHealthReferences.Order(StringComparer.Ordinal), health.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(unexpected.Count == 0, ViolationMessage.Describe("The health package references more than the weight budget allows", unexpected));
		Assert.Equal([$"{HEALTH_PROJECT_NAME} declares package {HEALTH_CHECKS_PACKAGE}"], declared);
	}

	/// <summary>
	/// Verifies that the resilience package references only <c>NetTiller.Core</c> and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not already carry (the source generator
	/// of its log message ships with the logging abstractions that the core brings). It must reference the core, or the rule would pass on a package that lost its only dependency.
	/// </summary>
	[Fact]
	public void ResiliencePackage_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode resilience = graph.Find(RESILIENCE_PROJECT_NAME)!;

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindUnexpectedReferences(resilience, AllowedResilienceReferences),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([resilience], NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(AllowedResilienceReferences.Order(StringComparer.Ordinal), resilience.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The resilience package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies that the test-support package references only <c>NetTiller.Core</c>, declares exactly one <c>PackageReference</c>, the abstractions of dependency injection, and no framework reference, so a test project that adds it carries no test framework,
	/// protocol package or wire library. It must reference the core, or the rule would pass on a package that lost its only project dependency.
	/// </summary>
	[Fact]
	public void TestingPackage_ShouldReferenceOnlyCoreNetTillerAndDeclareExactlyTheDependencyInjectionAbstractions()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode testing = graph.Find(TESTING_PROJECT_NAME)!;
		ProjectManifest manifest = NetTillerStandaloneRules.LoadManifest(Path.Combine(graph.RepositoryRoot, testing.RelativePath));

		// Act
		List<string> unexpected = NetTillerStandaloneRules.FindUnexpectedReferences(testing, AllowedTestingReferences);

		// Assert
		Assert.Equal(AllowedTestingReferences.Order(StringComparer.Ordinal), testing.References.Select(static edge => edge.Name).Order(StringComparer.Ordinal));
		Assert.True(unexpected.Count == 0, ViolationMessage.Describe("The test-support package references more than the weight budget allows", unexpected));
		Assert.Equal([DEPENDENCY_INJECTION_PACKAGE], manifest.PackageReferences);
		Assert.Empty(manifest.FrameworkReferences);
	}

	/// <summary>
	/// Verifies that every governance package references only <c>NetTiller.Core</c>, so none reaches another governance package, and declares no <c>PackageReference</c>, so it adds nothing to the weight of a consumer that the core does not
	/// already carry. The packages are found by name and must be exactly the ones written out, so a package that is added or renamed without this rule being told is a finding, and each must reference the core, or the rule would pass on a
	/// package that lost its only dependency.
	/// </summary>
	[Fact]
	public void GovernancePackages_ShouldReferenceOnlyCoreNetTillerAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode[] governance = [.. graph.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name) && project.Name.StartsWith("NetTiller.Governance.", StringComparison.Ordinal))];

		// Act
		List<string> violations =
		[
			.. governance.SelectMany(static project => NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedGovernanceReferences)),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences(governance, NetTillerStandaloneRules.LoadManifests(graph)),
		];

		// Assert
		Assert.Equal(GovernanceProjectNames, governance.Select(static project => project.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("A governance package references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Negative control for the governance rule: a governance package that references another governance package or any other project, lacks the core, or declares a package is flagged, and the exact set with no package is not.
	/// </summary>
	[Fact]
	public void GovernanceBudgetRule_ShouldFlagAnotherGovernancePackageAnExtraAMissingReferenceAndAnyPackage()
	{
		// Arrange
		ProjectNode anotherGovernance = Node(POLICY_ENGINE_PROJECT_NAME, "NetTiller.Core", "NetTiller.Governance.Approval");
		ProjectNode approvalReferencingAnotherGovernance = Node(APPROVAL_PROJECT_NAME, "NetTiller.Core", DENY_LISTS_PROJECT_NAME);
		ProjectNode auditChainReferencingAnotherGovernance = Node(AUDIT_CHAIN_PROJECT_NAME, "NetTiller.Core", APPROVAL_PROJECT_NAME);
		ProjectNode denyListsReferencingAnotherGovernance = Node(DENY_LISTS_PROJECT_NAME, "NetTiller.Core", POLICY_ENGINE_PROJECT_NAME);
		ProjectNode extra = Node(POLICY_ENGINE_PROJECT_NAME, "NetTiller.Core", "NetTiller.Resilience");
		ProjectNode missing = Node(POLICY_ENGINE_PROJECT_NAME);
		ProjectNode exact = Node(POLICY_ENGINE_PROJECT_NAME, "NetTiller.Core");
		Dictionary<string, ProjectManifest> withPackage = new() { [POLICY_ENGINE_PROJECT_NAME] = Packages("Microsoft.Extensions.Options") };

		// Act
		List<string> forAnotherGovernance = NetTillerStandaloneRules.FindUnexpectedReferences(anotherGovernance, AllowedGovernanceReferences);
		List<string> forApproval = NetTillerStandaloneRules.FindUnexpectedReferences(approvalReferencingAnotherGovernance, AllowedGovernanceReferences);
		List<string> forAuditChain = NetTillerStandaloneRules.FindUnexpectedReferences(auditChainReferencingAnotherGovernance, AllowedGovernanceReferences);
		List<string> forDenyLists = NetTillerStandaloneRules.FindUnexpectedReferences(denyListsReferencingAnotherGovernance, AllowedGovernanceReferences);
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedGovernanceReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedGovernanceReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedGovernanceReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forNoPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal(["NetTiller.Governance.PolicyEngine references NetTiller.Governance.Approval"], forAnotherGovernance);
		Assert.Equal(["NetTiller.Governance.Approval references NetTiller.Governance.DenyLists"], forApproval);
		Assert.Equal(["NetTiller.Governance.AuditChain references NetTiller.Governance.Approval"], forAuditChain);
		Assert.Equal(["NetTiller.Governance.DenyLists references NetTiller.Governance.PolicyEngine"], forDenyLists);
		Assert.Equal(["NetTiller.Governance.PolicyEngine references NetTiller.Resilience"], forExtra);
		Assert.Equal(["NetTiller.Governance.PolicyEngine does not reference NetTiller.Core"], forMissing);
		Assert.Empty(forExact);
		Assert.Equal(["NetTiller.Governance.PolicyEngine declares package Microsoft.Extensions.Options"], forPackage);
		Assert.Empty(forNoPackage);
	}

	/// <summary>
	/// Verifies rule (i): the bodies of the workflow and Durable Task layers, found by name, reach neither <c>NetTiller.Core</c>, nor <c>NetTiller.Profiles</c>, nor the core of a pack, nor a step or activity layer, directly,
	/// through any chain of projects or through a shared build file. The four bodies of the built-in layers must be found, or the rule would pass on an empty set; bodies of a pack, a protocol pack included, are found too.
	/// </summary>
	[Fact]
	public void WorkflowAndDtfxBodies_ShouldReachNeitherTheCoreNorAnyPackNorAStepOrActivityLayer()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ProjectNode[] bodies = [.. graph.Projects.Where(static project => NetTillerStandaloneRules.IsBodyProject(project.Name))];
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(graph.RepositoryRoot, bodies.Select(project => Path.Combine(graph.RepositoryRoot, project.RelativePath)));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindBodyReaches(graph, central);

		// Assert
		Assert.All(BodyProjectNames, name => Assert.Contains(name, bodies.Select(static project => project.Name)));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Workflow or Durable Task bodies reaching the core, the profiles package, a pack or a step or activity layer", violations));
	}

	/// <summary>
	/// Negative control for rule (h): a profiles package that references a second project, lacks the core, or declares a package is flagged, and the exact set with no package is not.
	/// </summary>
	[Fact]
	public void ProfilesBudgetRule_ShouldFlagAnExtraAMissingReferenceAndAnyPackage()
	{
		// Arrange
		ProjectNode extra = Node(PROFILES_PROJECT_NAME, "NetTiller.Core", "NetTiller.Protocol.Ssh");
		ProjectNode missing = Node(PROFILES_PROJECT_NAME);
		ProjectNode exact = Node(PROFILES_PROJECT_NAME, "NetTiller.Core");
		Dictionary<string, ProjectManifest> withPackage = new() { [PROFILES_PROJECT_NAME] = Packages("Microsoft.Extensions.DependencyInjection.Abstractions") };

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedProfilesReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedProfilesReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedProfilesReferences);
		List<string> forPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], withPackage);
		List<string> forNoPackage = NetTillerStandaloneRules.FindDeclaredPackageReferences([exact], new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal([$"{PROFILES_PROJECT_NAME} references NetTiller.Protocol.Ssh"], forExtra);
		Assert.Equal([$"{PROFILES_PROJECT_NAME} does not reference NetTiller.Core"], forMissing);
		Assert.Empty(forExact);
		Assert.Equal([$"{PROFILES_PROJECT_NAME} declares package Microsoft.Extensions.DependencyInjection.Abstractions"], forPackage);
		Assert.Empty(forNoPackage);
		Assert.True(NetTillerStandaloneRules.IsNetTillerProject(PROFILES_PROJECT_NAME));
	}

	/// <summary>
	/// Negative control for rule (i): a body that references the core, the profiles package, a step layer or a protocol package, directly, through a helper or through a central injection is flagged, a body of a protocol pack
	/// (its contracts and its bodies, which may not reach the core, the protocol package of the pack or a step layer) included, while the step and activity layers that legitimately reference the core and the profiles package, the
	/// step layer and the activity layer of a protocol pack (governed by rule (g) for the protocol package they are paired with) and bodies that reach nothing of the kind, the engine and the foundation included, are not.
	/// </summary>
	[Fact]
	public void BodyReachRule_ShouldFlagABodyThatReachesTheCoreOrTheProfilesAndAcceptTheStepLayers()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance"),
			Node("NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			Node("NetTiller.Management.State.DTFx", "NetTiller.Helper"),
			Node("NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Core"),
			Node("NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Workflow.Steps"),
			Node("NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf.DTFx.Abstractions"),
			Node("NetTiller.Protocol.NetConf.DTFx.Abstractions", "NetTiller.Protocol.NetConf"),
			Node("NetTiller.Workflow", "NetTiller.Workflow.Abstractions"),
			Node("NetTiller.Workflow.Abstractions", PROFILES_PROJECT_NAME),
			Node("NetTiller.Helper", "NetTiller.Core"),
			Node("NetTiller.Governance", "NetTiller.Core"),
			Node("NetTiller.Protocol.NetConf", "NetTiller.Core"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node(PROFILES_PROJECT_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Governance.Workflow.Abstractions", "NetTiller.Workflow.Abstractions", "Workflow", "Utils"),
			Node("NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance", "NetTiller.Workflow.Steps", "NetTiller.Core", "Workflow"),
			Node("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf", "NetTiller.DTFx.Activities", "DTFx.Core"),
			Node("NetTiller.Protocol.NetConf.DTFx.Abstractions", "DTFx.Core"),
			Node("NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Workflow.Abstractions", "Workflow"),
			Node(
				"NetTiller.Protocol.NetConf.Workflow.Steps",
				"NetTiller.Protocol.NetConf",
				"NetTiller.Protocol.NetConf.Workflow.Abstractions",
				"NetTiller.Protocol.NetConf.Workflow",
				"NetTiller.Workflow.Steps",
				"NetTiller.Workflow.Abstractions",
				"NetTiller.Core",
				"Workflow"),
			Node("NetTiller.Workflow", "NetTiller.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Workflow.Abstractions", "Workflow"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Workflow.Abstractions", "NetTiller.Core", PROFILES_PROJECT_NAME),
			Node("NetTiller.DTFx", "NetTiller.DTFx.Abstractions", "DTFx.Core"),
			Node("NetTiller.DTFx.Abstractions", "DTFx.Core"),
			Node("NetTiller.DTFx.Activities", "NetTiller.DTFx.Abstractions", "NetTiller.Core", PROFILES_PROJECT_NAME),
			Node("ServiceNow.Workflow", "NetTiller.Core"),
			Node("NetTiller.Governance", "NetTiller.Core"),
			Node("NetTiller.Protocol.NetConf", "NetTiller.Core"),
			Node(PROFILES_PROJECT_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"),
			Node("DTFx.Core"),
			Node("Utils"),
			Node("Workflow"));
		CentralReferences injected = CentralReferences.Unconditional([PROFILES_PROJECT_NAME], []);
		ProjectReferenceGraph untouched = GraphOf(Node("NetTiller.DTFx.Abstractions"), Node(PROFILES_PROJECT_NAME, "NetTiller.Core"), Node("NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindBodyReaches(dirty, CentralReferences.None);
		List<string> accepted = NetTillerStandaloneRules.FindBodyReaches(clean, CentralReferences.None);
		List<string> central = NetTillerStandaloneRules.FindBodyReaches(untouched, injected);

		// Assert
		AssertLines(
			[
				"NetTiller.Governance.Workflow reaches NetTiller.Core",
				"NetTiller.Governance.Workflow reaches NetTiller.Governance",
				"NetTiller.Governance.Workflow reaches NetTiller.Protocol.NetConf",
				"NetTiller.Governance.Workflow reaches NetTiller.Workflow.Steps",
				"NetTiller.Governance.Workflow.Abstractions reaches NetTiller.Core",
				"NetTiller.Governance.Workflow.Abstractions reaches NetTiller.Governance",
				"NetTiller.Management.State.DTFx reaches NetTiller.Core",
				"NetTiller.Management.State.DTFx reaches NetTiller.Helper",
				"NetTiller.Protocol.NetConf.DTFx reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.DTFx reaches NetTiller.Protocol.NetConf",
				"NetTiller.Protocol.NetConf.DTFx.Abstractions reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.DTFx.Abstractions reaches NetTiller.Protocol.NetConf",
				"NetTiller.Protocol.NetConf.Workflow reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.Workflow reaches NetTiller.Workflow.Steps",
				"NetTiller.Protocol.NetConf.Workflow.Abstractions reaches NetTiller.Core",
				"NetTiller.Protocol.NetConf.Workflow.Abstractions reaches NetTiller.Workflow.Steps",
				"NetTiller.Workflow reaches NetTiller.Core",
				$"NetTiller.Workflow reaches {PROFILES_PROJECT_NAME}",
				"NetTiller.Workflow.Abstractions reaches NetTiller.Core",
				$"NetTiller.Workflow.Abstractions reaches {PROFILES_PROJECT_NAME}",
			],
			violations);
		Assert.Empty(accepted);
		Assert.Equal(["NetTiller.DTFx.Abstractions reaches NetTiller.Core", $"NetTiller.DTFx.Abstractions reaches {PROFILES_PROJECT_NAME}"], central);
	}

	/// <summary>
	/// Verifies that a body is recognized by its name alone: a NetTiller project with a <c>Workflow</c> or <c>DTFx</c> segment that is not a step or an activity layer is a body, whichever pack it belongs to, and nothing
	/// else is (the step and activity layers, the standalone projects, a name that only starts like an engine or a layer, the step layer and the activity layer of a protocol pack, which rule (g) governs, and the projects of other products).
	/// In a protocol pack only <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> and <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c> are such layers: its contracts and bodies, and a name that only ends like a layer or holds a second
	/// engine segment, are bodies.
	/// </summary>
	[Fact]
	public void IsBodyProject_ShouldRecognizeTheBodiesOfAnyPackByName()
	{
		// Arrange
		string[] bodies =
		[
			"NetTiller.Workflow", "NetTiller.Workflow.Abstractions", "NetTiller.DTFx", "NetTiller.DTFx.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Management.State.DTFx",
			"NetTiller.Workflow.MySteps", "NetTiller.DTFx.MyActivities", "NetTiller.Protocol.Workflow", "NetTiller.Protocol.Workflow.Steps",
			"NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf.DTFx.Abstractions",
			"NetTiller.Protocol.NetConf.Workflow.Activities", "NetTiller.Protocol.NetConf.DTFx.Steps", "NetTiller.Protocol.NetConf.Workflow.Steps.Extra", "NetTiller.Protocol.NetConf.DTFx.Workflow.Steps",
		];
		string[] others =
		[
			"NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Governance.Workflow.Steps", "NetTiller.Core", "NetTiller.Governance", "NetTiller.WorkflowLike", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.NetConf.Workflowish",
			"NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.NetConf.Tools.DTFx.Activities", "NetTiller.ProtocolLike.Workflow.Steps",
			"Workflow", "DTFx.Core", "ServiceNow.Workflow", "ServiceNow.DTFx.Abstractions", "Acme.NetTiller.Workflow", "NetTillerLike.Workflow",
		];

		// Act
		string[] notRecognized = [.. bodies.Where(static name => !NetTillerStandaloneRules.IsBodyProject(name))];
		string[] wronglyRecognized = [.. others.Where(static name => NetTillerStandaloneRules.IsBodyProject(name))];

		// Assert
		Assert.Empty(notRecognized);
		Assert.Empty(wronglyRecognized);
	}

	/// <summary>
	/// Verifies the projects that a body must not reach, by name: every <c>NetTiller</c> project without an engine segment (the core, the profiles package, a protocol package, the core of a pack) and every step or activity layer, whichever
	/// pack it belongs to, and nothing else: the engine, the engine contracts, the bodies, the foundation and the projects of other products.
	/// </summary>
	[Fact]
	public void IsForbiddenForBody_ShouldNameTheProjectsOnlyTheStepAndActivityLayersMayReach()
	{
		// Arrange
		string[] forbidden =
		[
			"NetTiller.Core", PROFILES_PROJECT_NAME, "NetTiller.Governance", "NetTiller.Management.State", "NetTiller.Protocol.NetConf", "NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities",
			"NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.DTFx.Activities", "NetTiller.WorkflowLike", "NetTiller.Workflowish",
		];
		string[] accepted =
		[
			"Workflow", "DTFx.Core", "Utils", "Logging.Abstractions", "NetTiller.Workflow.Abstractions", "NetTiller.DTFx.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions",
			"NetTiller.Workflow.MySteps", "NetTiller.DTFx.MyActivities", "ServiceNow.Workflow.Steps", "ServiceNow.DTFx.Activities", "Workflow.Steps", "Acme.Core",
		];

		// Act
		string[] notForbidden = [.. forbidden.Where(static name => !NetTillerStandaloneRules.IsForbiddenForBody(name))];
		string[] wronglyForbidden = [.. accepted.Where(static name => NetTillerStandaloneRules.IsForbiddenForBody(name))];

		// Assert
		Assert.Empty(notForbidden);
		Assert.Empty(wronglyForbidden);
	}

	/// <summary>
	/// Verifies that an engine segment is a whole dot-separated part of the name and is written exactly <c>Workflow</c> or <c>DTFx</c>: a name that only contains the word, or spells it in another case, has none.
	/// </summary>
	[Fact]
	public void HasEngineSegment_ShouldMatchWholeSegmentsOfTheExactCaseOnly()
	{
		// Arrange
		string[] withSegment = ["Workflow", "DTFx", "Workflow.Abstractions", "DTFx.Core", "NetTiller.Workflow", "NetTiller.Governance.DTFx.Activities", "Acme.Workflow.Steps"];
		string[] without = ["NetTiller.Core", "NetTiller.Workflowish", "NetTiller.WorkflowLike", "NetTiller.XWorkflow", "NetTiller.DTFx2", "DTFxCore", "NetTiller.workflow", "NetTiller.dtfx.Steps", "NetTiller.WORKFLOW", "NetTiller.Dtfx"];

		// Act
		string[] missed = [.. withSegment.Where(static name => !NetTillerStandaloneRules.HasEngineSegment(name))];
		string[] wrong = [.. without.Where(static name => NetTillerStandaloneRules.HasEngineSegment(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies that the step layer and the activity layer of a protocol pack are recognized by their names alone: <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> and <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>, with at least
	/// one segment for the protocol between <c>Protocol</c> and the engine, and nothing else: not the contracts or the bodies of the pack, not a layer of the other engine, not a name with more segments after the layer.
	/// </summary>
	[Fact]
	public void IsProtocolPackSatellite_ShouldRecognizeTheStepAndActivityLayersOfAProtocolPackByName()
	{
		// Arrange
		string[] satellites =
		[
			"NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.NetConf.Tools.Workflow.Steps", "NetTiller.Protocol.NetConf.Tools.DTFx.Activities",
		];
		string[] others =
		[
			"NetTiller.Protocol.NetConf", "NetTiller.Protocol.Workflow", "NetTiller.Protocol.Workflow.Steps", "NetTiller.Protocol.NetConf.Workflowish", "NetTiller.Protocol.NetConf.workflow.Steps", "NetTiller.Protocol.NetConf.Workflow.steps",
			"NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf.DTFx.Abstractions", "NetTiller.Protocol.NetConf.Workflow.Activities",
			"NetTiller.Protocol.NetConf.DTFx.Steps", "NetTiller.Protocol.NetConf.Workflow.Steps.Extra", "NetTiller.Protocol.NetConf.Workflow.Steps.Tests", "NetTiller.Protocol.NetConf.DTFx.Workflow.Steps", "NetTiller.Protocol.NetConf.Workflow.DTFx.Activities",
			"NetTiller.Protocols.NetConf.Workflow.Steps", "NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.Tools.Workflow.Steps", "NetTiller.Workflow.Steps", "Protocol.NetConf.Workflow.Steps", "Acme.Protocol.NetConf.Workflow.Steps",
			"Acme.NetTiller.Protocol.NetConf.Workflow.Steps", "nettiller.Protocol.NetConf.Workflow.Steps", "NetTiller.protocol.NetConf.Workflow.Steps",
		];

		// Act
		string[] missed = [.. satellites.Where(static name => !NetTillerStandaloneRules.IsProtocolPackSatellite(name))];
		string[] wrong = [.. others.Where(static name => NetTillerStandaloneRules.IsProtocolPackSatellite(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Negative control for rule (e): a core project that reaches a protocol package, a protocol package that reaches another one (directly or through a helper) and a template
	/// package that reaches a plugin are flagged, while a plugin that references the core, and the core that references nothing of the kind, are not.
	/// </summary>
	[Fact]
	public void ProtocolReachRule_ShouldFlagACoreOrPluginThatReachesAPluginAndAcceptTheDirectionFromPluginToCore()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Core", SSH_PROTOCOL_NAME),
			Node("NetTiller.Templates.TextExtract", "NetTiller.Core", "NetTiller.Core.Helper"),
			Node("NetTiller.Core.Helper", TELNET_PROTOCOL_NAME),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core", TELNET_PROTOCOL_NAME),
			Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.Core", "Telemetry"),
			Node("NetTiller.Templates.TextExtract", "NetTiller.Core"),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"),
			Node("Telemetry"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindProtocolPackageReaches(dirty, dirty.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name)), CentralReferences.None);
		List<string> accepted = NetTillerStandaloneRules.FindProtocolPackageReaches(clean, clean.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name)), CentralReferences.None);

		// Assert
		Assert.Contains($"NetTiller.Core reaches {SSH_PROTOCOL_NAME}", violations);
		Assert.Contains($"NetTiller.Core reaches {TELNET_PROTOCOL_NAME}", violations);
		Assert.Contains($"NetTiller.Templates.TextExtract reaches {SSH_PROTOCOL_NAME}", violations);
		Assert.Contains($"NetTiller.Templates.TextExtract reaches {TELNET_PROTOCOL_NAME}", violations);
		Assert.Contains($"{SSH_PROTOCOL_NAME} reaches {TELNET_PROTOCOL_NAME}", violations);
		Assert.Contains($"{TELNET_PROTOCOL_NAME} reaches {SSH_PROTOCOL_NAME}", violations);
		Assert.Empty(accepted);
		Assert.True(NetTillerStandaloneRules.IsProtocolProject(SSH_PROTOCOL_NAME));
		Assert.True(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.NetConf"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Core"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.NetConf.Workflow.Steps"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.NetConf.DTFx.Activities"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocol.Workflow"));
		Assert.False(NetTillerStandaloneRules.IsProtocolProject("NetTiller.Protocols.Ssh"));
	}

	/// <summary>
	/// Negative control for rule (g): a planner, a contract project, the orchestrations, the workflow steps and the DTFx activities that reference a protocol package are flagged, while
	/// an <c>Apps.*</c> composition root is not.
	/// </summary>
	[Fact]
	public void ProtocolReferrerRule_ShouldFlagEveryLibraryAndAcceptTheHosts()
	{
		// Arrange
		ProjectNode host = Node("Apps.Cli", SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME) with { Tier = ProjectTier.App };
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.DTFx", SSH_PROTOCOL_NAME),
			Node("NetTiller.DTFx.Abstractions", TELNET_PROTOCOL_NAME),
			Node("ServiceNow.DTFx", SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node("NetTiller.DTFx.Activities", SSH_PROTOCOL_NAME),
			Node("NetTiller.Workflow.Steps", SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME),
			host,
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.DTFx", "NetTiller.DTFx.Activities"),
			Node("NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Core"),
			host,
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(dirty);
		List<string> accepted = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(clean);

		// Assert
		Assert.Equal(
			[
				$"NetTiller.DTFx references {SSH_PROTOCOL_NAME}",
				$"NetTiller.DTFx.Abstractions references {TELNET_PROTOCOL_NAME}",
				$"NetTiller.DTFx.Activities references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Workflow.Steps references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Workflow.Steps references {TELNET_PROTOCOL_NAME}",
				$"ServiceNow.DTFx references {SSH_PROTOCOL_NAME}",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that a step or activity layer is paired with a protocol package by whole name segments: <c>NetTiller.Protocol.&lt;X&gt;</c> followed by <c>Workflow.Steps</c> or <c>DTFx.Activities</c>, for a protocol package and
	/// nothing else; the contracts and the bodies of the pack are not paired with anything.
	/// </summary>
	[Fact]
	public void IsPairedProtocolSatellite_ShouldMatchTheStepAndActivityLayersOfTheNamedProtocolPackageOnly()
	{
		// Arrange
		(string Referrer, string Protocol)[] paired =
		[
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.Net"),
			("NetTiller.Protocol.NetConf.Tools.DTFx.Activities", "NetTiller.Protocol.NetConf.Tools"),
		];
		(string Referrer, string Protocol)[] notPaired =
		[
			("NetTiller.Protocol.NetConf.Workflow", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Abstractions", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Abstractions", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Activities", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Steps.Extra", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.DTFx.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflowish", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.netconf"),
			("NetTiller.Protocol.NetConfLike.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Extras", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Tools.Workflow.Steps", "NetTiller.Protocol.NetConf"),
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.Ssh"),
			("NetTiller.Governance.Workflow.Steps", "NetTiller.Governance"),
			("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf.Workflow.Steps"),
		];

		// Act
		string[] missed = [.. paired.Where(static pair => !NetTillerStandaloneRules.IsPairedProtocolSatellite(pair.Referrer, pair.Protocol)).Select(static pair => $"{pair.Referrer} -> {pair.Protocol}")];
		string[] wrong = [.. notPaired.Where(static pair => NetTillerStandaloneRules.IsPairedProtocolSatellite(pair.Referrer, pair.Protocol)).Select(static pair => $"{pair.Referrer} -> {pair.Protocol}")];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Negative and positive control for rule (g) and the pairing it allows: the step layer and the activity layer of a protocol pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c>, <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>) may
	/// reference the protocol package <c>NetTiller.Protocol.&lt;X&gt;</c> and no other protocol package; the contracts and the bodies of the protocol pack, a layer of the other engine, a name that holds a second engine segment, and the
	/// engine layers of every other pack, of a pack whose name only starts like it, and of the built-in layers may not reference one at all.
	/// </summary>
	[Fact]
	public void ProtocolReferrerRule_ShouldAcceptAnEngineLayerOfAPackForItsOwnProtocolPackageOnly()
	{
		// Arrange
		const string NETCONF = "NetTiller.Protocol.NetConf";
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Protocol.NetConf.Workflow.Steps", NETCONF, SSH_PROTOCOL_NAME),
			Node("NetTiller.Protocol.NetConf.DTFx.Activities", SSH_PROTOCOL_NAME),
			Node("NetTiller.Protocol.Net.Workflow.Steps", NETCONF),
			Node("NetTiller.Protocol.NetConf.Extras", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflow", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflow.Abstractions", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx.Abstractions", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflow.Activities", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx.Workflow.Steps", NETCONF),
			Node("NetTiller.Protocol.NetConf.Workflowish", NETCONF),
			Node("NetTiller.Protocol.NetConf.workflow.Steps", NETCONF),
			Node("NetTiller.Governance.Workflow.Steps", SSH_PROTOCOL_NAME, NETCONF),
			Node("NetTiller.Workflow.Steps", NETCONF),
			Node(NETCONF, "NetTiller.Core"),
			Node("NetTiller.Protocol.Net", "NetTiller.Core"),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node("NetTiller.Protocol.NetConf.Workflow.Steps", NETCONF),
			Node("NetTiller.Protocol.NetConf.DTFx.Activities", NETCONF),
			Node("NetTiller.Protocol.Net.Workflow.Steps", "NetTiller.Protocol.Net"),
			Node(NETCONF, "NetTiller.Core"),
			Node("NetTiller.Protocol.Net", "NetTiller.Core"),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(dirty);
		List<string> accepted = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(clean);

		// Assert
		AssertLines(
			[
				$"NetTiller.Governance.Workflow.Steps references {NETCONF}",
				$"NetTiller.Governance.Workflow.Steps references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Protocol.Net.Workflow.Steps references {NETCONF}",
				$"NetTiller.Protocol.NetConf.DTFx references {NETCONF}",
				$"NetTiller.Protocol.NetConf.DTFx.Abstractions references {NETCONF}",
				$"NetTiller.Protocol.NetConf.DTFx.Activities references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Protocol.NetConf.DTFx.Workflow.Steps references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Extras references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow.Abstractions references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow.Activities references {NETCONF}",
				$"NetTiller.Protocol.NetConf.Workflow.Steps references {SSH_PROTOCOL_NAME}",
				$"NetTiller.Protocol.NetConf.Workflowish references {NETCONF}",
				$"NetTiller.Protocol.NetConf.workflow.Steps references {NETCONF}",
				$"NetTiller.Workflow.Steps references {NETCONF}",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Negative control for rule (f): the SSH library declared by the core, by a project the core reaches, by the Telnet package or injected by a shared build file is flagged for
	/// the roots that reach it, and is not flagged for the SSH package that is allowed to declare it.
	/// </summary>
	[Fact]
	public void SshLibraryRule_ShouldFlagTheLibraryOutsideTheSshPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "Core.Helper"), Node("Core.Helper"), Node(TELNET_PROTOCOL_NAME, "NetTiller.Core"), Node(SSH_PROTOCOL_NAME, "NetTiller.Core"));
		Dictionary<string, ProjectManifest> inCore = new() { ["NetTiller.Core"] = Packages(SSH_LIBRARY_PACKAGE) };
		Dictionary<string, ProjectManifest> inHelper = new() { ["Core.Helper"] = Packages("ssh.net") };
		Dictionary<string, ProjectManifest> inTelnet = new() { [TELNET_PROTOCOL_NAME] = Packages(SSH_LIBRARY_PACKAGE) };
		Dictionary<string, ProjectManifest> inSsh = new() { [SSH_PROTOCOL_NAME] = Packages(SSH_LIBRARY_PACKAGE) };
		CentralReferences injected = CentralReferences.Unconditional([], [SSH_LIBRARY_PACKAGE]);

		// Act
		List<string> core = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None, inCore, SSH_LIBRARY_PACKAGE);
		List<string> helper = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None, inHelper, SSH_LIBRARY_PACKAGE);
		List<string> telnet = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find(TELNET_PROTOCOL_NAME)!], CentralReferences.None, inTelnet, SSH_LIBRARY_PACKAGE);
		List<string> central = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], injected, new Dictionary<string, ProjectManifest>(), SSH_LIBRARY_PACKAGE);
		List<string> ssh = NetTillerStandaloneRules.FindPackageInClosure(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None, inSsh, SSH_LIBRARY_PACKAGE);

		// Assert
		Assert.Equal([$"NetTiller.Core declares package {SSH_LIBRARY_PACKAGE}"], core);
		Assert.Equal([$"Core.Helper declares package {SSH_LIBRARY_PACKAGE}"], helper);
		Assert.Equal([$"{TELNET_PROTOCOL_NAME} declares package {SSH_LIBRARY_PACKAGE}"], telnet);
		Assert.Contains($"NetTiller.Core gets package {SSH_LIBRARY_PACKAGE} injected by the shared build files", central);
		Assert.Empty(ssh);
	}

	/// <summary>
	/// Negative control for the reference rule of the protocol packages and of their test projects: an extra or a missing reference is flagged, the exact set is not.
	/// </summary>
	[Fact]
	public void UnexpectedReferenceRule_ShouldFlagAnExtraAndAMissingReferenceOfAProtocolPackageAndItsTests()
	{
		// Arrange
		ProjectNode pluginExtra = Node(SSH_PROTOCOL_NAME, "NetTiller.Core", "NetTiller.Templates.TextExtract");
		ProjectNode pluginMissing = Node(TELNET_PROTOCOL_NAME);
		ProjectNode testsExtra = Node("NetTiller.Protocol.Telnet.Tests", TELNET_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, SSH_PROTOCOL_NAME);
		ProjectNode testsExact = Node("NetTiller.Protocol.Ssh.Tests", SSH_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME);

		// Act
		List<string> forPluginExtra = NetTillerStandaloneRules.FindUnexpectedReferences(pluginExtra, AllowedProtocolReferences);
		List<string> forPluginMissing = NetTillerStandaloneRules.FindUnexpectedReferences(pluginMissing, AllowedProtocolReferences);
		List<string> forTestsExtra = NetTillerStandaloneRules.FindUnexpectedReferences(testsExtra, AllowedTelnetProtocolTestsReferences);
		List<string> forTestsExact = NetTillerStandaloneRules.FindUnexpectedReferences(testsExact, AllowedSshProtocolTestsReferences);

		// Assert
		Assert.Equal([$"{SSH_PROTOCOL_NAME} references NetTiller.Templates.TextExtract"], forPluginExtra);
		Assert.Equal([$"{TELNET_PROTOCOL_NAME} does not reference NetTiller.Core"], forPluginMissing);
		Assert.Equal([$"NetTiller.Protocol.Telnet.Tests references {SSH_PROTOCOL_NAME}"], forTestsExtra);
		Assert.Empty(forTestsExact);
	}

	/// <summary>
	/// Negative control for rule (a): a chain <c>NetTiller -> NetTiller.Helper -> X</c> must be flagged for every
	/// forbidden <c>X</c>, including a <c>Workflow.Steps.*</c> project two hops away and the workflow engine's own
	/// contracts project.
	/// </summary>
	/// <param name="forbidden">The forbidden project the synthetic chain ends in.</param>
	[Theory]
	[InlineData("Workflow")]
	[InlineData("Workflow.Abstractions")]
	[InlineData("Workflow.Api")]
	[InlineData("Workflow.Steps.Data")]
	[InlineData("Workflow.Store.PostgreSQL")]
	[InlineData("DTFx")]
	[InlineData("DTFx.Core")]
	[InlineData("DTFx.Activities.Ssh")]
	[InlineData("NetTiller.DTFx")]
	[InlineData("NetTiller.DTFx.Activities")]
	[InlineData("ServiceNow.DTFx.Abstractions")]
	public void ForbiddenProjectRule_ShouldFlagATransitiveReference(string forbidden)
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper", forbidden), Node(forbidden));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], CentralReferences.None);

		// Assert
		Assert.Contains($"NetTiller.Core reaches {forbidden}", violations);
	}

	/// <summary>
	/// Negative control for rule (a): an injected project reference to a forbidden project is flagged even though it never
	/// appears in any project file's own <c>ProjectReference</c> items.
	/// </summary>
	[Fact]
	public void ForbiddenProjectRule_ShouldFlagACentrallyInjectedReference()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));
		CentralReferences central = CentralReferences.Unconditional(["Workflow"], []);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], central);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>
	/// Negative control for rule (a): a project reached only through a centrally injected project is still in the closure.
	/// </summary>
	[Fact]
	public void ForbiddenProjectRule_ShouldFlagAReferenceReachedThroughACentralInjection()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"), Node("NetTiller.Injected", "Workflow.Bad"), Node("Workflow.Bad"));
		CentralReferences central = CentralReferences.Unconditional(["NetTiller.Injected"], []);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], central);

		// Assert
		Assert.Contains("NetTiller.Core reaches Workflow.Bad", violations);
	}

	/// <summary>
	/// Negative control for rule (b): a workflow-engine or Durable Task package is flagged whatever its casing, whether
	/// the root, a transitively referenced project, a project-local build file or a shared build file declares it.
	/// </summary>
	/// <param name="packageId">The forbidden package id.</param>
	[Theory]
	[InlineData("GoldBull.Workflow")]
	[InlineData("GoldBull.Workflow.Abstractions")]
	[InlineData("goldbull.workflow")]
	[InlineData("LLL.DurableTask.Worker")]
	[InlineData("lll.durabletask.core")]
	[InlineData("Microsoft.Azure.DurableTask.Core")]
	[InlineData("GoldBull.DTFx.Core")]
	public void ForbiddenPackageRule_ShouldFlagAnEnginePackageAnywhereInTheClosure(string packageId)
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper"));
		ProjectNode root = graph.Find("NetTiller.Core")!;

		// Act
		List<string> inRoot = FindForbiddenPackages(graph, root, new() { ["NetTiller.Core"] = Packages(packageId) });
		List<string> inDependency = FindForbiddenPackages(graph, root, new() { ["NetTiller.Helper"] = Packages("SSH.NET", packageId) });
		List<string> inCentralFiles = NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [root], CentralReferences.Unconditional([], [packageId]), new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Single(inRoot);
		Assert.Single(inDependency);
		Assert.Contains($"NetTiller.Core gets package {packageId} injected by the shared build files", inCentralFiles);
	}

	/// <summary>
	/// Positive control for rule (b): ordinary packages, including the DI and Options abstractions the libraries do use,
	/// are not flagged.
	/// </summary>
	[Fact]
	public void ForbiddenPackageRule_ShouldAcceptOrdinaryPackages()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));

		// Act
		List<string> violations = FindForbiddenPackages(
			graph,
			graph.Find("NetTiller.Core")!,
			new() { ["NetTiller.Core"] = Packages("SSH.NET", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Options", "Roslynator.Analyzers") });

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Negative control for rule (c): any declared package, however innocuous, makes the engine rule fail.
	/// </summary>
	[Fact]
	public void EngineRule_ShouldFlagAnyDeclaredPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("TextExtract"));
		Dictionary<string, ProjectManifest> manifests = new() { ["TextExtract"] = Packages("System.Memory") };

		// Act
		List<string> violations = NetTillerStandaloneRules.FindDeclaredPackageReferences([graph.Find("TextExtract")!], manifests);

		// Assert
		Assert.Equal(["TextExtract declares package System.Memory"], violations);
	}

	/// <summary>
	/// Negative control for rule (d): ASP.NET Core packages and the concrete hosting packages are flagged, case-insensitively.
	/// </summary>
	/// <param name="packageId">The offending package id.</param>
	[Theory]
	[InlineData("Microsoft.AspNetCore.Http")]
	[InlineData("microsoft.aspnetcore.http")]
	[InlineData("Microsoft.AspNetCore.Http.Abstractions")]
	[InlineData("Microsoft.Extensions.Hosting")]
	[InlineData("microsoft.extensions.hosting")]
	[InlineData("Microsoft.Extensions.Hosting.Systemd")]
	public void WebHostRule_ShouldFlagAspNetCoreAndConcreteHostingPackages(string packageId)
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper"));
		ProjectNode root = graph.Find("NetTiller.Core")!;

		// Act
		List<string> inRoot = FindWebHost(graph, root, new() { ["NetTiller.Core"] = Packages(packageId) });
		List<string> inDependency = FindWebHost(graph, root, new() { ["NetTiller.Helper"] = Packages(packageId) });

		// Assert
		Assert.Single(inRoot);
		Assert.Single(inDependency);
	}

	/// <summary>
	/// Negative control for rule (d): the ASP.NET shared framework and the web, worker and Razor SDKs are flagged even
	/// though none of them is a <c>PackageReference</c>.
	/// </summary>
	[Fact]
	public void WebHostRule_ShouldFlagTheAspNetFrameworkReferenceAndWebSdks()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.Helper"), Node("NetTiller.Helper"));
		ProjectNode root = graph.Find("NetTiller.Core")!;

		// Act
		List<string> framework = FindWebHost(graph, root, new() { ["NetTiller.Helper"] = new([], ["Microsoft.AspNetCore.App"], null) });
		List<string> webSdk = FindWebHost(graph, root, new() { ["NetTiller.Core"] = new([], [], "Microsoft.NET.Sdk.Web") });
		List<string> workerSdk = FindWebHost(graph, root, new() { ["NetTiller.Helper"] = new([], [], "Microsoft.NET.Sdk.Worker") });

		// Assert
		Assert.Single(framework);
		Assert.Single(webSdk);
		Assert.Single(workerSdk);
	}

	/// <summary>
	/// Positive control for rule (d): the hosting and DI abstractions, plain SDK projects and the Serilog ASP.NET sink
	/// that shares an <c>AspNetCore</c> substring are not flagged.
	/// </summary>
	[Fact]
	public void WebHostRule_ShouldAcceptTheAbstractionsAndThePlainSdk()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));
		Dictionary<string, ProjectManifest> manifests = new()
		{
			["NetTiller.Core"] = new(
				["Microsoft.Extensions.Hosting.Abstractions", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Logging.Abstractions", "Serilog.AspNetCore"],
				["Microsoft.NETCore.App"],
				"Microsoft.NET.Sdk"),
		};

		// Act
		List<string> violations = FindWebHost(graph, graph.Find("NetTiller.Core")!, manifests);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Negative control for rule (d): an ASP.NET package injected by the shared build files is flagged.
	/// </summary>
	[Fact]
	public void WebHostRule_ShouldFlagACentrallyInjectedAspNetCorePackage()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));

		// Act
		List<string> violations = NetTillerStandaloneRules.FindWebHostReferences(
			graph,
			[graph.Find("NetTiller.Core")!],
			CentralReferences.Unconditional([], ["Microsoft.AspNetCore.App.Ref"]),
			new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Single(violations);
	}

	/// <summary>
	/// Negative control for the integration project's reference rule: a project that references anything besides the allowed projects, or that lacks one of them,
	/// is flagged; exactly the allowed set is not.
	/// </summary>
	[Fact]
	public void UnexpectedReferenceRule_ShouldFlagAnExtraAndAMissingReference()
	{
		// Arrange
		ProjectNode extra = Node("NetTiller.Integration.Standalone.Tests", "ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract", "NetTiller.TestKit", "Workflow");
		ProjectNode missing = Node("NetTiller.Integration.Standalone.Tests", "ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract");
		ProjectNode exact = Node("NetTiller.Integration.Standalone.Tests", "ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract", "NetTiller.TestKit");

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedIntegrationReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedIntegrationReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedIntegrationReferences);

		// Assert
		Assert.Equal(["NetTiller.Integration.Standalone.Tests references Workflow"], forExtra);
		Assert.Equal(["NetTiller.Integration.Standalone.Tests does not reference NetTiller.TestKit"], forMissing);
		Assert.Empty(forExact);
	}

	/// <summary>
	/// Negative control for the shared test library's reference rule: a library that references anything besides <c>NetTiller.Core</c>, <c>NetTiller.Testing</c>, <c>NetTiller.Drivers</c> and its two transport packages, or that lost one of them, is flagged.
	/// </summary>
	[Fact]
	public void UnexpectedReferenceRule_ShouldFlagAnExtraAndAMissingReferenceOfTheTestKit()
	{
		// Arrange
		ProjectNode extra = Node(TEST_KIT_PROJECT_NAME, "ContainerLab.Testing", "NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Drivers", "NetTiller.Testing", "Workflow");
		ProjectNode missing = Node(TEST_KIT_PROJECT_NAME);
		ProjectNode exact = Node(TEST_KIT_PROJECT_NAME, "ContainerLab.Testing", "NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Drivers", "NetTiller.Testing");

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedTestKitReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedTestKitReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedTestKitReferences);

		// Assert
		Assert.Equal(["NetTiller.TestKit references Workflow"], forExtra);
		Assert.Equal(
			[
				"NetTiller.TestKit does not reference ContainerLab.Testing",
				"NetTiller.TestKit does not reference NetTiller.Core",
				"NetTiller.TestKit does not reference NetTiller.Drivers",
				"NetTiller.TestKit does not reference NetTiller.Protocol.Ssh",
				"NetTiller.TestKit does not reference NetTiller.Protocol.Telnet",
				"NetTiller.TestKit does not reference NetTiller.Testing",
			],
			forMissing);
		Assert.Empty(forExact);
	}

	/// <summary>
	/// Negative control for the integration project's closure rules: a forbidden project reached only through the shared test library (the integration project references the library,
	/// which references the forbidden project) is flagged for the integration project, so the library cannot be used to smuggle a project into the standalone proof.
	/// </summary>
	/// <param name="forbidden">The forbidden project the synthetic chain ends in.</param>
	[Theory]
	[InlineData("Workflow")]
	[InlineData("NetTiller.DTFx")]
	[InlineData("NetTiller.DTFx.Abstractions")]
	[InlineData("NetTiller.DTFx.Activities")]
	public void IntegrationProjectRules_ShouldFlagAForbiddenProjectReachedThroughTheTestKit(string forbidden)
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			Node("NetTiller.Integration.Standalone.Tests", "NetTiller.Core", "NetTiller.Templates.TextExtract", TEST_KIT_PROJECT_NAME),
			Node(TEST_KIT_PROJECT_NAME, "NetTiller.Core", forbidden),
			Node("NetTiller.Core"),
			Node("NetTiller.Templates.TextExtract"),
			Node(forbidden));
		ProjectNode root = graph.Find("NetTiller.Integration.Standalone.Tests")!;

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [root], CentralReferences.None);

		// Assert
		Assert.Equal([$"NetTiller.Integration.Standalone.Tests reaches {forbidden}"], violations);
	}

	/// <summary>
	/// Negative control for the shared test library's own rules: a Durable Task package, an ASP.NET Core package, the ASP.NET shared framework and a web SDK declared by the library
	/// are flagged for the library and for a project that reaches it, while the packages the library really declares are not.
	/// </summary>
	[Fact]
	public void TestKitRules_ShouldFlagDurableTaskAndAspNetCoreAndAcceptItsOwnPackages()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			Node("NetTiller.Integration.Standalone.Tests", TEST_KIT_PROJECT_NAME),
			Node(TEST_KIT_PROJECT_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"));
		ProjectNode testKit = graph.Find(TEST_KIT_PROJECT_NAME)!;
		ProjectNode standalone = graph.Find("NetTiller.Integration.Standalone.Tests")!;
		Dictionary<string, ProjectManifest> declaresDurableTask = new() { [TEST_KIT_PROJECT_NAME] = Packages("FxSsh", "LLL.DurableTask.Client") };
		Dictionary<string, ProjectManifest> declaresAspNet = new() { [TEST_KIT_PROJECT_NAME] = Packages("Microsoft.AspNetCore.Http", "FxSsh") };
		Dictionary<string, ProjectManifest> declaresFramework = new() { [TEST_KIT_PROJECT_NAME] = new([], ["Microsoft.AspNetCore.App"], null) };
		Dictionary<string, ProjectManifest> declaresWebSdk = new() { [TEST_KIT_PROJECT_NAME] = new([], [], "Microsoft.NET.Sdk.Web") };
		Dictionary<string, ProjectManifest> own = new() { [TEST_KIT_PROJECT_NAME] = Packages("FxSsh", "Testcontainers", "xunit.v3.extensibility.core", "xunit.v3.assert") };

		// Act
		List<string> durableTaskForTestKit = NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [testKit], CentralReferences.None, declaresDurableTask);
		List<string> durableTaskForStandalone = NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [standalone], CentralReferences.None, declaresDurableTask);
		List<string> aspNetPackage = NetTillerStandaloneRules.FindWebHostReferences(graph, [testKit], CentralReferences.None, declaresAspNet);
		List<string> aspNetFramework = NetTillerStandaloneRules.FindWebHostReferences(graph, [testKit], CentralReferences.None, declaresFramework);
		List<string> webSdk = NetTillerStandaloneRules.FindWebHostReferences(graph, [testKit], CentralReferences.None, declaresWebSdk);
		List<string> accepted =
		[
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [testKit], CentralReferences.None, own),
			.. NetTillerStandaloneRules.FindWebHostReferences(graph, [testKit], CentralReferences.None, own),
		];

		// Assert
		Assert.Equal([$"{TEST_KIT_PROJECT_NAME} declares package LLL.DurableTask.Client"], durableTaskForTestKit);
		Assert.Equal([$"{TEST_KIT_PROJECT_NAME} declares package LLL.DurableTask.Client"], durableTaskForStandalone);
		Assert.Equal([$"{TEST_KIT_PROJECT_NAME} declares package Microsoft.AspNetCore.Http"], aspNetPackage);
		Assert.Equal([$"{TEST_KIT_PROJECT_NAME} declares FrameworkReference Microsoft.AspNetCore.App"], aspNetFramework);
		Assert.Equal([$"{TEST_KIT_PROJECT_NAME} uses SDK Microsoft.NET.Sdk.Web"], webSdk);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that the test project tree loader follows a <c>ProjectReference</c> into <c>test/</c> and stops at <c>src/</c>: loading the standalone integration project yields the
	/// project, the shared test library and the Docker test library that library references, and none of the <c>src/</c> projects the graph already holds.
	/// </summary>
	[Fact]
	public void LoadTestProjectTree_ShouldFollowTestReferencesAndStopAtSource()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<ProjectNode> tree = NetTillerStandaloneRules.LoadTestProjectTree(repositoryRoot, INTEGRATION_PROJECT_PATH);

		// Assert
		Assert.Equal(["ContainerLab.Testing", "NetTiller.Integration.Standalone.Tests", TEST_KIT_PROJECT_NAME], tree.Select(static project => project.Name));
		Assert.All(tree, static project => Assert.StartsWith("test/", project.RelativePath, StringComparison.Ordinal));
	}

	/// <summary>
	/// Negative control for the integration project's closure rules: a root named like the project, that reaches a forbidden project through an allowed one, or declares a
	/// workflow-engine package, is flagged, while the test-only packages it legitimately declares are not.
	/// </summary>
	[Fact]
	public void IntegrationProjectRules_ShouldFlagAForbiddenClosureAndAcceptTheTestOnlyPackages()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Integration.Standalone.Tests", "NetTiller.Core", "NetTiller.Templates.TextExtract"),
			Node("NetTiller.Core", "NetTiller.Helper"),
			Node("NetTiller.Templates.TextExtract"),
			Node("NetTiller.Helper", "Workflow.Steps.Ssh"),
			Node("Workflow.Steps.Ssh"));
		ProjectReferenceGraph clean = GraphOf(Node("NetTiller.Integration.Standalone.Tests", "NetTiller.Core"), Node("NetTiller.Core"));
		Dictionary<string, ProjectManifest> declaresWorkflow = new() { ["NetTiller.Integration.Standalone.Tests"] = Packages("FxSsh", "GoldBull.Workflow.Api.Client") };
		Dictionary<string, ProjectManifest> testOnly = new() { ["NetTiller.Integration.Standalone.Tests"] = Packages("FxSsh", "Testcontainers", "xunit.v3.mtp-v2") };

		// Act
		List<string> reachesTheWorkflowProduct = NetTillerStandaloneRules.FindForbiddenProjectReferences(dirty, [dirty.Find("NetTiller.Integration.Standalone.Tests")!], CentralReferences.None);
		List<string> workflowPackage = NetTillerStandaloneRules.FindForbiddenPackageReferences(clean, [clean.Find("NetTiller.Integration.Standalone.Tests")!], CentralReferences.None, declaresWorkflow);
		List<string> accepted = NetTillerStandaloneRules.FindForbiddenPackageReferences(clean, [clean.Find("NetTiller.Integration.Standalone.Tests")!], CentralReferences.None, testOnly);

		// Assert
		Assert.Equal(["NetTiller.Integration.Standalone.Tests reaches Workflow.Steps.Ssh"], reachesTheWorkflowProduct);
		Assert.Single(workflowPackage);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Negative control for rules (a), (b), (d), (e) and (f) on the drivers: a project that bears the name of the umbrella package or of a vendor driver project and that references the workflow engine, declares an engine package, an ASP.NET Core package and
	/// the SSH library and reaches a protocol package is flagged by each rule, and one that references the core alone is flagged by none. The roots are chosen by name from the standalone projects that the tree yields, as the rules choose them on the tree, so the
	/// fixture also proves that the umbrella and the vendors are among them.
	/// </summary>
	/// <param name="subject">The name of the project under test.</param>
	[Theory]
	[InlineData("NetTiller.Drivers")]
	[InlineData("NetTiller.Drivers.Cisco")]
	public void StandaloneRules_ShouldFlagEachViolationOfTheUmbrellaAndOfAVendorDriverProject(string subject)
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(Node("NetTiller.Core"), Node(SSH_PROTOCOL_NAME, "NetTiller.Core"), Node("Workflow"), Node(subject, "NetTiller.Core", "Workflow", SSH_PROTOCOL_NAME));
		ProjectReferenceGraph clean = GraphOf(Node("NetTiller.Core"), Node(SSH_PROTOCOL_NAME, "NetTiller.Core"), Node(subject, "NetTiller.Core"));
		Dictionary<string, ProjectManifest> dirtyManifests = new()
		{
			[subject] = Packages("GoldBull.Workflow", "Microsoft.AspNetCore.Http", SSH_LIBRARY_PACKAGE),
			[SSH_PROTOCOL_NAME] = Packages(SSH_LIBRARY_PACKAGE),
		};
		Dictionary<string, ProjectManifest> cleanManifests = new() { [SSH_PROTOCOL_NAME] = Packages(SSH_LIBRARY_PACKAGE) };
		string[] expectedLibrary = [$"{subject} declares package SSH.NET", "NetTiller.Protocol.Ssh declares package SSH.NET"];

		// Act
		List<ProjectNode> dirtyRoots = [.. NetTillerProjects(dirty)];
		List<string> forEngine = NetTillerStandaloneRules.FindForbiddenProjectReferences(dirty, dirtyRoots, CentralReferences.None);
		List<string> forEnginePackage = NetTillerStandaloneRules.FindForbiddenPackageReferences(dirty, dirtyRoots, CentralReferences.None, dirtyManifests);
		List<string> forWebHost = NetTillerStandaloneRules.FindWebHostReferences(dirty, dirtyRoots, CentralReferences.None, dirtyManifests);
		List<string> forProtocol = NetTillerStandaloneRules.FindProtocolPackageReaches(dirty, dirtyRoots, CentralReferences.None);
		List<string> forLibrary = NetTillerStandaloneRules.FindPackageInClosure(dirty, dirtyRoots.Where(static project => !string.Equals(project.Name, SSH_PROTOCOL_NAME, StringComparison.Ordinal)), CentralReferences.None, dirtyManifests, SSH_LIBRARY_PACKAGE);
		List<ProjectNode> cleanRoots = [.. NetTillerProjects(clean)];
		List<string> forClean =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(clean, cleanRoots, CentralReferences.None),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(clean, cleanRoots, CentralReferences.None, cleanManifests),
			.. NetTillerStandaloneRules.FindWebHostReferences(clean, cleanRoots, CentralReferences.None, cleanManifests),
			.. NetTillerStandaloneRules.FindProtocolPackageReaches(clean, cleanRoots, CentralReferences.None),
			.. NetTillerStandaloneRules.FindPackageInClosure(clean, cleanRoots.Where(static project => !string.Equals(project.Name, SSH_PROTOCOL_NAME, StringComparison.Ordinal)), CentralReferences.None, cleanManifests, SSH_LIBRARY_PACKAGE),
		];

		// Assert
		Assert.Contains(dirtyRoots, project => string.Equals(project.Name, subject, StringComparison.Ordinal));
		Assert.Multiple(
			() => Assert.Empty(forClean),
			() => Assert.Equal([$"{subject} reaches Workflow"], forEngine),
			() => Assert.Equal([$"{subject} declares package GoldBull.Workflow"], forEnginePackage),
			() => Assert.Equal([$"{subject} declares package Microsoft.AspNetCore.Http"], forWebHost),
			() => Assert.Equal([$"{subject} reaches NetTiller.Protocol.Ssh"], forProtocol),
			() => Assert.Equal(expectedLibrary.Order(StringComparer.Ordinal), forLibrary.Order(StringComparer.Ordinal)));
	}

	/// <summary>
	/// Positive control: a clean synthetic graph, shaped like the real one, passes every rule.
	/// </summary>
	[Fact]
	public void Rules_ShouldPassACleanSyntheticGraph()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			Node("NetTiller.Core"),
			Node("TextExtract"),
			Node("NetTiller.Templates.TextExtract", "TextExtract", "NetTiller.Core"),
			Node("Utils"));
		Dictionary<string, ProjectManifest> manifests = new()
		{
			["NetTiller.Core"] = Packages("SSH.NET", "Microsoft.Extensions.DependencyInjection.Abstractions", "Microsoft.Extensions.Options"),
			["NetTiller.Templates.TextExtract"] = Packages("Microsoft.Extensions.DependencyInjection.Abstractions"),
		};
		CentralReferences central = CentralReferences.Unconditional(["Utils"], ["Roslynator.Analyzers"]);
		List<ProjectNode> roots = [.. graph.Projects.Where(static project => NetTillerStandaloneRules.IsNetTillerProject(project.Name))];

		// Act
		List<string> violations =
		[
			.. NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, roots, central),
			.. NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, roots, central, manifests),
			.. NetTillerStandaloneRules.FindWebHostReferences(graph, roots, central, manifests),
			.. NetTillerStandaloneRules.FindDeclaredPackageReferences([graph.Find("TextExtract")!], manifests),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Violations in a graph that should be clean", violations));
	}

	/// <summary>
	/// Verifies that the closure walk terminates on a reference cycle instead of looping forever.
	/// </summary>
	[Fact]
	public void ClosureOf_ShouldTerminateOnAReferenceCycle()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core", "NetTiller.A"), Node("NetTiller.A", "NetTiller.B"), Node("NetTiller.B", "NetTiller.A", "NetTiller.Core"));

		// Act
		HashSet<string> closure = NamesOf(NetTillerStandaloneRules.ClosureOf(graph, graph.Find("NetTiller.Core")!, CentralReferences.None));

		// Assert
		Assert.Equal(["NetTiller.A", "NetTiller.B"], closure.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the manifest reader expands semicolon-separated <c>Include</c> lists, reads <c>FrameworkReference</c>
	/// and <c>GlobalPackageReference</c> items and the <c>Sdk</c> attribute, and ignores <c>Update</c> and <c>PackageVersion</c>
	/// entries, which add no reference.
	/// </summary>
	[Fact]
	public void ParseManifest_ShouldReadEveryKindOfReference()
	{
		// Arrange
		XDocument document = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk.Web">
				<ItemGroup>
					<PackageReference Include="A.One;A.Two" />
					<PackageReference Include="B" Version="1" />
					<PackageReference Update="Ignored" />
					<GlobalPackageReference Include="C" />
					<PackageVersion Include="AlsoIgnored" Version="1" />
					<FrameworkReference Include="Microsoft.AspNetCore.App" />
				</ItemGroup>
			</Project>
			""");

		// Act
		ProjectManifest manifest = NetTillerStandaloneRules.ParseManifest(document);

		// Assert
		Assert.Equal(["A.One", "A.Two", "B", "C"], manifest.PackageReferences);
		Assert.Equal(["Microsoft.AspNetCore.App"], manifest.FrameworkReferences);
		Assert.Equal("Microsoft.NET.Sdk.Web", manifest.Sdk);
	}

	/// <summary>
	/// Negative control for the disk readers: a workflow-engine package declared only in a project's <c>build/Project.props</c>,
	/// which reaches every consumer through <c>Directory.Build.targets</c>, is found by <see cref="NetTillerStandaloneRules.LoadManifest"/>.
	/// </summary>
	[Fact]
	public void LoadManifest_ShouldIncludePackagesDeclaredInProjectLocalBuildProps()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), "nt-standalone-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(directory, "build"));

		try
		{
			string projectFile = Path.Combine(directory, "NetTiller.csproj");
			File.WriteAllText(projectFile, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><PackageReference Include=\"SSH.NET\" /></ItemGroup></Project>");
			File.WriteAllText(Path.Combine(directory, "build", "Project.props"), "<Project><ItemGroup><PackageReference Include=\"GoldBull.Workflow\" /></ItemGroup></Project>");
			File.WriteAllText(Path.Combine(directory, "build", "Project.targets"), "<Project><ItemGroup><PackageReference Include=\"Microsoft.AspNetCore.App.Ref\" /></ItemGroup></Project>");

			// Act
			ProjectManifest manifest = NetTillerStandaloneRules.LoadManifest(projectFile);

			// Assert
			Assert.Contains("SSH.NET", manifest.PackageReferences);
			Assert.Contains("GoldBull.Workflow", manifest.PackageReferences);
			Assert.Contains(manifest.PackageReferences, NetTillerStandaloneRules.IsForbiddenPackage);
			Assert.Contains(manifest.PackageReferences, NetTillerStandaloneRules.IsWebHostPackage);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>
	/// Verifies that, with nothing injected, the rules' closure is exactly the one <see cref="ProjectReferenceGraph.TransitiveDependenciesOf"/>
	/// computes for the same declared references, so the rules and the existing product-architecture tests agree on what a project reaches.
	/// </summary>
	[Fact]
	public void ClosureOf_WithoutInjections_ShouldMatchTheGraphsOwnTransitiveWalk()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations =
		[
			.. graph.Projects
				.Where(project => !NamesOf(NetTillerStandaloneRules.ClosureOf(graph, project, CentralReferences.None))
					.SetEquals(graph.TransitiveDependenciesOf(project).Select(static dependency => dependency.Name)))
				.Select(static project => project.Name)
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects whose closure differs from ProjectReferenceGraph", violations));
	}

	/// <summary>
	/// Negative control for rule (a): an injected project that itself references a forbidden project is flagged for a
	/// project the condition selects by name, and left alone for a project it does not select.
	/// </summary>
	[Fact]
	public void ForbiddenProjectRule_ShouldHonourTheConditionOfAnInjection()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"), Node("Apps.Cli.Tool"), Node("NetTiller.Cli", "Workflow.Bad"), Node("Workflow.Bad"));
		CentralReferences central = new([new CentralItem(true, "NetTiller.Cli", ["$(MSBuildProjectName.StartsWith('Apps.Cli.'))"])]);

		// Act
		List<string> forNetTiller = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], central);
		List<string> forCliApp = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("Apps.Cli.Tool")!], central);

		// Assert
		Assert.Empty(forNetTiller);
		Assert.Equal(["Apps.Cli.Tool reaches Workflow.Bad"], forCliApp);
	}

	/// <summary>
	/// Negative control for rule (b): a package injected under a condition the evaluator cannot decide is treated as
	/// applying, so an unfamiliar condition can never hide a workflow-engine package.
	/// </summary>
	[Fact]
	public void ForbiddenPackageRule_ShouldTreatAnUndecidableInjectionConditionAsApplying()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));
		CentralReferences central = new(
		[
			new CentralItem(false, "GoldBull.Workflow", ["'$(SomeFutureFlag)' == 'true'"]),
			new CentralItem(false, "GoldBull.Workflow.Abstractions", ["$(MSBuildProjectName.StartsWith('Workflow.'))"]),
		]);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [graph.Find("NetTiller.Core")!], central, new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal(["NetTiller.Core gets package GoldBull.Workflow injected by the shared build files"], violations);
	}

	/// <summary>
	/// Verifies the condition evaluator against every kind of condition the shared build files actually use, plus the
	/// unknown and unparsable cases that must resolve to "applies".
	/// </summary>
	/// <param name="condition">The MSBuild condition.</param>
	/// <param name="projectName">The project name.</param>
	/// <param name="expected">Whether the item is expected to apply.</param>
	[Theory]
	[InlineData(null, "NetTiller.Core", true)]
	[InlineData(" '$(MSBuildProjectName)' != 'CodeTools' ", "NetTiller.Core", true)]
	[InlineData(" '$(MSBuildProjectName)' != 'CodeTools' ", "CodeTools", false)]
	[InlineData(" '$(MSBuildProjectName)' != 'Utils' And '$(MSBuildProjectName)' != 'CodeTools' ", "Utils", false)]
	[InlineData(" '$(MSBuildProjectName)' != 'Utils' And '$(MSBuildProjectName)' != 'CodeTools' ", "NetTiller.Core", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Apps.Cli.')) ", "NetTiller.Core", false)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Apps.Cli.')) ", "Apps.Cli.Tool", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Workflow.')) And $(MSBuildProjectName.EndsWith('.PostgreSQL')) ", "Workflow.Store.PostgreSQL", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Workflow.')) And $(MSBuildProjectName.EndsWith('.PostgreSQL')) ", "NetTiller.Core", false)]
	[InlineData(" '$(MSBuildProjectName)' == 'Workflow' Or ( $(MSBuildProjectName.StartsWith('Workflow.')) And !$(MSBuildProjectName.StartsWith('Workflow.Steps.')) And !$(MSBuildProjectName.EndsWith('.Abstractions')) ) ", "Workflow", true)]
	[InlineData(" '$(MSBuildProjectName)' == 'Workflow' Or ( $(MSBuildProjectName.StartsWith('Workflow.')) And !$(MSBuildProjectName.StartsWith('Workflow.Steps.')) And !$(MSBuildProjectName.EndsWith('.Abstractions')) ) ", "Workflow.Steps.Ssh", false)]
	[InlineData(" '$(MSBuildProjectName)' == 'Workflow' Or ( $(MSBuildProjectName.StartsWith('Workflow.')) And !$(MSBuildProjectName.StartsWith('Workflow.Steps.')) And !$(MSBuildProjectName.EndsWith('.Abstractions')) ) ", "NetTiller.Core", false)]
	[InlineData(" '$(IsPackable)' == 'true' ", "NetTiller.Core", true)]
	[InlineData(" '$(OutputType)' == 'Exe' And $(MSBuildProjectName.StartsWith('Apps.')) ", "NetTiller.Core", false)]
	[InlineData(" '$(OutputType)' == 'Exe' Or $(MSBuildProjectName.StartsWith('NetTiller')) ", "NetTiller.Core", true)]
	[InlineData(" Exists('build/Project.props') ", "NetTiller.Core", true)]
	[InlineData(" $(Configuration.StartsWith('Debug')) ", "NetTiller.Core", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Apps.') ", "NetTiller.Core", true)]
	[InlineData(" totally not msbuild ", "NetTiller.Core", true)]
	public void ConditionEvaluator_ShouldDecideByProjectNameAndTreatEverythingElseAsApplying(string? condition, string projectName, bool expected)
	{
		// Arrange & Act
		bool applies = MSBuildConditionEvaluator.AppliesTo(condition, projectName);

		// Assert
		Assert.Equal(expected, applies);
	}

	/// <summary>
	/// Verifies that the shared-build-file reader keeps the conditions of an item and of its enclosing groups, expands
	/// <c>$(SolutionDir)</c>-rooted project paths to project names, and reads <c>GlobalPackageReference</c> items.
	/// </summary>
	[Fact]
	public void CentralItemsOf_ShouldCaptureConditionsProjectNamesAndGlobalPackages()
	{
		// Arrange
		XDocument document = XDocument.Parse(
			"""
			<Project>
				<ItemGroup Condition=" $(MSBuildProjectName.StartsWith('Workflow.')) ">
					<PackageReference Include="Microsoft.Extensions.Options" />
					<ProjectReference Include="$(SolutionDir)src\foundation\Telemetry\Telemetry.csproj" Condition=" '$(A)' == 'b' " />
				</ItemGroup>
				<ItemGroup>
					<GlobalPackageReference Include="Some.Analyzer" />
				</ItemGroup>
			</Project>
			""");

		// Act
		List<CentralItem> items = [.. NetTillerStandaloneRules.CentralItemsOf(document)];

		// Assert
		Assert.Equal(3, items.Count);
		Assert.False(items[0].IsProject);
		Assert.Equal("Microsoft.Extensions.Options", items[0].Include);
		Assert.Equal(["$(MSBuildProjectName.StartsWith('Workflow.'))"], items[0].Conditions);
		Assert.True(items[1].IsProject);
		Assert.Equal("Telemetry", items[1].Include);
		Assert.Equal(["$(MSBuildProjectName.StartsWith('Workflow.'))", "'$(A)' == 'b'"], items[1].Conditions);
		Assert.Equal("Some.Analyzer", items[2].Include);
		Assert.Empty(items[2].Conditions);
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
