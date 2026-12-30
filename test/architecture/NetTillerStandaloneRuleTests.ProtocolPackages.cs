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
		Assert.Equal([NETCONF_PROTOCOL_NAME, RESTCONF_PROTOCOL_NAME, SSH_PROTOCOL_NAME, TELNET_PROTOCOL_NAME], ProtocolPackages(graph).Select(static project => project.Name).Order(StringComparer.Ordinal));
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
}
