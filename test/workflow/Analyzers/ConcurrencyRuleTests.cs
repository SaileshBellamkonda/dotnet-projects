// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rules about code that leaves the single replay thread: work scheduled outside the workflow (GBWF004), awaits that
/// drop the replay context (GBWF005) and blocking waits (GBWF006). GBWF005 rests on the engine behaviour pinned by
/// <c>ReplayConfigureAwaitTests</c> of the Workflow test project.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConcurrencyRuleTests
{
	/// <summary>
	/// Members with values a statement cannot make up itself.
	/// </summary>
	private const string MEMBERS = """
		private static readonly Task<int> Number = Task.FromResult(1);

		private static bool Keep => true;

		private sealed class Holder
		{
			public int Result => 1;

			public void Wait()
			{
			}
		}
		""";

	/// <summary>
	/// Each listed construct in workflow code is reported once, at its use.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	/// <param name="id">The expected diagnostic id.</param>
	/// <param name="code">The source text the diagnostic points at.</param>
	[Theory]
	[InlineData("var value = Task.Run(() => 1);", "GBWF004", "Task.Run(() => 1)")]
	[InlineData("var value = Task.Factory.StartNew(() => 1);", "GBWF004", "Task.Factory.StartNew(() => 1)")]
	[InlineData("var value = Task<int>.Factory.StartNew(() => 1);", "GBWF004", "Task<int>.Factory.StartNew(() => 1)")]
	[InlineData("var value = new Thread(() => { });", "GBWF004", "new Thread(() => { })")]
	[InlineData("Thread.Sleep(1);", "GBWF004", "Thread.Sleep(1)")]
	[InlineData("ThreadPool.QueueUserWorkItem(_ => { });", "GBWF004", "ThreadPool.QueueUserWorkItem(_ => { })")]
	[InlineData("Parallel.For(0, 1, _ => { });", "GBWF004", "Parallel.For(0, 1, _ => { })")]
	[InlineData("Parallel.Invoke(() => { });", "GBWF004", "Parallel.Invoke(() => { })")]
	[InlineData("var value = new[] { 1 }.AsParallel();", "GBWF004", "new[] { 1 }.AsParallel()")]
	[InlineData("var value = ParallelEnumerable.Range(0, 1);", "GBWF004", "ParallelEnumerable.Range(0, 1)")]
	[InlineData("var value = Task.Delay(1);", "GBWF004", "Task.Delay(1)")]
	[InlineData("var value = new System.Threading.Timer(_ => { });", "GBWF004", "new System.Threading.Timer(_ => { })")]
	[InlineData("var value = new System.Timers.Timer();", "GBWF004", "new System.Timers.Timer()")]
	[InlineData("var value = new PeriodicTimer(TimeSpan.FromSeconds(1));", "GBWF004", "new PeriodicTimer(TimeSpan.FromSeconds(1))")]
	[InlineData("var value = TimeProvider.System.CreateTimer(_ => { }, null, TimeSpan.Zero, TimeSpan.Zero);", "GBWF004", "TimeProvider.System.CreateTimer(_ => { }, null, TimeSpan.Zero, TimeSpan.Zero)")]
	[InlineData("var value = new CancellationTokenSource(10);", "GBWF004", "new CancellationTokenSource(10)")]
	[InlineData("var value = new CancellationTokenSource(TimeSpan.Zero);", "GBWF004", "new CancellationTokenSource(TimeSpan.Zero)")]
	[InlineData("new CancellationTokenSource().CancelAfter(10);", "GBWF004", "new CancellationTokenSource().CancelAfter(10)")]
	[InlineData("await Number.WaitAsync(TimeSpan.Zero);", "GBWF004", "Number.WaitAsync(TimeSpan.Zero)")]
	[InlineData("await Task.CompletedTask.WaitAsync(TimeSpan.Zero, CancellationToken.None);", "GBWF004", "Task.CompletedTask.WaitAsync(TimeSpan.Zero, CancellationToken.None)")]
	[InlineData("await Task.CompletedTask.WaitAsync(TimeSpan.Zero, TimeProvider.System);", "GBWF004", "Task.CompletedTask.WaitAsync(TimeSpan.Zero, TimeProvider.System)")]
	[InlineData("await foreach (int item in ((IAsyncEnumerable<int>)null!).WithCancellation(CancellationToken.None).ConfigureAwait(false)) { }", "GBWF005", "((IAsyncEnumerable<int>)null!).WithCancellation(CancellationToken.None).ConfigureAwait(false)")]
	[InlineData("await Task.CompletedTask.ConfigureAwait(false);", "GBWF005", "Task.CompletedTask.ConfigureAwait(false)")]
	[InlineData("await Number.ConfigureAwait(false);", "GBWF005", "Number.ConfigureAwait(false)")]
	[InlineData("await ValueTask.CompletedTask.ConfigureAwait(false);", "GBWF005", "ValueTask.CompletedTask.ConfigureAwait(false)")]
	[InlineData("await new ValueTask<int>(1).ConfigureAwait(false);", "GBWF005", "new ValueTask<int>(1).ConfigureAwait(false)")]
	[InlineData("await using var value = ((IAsyncDisposable)null!).ConfigureAwait(false);", "GBWF005", "((IAsyncDisposable)null!).ConfigureAwait(false)")]
	[InlineData("await foreach (int item in ((IAsyncEnumerable<int>)null!).ConfigureAwait(false)) { }", "GBWF005", "((IAsyncEnumerable<int>)null!).ConfigureAwait(false)")]
	[InlineData("const bool keep = false; await Task.CompletedTask.ConfigureAwait(keep);", "GBWF005", "Task.CompletedTask.ConfigureAwait(keep)")]
	[InlineData("await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.None);", "GBWF005", "Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.None)")]
	[InlineData("await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);", "GBWF005", "Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing)")]
	[InlineData("await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);", "GBWF005", "Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding)")]
	[InlineData("int value = Number.Result;", "GBWF006", "Number.Result")]
	[InlineData("int value = new ValueTask<int>(1).Result;", "GBWF006", "new ValueTask<int>(1).Result")]
	[InlineData("Task.CompletedTask.Wait();", "GBWF006", "Task.CompletedTask.Wait()")]
	[InlineData("Number.Wait(10);", "GBWF006", "Number.Wait(10)")]
	[InlineData("Task.WaitAll(Number);", "GBWF006", "Task.WaitAll(Number)")]
	[InlineData("Task.WaitAny(Number);", "GBWF006", "Task.WaitAny(Number)")]
	[InlineData("Task.CompletedTask.GetAwaiter().GetResult();", "GBWF006", "Task.CompletedTask.GetAwaiter().GetResult()")]
	[InlineData("int value = Number.GetAwaiter().GetResult();", "GBWF006", "Number.GetAwaiter().GetResult()")]
	[InlineData("int value = Number.ConfigureAwait(true).GetAwaiter().GetResult();", "GBWF006", "Number.ConfigureAwait(true).GetAwaiter().GetResult()")]
	[InlineData("new ValueTask().GetAwaiter().GetResult();", "GBWF006", "new ValueTask().GetAwaiter().GetResult()")]
	// The task has completed here, but the rule cannot tell, and awaiting it again reads the value without blocking.
	[InlineData("await Task.WhenAll(Number).ConfigureAwait(true); int value = Number.Result;", "GBWF006", "Number.Result")]
	public async Task ListedConstruct_InWorkflow_IsReportedAtItsUse(string statement, string id, string code)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement, MEMBERS),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Finding finding = Assert.Single(findings);
		Assert.Equal((id, code), (finding.Id, finding.Code));
	}

	/// <summary>
	/// The message of each rule names what to use instead.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	/// <param name="message">The expected message.</param>
	[Theory]
	[InlineData("var value = Task.Delay(1);", "'Task.Delay' runs work outside the workflow's replay; use context.CreateTimer or a step")]
	[InlineData("await Task.CompletedTask.ConfigureAwait(false);", "'Task.ConfigureAwait' resumes outside the workflow's replay context; use ConfigureAwait(true)")]
	[InlineData("Task.CompletedTask.Wait();", "'Task.Wait' blocks the replay thread; await the task instead, also after Task.WhenAll")]
	public async Task Message_NamesTheSubstitute(string statement, string message)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(message, Assert.Single(findings).Message);
	}

	/// <summary>
	/// Durable timers, the task combinators, awaits that keep the context and members that only share a name are not
	/// reported.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	[Theory]
	[InlineData("await context.CreateTimer(context.CurrentUtcDateTime.AddDays(1), 0).ConfigureAwait(true);")]
	[InlineData("await Task.WhenAll(Number, Number).ConfigureAwait(true);")]
	[InlineData("await Task.WhenAny(Number, Number).ConfigureAwait(true);")]
	[InlineData("int value = await Number;")]
	[InlineData("await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext);")]
	[InlineData("await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);")]
	// A value that is only known at run time is not judged.
	[InlineData("await Task.CompletedTask.ConfigureAwait(Keep);")]
	[InlineData("await Task.CompletedTask.WaitAsync(CancellationToken.None).ConfigureAwait(true);")]
	[InlineData("await foreach (int item in ((IAsyncEnumerable<int>)null!).WithCancellation(CancellationToken.None).ConfigureAwait(true)) { }")]
	[InlineData("var value = new CancellationTokenSource();")]
	[InlineData("var value = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken.None);")]
	[InlineData("var value = new[] { 1 }.Select(item => item).ToList();")]
	[InlineData("int value = new Holder().Result; new Holder().Wait();")]
	public async Task SafeConstruct_InWorkflow_IsNotReported(string statement)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement, MEMBERS),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}

	/// <summary>
	/// The timer extensions of <c>TimeProvider</c> are reported. The framework this project targets has other members for
	/// them and a package ships the class for older ones, so a stand-in with its name and signatures takes its place.
	/// </summary>
	/// <param name="statement">The statement in the helper.</param>
	/// <param name="code">The source text the diagnostic points at.</param>
	[Theory]
	[InlineData("var value = TimeProvider.System.Delay(TimeSpan.Zero);", "TimeProvider.System.Delay(TimeSpan.Zero)")]
	[InlineData("var value = TimeProvider.System.CreateCancellationTokenSource(TimeSpan.Zero);", "TimeProvider.System.CreateCancellationTokenSource(TimeSpan.Zero)")]
	public async Task TimeProviderExtension_InWorkflow_IsReported(string statement, string code)
	{
		MetadataReference extensions = AnalyzerHarness.CreateLibrary(
			"""
			namespace System.Threading.Tasks
			{
				public static class TimeProviderTaskExtensions
				{
					public static Task Delay(this TimeProvider timeProvider, TimeSpan delay) => Task.CompletedTask;

					public static CancellationTokenSource CreateCancellationTokenSource(this TimeProvider timeProvider, TimeSpan delay) => new();
				}
			}
			""",
			asFile: true,
			TestContext.Current.CancellationToken);
		Microsoft.CodeAnalysis.CSharp.CSharpCompilation compilation = AnalyzerHarness.CreateCompilation(AnalyzerHarness.USINGS + $$"""
			public static class Helpers
			{
				public static void Run(WorkflowRunContext context)
				{
					{{statement}}
				}
			}
			""").AddReferences(extensions);

		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(compilation, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Finding finding = Assert.Single(findings);
		Assert.Equal(("GBWF004", code), (finding.Id, finding.Code));
	}

	/// <summary>
	/// The same constructs in a step are not reported.
	/// </summary>
	[Fact]
	public async Task ListedConstructs_InAStep_AreNotReported()
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			"""
			public sealed class Charge : StepBase<Payload, Answer>
			{
				protected override async Task<Answer> RunAsync(StepRunContext context, Payload input)
				{
					await Task.Delay(1).ConfigureAwait(false);
					Task<int> work = Task.Run(() => 1);
					int value = work.Result;
					work.Wait();
					return new Answer();
				}
			}
			""",
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}
}
