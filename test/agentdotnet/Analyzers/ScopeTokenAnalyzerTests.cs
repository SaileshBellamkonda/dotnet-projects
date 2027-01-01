// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for <see cref="ScopeTokenAnalyzer"/>: which tasks of a scope cannot be reached by its cancellation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScopeTokenAnalyzerTests
{
	private const string MEMBERS = """
		private static Task Child(System.Threading.CancellationToken cancellationToken) => Task.CompletedTask;
		""";

	[Theory]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(token => Task.Delay(1));", "token => Task.Delay(1)")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(_ => Task.CompletedTask);", "_ => Task.CompletedTask")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(async token => await Task.Yield());", "async token => await Task.Yield()")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(delegate { return Task.CompletedTask; });", "delegate { return Task.CompletedTask; }")]
	[InlineData("public Task Run(TaskScope scope, TaskScope other) => scope.Start(token => Task.Delay(1, other.CancellationToken));", "token => Task.Delay(1, other.CancellationToken)")]
	[InlineData("public Task Run(TaskScope scope, TaskScope other) { System.Threading.CancellationToken held = other.CancellationToken; return scope.Start(_ => Task.Delay(1, held)); }", "_ => Task.Delay(1, held)")]
	[InlineData("public Task Run(TaskScope scope) { System.Threading.CancellationToken held = default; return scope.Start(_ => Task.Delay(1, held)); }", "_ => Task.Delay(1, held)")]
	public async Task Analyze_TaskThatIgnoresTheToken_IsReported(string member, string code)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync(member);

		Assert.Equal(
			new Finding("GBAG104", code, "This task does not use its cancellation token, so cancelling the scope does not reach it"),
			Assert.Single(findings));
	}

	[Theory]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(token => Task.Delay(1, token));")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(async token => { await Task.Yield(); token.ThrowIfCancellationRequested(); });")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(token => Task.Run(() => Task.Delay(1, token)));")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(_ => Task.Delay(1, scope.CancellationToken));")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(Child);")]
	[InlineData("public Task Run(TaskScope scope) { System.Threading.CancellationToken held = scope.CancellationToken; return scope.Start(_ => Task.Delay(1, held)); }")]
	[InlineData("public Task Run(TaskScope scope) { System.Threading.CancellationToken held; held = scope.CancellationToken; return scope.Start(_ => Task.Delay(1, held)); }")]
	[InlineData("public Task Run() => TaskScope.RunAsync(scope => Task.CompletedTask);")]
	public async Task Analyze_TaskThatCanBeCancelled_IsQuiet(string member) =>
		Assert.Empty(await AnalyzeAsync(member));

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string member) => AnalyzerHarness.AnalyzeAsync(
		new ScopeTokenAnalyzer(),
		$$"""
		public sealed class Order
		{
		{{MEMBERS}}
		{{member}}
		}
		""",
		TestContext.Current.CancellationToken);
}
