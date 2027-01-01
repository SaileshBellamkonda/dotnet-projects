// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Covers finding declared symbols by name and listing their references.
/// </summary>
/// <param name="solution">The loaded solution the tests share.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SymbolSearchTests(SymbolSolution solution) : IClassFixture<SymbolSolution>
{
	private const string RUN = "App|M:App.Runner.Run";

	[Fact]
	public async Task FindAsync_SimpleName_ReturnsEveryOverloadAndImplementation()
	{
		SymbolMatches matches = await solution.Search.FindAsync("Run", cancellationToken: TestContext.Current.CancellationToken);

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
		SymbolMatches matches = await solution.Search.FindAsync(name, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(2, matches.Symbols.Count);
		Assert.All(matches.Symbols, symbol => Assert.StartsWith(assembly + "|", symbol.Id, StringComparison.Ordinal));
	}

	[Fact]
	public async Task FindAsync_PartialType_ListsEveryPart()
	{
		SymbolMatches matches = await solution.Search.FindAsync("Parts", cancellationToken: TestContext.Current.CancellationToken);

		FoundSymbol parts = Assert.Single(matches.Symbols);
		Assert.Equal(
			[Path.Combine(solution.Root, "Lib", "PartOne.cs"), Path.Combine(solution.Root, "Lib", "PartTwo.cs")],
			parts.Declarations.Select(static location => location.File));
	}

	[Fact]
	public async Task FindAsync_MoreMatchesThanAsked_SaysHowManyWereCut()
	{
		SymbolMatches matches = await solution.Search.FindAsync("Run", maxResults: 1, TestContext.Current.CancellationToken);

		Assert.Equal(RUN, Assert.Single(matches.Symbols).Id);
		Assert.Equal(3, matches.OmittedCount);
	}

	[Fact]
	public async Task FindReferencesAsync_Implementation_FindsCallsThroughTheInterface()
	{
		SymbolReferences? references = await solution.Search.FindReferencesAsync(RUN, cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		SymbolLocation call = Assert.Single(references.References);
		Assert.Equal((solution.Use, 7), (call.File, call.Line));
	}

	[Fact]
	public async Task FindReferencesAsync_InterfaceMemberOfAnotherProject_FindsCallsOnTheImplementation()
	{
		SymbolReferences? references = await solution.Search.FindReferencesAsync(
			"Lib|M:Lib.IRunner.Run(System.Int32)", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		SymbolLocation call = Assert.Single(references.References);
		Assert.Equal((solution.Use, 8), (call.File, call.Line));
	}

	[Fact]
	public async Task FindReferencesAsync_Override_FindsCallsThroughTheBaseMember()
	{
		SymbolReferences? references = await solution.Search.FindReferencesAsync(
			"App|M:App.Runner.Stop", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		SymbolLocation call = Assert.Single(references.References);
		Assert.Equal((solution.Use, 9), (call.File, call.Line));
	}

	[Fact]
	public async Task FindReferencesAsync_MoreReferencesThanAsked_SaysHowManyWereCut()
	{
		SymbolReferences? references = await solution.Search.FindReferencesAsync(
			"Lib|T:Lib.IRunner", maxResults: 1, TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		Assert.Single(references.References);
		Assert.Equal(1, references.OmittedCount);
	}

	[Fact]
	public async Task FindReferencesAsync_MultiTargetedProject_ListsEachSymbolAndReferenceOnce()
	{
		using TemporarySolution own = new();
		string project = own.AddProject("Multi", frameworks: "net10.0;netstandard2.1");
		own.Write("Multi/Twice.cs", "namespace Multi { public static class Twice { public static void A() { } public static void B() { A(); } } }");
		await own.RestoreAsync(project, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using LoadedWorkspace loaded = await new SolutionLoader(own.Root).LoadAsync(own.AddSolution("Multi"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		SymbolSearch search = new(loaded);

		SymbolMatches matches = await search.FindAsync("A", cancellationToken: TestContext.Current.CancellationToken);
		SymbolReferences? references = await search.FindReferencesAsync(
			Assert.Single(matches.Symbols).Id, cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(references);
		Assert.Single(references.References);
	}

	[Fact]
	public async Task FindReferencesAsync_IdOfNothing_ReturnsNull()
	{
		Assert.Null(await solution.Search.FindReferencesAsync("App|M:App.Runner.Gone", cancellationToken: TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task FindReferencesAsync_TextThatIsNoId_Throws()
	{
		await Assert.ThrowsAsync<ArgumentException>(
			() => solution.Search.FindReferencesAsync("Run", cancellationToken: TestContext.Current.CancellationToken));
	}
}
