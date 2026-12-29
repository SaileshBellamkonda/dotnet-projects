// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The rules about values that differ on every run: the clock (GBWF001), new identifiers (GBWF002) and random numbers
/// (GBWF003). The reporting cases are the members each rule lists, one statement each.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClockAndRandomRuleTests
{
	/// <summary>
	/// Members with values a statement cannot make up itself.
	/// </summary>
	private const string MEMBERS = """
		private static readonly System.Diagnostics.Stopwatch? Watch;

		private static Random Source() => throw new NotSupportedException();
		""";

	/// <summary>
	/// Each listed construct in workflow code is reported once, at its use.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	/// <param name="id">The expected diagnostic id.</param>
	/// <param name="code">The source text the diagnostic points at.</param>
	[Theory]
	[InlineData("DateTime value = DateTime.Now;", "GBWF001", "DateTime.Now")]
	[InlineData("DateTime value = DateTime.UtcNow;", "GBWF001", "DateTime.UtcNow")]
	[InlineData("DateTime value = DateTime.Today;", "GBWF001", "DateTime.Today")]
	[InlineData("DateTimeOffset value = DateTimeOffset.Now;", "GBWF001", "DateTimeOffset.Now")]
	[InlineData("DateTimeOffset value = DateTimeOffset.UtcNow;", "GBWF001", "DateTimeOffset.UtcNow")]
	[InlineData("var value = TimeProvider.System.GetUtcNow();", "GBWF001", "TimeProvider.System.GetUtcNow()")]
	[InlineData("var value = TimeProvider.System.GetLocalNow();", "GBWF001", "TimeProvider.System.GetLocalNow()")]
	[InlineData("var value = TimeProvider.System.GetTimestamp();", "GBWF001", "TimeProvider.System.GetTimestamp()")]
	[InlineData("var value = TimeProvider.System.GetElapsedTime(1L);", "GBWF001", "TimeProvider.System.GetElapsedTime(1L)")]
	[InlineData("Func<DateTimeOffset> value = TimeProvider.System.GetUtcNow;", "GBWF001", "TimeProvider.System.GetUtcNow")]
	[InlineData("var value = new System.Diagnostics.Stopwatch();", "GBWF001", "new System.Diagnostics.Stopwatch()")]
	[InlineData("var value = System.Diagnostics.Stopwatch.StartNew();", "GBWF001", "System.Diagnostics.Stopwatch.StartNew()")]
	[InlineData("var value = System.Diagnostics.Stopwatch.GetTimestamp();", "GBWF001", "System.Diagnostics.Stopwatch.GetTimestamp()")]
	[InlineData("var value = System.Diagnostics.Stopwatch.GetElapsedTime(1L);", "GBWF001", "System.Diagnostics.Stopwatch.GetElapsedTime(1L)")]
	[InlineData("Watch!.Start();", "GBWF001", "Watch!.Start()")]
	[InlineData("Watch!.Restart();", "GBWF001", "Watch!.Restart()")]
	[InlineData("var value = Watch!.Elapsed;", "GBWF001", "Watch!.Elapsed")]
	[InlineData("var value = Watch!.ElapsedMilliseconds;", "GBWF001", "Watch!.ElapsedMilliseconds")]
	[InlineData("var value = Watch!.ElapsedTicks;", "GBWF001", "Watch!.ElapsedTicks")]
	[InlineData("int value = Environment.TickCount;", "GBWF001", "Environment.TickCount")]
	[InlineData("long value = Environment.TickCount64;", "GBWF001", "Environment.TickCount64")]
	[InlineData("Guid value = Guid.NewGuid();", "GBWF002", "Guid.NewGuid()")]
	[InlineData("Guid value = Guid.CreateVersion7();", "GBWF002", "Guid.CreateVersion7()")]
	[InlineData("Guid value = Guid.CreateVersion7(context.CurrentUtcDateTime);", "GBWF002", "Guid.CreateVersion7(context.CurrentUtcDateTime)")]
	[InlineData("Func<Guid> value = Guid.NewGuid;", "GBWF002", "Guid.NewGuid")]
	[InlineData("Random value = new Random();", "GBWF003", "new Random()")]
	[InlineData("Random value = new Random(1);", "GBWF003", "new Random(1)")]
	[InlineData("int value = Random.Shared.Next();", "GBWF003", "Random.Shared.Next()")]
	[InlineData("double value = Source().NextDouble();", "GBWF003", "Source().NextDouble()")]
	[InlineData("int value = System.Security.Cryptography.RandomNumberGenerator.GetInt32(10);", "GBWF003", "System.Security.Cryptography.RandomNumberGenerator.GetInt32(10)")]
	[InlineData("byte[] value = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);", "GBWF003", "System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)")]
	[InlineData("var value = System.Security.Cryptography.RandomNumberGenerator.Create();", "GBWF003", "System.Security.Cryptography.RandomNumberGenerator.Create()")]
	[InlineData("string value = System.IO.Path.GetRandomFileName();", "GBWF003", "System.IO.Path.GetRandomFileName()")]
	[InlineData("string value = System.IO.Path.GetTempFileName();", "GBWF003", "System.IO.Path.GetTempFileName()")]
	[InlineData("var value = new[] { 1, 2 }.Shuffle();", "GBWF003", "new[] { 1, 2 }.Shuffle()")]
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
	[InlineData("DateTime value = DateTime.UtcNow;", "'DateTime.UtcNow' reads the current time, which differs on replay; use context.CurrentUtcDateTime")]
	[InlineData("Guid value = Guid.NewGuid();", "'Guid.NewGuid' makes a different identifier on every replay; use context.NewGuid()")]
	[InlineData("Random value = new Random();", "'new Random' draws values the history does not record; use context.NewGuid() or draw the value in a step")]
	// A seeded sequence is the same only while the runtime keeps its algorithm, so the message promises no difference.
	[InlineData("Random value = new Random(1);", "'new Random' draws values the history does not record; use context.NewGuid() or draw the value in a step")]
	public async Task Message_NamesTheSubstitute(string statement, string message)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(message, Assert.Single(findings).Message);
	}

	/// <summary>
	/// The replay safe members, values that do not depend on the run and names of members are not reported.
	/// </summary>
	/// <param name="statement">The statement in the workflow.</param>
	[Theory]
	[InlineData("DateTime value = context.CurrentUtcDateTime;")]
	[InlineData("Guid value = context.NewGuid();")]
	[InlineData("DateTime value = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(1);")]
	[InlineData("DateTime value = DateTime.MinValue;")]
	[InlineData("Guid value = Guid.Parse(Guid.Empty.ToString());")]
	[InlineData("var value = TimeProvider.System.GetElapsedTime(1L, 2L);")]
	[InlineData("var value = System.Diagnostics.Stopwatch.GetElapsedTime(1L, 2L);")]
	[InlineData("Random value = Source();")]
	[InlineData("string value = System.IO.Path.Combine(\"a\", \"b\");")]
	[InlineData("string value = nameof(DateTime.UtcNow) + nameof(Guid.NewGuid);")]
	public async Task SafeConstruct_InWorkflow_IsNotReported(string statement)
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			AnalyzerHarness.InWorkflow(statement, MEMBERS),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}

	/// <summary>
	/// The same constructs in a step or in ordinary code are not reported.
	/// </summary>
	[Fact]
	public async Task ListedConstructs_OutsideAWorkflow_AreNotReported()
	{
		IReadOnlyList<Finding> findings = await AnalyzerHarness.AnalyzeAsync(
			"""
			public sealed class Charge : StepBase<Payload, Answer>
			{
				protected override Task<Answer> RunAsync(StepRunContext context, Payload input)
				{
					DateTime now = DateTime.UtcNow;
					Guid id = Guid.NewGuid();
					int number = Random.Shared.Next();
					return Task.FromResult(new Answer());
				}
			}

			public static class Ordinary
			{
				public static string Run() => DateTime.Now.ToString() + Guid.NewGuid() + new Random().Next() + Environment.TickCount;
			}
			""",
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(findings);
	}
}
