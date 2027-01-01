// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Covers keeping the workspace services inside their root.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkspaceRootTests : IDisposable
{
	private const string EMPTY_SOLUTION = "<Solution />";

	private readonly TemporarySolution _solution = new();

	private readonly string _root;

	public WorkspaceRootTests()
	{
		_root = Path.Combine(_solution.Root, "root");
		_solution.Write("root/In.slnx", EMPTY_SOLUTION);
		_solution.Write("outside/All.slnx", EMPTY_SOLUTION);
		_solution.Write("root-other/All.slnx", EMPTY_SOLUTION);
	}

	public void Dispose() => _solution.Dispose();

	[Theory]
	[InlineData("../outside/All.slnx")]
	[InlineData("sub/../../outside/All.slnx")]
	[InlineData("../root-other/All.slnx")]
	[InlineData("../gone.slnx")]
	public async Task LoadAsync_PathThatLeavesTheRoot_IsRefused(string path) => await AssertRefusedAsync(path);

	[Fact]
	public async Task LoadAsync_FullPathOutsideTheRoot_IsRefused() =>
		await AssertRefusedAsync(Path.Combine(_solution.Root, "outside", "All.slnx"));

	[Fact]
	public async Task LoadAsync_LinkThatLeavesTheRoot_IsRefused()
	{
		try
		{
			Directory.CreateSymbolicLink(Path.Combine(_root, "link"), Path.Combine(_solution.Root, "outside"));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip($"A link cannot be created here: {exception.Message}");
		}

		await AssertRefusedAsync("link/All.slnx");
	}

	[Fact]
	public async Task LoadAsync_FilterOfASolutionOutsideTheRoot_IsRefused()
	{
		_solution.Write("root/Part.slnf", """{"solution":{"path":"../outside/All.slnx","projects":[]}}""");

		await AssertRefusedAsync("Part.slnf");
	}

	[Fact]
	public async Task Services_FilesOutsideTheRoot_AreLeftOutAndSaidSo()
	{
		// App lies in the root; the project it references and a file it compiles do not.
		_solution.Write("outside/Shared/Shared.csproj", Project(""));
		_solution.Write("outside/Shared/SharedType.cs", "namespace Shared { public static class SharedType { public static void Run() { } } }");
		_solution.Write(
			"linked/Linked.cs",
			"namespace Linked { public static class LinkedType { public static void Use() { Shared.SharedType.Run(); } } }");
		string app = _solution.Write(
			"root/App/App.csproj",
			Project("<ProjectReference Include=\"../../outside/Shared/Shared.csproj\" /><Compile Include=\"../../linked/Linked.cs\" />"));
		string host = _solution.Write(
			"root/App/Host.cs",
			"namespace App { public static class Host { public static void Go() { Shared.SharedType.Run(); Linked.LinkedType.Use(); } } }");
		_solution.Write(
			"root/All.slnx",
			"<Solution><Project Path=\"App/App.csproj\" /><Project Path=\"../outside/Shared/Shared.csproj\" /></Solution>");
		await _solution.RestoreAsync(app, TestContext.Current.CancellationToken).ConfigureAwait(true);

		using LoadedWorkspace loaded = await new SolutionLoader(_root)
			.LoadAsync("All.slnx", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		SymbolSearch search = new(loaded);
		SymbolMatches outside = await search.FindAsync("LinkedType", cancellationToken: TestContext.Current.CancellationToken);
		SymbolReferences? references = await search.FindReferencesAsync(
			"Shared|T:Shared.SharedType", cancellationToken: TestContext.Current.CancellationToken);
		SymbolImpact? impact = await new ImpactAnalyzer(loaded).AnalyzeAsync(
			"Shared|M:Shared.SharedType.Run", cancellationToken: TestContext.Current.CancellationToken);

		Assert.False(loaded.IsComplete);
		Assert.Empty(loaded.UnknownProjects);
		Assert.Empty(outside.Symbols);
		Assert.False(outside.IsComplete);
		Assert.NotNull(references);
		Assert.Equal(host, Assert.Single(references.References).File);
		Assert.False(references.IsComplete);
		Assert.NotNull(impact);
		Assert.Equal("App|M:App.Host.Go", Assert.Single(impact.Members).Id);
		Assert.Equal(app, Assert.Single(impact.Projects));
		Assert.False(impact.IsComplete);
	}

	private static string Project(string items) =>
		$"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>{items}</ItemGroup></Project>";

	private async Task AssertRefusedAsync(string path)
	{
		ArgumentException refused = await Assert.ThrowsAsync<ArgumentException>(
			() => new SolutionLoader(_root).LoadAsync(path, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Contains("outside the workspace", refused.Message, StringComparison.Ordinal);
	}
}
