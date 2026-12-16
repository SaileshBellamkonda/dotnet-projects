// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class VendorDriverRuleTests
{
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
}
