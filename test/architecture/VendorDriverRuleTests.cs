// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Pins the shape of the vendor driver projects (<c>NetTiller.Drivers.&lt;Vendor&gt;</c>) and of the umbrella package of the device drivers (<c>NetTiller.Drivers</c>): see <see cref="VendorDriverRules"/> for the clauses.
/// </summary>
/// <remarks>
/// <para>
/// The vendor rules judge the vendor projects of the tree, and every clause is proven by a fixture as well: a conforming synthetic project the rule accepts, and one violating
/// project for each forbidden thing, whose findings are compared with literal lines. The test of the tree does not count the vendors; it compares the vendors that the tracked files hold with the vendors that the rule judges, so it holds for
/// any number of vendors. The rule of the umbrella is proven on the tree as well as on fixtures.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class VendorDriverRuleTests
{
	private const string ACME = "NetTiller.Drivers.Acme";

	private const string ACME_TESTS = "NetTiller.Drivers.Acme.Tests";

	private const string UMBRELLA = "NetTiller.Drivers";

	/// <summary>
	/// Verifies, on names, which projects are vendors: <c>NetTiller.Drivers.</c> and exactly one more segment. The umbrella, a look-alike prefix, a test project, a name with a further segment, an engine-facing name and a name in another case are not.
	/// </summary>
	/// <param name="name">The project name.</param>
	/// <param name="expected">Whether the name is a vendor project.</param>
	[Theory]
	[InlineData("NetTiller.Drivers.Acme", true)]
	[InlineData("NetTiller.Drivers.MikroTik", true)]
	[InlineData("NetTiller.Drivers.PaloAlto", true)]
	[InlineData("NetTiller.Drivers", false)]
	[InlineData("NetTiller.Drivers.", false)]
	[InlineData("NetTiller.DriversLike.Acme", false)]
	[InlineData("NetTiller.DriversLikeAcme", false)]
	[InlineData("NetTiller.Drivers.Tests", false)]
	[InlineData("NetTiller.Drivers.Acme.Tests", false)]
	[InlineData("NetTiller.Drivers.Acme.Helper", false)]
	[InlineData("NetTiller.Drivers.Workflow", false)]
	[InlineData("NetTiller.Drivers.DTFx", false)]
	[InlineData("NetTiller.Drivers.Acme.Workflow.Steps", false)]
	[InlineData("nettiller.drivers.Acme", false)]
	[InlineData("NetTiller.Protocol.Drivers.Acme", false)]
	[InlineData("Acme", false)]
	public void IsVendorProject_OnNames_JudgesByTheNameAlone(string name, bool expected)
	{
		// Act
		bool actual = VendorDriverRules.IsVendorProject(name);

		// Assert
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies the derivation of the vendors from file paths: the project files of the vendors below <c>src/nettiller</c>, in ordinal order, and neither the umbrella, nor a test project, nor an engine-facing layer, nor a helper with a further
	/// segment, nor a project outside <c>src/nettiller</c>; an empty tree has no vendor.
	/// </summary>
	[Fact]
	public void DeriveVendorProjects_OnFixturePaths_PicksUpTheVendorsOnly()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/Drivers/NetTiller.Drivers.csproj",
			"src/nettiller/Drivers/Beta/NetTiller.Drivers.Beta.csproj",
			"src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj",
			"src/nettiller/Drivers/Acme/Workflow/Steps/NetTiller.Drivers.Acme.Workflow.Steps.csproj",
			"src/nettiller/Drivers/Helper/NetTiller.Drivers.Acme.Helper.csproj",
			"src/nettiller/Drivers/Acme/Readme.txt",
			"src/other/Drivers/NetTiller.Drivers.Gamma.csproj",
			"test/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.Tests.csproj",
		];

		// Act
		ImmutableArray<string> vendors = VendorDriverRules.DeriveVendorProjects(paths);
		ImmutableArray<string> none = VendorDriverRules.DeriveVendorProjects(["src/nettiller/Core/NetTiller.Core.csproj", "src/nettiller/Drivers/NetTiller.Drivers.csproj"]);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme", "NetTiller.Drivers.Beta"], vendors);
		Assert.Empty(none);
	}

	/// <summary>
	/// Verifies, on the tree, that every vendor project that the tracked files hold is judged and conforms, and that no project file below <c>src/nettiller/Drivers</c> is misplaced. The graph is the one in which the references of the build files are
	/// merged. The number of vendors is not asserted here, so the test holds for any number of vendor projects.
	/// </summary>
	[Fact]
	public void VendorProjects_OnTheTree_ShouldHoldToTheVendorShape()
	{
		// Arrange
		ProjectReferenceGraph graph = TreeGraph();
		string root = graph.RepositoryRoot;
		IReadOnlyList<string> tracked = RepositoryFiles.Enumerate(root, "src/nettiller");
		ImmutableArray<string> derived = VendorDriverRules.DeriveVendorProjects(tracked);
		List<ProjectNode> vendors = VendorDriverRules.FindVendors(graph);
		Dictionary<string, IReadOnlyList<string>> grants = vendors.ToDictionary(static vendor => vendor.Name, vendor => VendorDriverRules.LoadGrants(root, vendor, tracked), StringComparer.Ordinal);

		// Act
		List<string> violations =
		[
			.. VendorDriverRules.FindVendorViolations(graph, NetTillerStandaloneRules.LoadManifests(graph), grants),
			.. vendors
				.Where(static vendor => !NetTillerStandaloneRules.IsNetTillerProject(vendor.Name))
				.Select(static vendor => $"{vendor.Name} is a vendor project but is not derived as a standalone NetTiller project"),
		];

		// Assert
		Assert.All(derived, name => Assert.Contains(name, vendors.Select(static vendor => vendor.Name)));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Vendor driver projects that break the weight budget", violations));
	}

	/// <summary>
	/// Verifies, on the tree, that the umbrella references the core and vendor projects only, in its project file and in its build files, and declares no package. The rule itself reports a missing umbrella project and a missing core reference, so the
	/// test cannot pass on a project that is gone or that lost its only dependency; the umbrella is also one of the standalone projects that the other rules judge.
	/// </summary>
	[Fact]
	public void Umbrella_OnTheTree_ShouldReferenceOnlyTheCoreAndVendorProjectsAndDeclareNoPackage()
	{
		// Arrange
		ProjectReferenceGraph graph = TreeGraph();

		// Act
		List<string> violations = VendorDriverRules.FindUmbrellaViolations(graph, NetTillerStandaloneRules.LoadManifests(graph));

		// Assert
		Assert.True(NetTillerStandaloneRules.IsNetTillerProject("NetTiller.Drivers"));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("The umbrella package of the drivers references or declares more than the weight budget allows", violations));
	}

	/// <summary>
	/// Verifies, on the tree, that no project below <c>src</c> other than the composition roots below <c>src/apps</c> references the umbrella, in its project file or in its build files, so that no library pulls the umbrella and every vendor into its closure.
	/// </summary>
	[Fact]
	public void Umbrella_OnTheTree_ShouldBeReferencedByTheCompositionRootsOnly()
	{
		// Arrange
		ProjectReferenceGraph graph = TreeGraph();

		// Act
		List<string> violations = VendorDriverRules.FindUmbrellaReferrers(graph);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects below src that reference the umbrella package of the drivers", violations));
	}

	/// <summary>
	/// Verifies, on the tree, that the folder of the drivers is a required root of the reflection scan and of the banned-API scan while a vendor project exists, and the tree holds vendor projects: the test fails
	/// when one of the two scans treats the folder as optional again. The vendors are those that the tracked files hold and those that
	/// the graph finds on disk, so a vendor that is not yet tracked is seen as well.
	/// </summary>
	[Fact]
	public void DriversFolder_OnTheTree_ShouldBeARequiredScanRootOnceAVendorProjectExists()
	{
		// Arrange
		ProjectReferenceGraph graph = TreeGraph();
		string[] vendors =
		[
			.. VendorDriverRules.DeriveVendorProjects(RepositoryFiles.Enumerate(graph.RepositoryRoot, "src/nettiller"))
				.Concat(VendorDriverRules.FindVendors(graph).Select(static vendor => vendor.Name))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		// Act
		List<string> violations =
		[
			.. VendorDriverRules.FindDriversFolderNotRequired(vendors, ReflectionRules.RequiredRoots, ReflectionRules.OptionalRoots, "the reflection scan"),
			.. VendorDriverRules.FindDriversFolderNotRequired(vendors, BannedApiRules.ScannedPaths.Except(BannedApiRules.OptionalPaths, StringComparer.Ordinal), BannedApiRules.OptionalPaths, "the banned-API scan"),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Scans that still treat the folder of the drivers as optional although a vendor project exists", violations));
	}

	private static List<string> JudgeVendor(string[] references, string[]? packages = null, string[]? frameworks = null, string? sdk = null, string[]? grants = null, string[]? buildReferences = null)
	{
		ProjectReferenceGraph graph = VendorDriverRules.WithBuildReferences(GraphOf(Node(ACME, references)), new Dictionary<string, IReadOnlyList<string>> { [ACME] = buildReferences ?? [] });
		Dictionary<string, ProjectManifest> manifests = new() { [ACME] = new ProjectManifest([.. packages ?? []], [.. frameworks ?? []], sdk) };
		Dictionary<string, IReadOnlyList<string>> grantsByName = new() { [ACME] = grants ?? [ACME_TESTS] };

		return VendorDriverRules.FindVendorViolations(graph, manifests, grantsByName);
	}

	private static List<string> JudgeUmbrella(string[] references, string[]? packages = null, string[]? buildReferences = null)
	{
		ProjectReferenceGraph graph = VendorDriverRules.WithBuildReferences(GraphOf(Node(UMBRELLA, references)), new Dictionary<string, IReadOnlyList<string>> { [UMBRELLA] = buildReferences ?? [] });
		Dictionary<string, ProjectManifest> manifests = new() { [UMBRELLA] = new ProjectManifest([.. packages ?? []], [], null) };

		return VendorDriverRules.FindUmbrellaViolations(graph, manifests);
	}

	// The graph of the tree, in which the references that the build files add are merged.
	private static ProjectReferenceGraph TreeGraph() =>
		VendorDriverRules.WithBuildReferences(ProjectReferenceGraph.Instance, VendorDriverRules.LoadAllBuildReferences(ProjectReferenceGraph.Instance));

	private static void WriteFile(DirectoryInfo root, string relativePath, string content)
	{
		string file = Path.Combine(root.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, content);
	}

	private static string SeenGrantDocument() =>
		"<Project><ItemGroup><InternalsVisibleTo Include=\"$(AssemblyNamePrefix)Seen.Tests$(AssemblyNameSuffix)\" /></ItemGroup></Project>";

	private static string SeenGrantSource() =>
		"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Seen.Tests\")]\r\n";

	private static string SeenReferenceDocument() =>
		"<Project><ItemGroup><ProjectReference Include=\"..\\..\\Seen\\Seen.csproj\" /></ItemGroup></Project>";

	private static ProjectNode Node(string name, params IEnumerable<string> references) =>
		new(
			name,
			$"src/synthetic/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static ProjectNode NodeAt(string relativePath, params IEnumerable<string> references) =>
		new(
			Path.GetFileNameWithoutExtension(relativePath),
			relativePath,
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static ProjectReferenceGraph GraphOf(params IEnumerable<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", [.. nodes]);
}
