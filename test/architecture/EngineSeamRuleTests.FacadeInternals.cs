// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class EngineSeamRuleTests
{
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
}
