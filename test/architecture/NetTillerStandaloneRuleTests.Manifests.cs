// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class NetTillerStandaloneRuleTests
{
	/// <summary>
	/// Verifies that the manifest reader expands semicolon-separated <c>Include</c> lists, reads <c>FrameworkReference</c>
	/// and <c>GlobalPackageReference</c> items and the <c>Sdk</c> attribute, and ignores <c>Update</c> and <c>PackageVersion</c>
	/// entries, which add no reference.
	/// </summary>
	[Fact]
	public void ParseManifest_ShouldReadEveryKindOfReference()
	{
		// Arrange
		XDocument document = XDocument.Parse(
			"""
			<Project Sdk="Microsoft.NET.Sdk.Web">
				<ItemGroup>
					<PackageReference Include="A.One;A.Two" />
					<PackageReference Include="B" Version="1" />
					<PackageReference Update="Ignored" />
					<GlobalPackageReference Include="C" />
					<PackageVersion Include="AlsoIgnored" Version="1" />
					<FrameworkReference Include="Microsoft.AspNetCore.App" />
				</ItemGroup>
			</Project>
			""");

		// Act
		ProjectManifest manifest = NetTillerStandaloneRules.ParseManifest(document);

		// Assert
		Assert.Equal(["A.One", "A.Two", "B", "C"], manifest.PackageReferences);
		Assert.Equal(["Microsoft.AspNetCore.App"], manifest.FrameworkReferences);
		Assert.Equal("Microsoft.NET.Sdk.Web", manifest.Sdk);
	}

	/// <summary>
	/// Negative control for the disk readers: a workflow-engine package declared only in a project's <c>build/Project.props</c>,
	/// which reaches every consumer through <c>Directory.Build.targets</c>, is found by <see cref="NetTillerStandaloneRules.LoadManifest"/>.
	/// </summary>
	[Fact]
	public void LoadManifest_ShouldIncludePackagesDeclaredInProjectLocalBuildProps()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), "nt-standalone-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(directory, "build"));

		try
		{
			string projectFile = Path.Combine(directory, "NetTiller.csproj");
			File.WriteAllText(projectFile, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><PackageReference Include=\"SSH.NET\" /></ItemGroup></Project>");
			File.WriteAllText(Path.Combine(directory, "build", "Project.props"), "<Project><ItemGroup><PackageReference Include=\"GoldBull.Workflow\" /></ItemGroup></Project>");
			File.WriteAllText(Path.Combine(directory, "build", "Project.targets"), "<Project><ItemGroup><PackageReference Include=\"Microsoft.AspNetCore.App.Ref\" /></ItemGroup></Project>");

			// Act
			ProjectManifest manifest = NetTillerStandaloneRules.LoadManifest(projectFile);

			// Assert
			Assert.Contains("SSH.NET", manifest.PackageReferences);
			Assert.Contains("GoldBull.Workflow", manifest.PackageReferences);
			Assert.Contains(manifest.PackageReferences, NetTillerStandaloneRules.IsForbiddenPackage);
			Assert.Contains(manifest.PackageReferences, NetTillerStandaloneRules.IsWebHostPackage);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	/// <summary>
	/// Verifies that, with nothing injected, the rules' closure is exactly the one <see cref="ProjectReferenceGraph.TransitiveDependenciesOf"/>
	/// computes for the same declared references, so the rules and the existing product-architecture tests agree on what a project reaches.
	/// </summary>
	[Fact]
	public void ClosureOf_WithoutInjections_ShouldMatchTheGraphsOwnTransitiveWalk()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations =
		[
			.. graph.Projects
				.Where(project => !NamesOf(NetTillerStandaloneRules.ClosureOf(graph, project, CentralReferences.None))
					.SetEquals(graph.TransitiveDependenciesOf(project).Select(static dependency => dependency.Name)))
				.Select(static project => project.Name)
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Projects whose closure differs from ProjectReferenceGraph", violations));
	}

	/// <summary>
	/// Negative control for rule (a): an injected project that itself references a forbidden project is flagged for a
	/// project the condition selects by name, and left alone for a project it does not select.
	/// </summary>
	[Fact]
	public void ForbiddenProjectRule_ShouldHonourTheConditionOfAnInjection()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"), Node("Apps.Cli.Tool"), Node("NetTiller.Cli", "Workflow.Bad"), Node("Workflow.Bad"));
		CentralReferences central = new([new CentralItem(true, "NetTiller.Cli", ["$(MSBuildProjectName.StartsWith('Apps.Cli.'))"])]);

		// Act
		List<string> forNetTiller = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("NetTiller.Core")!], central);
		List<string> forCliApp = NetTillerStandaloneRules.FindForbiddenProjectReferences(graph, [graph.Find("Apps.Cli.Tool")!], central);

		// Assert
		Assert.Empty(forNetTiller);
		Assert.Equal(["Apps.Cli.Tool reaches Workflow.Bad"], forCliApp);
	}

	/// <summary>
	/// Negative control for rule (b): a package injected under a condition the evaluator cannot decide is treated as
	/// applying, so an unfamiliar condition can never hide a workflow-engine package.
	/// </summary>
	[Fact]
	public void ForbiddenPackageRule_ShouldTreatAnUndecidableInjectionConditionAsApplying()
	{
		// Arrange
		ProjectReferenceGraph graph = GraphOf(Node("NetTiller.Core"));
		CentralReferences central = new(
		[
			new CentralItem(false, "GoldBull.Workflow", ["'$(SomeFutureFlag)' == 'true'"]),
			new CentralItem(false, "GoldBull.Workflow.Abstractions", ["$(MSBuildProjectName.StartsWith('Workflow.'))"]),
		]);

		// Act
		List<string> violations = NetTillerStandaloneRules.FindForbiddenPackageReferences(graph, [graph.Find("NetTiller.Core")!], central, new Dictionary<string, ProjectManifest>());

		// Assert
		Assert.Equal(["NetTiller.Core gets package GoldBull.Workflow injected by the shared build files"], violations);
	}

	/// <summary>
	/// Verifies the condition evaluator against every kind of condition the shared build files actually use, plus the
	/// unknown and unparsable cases that must resolve to "applies".
	/// </summary>
	/// <param name="condition">The MSBuild condition.</param>
	/// <param name="projectName">The project name.</param>
	/// <param name="expected">Whether the item is expected to apply.</param>
	[Theory]
	[InlineData(null, "NetTiller.Core", true)]
	[InlineData(" '$(MSBuildProjectName)' != 'CodeTools' ", "NetTiller.Core", true)]
	[InlineData(" '$(MSBuildProjectName)' != 'CodeTools' ", "CodeTools", false)]
	[InlineData(" '$(MSBuildProjectName)' != 'Utils' And '$(MSBuildProjectName)' != 'CodeTools' ", "Utils", false)]
	[InlineData(" '$(MSBuildProjectName)' != 'Utils' And '$(MSBuildProjectName)' != 'CodeTools' ", "NetTiller.Core", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Apps.Cli.')) ", "NetTiller.Core", false)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Apps.Cli.')) ", "Apps.Cli.Tool", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Workflow.')) And $(MSBuildProjectName.EndsWith('.PostgreSQL')) ", "Workflow.Store.PostgreSQL", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Workflow.')) And $(MSBuildProjectName.EndsWith('.PostgreSQL')) ", "NetTiller.Core", false)]
	[InlineData(" '$(MSBuildProjectName)' == 'Workflow' Or ( $(MSBuildProjectName.StartsWith('Workflow.')) And !$(MSBuildProjectName.StartsWith('Workflow.Steps.')) And !$(MSBuildProjectName.EndsWith('.Abstractions')) ) ", "Workflow", true)]
	[InlineData(" '$(MSBuildProjectName)' == 'Workflow' Or ( $(MSBuildProjectName.StartsWith('Workflow.')) And !$(MSBuildProjectName.StartsWith('Workflow.Steps.')) And !$(MSBuildProjectName.EndsWith('.Abstractions')) ) ", "Workflow.Steps.Ssh", false)]
	[InlineData(" '$(MSBuildProjectName)' == 'Workflow' Or ( $(MSBuildProjectName.StartsWith('Workflow.')) And !$(MSBuildProjectName.StartsWith('Workflow.Steps.')) And !$(MSBuildProjectName.EndsWith('.Abstractions')) ) ", "NetTiller.Core", false)]
	[InlineData(" '$(IsPackable)' == 'true' ", "NetTiller.Core", true)]
	[InlineData(" '$(OutputType)' == 'Exe' And $(MSBuildProjectName.StartsWith('Apps.')) ", "NetTiller.Core", false)]
	[InlineData(" '$(OutputType)' == 'Exe' Or $(MSBuildProjectName.StartsWith('NetTiller')) ", "NetTiller.Core", true)]
	[InlineData(" Exists('build/Project.props') ", "NetTiller.Core", true)]
	[InlineData(" $(Configuration.StartsWith('Debug')) ", "NetTiller.Core", true)]
	[InlineData(" $(MSBuildProjectName.StartsWith('Apps.') ", "NetTiller.Core", true)]
	[InlineData(" totally not msbuild ", "NetTiller.Core", true)]
	public void ConditionEvaluator_ShouldDecideByProjectNameAndTreatEverythingElseAsApplying(string? condition, string projectName, bool expected)
	{
		// Arrange & Act
		bool applies = MSBuildConditionEvaluator.AppliesTo(condition, projectName);

		// Assert
		Assert.Equal(expected, applies);
	}

	/// <summary>
	/// Verifies that the shared-build-file reader keeps the conditions of an item and of its enclosing groups, expands
	/// <c>$(SolutionDir)</c>-rooted project paths to project names, and reads <c>GlobalPackageReference</c> items.
	/// </summary>
	[Fact]
	public void CentralItemsOf_ShouldCaptureConditionsProjectNamesAndGlobalPackages()
	{
		// Arrange
		XDocument document = XDocument.Parse(
			"""
			<Project>
				<ItemGroup Condition=" $(MSBuildProjectName.StartsWith('Workflow.')) ">
					<PackageReference Include="Microsoft.Extensions.Options" />
					<ProjectReference Include="$(SolutionDir)src\foundation\Telemetry\Telemetry.csproj" Condition=" '$(A)' == 'b' " />
				</ItemGroup>
				<ItemGroup>
					<GlobalPackageReference Include="Some.Analyzer" />
				</ItemGroup>
			</Project>
			""");

		// Act
		List<CentralItem> items = [.. NetTillerStandaloneRules.CentralItemsOf(document)];

		// Assert
		Assert.Equal(3, items.Count);
		Assert.False(items[0].IsProject);
		Assert.Equal("Microsoft.Extensions.Options", items[0].Include);
		Assert.Equal(["$(MSBuildProjectName.StartsWith('Workflow.'))"], items[0].Conditions);
		Assert.True(items[1].IsProject);
		Assert.Equal("Telemetry", items[1].Include);
		Assert.Equal(["$(MSBuildProjectName.StartsWith('Workflow.'))", "'$(A)' == 'b'"], items[1].Conditions);
		Assert.Equal("Some.Analyzer", items[2].Include);
		Assert.Empty(items[2].Conditions);
	}
}
