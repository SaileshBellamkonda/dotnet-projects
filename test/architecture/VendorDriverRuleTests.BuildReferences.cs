// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class VendorDriverRuleTests
{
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
}
