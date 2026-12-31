// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
	private const string RESTCONF_PROTOCOL_NAME = "NetTiller.Protocol.RestConf";

	private const string RESTCONF_PROTOCOL_TESTS_PATH = "test/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.Tests.csproj";

	private const string NETCONF_PROTOCOL_NAME = "NetTiller.Protocol.NetConf";

	private const string NETCONF_PROTOCOL_TESTS_PATH = "test/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.Tests.csproj";

	private const string GNMI_PROTOCOL_NAME = "NetTiller.Protocol.Gnmi";

	private const string GNMI_PROTOCOL_TESTS_PATH = "test/nettiller/Protocol/Gnmi/NetTiller.Protocol.Gnmi.Tests.csproj";

	private const string SNMP_PROTOCOL_NAME = "NetTiller.Protocol.Snmp";

	private const string SNMP_PROTOCOL_TESTS_PATH = "test/nettiller/Protocol/Snmp/NetTiller.Protocol.Snmp.Tests.csproj";

	/// <summary>
	/// Verifies that every wire-protocol plugin package references only <c>NetTiller.Core</c>: the plugin implements the transport contracts of the core and nothing else, so it
	/// cannot grow a dependency on another plugin, the template packages, Durable Task, the domain or the infrastructure. The SSH package may also reference <c>Ssh.Client</c>
	/// of the <c>ssh</c> product.
	/// </summary>
	[Fact]
	public void ProtocolPackages_ShouldReferenceOnlyCoreNetTiller()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations =
		[
			.. ProtocolPackages(graph).SelectMany(project => NetTillerStandaloneRules.FindUnexpectedProtocolReferences(graph, project, AllowedProtocolReferences))
		];

		// Assert
		Assert.Equal([GNMI_PROTOCOL_NAME, NETCONF_PROTOCOL_NAME, RESTCONF_PROTOCOL_NAME, SNMP_PROTOCOL_NAME, SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME], ProtocolPackages(graph).Select(static project => project.Name).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol packages referencing more or less than NetTiller.Core", violations));
	}

	/// <summary>
	/// Negative control for the <c>ssh</c> exception of the protocol reference rule: only the SSH package may reference the SSH client, no other project of the <c>ssh</c>
	/// product, and it still needs the core and nothing else of NetTiller.
	/// </summary>
	[Fact]
	public void ProtocolReferenceRule_ShouldAcceptSshProjectsForTheSshPackageOnly()
	{
		// Arrange
		ProjectNode ssh = Node(SSH_PROTOCOL_NAME, "NetTiller.Core", "Ssh.Client");
		ProjectNode telnet = Node(TELNET_PROTOCOL_NAME, "NetTiller.Core", "Ssh.Client");
		ProjectNode extra = Node(SSH_PROTOCOL_NAME, "NetTiller.Templates.TextExtract", "Ssh.Algorithms.BouncyCastle", "Ssh.Protocol", "Ssh.Client");
		ProjectReferenceGraph graph = GraphOf(
			Node("NetTiller.Core"),
			Node("NetTiller.Templates.TextExtract"),
			Node("Ssh.Client") with { Product = "ssh" },
			Node("Ssh.Protocol") with { Product = "ssh" },
			Node("Ssh.Algorithms.BouncyCastle") with { Product = "ssh" });

		// Act
		List<string> forSsh = NetTillerStandaloneRules.FindUnexpectedProtocolReferences(graph, ssh, AllowedProtocolReferences);
		List<string> forTelnet = NetTillerStandaloneRules.FindUnexpectedProtocolReferences(graph, telnet, AllowedProtocolReferences);
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedProtocolReferences(graph, extra, AllowedProtocolReferences);

		// Assert
		Assert.Empty(forSsh);
		Assert.Equal([$"{TELNET_PROTOCOL_NAME} references Ssh.Client"], forTelnet);
		Assert.Equal(
			[
				$"{SSH_PROTOCOL_NAME} does not reference NetTiller.Core",
				$"{SSH_PROTOCOL_NAME} references NetTiller.Templates.TextExtract",
				$"{SSH_PROTOCOL_NAME} references Ssh.Algorithms.BouncyCastle",
				$"{SSH_PROTOCOL_NAME} references Ssh.Protocol",
			],
			forExtra.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a project under <c>test/nettiller/</c> may reference any project of <c>src/ssh/</c> whatever its exact list says, and that a project elsewhere and any other
	/// extra reference of a test project are still flagged.
	/// </summary>
	[Fact]
	public void UnexpectedReferenceRule_ShouldAcceptSshProjectsInNetTillerTestProjectsOnly()
	{
		// Arrange
		ProjectNode source = Node(SSH_PROTOCOL_NAME, "NetTiller.Core") with
		{
			References =
			[
				new ProjectEdge("NetTiller.Core", "/synthetic/src/nettiller/Core/NetTiller.Core.csproj"),
				new ProjectEdge("Ssh.Algorithms.BouncyCastle", "/synthetic/src/ssh/Algorithms/BouncyCastle/Ssh.Algorithms.BouncyCastle.csproj"),
				new ProjectEdge("Ssh.Algorithms.Legacy", "/synthetic/src/ssh/Algorithms/Legacy/Ssh.Algorithms.Legacy.csproj"),
				new ProjectEdge("Ssh.Server", "/synthetic/src/ssh/Server/Ssh.Server.csproj"),
			],
		};
		ProjectNode tests = source with { RelativePath = SSH_PROTOCOL_TESTS_PATH };
		ProjectNode otherTests = source with { RelativePath = "test/workflow/Workflow/Workflow.Tests.csproj" };
		ProjectNode testsExtra = tests with { References = [.. tests.References, new ProjectEdge("Workflow", "/synthetic/src/workflow/Workflow/Workflow.csproj")] };
		string[] allowed = ["NetTiller.Core"];
		string[] flagged =
		[
			$"{SSH_PROTOCOL_NAME} references Ssh.Algorithms.BouncyCastle",
			$"{SSH_PROTOCOL_NAME} references Ssh.Algorithms.Legacy",
			$"{SSH_PROTOCOL_NAME} references Ssh.Server",
		];

		// Act
		List<string> forTests = NetTillerStandaloneRules.FindUnexpectedReferences(tests, allowed);
		List<string> forSource = NetTillerStandaloneRules.FindUnexpectedReferences(source, allowed);
		List<string> forOtherTests = NetTillerStandaloneRules.FindUnexpectedReferences(otherTests, allowed);
		List<string> forTestsExtra = NetTillerStandaloneRules.FindUnexpectedReferences(testsExtra, allowed);

		// Assert
		Assert.Empty(forTests);
		Assert.Equal(flagged, forSource);
		Assert.Equal(flagged, forOtherTests);
		Assert.Equal([$"{SSH_PROTOCOL_NAME} references Workflow"], forTestsExtra);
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
	/// Verifies rule (f): no NetTiller project, the SSH protocol package included, declares the SSH.NET package or reaches a project that does. The SSH package sits on <c>Ssh.Client</c>, which the
	/// dependency rows allow to it alone, so the core, the template packages and the Telnet package are free of a wire library.
	/// </summary>
	[Fact]
	public void SshNet_ShouldBeDeclaredByNoNetTillerProject()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		IReadOnlyDictionary<string, ProjectManifest> manifests = NetTillerStandaloneRules.LoadManifests(graph);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindPackageInClosure(
			graph,
			NetTillerProjects(graph),
			LoadCentralReferences(graph),
			manifests,
			SSH_LIBRARY_PACKAGE);

		// Assert
		Assert.Contains(SSH_PROTOCOL_NAME, manifests.Keys);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("SSH.NET declared by a NetTiller project", violations));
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
	/// Verifies that the test project of the RESTCONF package references the package and the shared test library, and nothing else besides the test-support package of the core, so its tests prove that the package stands on the
	/// core alone.
	/// </summary>
	[Fact]
	public void RestConfProtocolTestProject_ShouldReferenceOnlyItsPluginAndTheTestLibraries()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		Assert.True(File.Exists(Path.Combine(repositoryRoot, RESTCONF_PROTOCOL_TESTS_PATH)), $"{RESTCONF_PROTOCOL_TESTS_PATH} does not exist");
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, RESTCONF_PROTOCOL_TESTS_PATH);

		// Act
		string[] references = [.. project.References.Select(static edge => edge.Name)];

		// Assert
		Assert.Contains(RESTCONF_PROTOCOL_NAME, references);
		Assert.Contains(TEST_KIT_PROJECT_NAME, references);
		Assert.Empty(references.Except([RESTCONF_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, TESTING_PROJECT_NAME], StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the test project of the NETCONF package references the package and the shared test library, and nothing else besides the test-support package of the core, so its tests prove that the package stands on the
	/// core alone.
	/// </summary>
	[Fact]
	public void NetConfProtocolTestProject_ShouldReferenceOnlyItsPluginAndTheTestLibraries()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		Assert.True(File.Exists(Path.Combine(repositoryRoot, NETCONF_PROTOCOL_TESTS_PATH)), $"{NETCONF_PROTOCOL_TESTS_PATH} does not exist");
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, NETCONF_PROTOCOL_TESTS_PATH);

		// Act
		string[] references = [.. project.References.Select(static edge => edge.Name)];

		// Assert
		Assert.Contains(NETCONF_PROTOCOL_NAME, references);
		Assert.Contains(TEST_KIT_PROJECT_NAME, references);
		Assert.Empty(references.Except([NETCONF_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, TESTING_PROJECT_NAME], StringComparer.Ordinal));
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
	[InlineData(RESTCONF_PROTOCOL_TESTS_PATH, RESTCONF_PROTOCOL_NAME)]
	[InlineData(NETCONF_PROTOCOL_TESTS_PATH, NETCONF_PROTOCOL_NAME)]
	[InlineData(GNMI_PROTOCOL_TESTS_PATH, GNMI_PROTOCOL_NAME)]
	[InlineData(SNMP_PROTOCOL_TESTS_PATH, SNMP_PROTOCOL_NAME)]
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
	/// Verifies that the test project of the gNMI package references exactly the package, the shared test library and the deny lists.
	/// </summary>
	[Fact]
	public void GnmiProtocolTestProject_ShouldReferenceOnlyItsPluginTheTestKitAndTheDenyLists()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		Assert.True(File.Exists(Path.Combine(repositoryRoot, GNMI_PROTOCOL_TESTS_PATH)), $"{GNMI_PROTOCOL_TESTS_PATH} does not exist");
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, GNMI_PROTOCOL_TESTS_PATH);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindUnexpectedReferences(project, AllowedGnmiProtocolTestsReferences);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The gNMI test project references out of line with the standalone rule", violations));
	}

	/// <summary>
	/// Positive and negative control for the rule above: the exact set passes, another governance package and another protocol package are flagged, and so is a missing deny-list reference.
	/// </summary>
	[Fact]
	public void GnmiProtocolTestProjectRule_ShouldFlagAnyOtherAndAnyMissingReference()
	{
		// Arrange
		const string NAME = $"{GNMI_PROTOCOL_NAME}.Tests";
		ProjectNode exact = Node(NAME, GNMI_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, DENY_LISTS_PROJECT_NAME);
		ProjectNode extra = Node(NAME, GNMI_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, DENY_LISTS_PROJECT_NAME, POLICY_ENGINE_PROJECT_NAME, NETCONF_PROTOCOL_NAME);
		ProjectNode missing = Node(NAME, GNMI_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME);

		// Act
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedGnmiProtocolTestsReferences);
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedGnmiProtocolTestsReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedGnmiProtocolTestsReferences);

		// Assert
		Assert.Empty(forExact);
		Assert.Equal([$"{NAME} references {POLICY_ENGINE_PROJECT_NAME}", $"{NAME} references {NETCONF_PROTOCOL_NAME}"], forExtra);
		Assert.Equal([$"{NAME} does not reference {DENY_LISTS_PROJECT_NAME}"], forMissing);
	}

	/// <summary>
	/// Positive and negative control for the gNMI pack under the protocol rules, with the names of its projects: the package is a protocol package and its twins are not; the step and activity layers may reference it and no other
	/// protocol package; the contracts are bodies, which may reference neither the package nor the core; and the package may not reach another protocol package, nor be reached by one.
	/// </summary>
	[Fact]
	public void GnmiPack_ShouldBeJudgedLikeAnyProtocolPack()
	{
		// Arrange
		string[] contracts = [$"{GNMI_PROTOCOL_NAME}.Workflow.Abstractions", $"{GNMI_PROTOCOL_NAME}.DTFx.Abstractions"];
		string[] layers = [$"{GNMI_PROTOCOL_NAME}.Workflow.Steps", $"{GNMI_PROTOCOL_NAME}.DTFx.Activities"];
		ProjectReferenceGraph dirty = GraphOf(
			Node(layers[0], GNMI_PROTOCOL_NAME, SSH_PROTOCOL_NAME),
			Node(layers[1], NETCONF_PROTOCOL_NAME),
			Node(contracts[0], GNMI_PROTOCOL_NAME),
			Node(contracts[1], "NetTiller.Core"),
			Node(GNMI_PROTOCOL_NAME, "NetTiller.Core", SSH_PROTOCOL_NAME),
			Node(NETCONF_PROTOCOL_NAME, "NetTiller.Core", GNMI_PROTOCOL_NAME),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node(layers[0], GNMI_PROTOCOL_NAME, contracts[0], "NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node(layers[1], GNMI_PROTOCOL_NAME, contracts[1], "NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node(contracts[0], "NetTiller.Workflow.Abstractions"),
			Node(contracts[1], "DTFx.Core"),
			Node(GNMI_PROTOCOL_NAME, "NetTiller.Core"),
			Node("NetTiller.Workflow.Abstractions"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node("NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node("DTFx.Core"),
			Node("NetTiller.Core"));

		// Act
		List<string> referrers = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(dirty);
		List<string> reaches = NetTillerStandaloneRules.FindProtocolPackageReaches(dirty, ProtocolPackages(dirty), CentralReferences.None);
		List<string> bodies = NetTillerStandaloneRules.FindBodyReaches(dirty, CentralReferences.None);
		List<string> acceptedReferrers = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(clean);
		List<string> acceptedReaches = NetTillerStandaloneRules.FindProtocolPackageReaches(clean, ProtocolPackages(clean), CentralReferences.None);
		List<string> acceptedBodies = NetTillerStandaloneRules.FindBodyReaches(clean, CentralReferences.None);

		// Assert
		Assert.True(NetTillerStandaloneRules.IsProtocolProject(GNMI_PROTOCOL_NAME));
		Assert.All(contracts.Concat(layers), static twin => Assert.False(NetTillerStandaloneRules.IsProtocolProject(twin)));
		Assert.All(layers, static layer => Assert.True(NetTillerStandaloneRules.IsProtocolPackSatellite(layer)));
		Assert.All(contracts, static body => Assert.True(NetTillerStandaloneRules.IsBodyProject(body)));
		Assert.Contains($"{layers[0]} references {SSH_PROTOCOL_NAME}", referrers);
		Assert.Contains($"{layers[1]} references {NETCONF_PROTOCOL_NAME}", referrers);
		Assert.Contains($"{contracts[0]} references {GNMI_PROTOCOL_NAME}", referrers);
		Assert.DoesNotContain($"{layers[0]} references {GNMI_PROTOCOL_NAME}", referrers);
		Assert.Contains($"{GNMI_PROTOCOL_NAME} reaches {SSH_PROTOCOL_NAME}", reaches);
		Assert.Contains($"{NETCONF_PROTOCOL_NAME} reaches {GNMI_PROTOCOL_NAME}", reaches);
		Assert.Contains($"{contracts[0]} reaches {GNMI_PROTOCOL_NAME}", bodies);
		Assert.Contains($"{contracts[1]} reaches NetTiller.Core", bodies);
		Assert.Empty(acceptedReferrers);
		Assert.Empty(acceptedReaches);
		Assert.Empty(acceptedBodies);
	}

	/// <summary>
	/// Verifies that the test project of the SNMP package references the package and the shared test library, and nothing else besides the test-support package of the core, so its tests prove that the package stands on the
	/// core alone.
	/// </summary>
	[Fact]
	public void SnmpProtocolTestProject_ShouldReferenceOnlyItsPluginAndTheTestLibraries()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		Assert.True(File.Exists(Path.Combine(repositoryRoot, SNMP_PROTOCOL_TESTS_PATH)), $"{SNMP_PROTOCOL_TESTS_PATH} does not exist");
		ProjectNode project = NetTillerStandaloneRules.LoadProjectNode(repositoryRoot, SNMP_PROTOCOL_TESTS_PATH);

		// Act
		string[] references = [.. project.References.Select(static edge => edge.Name)];

		// Assert
		Assert.Contains(SNMP_PROTOCOL_NAME, references);
		Assert.Contains(TEST_KIT_PROJECT_NAME, references);
		Assert.Empty(references.Except([SNMP_PROTOCOL_NAME, TEST_KIT_PROJECT_NAME, TESTING_PROJECT_NAME], StringComparer.Ordinal));
	}

	/// <summary>
	/// Positive and negative control for the SNMP pack under the protocol rules, with the names of its projects: the package is a protocol package and its twins are not; the step and activity layers may reference it and no other
	/// protocol package; the contracts are bodies, which may reference neither the package nor the core; and the package may not reach another protocol package, nor be reached by one.
	/// </summary>
	[Fact]
	public void SnmpPack_ShouldBeJudgedLikeAnyProtocolPack()
	{
		// Arrange
		string[] contracts = [$"{SNMP_PROTOCOL_NAME}.Workflow.Abstractions", $"{SNMP_PROTOCOL_NAME}.DTFx.Abstractions"];
		string[] layers = [$"{SNMP_PROTOCOL_NAME}.Workflow.Steps", $"{SNMP_PROTOCOL_NAME}.DTFx.Activities"];
		ProjectReferenceGraph dirty = GraphOf(
			Node(layers[0], SNMP_PROTOCOL_NAME, SSH_PROTOCOL_NAME),
			Node(layers[1], NETCONF_PROTOCOL_NAME),
			Node(contracts[0], SNMP_PROTOCOL_NAME),
			Node(contracts[1], "NetTiller.Core"),
			Node(SNMP_PROTOCOL_NAME, "NetTiller.Core", SSH_PROTOCOL_NAME),
			Node(NETCONF_PROTOCOL_NAME, "NetTiller.Core", SNMP_PROTOCOL_NAME),
			Node(SSH_PROTOCOL_NAME, "NetTiller.Core"),
			Node("NetTiller.Core"));
		ProjectReferenceGraph clean = GraphOf(
			Node(layers[0], SNMP_PROTOCOL_NAME, contracts[0], "NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node(layers[1], SNMP_PROTOCOL_NAME, contracts[1], "NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node(contracts[0], "NetTiller.Workflow.Abstractions"),
			Node(contracts[1], "DTFx.Core"),
			Node(SNMP_PROTOCOL_NAME, "NetTiller.Core"),
			Node("NetTiller.Workflow.Abstractions"),
			Node("NetTiller.Workflow.Steps", "NetTiller.Core"),
			Node("NetTiller.DTFx.Activities", "NetTiller.Core"),
			Node("DTFx.Core"),
			Node("NetTiller.Core"));

		// Act
		List<string> referrers = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(dirty);
		List<string> reaches = NetTillerStandaloneRules.FindProtocolPackageReaches(dirty, ProtocolPackages(dirty), CentralReferences.None);
		List<string> bodies = NetTillerStandaloneRules.FindBodyReaches(dirty, CentralReferences.None);
		List<string> acceptedReferrers = NetTillerStandaloneRules.FindUnexpectedProtocolReferrers(clean);
		List<string> acceptedReaches = NetTillerStandaloneRules.FindProtocolPackageReaches(clean, ProtocolPackages(clean), CentralReferences.None);
		List<string> acceptedBodies = NetTillerStandaloneRules.FindBodyReaches(clean, CentralReferences.None);

		// Assert
		Assert.True(NetTillerStandaloneRules.IsProtocolProject(SNMP_PROTOCOL_NAME));
		Assert.All(contracts.Concat(layers), static twin => Assert.False(NetTillerStandaloneRules.IsProtocolProject(twin)));
		Assert.All(layers, static layer => Assert.True(NetTillerStandaloneRules.IsProtocolPackSatellite(layer)));
		Assert.All(contracts, static body => Assert.True(NetTillerStandaloneRules.IsBodyProject(body)));
		Assert.Contains($"{layers[0]} references {SSH_PROTOCOL_NAME}", referrers);
		Assert.Contains($"{layers[1]} references {NETCONF_PROTOCOL_NAME}", referrers);
		Assert.Contains($"{contracts[0]} references {SNMP_PROTOCOL_NAME}", referrers);
		Assert.DoesNotContain($"{layers[0]} references {SNMP_PROTOCOL_NAME}", referrers);
		Assert.Contains($"{SNMP_PROTOCOL_NAME} reaches {SSH_PROTOCOL_NAME}", reaches);
		Assert.Contains($"{NETCONF_PROTOCOL_NAME} reaches {SNMP_PROTOCOL_NAME}", reaches);
		Assert.Contains($"{contracts[0]} reaches {SNMP_PROTOCOL_NAME}", bodies);
		Assert.Contains($"{contracts[1]} reaches NetTiller.Core", bodies);
		Assert.Empty(acceptedReferrers);
		Assert.Empty(acceptedReaches);
		Assert.Empty(acceptedBodies);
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
	/// Verifies that the third-party SSH server library is gone: no project or shared build file of the repository declares it and none pins a version of it. The in-process servers of the tests are built on <c>Ssh.Server</c>.
	/// </summary>
	[Fact]
	public void SshServerLibrary_ShouldBeNeitherDeclaredNorPinned()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string[] folders = ["benchmark", "build", "samples", "src", "test"];
		string[] patterns = ["*.csproj", "*.props", "*.targets"];

		// Act
		Dictionary<string, XDocument> buildFiles = patterns
			.SelectMany(pattern => Directory.EnumerateFiles(root, pattern, SearchOption.TopDirectoryOnly)
				.Concat(folders.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), pattern, SearchOption.AllDirectories))))
			.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(root, file))
			.ToDictionary(file => Path.GetRelativePath(root, file).Replace('\\', '/'), static file => XDocument.Load(file), StringComparer.Ordinal);
		List<string> violations = NetTillerStandaloneRules.FindPackageMentions(buildFiles, SSH_SERVER_PACKAGE);

		// Assert
		Assert.Contains("Directory.Packages.props", buildFiles.Keys);
		Assert.Contains("build/dependabot/DependabotDiscovery.csproj", buildFiles.Keys);
		Assert.Contains(TEST_KIT_PROJECT_PATH, buildFiles.Keys);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The third-party SSH server library is declared or pinned", violations));
	}

	/// <summary>
	/// Negative control for the rule above: a version pin, a project reference in any letter case, a global reference and an update in a list are each flagged, while another package is not.
	/// </summary>
	[Fact]
	public void SshServerLibraryRule_ShouldFlagEveryWayOfNamingThePackage()
	{
		// Arrange
		Dictionary<string, XDocument> buildFiles = new(StringComparer.Ordinal)
		{
			["a.props"] = XDocument.Parse("<Project><ItemGroup><PackageVersion Include=\"FxSsh\" Version=\"1.0.0\" /></ItemGroup></Project>"),
			["b.csproj"] = XDocument.Parse("<Project><ItemGroup><PackageReference Include=\"fxssh\" /></ItemGroup></Project>"),
			["c.targets"] = XDocument.Parse("<Project><ItemGroup><GlobalPackageReference Include=\"FxSsh\" /></ItemGroup></Project>"),
			["d.props"] = XDocument.Parse("<Project><ItemGroup><PackageReference Update=\"Npgsql;FxSsh\" /></ItemGroup></Project>"),
			["e.csproj"] = XDocument.Parse("<Project><ItemGroup><PackageReference Include=\"Npgsql\" /></ItemGroup></Project>"),
		};

		// Act
		List<string> violations = NetTillerStandaloneRules.FindPackageMentions(buildFiles, SSH_SERVER_PACKAGE);

		// Assert
		Assert.Equal(["a.props pins FxSsh", "b.csproj declares FxSsh", "c.targets declares FxSsh", "d.props declares FxSsh"], violations);
	}
}
