// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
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
	/// and no workflow-engine package, declared or centrally injected, in the project or in the shared test library it references. Its test dependencies (Berth)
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
	/// suite needs (Berth) and the ASP.NET Core framework reference, so a rename or a move cannot make the rules pass on an empty or wrong project.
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
		Assert.Contains("Microsoft.AspNetCore.App", manifest.FrameworkReferences);
	}

	/// <summary>
	/// Verifies that the shared test library references only <c>NetTiller.Core</c>, the test-support package (the fake clock), the umbrella package of the device drivers, its two transport packages (a real client needs a transport), the shared Docker test library and <c>Ssh.Server</c> (the in-process SSH servers of the fixtures): it must not grow a reference to a project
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
		Assert.Contains("Microsoft.Extensions.DependencyInjection", manifest.PackageReferences);
		Assert.Contains("Ssh.Server", project.References.Select(static edge => edge.Name));
		Assert.Contains("Berth", project.References.Select(static edge => edge.Name));
		Assert.Contains("xunit.v3.extensibility.core", manifest.PackageReferences);
		Assert.Contains("xunit.v3.assert", manifest.PackageReferences);
		Assert.DoesNotContain(manifest.PackageReferences, static id => id.StartsWith("xunit.v3.mtp", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "xunit.v3", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(manifest.PackageReferences, static id => id.StartsWith("Microsoft.Testing.", StringComparison.OrdinalIgnoreCase));
	}
}
