// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class VendorDriverRuleTests
{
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
}
