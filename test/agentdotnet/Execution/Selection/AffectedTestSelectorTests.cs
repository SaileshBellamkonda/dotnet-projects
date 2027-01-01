// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Selection;

/// <summary>
/// Tests for <see cref="AffectedTestSelector"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AffectedTestSelectorTests : IDisposable
{
	private const string TEST_PROJECT = "<TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject>";

	// Lib <- App <- Tests, and OtherTests -> Other; Lib and Other link one shared file.
	private readonly SampleSolution _sample = new();

	public AffectedTestSelectorTests()
	{
		_sample.WriteProject("Tests", SampleSolution.Reference("App"), TEST_PROJECT);
		_sample.WriteProject("OtherTests", SampleSolution.Reference("Other"), TEST_PROJECT);
		_sample.Write("class OtherTestsType { }", "OtherTests", "Code.cs");
		_sample.WriteSolution("Lib", "App", "Tests", "Other", "OtherTests");
	}

	public void Dispose() => _sample.Dispose();

	[Fact]
	public async Task SelectAsync_FileOfALibrary_SelectsTheTestProjectThatReachesItWithTheChain()
	{
		SelectionResult result = await SelectAsync(_sample.File("Lib", "Code.cs"));

		Assert.False(result.SelectedAll);
		SelectedProject project = Assert.Single(result.Projects);
		Assert.Equal(_sample.Project("Tests"), project.ProjectPath);
		Assert.Equal(SelectionReason.ReferencesChangedProject, project.Reason);
		Assert.Equal("Lib/Code.cs changed in Lib/Lib.csproj: Lib/Lib.csproj -> App/App.csproj -> Tests/Tests.csproj", project.Detail);
	}

	[Fact]
	public async Task SelectAsync_FileOfATestProject_SelectsItAsChanged()
	{
		SelectionResult result = await SelectAsync(_sample.File("Tests", "Code.cs"), _sample.File("Lib", "Code.cs"));

		SelectedProject project = Assert.Single(result.Projects);
		Assert.Equal(SelectionReason.ProjectChanged, project.Reason);
		Assert.Equal("Tests/Code.cs changed in Tests/Tests.csproj", project.Detail);
	}

	[Fact]
	public async Task SelectAsync_LinkedFile_SelectsTheTestsOfEveryOwnerInOrder()
	{
		SelectionResult result = await SelectAsync(_sample.File("Shared", "Shared.cs"));

		Assert.Equal([_sample.Project("OtherTests"), _sample.Project("Tests")], result.Projects.Select(static project => project.ProjectPath));
	}

	[Fact]
	public async Task SelectAsync_DeletedLinkedFile_SelectsTheFolderProjectAndTheLinkingOne()
	{
		_sample.WriteProject("Other", """<ItemGroup><Compile Include="../Lib/Extra.cs" /></ItemGroup>""");

		SelectionResult result = await SelectAsync(_sample.File("Lib", "Extra.cs"));

		Assert.Equal([_sample.Project("OtherTests"), _sample.Project("Tests")], result.Projects.Select(static project => project.ProjectPath));
	}

	[Fact]
	public async Task SelectAsync_DeletedFileThatAGlobLinked_SelectsOnlyTheLinkingTests()
	{
		_sample.WriteProject("Other", """<ItemGroup><Compile Include="../Shared/*.cs" /></ItemGroup>""");

		SelectionResult result = await SelectAsync(_sample.File("Shared", "Gone.cs"));

		Assert.False(result.SelectedAll);
		Assert.Equal(_sample.Project("OtherTests"), Assert.Single(result.Projects).ProjectPath);
	}

	[Fact]
	public async Task SelectAsync_DeletedIrrelevantFileThatAGlobEmbedded_SelectsTheTestsOfTheEmbeddingProject()
	{
		_sample.WriteProject("Other", """<ItemGroup><EmbeddedResource Include="../Shared/*.md" /></ItemGroup>""");

		SelectionResult result = await SelectAsync(_sample.File("Shared", "gone.md"));

		Assert.Equal(_sample.Project("OtherTests"), Assert.Single(result.Projects).ProjectPath);
	}

	[Fact]
	public async Task SelectAsync_FileNameWithALineBreak_StaysOnOneLine()
	{
		SelectionResult result = await SelectAsync(_sample.File("a\nclean.txt"));

		Assert.True(result.SelectedAll);
		Assert.DoesNotContain('\n', result.SelectedAllReason!);
	}

	[Fact]
	public async Task SelectAsync_NothingChanged_SelectsNothing()
	{
		SelectionResult result = await SelectAsync();

		Assert.False(result.SelectedAll);
		Assert.Empty(result.Projects);
	}

	[Fact]
	public async Task SelectAsync_FileInNoProject_SelectsEveryTestProject()
	{
		_sample.Write("notes", "notes.txt");

		SelectionResult result = await SelectAsync(_sample.File("notes.txt"));

		AssertAll(result, SelectionReason.UnownedFile, "OtherTests", "Tests");
		Assert.Contains("notes.txt", result.SelectedAllReason, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SelectAsync_ProjectThatCannotBeLoaded_SelectsItAndEveryTestProject()
	{
		_sample.Write("<Project", "Other", "Other.csproj");

		SelectionResult result = await SelectAsync(_sample.File("Lib", "Code.cs"));

		AssertAll(result, SelectionReason.IncompleteProjectMap, "Other", "OtherTests", "Tests");
		Assert.Contains("Other/Other.csproj", result.SelectedAllReason, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SelectAsync_ProjectThatIsNotRestored_SelectsItAndEveryTestProject()
	{
		_sample.WriteProject("Other", """<ItemGroup><PackageReference Include="No.Such.Package" Version="1.0.0" /></ItemGroup>""");

		SelectionResult result = await SelectAsync(_sample.File("Lib", "Code.cs"));

		AssertAll(result, SelectionReason.IncompleteProjectMap, "Other", "OtherTests", "Tests");
		Assert.Contains("restored", result.SelectedAllReason, StringComparison.Ordinal);
	}

	[Fact]
	public async Task SelectAsync_NoSolution_ReportsThatEverythingWouldBeSelected()
	{
		SelectionResult result = await new AffectedTestSelector("Missing.slnx").SelectAsync(
			new ChangeSet(_sample.Root, [_sample.File("Lib", "Code.cs")]),
			TestContext.Current.CancellationToken);

		Assert.True(result.SelectedAll);
		Assert.Empty(result.Projects);
	}

	private Task<SelectionResult> SelectAsync(params string[] changed)
		=> new AffectedTestSelector(_sample.Solution).SelectAsync(new ChangeSet(_sample.Root, changed), TestContext.Current.CancellationToken);

	private void AssertAll(SelectionResult result, SelectionReason reason, params string[] names)
	{
		Assert.True(result.SelectedAll);
		// The order of full paths depends on the separator of the platform.
		Assert.Equal(names.Select(_sample.Project).Order(StringComparer.Ordinal), result.Projects.Select(static project => project.ProjectPath));
		Assert.All(result.Projects, project => Assert.Equal(reason, project.Reason));
	}
}
