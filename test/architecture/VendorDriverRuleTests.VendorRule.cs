// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class VendorDriverRuleTests
{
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
}
