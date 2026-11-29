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
public class VendorDriverRuleTests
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

	/// <summary>
	/// Verifies, on a temporary tree, which files the grants of a project come from: its project file, the props and targets files in its <c>build</c> folder and the C# sources of its own folder that are in the list of tracked files; a source of
	/// another project's folder, of a sibling folder that only starts like the project's folder, a source that is not tracked, a file of another kind and a build file of another project are not read. The names are read bare, without the
	/// assembly name prefix and suffix.
	/// </summary>
	/// <param name="holder">The repository-relative path of the one file that holds the grant, below the root of the temporary tree.</param>
	/// <param name="tracked">Whether the file is in the list of tracked files.</param>
	/// <param name="expected">The grant that the loader must find, or an empty string when it must find none.</param>
	[Theory]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/build/Project.props", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/build/Project.targets", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/Grants.cs", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/Detection/Deep/Grants.cs", true, "Seen.Tests")]
	[InlineData("src/nettiller/Drivers/Acme/Grants.cs", false, "")]
	[InlineData("src/nettiller/Drivers/Acme/Notes.txt", true, "")]
	[InlineData("src/nettiller/Drivers/Beta/Grants.cs", true, "")]
	[InlineData("src/nettiller/Drivers/Beta/build/Project.props", true, "")]
	[InlineData("src/nettiller/Drivers/AcmeLike/Grants.cs", true, "")]
	[InlineData("src/nettiller/Core/Grants.cs", true, "")]
	public void LoadGrants_OnATemporaryTree_ReadsTheFilesOfTheProjectOnly(string holder, bool tracked, string expected)
	{
		// Arrange
		ArgumentException.ThrowIfNullOrWhiteSpace(holder);
		ArgumentNullException.ThrowIfNull(expected);
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-grants-");

		try
		{
			const string PROJECT = "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj";
			WriteFile(root, PROJECT, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, holder, holder.EndsWith(".cs", StringComparison.Ordinal) || holder.EndsWith(".txt", StringComparison.Ordinal) ? SeenGrantSource() : SeenGrantDocument());
			string[] trackedPaths = tracked ? [PROJECT, holder] : [PROJECT];

			// Act
			IReadOnlyList<string> grants = VendorDriverRules.LoadGrants(root.FullName, NodeAt(PROJECT), trackedPaths);

			// Assert
			string[] expectedGrants = expected.Length == 0 ? [] : [expected];
			Assert.Equal(expectedGrants, grants);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the grants of a project are read in the order project file, build files, sources, from all three at once, and that the sources of a project that sits in a folder below it are left out.
	/// </summary>
	[Fact]
	public void LoadGrants_OnAProjectWithAllThreeSourcesAndANestedProject_ReadsEachOnceInOrder()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-grants-");

		try
		{
			const string PROJECT = "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj";
			WriteFile(root, PROJECT, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><InternalsVisibleTo Include=\"$(AssemblyNamePrefix)First.Tests$(AssemblyNameSuffix)\" /></ItemGroup></Project>");
			WriteFile(root, "src/nettiller/Drivers/Acme/build/Project.props", "<Project><ItemGroup><InternalsVisibleTo Include=\"Second.Tests\" /></ItemGroup></Project>");
			WriteFile(root, "src/nettiller/Drivers/Acme/build/Project.targets", "<Project><ItemGroup><InternalsVisibleTo Include=\"Third.Tests\" /></ItemGroup></Project>");
			WriteFile(root, "src/nettiller/Drivers/Acme/Grants.cs", "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Fourth.Tests\")]\r\n");
			WriteFile(root, "src/nettiller/Drivers/Acme/Sub/NetTiller.Drivers.Acme.Sub.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, "src/nettiller/Drivers/Acme/Sub/Grants.cs", "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Nested.Tests\")]\r\n");
			string[] trackedPaths =
			[
				PROJECT,
				"src/nettiller/Drivers/Acme/Grants.cs",
				"src/nettiller/Drivers/Acme/Sub/NetTiller.Drivers.Acme.Sub.csproj",
				"src/nettiller/Drivers/Acme/Sub/Grants.cs",
			];

			// Act
			IReadOnlyList<string> grants = VendorDriverRules.LoadGrants(root.FullName, NodeAt(PROJECT), trackedPaths);

			// Assert
			Assert.Equal(["First.Tests", "Second.Tests", "Third.Tests", "Fourth.Tests"], grants);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the grants of a project come from its project items (an <c>InternalsVisibleTo</c> item and an <c>AssemblyAttribute</c> item), from the build files beside it and from the assembly attributes of its sources, in that order, and not
	/// from other attributes.
	/// </summary>
	[Fact]
	public void ReadGrants_OnItemsBuildFilesAndAttributes_ReadsAllThreeInOrder()
	{
		// Arrange
		XDocument project = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<InternalsVisibleTo Include="$(AssemblyNamePrefix)NetTiller.Drivers.Acme.Tests$(AssemblyNameSuffix)" />
					<AssemblyAttribute Include="System.Runtime.CompilerServices.InternalsVisibleToAttribute" _Parameter1="Item.Tests" />
					<AssemblyAttribute Include="System.CLSCompliantAttribute" _Parameter1="true" />
				</ItemGroup>
			</Project>
			""");
		XDocument build = XDocument.Parse("<Project><ItemGroup><InternalsVisibleTo Include=\"Build.Tests;Second.Tests\" /></ItemGroup></Project>");
		CSharpSourceFile source = CSharpSourceFile.Parse(
			"src/nettiller/Drivers/Acme/Grants.cs",
			"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Source.Tests\")]\r\n[assembly: System.CLSCompliant(true)]\r\nnamespace X;\r\ninternal static class S { }\r\n");

		// Act
		IReadOnlyList<string> grants = VendorDriverRules.ReadGrants(project, [build], [source]);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme.Tests", "Item.Tests", "Build.Tests", "Second.Tests", "Source.Tests"], grants);
	}

	/// <summary>
	/// Verifies that vendors that conform are accepted: one that references the core alone, one that references the core and the profiles package, and a graph without any vendor, which is what the tree is today.
	/// </summary>
	[Fact]
	public void VendorRule_OnConformingVendorsAndOnNoVendor_ReportsNothing()
	{
		// Arrange
		ProjectReferenceGraph both = GraphOf(Node("NetTiller.Drivers.Acme", "NetTiller.Core"), Node("NetTiller.Drivers.Beta", "NetTiller.Core", "NetTiller.Profiles"), Node("NetTiller.Core"), Node("NetTiller.Profiles", "NetTiller.Core"));
		Dictionary<string, IReadOnlyList<string>> grants = new() { ["NetTiller.Drivers.Acme"] = ["NetTiller.Drivers.Acme.Tests"], ["NetTiller.Drivers.Beta"] = ["NetTiller.Drivers.Beta.Tests"] };
		ProjectReferenceGraph none = GraphOf(Node(UMBRELLA, "NetTiller.Core"), Node("NetTiller.Core"));

		// Act
		List<string> forBoth = VendorDriverRules.FindVendorViolations(both, new Dictionary<string, ProjectManifest>(), grants);
		List<string> forNone = VendorDriverRules.FindVendorViolations(none, new Dictionary<string, ProjectManifest>(), new Dictionary<string, IReadOnlyList<string>>());

		// Assert
		Assert.Empty(forBoth);
		Assert.Empty(forNone);
	}

	/// <summary>
	/// Negative control: a vendor that references any project besides the core and the profiles package is flagged, and so is a vendor that does not reference the core, whether it references the profiles package or nothing.
	/// </summary>
	[Fact]
	public void VendorRule_OnAnExtraReferenceAndOnAMissingCore_ReportsEach()
	{
		// Act
		List<string> forExtra = JudgeVendor(["NetTiller.Core", "NetTiller.Profiles", "NetTiller.Health"]);
		List<string> forNothing = JudgeVendor([]);
		List<string> forProfilesOnly = JudgeVendor(["NetTiller.Profiles"]);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme references NetTiller.Health"], forExtra);
		Assert.Equal(["NetTiller.Drivers.Acme does not reference NetTiller.Core"], forNothing);
		Assert.Equal(["NetTiller.Drivers.Acme does not reference NetTiller.Core"], forProfilesOnly);
	}

	/// <summary>
	/// Negative control: a vendor that references a TextExtract project, the engine or the foundation one, is flagged with a line that says so; a name that only starts like the segment is an ordinary extra reference.
	/// </summary>
	[Fact]
	public void VendorRule_OnATextExtractReference_ReportsItAsATextExtractProject()
	{
		// Act
		List<string> lines = JudgeVendor(["NetTiller.Core", "TextExtract", "NetTiller.Templates.TextExtract", "NetTiller.TextExtractLike"]);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme references NetTiller.Templates.TextExtract, a TextExtract project",
				"NetTiller.Drivers.Acme references NetTiller.TextExtractLike",
				"NetTiller.Drivers.Acme references TextExtract, a TextExtract project",
			],
			lines);
	}

	/// <summary>
	/// Negative control: a vendor that references another vendor project is flagged with a line that says so, and the umbrella is an ordinary extra reference.
	/// </summary>
	[Fact]
	public void VendorRule_OnAnotherVendorReference_ReportsItAsAnotherVendor()
	{
		// Act
		List<string> lines = JudgeVendor(["NetTiller.Core", "NetTiller.Drivers.Beta", "NetTiller.Drivers"]);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme references NetTiller.Drivers",
				"NetTiller.Drivers.Acme references NetTiller.Drivers.Beta, another vendor project",
			],
			lines);
	}

	/// <summary>
	/// Negative control with the real names: the Arista package, which keeps its own copy of the building block of the Cisco platforms, is flagged when it references the project of the Cisco drivers, with the line that says the Cisco project is
	/// another vendor project; the references to the core and the profiles package that it is allowed are not flagged.
	/// </summary>
	[Fact]
	public void VendorRule_OnTheAristaProjectThatReferencesTheCiscoProject_ReportsItAsAnotherVendor()
	{
		// Arrange
		const string ARISTA = "NetTiller.Drivers.Arista";
		ProjectReferenceGraph graph = VendorDriverRules.WithBuildReferences(GraphOf(Node(ARISTA, "NetTiller.Core", "NetTiller.Profiles", "NetTiller.Drivers.Cisco")), new Dictionary<string, IReadOnlyList<string>> { [ARISTA] = [] });
		Dictionary<string, ProjectManifest> manifests = new() { [ARISTA] = new ProjectManifest([], [], null) };
		Dictionary<string, IReadOnlyList<string>> grants = new() { [ARISTA] = [ARISTA + ".Tests"] };

		// Act
		List<string> lines = VendorDriverRules.FindVendorViolations(graph, manifests, grants);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Arista references NetTiller.Drivers.Cisco, another vendor project"], lines);
	}

	/// <summary>
	/// Verifies, on the tree, that the project of the Arista package references the core and the profiles package and nothing else, so it holds no reference to the project of the Cisco drivers: the copy of the Cisco building block that the Arista
	/// platform keeps is compared with the original by a test of the aggregate tests through public descriptions, and the package must stay free of the Cisco package.
	/// </summary>
	[Fact]
	public void AristaProject_OnTheTree_ReferencesTheCoreAndTheProfilesAndNoCiscoProject()
	{
		// Arrange
		ProjectReferenceGraph graph = TreeGraph();

		// Act
		ProjectNode? arista = graph.Projects.SingleOrDefault(static project => project.Name == "NetTiller.Drivers.Arista");

		// Assert
		Assert.NotNull(arista);
		Assert.Equal(["NetTiller.Core", "NetTiller.Profiles"], arista.References.Select(static reference => reference.Name).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Negative control: a vendor that references a protocol package is flagged with a line that says so; the engine-facing layer of a protocol pack is a Workflow or DTFx project, not a protocol package.
	/// </summary>
	[Fact]
	public void VendorRule_OnAProtocolPackageReference_ReportsItAsAProtocolPackage()
	{
		// Act
		List<string> lines = JudgeVendor(["NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet", "NetTiller.Protocol.Ssh.Workflow.Steps"]);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme references NetTiller.Protocol.Ssh, a protocol package",
				"NetTiller.Drivers.Acme references NetTiller.Protocol.Ssh.Workflow.Steps, a Workflow or DTFx project",
				"NetTiller.Drivers.Acme references NetTiller.Protocol.Telnet, a protocol package",
			],
			lines);
	}

	/// <summary>
	/// Negative control: a vendor that references the workflow engine, the Durable Task product or an engine-facing layer of NetTiller is flagged with a line that says so.
	/// </summary>
	[Fact]
	public void VendorRule_OnAWorkflowOrDtfxReference_ReportsItAsAnEngineProject()
	{
		// Act
		List<string> lines = JudgeVendor(["NetTiller.Core", "Workflow", "Workflow.Abstractions", "DTFx.Core", "NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities"]);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme references DTFx.Core, a Workflow or DTFx project",
				"NetTiller.Drivers.Acme references NetTiller.DTFx.Activities, a Workflow or DTFx project",
				"NetTiller.Drivers.Acme references NetTiller.Workflow.Steps, a Workflow or DTFx project",
				"NetTiller.Drivers.Acme references Workflow, a Workflow or DTFx project",
				"NetTiller.Drivers.Acme references Workflow.Abstractions, a Workflow or DTFx project",
			],
			lines);
	}

	/// <summary>
	/// Negative control: a vendor that declares any package is flagged for each one, an ASP.NET package and a workflow package included, and a vendor that declares none is not.
	/// </summary>
	[Fact]
	public void VendorRule_OnDeclaredPackages_ReportsEachOne()
	{
		// Act
		List<string> lines = JudgeVendor(["NetTiller.Core"], packages: ["Microsoft.Extensions.Logging.Abstractions", "Microsoft.AspNetCore.Mvc.Core", "GoldBull.Workflow"]);
		List<string> none = JudgeVendor(["NetTiller.Core"], packages: []);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme declares package Microsoft.Extensions.Logging.Abstractions",
				"NetTiller.Drivers.Acme declares package Microsoft.AspNetCore.Mvc.Core",
				"NetTiller.Drivers.Acme declares package GoldBull.Workflow",
			],
			lines);
		Assert.Empty(none);
	}

	/// <summary>
	/// Negative control: a vendor that declares the ASP.NET shared framework, or uses a web SDK, is flagged although neither is a package; a framework that is not a web host and the plain SDK are not.
	/// </summary>
	[Fact]
	public void VendorRule_OnAnAspNetFrameworkAndAWebSdk_ReportsEach()
	{
		// Act
		List<string> forFramework = JudgeVendor(["NetTiller.Core"], frameworks: ["Microsoft.AspNetCore.App", "Microsoft.NETCore.App"]);
		List<string> forSdk = JudgeVendor(["NetTiller.Core"], sdk: "Microsoft.NET.Sdk.Web");
		List<string> forPlainSdk = JudgeVendor(["NetTiller.Core"], sdk: "Microsoft.NET.Sdk");

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme declares FrameworkReference Microsoft.AspNetCore.App"], forFramework);
		Assert.Equal(["NetTiller.Drivers.Acme uses SDK Microsoft.NET.Sdk.Web"], forSdk);
		Assert.Empty(forPlainSdk);
	}

	/// <summary>
	/// Negative control for the grants: a vendor that grants nothing, grants a foreign project, grants its own test project and a foreign one, grants its own test project twice, or grants a name that only looks like its own test project is
	/// flagged; one grant to its own test project is not.
	/// </summary>
	[Fact]
	public void VendorRule_OnTheGrants_RequiresExactlyOneToTheOwnTestProject()
	{
		// Act
		List<string> forOwn = JudgeVendor(["NetTiller.Core"], grants: ["NetTiller.Drivers.Acme.Tests"]);
		List<string> forNone = JudgeVendor(["NetTiller.Core"], grants: []);
		List<string> forForeign = JudgeVendor(["NetTiller.Core"], grants: ["NetTiller.Drivers.Beta.Tests"]);
		List<string> forSecond = JudgeVendor(["NetTiller.Core"], grants: ["NetTiller.Drivers.Acme.Tests", "NetTiller.Health.Tests"]);
		List<string> forTwice = JudgeVendor(["NetTiller.Core"], grants: ["NetTiller.Drivers.Acme.Tests", "NetTiller.Drivers.Acme.Tests"]);
		List<string> forLookAlike = JudgeVendor(["NetTiller.Core"], grants: ["NetTiller.drivers.Acme.Tests"]);
		List<string> forUmbrellaTests = JudgeVendor(["NetTiller.Core"], grants: ["NetTiller.Drivers.Tests"]);

		// Assert
		Assert.Empty(forOwn);
		Assert.Equal(["NetTiller.Drivers.Acme grants no InternalsVisibleTo, but its test project NetTiller.Drivers.Acme.Tests needs one"], forNone);
		Assert.Equal(["NetTiller.Drivers.Acme grants InternalsVisibleTo to NetTiller.Drivers.Beta.Tests, which is not its own test project NetTiller.Drivers.Acme.Tests"], forForeign);
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme grants InternalsVisibleTo to NetTiller.Health.Tests, which is not its own test project NetTiller.Drivers.Acme.Tests",
				"NetTiller.Drivers.Acme grants 2 InternalsVisibleTo items, but exactly one is allowed",
			],
			forSecond);
		Assert.Equal(["NetTiller.Drivers.Acme grants 2 InternalsVisibleTo items, but exactly one is allowed"], forTwice);
		Assert.Equal(["NetTiller.Drivers.Acme grants InternalsVisibleTo to NetTiller.drivers.Acme.Tests, which is not its own test project NetTiller.Drivers.Acme.Tests"], forLookAlike);
		Assert.Equal(["NetTiller.Drivers.Acme grants InternalsVisibleTo to NetTiller.Drivers.Tests, which is not its own test project NetTiller.Drivers.Acme.Tests"], forUmbrellaTests);
	}

	/// <summary>
	/// Verifies the order of the findings of one vendor, with every kind of fault at once: the references in name order, the missing core, the packages, the framework, the SDK and the grants.
	/// </summary>
	[Fact]
	public void VendorRule_OnEveryFaultAtOnce_ReportsInTheDocumentedOrder()
	{
		// Act
		List<string> lines = JudgeVendor(["Workflow", "NetTiller.Health", "NetTiller.Drivers.Beta"], packages: ["Some.Package"], frameworks: ["Microsoft.AspNetCore.App"], sdk: "Microsoft.NET.Sdk.Web", grants: []);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme references NetTiller.Drivers.Beta, another vendor project",
				"NetTiller.Drivers.Acme references NetTiller.Health",
				"NetTiller.Drivers.Acme references Workflow, a Workflow or DTFx project",
				"NetTiller.Drivers.Acme does not reference NetTiller.Core",
				"NetTiller.Drivers.Acme declares package Some.Package",
				"NetTiller.Drivers.Acme declares FrameworkReference Microsoft.AspNetCore.App",
				"NetTiller.Drivers.Acme uses SDK Microsoft.NET.Sdk.Web",
				"NetTiller.Drivers.Acme grants no InternalsVisibleTo, but its test project NetTiller.Drivers.Acme.Tests needs one",
			],
			lines);
	}

	/// <summary>
	/// Verifies that each vendor of a graph is judged on its own, in name order, and that the projects that are not vendors (the umbrella, a helper with a further segment, an engine-facing layer) are not judged by the vendor rule even when
	/// they reference what a vendor must not.
	/// </summary>
	[Fact]
	public void VendorRule_OnSeveralProjects_JudgesEachVendorAndNothingElse()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			Node("NetTiller.Drivers.Beta", "NetTiller.Core", "Workflow"),
			Node("NetTiller.Drivers.Acme", "NetTiller.Core", "NetTiller.Health"),
			Node("NetTiller.Drivers.Gamma", "NetTiller.Core"),
			Node(UMBRELLA, "NetTiller.Core", "Workflow", "NetTiller.Health"),
			Node("NetTiller.Drivers.Acme.Helper", "Workflow"),
			Node("NetTiller.Drivers.Acme.Workflow.Steps", "Workflow"),
			Node("NetTiller.Core"));
		Dictionary<string, IReadOnlyList<string>> grants = new()
		{
			["NetTiller.Drivers.Acme"] = ["NetTiller.Drivers.Acme.Tests"],
			["NetTiller.Drivers.Beta"] = ["NetTiller.Drivers.Beta.Tests"],
			["NetTiller.Drivers.Gamma"] = ["NetTiller.Drivers.Gamma.Tests"],
		};

		// Act
		List<string> lines = VendorDriverRules.FindVendorViolations(graph, new Dictionary<string, ProjectManifest>(), grants);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers.Acme references NetTiller.Health",
				"NetTiller.Drivers.Beta references Workflow, a Workflow or DTFx project",
			],
			lines);
	}

	/// <summary>
	/// Verifies that the umbrella is accepted when it references the core alone and when it references the core and vendor projects, whether or not it references every vendor.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnConformingUmbrellas_ReportsNothing()
	{
		// Act
		List<string> forCore = JudgeUmbrella(["NetTiller.Core"]);
		List<string> forVendors = JudgeUmbrella(["NetTiller.Core", "NetTiller.Drivers.Acme", "NetTiller.Drivers.Beta"]);

		// Assert
		Assert.Empty(forCore);
		Assert.Empty(forVendors);
	}

	/// <summary>
	/// Negative control: a graph without the umbrella is a finding, so the rule cannot pass on a missing project.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnAGraphWithoutTheUmbrella_ReportsIt()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"), Node("NetTiller.Drivers.Acme", "NetTiller.Core"));

		// Act
		List<string> lines = VendorDriverRules.FindUmbrellaViolations(graph, new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal(["NetTiller.Drivers is not a project of the graph, so its shape cannot be checked"], lines);
	}

	/// <summary>
	/// Negative control: a synthetic graph where the umbrella references any other project fails the rule, whichever project it is: a sibling package, the workflow engine, a vendor test project.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnAnyOtherProject_ReportsIt()
	{
		// Act
		List<string> forHealth = JudgeUmbrella(["NetTiller.Core", "NetTiller.Health"]);
		List<string> forResilience = JudgeUmbrella(["NetTiller.Core", "NetTiller.Resilience"]);
		List<string> forFoundation = JudgeUmbrella(["NetTiller.Core", "Http"]);
		List<string> forHelper = JudgeUmbrella(["NetTiller.Core", "NetTiller.Drivers.Acme.Helper"]);
		List<string> forTests = JudgeUmbrella(["NetTiller.Core", "NetTiller.Drivers.Acme.Tests"]);

		// Assert
		Assert.Equal(["NetTiller.Drivers references NetTiller.Health"], forHealth);
		Assert.Equal(["NetTiller.Drivers references NetTiller.Resilience"], forResilience);
		Assert.Equal(["NetTiller.Drivers references Http"], forFoundation);
		Assert.Equal(["NetTiller.Drivers references NetTiller.Drivers.Acme.Helper"], forHelper);
		Assert.Equal(["NetTiller.Drivers references NetTiller.Drivers.Acme.Tests"], forTests);
	}

	/// <summary>
	/// Negative control: an umbrella that references the profiles package, a protocol package, a TextExtract project or an engine project is flagged with a line that says what the project is.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnTheProfilesAProtocolPackageTextExtractAndTheEngine_ReportsEach()
	{
		// Act
		List<string> forProfiles = JudgeUmbrella(["NetTiller.Core", "NetTiller.Profiles"]);
		List<string> forProtocol = JudgeUmbrella(["NetTiller.Core", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet"]);
		List<string> forTextExtract = JudgeUmbrella(["NetTiller.Core", "NetTiller.Templates.TextExtract", "TextExtract"]);
		List<string> forEngine = JudgeUmbrella(["NetTiller.Core", "Workflow", "DTFx.Core", "NetTiller.Workflow.Steps"]);

		// Assert
		Assert.Equal(["NetTiller.Drivers references NetTiller.Profiles, the profiles package that only the vendor projects reference"], forProfiles);
		Assert.Equal(
			[
				"NetTiller.Drivers references NetTiller.Protocol.Ssh, a protocol package",
				"NetTiller.Drivers references NetTiller.Protocol.Telnet, a protocol package",
			],
			forProtocol);
		Assert.Equal(
			[
				"NetTiller.Drivers references NetTiller.Templates.TextExtract, a TextExtract project",
				"NetTiller.Drivers references TextExtract, a TextExtract project",
			],
			forTextExtract);
		Assert.Equal(
			[
				"NetTiller.Drivers references DTFx.Core, a Workflow or DTFx project",
				"NetTiller.Drivers references NetTiller.Workflow.Steps, a Workflow or DTFx project",
				"NetTiller.Drivers references Workflow, a Workflow or DTFx project",
			],
			forEngine);
	}

	/// <summary>
	/// Negative control: an umbrella that does not reference the core is flagged, and so is one that declares a package.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnAMissingCoreAndOnDeclaredPackages_ReportsEach()
	{
		// Act
		List<string> forMissing = JudgeUmbrella([]);
		List<string> forVendorsOnly = JudgeUmbrella(["NetTiller.Drivers.Acme"]);
		List<string> forPackages = JudgeUmbrella(["NetTiller.Core"], packages: ["Microsoft.Extensions.DependencyInjection.Abstractions", "Some.Package"]);

		// Assert
		Assert.Equal(["NetTiller.Drivers does not reference NetTiller.Core"], forMissing);
		Assert.Equal(["NetTiller.Drivers does not reference NetTiller.Core"], forVendorsOnly);
		Assert.Equal(
			[
				"NetTiller.Drivers declares package Microsoft.Extensions.DependencyInjection.Abstractions",
				"NetTiller.Drivers declares package Some.Package",
			],
			forPackages);
	}

	/// <summary>
	/// Verifies the order of the findings of the umbrella, with every kind of fault at once: the references in name order, the missing core and the packages.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnEveryFaultAtOnce_ReportsInTheDocumentedOrder()
	{
		// Act
		List<string> lines = JudgeUmbrella(["NetTiller.Profiles", "NetTiller.Drivers.Acme", "NetTiller.Health"], packages: ["Some.Package"]);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers references NetTiller.Health",
				"NetTiller.Drivers references NetTiller.Profiles, the profiles package that only the vendor projects reference",
				"NetTiller.Drivers does not reference NetTiller.Core",
				"NetTiller.Drivers declares package Some.Package",
			],
			lines);
	}

	/// <summary>
	/// Verifies that a vendor that is missing from the grants that the loader reads is not taken for one that grants its own test project: the vendor rule reports the missing grant, whether the map holds another vendor or nothing at all.
	/// </summary>
	[Fact]
	public void VendorRule_OnAVendorMissingFromTheGrants_ReportsThatItGrantsNothing()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Drivers.Acme", "NetTiller.Core"), Node("NetTiller.Drivers.Beta", "NetTiller.Core"));
		Dictionary<string, IReadOnlyList<string>> others = new() { ["NetTiller.Drivers.Beta"] = ["NetTiller.Drivers.Beta.Tests"] };

		// Act
		List<string> forOthers = VendorDriverRules.FindVendorViolations(graph, new Dictionary<string, ProjectManifest>(), others);
		List<string> forNothing = VendorDriverRules.FindVendorViolations(GraphOf(Node("NetTiller.Drivers.Acme", "NetTiller.Core")), new Dictionary<string, ProjectManifest>(), new Dictionary<string, IReadOnlyList<string>>());

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme grants no InternalsVisibleTo, but its test project NetTiller.Drivers.Acme.Tests needs one"], forOthers);
		Assert.Equal(["NetTiller.Drivers.Acme grants no InternalsVisibleTo, but its test project NetTiller.Drivers.Acme.Tests needs one"], forNothing);
	}

	/// <summary>
	/// Negative control: a name that only starts like the core or the profiles package is neither the core nor allowed. <c>NetTiller.CoreLike</c> does not count as the core, so a vendor that references it alone is flagged twice, and
	/// <c>NetTiller.Core.X</c> and <c>NetTiller.ProfilesLike</c> are ordinary extra references.
	/// </summary>
	[Fact]
	public void VendorRule_OnNamesThatOnlyStartLikeTheCoreOrTheProfiles_ReportsThem()
	{
		// Act
		List<string> forCoreLike = JudgeVendor(["NetTiller.CoreLike"]);
		List<string> forCoreChild = JudgeVendor(["NetTiller.Core", "NetTiller.Core.X"]);
		List<string> forProfilesLike = JudgeVendor(["NetTiller.Core", "NetTiller.ProfilesLike"]);
		List<string> forProfilesChild = JudgeVendor(["NetTiller.Core", "NetTiller.Profiles.X"]);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme references NetTiller.CoreLike", "NetTiller.Drivers.Acme does not reference NetTiller.Core"], forCoreLike);
		Assert.Equal(["NetTiller.Drivers.Acme references NetTiller.Core.X"], forCoreChild);
		Assert.Equal(["NetTiller.Drivers.Acme references NetTiller.ProfilesLike"], forProfilesLike);
		Assert.Equal(["NetTiller.Drivers.Acme references NetTiller.Profiles.X"], forProfilesChild);
	}

	/// <summary>
	/// Negative control: the umbrella accepts a vendor reference only as <c>NetTiller.Drivers.</c> and one more segment that is not <c>Tests</c> and not an engine segment, and the core only by its exact name. A test project of the drivers, an
	/// engine-facing project of the drivers and a project of another family with the same shape are flagged, and so is a name that only starts like the core.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnNamesThatOnlyLookLikeVendorsOrTheCore_ReportsThem()
	{
		// Act
		List<string> forShapes = JudgeUmbrella(["NetTiller.Core", "NetTiller.Drivers.Tests", "NetTiller.Drivers.Workflow", "Other.Drivers.Acme", "NetTiller.Drivers.Acme"]);
		List<string> forCoreLike = JudgeUmbrella(["NetTiller.CoreLike"]);
		List<string> forCoreChild = JudgeUmbrella(["NetTiller.Core", "NetTiller.Core.X"]);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Drivers references NetTiller.Drivers.Tests",
				"NetTiller.Drivers references NetTiller.Drivers.Workflow, a Workflow or DTFx project",
				"NetTiller.Drivers references Other.Drivers.Acme",
			],
			forShapes);
		Assert.Equal(["NetTiller.Drivers references NetTiller.CoreLike", "NetTiller.Drivers does not reference NetTiller.Core"], forCoreLike);
		Assert.Equal(["NetTiller.Drivers references NetTiller.Core.X"], forCoreChild);
	}

	/// <summary>
	/// Verifies, with a synthetic vendor, that a vendor project needs the folder of the drivers as a required root: with a vendor present the rule is silent only when the folder is among the required roots and not among
	/// the optional ones; a folder that is only optional, in both lists, in neither, in another case or only a look-alike is a finding that names the scan and the vendors; without a vendor nothing is required.
	/// </summary>
	[Fact]
	public void FindDriversFolderNotRequired_OnTheStatesOfTheFolder_ReportsAVendorOnlyWhenTheFolderIsNotRequired()
	{
		// Arrange
		string[] vendor = ["NetTiller.Drivers.Acme"];

		// Act
		List<string> forRequired = VendorDriverRules.FindDriversFolderNotRequired(vendor, ["src/nettiller/Core", "src/nettiller/Drivers"], ["src/foundation/TextExtract"], "the reflection scan");
		List<string> forOptional = VendorDriverRules.FindDriversFolderNotRequired(vendor, ["src/nettiller/Core"], ["src/foundation/TextExtract", "src/nettiller/Drivers"], "the reflection scan");
		List<string> forBoth = VendorDriverRules.FindDriversFolderNotRequired(vendor, ["src/nettiller/Core", "src/nettiller/Drivers"], ["src/nettiller/Drivers"], "the banned-API scan");
		List<string> forNeither = VendorDriverRules.FindDriversFolderNotRequired(vendor, ["src/nettiller/Core"], ["src/foundation/TextExtract"], "the reflection scan");
		List<string> forLookAlike = VendorDriverRules.FindDriversFolderNotRequired(vendor, ["src/nettiller/Core", "src/nettiller/DriversLike"], [], "the reflection scan");
		List<string> forOtherCase = VendorDriverRules.FindDriversFolderNotRequired(vendor, ["src/nettiller/drivers"], [], "the reflection scan");
		List<string> forTwoVendors = VendorDriverRules.FindDriversFolderNotRequired(["NetTiller.Drivers.Acme", "NetTiller.Drivers.Beta"], ["src/nettiller/Core"], ["src/nettiller/Drivers"], "the banned-API scan");
		List<string> forNoVendorOptional = VendorDriverRules.FindDriversFolderNotRequired([], ["src/nettiller/Core"], ["src/nettiller/Drivers"], "the reflection scan");
		List<string> forNoVendorAbsent = VendorDriverRules.FindDriversFolderNotRequired([], [], [], "the reflection scan");

		// Assert
		Assert.Empty(forRequired);
		Assert.Equal(["the reflection scan does not require src/nettiller/Drivers while vendor projects exist (NetTiller.Drivers.Acme); make it a required root and not an optional one"], forOptional);
		Assert.Equal(["the banned-API scan does not require src/nettiller/Drivers while vendor projects exist (NetTiller.Drivers.Acme); make it a required root and not an optional one"], forBoth);
		Assert.Equal(["the reflection scan does not require src/nettiller/Drivers while vendor projects exist (NetTiller.Drivers.Acme); make it a required root and not an optional one"], forNeither);
		Assert.Equal(["the reflection scan does not require src/nettiller/Drivers while vendor projects exist (NetTiller.Drivers.Acme); make it a required root and not an optional one"], forLookAlike);
		Assert.Equal(["the reflection scan does not require src/nettiller/Drivers while vendor projects exist (NetTiller.Drivers.Acme); make it a required root and not an optional one"], forOtherCase);
		Assert.Equal(["the banned-API scan does not require src/nettiller/Drivers while vendor projects exist (NetTiller.Drivers.Acme, NetTiller.Drivers.Beta); make it a required root and not an optional one"], forTwoVendors);
		Assert.Empty(forNoVendorOptional);
		Assert.Empty(forNoVendorAbsent);
	}

	/// <summary>
	/// Verifies that the conforming layout is accepted: the umbrella in the folder of the drivers and each vendor in a folder named like its vendor segment, and that files that are not project files, project files outside the folder and
	/// project files of a folder that only starts like it are not judged.
	/// </summary>
	[Fact]
	public void FindMisplacedProjects_OnTheConformingLayout_ReportsNothing()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Drivers/NetTiller.Drivers.csproj",
			"src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj",
			"src/nettiller/Drivers/MikroTik/NetTiller.Drivers.MikroTik.csproj",
			"src/nettiller/Drivers/UmbrellaDriverExtensions.cs",
			"src/nettiller/Drivers/Acme/build/Project.props",
			"src/nettiller/Drivers/Acme/Readme.md",
			"src/nettiller/Core/NetTiller.Core.csproj",
			"src/nettiller/DriversLike/NetTiller.DriversLike.X.csproj",
			"test/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.Tests.csproj",
		];

		// Act
		List<string> lines = VendorDriverRules.FindMisplacedProjects(paths);
		List<string> none = VendorDriverRules.FindMisplacedProjects([]);

		// Assert
		Assert.Empty(lines);
		Assert.Empty(none);
	}

	/// <summary>
	/// Negative control: a project file below the folder of the drivers that is not the umbrella and not a vendor in the folder of its vendor is flagged, by its path and whatever its name. A vendor-owned helper, a prefix in another case, a project
	/// whose name differs from its folder, a folder in another case, a vendor in the folder of the umbrella, a vendor nested deeper (also below another folder whose last folder is its own vendor name: a vendor lives directly below the folder of the drivers, never deeper), a second umbrella, a test project, an engine-facing layer, an engine name, a test project in its own folder, a helper in a folder named like its dotted suffix, a name without the dot and a file
	/// without a name each fail with their own row, next to a conforming layout that is accepted.
	/// </summary>
	/// <param name="path">The repository-relative path of the one misplaced project file.</param>
	[Theory]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.Helper.csproj")]
	[InlineData("src/nettiller/Drivers/Acme/Nettiller.Drivers.Acme.csproj")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Beta.csproj")]
	[InlineData("src/nettiller/Drivers/acme/NetTiller.Drivers.Acme.csproj")]
	[InlineData("src/nettiller/Drivers/NetTiller.Drivers.Acme.csproj")]
	[InlineData("src/nettiller/Drivers/Acme/Sub/NetTiller.Drivers.Acme.csproj")]
	[InlineData("src/nettiller/Drivers/Sub/Acme/NetTiller.Drivers.Acme.csproj")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.csproj")]
	[InlineData("src/nettiller/Drivers/nettiller.Drivers.csproj")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.Tests.csproj")]
	[InlineData("src/nettiller/Drivers/Acme/Workflow/NetTiller.Drivers.Acme.Workflow.csproj")]
	[InlineData("src/nettiller/Drivers/Workflow/NetTiller.Drivers.Workflow.csproj")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.DriversAcme.csproj")]
	[InlineData("src/nettiller/Drivers/Tests/NetTiller.Drivers.Tests.csproj")]
	[InlineData("src/nettiller/Drivers/Acme.Helper/NetTiller.Drivers.Acme.Helper.csproj")]
	[InlineData("src/nettiller/Drivers/.csproj")]
	public void FindMisplacedProjects_OnAMisnamedOrMisplacedProject_ReportsIt(string path)
	{
		// Act
		List<string> lines = VendorDriverRules.FindMisplacedProjects(["src/nettiller/Drivers/NetTiller.Drivers.csproj", "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", path]);

		// Assert
		Assert.Equal([$"{path} is below src/nettiller/Drivers but is neither NetTiller.Drivers nor a vendor project NetTiller.Drivers.<Vendor> in the folder <Vendor>"], lines);
	}

	/// <summary>
	/// Verifies that several misplaced project files are each reported once and in ordinal order of their paths, whatever the order they come in, and that the files that are not misplaced are left out.
	/// </summary>
	[Fact]
	public void FindMisplacedProjects_OnSeveralProjects_ReportsEachOnceInPathOrder()
	{
		// Arrange
		string[] paths =
		[
			"src/nettiller/Drivers/Zed/NetTiller.Drivers.Zed.Helper.csproj",
			"src/nettiller/Drivers/NetTiller.Drivers.csproj",
			"src/nettiller/Drivers/Acme/Sub/NetTiller.Drivers.Acme.csproj",
			"src/nettiller/Drivers/Zed/NetTiller.Drivers.Zed.Helper.csproj",
			"src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj",
			"src/nettiller/Drivers/Acme/build/Project.props",
		];

		// Act
		List<string> lines = VendorDriverRules.FindMisplacedProjects(paths);

		// Assert
		Assert.Equal(
			[
				"src/nettiller/Drivers/Acme/Sub/NetTiller.Drivers.Acme.csproj is below src/nettiller/Drivers but is neither NetTiller.Drivers nor a vendor project NetTiller.Drivers.<Vendor> in the folder <Vendor>",
				"src/nettiller/Drivers/Zed/NetTiller.Drivers.Zed.Helper.csproj is below src/nettiller/Drivers but is neither NetTiller.Drivers nor a vendor project NetTiller.Drivers.<Vendor> in the folder <Vendor>",
			],
			lines);
	}

	/// <summary>
	/// Verifies that the vendor rule accepts the conforming layout (the umbrella and a vendor in the folder of its vendor, with the core and the profiles package) and that the umbrella rule accepts it as well.
	/// </summary>
	[Fact]
	public void VendorRule_OnTheConformingLayout_ReportsNothing()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			NodeAt("src/nettiller/Drivers/NetTiller.Drivers.csproj", "NetTiller.Core", "NetTiller.Drivers.Acme"),
			NodeAt("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "NetTiller.Core", "NetTiller.Profiles"),
			NodeAt("src/nettiller/Core/NetTiller.Core.csproj"),
			NodeAt("src/nettiller/Profiles/NetTiller.Profiles.csproj", "NetTiller.Core"));
		Dictionary<string, IReadOnlyList<string>> grants = new() { ["NetTiller.Drivers.Acme"] = ["NetTiller.Drivers.Acme.Tests"] };

		// Act
		List<string> forVendor = VendorDriverRules.FindVendorViolations(graph, new Dictionary<string, ProjectManifest>(), grants);
		List<string> forUmbrella = VendorDriverRules.FindUmbrellaViolations(graph, new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Empty(forVendor);
		Assert.Empty(forUmbrella);
	}

	/// <summary>
	/// Negative control: a misplaced project file in the graph is a finding of the vendor rule, and it comes before the findings of the vendors; the misplaced helper is not judged as a vendor, because its name is not a vendor name.
	/// </summary>
	[Fact]
	public void VendorRule_OnAMisplacedProject_ReportsItBeforeTheVendorFindings()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			NodeAt("src/nettiller/Drivers/NetTiller.Drivers.csproj", "NetTiller.Core"),
			NodeAt("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "NetTiller.Core", "NetTiller.Health"),
			NodeAt("src/nettiller/Drivers/Acme/Helper/NetTiller.Drivers.Acme.Helper.csproj", "Workflow"),
			NodeAt("src/nettiller/Core/NetTiller.Core.csproj"));
		Dictionary<string, IReadOnlyList<string>> grants = new() { ["NetTiller.Drivers.Acme"] = ["NetTiller.Drivers.Acme.Tests"] };

		// Act
		List<string> lines = VendorDriverRules.FindVendorViolations(graph, new Dictionary<string, ProjectManifest>(), grants);

		// Assert
		Assert.Equal(
			[
				"src/nettiller/Drivers/Acme/Helper/NetTiller.Drivers.Acme.Helper.csproj is below src/nettiller/Drivers but is neither NetTiller.Drivers nor a vendor project NetTiller.Drivers.<Vendor> in the folder <Vendor>",
				"NetTiller.Drivers.Acme references NetTiller.Health",
			],
			lines);
	}

	/// <summary>
	/// Verifies which names the build files reference: the file name of each <c>Include</c>, whichever separator the path uses and whatever property reference leads it, each entry of a semicolon-separated list, in file and document order; an item
	/// that updates or removes, an item with an empty <c>Include</c> and an <c>Include</c> that ends at a folder reference nothing.
	/// </summary>
	[Fact]
	public void ReadBuildReferences_OnBuildFiles_ReadsTheNamesOfTheReferencedProjects()
	{
		// Arrange
		XDocument props = XDocument.Parse(
			"""
			<Project>
				<ItemGroup>
					<ProjectReference Include="..\Beta\NetTiller.Drivers.Beta.csproj" />
					<ProjectReference Include="A.csproj; B.csproj" />
					<ProjectReference Update="NetTiller.Health.csproj" PrivateAssets="all" />
					<ProjectReference Remove="..\X\Removed.csproj" />
					<ProjectReference Include="$(MSBuildThisFileDirectory)../../Core/NetTiller.Core.csproj" />
					<ProjectReference Include="" />
					<ProjectReference Include="..\Folder\" />
				</ItemGroup>
			</Project>
			""");
		XDocument targets = XDocument.Parse("<Project><ItemGroup><ProjectReference Include=\"Workflow/Workflow.csproj\" /></ItemGroup></Project>");

		// Act
		IReadOnlyList<string> names = VendorDriverRules.ReadBuildReferences([props, targets]);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Beta", "A", "B", "NetTiller.Core", "Workflow"], names);
	}

	/// <summary>
	/// Verifies that a build file that only adds a using, a package or a property references no project.
	/// </summary>
	[Fact]
	public void ReadBuildReferences_OnAPropsFileWithOnlyAUsing_ReadsNothing()
	{
		// Arrange
		XDocument props = XDocument.Parse("<Project><ItemGroup Label=\"Project Usings\"><Using Include=\"GoldBull.NetTiller.Drivers.Acme\" /></ItemGroup><ItemGroup><PackageReference Include=\"Some.Package\" /></ItemGroup></Project>");

		// Act
		IReadOnlyList<string> names = VendorDriverRules.ReadBuildReferences([props]);
		IReadOnlyList<string> none = VendorDriverRules.ReadBuildReferences([]);

		// Assert
		Assert.Empty(names);
		Assert.Empty(none);
	}

	/// <summary>
	/// Verifies the merge of the references that build files add: each project keeps the edges of its project file, gains the names of its build files, has each name once and in name order, and a name that both declare keeps the edge of the
	/// project file; a project without an entry and an entry for an unknown project change nothing, and the given graph is left as it was.
	/// </summary>
	[Fact]
	public void WithBuildReferences_OnAGraph_MergesTheBuildReferencesOnceInNameOrder()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("A", "X"), Node("B"), Node("C", "Y", "Z"));
		Dictionary<string, IReadOnlyList<string>> buildReferences = new()
		{
			["A"] = ["Z", "X", "W", "W"],
			["C"] = ["Y"],
			["Unknown"] = ["Q"],
		};

		// Act
		ProjectReferenceGraph merged = VendorDriverRules.WithBuildReferences(graph, buildReferences);

		// Assert
		Assert.Equal(["A", "B", "C"], merged.Projects.Select(static project => project.Name));
		Assert.Equal(["W", "X", "Z"], merged.Find("A")!.References.Select(static edge => edge.Name));
		Assert.Equal(string.Empty, merged.Find("A")!.References.Single(static edge => edge.Name == "W").FullPath);
		Assert.Equal("/synthetic/X/X.csproj", merged.Find("A")!.References.Single(static edge => edge.Name == "X").FullPath);
		Assert.Empty(merged.Find("B")!.References);
		Assert.Equal(["Y", "Z"], merged.Find("C")!.References.Select(static edge => edge.Name));
		Assert.Equal(["X"], graph.Find("A")!.References.Select(static edge => edge.Name));
		Assert.Equal("/synthetic", merged.RepositoryRoot);
	}

	/// <summary>
	/// Negative control: a vendor whose build files add a reference to another vendor, to a protocol package or to Workflow is flagged as if the project file declared it, with the line that names what the project is; names that the vendor may
	/// reference, from the build files, are accepted, and a reference to the core from a build file counts as the vendor's reference to the core.
	/// </summary>
	[Fact]
	public void VendorRule_OnReferencesFromBuildFiles_ReportsEachOfThem()
	{
		// Act
		List<string> forVendor = JudgeVendor(["NetTiller.Core"], buildReferences: ["NetTiller.Drivers.Beta"]);
		List<string> forProtocol = JudgeVendor(["NetTiller.Core"], buildReferences: ["NetTiller.Protocol.Ssh"]);
		List<string> forWorkflow = JudgeVendor(["NetTiller.Core"], buildReferences: ["Workflow"]);
		List<string> forAllowed = JudgeVendor(["NetTiller.Core"], buildReferences: ["NetTiller.Profiles", "NetTiller.Core"]);
		List<string> forCoreFromBuild = JudgeVendor([], buildReferences: ["NetTiller.Core"]);
		List<string> forNothing = JudgeVendor(["NetTiller.Core"], buildReferences: []);

		// Assert
		Assert.Equal(["NetTiller.Drivers.Acme references NetTiller.Drivers.Beta, another vendor project"], forVendor);
		Assert.Equal(["NetTiller.Drivers.Acme references NetTiller.Protocol.Ssh, a protocol package"], forProtocol);
		Assert.Equal(["NetTiller.Drivers.Acme references Workflow, a Workflow or DTFx project"], forWorkflow);
		Assert.Empty(forAllowed);
		Assert.Empty(forCoreFromBuild);
		Assert.Empty(forNothing);
	}

	/// <summary>
	/// Negative control: an umbrella whose build files reference the profiles package is flagged as if the project file declared it, and one whose build files reference a vendor are not.
	/// </summary>
	[Fact]
	public void UmbrellaRule_OnAReferenceFromBuildFiles_ReportsIt()
	{
		// Act
		List<string> forProfiles = JudgeUmbrella(["NetTiller.Core"], buildReferences: ["NetTiller.Profiles"]);
		List<string> forVendor = JudgeUmbrella(["NetTiller.Core"], buildReferences: ["NetTiller.Drivers.Acme"]);

		// Assert
		Assert.Equal(["NetTiller.Drivers references NetTiller.Profiles, the profiles package that only the vendor projects reference"], forProfiles);
		Assert.Empty(forVendor);
	}

	/// <summary>
	/// Verifies, on a temporary tree, which build files the references of a project come from: the props and targets files in its <c>build</c> folder and, for a project at or below the folder of the drivers, the <c>Directory.Build.props</c> and
	/// <c>Directory.Build.targets</c> files of its own folder and of each folder above it up to and including the folder of the drivers. The build files of a sibling project, the other files of the <c>build</c> folder, the build files of a folder below
	/// the project, the build files above the folder of the drivers and the <c>Directory.Build</c> files of a project outside the folder of the drivers are not read.
	/// </summary>
	/// <param name="project">The repository-relative path of the project file whose references are read.</param>
	/// <param name="holder">The repository-relative path of the one file that holds a project reference.</param>
	/// <param name="expected">The name that the loader must find, or an empty string when it must find none.</param>
	[Theory]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Acme/build/Project.props", "Seen")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Acme/build/Project.targets", "Seen")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Acme/Directory.Build.props", "Seen")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Acme/Directory.Build.targets", "Seen")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Directory.Build.props", "Seen")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Directory.Build.targets", "Seen")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Beta/Directory.Build.props", "")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Beta/build/Project.props", "")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Directory.Build.props", "")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "Directory.Build.props", "")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Acme/build/Project.xml", "")]
	[InlineData("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "src/nettiller/Drivers/Acme/Sub/Directory.Build.props", "")]
	[InlineData("src/nettiller/Drivers/NetTiller.Drivers.csproj", "src/nettiller/Drivers/build/Project.props", "Seen")]
	[InlineData("src/nettiller/Drivers/NetTiller.Drivers.csproj", "src/nettiller/Drivers/Directory.Build.props", "Seen")]
	[InlineData("src/nettiller/Drivers/NetTiller.Drivers.csproj", "src/nettiller/Drivers/Acme/Directory.Build.props", "")]
	[InlineData("src/nettiller/Drivers/NetTiller.Drivers.csproj", "src/nettiller/Drivers/Acme/build/Project.props", "")]
	[InlineData("src/nettiller/Core/NetTiller.Core.csproj", "src/nettiller/Core/build/Project.props", "Seen")]
	[InlineData("src/nettiller/Core/NetTiller.Core.csproj", "src/nettiller/Core/Directory.Build.props", "")]
	[InlineData("src/nettiller/Core/NetTiller.Core.csproj", "src/nettiller/Drivers/Directory.Build.props", "")]
	[InlineData("src/nettiller/Core/NetTiller.Core.csproj", "src/nettiller/Directory.Build.props", "")]
	[InlineData("src/nettiller/DriversLike/NetTiller.DriversLike.csproj", "src/nettiller/DriversLike/Directory.Build.props", "")]
	[InlineData("src/nettiller/DriversLike/NetTiller.DriversLike.csproj", "src/nettiller/Drivers/Directory.Build.props", "")]
	public void LoadBuildReferences_OnATemporaryTree_ReadsTheBuildFilesThatApplyToTheProject(string project, string holder, string expected)
	{
		// Arrange
		ArgumentException.ThrowIfNullOrWhiteSpace(project);
		ArgumentException.ThrowIfNullOrWhiteSpace(holder);
		ArgumentNullException.ThrowIfNull(expected);
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-build-references-");

		try
		{
			WriteFile(root, project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, holder, SeenReferenceDocument());

			// Act
			IReadOnlyList<string> names = VendorDriverRules.LoadBuildReferences(root.FullName, NodeAt(project));

			// Assert
			string[] expectedNames = expected.Length == 0 ? [] : [expected];
			Assert.Equal(expectedNames, names);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that a vendor with the real kind of build file, which adds only a using, passes end to end: the references are read from disk, merged into the graph and judged, and nothing is added.
	/// </summary>
	[Fact]
	public void LoadBuildReferences_OnAVendorWhoseBuildFileHoldsOnlyAUsing_ReportsNothingThroughTheRule()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-build-references-");

		try
		{
			const string PROJECT = "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj";
			WriteFile(root, PROJECT, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, "src/nettiller/Drivers/Acme/build/Project.props", "<Project><ItemGroup Label=\"Project Usings\" Condition=\" '$(DisableAutoUsings)' != 'true' \"><Using Include=\"GoldBull.NetTiller.Drivers.Acme\" /></ItemGroup></Project>");
			ProjectReferenceGraph graph = ProjectReferenceGraph.Create(root.FullName, [NodeAt(PROJECT, "NetTiller.Core")]);
			Dictionary<string, IReadOnlyList<string>> grants = new() { ["NetTiller.Drivers.Acme"] = ["NetTiller.Drivers.Acme.Tests"] };

			// Act
			ProjectReferenceGraph merged = VendorDriverRules.WithBuildReferences(graph, VendorDriverRules.LoadAllBuildReferences(graph));
			List<string> lines = VendorDriverRules.FindVendorViolations(merged, new Dictionary<string, ProjectManifest>(), grants);

			// Assert
			Assert.Empty(lines);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that every project of a graph gets an entry with the names its build files reference, and that a project without such a file gets an empty one.
	/// </summary>
	[Fact]
	public void LoadAllBuildReferences_OnAGraph_ReadsTheBuildFilesOfEachProject()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-build-references-");

		try
		{
			const string ACME_PROJECT = "src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj";
			const string CORE_PROJECT = "src/nettiller/Core/NetTiller.Core.csproj";
			WriteFile(root, ACME_PROJECT, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, CORE_PROJECT, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, "src/nettiller/Drivers/Acme/build/Project.props", SeenReferenceDocument());
			ProjectReferenceGraph graph = ProjectReferenceGraph.Create(root.FullName, [NodeAt(ACME_PROJECT), NodeAt(CORE_PROJECT)]);

			// Act
			IReadOnlyDictionary<string, IReadOnlyList<string>> all = VendorDriverRules.LoadAllBuildReferences(graph);

			// Assert
			Assert.Equal(["NetTiller.Core", "NetTiller.Drivers.Acme"], all.Keys.Order(StringComparer.Ordinal));
			Assert.Equal(["Seen"], all["NetTiller.Drivers.Acme"]);
			Assert.Empty(all["NetTiller.Core"]);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Negative control: a synthetic graph where a library below <c>src</c> references the umbrella fails the rule, whichever product the library belongs to, and each such project is reported once, in name order.
	/// </summary>
	[Fact]
	public void UmbrellaReferrers_OnLibrariesBelowSrc_ReportsEachOne()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			NodeAt("src/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.csproj", "NetTiller.Core", "NetTiller.Drivers"),
			NodeAt("src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj", "NetTiller.Drivers"),
			NodeAt("src/servicenow/Api/Client/ServiceNow.Api.Client.csproj", "NetTiller.Drivers"),
			NodeAt("src/nettiller/Drivers/NetTiller.Drivers.csproj", "NetTiller.Core"),
			NodeAt("src/nettiller/Core/NetTiller.Core.csproj"));

		// Act
		List<string> lines = VendorDriverRules.FindUmbrellaReferrers(graph);

		// Assert
		Assert.Equal(
			[
				"NetTiller.DTFx.Activities references NetTiller.Drivers, which only the composition roots under src/apps may reference",
				"NetTiller.Workflow.Steps references NetTiller.Drivers, which only the composition roots under src/apps may reference",
				"ServiceNow.Api.Client references NetTiller.Drivers, which only the composition roots under src/apps may reference",
			],
			lines);
	}

	/// <summary>
	/// Verifies that the composition roots below <c>src/apps</c> may reference the umbrella, that the projects outside <c>src</c> (a sample, a test project, the test kit) are not judged by this rule, and that a project that references only a
	/// look-alike name or no umbrella is not a referrer.
	/// </summary>
	[Fact]
	public void UmbrellaReferrers_OnCompositionRootsAndProjectsOutsideSrc_ReportsNothing()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			NodeAt("src/apps/Apps.Cli/Apps.Cli.csproj", "NetTiller.Drivers"),
			NodeAt("src/apps/Apps.Workflow.Server/Apps.Workflow.Server.csproj", "NetTiller.Drivers", "NetTiller.Core"),
			NodeAt("samples/Web/Web.Sample.csproj", "NetTiller.Drivers"),
			NodeAt("test/nettiller/Testing/NetTiller.TestKit.csproj", "NetTiller.Drivers"),
			NodeAt("test/nettiller/Drivers/NetTiller.Drivers.Tests.csproj", "NetTiller.Drivers"),
			NodeAt("src/nettiller/Health/NetTiller.Health.csproj", "NetTiller.DriversLike", "NetTiller.Core"),
			NodeAt("src/nettiller/Drivers/NetTiller.Drivers.csproj", "NetTiller.Core"));

		// Act
		List<string> lines = VendorDriverRules.FindUmbrellaReferrers(graph);
		List<string> none = VendorDriverRules.FindUmbrellaReferrers(GraphOf());

		// Assert
		Assert.Empty(lines);
		Assert.Empty(none);
	}

	/// <summary>
	/// Negative control: a folder that only starts like the composition-root folder is not one, so a project there that references the umbrella is reported, and so is a vendor project that references the umbrella.
	/// </summary>
	[Fact]
	public void UmbrellaReferrers_OnALookAlikeAppsFolderAndOnAVendor_ReportsThem()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			NodeAt("src/appsLike/Apps.Like/Apps.Like.csproj", "NetTiller.Drivers"),
			NodeAt("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "NetTiller.Core", "NetTiller.Drivers"),
			NodeAt("src/apps/Apps.Cli/Apps.Cli.csproj", "NetTiller.Drivers"));

		// Act
		List<string> lines = VendorDriverRules.FindUmbrellaReferrers(graph);

		// Assert
		Assert.Equal(
			[
				"Apps.Like references NetTiller.Drivers, which only the composition roots under src/apps may reference",
				"NetTiller.Drivers.Acme references NetTiller.Drivers, which only the composition roots under src/apps may reference",
			],
			lines);
	}

	/// <summary>
	/// Negative control: a project of the foundation that references the umbrella is a referrer, because only the umbrella itself and the composition roots below <c>src/apps</c> may reference it; a foundation project that does not is not.
	/// </summary>
	[Fact]
	public void UmbrellaReferrers_OnAFoundationProject_ReportsIt()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			NodeAt("src/foundation/Http/Http.csproj", "NetTiller.Drivers"),
			NodeAt("src/foundation/Json/Json.csproj"),
			NodeAt("src/nettiller/Drivers/NetTiller.Drivers.csproj", "NetTiller.Core"));

		// Act
		List<string> lines = VendorDriverRules.FindUmbrellaReferrers(graph);

		// Assert
		Assert.Equal(["Http references NetTiller.Drivers, which only the composition roots under src/apps may reference"], lines);
	}

	/// <summary>
	/// Negative control, from disk: a library outside the folder of the drivers whose own <c>build/Project.props</c> references the umbrella is a referrer once the build files of every project of the graph are read and merged, while a composition
	/// root below <c>src/apps</c> with the same build file is not; without the build files neither is reported.
	/// </summary>
	[Fact]
	public void UmbrellaReferrers_OnALibraryOutsideTheDriversFolderWithABuildFileReference_ReportsItFromDisk()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("vendor-build-references-");

		try
		{
			const string LIBRARY = "src/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.csproj";
			const string COMPOSITION_ROOT = "src/apps/Apps.Cli/Apps.Cli.csproj";
			const string PROPS = "<Project><ItemGroup><ProjectReference Include=\"..\\..\\Drivers\\NetTiller.Drivers.csproj\" /></ItemGroup></Project>";
			WriteFile(root, LIBRARY, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, COMPOSITION_ROOT, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
			WriteFile(root, "src/nettiller/Workflow/Steps/build/Project.props", PROPS);
			WriteFile(root, "src/apps/Apps.Cli/build/Project.props", PROPS);
			ProjectReferenceGraph graph = ProjectReferenceGraph.Create(root.FullName, [NodeAt(LIBRARY, "NetTiller.Core"), NodeAt(COMPOSITION_ROOT, "NetTiller.Core")]);

			// Act
			List<string> merged = VendorDriverRules.FindUmbrellaReferrers(VendorDriverRules.WithBuildReferences(graph, VendorDriverRules.LoadAllBuildReferences(graph)));
			List<string> withoutBuildFiles = VendorDriverRules.FindUmbrellaReferrers(graph);

			// Assert
			Assert.Equal(["NetTiller.Workflow.Steps references NetTiller.Drivers, which only the composition roots under src/apps may reference"], merged);
			Assert.Empty(withoutBuildFiles);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Negative control: a library that references the umbrella only from a build file is a referrer, once the references of the build files are merged into the graph.
	/// </summary>
	[Fact]
	public void UmbrellaReferrers_OnAReferenceFromBuildFiles_ReportsIt()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(
			NodeAt("src/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.csproj", "NetTiller.Core"),
			NodeAt("src/apps/Apps.Cli/Apps.Cli.csproj", "NetTiller.Core"));
		Dictionary<string, IReadOnlyList<string>> buildReferences = new()
		{
			["NetTiller.Workflow.Steps"] = ["NetTiller.Drivers"],
			["Apps.Cli"] = ["NetTiller.Drivers"],
		};

		// Act
		List<string> lines = VendorDriverRules.FindUmbrellaReferrers(VendorDriverRules.WithBuildReferences(graph, buildReferences));
		List<string> withoutBuild = VendorDriverRules.FindUmbrellaReferrers(graph);

		// Assert
		Assert.Equal(["NetTiller.Workflow.Steps references NetTiller.Drivers, which only the composition roots under src/apps may reference"], lines);
		Assert.Empty(withoutBuild);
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
