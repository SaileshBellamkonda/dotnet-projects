// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
	/// <summary>
	/// Negative control for the integration project's reference rule: a project that references anything besides the allowed projects, or that lacks one of them,
	/// is flagged; exactly the allowed set is not.
	/// </summary>
	[Fact]
	public void UnexpectedReferenceRule_ShouldFlagAnExtraAndAMissingReference()
	{
		// Arrange
		ProjectNode extra = Node("NetTiller.Integration.Standalone.Tests", "Berth", "ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract", "NetTiller.TestKit", "Workflow");
		ProjectNode missing = Node("NetTiller.Integration.Standalone.Tests", "Berth", "ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract");
		ProjectNode exact = Node("NetTiller.Integration.Standalone.Tests", "Berth", "ContainerLab", "NetTiller.Core", "NetTiller.Governance.Approval", "NetTiller.Governance.AuditChain", "NetTiller.Governance.DenyLists", "NetTiller.Governance.PolicyEngine", "NetTiller.Resilience", "NetTiller.Templates.TextExtract", "NetTiller.TestKit");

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
	/// Negative control for the shared test library's reference rule: a library that references anything besides <c>NetTiller.Core</c>, <c>NetTiller.Testing</c>, <c>NetTiller.Drivers</c>, its two transport packages and <c>Ssh.Server</c>, or that lost one of them, is flagged.
	/// </summary>
	[Fact]
	public void UnexpectedReferenceRule_ShouldFlagAnExtraAndAMissingReferenceOfTheTestKit()
	{
		// Arrange
		ProjectNode extra = Node(TEST_KIT_PROJECT_NAME, "Berth", "ContainerLab.Testing", "NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Drivers", "NetTiller.Testing", "Ssh.Server", "Workflow");
		ProjectNode missing = Node(TEST_KIT_PROJECT_NAME);
		ProjectNode exact = Node(TEST_KIT_PROJECT_NAME, "Berth", "ContainerLab.Testing", "NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Drivers", "NetTiller.Testing", "Ssh.Server");

		// Act
		List<string> forExtra = NetTillerStandaloneRules.FindUnexpectedReferences(extra, AllowedTestKitReferences);
		List<string> forMissing = NetTillerStandaloneRules.FindUnexpectedReferences(missing, AllowedTestKitReferences);
		List<string> forExact = NetTillerStandaloneRules.FindUnexpectedReferences(exact, AllowedTestKitReferences);

		// Assert
		Assert.Equal(["NetTiller.TestKit references Workflow"], forExtra);
		Assert.Equal(
			[
				"NetTiller.TestKit does not reference Berth",
				"NetTiller.TestKit does not reference ContainerLab.Testing",
				"NetTiller.TestKit does not reference NetTiller.Core",
				"NetTiller.TestKit does not reference NetTiller.Drivers",
				"NetTiller.TestKit does not reference NetTiller.Protocol.Ssh",
				"NetTiller.TestKit does not reference NetTiller.Protocol.Telnet",
				"NetTiller.TestKit does not reference NetTiller.Testing",
				"NetTiller.TestKit does not reference Ssh.Server",
			],
			forMissing);
		Assert.Empty(forExact);
	}

	/// <summary>
	/// Negative control for the integration project's closure rules: a forbidden project reached only through the shared test library (the integration project references the library,
	/// which references the forbidden project) is flagged for the integration project, so the library cannot be used to bring a project into the standalone proof.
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
			Node("NetTiller.Integration.Standalone.Tests", "Berth", "NetTiller.Core", "NetTiller.Templates.TextExtract", TEST_KIT_PROJECT_NAME),
			Node(TEST_KIT_PROJECT_NAME, "Berth", "NetTiller.Core", forbidden),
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
			Node(TEST_KIT_PROJECT_NAME, "Berth", "NetTiller.Core"),
			Node("NetTiller.Core"));
		ProjectNode testKit = graph.Find(TEST_KIT_PROJECT_NAME)!;
		ProjectNode standalone = graph.Find("NetTiller.Integration.Standalone.Tests")!;
		Dictionary<string, ProjectManifest> declaresDurableTask = new() { [TEST_KIT_PROJECT_NAME] = Packages("Microsoft.Extensions.DependencyInjection", "LLL.DurableTask.Client") };
		Dictionary<string, ProjectManifest> declaresAspNet = new() { [TEST_KIT_PROJECT_NAME] = Packages("Microsoft.AspNetCore.Http", "Microsoft.Extensions.DependencyInjection") };
		Dictionary<string, ProjectManifest> declaresFramework = new() { [TEST_KIT_PROJECT_NAME] = new([], ["Microsoft.AspNetCore.App"], null) };
		Dictionary<string, ProjectManifest> declaresWebSdk = new() { [TEST_KIT_PROJECT_NAME] = new([], [], "Microsoft.NET.Sdk.Web") };
		Dictionary<string, ProjectManifest> own = new() { [TEST_KIT_PROJECT_NAME] = Packages("Microsoft.Extensions.DependencyInjection", "Testcontainers", "xunit.v3.extensibility.core", "xunit.v3.assert") };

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
	/// workflow-engine package, is flagged, while the test-only packages it may declare are not.
	/// </summary>
	[Fact]
	public void IntegrationProjectRules_ShouldFlagAForbiddenClosureAndAcceptTheTestOnlyPackages()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Node("NetTiller.Integration.Standalone.Tests", "Berth", "NetTiller.Core", "NetTiller.Templates.TextExtract"),
			Node("NetTiller.Core", "NetTiller.Helper"),
			Node("NetTiller.Templates.TextExtract"),
			Node("NetTiller.Helper", "Workflow.Steps.Ssh"),
			Node("Workflow.Steps.Ssh"));
		ProjectReferenceGraph clean = GraphOf(Node("NetTiller.Integration.Standalone.Tests", "Berth", "NetTiller.Core"), Node("NetTiller.Core"));
		Dictionary<string, ProjectManifest> declaresWorkflow = new() { ["NetTiller.Integration.Standalone.Tests"] = Packages("Npgsql", "GoldBull.Workflow.Api.Client") };
		Dictionary<string, ProjectManifest> testOnly = new() { ["NetTiller.Integration.Standalone.Tests"] = Packages("Npgsql", "Testcontainers", "xunit.v3.mtp-v2") };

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
}
