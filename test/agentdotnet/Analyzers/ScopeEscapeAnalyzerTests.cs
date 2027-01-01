// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for <see cref="ScopeEscapeAnalyzer"/>: which uses let a task scope outlive its block.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScopeEscapeAnalyzerTests
{
	private const string MEMBERS = """
		private TaskScope? _kept;
		private object? _any;
		private Func<Task>? _later;
		private Action? _action;
		private Func<Func<System.Threading.CancellationToken, Task>, Task>? _starter;
		private readonly TaskScope?[] _all = new TaskScope?[1];
		private event Action? Done;
		private TaskScope? Kept { get; set; }
		private static void Take(object value) { }
		private static Task Child(System.Threading.CancellationToken cancellationToken) => Task.CompletedTask;
		""";

	[Theory]
	[InlineData("public void Run(TaskScope scope) { _kept = scope; }", "scope")]
	[InlineData("public void Run(TaskScope scope) { _any = scope; }", "scope")]
	[InlineData("public void Run(TaskScope scope) { _kept ??= scope; }", "scope")]
	[InlineData("public void Run(TaskScope scope) { Kept = scope; }", "scope")]
	[InlineData("public void Run(TaskScope scope) { _all[0] = scope; }", "scope")]
	[InlineData("public void Run(TaskScope scope) { Take(new TaskScope[] { scope }); }", "scope")]
	[InlineData("public void Run(TaskScope scope) { TaskScope alias = scope; _kept = alias; }", "alias")]
	[InlineData("public TaskScope Run(TaskScope scope) { return scope; }", "scope")]
	[InlineData("public TaskScope? Run(TaskScope scope, bool keep) => keep ? scope : null;", "scope")]
	[InlineData("public Task Run() => TaskScope.RunAsync(scope => { _kept = scope; return Task.CompletedTask; });", "scope")]
	[InlineData("public Task<TaskScope> Run() => TaskScope.RunAsync(async scope => { await Task.Yield(); return scope; });", "scope")]
	[InlineData("public void Run(TaskScope scope) { _later = () => scope.Start(Child); }", "() => scope.Start(Child)")]
	[InlineData("public void Run(TaskScope scope) { Done += () => scope.Start(Child); }", "() => scope.Start(Child)")]
	[InlineData("public Func<Task> Run(TaskScope scope) => () => scope.Start(Child);", "() => scope.Start(Child)")]
	[InlineData("public Func<TaskScope> Run(TaskScope scope) => () => scope;", "() => scope")]
	[InlineData("public Task Run(TaskScope scope) => Task.Run(() => scope.Start(Child));", "() => scope.Start(Child)")]
	[InlineData("public void Run(TaskScope scope) { Task run = Task.Run(() => scope.Start(Child)); }", "() => scope.Start(Child)")]
	[InlineData("public async Task Run(TaskScope scope) { _kept = await Task.Run(() => scope); }", "() => scope")]
	[InlineData("public void Run(TaskScope scope) { _later = async () => await Task.Run(() => scope.Start(Child)); }", "async () => await Task.Run(() => scope.Start(Child))")]
	[InlineData("public void Run(TaskScope scope) { _starter = scope.Start; }", "scope.Start")]
	[InlineData("public void Run(TaskScope scope) { void Local() => scope.Start(Child); _action = Local; }", "Local")]
	public async Task Analyze_EscapingScope_IsReported(string member, string code)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync(member);

		Finding finding = Assert.Single(findings);
		Assert.Equal(("GBAG102", code), (finding.Id, finding.Code));
	}

	[Theory]
	[InlineData("public void Run(TaskScope scope) { Take(scope); }")]
	[InlineData("public void Run(TaskScope scope) { TaskScope alias = scope; Take(alias); }")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(Child);")]
	[InlineData("public void Run(TaskScope scope) { _any = scope.CancellationToken; }")]
	[InlineData("public void Run(TaskScope scope) { Action now = () => Take(scope); now(); }")]
	[InlineData("public void Run(TaskScope scope) { new List<int>().ForEach(_ => Take(scope)); }")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(token => scope.Start(Child));")]
	[InlineData("public Task Run(TaskScope scope) => scope.Start(token => Task.Run(() => Take(scope)));")]
	[InlineData("public Task Run(TaskScope scope) => Task.Run(() => Take(1));")]
	[InlineData("public Task Run() => TaskScope.RunAsync(async scope => await Task.Run(() => scope.Start(Child)));")]
	[InlineData("public async Task Run(TaskScope scope) { await Task.Run(() => Take(scope)).ConfigureAwait(false); }")]
	[InlineData("public Task Run() => Task.Run(() => TaskScope.RunAsync(scope => scope.Start(Child)));")]
	[InlineData("public void Run() { _later = () => TaskScope.RunAsync(scope => scope.Start(Child)); }")]
	public async Task Analyze_ScopeUsedInItsBlock_IsQuiet(string member) =>
		Assert.Empty(await AnalyzeAsync(member));

	[Fact]
	public async Task Analyze_EscapingScope_NamesTheScope()
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync("public void Run(TaskScope scope) { _kept = scope; }");

		Assert.Equal("The task scope 'scope' can be used after the block that awaits its tasks", Assert.Single(findings).Message);
	}

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string member) => AnalyzerHarness.AnalyzeAsync(
		new ScopeEscapeAnalyzer(),
		$$"""
		public sealed class Order
		{
		{{MEMBERS}}
		{{member}}
		}
		""",
		TestContext.Current.CancellationToken);
}
