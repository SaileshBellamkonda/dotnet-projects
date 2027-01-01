// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Covers finding declared symbols by name and listing their references.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SymbolSearchTests : IDisposable
{
	private const string RUN = "App|M:App.Runner.Run";

	private readonly TemporarySolution _solution = new();

	private LoadedWorkspace? _loaded;

	private string _use = "";

	public void Dispose()
	{
		_loaded?.Dispose();
		_solution.Dispose();
	}

	[Fact]
	public async Task FindAsync_SimpleName_ReturnsEveryOverloadAndImplementation()
	{
		SymbolSearch search = await LoadAsync();

		SymbolMatches matches = await search.FindAsync("Run", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(
			[RUN, "App|M:App.Runner.Run(System.Int32)", "Lib|M:Lib.IRunner.Run", "Lib|M:Lib.IRunner.Run(System.Int32)"],
			matches.Symbols.Select(static symbol => symbol.Id));
		Assert.Equal(0, matches.OmittedCount);
		Assert.True(matches.IsComplete);
	}

	[Theory]
	[InlineData("Runner.Run", "App")]
	[InlineData("App.Runner.Run", "App")]
	[InlineData("IRunner.Run", "Lib")]
	[InlineData("Lib.IRunner.Run", "Lib")]
	public async Task FindAsync_QualifiedName_MatchesWholeSegments(string name, string assembly)
	{
		SymbolSearch search = await LoadAsync();

		SymbolMatches matches = await search.FindAsync(name, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(2, matches.Symbols.Count);
		Assert.All(matches.Symbols, symbol => Assert.StartsWith(assembly + "|", symbol.Id, StringComparison.Ordinal));
	}

	[Fact]
	public async Task FindAsync_PartialType_ListsEveryPart()
	{
		SymbolSearch search = await LoadAsync();

		SymbolMatches matches = await search.FindAsync("Parts", cancellationToken: TestContext.Current.CancellationToken);

		FoundSymbol parts = Assert.Single(matches.Symbols);
		Assert.Equal(
			[Path.Combine(_solution.Root, "Lib", "PartOne.cs"), Path.Combine(_solution.Root, "Lib", "PartTwo.cs")],
			parts.Declarations.Select(static location => location.File));
	}

	[Fact]
	public async Task FindAsync_MoreMatchesThanAsked_SaysHowManyWereCut()
	{
		SymbolSearch search = await LoadAsync();

		SymbolMatches matches = await search.FindAsync("Run", maxResults: 1, TestContext.Current.CancellationToken);

		Assert.Equal(RUN, Assert.Single(matches.Symbols).Id);
		Assert.Equal(3, matches.OmittedCount);
	}

	[Fact]
	public async Task FindReferencesAsync_Implementation_FindsCallsThroughTheInterface()
	{
		SymbolSearch search = await LoadAsync();

		SymbolReferences? references = await search.FindReferencesAsync(RUN, cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		SymbolLocation call = Assert.Single(references.References);
		Assert.Equal((_use, 7), (call.File, call.Line));
	}

	[Fact]
	public async Task FindReferencesAsync_InterfaceMemberOfAnotherProject_FindsCallsOnTheImplementation()
	{
		SymbolSearch search = await LoadAsync();

		SymbolReferences? references = await search.FindReferencesAsync(
			"Lib|M:Lib.IRunner.Run(System.Int32)", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		SymbolLocation call = Assert.Single(references.References);
		Assert.Equal((_use, 8), (call.File, call.Line));
	}

	[Fact]
	public async Task FindReferencesAsync_Override_FindsCallsThroughTheBaseMember()
	{
		SymbolSearch search = await LoadAsync();

		SymbolReferences? references = await search.FindReferencesAsync(
			"App|M:App.Runner.Stop", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		SymbolLocation call = Assert.Single(references.References);
		Assert.Equal((_use, 9), (call.File, call.Line));
	}

	[Fact]
	public async Task FindReferencesAsync_MoreReferencesThanAsked_SaysHowManyWereCut()
	{
		SymbolSearch search = await LoadAsync();

		SymbolReferences? references = await search.FindReferencesAsync(
			"Lib|T:Lib.IRunner", maxResults: 1, TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		Assert.Single(references.References);
		Assert.Equal(1, references.OmittedCount);
	}

	[Fact]
	public async Task FindReferencesAsync_MultiTargetedProject_ListsEachSymbolAndReferenceOnce()
	{
		string project = _solution.AddProject("Multi", frameworks: "net10.0;netstandard2.1");
		_solution.Write("Multi/Twice.cs", "namespace Multi { public static class Twice { public static void A() { } public static void B() { A(); } } }");
		await _solution.RestoreAsync(project, TestContext.Current.CancellationToken).ConfigureAwait(true);
		_loaded = await new SolutionLoader().LoadAsync(_solution.AddSolution("Multi"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		SymbolSearch search = new(_loaded);

		SymbolMatches matches = await search.FindAsync("A", cancellationToken: TestContext.Current.CancellationToken);
		SymbolReferences? references = await search.FindReferencesAsync(
			Assert.Single(matches.Symbols).Id, cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		Assert.Single(references.References);
	}

	[Fact]
	public async Task FindReferencesAsync_IdOfNothing_ReturnsNull()
	{
		SymbolSearch search = await LoadAsync();

		Assert.Null(await search.FindReferencesAsync("App|M:App.Runner.Gone", cancellationToken: TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task FindReferencesAsync_TextThatIsNoId_Throws()
	{
		SymbolSearch search = await LoadAsync();

		await Assert.ThrowsAsync<ArgumentException>(
			() => search.FindReferencesAsync("Run", cancellationToken: TestContext.Current.CancellationToken));
	}

	private async Task<SymbolSearch> LoadAsync()
	{
		_solution.AddProject("Lib");
		_solution.Write("Lib/IRunner.cs", "namespace Lib;\n\npublic interface IRunner\n{\n\tvoid Run();\n\n\tvoid Run(int times);\n}\n");
		_solution.Write("Lib/RunnerBase.cs", "namespace Lib;\n\npublic class RunnerBase\n{\n\tpublic virtual void Stop() { }\n}\n");
		_solution.Write("Lib/PartOne.cs", "namespace Lib;\n\npublic partial class Parts;\n");
		_solution.Write("Lib/PartTwo.cs", "namespace Lib;\n\npublic partial class Parts;\n");
		string app = _solution.AddProject("App", "<ProjectReference Include=\"../Lib/Lib.csproj\" />");
		_solution.Write("App/Runner.cs", """
			namespace App;

			public sealed class Runner : Lib.RunnerBase, Lib.IRunner
			{
				public void Run() { }

				public void Run(int times) { }

				public override void Stop() { }
			}
			""");

		// The tests name the lines of the calls.
		_use = _solution.Write("App/Use.cs", """
			namespace App;

			public static class Use
			{
				public static void Go(Lib.IRunner runner, Lib.RunnerBase other)
				{
					runner.Run();
					new Runner().Run(2);
					other.Stop();
				}
			}
			""");
		await _solution.RestoreAsync(app, TestContext.Current.CancellationToken).ConfigureAwait(true);
		_loaded = await new SolutionLoader()
			.LoadAsync(_solution.AddSolution("App", "Lib"), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		return new SymbolSearch(_loaded);
	}
}
