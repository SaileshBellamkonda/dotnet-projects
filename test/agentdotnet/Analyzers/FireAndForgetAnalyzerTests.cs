// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for <see cref="FireAndForgetAnalyzer"/>: which dropped tasks it reports, and which it leaves to the compiler or
/// to whoever receives them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FireAndForgetAnalyzerTests
{
	private const string MEMBERS = """
		private Task? _kept;
		private Task Work() => Task.CompletedTask;
		private Task<int> Count() => Task.FromResult(1);
		private ValueTask Quick() => default;
		private ValueTask<int> QuickCount() => default;
		private async Task WorkAsync() => await Task.Yield();
		private static void Take(Task task) { }
		private Order Self() => this;
		private Order? Other { get; set; }
		""";

	[Theory]
	[InlineData("_ = Work();", "Work()")]
	[InlineData("_ = Count();", "Count()")]
	[InlineData("_ = Quick();", "Quick()")]
	[InlineData("_ = QuickCount();", "QuickCount()")]
	[InlineData("_ = WorkAsync();", "WorkAsync()")]
	[InlineData("_ = new Task(() => { });", "new Task(() => { })")]
	[InlineData("_ = Other?.Work();", "Other?.Work()")]
	[InlineData("Task task = Work(); _ = task;", "task")]
	[InlineData("Work();", "Work()")]
	[InlineData("Quick();", "Quick()")]
	[InlineData("Other?.WorkAsync();", "Other?.WorkAsync()")]
	[InlineData("new Task(() => { });", "new Task(() => { })")]
	[InlineData("Action run = () => Work(); run();", "Work()")]
	[InlineData("Task task = Work();", "Work()")]
	[InlineData("var task = Count();", "Count()")]
	[InlineData("ValueTask task = Quick();", "Quick()")]
	[InlineData("Task task; task = Work();", "Work()")]
	public async Task Analyze_DroppedTask_IsReported(string statements, string code)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync($"public void Run() {{ {statements} }}");

		Assert.Equal(
			new Finding("GBAG101", code, "This task is neither awaited nor handed on, so nothing observes its failure"),
			Assert.Single(findings));
	}

	[Theory]
	[InlineData("public async Task Run() { await Work(); }")]
	[InlineData("public async Task Run() { _ = await Count(); }")]
	[InlineData("public async Task Run() { _ = await Task.WhenAny(Work(), Work()); }")]
	[InlineData("public async Task Run() { await Task.WhenAny(Work(), Work()); }")]
	[InlineData("public async Task Run() { Task task = await Task.WhenAny(Work()); }")]
	[InlineData("public Task Run() { return Work(); }")]
	[InlineData("public Task Run() => Work();")]
	[InlineData("public void Run() { Func<Task> run = () => Work(); _kept = run(); }")]
	[InlineData("public void Run() { _kept = Work(); }")]
	[InlineData("public void Run() { Take(Work()); }")]
	[InlineData("public void Run() { Task task = Work(); Take(task); }")]
	[InlineData("public async Task Run() { Task task = Work(); await task; }")]
	[InlineData("public Task Run() { Task task; return task = Work(); }")]
	[InlineData("public void Run() { Task task = Work(); Action wait = () => task.Wait(); wait(); }")]
	[InlineData("public void Run() { Task[] tasks = new[] { Work() }; Take(tasks[0]); }")]
	[InlineData("public void Run() { Task? task = null; }")]
	[InlineData("public void Run() { _ = 1; Self(); }")]
	public async Task Analyze_TaskHandedOn_IsQuiet(string member) =>
		Assert.Empty(await AnalyzeAsync(member));

	[Theory]
	[InlineData("_ = scope.Start(Child);")]
	[InlineData("scope.Start(Child);")]
	[InlineData("Task task = scope.Start(Child);")]
	[InlineData("_ = scope?.Start(Child);")]
	public async Task Analyze_TaskOfAScope_IsQuiet(string statement) =>
		Assert.Empty(await AnalyzeAsync($$"""
			public Task Run() => TaskScope.RunAsync(scope => { {{statement}} return Task.CompletedTask; });
			private static Task Child(System.Threading.CancellationToken cancellationToken) => Task.CompletedTask;
			"""));

	[Theory]
	[InlineData("public async Task Run() { await Task.Yield(); Work(); }", "CS4014")]
	[InlineData("public async Task Run() { await Task.Yield(); Quick(); }", "CS4014")]
	[InlineData("public async Task Run() { await Task.Yield(); Self().Work(); }", "CS4014")]
	[InlineData("public void Run() { WorkAsync(); }", "CS4014")]
	[InlineData("public void Run() { Action run = () => WorkAsync(); run(); }", "CS4014")]
	[InlineData("public void Run() { Func<Task> run = async () => { await Task.Yield(); Work(); }; _kept = run(); }", "CS4014")]
	[InlineData("public async Task Run() { await Task.Yield(); Action run = () => Work(); run(); }", "GBAG101")]
	[InlineData("public async Task Run() { await Task.Yield(); void Local() { Work(); } Local(); }", "GBAG101")]
	[InlineData("public async Task Run() { await Task.Yield(); Other?.Work(); }", "GBAG101")]
	[InlineData("public async Task Run() { await Task.Yield(); new Task(() => { }); }", "GBAG101")]
	[InlineData("public async Task Run() { await Task.Yield(); _ = Work(); }", "GBAG101")]
	public async Task Analyze_UnawaitedCall_GetsOneFindingWithTheCompiler(string member, string id)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeWithUnawaitedCallWarningsAsync(
			new FireAndForgetAnalyzer(),
			Wrap(member),
			TestContext.Current.CancellationToken);

		Assert.Equal(id, Assert.Single(findings).Id);
	}

	private static string Wrap(string member) => $$"""
		public sealed class Order
		{
		{{MEMBERS}}
		{{member}}
		}
		""";

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string member) =>
		AnalyzerHarness.AnalyzeAsync(new FireAndForgetAnalyzer(), Wrap(member), TestContext.Current.CancellationToken);
}
