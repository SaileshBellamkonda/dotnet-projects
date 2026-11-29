// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the shape of the engine seam that the packs build on, by naming convention and without a list of the packs: what the engine layers of a pack (<c>NetTiller.&lt;Pack&gt;.Workflow.Steps</c>,
/// <c>NetTiller.&lt;Pack&gt;.DTFx.Activities</c>) may reference, who may see the internals of the façade projects, and the public surface of the façade projects and of the contribution types of the core.
/// </summary>
/// <remarks>
/// <para>
/// The satellite rule is a closed set per layer, derived from the name: the core of the pack, the contracts of the pack for the engine, the bodies of the pack for the engine, the façade project of the engine, the engine
/// contracts of the nettiller product, the engine itself and <c>NetTiller.Core</c>. A pack reaches a protocol package only as the core of the pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> for <c>NetTiller.Protocol.&lt;X&gt;</c>), a second
/// pack never, and neither does a layer of one engine reach the other engine. The tree holds no satellite yet, so the rule runs on fixtures that hold each violation, and on the tree, where it must stay silent.
/// </para>
/// <para>
/// The surface rules read C# text with the syntax parser the other source rules use: the exported surface is what the declarations say (a type is exported when it is public, or protected inside an exported type that can be derived from;
/// a member is exported when it is public, or protected under the same condition, or implicit in an exported interface). The members that the compiler generates for a record are not part of the pin, and neither is the arity of a method.
/// A C# 14 extension block is not read at all, so a pinned assembly that declares one fails a rule of its own until the reading covers it.
/// Type information is not available, so a name in a public signature is matched by its simple name against the types that the project declares in an <c>Internal</c> namespace; a public type that shares a name with an internal
/// one is a finding too, which is the safe side.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class EngineSeamRuleTests
{
	private const string STEPS_PROJECT_PATH = "src/nettiller/Workflow/Steps";

	private const string ACTIVITIES_PROJECT_PATH = "src/nettiller/DTFx/Activities";

	private const string FEATURES_FOLDER = "src/nettiller/Core/Features";

	private static readonly string[] ContributionFiles = [$"{FEATURES_FOLDER}/ContributedNames.cs", $"{FEATURES_FOLDER}/ContributionKind.cs", $"{FEATURES_FOLDER}/Contributions.cs"];

	#region Satellite reference sets

	/// <summary>
	/// Verifies that the engine layer of a pack is recognized by its name alone: <c>NetTiller.&lt;Pack&gt;.Workflow.Steps</c> and <c>NetTiller.&lt;Pack&gt;.DTFx.Activities</c> for a pack whose name holds no engine segment, and nothing else (the façade
	/// projects, the other layers of a pack, the test projects, the projects of other products, a layer of the wrong engine).
	/// </summary>
	[Fact]
	public void IsSatelliteLayer_ShouldRecognizeTheStepAndActivityLayersOfAPackByName()
	{
		// Arrange
		string[] satellites = ["NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.DTFx.Activities", "NetTiller.Management.State.Workflow.Steps", "NetTiller.Protocol.NetConf.DTFx.Activities"];
		string[] others =
		[
			"NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance.Workflow.Steps.Tests", "NetTiller.Governance.Workflow.MySteps",
			"NetTiller.Governance.DTFx.Steps", "NetTiller.Governance.Workflow.Activities", "ServiceNow.Governance.Workflow.Steps", "Acme.NetTiller.Governance.Workflow.Steps", "NetTiller.DTFx.Governance.Workflow.Steps",
			"NetTiller.Governance.workflow.Steps", "NetTiller.Governance.Workflow.steps", "Workflow.Steps", "NetTiller.Core", "NetTiller..Workflow.Steps", "NetTiller..DTFx.Activities",
		];

		// Act
		string[] missed = [.. satellites.Where(static name => !EngineSeamRules.IsSatelliteLayer(name))];
		string[] wrong = [.. others.Where(static name => EngineSeamRules.IsSatelliteLayer(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies the closed set that a layer of a pack may reference, written out for one layer of each engine.
	/// </summary>
	[Fact]
	public void AllowedReferencesOf_ShouldListThePackTheEngineSeamAndTheCoreOnly()
	{
		// Arrange

		// Act
		IReadOnlyList<string> forSteps = EngineSeamRules.AllowedReferencesOf("NetTiller.Management.State.Workflow.Steps");
		IReadOnlyList<string> forActivities = EngineSeamRules.AllowedReferencesOf("NetTiller.Governance.DTFx.Activities");

		// Assert
		Assert.Equal(
			[
				"NetTiller.Management.State",
				"NetTiller.Management.State.Workflow.Abstractions",
				"NetTiller.Management.State.Workflow",
				"NetTiller.Workflow.Steps",
				"NetTiller.Workflow.Abstractions",
				"Workflow",
				"NetTiller.Core",
			],
			forSteps);
		Assert.Equal(
			[
				"NetTiller.Governance",
				"NetTiller.Governance.DTFx.Abstractions",
				"NetTiller.Governance.DTFx",
				"NetTiller.DTFx.Activities",
				"NetTiller.DTFx.Abstractions",
				"DTFx.Core",
				"NetTiller.Core",
			],
			forActivities);
	}

	/// <summary>
	/// Verifies that a name that is not the name of a layer of a pack is refused, so that a façade project, a body, a project of another product and a malformed name never get the closed set of a layer: the refusal names the
	/// project and the argument.
	/// </summary>
	[Fact]
	public void AllowedReferencesOf_ShouldRefuseTheNameOfAnythingThatIsNotALayerOfAPack()
	{
		// Arrange
		string[] names = ["NetTiller.Workflow.Steps", "NetTiller.Governance.Workflow", "ServiceNow.Governance.Workflow.Steps", "NetTiller..DTFx.Activities"];

		// Act
		ArgumentException[] refusals = [.. names.Select(static name => Assert.Throws<ArgumentException>("satelliteName", () => EngineSeamRules.AllowedReferencesOf(name)))];

		// Assert
		Assert.Equal(names.Length, refusals.Length);
		Assert.All(names.Zip(refusals), static pair => Assert.Contains($"'{pair.First}' is not the name of a layer of a pack.", pair.Second.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// Negative and positive control for the satellite rule: a layer that references exactly the pieces of its template is accepted, whatever it leaves out, and so is a reference to a foundation project (a project below
	/// <c>src/foundation</c>, which every project may reference and which the shared build files add to every project). A layer that references a protocol package other than its own pack core, a project of the other engine,
	/// the pieces of another pack, the profiles or template packages, the built-in bodies, or a project that only looks like a foundation project is flagged, in project order and then in the ordinal order of the referenced names;
	/// so is a reference that differs from an allowed one by its case. A project of that name outside <c>src/nettiller</c> and the façade projects are not judged.
	/// </summary>
	[Fact]
	public void SatelliteRule_ShouldAcceptTheEdgesOfTheTemplateAndFlagEveryOtherEdge()
	{
		// Arrange
		ProjectReferenceGraph dirty = GraphOf(
			Layer("NetTiller.Protocol.NetConf.DTFx.Activities", "NetTiller.Protocol.NetConf", "NetTiller.Protocol.Ssh", "NetTiller.Profiles", "NetTiller.Templates.TextExtract", "NetTiller.Workflow"),
			Layer("NetTiller.Governance.Workflow.Steps", "NetTiller.Protocol.Ssh", "NetTiller.Governance", "NetTiller.Core"),
			Layer("NetTiller.Governance.DTFx.Activities", "Workflow", "NetTiller.Workflow.Abstractions", "NetTiller.Core"),
			Layer("NetTiller.Management.State.Workflow.Steps", "NetTiller.Governance", "NetTiller.Governance.Workflow.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Management.State.DTFx.Abstractions", "NetTiller.DTFx.Activities", "DTFx.Core"),
			WithEdges(Layer("NetTiller.Mixed.Workflow.Steps", "NetTiller.Protocol.Ssh", "NetTiller.DTFx.Activities"), Foundation("Utils"), Foundation("Compliance.Abstractions")),
			WithEdges(Layer("NetTiller.Odd.Workflow.Steps"), Foundation("Utils"), At("Foundations.Lookalike", "src/foundations"), At("Upper.Lookalike", "src/Foundation"), At("Nested.Lookalike", "src/nettiller/Odd/src/foundation")),
			Layer("NetTiller.Cased.Workflow.Steps", "nettiller.core", "WORKFLOW"),
			Layer("NetTiller.Elsewhere.Workflow.Steps", "NetTiller.Protocol.Ssh") with { RelativePath = "src/servicenow/Elsewhere/NetTiller.Elsewhere.Workflow.Steps.csproj" },
			Layer("NetTiller.Workflow.Steps", "NetTiller.Protocol.Ssh", "NetTiller.Profiles"));
		ProjectReferenceGraph clean = GraphOf(
			Layer(
				"NetTiller.Governance.Workflow.Steps",
				"NetTiller.Governance",
				"NetTiller.Governance.Workflow.Abstractions",
				"NetTiller.Governance.Workflow",
				"NetTiller.Workflow.Steps",
				"NetTiller.Workflow.Abstractions",
				"Workflow",
				"NetTiller.Core"),
			Layer(
				"NetTiller.Governance.DTFx.Activities",
				"NetTiller.Governance",
				"NetTiller.Governance.DTFx.Abstractions",
				"NetTiller.Governance.DTFx",
				"NetTiller.DTFx.Activities",
				"NetTiller.DTFx.Abstractions",
				"DTFx.Core",
				"NetTiller.Core"),
			Layer("NetTiller.Management.State.Workflow.Steps", "NetTiller.Management.State", "NetTiller.Workflow.Steps"),
			Layer("NetTiller.Protocol.NetConf.Workflow.Steps", "NetTiller.Protocol.NetConf", "NetTiller.Workflow.Steps", "Workflow"),
			WithEdges(Layer("NetTiller.Sample.Workflow.Steps", "NetTiller.Sample", "NetTiller.Workflow.Steps"), Foundation("Utils"), Foundation("Logging.Abstractions"), Foundation("Compliance.Abstractions")),
			WithEdges(Layer("NetTiller.Sample.DTFx.Activities", "NetTiller.Sample", "NetTiller.DTFx.Activities", "DTFx.Core"), Foundation("Utils"), Foundation("Logging.Abstractions")),
			Layer("NetTiller.Governance.Workflow"),
			Layer("NetTiller.Workflow.Steps", "NetTiller.Profiles", "NetTiller.Templates.TextExtract", "NetTiller.Core", "Workflow", "NetTiller.Workflow.Abstractions"),
			Layer("NetTiller.DTFx.Activities", "NetTiller.Protocol.Ssh"));

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(dirty);
		List<string> accepted = EngineSeamRules.FindSatelliteReferenceViolations(clean);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Cased.Workflow.Steps references WORKFLOW",
				"NetTiller.Cased.Workflow.Steps references nettiller.core",
				"NetTiller.Governance.DTFx.Activities references NetTiller.Workflow.Abstractions",
				"NetTiller.Governance.DTFx.Activities references Workflow",
				"NetTiller.Governance.Workflow.Steps references NetTiller.Protocol.Ssh",
				"NetTiller.Management.State.Workflow.Steps references DTFx.Core",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.DTFx.Activities",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Governance",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Governance.Workflow",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Governance.Workflow.Abstractions",
				"NetTiller.Management.State.Workflow.Steps references NetTiller.Management.State.DTFx.Abstractions",
				"NetTiller.Mixed.Workflow.Steps references NetTiller.DTFx.Activities",
				"NetTiller.Mixed.Workflow.Steps references NetTiller.Protocol.Ssh",
				"NetTiller.Odd.Workflow.Steps references Foundations.Lookalike",
				"NetTiller.Odd.Workflow.Steps references Nested.Lookalike",
				"NetTiller.Odd.Workflow.Steps references Upper.Lookalike",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Profiles",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Templates.TextExtract",
				"NetTiller.Protocol.NetConf.DTFx.Activities references NetTiller.Workflow",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Verifies that no layer of a pack under <c>src/nettiller</c> references more than its template allows, and that the façade projects that the rule leaves to the other rules exist and are not taken for satellites,
	/// so that the rule does not pass because it recognizes nothing.
	/// </summary>
	[Fact]
	public void SatelliteRule_OnTheTree_ShouldFindNoViolation()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = EngineSeamRules.FindSatelliteReferenceViolations(graph);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Layers of a pack that reference more than the engine seam allows", violations));
		Assert.All(["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities"], name => Assert.NotNull(graph.Find(name)));
		Assert.All(["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities"], static name => Assert.False(EngineSeamRules.IsSatelliteLayer(name)));
	}

	#endregion

	#region Internals of the façade projects

	/// <summary>
	/// Verifies the façade projects and the test assemblies that each of them may grant its internals to, written out as literals: the list of the façade projects has exactly these three entries in this order, and a name that is not one
	/// of them is refused.
	/// </summary>
	[Fact]
	public void AllowedGrantsOf_ShouldListTheTestAssembliesOfEachFacadeProjectAndRefuseAnyOtherName()
	{
		// Arrange
		string[] others = ["NetTiller.Governance.Workflow.Steps", "NetTiller.Sample.Workflow.Steps.Tests", "nettiller.workflow.steps"];

		// Act
		IReadOnlyList<string> forSteps = EngineSeamRules.AllowedGrantsOf("NetTiller.Workflow.Steps");
		IReadOnlyList<string> forActivities = EngineSeamRules.AllowedGrantsOf("NetTiller.DTFx.Activities");
		IReadOnlyList<string> forOrchestrations = EngineSeamRules.AllowedGrantsOf("NetTiller.DTFx");
		ArgumentException[] refusals = [.. others.Select(static name => Assert.Throws<ArgumentException>("facadeProject", () => EngineSeamRules.AllowedGrantsOf(name)))];

		// Assert
		Assert.Equal(["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.DTFx"], EngineSeamRules.FacadeProjects);
		Assert.Equal(["NetTiller.Workflow.Steps.Tests", "NetTiller.Workflow.Tests"], forSteps);
		Assert.Equal(["NetTiller.DTFx.Activities.Tests", "NetTiller.DTFx.Tests"], forActivities);
		Assert.Equal(["NetTiller.DTFx.Tests"], forOrchestrations);
		Assert.Equal(others.Length, refusals.Length);
		Assert.All(others.Zip(refusals), static pair => Assert.Contains($"'{pair.First}' is not a façade project.", pair.Second.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// Negative and positive control for the grant rule: a façade project may grant its internals to the test assemblies listed for it and to nothing else. The test assembly of a satellite, a name that only ends like a test assembly,
	/// a name in another case, the test assembly of a sibling façade project (granted to the wrong one) and a satellite itself are flagged, in the order given and once per grant; granting fewer than the listed assemblies, or none, is
	/// not flagged. A project that is not a façade project is refused.
	/// </summary>
	[Fact]
	public void FindUnexpectedGrants_ShouldFlagEveryGrantThatIsNotListedForThatFacadeProject()
	{
		// Arrange
		string[] stepsBad =
		[
			"NetTiller.Workflow.Steps.Tests",
			"NetTiller.Sample.Workflow.Steps.Tests",
			"NetTiller.DTFx.Tests",
			"NetTiller.Governance.Workflow.Steps",
			"NetTiller.workflow.Steps.Tests",
			"Tests",
			"NetTiller.Workflow.Steps.TestsLike",
			"NetTiller.Sample.Workflow.Steps.Tests",
		];
		string[] activitiesBad = ["NetTiller.Workflow.Steps.Tests", "NetTiller.DTFx.Activities.Tests", "NetTiller.Sample.DTFx.Activities.Tests", "NetTiller.Workflow.Tests", "NetTiller.DTFx.Tests"];
		string[] orchestrationsBad = ["NetTiller.DTFx.Activities.Tests", "NetTiller.DTFx.Tests", "NetTiller.Workflow.Tests", "NetTiller.Sample.DTFx.Tests"];

		// Act
		List<string> stepsGood = EngineSeamRules.FindUnexpectedGrants("NetTiller.Workflow.Steps", ["NetTiller.Workflow.Tests", "NetTiller.Workflow.Steps.Tests"]);
		List<string> activitiesGood = EngineSeamRules.FindUnexpectedGrants("NetTiller.DTFx.Activities", ["NetTiller.DTFx.Activities.Tests", "NetTiller.DTFx.Tests"]);
		List<string> orchestrationsGood = EngineSeamRules.FindUnexpectedGrants("NetTiller.DTFx", ["NetTiller.DTFx.Tests"]);
		List<string> forNone = EngineSeamRules.FindUnexpectedGrants("NetTiller.Workflow.Steps", []);
		List<string> forSteps = EngineSeamRules.FindUnexpectedGrants("NetTiller.Workflow.Steps", stepsBad);
		List<string> forActivities = EngineSeamRules.FindUnexpectedGrants("NetTiller.DTFx.Activities", activitiesBad);
		List<string> forOrchestrations = EngineSeamRules.FindUnexpectedGrants("NetTiller.DTFx", orchestrationsBad);

		// Assert
		Assert.Empty(stepsGood);
		Assert.Empty(activitiesGood);
		Assert.Empty(orchestrationsGood);
		Assert.Empty(forNone);
		Assert.Equal(
			[
				"NetTiller.Workflow.Steps grants InternalsVisibleTo to NetTiller.Sample.Workflow.Steps.Tests",
				"NetTiller.Workflow.Steps grants InternalsVisibleTo to NetTiller.DTFx.Tests",
				"NetTiller.Workflow.Steps grants InternalsVisibleTo to NetTiller.Governance.Workflow.Steps",
				"NetTiller.Workflow.Steps grants InternalsVisibleTo to NetTiller.workflow.Steps.Tests",
				"NetTiller.Workflow.Steps grants InternalsVisibleTo to Tests",
				"NetTiller.Workflow.Steps grants InternalsVisibleTo to NetTiller.Workflow.Steps.TestsLike",
				"NetTiller.Workflow.Steps grants InternalsVisibleTo to NetTiller.Sample.Workflow.Steps.Tests",
			],
			forSteps);
		Assert.Equal(
			[
				"NetTiller.DTFx.Activities grants InternalsVisibleTo to NetTiller.Workflow.Steps.Tests",
				"NetTiller.DTFx.Activities grants InternalsVisibleTo to NetTiller.Sample.DTFx.Activities.Tests",
				"NetTiller.DTFx.Activities grants InternalsVisibleTo to NetTiller.Workflow.Tests",
			],
			forActivities);
		Assert.Equal(
			[
				"NetTiller.DTFx grants InternalsVisibleTo to NetTiller.DTFx.Activities.Tests",
				"NetTiller.DTFx grants InternalsVisibleTo to NetTiller.Workflow.Tests",
				"NetTiller.DTFx grants InternalsVisibleTo to NetTiller.Sample.DTFx.Tests",
			],
			forOrchestrations);
		Assert.Throws<ArgumentException>("facadeProject", () => EngineSeamRules.FindUnexpectedGrants("NetTiller.Governance.Workflow.Steps", ["NetTiller.Governance.Workflow.Steps.Tests"]));
	}

	/// <summary>
	/// Verifies that the grants of a project are read from its project file, from the props and targets files beside it, from the build files above it and from the assembly attributes of its sources, in that order, and that the
	/// property references around an assembly name are dropped.
	/// </summary>
	[Fact]
	public void ReadFacadeGrants_ShouldReadItemsAndAssemblyAttributesInDocumentOrder()
	{
		// Arrange
		XDocument project = XDocument.Parse("<Project><ItemGroup><InternalsVisibleTo Include=\"$(AssemblyNamePrefix)NetTiller.Governance.Workflow.Steps.Tests$(AssemblyNameSuffix)\" /><InternalsVisibleTo Include=\"First;Second\" /></ItemGroup></Project>");
		XDocument props = XDocument.Parse("<Project><ItemGroup><AssemblyAttribute Include=\"System.Runtime.CompilerServices.InternalsVisibleTo\"><_Parameter1>Third</_Parameter1></AssemblyAttribute></ItemGroup></Project>");
		CSharpSourceFile source = CSharpSourceFile.Parse("src/nettiller/Governance/Workflow/Steps/Grant.cs", "using System.Runtime.CompilerServices;\r\n[assembly: InternalsVisibleTo(\"Fourth\")]\r\n");

		// Act
		IReadOnlyList<string> grants = EngineSeamRules.ReadFacadeGrants([project, props], [source]);

		// Assert
		Assert.Equal(["NetTiller.Governance.Workflow.Steps.Tests", "First", "Second", "Third", "Fourth"], grants);
	}

	/// <summary>
	/// Verifies which documents hold the grants of a project: its project file, the props and targets files in the <c>build</c> folder beside it (each kind in ordinal order of the file names), and the <c>Directory.Build.props</c> and
	/// <c>Directory.Build.targets</c> files of its own folder and every folder above it up to the repository root, nearest first and props before targets; the files of a sibling folder, the other files of the <c>build</c> folder and
	/// the build files of the folders above the repository root are not.
	/// </summary>
	[Fact]
	public void LoadGrantDocuments_ShouldReadTheProjectItsBuildFilesAndTheBuildFilesAboveIt()
	{
		// Arrange
		DirectoryInfo outer = Directory.CreateTempSubdirectory("engine-seam-");

		try
		{
			DirectoryInfo root = outer.CreateSubdirectory("repository");
			string project = "src/nettiller/Governance/Workflow/Steps/NetTiller.Governance.Workflow.Steps.csproj";
			string build = "src/nettiller/Governance/Workflow/Steps/build";
			Write(root, project, "OwnGrant");
			Write(root, $"{build}/C.props", "PropsC");
			Write(root, $"{build}/a.props", "Propsa");
			Write(root, $"{build}/B.props", "PropsB");
			Write(root, $"{build}/D.props", "PropsD");
			Write(root, $"{build}/Y.targets", "TargetsY");
			Write(root, $"{build}/x.targets", "Targetsx");
			Write(root, $"{build}/Z.targets", "TargetsZ");
			Write(root, $"{build}/notes.txt", "IgnoredGrant");
			Write(root, "src/nettiller/Governance/Workflow/Steps/Directory.Build.targets", "OwnFolderTargetsGrant");
			Write(root, "src/nettiller/Governance/Workflow/Steps/Directory.Build.props", "OwnFolderPropsGrant");
			Write(root, "src/nettiller/Governance/Workflow/Directory.Build.props", "PackGrant");
			Write(root, "src/nettiller/Directory.Build.targets", "ProductTargetsGrant");
			Write(root, "src/nettiller/Other/Directory.Build.props", "SiblingGrant");
			Write(root, "Directory.Build.targets", "RootTargetsGrant");
			Write(root, "Directory.Build.props", "RootGrant");
			Write(outer, "Directory.Build.props", "OuterGrant");
			Write(outer, "Directory.Build.targets", "OuterTargetsGrant");

			// Act
			IReadOnlyList<string> grants = EngineSeamRules.ReadFacadeGrants(EngineSeamRules.LoadGrantDocuments(root.FullName, project), []);

			// Assert
			Assert.Equal(
				[
					"OwnGrant",
					"PropsB",
					"PropsC",
					"PropsD",
					"Propsa",
					"TargetsY",
					"TargetsZ",
					"Targetsx",
					"OwnFolderPropsGrant",
					"OwnFolderTargetsGrant",
					"PackGrant",
					"ProductTargetsGrant",
					"RootGrant",
					"RootTargetsGrant",
				],
				grants);
		}
		finally
		{
			outer.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies which of the tracked files belong to a project itself: the files below the folder of its project file, without the files of a project that sits inside that folder, and without a folder that only starts like it.
	/// </summary>
	[Fact]
	public void SelectOwnFiles_ShouldKeepTheFilesOfTheProjectAndLeaveOutTheNestedProjects()
	{
		// Arrange
		string[] tracked =
		[
			"src/nettiller/DTFx/NetTiller.DTFx.csproj",
			"src/nettiller/DTFx/Orchestrations/A.cs",
			"src/nettiller/DTFx/Abstractions/NetTiller.DTFx.Abstractions.csproj",
			"src/nettiller/DTFx/Abstractions/B.cs",
			"src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj",
			"src/nettiller/DTFx/Activities/Internal/C.cs",
			"src/nettiller/DTFx/Deep/Er/F.cs",
			"src/nettiller/DTFxLike/D.cs",
			"src/nettiller/Core/E.cs",
		];

		// Act
		IReadOnlyList<string> forOrchestrations = EngineSeamRules.SelectOwnFiles("src/nettiller/DTFx/NetTiller.DTFx.csproj", tracked);
		IReadOnlyList<string> forActivities = EngineSeamRules.SelectOwnFiles("src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj", tracked);

		// Assert
		Assert.Equal(["src/nettiller/DTFx/NetTiller.DTFx.csproj", "src/nettiller/DTFx/Orchestrations/A.cs", "src/nettiller/DTFx/Deep/Er/F.cs"], forOrchestrations);
		Assert.Equal(["src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj", "src/nettiller/DTFx/Activities/Internal/C.cs"], forActivities);
	}

	/// <summary>
	/// Verifies that the internals of each façade project are visible to the listed test assemblies and to nothing else, whether the grant is made by the project file, by a props file beside it, by a build file above it or by an
	/// assembly attribute in its sources, and that the grants found are exactly the listed ones (so that the reading cannot pass by finding nothing, and the list holds no entry that nothing grants).
	/// </summary>
	/// <param name="projectName">The name of the façade project.</param>
	/// <param name="projectPath">The repository-relative path of the project file.</param>
	[Theory]
	[InlineData("NetTiller.Workflow.Steps", "src/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.csproj")]
	[InlineData("NetTiller.DTFx.Activities", "src/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.csproj")]
	[InlineData("NetTiller.DTFx", "src/nettiller/DTFx/NetTiller.DTFx.csproj")]
	public void FacadeProjects_ShouldGrantTheirInternalsToTheListedTestAssembliesOnly(string projectName, string projectPath)
	{
		// Arrange
		ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string folder = projectPath[..projectPath.LastIndexOf('/')];
		IReadOnlyList<string> own = EngineSeamRules.SelectOwnFiles(projectPath, RepositoryFiles.Enumerate(root, folder));
		CSharpSourceFile[] sources = [.. own.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Select(path => CSharpSourceFile.Load(root, path))];

		// Act
		IReadOnlyList<string> grants = EngineSeamRules.ReadFacadeGrants(EngineSeamRules.LoadGrantDocuments(root, projectPath), sources);
		List<string> violations = EngineSeamRules.FindUnexpectedGrants(projectName, grants);

		// Assert
		Assert.Contains(projectName, EngineSeamRules.FacadeProjects);
		Assert.NotEmpty(sources);
		Assert.Equal(EngineSeamRules.AllowedGrantsOf(projectName).Order(StringComparer.Ordinal), grants.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Façade projects that grant their internals to an assembly that is not a listed test assembly", violations));
	}

	#endregion

	#region Public surface

	/// <summary>
	/// Verifies what the surface reading counts as exported on fixtures: the public types, and the protected types of an exported class or record that can be derived from, with the namespace; the public members, the protected members of a
	/// class or record that can be derived from (not of a sealed one), the implicit members of an exported interface, the members of an enumeration and the parameters of a positional record, by name; and nothing that is internal, private,
	/// explicitly implemented, inside an internal type or declared by the compiler. The pieces of a partial type are joined.
	/// </summary>
	[Fact]
	public void ExportedSurface_ShouldListExportedTypesAndMemberNamesOnly()
	{
		// Arrange
		CSharpSourceFile members = CSharpSourceFile.Parse(
			"Probe/Options.cs",
			"""
			namespace Probe.Surface;

			public sealed class Options : IDisposable
			{
				public const int LIMIT = 5;
				public static readonly string Name = "x";
				public int Size { get; set; }
				public event EventHandler? Changed;
				public Options() { }
				protected Options(int size) { }
				protected void Guard() { }
				public int First, Second;
				public event EventHandler Custom { add { } remove { } }
				internal int Hidden { get; set; }
				private int _secret;
				public int this[int index] => index;
				public static Options operator +(Options a, Options b) => a;
				public static implicit operator int(Options value) => 0;
				public void Run() { }
				public void Run(int times) { }
				void IDisposable.Dispose() { }
				public class Nested { public int Depth { get; } }
				protected class ProtectedNested { public int Width { get; } }
				private class Secret { public int Never { get; } }
			}
			""");
		CSharpSourceFile shapes = CSharpSourceFile.Parse(
			"Probe/Shapes.cs",
			"""
			namespace Probe.Surface
			{
				public interface IContract
				{
					static IContract() { }
					void Run();
					string Name { get; }
					public int Extra { get; }
					private int Hidden => 1;
				}

				internal interface IHidden { void Run(); }

				public enum Mode { Fast, Slow = 2 }

				public sealed record Pair(int Left, string Right);

				public record Open(int V)
				{
					protected void Hook() { }
					protected class Reach { public int Q { get; } }
					private protected void Own() { }
				}

				public sealed record Closed(int W)
				{
					protected void Never() { }
					protected class Nope { public int Z2 { get; } }
				}

				public readonly record struct Point(int X, int Y);

				public struct Slot { public int Index; }

				public delegate void Handler(int x);

				public static class Extensions { public static int Twice(this int value) => value * 2; }

				public class Box<T>
				{
					public T Value { get; set; }
					protected void Fill() { }
					private protected void Own() { }
					protected internal void Both() { }
					protected class Inner { public int Z { get; } }
				}

				internal class Inside { public int Visible { get; } }
			}

			namespace Outer
			{
				namespace Inner { public class Deep { public int Level { get; } } }
			}

			public class Global { public int A { get; } }

			public partial class Split { public int B { get; } }
			""");
		CSharpSourceFile rest = CSharpSourceFile.Parse("Probe/Split.cs", "public partial class Split { public int C { get; } public void B() { } }\r\n");

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface([members, shapes, rest]);

		// Assert
		Assert.Equal(
			[
				"Global",
				"Global.A",
				"Outer.Inner.Deep",
				"Outer.Inner.Deep.Level",
				"Probe.Surface.Box`1",
				"Probe.Surface.Box`1.Both",
				"Probe.Surface.Box`1.Fill",
				"Probe.Surface.Box`1.Inner",
				"Probe.Surface.Box`1.Inner.Z",
				"Probe.Surface.Box`1.Value",
				"Probe.Surface.Closed",
				"Probe.Surface.Closed.#ctor",
				"Probe.Surface.Closed.W",
				"Probe.Surface.Extensions",
				"Probe.Surface.Extensions.Twice",
				"Probe.Surface.Handler",
				"Probe.Surface.IContract",
				"Probe.Surface.IContract.Extra",
				"Probe.Surface.IContract.Name",
				"Probe.Surface.IContract.Run",
				"Probe.Surface.Mode",
				"Probe.Surface.Mode.Fast",
				"Probe.Surface.Mode.Slow",
				"Probe.Surface.Open",
				"Probe.Surface.Open.#ctor",
				"Probe.Surface.Open.Hook",
				"Probe.Surface.Open.Reach",
				"Probe.Surface.Open.Reach.Q",
				"Probe.Surface.Open.V",
				"Probe.Surface.Options",
				"Probe.Surface.Options.#ctor",
				"Probe.Surface.Options.Changed",
				"Probe.Surface.Options.Custom",
				"Probe.Surface.Options.First",
				"Probe.Surface.Options.LIMIT",
				"Probe.Surface.Options.Name",
				"Probe.Surface.Options.Nested",
				"Probe.Surface.Options.Nested.Depth",
				"Probe.Surface.Options.Run",
				"Probe.Surface.Options.Second",
				"Probe.Surface.Options.Size",
				"Probe.Surface.Options.implicit operator int",
				"Probe.Surface.Options.operator +",
				"Probe.Surface.Options.this[]",
				"Probe.Surface.Pair",
				"Probe.Surface.Pair.#ctor",
				"Probe.Surface.Pair.Left",
				"Probe.Surface.Pair.Right",
				"Probe.Surface.Point",
				"Probe.Surface.Point.#ctor",
				"Probe.Surface.Point.X",
				"Probe.Surface.Point.Y",
				"Probe.Surface.Slot",
				"Probe.Surface.Slot.Index",
				"Split",
				"Split.B",
				"Split.C",
			],
			surface);
	}

	/// <summary>
	/// Verifies the pinned surface of the step layer of the nettiller product: the options, the verb that registers the built-in steps, the verbs that register the steps and the workflows a package contributes, and the runner, context and options with which
	/// those steps run, and nothing else. A type or a member that becomes public fails this test, so the change has to update the pin on purpose.
	/// </summary>
	[Fact]
	public void WorkflowStepsSurface_ShouldBeThePinnedSurface()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface(Sources(root, STEPS_PROJECT_PATH));

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Workflow.Steps.ContributedStepsWorkerBuilderExtensions",
				"GoldBull.NetTiller.Workflow.Steps.ContributedStepsWorkerBuilderExtensions.AddContributedSteps",
				"GoldBull.NetTiller.Workflow.Steps.ContributedWorkflowsWorkerBuilderExtensions",
				"GoldBull.NetTiller.Workflow.Steps.ContributedWorkflowsWorkerBuilderExtensions.AddContributedWorkflows",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.Client",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.Runner",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.ServiceKey",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepContext.Services",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions.ChangesDevice",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions.CommitRequested",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunOptions.Timeout",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.BoundOutput",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.CreateFailure",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.ResolveTarget",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.RunAsync",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.SafeMessage",
				"GoldBull.NetTiller.Workflow.Steps.DeviceStepRunner.Scrub",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.AllowRequestConnectionOverride",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxBatchOutputLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxCommandsPerRequest",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxConfigLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxInlineTransferBytes",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxOutputLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxParsedLength",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.MaxParsedRecords",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerStepOptions.StepTimeout",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerWorkflowStepsWorkerBuilderExtensions",
				"GoldBull.NetTiller.Workflow.Steps.NetTillerWorkflowStepsWorkerBuilderExtensions.AddNetTillerSteps",
			],
			surface);
	}

	/// <summary>
	/// Verifies the pinned surface of the activity layer of the nettiller product: the options, the registration verb, and the types with which a package contributes its own activities and orchestrations, and nothing else.
	/// </summary>
	[Fact]
	public void DurableTaskActivitiesSurface_ShouldBeThePinnedSurface()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface(Sources(root, ACTIVITIES_PROJECT_PATH));

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.DTFx.Activities.ContributedActivitiesDurableTaskWorkerBuilderExtensions",
				"GoldBull.NetTiller.DTFx.Activities.ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedActivities",
				"GoldBull.NetTiller.DTFx.Activities.ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedOrchestrations",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.Client",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.Runner",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.ServiceKey",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityContext.Services",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions.ChangesDevice",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions.CommitRequested",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunOptions.Timeout",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.BoundOutput",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.CreateFailure",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.ResolveTarget",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.RunAsync",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.SafeMessage",
				"GoldBull.NetTiller.DTFx.Activities.DeviceActivityRunner.Scrub",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.ActivityTimeout",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.AllowRequestConnectionOverride",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxBatchOutputLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxCommandsPerRequest",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxConfigLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxInlineTransferBytes",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxOutputLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxParsedLength",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerActivityOptions.MaxParsedRecords",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions",
				"GoldBull.NetTiller.DTFx.Activities.NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerActivities",
			],
			surface);
	}

	/// <summary>
	/// Verifies the pinned surface of the contribution types that the core adds to its <c>Features</c> namespace: the name policy, the registration and the kind of a contribution. What only the core needs (the registry of the registrations
	/// and its helpers) stays internal.
	/// </summary>
	[Fact]
	public void ContributionTypesSurface_ShouldBeThePinnedSurface()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> surface = EngineSeamRules.ExportedSurface([.. ContributionFiles.Select(path => CSharpSourceFile.Load(root, path))]);

		// Assert
		Assert.Equal(
			[
				"GoldBull.NetTiller.Core.Features.ContributedNames",
				"GoldBull.NetTiller.Core.Features.ContributedNames.FinalName",
				"GoldBull.NetTiller.Core.Features.ContributedNames.IsReservedPack",
				"GoldBull.NetTiller.Core.Features.ContributedNames.OperationFor",
				"GoldBull.NetTiller.Core.Features.ContributedNames.Validate",
				"GoldBull.NetTiller.Core.Features.ContributionKind",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Activity",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Orchestration",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Step",
				"GoldBull.NetTiller.Core.Features.ContributionKind.Workflow",
				"GoldBull.NetTiller.Core.Features.Contributions",
				"GoldBull.NetTiller.Core.Features.Contributions.TryRegister",
			],
			surface);
	}

	/// <summary>
	/// Negative and positive control for the signature rule: a public or protected signature that names a type of an <c>Internal</c> namespace (as a return type, a parameter, a property or field type, an event type, a generic
	/// argument, a base type, a constraint, in a delegate, in a constructor, by its simple name or fully qualified) is flagged once per member and name, in source order, while internal and private members, bodies and
	/// the types of other namespaces are not.
	/// </summary>
	[Fact]
	public void FindInternalTypesInPublicSignatures_ShouldFlagEverySignatureThatNamesAnInternalType()
	{
		// Arrange
		CSharpSourceFile dirty = CSharpSourceFile.Parse(
			"Probe/Seam.cs",
			"""
			namespace Probe.Seam
			{
				public static class Verbs
				{
					public static IBuilder AddThing(this IBuilder builder, Internal.Hidden option) => builder;
					public static Secret Make() => default!;
					public static List<Secret> Many() => [];
					public static void Fine(Action<Options> configure) { }
					public static Probe.Other.Internal.Qualified Far() => default!;
					public static Dictionary<Secret, Secret> Twice() => [];
					public static void Generic<T>() where T : Secret { }
					public static Buried Dig() => default!;
					internal static Secret Inside() => default!;
					private static Secret Own() => default!;
					public static void Body() { Secret value = new(); }
				}

				public class Options : Base<Secret>
				{
					public Options(Secret secret) { }
				}

				public class Holder
				{
					public Secret Value { get; set; }
					public event EventHandler<Secret>? Raised;
					public Secret Field;
					protected Secret Guarded() => default!;
					internal Secret Hidden() => default!;
					private Secret _own;
				}

				public delegate Secret Make2(int input);

				public delegate void Make3(Secret input);

				internal class Unseen { public Secret Open() => default!; }
			}

			namespace Probe.Seam.Internal
			{
				public sealed class Secret { }

				internal sealed class Hidden { }
			}

			namespace Probe.Seam.Internal.Sub
			{
				internal sealed class Buried { }
			}
			""");
		CSharpSourceFile clean = CSharpSourceFile.Parse(
			"Probe/Clean.cs",
			"""
			namespace Probe.Seam
			{
				public sealed class Options { public int Size { get; set; } public void Run(Action<Options> configure) { } }

				internal sealed class Wiring { public Secret Make() => default!; }
			}

			namespace Probe.Seam.Internal
			{
				internal sealed class Secret { }
			}
			""");

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures([dirty]);
		List<string> accepted = EngineSeamRules.FindInternalTypesInPublicSignatures([clean]);

		// Assert
		Assert.Equal(
			[
				"Probe/Seam.cs: Probe.Seam.Verbs.AddThing names the type Hidden of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Make names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Many names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Far names the type Probe.Other.Internal.Qualified of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Twice names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Generic names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Verbs.Dig names the type Buried of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Options (base types) names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Options.#ctor names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Value names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Raised names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Field names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Holder.Guarded names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Make2 names the type Secret of an Internal namespace",
				"Probe/Seam.cs: Probe.Seam.Make3 names the type Secret of an Internal namespace",
			],
			violations);
		Assert.Empty(accepted);
	}

	/// <summary>
	/// Negative control for the signature rule on the declarations the first fixture leaves out: the parameters of a positional record (the constructor and the property of each), an indexer by its type and by its parameters, an
	/// operator by its return type and by its operands, a conversion by its target and by its operand, a custom event and the constraint of a type parameter of a type are flagged once per member, in source order, while an internal
	/// indexer and a private event are not.
	/// </summary>
	[Fact]
	public void FindInternalTypesInPublicSignatures_ShouldCoverRecordsIndexersOperatorsConversionsEventsAndConstraints()
	{
		// Arrange
		CSharpSourceFile members = CSharpSourceFile.Parse(
			"Probe/Members.cs",
			"""
			namespace Probe.Seam
			{
				public sealed record ByCtor(Secret Left, int Right);

				public readonly record struct Spot(int X, Secret Where);

				public class Indexed
				{
					public Secret this[int index] => default!;
					internal Secret this[string key] => default!;
				}

				public class Keyed
				{
					public int this[Secret key, int count] => 0;
				}

				public class Ops
				{
					public static Secret operator -(Ops value) => default!;
					public static Ops operator +(Ops left, Secret right) => left;
					public static implicit operator Ops(Secret value) => default!;
					public static explicit operator Secret(Ops value) => default!;
					public event EventHandler<Secret> Custom { add { } remove { } }
					private event EventHandler<Secret> Hidden { add { } remove { } }
				}

				public class Constrained<T> where T : Secret { }
			}

			namespace Probe.Seam.Internal
			{
				public sealed class Secret { }
			}
			""");

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures([members]);

		// Assert
		Assert.Equal(
			[
				"Probe/Members.cs: Probe.Seam.ByCtor.#ctor names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.ByCtor.Left names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Spot.#ctor names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Spot.Where names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Indexed.this[] names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Keyed.this[] names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.operator - names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.operator + names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.implicit operator Ops names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.explicit operator Secret names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Ops.Custom names the type Secret of an Internal namespace",
				"Probe/Members.cs: Probe.Seam.Constrained`1 (base types) names the type Secret of an Internal namespace",
			],
			violations);
	}

	/// <summary>
	/// Verifies that a namespace is an <c>Internal</c> namespace by a whole segment of the exact case: a delegate of a namespace with an <c>Internal</c> segment is an internal type and a public signature that names it is flagged,
	/// as is a qualified name with an <c>Internal</c> segment in front of its last part; types of the namespaces <c>Internals</c>, <c>MyInternal</c> and <c>INTERNAL</c>, and qualified names through such a segment, are not.
	/// </summary>
	[Fact]
	public void FindInternalTypesInPublicSignatures_ShouldMatchTheInternalSegmentAsAWholeWordOfTheExactCase()
	{
		// Arrange
		CSharpSourceFile source = CSharpSourceFile.Parse(
			"Probe/Segments.cs",
			"""
			namespace Probe.Seam
			{
				public static class Api
				{
					public static Plain Plural() => default!;
					public static Suffixed Ending() => default!;
					public static Loud Shout() => default!;
					public static Probe.Other.Internals.Named Far1() => default!;
					public static Probe.Other.MyInternal.Named Far2() => default!;
					public static Probe.Other.INTERNAL.Named Far3() => default!;
					public static Hook Callback() => default!;
					public static Probe.Internal.Named Near() => default!;
				}
			}

			namespace Probe.Seam.Internals { public sealed class Plain { } }

			namespace Probe.Seam.MyInternal { public sealed class Suffixed { } }

			namespace Probe.Seam.INTERNAL { public sealed class Loud { } }

			namespace Probe.Seam.Internal { public delegate void Hook(); }
			""");

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures([source]);

		// Assert
		Assert.Equal(
			[
				"Probe/Segments.cs: Probe.Seam.Api.Callback names the type Hook of an Internal namespace",
				"Probe/Segments.cs: Probe.Seam.Api.Near names the type Probe.Internal.Named of an Internal namespace",
			],
			violations);
	}

	/// <summary>
	/// Verifies that no public or protected signature of a façade project names a type of its <c>Internal</c> namespace, so that the internals can change without a change of the public surface.
	/// </summary>
	/// <param name="projectPath">The repository-relative folder of the project.</param>
	[Theory]
	[InlineData(STEPS_PROJECT_PATH)]
	[InlineData(ACTIVITIES_PROJECT_PATH)]
	public void FacadeProjects_ShouldNameNoInternalTypeInAPublicSignature(string projectPath)
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<CSharpSourceFile> sources = Sources(root, projectPath);

		// Act
		List<string> violations = EngineSeamRules.FindInternalTypesInPublicSignatures(sources);

		// Assert
		Assert.Contains(sources, static source => source.RelativePath.Contains("/Internal/", StringComparison.Ordinal));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Public signatures that name a type of an Internal namespace", violations));
	}

	/// <summary>
	/// Negative and positive control for the extension block tripwire: every C# 14 extension block is flagged, with the type that holds it and its line, in file order and source order, because neither surface rule reads the
	/// members of such a block; a classic extension method, a type, a property and a method that are named <c>extension</c>, and an identifier of that name in a body are not.
	/// </summary>
	[Fact]
	public void FindExtensionBlocks_ShouldFlagEveryExtensionBlockAndNothingThatOnlyLooksLikeOne()
	{
		// Arrange
		CSharpSourceFile verbs = CSharpSourceFile.Parse(
			"Probe/Verbs.cs",
			"""
			namespace Probe.Seam
			{
				public static class Verbs
				{
					public static int Old(this string value) => value.Length;

					extension(IBuilder builder)
					{
						public IBuilder AddThing() => builder;
					}
				}
			}
			""");
		CSharpSourceFile other = CSharpSourceFile.Parse(
			"Probe/Other.cs",
			"""
			namespace Probe.Seam;

			public static class Other
			{
				public static void Fine() { }

				extension<T>(List<T> items) where T : class
				{
					public int Total => items.Count;
				}

				extension(Dictionary<string, int>)
				{
					public static int Zero => 0;
				}
			}
			""");
		CSharpSourceFile clean = CSharpSourceFile.Parse(
			"Probe/Clean.cs",
			"""
			namespace Probe.Seam
			{
				public static class Extension
				{
					public static int Twice(this int value) => value * 2;

					public static int extension => 1;

					public static void extension(int value) { }

					public static int Call() { int extension = 2; return extension + 1; }
				}

				public sealed class Holder
				{
					public string extension { get; set; } = "";
				}
			}
			""");

		// Act
		List<string> flagged = EngineSeamRules.FindExtensionBlocks([verbs, other]);
		List<string> accepted = EngineSeamRules.FindExtensionBlocks([clean]);
		List<string> reversed = EngineSeamRules.FindExtensionBlocks([other, verbs]);

		// Assert
		Assert.Equal(
			[
				"Probe/Verbs.cs: Probe.Seam.Verbs declares an extension block at line 7, which the surface pin and the signature check do not read",
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 7, which the surface pin and the signature check do not read",
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 12, which the surface pin and the signature check do not read",
			],
			flagged);
		Assert.Empty(accepted);
		Assert.Equal(
			[
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 7, which the surface pin and the signature check do not read",
				"Probe/Other.cs: Probe.Seam.Other declares an extension block at line 12, which the surface pin and the signature check do not read",
				"Probe/Verbs.cs: Probe.Seam.Verbs declares an extension block at line 7, which the surface pin and the signature check do not read",
			],
			reversed);
	}

	/// <summary>
	/// Verifies that none of the assemblies whose public surface is pinned (the step layer, the activity layer and the contribution types of the core) declares an extension block, whose members the pin and the signature check
	/// cannot see: a public verb written in such a block would escape both.
	/// </summary>
	[Fact]
	public void PinnedAssemblies_ShouldHoldNoExtensionBlock()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		CSharpSourceFile[] sources =
		[
			.. Sources(root, STEPS_PROJECT_PATH),
			.. Sources(root, ACTIVITIES_PROJECT_PATH),
			.. ContributionFiles.Select(path => CSharpSourceFile.Load(root, path)),
		];

		// Act
		List<string> blocks = EngineSeamRules.FindExtensionBlocks(sources);

		// Assert
		Assert.NotEmpty(sources);
		Assert.True(blocks.Count == 0, ViolationMessage.Describe("Extension blocks in an assembly whose public surface is pinned", blocks));
	}

	#endregion

	#region Protocol references of the layers

	/// <summary>
	/// Verifies that the step layers and the activity layers are recognized by name alone, the built-in ones, those of a pack and those of a protocol pack, and nothing else: not the contracts or bodies of a pack, a test project, a
	/// project of another product, a layer of the wrong engine or a name in another case.
	/// </summary>
	[Fact]
	public void IsEngineLayer_ShouldRecognizeEveryStepLayerAndActivityLayerByName()
	{
		// Arrange
		string[] layers = ["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Governance.Workflow.Steps", "NetTiller.Governance.DTFx.Activities", "NetTiller.Sample.Workflow.Steps", "NetTiller.Protocol.Ssh.Workflow.Steps", "NetTiller.Protocol.Ssh.DTFx.Activities"];
		string[] others =
		[
			"NetTiller.Workflow", "NetTiller.Workflow.Abstractions", "NetTiller.Governance.Workflow", "NetTiller.Governance.Workflow.Steps.Tests", "NetTiller.Core", "NetTiller.Protocol.Ssh", "ServiceNow.Workflow.Steps", "Workflow.Steps",
			"NetTiller.Workflow.Activities", "NetTiller.DTFx.Steps", "nettiller.workflow.steps", "NetTiller.Workflow.steps", "Acme.NetTiller.Workflow.Steps",
		];

		// Act
		string[] missed = [.. layers.Where(static name => !EngineSeamRules.IsEngineLayer(name))];
		string[] wrong = [.. others.Where(static name => EngineSeamRules.IsEngineLayer(name))];

		// Assert
		Assert.Empty(missed);
		Assert.Empty(wrong);
	}

	/// <summary>
	/// Verifies the protocol rule on synthetic graphs: a layer that references a protocol package, a layer that reaches one through the profiles package, the core of a pack or a shared build file, and the layer of a protocol pack
	/// that reaches a protocol package other than its own are all reported; the layer of a protocol pack that reaches its own package, a layer that reaches no protocol package, and a project that is no layer are not.
	/// </summary>
	[Fact]
	public void FindProtocolReaches_ShouldFlagEveryProtocolPackageThatALayerReachesExceptThePairedOne()
	{
		// Arrange
		ProjectNode ssh = Layer("NetTiller.Protocol.Ssh", "NetTiller.Core");
		ProjectNode telnet = Layer("NetTiller.Protocol.Telnet", "NetTiller.Core");
		ProjectNode viaProfiles = Layer("NetTiller.Profiles", "NetTiller.Protocol.Telnet");
		ProjectNode core = Layer("NetTiller.Core");
		ProjectNode packCore = Layer("NetTiller.Acme", "NetTiller.Protocol.Ssh");
		ProjectNode clean = Layer("NetTiller.Governance.Workflow.Steps", "NetTiller.Governance", "NetTiller.Core", "Workflow");
		ProjectNode governance = Layer("NetTiller.Governance", "NetTiller.Core");
		ProjectNode direct = Layer("NetTiller.Dirty.Workflow.Steps", "NetTiller.Protocol.Ssh");
		ProjectNode facade = Layer("NetTiller.Workflow.Steps", "NetTiller.Core", "NetTiller.Profiles");
		ProjectNode viaPack = Layer("NetTiller.Acme.DTFx.Activities", "NetTiller.Acme");
		ProjectNode paired = Layer("NetTiller.Protocol.Ssh.Workflow.Steps", "NetTiller.Protocol.Ssh");
		ProjectNode pairedAndOther = Layer("NetTiller.Protocol.Ssh.DTFx.Activities", "NetTiller.Protocol.Ssh", "NetTiller.Protocol.Telnet");
		ProjectNode body = Layer("NetTiller.Workflow", "NetTiller.Protocol.Ssh");
		ProjectNode injected = Layer("NetTiller.Plain.Workflow.Steps", "NetTiller.Core");
		ProjectReferenceGraph graph = GraphOf(ssh, telnet, viaProfiles, core, packCore, clean, governance, direct, facade, viaPack, paired, pairedAndOther, body, injected);
		CentralReferences central = CentralReferences.Unconditional(["NetTiller.Protocol.Telnet"], []);

		// Act
		List<string> flagged = EngineSeamRules.FindProtocolReaches(graph, graph.Projects, CentralReferences.None);
		List<string> injectedFlag = EngineSeamRules.FindProtocolReaches(graph, [injected], central);
		List<string> quiet = EngineSeamRules.FindProtocolReaches(graph, [clean, paired], CentralReferences.None);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Acme.DTFx.Activities reaches NetTiller.Protocol.Ssh",
				"NetTiller.Dirty.Workflow.Steps reaches NetTiller.Protocol.Ssh",
				"NetTiller.Protocol.Ssh.DTFx.Activities reaches NetTiller.Protocol.Telnet",
				"NetTiller.Workflow.Steps reaches NetTiller.Protocol.Telnet",
			],
			flagged);
		Assert.Equal(["NetTiller.Plain.Workflow.Steps reaches NetTiller.Protocol.Telnet"], injectedFlag);
		Assert.Empty(quiet);
	}

	/// <summary>
	/// Verifies the order of the lines for one layer that reaches two protocol packages that it lists in reverse order (and for two layers, in the order of the roots): the packages come in ordinal order, whatever the order of the
	/// references, so that a failure message is the same on every machine.
	/// </summary>
	[Fact]
	public void FindProtocolReaches_OnLayersThatReachSeveralPackages_ListsThePackagesInOrdinalOrder()
	{
		// Arrange
		ProjectNode ssh = Layer("NetTiller.Protocol.Ssh", "NetTiller.Core");
		ProjectNode telnet = Layer("NetTiller.Protocol.Telnet", "NetTiller.Core");
		ProjectNode both = Layer("NetTiller.Both.Workflow.Steps", "NetTiller.Protocol.Telnet", "NetTiller.Protocol.Ssh");
		ProjectNode viaPack = Layer("NetTiller.Zeta.DTFx.Activities", "NetTiller.Pack");
		ProjectNode pack = Layer("NetTiller.Pack", "NetTiller.Protocol.Telnet", "NetTiller.Protocol.Ssh");
		ProjectReferenceGraph graph = GraphOf(ssh, telnet, both, viaPack, pack);

		// Act
		List<string> flagged = EngineSeamRules.FindProtocolReaches(graph, [viaPack, both], CentralReferences.None);

		// Assert
		Assert.Equal(
			[
				"NetTiller.Zeta.DTFx.Activities reaches NetTiller.Protocol.Ssh",
				"NetTiller.Zeta.DTFx.Activities reaches NetTiller.Protocol.Telnet",
				"NetTiller.Both.Workflow.Steps reaches NetTiller.Protocol.Ssh",
				"NetTiller.Both.Workflow.Steps reaches NetTiller.Protocol.Telnet",
			],
			flagged);
	}

	/// <summary>
	/// Verifies, on the tree, that no step layer or activity layer reaches a protocol package, through a project reference or a shared build file, except the one of its own pack: the built-in layers and the sample satellites
	/// (which sit outside the graph of <c>src</c> and are added to it here with the sample core they build on) must all be found, or the rule would pass on an empty set.
	/// </summary>
	[Fact]
	public void EngineLayers_OnTheTree_ShouldReachNoProtocolPackage()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		ProjectNode[] samples =
		[
			.. RepositoryFiles.Enumerate(root, "samples")
				.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(path).StartsWith("NetTiller.Sample", StringComparison.Ordinal))
				.Select(path => NetTillerStandaloneRules.LoadProjectNode(root, path)),
		];
		ProjectReferenceGraph graph = ProjectReferenceGraph.Create(root, [.. ProjectReferenceGraph.Instance.Projects, .. samples]);
		ProjectNode[] roots = [.. graph.Projects.Where(static project => EngineSeamRules.IsEngineLayer(project.Name))];
		CentralReferences central = NetTillerStandaloneRules.LoadCentralReferences(root, roots.Select(project => Path.Combine(root, project.RelativePath)));

		// Act
		List<string> violations = EngineSeamRules.FindProtocolReaches(graph, roots, central);

		// Assert
		string[] names = [.. roots.Select(static project => project.Name)];
		Assert.All(["NetTiller.Workflow.Steps", "NetTiller.DTFx.Activities", "NetTiller.Sample.Workflow.Steps", "NetTiller.Sample.DTFx.Activities"], name => Assert.Contains(name, names));
		Assert.NotNull(graph.Find("NetTiller.Sample"));
		Assert.NotNull(graph.Find("NetTiller.Protocol.Ssh"));
		Assert.NotNull(graph.Find("NetTiller.Protocol.Telnet"));
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Step layers and activity layers that reach a protocol package", violations));
	}

	#endregion

	private static IReadOnlyList<CSharpSourceFile> Sources(string root, string projectFolder) =>
	[
		.. RepositoryFiles.Enumerate(root, projectFolder)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];

	private static ProjectEdge Foundation(string name) => new(name, $"/synthetic/src/foundation/{name}/{name}.csproj");

	private static ProjectEdge At(string name, string folder) => new(name, $"/synthetic/{folder}/{name}/{name}.csproj");

	private static ProjectNode WithEdges(ProjectNode node, params IEnumerable<ProjectEdge> edges) => node with { References = [.. node.References, .. edges] };

	private static ProjectNode Layer(string name, params IEnumerable<string> references) =>
		new(
			name,
			$"src/nettiller/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static ProjectReferenceGraph GraphOf(params IEnumerable<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", [.. nodes]);

	private static void Write(DirectoryInfo root, string relativePath, string grant)
	{
		string file = Path.Combine(root.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		File.WriteAllText(file, $"<Project><ItemGroup><InternalsVisibleTo Include=\"{grant}\" /></ItemGroup></Project>");
	}
}
