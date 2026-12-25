// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards that no Berth project depends on the .NET Docker API client, and proves that the rule can fail.
/// </summary>
public class BerthClientRuleTests
{
	/// <summary>
	/// Verifies that no project below <c>src/berth/</c> or <c>test/berth/</c> reaches a client package, through its own
	/// references, the projects it references or the shared build files.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void BerthProjects_ShouldNotReachTheDockerApiClient()
	{
		// Arrange
		ProjectReferenceGraph source = ProjectReferenceGraph.Instance;
		string root = source.RepositoryRoot;
		IEnumerable<ProjectNode> tests = Directory
			.EnumerateFiles(Path.Combine(root, "test", "berth"), "*.csproj", SearchOption.AllDirectories)
			.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(root, file))
			.SelectMany(file => NetTillerStandaloneRules.LoadTestProjectTree(root, Path.GetRelativePath(root, file)));
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(root, source.Projects.Concat(tests).DistinctBy(static project => project.Name));
		List<ProjectNode> berth = [.. graph.Projects.Where(BerthClientRules.IsBerthProject)];
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(root, berth.Select(project => Path.Combine(root, project.RelativePath)));

		// Act
		List<string> violations = BerthClientRules.FindClientPackages(graph, central, NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.Contains(berth, static project => project.Name == "Berth");
		Assert.Contains(berth, static project => project.Name == "Berth.Tests");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Berth projects reaching the Docker API client", violations));
	}

	/// <summary>
	/// Control: a Berth project that declares a client package, or one that depends on the client, is reported.
	/// </summary>
	/// <param name="package">The package the project declares.</param>
	[Theory]
	[InlineData("Docker.DotNet")]
	[InlineData("docker.dotnet.enhanced")]
	[InlineData("Testcontainers.PostgreSql")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClientRule_ShouldReportADeclaredPackage(string package)
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create("/repository", [Node("Berth", "src/berth/Core/Berth.csproj")]);

		// Act
		List<string> violations = BerthClientRules.FindClientPackages(graph, CentralReferences.None, Manifests("Berth", package));

		// Assert
		Assert.Equal([$"Berth: Berth references {package}"], violations);
	}

	/// <summary>
	/// Control: a client package that reaches a Berth test project through a project outside Berth is reported.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClientRule_ShouldReportAPackageOfAReferencedProject()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(
			"/repository",
			[Node("Berth.Tests", "test/berth/Core/Berth.Tests.csproj", "ContainerLab"), Node("ContainerLab", "src/foundation/ContainerLab/ContainerLab.csproj")]);

		// Act
		List<string> violations = BerthClientRules.FindClientPackages(graph, CentralReferences.None, Manifests("ContainerLab", "Testcontainers"));

		// Assert
		Assert.Equal(["Berth.Tests: ContainerLab references Testcontainers"], violations);
	}

	/// <summary>
	/// Control: a client package that the shared build files inject is reported, and a project outside Berth that
	/// declares one is not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClientRule_ShouldReportAnInjectedPackageAndLeaveOtherProjectsAlone()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(
			"/repository",
			[Node("Berth", "src/berth/Core/Berth.csproj"), Node("ContainerLab", "src/foundation/ContainerLab/ContainerLab.csproj")]);
		CentralReferences injected = CentralReferences.Unconditional([], ["Docker.DotNet.Enhanced"]);

		// Act
		List<string> violations = BerthClientRules.FindClientPackages(graph, injected, Manifests("ContainerLab", "Testcontainers"));

		// Assert
		Assert.Equal(["Berth: Berth references Docker.DotNet.Enhanced"], violations);
	}

	private static ProjectNode Node(string name, string relativePath, params string[] references)
		=> new(name, relativePath, ProjectTier.Library, "berth", [.. references.Select(static reference => new ProjectEdge(reference, reference))]);

	private static Dictionary<string, ProjectManifest> Manifests(string project, string package)
		=> new(StringComparer.Ordinal) { [project] = new ProjectManifest([package], [], null) };
}
