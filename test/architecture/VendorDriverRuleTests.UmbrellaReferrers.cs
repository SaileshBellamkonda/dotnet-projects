// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class VendorDriverRuleTests
{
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
}
