// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Covers what a change of a symbol reaches.
/// </summary>
/// <param name="solution">The loaded solution the tests share.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ImpactAnalyzerTests(ImpactSolution solution) : IClassFixture<ImpactSolution>
{
	[Fact]
	public async Task AnalyzeAsync_MemberUsedThroughALibrary_ListsTheTestsOfThatLibrary()
	{
		SymbolImpact? impact = await solution.Analyzer.AnalyzeAsync(
			"Lib|M:Lib.Engine.Run", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(impact);
		ReferencingMember member = Assert.Single(impact.Members);
		Assert.Equal(("Middle|M:Middle.Facade.Start", solution.ProjectPath("Middle")), (member.Id, member.Project));
		Assert.Equal(5, Assert.Single(member.References).Line);
		Assert.Equal([solution.ProjectPath("Lib"), solution.ProjectPath("Middle")], impact.Projects);
		ReachingTestProject test = Assert.Single(impact.TestProjects);
		Assert.Equal(solution.ProjectPath("MiddleTests"), test.Project);
		Assert.Contains("Middle.csproj, which uses the symbol", test.Reason, StringComparison.Ordinal);
		Assert.Empty(impact.BrokenProjects);
		Assert.True(impact.IsComplete);
	}

	[Fact]
	public async Task AnalyzeAsync_UseInAFieldInitializer_NamesTheFieldAndTheTestsOfTheDeclaringProject()
	{
		SymbolImpact? impact = await solution.Analyzer.AnalyzeAsync(
			"Lib|F:Lib.Engine.LIMIT", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(impact);
		Assert.Equal("App|F:App.Host.Limit", Assert.Single(impact.Members).Id);
		ReachingTestProject test = Assert.Single(impact.TestProjects);
		Assert.Equal(solution.ProjectPath("MiddleTests"), test.Project);
		Assert.Contains("Lib.csproj, which declares the symbol", test.Reason, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnalyzeAsync_MoreMembersThanAsked_KeepsEveryProjectAndSaysHowManyWereCut()
	{
		SymbolImpact? impact = await solution.Analyzer.AnalyzeAsync(
			"Lib|T:Lib.Engine", maxResults: 1, TestContext.Current.CancellationToken);

		Assert.NotNull(impact);
		Assert.Single(impact.Members);
		Assert.Equal(1, impact.OmittedMemberCount);
		Assert.Equal(
			[solution.ProjectPath("App"), solution.ProjectPath("Lib"), solution.ProjectPath("Middle")],
			impact.Projects);
	}

	[Fact]
	public async Task AnalyzeAsync_IdOfNothing_ReturnsNull()
	{
		Assert.Null(await solution.Analyzer.AnalyzeAsync(
			"Lib|M:Lib.Engine.Gone", cancellationToken: TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task AnalyzeAsync_ProjectUsedAsAnAnalyzer_ReachesItsUsersAndSaysTheLoadIsNotWhole()
	{
		using TemporarySolution own = new();
		own.AddProject("Gen");
		string tests = own.AddProject(
			"UserTests",
			"<ProjectReference Include=\"../Gen/Gen.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" />",
			properties: "<IsTestProject>true</IsTestProject>");
		await own.RestoreAsync(tests, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using LoadedWorkspace loaded = await new SolutionLoader(own.Root)
			.LoadAsync(own.AddSolution("Gen", "UserTests"), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		SymbolImpact? impact = await new ImpactAnalyzer(loaded).AnalyzeAsync(
			"Gen|T:Gen.GenType", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(impact);
		Assert.Equal(tests, Assert.Single(impact.TestProjects).Project);
		Assert.False(impact.IsComplete);
	}

	[Theory]
	[InlineData("Lib")]
	[InlineData("User")]
	public async Task AnalyzeAsync_CompileError_NamesTheProjectAndSaysTheImpactIsNotWhole(string broken)
	{
		using TemporarySolution own = new();
		own.AddProject("Lib");
		string user = own.AddProject("User", "<ProjectReference Include=\"../Lib/Lib.csproj\" />");
		own.Write($"{broken}/Broken.cs", "public static class Broken { public static void Run() => Missing.Call(); }\n");
		await own.RestoreAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using LoadedWorkspace loaded = await new SolutionLoader(own.Root)
			.LoadAsync(own.AddSolution("Lib", "User"), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		SymbolImpact? impact = await new ImpactAnalyzer(loaded).AnalyzeAsync(
			"Lib|T:Lib.LibType", cancellationToken: TestContext.Current.CancellationToken);

		Assert.NotNull(impact);
		Assert.Equal(Path.Combine(own.Root, broken, broken + ".csproj"), Assert.Single(impact.BrokenProjects).Path);
		Assert.False(impact.IsComplete);
	}
}
