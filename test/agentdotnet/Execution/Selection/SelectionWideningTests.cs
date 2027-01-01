// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Selection;

/// <summary>
/// Tests for the rules of <see cref="AffectedTestSelector"/> that go beyond the project references.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SelectionWideningTests : IDisposable
{
	private const string TEST_PROJECT = "<TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject>";

	// Lib <- App <- Tests, and OtherTests -> Other.
	private readonly SampleSolution _sample = new();

	public SelectionWideningTests()
	{
		_sample.WriteProject("Tests", SampleSolution.Reference("App"), TEST_PROJECT);
		_sample.WriteProject("OtherTests", SampleSolution.Reference("Other"), TEST_PROJECT);
		_sample.Write("class OtherTestsType { }", "OtherTests", "Code.cs");
		_sample.WriteSolution("Lib", "App", "Tests", "Other", "OtherTests");
	}

	public void Dispose() => _sample.Dispose();

	[Theory]
	[InlineData("Directory.Build.props")]
	[InlineData("Directory.Packages.props")]
	[InlineData("Directory.Build.targets")]
	[InlineData("global.json")]
	[InlineData(".editorconfig")]
	public async Task SelectAsync_BuildWideFile_SelectsEveryTestProject(string name)
	{
		SelectionResult result = await SelectAsync(_sample.File(name));

		Assert.True(result.SelectedAll);
		Assert.Equal(2, result.Projects.Count);
		Assert.All(result.Projects, static project => Assert.Equal(SelectionReason.BuildWideFile, project.Reason));
	}

	[Theory]
	[InlineData("README.md")]
	[InlineData(".github/workflows/ci.yml")]
	[InlineData(".vscode/launch.json")]
	[InlineData("Lib/.gitignore")]
	[InlineData(".gitattributes")]
	public async Task SelectAsync_IrrelevantFile_SelectsNothing(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		_sample.Write("text", name.Split('/'));

		SelectionResult result = await SelectAsync(_sample.File(name.Split('/')));

		Assert.False(result.SelectedAll);
		Assert.Empty(result.Projects);
	}

	[Fact]
	public async Task SelectAsync_ConfiguredGlobs_ReplaceTheDefaults()
	{
		_sample.Write("notes", "notes.txt");
		ExecutionSettings settings = new() { IrrelevantFiles = ["**/*.txt"] };

		SelectionResult text = await SelectAsync(settings, _sample.File("notes.txt"));
		SelectionResult markdown = await SelectAsync(settings, _sample.File("README.md"));

		Assert.Empty(text.Projects);
		Assert.True(markdown.SelectedAll);
	}

	[Theory]
	[InlineData("", 0)]
	[InlineData("<CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>", 1)]
	public async Task SelectAsync_MarkdownOfAProject_CountsOnlyWhenTheBuildUsesIt(string metadata, int selected)
	{
		_sample.Write("data", "Lib", "data.md");
		_sample.WriteProject("Lib", $"""<ItemGroup><None Update="data.md">{metadata}</None></ItemGroup>""");

		SelectionResult result = await SelectAsync(_sample.File("Lib", "data.md"));

		Assert.Equal(selected, result.Projects.Count);
	}

	[Theory]
	[InlineData("data/input.md", true)]
	[InlineData("data/gone.md", false)]
	public async Task SelectAsync_DeclaredInput_SelectsTheDeclaringProject(string name, bool exists)
	{
		ArgumentNullException.ThrowIfNull(name);
		_sample.WriteProject(
			"Tests",
			SampleSolution.Reference("App") + """<ItemGroup><AgentDotNetInput Include="../data/**/*.md" /></ItemGroup>""",
			TEST_PROJECT);
		if (exists)
		{
			_sample.Write("text", name.Split('/'));
		}

		SelectionResult result = await SelectAsync(_sample.File(name.Split('/')));

		SelectedProject project = Assert.Single(result.Projects);
		Assert.Equal(_sample.Project("Tests"), project.ProjectPath);
		Assert.Equal(SelectionReason.DeclaredInput, project.Reason);
		Assert.Equal($"{name} is an input of Tests/Tests.csproj", project.Detail);
	}

	[Fact]
	public async Task SelectAsync_InputDeclaredByAReferencedProject_SelectsItsTestProjects()
	{
		_sample.WriteProject(
			"App",
			SampleSolution.Reference("Lib") + """<ItemGroup><AgentDotNetInput Include="../data/input.md" /></ItemGroup>""");
		_sample.Write("text", "data", "input.md");

		SelectionResult result = await SelectAsync(_sample.File("data", "input.md"));

		Assert.Equal(_sample.Project("Tests"), Assert.Single(result.Projects).ProjectPath);
	}

	[Fact]
	public async Task SelectAsync_DeclaredInput_NeverNarrowsTheSelection()
	{
		_sample.WriteProject(
			"OtherTests",
			SampleSolution.Reference("Other") + """<ItemGroup><AgentDotNetInput Include="../Lib/Code.cs" /></ItemGroup>""",
			TEST_PROJECT);

		SelectionResult result = await SelectAsync(_sample.File("Lib", "Code.cs"));

		Assert.Equal(
			new[] { _sample.Project("OtherTests"), _sample.Project("Tests") }.Order(StringComparer.Ordinal),
			result.Projects.Select(static project => project.ProjectPath));
	}

	[Fact]
	public async Task SelectAsync_AlwaysRun_SelectsTheProjectForAnyChange()
	{
		_sample.WriteProject("OtherTests", string.Empty, TEST_PROJECT + "<AgentDotNetAlwaysRun>true</AgentDotNetAlwaysRun>");

		SelectionResult changed = await SelectAsync(_sample.File("README.md"));
		SelectionResult unchanged = await SelectAsync();

		SelectedProject project = Assert.Single(changed.Projects);
		Assert.Equal(_sample.Project("OtherTests"), project.ProjectPath);
		Assert.Equal(SelectionReason.AlwaysRun, project.Reason);
		Assert.Empty(unchanged.Projects);
	}

	private Task<SelectionResult> SelectAsync(params string[] changed) => SelectAsync(null, changed);

	private Task<SelectionResult> SelectAsync(ExecutionSettings? settings, params string[] changed)
		=> new AffectedTestSelector(_sample.Solution, settings).SelectAsync(new ChangeSet(_sample.Root, changed), TestContext.Current.CancellationToken);
}
