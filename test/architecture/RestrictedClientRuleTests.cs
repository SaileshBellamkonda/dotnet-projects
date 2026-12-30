// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards that only test projects depend on a client package whose licence is not permissive, and proves that the rule can
/// fail.
/// </summary>
public class RestrictedClientRuleTests
{
	// Built and run by hand, not packed, and not test projects either.
	private static readonly string[] _foldersOutsideTheSolutionSources = ["samples", "benchmark"];

	/// <summary>
	/// Verifies that no project below <c>src/</c>, <c>samples/</c> or <c>benchmark/</c> reaches a restricted package, through
	/// its own references, the projects it references or the shared build files.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ProjectsOutsideTest_ShouldNotReachARestrictedClient()
	{
		// Arrange
		ProjectReferenceGraph source = ProjectReferenceGraph.Instance;
		string root = source.RepositoryRoot;
		IEnumerable<ProjectNode> unpacked = _foldersOutsideTheSolutionSources
			.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.csproj", SearchOption.AllDirectories))
			.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(root, file))
			.Select(file => NetTillerStandaloneRules.LoadProjectNode(root, Path.GetRelativePath(root, file)));
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(root, source.Projects.Concat(unpacked).DistinctBy(static project => project.Name));
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(root, graph.Projects.Select(project => Path.Combine(root, project.RelativePath)));

		// Act
		List<string> violations = RestrictedClientRules.FindRestrictedPackages(graph, central, NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.Contains(graph.Projects, static project => project.Name == "Berth");
		Assert.Contains(graph.Projects, static project => project.RelativePath.StartsWith("samples/", StringComparison.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects outside test/ reaching a restricted client", violations));
	}

	/// <summary>
	/// Control: a packed project that declares a restricted package is reported.
	/// </summary>
	/// <param name="package">The package the project declares.</param>
	[Theory]
	[InlineData("Oracle.ManagedDataAccess.Core")]
	[InlineData("Net.IBM.Data.Db2-lnx")]
	[InlineData("IBM.Data.Db2.Core")]
	[InlineData("Microsoft.Azure.Kusto.Data")]
	[InlineData("Microsoft.Data.SqlClient")]
	[InlineData("microsoft.data.sqlclient.sni.runtime")]
	[InlineData("FirebirdSql.Data.FirebirdClient")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RestrictedRule_ShouldReportADeclaredPackage(string package)
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create("/repository", [Node("Berth.Modules.Any", "src/berth/Modules/Any/Berth.Modules.Any.csproj")]);

		// Act
		List<string> violations = RestrictedClientRules.FindRestrictedPackages(graph, CentralReferences.None, Manifests("Berth.Modules.Any", package));

		// Assert
		Assert.Equal([$"Berth.Modules.Any: Berth.Modules.Any references {package}"], violations);
	}

	/// <summary>
	/// Control: a packed project that reaches a restricted package through another project, or gets one from the shared build
	/// files, is reported.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RestrictedRule_ShouldReportAReferencedAndAnInjectedPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(
			"/repository",
			[Node("Packed", "src/berth/Packed/Packed.csproj", "Helper"), Node("Helper", "src/foundation/Helper/Helper.csproj")]);

		// Act
		List<string> referenced = RestrictedClientRules.FindRestrictedPackages(graph, CentralReferences.None, Manifests("Helper", "Microsoft.Data.SqlClient"));
		List<string> injected = RestrictedClientRules.FindRestrictedPackages(graph, CentralReferences.Unconditional([], ["FirebirdSql.Data.FirebirdClient"]), Manifests("Helper", "Npgsql"));

		// Assert
		Assert.Equal(["Helper: Helper references Microsoft.Data.SqlClient", "Packed: Helper references Microsoft.Data.SqlClient"], referenced);
		Assert.Equal(
			["Helper: Helper references FirebirdSql.Data.FirebirdClient", "Packed: Helper references FirebirdSql.Data.FirebirdClient", "Packed: Packed references FirebirdSql.Data.FirebirdClient"],
			injected);
	}

	/// <summary>
	/// Control: a test project may declare a restricted package, and permissive clients are not reported.
	/// </summary>
	/// <param name="relativePath">The path of the project.</param>
	/// <param name="package">The package the project declares.</param>
	[Theory]
	[InlineData("test/berth/Modules/Oracle/Any.csproj", "Oracle.ManagedDataAccess.Core")]
	[InlineData("src/berth/Modules/Any/Any.csproj", "MySqlConnector")]
	[InlineData("src/berth/Modules/Any/Any.csproj", "Microsoft.Azure.Cosmos")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RestrictedRule_ShouldLeaveTestProjectsAndPermissiveClientsAlone(string relativePath, string package)
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create("/repository", [Node("Any", relativePath)]);

		// Act
		List<string> violations = RestrictedClientRules.FindRestrictedPackages(graph, CentralReferences.None, Manifests("Any", package));

		// Assert
		Assert.Empty(violations);
	}

	private static ProjectNode Node(string name, string relativePath, params string[] references)
		=> new(name, relativePath, ProjectTier.Library, "berth", [.. references.Select(static reference => new ProjectEdge(reference, reference))]);

	private static Dictionary<string, ProjectManifest> Manifests(string project, string package)
		=> new(StringComparer.Ordinal) { [project] = new ProjectManifest([package], [], null) };
}
