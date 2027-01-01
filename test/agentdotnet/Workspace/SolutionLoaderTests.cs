// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Covers loading solutions and projects and saying which parts are unknown.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SolutionLoaderTests : IDisposable
{
	private const string REFERENCE_LIB = "<ProjectReference Include=\"../Lib/Lib.csproj\" />";

	private readonly TemporarySolution _solution = new();

	private readonly SolutionLoader _loader = new();

	public void Dispose() => _solution.Dispose();

	[Fact]
	public async Task LoadAsync_SoundSolution_HasNoFailures()
	{
		await CreateAppAndLibAsync();
		string path = _solution.AddSolution("App", "Lib");

		using LoadedWorkspace loaded = await _loader.LoadAsync(path, TestContext.Current.CancellationToken);

		Assert.Empty(loaded.Failures);
		Assert.Empty(loaded.UnknownProjects);
		Assert.True(loaded.IsComplete);
		Assert.Equal(["App", "Lib"], loaded.Solution.Projects.Select(static project => project.Name).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task LoadAsync_BrokenProjectFile_NamesTheProject()
	{
		await CreateAppAndLibAsync();
		string broken = _solution.Write("Broken/Broken.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">");
		string path = _solution.AddSolution("App", "Lib", "Broken");

		using LoadedWorkspace loaded = await _loader.LoadAsync(path, TestContext.Current.CancellationToken);

		Assert.False(loaded.IsComplete);
		UnknownProject unknown = Assert.Single(loaded.UnknownProjects.DistinctBy(static project => project.Path));
		Assert.Equal(broken, unknown.Path);
	}

	[Fact]
	public async Task LoadAsync_ProjectOfTheSolutionThatDoesNotExist_NamesTheProject()
	{
		await CreateAppAndLibAsync();
		string path = _solution.AddSolution("App", "Lib", "Gone");

		using LoadedWorkspace loaded = await _loader.LoadAsync(path, TestContext.Current.CancellationToken);

		Assert.False(loaded.IsComplete);
		Assert.Equal(Path.Combine(_solution.Root, "Gone", "Gone.csproj"), Assert.Single(loaded.UnknownProjects).Path);
	}

	[Fact]
	public async Task LoadAsync_AnalyzerProjectNotBuilt_SaysTheUserOfItIsUnknown()
	{
		_solution.AddProject("Gen");
		string app = _solution.AddProject(
			"App",
			"<ProjectReference Include=\"../Gen/Gen.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" />");
		await _solution.RestoreAsync(app, TestContext.Current.CancellationToken).ConfigureAwait(true);
		string path = _solution.AddSolution("App", "Gen");

		using LoadedWorkspace loaded = await _loader.LoadAsync(path, TestContext.Current.CancellationToken);

		Assert.False(loaded.IsComplete);
		UnknownProject unknown = Assert.Single(loaded.UnknownProjects);
		Assert.Equal(app, unknown.Path);
		Assert.Contains("Gen.dll", unknown.Reason, StringComparison.Ordinal);
	}

	[Fact]
	public async Task LoadAsync_Project_LoadsItAndWhatItReferences()
	{
		string app = await CreateAppAndLibAsync();

		using LoadedWorkspace loaded = await _loader.LoadAsync(app, TestContext.Current.CancellationToken);

		Assert.True(loaded.IsComplete);
		Assert.Equal(["App", "Lib"], loaded.Solution.Projects.Select(static project => project.Name).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task LoadAsync_SolutionFilter_ExpectsOnlyTheProjectsItNames()
	{
		await CreateAppAndLibAsync();
		_solution.AddSolution("App", "Lib");
		string path = _solution.Write("Part.slnf", """{"solution":{"path":"All.slnx","projects":["Lib/Lib.csproj"]}}""");

		using LoadedWorkspace loaded = await _loader.LoadAsync(path, TestContext.Current.CancellationToken);

		Assert.True(loaded.IsComplete);
		Assert.Equal("Lib", Assert.Single(loaded.Solution.Projects).Name);
	}

	[Fact]
	public async Task LoadAsync_OtherKindOfFile_Throws()
	{
		string path = _solution.Write("notes.txt", "");

		await Assert.ThrowsAsync<ArgumentException>(() => _loader.LoadAsync(path, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task LoadAsync_MissingFile_Throws()
	{
		string path = Path.Combine(_solution.Root, "Gone.slnx");

		await Assert.ThrowsAsync<FileNotFoundException>(() => _loader.LoadAsync(path, TestContext.Current.CancellationToken));
	}

	private async Task<string> CreateAppAndLibAsync()
	{
		_solution.AddProject("Lib");
		string app = _solution.AddProject("App", REFERENCE_LIB);
		await _solution.RestoreAsync(app, TestContext.Current.CancellationToken).ConfigureAwait(true);
		return app;
	}
}
