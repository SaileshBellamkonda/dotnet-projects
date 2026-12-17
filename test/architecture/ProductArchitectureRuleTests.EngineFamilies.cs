// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ProductArchitectureRuleTests
{
	/// <summary>
	/// Verifies that the Durable Task family and the workflow family never reach each other: no project whose name has a <c>DTFx</c> segment reaches a project whose name has a
	/// <c>Workflow</c> segment, and no project of the workflow family reaches one of the Durable Task family, directly or through any chain of projects. The two engines are
	/// alternatives, so a product that offers both (<c>NetTiller.DTFx</c> next to <c>NetTiller.Workflow</c>, <c>ServiceNow.DTFx</c> next to <c>ServiceNow.Workflow</c>) keeps each layer on its own engine.
	/// Composition roots are exempt, like in the cross-product rules.
	/// </summary>
	/// <remarks>
	/// The references the shared build files inject centrally can only point into <c>foundation/</c>, which <see cref="BuildSystemInvariantTests"/> proves, so they cannot join the two families.
	/// Both families must exist, or the rule would pass on an empty set.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DTFxAndWorkflow_ShouldNeverReferenceEachOther()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = FindEngineFamilyCrossings(graph);

		// Assert
		Assert.True(graph.Projects.Any(static project => IsDTFxFamily(project.Name)), "No Durable Task project was found in the graph.");
		Assert.True(graph.Projects.Any(static project => IsWorkflowFamily(project.Name)), "No workflow project was found in the graph.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Durable Task and workflow projects reaching each other", violations));
	}

	/// <summary>
	/// Negative control for <see cref="DTFxAndWorkflow_ShouldNeverReferenceEachOther"/>: a direct and a transitive edge in each direction are flagged, while a layer on its own engine, a
	/// composition root that wires both and a name that only looks like a family member are not.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EngineFamilyRule_ShouldFlagADirectAndATransitiveEdgeInEachDirection()
	{
		// Arrange
		ProjectReferenceGraph dirty = SyntheticGraph(
			Synthetic("NetTiller.DTFx", "NetTiller.Workflow.Abstractions"),
			Synthetic("NetTiller.Workflow.Abstractions"),
			Synthetic("ServiceNow.DTFx", "ServiceNow.Api.Client"),
			Synthetic("ServiceNow.Api.Client", "Workflow"),
			Synthetic("Workflow"),
			Synthetic("NetTiller.Workflow", "NetTiller.DTFx.Abstractions"),
			Synthetic("NetTiller.DTFx.Abstractions"),
			Synthetic("Workflow.Steps.Ssh", "Shared.Helper"),
			Synthetic("Shared.Helper", "DTFx.Core"),
			Synthetic("DTFx.Core"));
		ProjectReferenceGraph clean = SyntheticGraph(
			Synthetic("NetTiller.DTFx", "DTFx.Core"),
			Synthetic("DTFx.Core"),
			Synthetic("NetTiller.Workflow", "Workflow"),
			Synthetic("Workflow"),
			Synthetic("Apps.Cli", "NetTiller.DTFx", "NetTiller.Workflow") with { Tier = ProjectTier.App },
			Synthetic("Acme.DTFxLike", "Workflow"));

		// Act
		List<string> violations = FindEngineFamilyCrossings(dirty);
		List<string> accepted = FindEngineFamilyCrossings(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.DTFx reaches NetTiller.Workflow.Abstractions",
				"NetTiller.Workflow reaches NetTiller.DTFx.Abstractions",
				"ServiceNow.DTFx reaches Workflow",
				"Workflow.Steps.Ssh reaches DTFx.Core",
			],
			[.. violations.Order(StringComparer.Ordinal)]);
		Assert.Empty(accepted);
		Assert.False(IsDTFxFamily("Acme.DTFxLike"));
		Assert.True(IsDTFxFamily("NetTiller.DTFx.Activities"));
		Assert.True(IsWorkflowFamily("ServiceNow.Workflow.Abstractions"));
	}

	/// <summary>
	/// Verifies that no project of the Durable Task family is AOT-compatible: the root build file forces <c>IsAotCompatible=false</c> for every project whose name has a <c>DTFx</c> segment, wherever the project sits (a pack
	/// folder, a product folder, a future product) and without a per-project or per-folder file, and no such project opts back in. The Durable Task stack proxies its activity interfaces at run time and cannot satisfy the
	/// trim and NativeAOT analyzers.
	/// </summary>
	/// <remarks>
	/// The condition is read from the root build file and evaluated for fixed names on both sides, so a condition that the evaluator cannot read (which it treats as true) fails on the names it must not match.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void DTFxFamilyProjects_ShouldNeverBeAotCompatible()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		XDocument rootProps = XDocument.Load(Path.Combine(graph.RepositoryRoot, "Directory.Build.props"));
		List<ProjectNode> family = [.. graph.Projects.Where(static project => IsDTFxFamily(project.Name))];
		string[] forced = ["DTFx", "DTFx.Core", "NetTiller.DTFx", "NetTiller.DTFx.Activities", "NetTiller.Governance.DTFx.Activities", "NetTiller.Management.State.DTFx", "ServiceNow.DTFx.Abstractions"];
		string[] kept = ["Workflow", "NetTiller.Core", "NetTiller.Workflow.Steps", "NetTiller.Governance.Workflow.Steps", "Acme.DTFxLike", "NetTiller.DTFxLike", "DTFxCore", "Apps.Workflow.Server"];

		// Act
		List<string> violations =
		[
			.. FindAotForcingMismatches(rootProps, [.. forced, .. family.Select(static project => project.Name)], kept),
			.. FindAotOptIns(family.Select(project => (project.Name, XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath))))),
		];

		// Assert
		Assert.NotEmpty(family);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Durable Task projects that are not forced off AOT compatibility by the root build file", violations));
	}

	/// <summary>
	/// Negative and positive control for the AOT rule: a root build file that forces the property off for every name shape of the family is accepted; a file without the group, a group whose assignment is guarded by the
	/// root default (dead, because the default already ran), a condition that misses the <c>.DTFx</c> ending, a condition that is too wide, and a project file that sets the property back to true are flagged.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AotRule_ShouldFlagAMissingGuardedNarrowOrWideForcingAndAnOptIn()
	{
		// Arrange
		const string CONDITION = "$(MSBuildProjectName) == 'DTFx' Or $(MSBuildProjectName.StartsWith('DTFx.')) Or $(MSBuildProjectName.EndsWith('.DTFx')) Or $(MSBuildProjectName.Contains('.DTFx.'))";
		string[] forced = ["DTFx", "DTFx.Core", "NetTiller.DTFx", "NetTiller.Governance.DTFx.Activities", "ServiceNow.DTFx.Abstractions"];
		string[] kept = ["Workflow", "NetTiller.Core", "Acme.DTFxLike", "NetTiller.DTFxLike", "DTFxCore"];
		XDocument good = XDocument.Parse($"<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup><PropertyGroup Condition=\"{CONDITION}\"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument mixedCase = XDocument.Parse($"<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup><PropertyGroup Condition=\"{CONDITION}\"><IsAotCompatible> False </IsAotCompatible></PropertyGroup></Project>");
		XDocument absent = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup></Project>");
		XDocument guarded = XDocument.Parse($"<Project><PropertyGroup Condition=\"{CONDITION}\"><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">false</IsAotCompatible></PropertyGroup></Project>");
		XDocument narrow = XDocument.Parse("<Project><PropertyGroup Condition=\"$(MSBuildProjectName) == 'DTFx' Or $(MSBuildProjectName.StartsWith('DTFx.')) Or $(MSBuildProjectName.Contains('.DTFx.'))\"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument wide = XDocument.Parse("<Project><PropertyGroup Condition=\"$(MSBuildProjectName.Contains('DTFx'))\"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument everything = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument optIn = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>true</IsAotCompatible></PropertyGroup></Project>");
		XDocument optOut = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		XDocument optInMixedCase = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>True</IsAotCompatible></PropertyGroup></Project>");
		XDocument optInPadded = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible> TRUE </IsAotCompatible></PropertyGroup></Project>");

		// Act
		List<string> forGood = FindAotForcingMismatches(good, forced, kept);
		List<string> forMixedCase = FindAotForcingMismatches(mixedCase, forced, kept);
		List<string> forAbsent = FindAotForcingMismatches(absent, forced, kept);
		List<string> forGuarded = FindAotForcingMismatches(guarded, forced, kept);
		List<string> forNarrow = FindAotForcingMismatches(narrow, forced, kept);
		List<string> forWide = FindAotForcingMismatches(wide, forced, kept);
		List<string> forEverything = FindAotForcingMismatches(everything, forced, kept);
		List<string> forOptIn = FindAotOptIns([("NetTiller.DTFx", optIn), ("DTFx.Core", optOut), ("ServiceNow.DTFx", optInMixedCase), ("NetTiller.DTFx.Activities", optInPadded)]);

		// Assert
		Assert.Empty(forGood);
		Assert.Empty(forMixedCase);
		Assert.Equal(forced.Select(static name => $"{name} is not forced to IsAotCompatible=false by the root build file"), forAbsent);
		Assert.Equal(forced.Select(static name => $"{name} is not forced to IsAotCompatible=false by the root build file"), forGuarded);
		Assert.Equal(["NetTiller.DTFx is not forced to IsAotCompatible=false by the root build file"], forNarrow);
		Assert.Equal(["Acme.DTFxLike is forced to IsAotCompatible=false by the root build file", "NetTiller.DTFxLike is forced to IsAotCompatible=false by the root build file", "DTFxCore is forced to IsAotCompatible=false by the root build file"], forWide);
		Assert.Equal(kept.Select(static name => $"{name} is forced to IsAotCompatible=false by the root build file"), forEverything);
		Assert.Equal(["NetTiller.DTFx sets IsAotCompatible=true", "ServiceNow.DTFx sets IsAotCompatible=true", "NetTiller.DTFx.Activities sets IsAotCompatible=true"], forOptIn);
	}

	/// <summary>
	/// Verifies that a library under <c>src/</c> that claims AOT compatibility references only projects that claim it too, so that the claim covers what the package brings along. Apps are exempt, and so is the source
	/// generator, which is referenced as an analyzer only. A reference that must stay is named in the allow list with its reason.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AotCompatibleLibraries_ShouldReferenceOnlyAotCompatibleProjects()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(graph.RepositoryRoot, graph.Projects.Select(project => Path.Combine(graph.RepositoryRoot, project.RelativePath)));
		HashSet<string> claiming = new(
			graph.Projects.Where(project => ClaimsAotCompatibility(LoadBuildDocuments(graph.RepositoryRoot, project.RelativePath), project.Name)).Select(static project => project.Name),
			StringComparer.Ordinal);

		// Act
		List<string> violations = FindAotClaimBreaks(graph, claiming, central, _allowedAotClaimBreaks);

		// Assert
		Assert.Contains("NetTiller.Core", claiming);
		Assert.DoesNotContain("Workflow", claiming);
		Assert.DoesNotContain("DTFx.Core", claiming);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("AOT-compatible libraries that reference a project without the claim", violations));
	}

	/// <summary>
	/// Negative and positive control for the AOT claim rule: a declared and an injected reference of a claiming library are flagged, as are an allow-list entry that matches nothing or has no reason; an app, a library without
	/// the claim, the analyzer reference and an allowed reference are accepted. The claim is read as MSBuild sets it: the last assignment that applies wins, and a default guarded on an unset value is dead behind one.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AotClaimRule_ShouldFlagAClaimingLibraryThatReferencesAProjectWithoutTheClaim()
	{
		// Arrange
		XDocument rootDefault = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">true</IsAotCompatible></PropertyGroup></Project>");
		XDocument off = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible> False </IsAotCompatible></PropertyGroup></Project>");
		XDocument on = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible>true</IsAotCompatible></PropertyGroup></Project>");
		XDocument deadDefault = XDocument.Parse("<Project><PropertyGroup><IsAotCompatible Condition=\"'$(IsAotCompatible)' == ''\">false</IsAotCompatible></PropertyGroup></Project>");
		XDocument byName = XDocument.Parse("<Project><PropertyGroup Condition=\" '$(MSBuildProjectName)' != 'Lib.Steps' \"><IsAotCompatible>false</IsAotCompatible></PropertyGroup></Project>");
		ProjectReferenceGraph graph = SyntheticGraph(
			Synthetic("Lib", "Engine", "Other"),
			Synthetic("Silent", "Engine"),
			Synthetic("Host", "Engine") with { Tier = ProjectTier.App },
			Synthetic("Engine"),
			Synthetic("Other"),
			Synthetic("Injected"),
			Synthetic("CodeTools"));
		HashSet<string> claiming = new(["Lib", "Host", "Other"], StringComparer.Ordinal);
		CentralReferences central = CentralReferences.Unconditional(["Injected", "CodeTools"], []);

		// Act
		bool[] claims =
		[
			ClaimsAotCompatibility([rootDefault], "Lib"),
			ClaimsAotCompatibility([rootDefault, off], "Lib"),
			ClaimsAotCompatibility([rootDefault, off, on], "Lib"),
			ClaimsAotCompatibility([rootDefault, deadDefault], "Lib"),
			ClaimsAotCompatibility([rootDefault, byName], "Lib"),
			ClaimsAotCompatibility([rootDefault, byName], "Lib.Steps"),
		];
		List<string> violations = FindAotClaimBreaks(graph, claiming, central, []);
		List<string> withAllowList = FindAotClaimBreaks(graph, claiming, central, [("Lib", "Engine", "reason"), ("Lib", "Injected", " "), ("Other", "Engine", "reason")]);

		// Assert
		Assert.Equal([true, false, true, true, false, true], claims);
		AssertLines(
			[
				"Lib claims AOT compatibility and references Engine, which does not",
				"Lib claims AOT compatibility and references Injected, which does not",
				"Other claims AOT compatibility and references Injected, which does not",
			],
			violations);
		AssertLines(
			[
				"Other claims AOT compatibility and references Injected, which does not",
				"the allow-list entry Lib -> Injected has no reason",
				"the allow-list entry Other -> Engine matches no reference",
			],
			withAllowList);
	}

	/// <summary>
	/// Verifies that no project under <c>src/</c> references a project under the top-level <c>samples/</c> folder: the samples show how to use the libraries, so a library that depends on one
	/// would invert that. Test projects are not covered: two of them host a sample web application in process on purpose.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SrcProjects_ShouldNotDependOnSamples()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations = FindReferencesIntoFolder(repositoryRoot, ["src"], "samples");

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("src/ projects referencing a project under samples/", violations));
	}

	/// <summary>
	/// Negative control for <see cref="SrcProjects_ShouldNotDependOnSamples"/>: a reference into the top-level <c>samples/</c> folder is flagged, with either path separator, while a
	/// reference into <c>test/samples/</c>, an ordinary project reference and a project file in a build output folder are not. A test project is flagged only when <c>test/</c> is searched.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SamplesRule_ShouldFlagAReferenceIntoTheTopLevelSamplesFolderOnly()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("arch-samples-");

		try
		{
			WriteProject(root, "src/lib/Lib.csproj", "../../samples/Web/App/App.csproj");
			WriteProject(root, "src/other/Other.csproj", "..\\..\\samples\\Web\\App\\App.csproj");
			WriteProject(root, "test/lib/Lib.Tests.csproj", "../../src/lib/Lib.csproj", "../samples/Agents/Agent.Tests.csproj");
			WriteProject(root, "test/samples/Agents/Agent.Tests.csproj", "../../../src/lib/Lib.csproj");
			WriteProject(root, "src/lib/obj/Phantom.csproj", "../../../samples/Web/App/App.csproj");

			WriteProject(root, "test/host/Host.Tests.csproj", "../../samples/Web/App/App.csproj");

			// Act
			List<string> inSrc = FindReferencesIntoFolder(root.FullName, ["src"], "samples");
			List<string> inSrcAndTest = FindReferencesIntoFolder(root.FullName, ["src", "test"], "samples");

			// Assert
			Assert.Equal(
				[
					"src/lib/Lib.csproj -> samples/Web/App/App.csproj",
					"src/other/Other.csproj -> samples/Web/App/App.csproj",
				],
				[.. inSrc.Order(StringComparer.Ordinal)]);
			Assert.Equal(
				[
					"src/lib/Lib.csproj -> samples/Web/App/App.csproj",
					"src/other/Other.csproj -> samples/Web/App/App.csproj",
					"test/host/Host.Tests.csproj -> samples/Web/App/App.csproj",
				],
				[.. inSrcAndTest.Order(StringComparer.Ordinal)]);
		}
		finally
		{
			root.Delete(true);
		}
	}

	/// <summary>
	/// Determines whether a project belongs to the Durable Task family: its name has a <c>DTFx</c> segment (<c>DTFx.Core</c>, <c>NetTiller.DTFx.Activities</c>, <c>ServiceNow.DTFx</c>).
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a Durable Task project.</returns>
	private static bool IsDTFxFamily(string projectName) => HasSegment(projectName, "DTFx");

	/// <summary>
	/// Determines whether a project belongs to the workflow family: its name has a <c>Workflow</c> segment (<c>Workflow</c>, <c>Workflow.Steps.Data</c>, <c>NetTiller.Workflow.Abstractions</c>).
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a workflow project.</returns>
	private static bool IsWorkflowFamily(string projectName) => HasSegment(projectName, "Workflow");

	private static bool HasSegment(string projectName, string segment) => projectName.Split('.').Contains(segment, StringComparer.Ordinal);
}
