// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Tests for <see cref="ProjectMap"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProjectMapTests : IDisposable
{
	private readonly SampleSolution _sample = new();

	public void Dispose() => _sample.Dispose();

	[Fact]
	public void Analyze_SourceFile_AffectsTheOwnerAndItsTransitiveDependants()
	{
		string changed = _sample.File("Lib", "Code.cs");

		AffectedProjects result = Analyze(new ChangedFile(changed, ChangeKind.Modified));

		Assert.True(result.IsComplete);
		Assert.Equal(Projects("App", "Lib", "Tests"), Paths(result));
		Assert.Equal(Projects("Lib"), Owners(result));
		Assert.All(result.Projects, project => Assert.Equal([changed], project.ChangedFiles));
		Assert.Empty(result.UnownedFiles);
	}

	[Fact]
	public void Analyze_LinkedFile_HasEveryOwner()
	{
		AffectedProjects result = Analyze(new ChangedFile(_sample.File("Shared", "Shared.cs"), ChangeKind.Modified));

		Assert.Equal(Projects("Lib", "Other"), Owners(result));
		Assert.Equal(Projects("App", "Lib", "Other", "Tests"), Paths(result));
	}

	[Fact]
	public void Analyze_ImportedFile_IsOwnedByEveryProjectThatImportsIt()
	{
		AffectedProjects result = Analyze(new ChangedFile(_sample.File("Directory.Build.props"), ChangeKind.Modified));

		Assert.Equal(Projects("App", "Lib", "Other", "Tests"), Owners(result));
	}

	[Fact]
	public void Analyze_FileNoProjectNames_IsUnowned()
	{
		string readme = _sample.File("README.md");
		string deleted = _sample.File("gone.txt");

		AffectedProjects result = Analyze(new ChangedFile(readme, ChangeKind.Modified), new ChangedFile(deleted, ChangeKind.Deleted));

		Assert.Empty(result.Projects);
		Assert.Equal([readme, deleted], result.UnownedFiles);
	}

	[Fact]
	public void Analyze_DeletedFile_GoesToTheNearestProjectFolder()
	{
		AffectedProjects result = Analyze(new ChangedFile(_sample.File("App", "Old", "Gone.cs"), ChangeKind.Deleted));

		Assert.Equal(Projects("App"), Owners(result));
		Assert.Equal(Projects("App", "Tests"), Paths(result));
	}

	[Fact]
	public void Analyze_DeletedFileThatAGlobLinked_HasTheLinkingProjects()
	{
		_sample.WriteProject("Other", """<ItemGroup><Compile Include="../Shared/*.cs" /></ItemGroup>""");
		string gone = _sample.File("Shared", "Gone.cs");

		AffectedProjects result = Analyze(new ChangedFile(gone, ChangeKind.Deleted));

		Assert.Equal(Projects("Other"), Owners(result));
		Assert.Empty(result.UnownedFiles);
	}

	[Fact]
	public void Analyze_DeletedFileInAProjectFolderThatAGlobLinked_HasBoth()
	{
		_sample.WriteProject("Other", """<ItemGroup><Compile Include="../Lib/*.cs" /></ItemGroup>""");

		AffectedProjects result = Analyze(new ChangedFile(_sample.File("Lib", "Gone.cs"), ChangeKind.Deleted));

		Assert.Equal(Projects("Lib", "Other"), Owners(result));
	}

	[Fact]
	public void Analyze_DeclaredInput_BelongsToTheDeclaringProject()
	{
		_sample.WriteProject("Other", """<ItemGroup><AgentDotNetInput Include="../database/**/*" /></ItemGroup>""");
		_sample.Write("select 1;", "database", "query.sql");

		AffectedProjects result = Analyze(new ChangedFile(_sample.File("database", "query.sql"), ChangeKind.Modified));

		Assert.Equal(Projects("Other"), Owners(result));
		Assert.Empty(result.UnownedFiles);
	}

	[Theory]
	[InlineData("Protobuf")]
	[InlineData("UpToDateCheckInput")]
	[InlineData("ApplicationDefinition")]
	[InlineData("Page")]
	[InlineData("Resource")]
	[InlineData("SplashScreen")]
	public async Task Analyze_GeneratorInputOutsideTheProjectFolders_IsOwnedAndSelectsTests(string itemType)
	{
		_sample.WriteProject("Other", $"""<ItemGroup><{itemType} Include="../inputs/*.md" /></ItemGroup>""", "<TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject>");
		_sample.Write("input", "inputs", "Present.md");
		string present = _sample.File("inputs", "Present.md");
		string gone = _sample.File("inputs", "Gone.md");
		ProjectMap map = ProjectMap.Load(_sample.Solution, _sample.Root, TestContext.Current.CancellationToken);

		AffectedProjects modified = map.Analyze([new ChangedFile(present, ChangeKind.Modified)]);
		AffectedProjects deleted = map.Analyze([new ChangedFile(gone, ChangeKind.Deleted)]);

		Assert.Equal(Projects("Other"), Owners(modified));
		Assert.Empty(modified.UnownedFiles);
		Assert.Equal(Projects("Other"), Owners(deleted));
		Assert.Empty(deleted.UnownedFiles);

		// Markdown is irrelevant by default, which does not apply to an input of a build.
		foreach (string file in (string[])[present, gone])
		{
			SelectionResult selection = await new AffectedTestSelector(_sample.Solution)
				.SelectAsync(new ChangeSet(_sample.Root, [file]), TestContext.Current.CancellationToken);

			Assert.False(selection.SelectedAll);
			Assert.Equal(_sample.Project("Other"), Assert.Single(selection.Projects).ProjectPath);
		}
	}

	[Fact]
	public void Analyze_ChangedFolder_HasTheProjectsThatOwnOrLiveBelowIt()
	{
		_sample.WriteProject("App", """<ItemGroup><Compile Include="../external/Linked.cs" /></ItemGroup>""");
		_sample.Write("class Linked { }", "external", "Linked.cs");
		string empty = _sample.File("Lib", "vendor");
		Directory.CreateDirectory(empty);

		AffectedProjects linked = Analyze(new ChangedFile(_sample.File("external"), ChangeKind.Untracked));
		AffectedProjects living = Analyze(new ChangedFile(_sample.File("Other"), ChangeKind.Untracked));
		AffectedProjects unused = Analyze(new ChangedFile(empty, ChangeKind.Untracked));

		Assert.Equal(Projects("App"), Owners(linked));
		Assert.Equal(Projects("Other"), Owners(living));
		Assert.Empty(unused.Projects);
		Assert.Equal([empty], unused.UnownedFiles);
	}

	[Fact]
	public void Analyze_Rename_CountsBothPaths()
	{
		AffectedProjects result = Analyze(new ChangedFile(_sample.File("Other", "Code.cs"), ChangeKind.Renamed, _sample.File("Tests", "Before.cs")));

		Assert.Equal(Projects("Other", "Tests"), Owners(result));
		Assert.Empty(result.UnownedFiles);
	}

	[Fact]
	public void Load_SolutionFilter_HoldsItsProjectsAndTheirReferences()
	{
		_sample.Write("""{ "solution": { "path": "Sample.slnx", "projects": [ "App\\App.csproj" ] } }""", "Sample.slnf");

		ProjectMap map = ProjectMap.Load(_sample.File("Sample.slnf"), _sample.Root, TestContext.Current.CancellationToken);

		Assert.Equal(Projects("App", "Lib"), map.Projects);
		Assert.True(map.IsComplete);
	}

	[Fact]
	public void Load_ProjectThatDoesNotEvaluate_IsReportedAndStillOwnsItsFiles()
	{
		_sample.Write("<Project", "Broken", "Broken.csproj");
		_sample.WriteSolution("Lib", "Broken");

		AffectedProjects result = Analyze(new ChangedFile(_sample.Project("Broken"), ChangeKind.Modified));

		Assert.False(result.IsComplete);
		ProjectLoadFailure failure = Assert.Single(result.Failures);
		Assert.Equal(_sample.Project("Broken"), failure.ProjectPath);
		Assert.NotEmpty(failure.Message);
		Assert.Equal(Projects("Broken"), Owners(result));
	}

	[Fact]
	public void Load_MultiTargetedProject_IsOneProjectWithTheReferencesOfEveryFramework()
	{
		_sample.WriteProject(
			"Multi",
			"""<ItemGroup Condition="'$(TargetFramework)' == 'netstandard2.0'"><ProjectReference Include="../Other/Other.csproj" /></ItemGroup>""",
			"<TargetFrameworks>net10.0;netstandard2.0</TargetFrameworks>");
		_sample.WriteSolution("Other", "Multi");

		AffectedProjects result = Analyze(new ChangedFile(_sample.File("Other", "Code.cs"), ChangeKind.Modified));

		Assert.Equal(Projects("Multi", "Other"), Paths(result));
	}

	[Fact]
	public void Analyze_AnalyzerOnlyReference_IsADependency()
	{
		_sample.WriteProject("App", SampleSolution.Reference("Lib", """OutputItemType="Analyzer" ReferenceOutputAssembly="false" """));

		AffectedProjects result = Analyze(new ChangedFile(_sample.File("Lib", "Code.cs"), ChangeKind.Modified));

		Assert.Equal(Projects("App", "Lib", "Tests"), Paths(result));
	}

	[Fact]
	public void Load_NoSolutionFile_IsIncomplete()
	{
		ProjectMap map = ProjectMap.Load(_sample.File("Missing.slnx"), _sample.Root, TestContext.Current.CancellationToken);

		Assert.False(map.IsComplete);
		Assert.Empty(map.Projects);
	}

	private AffectedProjects Analyze(params ChangedFile[] changes)
		=> ProjectMap.Load(_sample.Solution, _sample.Root, TestContext.Current.CancellationToken).Analyze(changes);

	private string[] Projects(params string[] names) => [.. names.Select(_sample.Project)];

	private static IEnumerable<string> Paths(AffectedProjects result) => result.Projects.Select(static project => project.ProjectPath);

	private static IEnumerable<string> Owners(AffectedProjects result)
		=> result.Projects.Where(static project => project.IsOwner).Select(static project => project.ProjectPath);
}
