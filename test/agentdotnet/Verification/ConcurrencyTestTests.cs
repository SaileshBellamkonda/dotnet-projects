// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// Tests of <see cref="ConcurrencyTest"/> against the rewritten form of this assembly.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConcurrencyTestTests : IDisposable
{
	private readonly string _directory = Directory.CreateTempSubdirectory("concurrency-").FullName;

	public void Dispose() => Directory.Delete(_directory, recursive: true);

	[Fact]
	public async Task RunAsync_SeededRace_FailsWithATraceThatReplays()
	{
		Func<Task> scenario = async () =>
		{
			int counter = 0;
			async Task IncrementAsync()
			{
				int read = counter;
				await Task.Yield();
				counter = read + 1;
			}

			await Task.WhenAll(IncrementAsync(), IncrementAsync()).ConfigureAwait(true);
			if (counter != 2)
			{
				throw new InvalidOperationException("lost update");
			}
		};

		ConcurrencyTestResult found = await ConcurrencyTest.RunAsync(scenario, Options(), TestContext.Current.CancellationToken);

		Assert.Equal(ConcurrencyVerdict.Failed, found.Verdict);
		Assert.Contains(found.Bugs, bug => bug.Contains("lost update", StringComparison.Ordinal));
		Assert.True(File.Exists(found.TracePath));

		ConcurrencyTestResult replayed = await ConcurrencyTest.RunAsync(
			scenario,
			Options() with { ReplayTracePath = found.TracePath },
			TestContext.Current.CancellationToken);

		Assert.True(replayed.Replayed);
		Assert.Equal(ConcurrencyVerdict.Failed, replayed.Verdict);
		Assert.Equal(found.TracePath, replayed.TracePath);
		Assert.Contains(replayed.Bugs, bug => bug.Contains("lost update", StringComparison.Ordinal));

		// A replay that finds nothing covers one schedule only.
		ConcurrencyTestResult other = await ConcurrencyTest.RunAsync(
			async () => await Task.Yield(),
			Options() with { ReplayTracePath = found.TracePath },
			TestContext.Current.CancellationToken);

		Assert.NotEqual(ConcurrencyVerdict.Passed, other.Verdict);
	}

	[Fact]
	public async Task RunAsync_CorrectScenario_PassesAndWritesTheReport()
	{
		ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(
			async () =>
			{
				int counter = 0;
				async Task IncrementAsync()
				{
					await Task.Yield();
					_ = Interlocked.Increment(ref counter);
				}

				await Task.WhenAll(IncrementAsync(), IncrementAsync()).ConfigureAwait(true);
				Assert.Equal(2, counter);
			},
			Options(),
			TestContext.Current.CancellationToken);

		Assert.Equal(ConcurrencyVerdict.Passed, result.Verdict);
		Assert.Empty(result.Reasons);
		Assert.Null(result.TracePath);
		Assert.Equal(100, result.Iterations);
		string name = $"{typeof(ConcurrencyTestTests).FullName}.{nameof(RunAsync_CorrectScenario_PassesAndWritesTheReport)}";
		Assert.Equal(name, result.TestName);

		using JsonDocument report = await ReadReportAsync(result);
		Assert.Equal(1, report.RootElement.GetProperty("version").GetInt32());
		Assert.Equal(name, report.RootElement.GetProperty("testName").GetString());
		Assert.Equal("passed", report.RootElement.GetProperty("verdict").GetString());
		Assert.Equal(JsonValueKind.Null, report.RootElement.GetProperty("tracePath").ValueKind);
	}

	[Fact]
	public async Task RunAsync_ScenarioThatWasNotRewritten_IsIncomplete()
	{
		// The method of the scenario is in the base library, which Coyote does not rewrite.
		ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(
			(Action)GC.WaitForPendingFinalizers,
			Options(),
			TestContext.Current.CancellationToken);

		Assert.Equal(ConcurrencyVerdict.Incomplete, result.Verdict);
		Assert.Contains("TestAssemblyNotRewritten", result.Reasons);

		using JsonDocument report = await ReadReportAsync(result);
		Assert.Equal("incomplete", report.RootElement.GetProperty("verdict").GetString());
	}

	[Fact]
	public async Task RunAsync_NothingToSchedule_IsIncomplete()
	{
		ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(
			() => { },
			Options(),
			TestContext.Current.CancellationToken);

		Assert.Equal(ConcurrencyVerdict.Incomplete, result.Verdict);
		Assert.Contains("NoSchedulingDecisions", result.Reasons);
	}

	[Fact]
	public async Task RunAsync_StepBoundReached_IsIncomplete()
	{
		ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(
			async () =>
			{
				static async Task SpinAsync()
				{
					for (int i = 0; i < 200; i++)
					{
						await Task.Yield();
					}
				}

				await Task.WhenAll(SpinAsync(), SpinAsync()).ConfigureAwait(true);
			},
			Options() with { MaxSchedulingSteps = 5 },
			TestContext.Current.CancellationToken);

		Assert.Equal(ConcurrencyVerdict.Incomplete, result.Verdict);
		Assert.Contains("TruncatedExecutionPaths", result.Reasons);
	}

	[Fact]
	public async Task RunAsync_ReportFolderFromTheEnvironment_ReceivesTheReport()
	{
		string? previous = Environment.GetEnvironmentVariable("AGENTDOTNET_REPORT_DIR");
		Environment.SetEnvironmentVariable("AGENTDOTNET_REPORT_DIR", _directory);
		try
		{
			ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(
				() => { },
				Options() with { ReportDirectory = null, TestName = "Named.Test" },
				TestContext.Current.CancellationToken);

			Assert.Equal(Path.GetFullPath(_directory), Path.GetDirectoryName(result.ReportPath));
			Assert.StartsWith("Named.Test.", Path.GetFileName(result.ReportPath), StringComparison.Ordinal);
		}
		finally
		{
			Environment.SetEnvironmentVariable("AGENTDOTNET_REPORT_DIR", previous);
		}
	}

	// A long test name is shortened from the front in the file name; the reported path has to stay the file itself.
	[Fact]
	public async Task RunAsync_LongTestName_ReportsATracePathThatReplays()
	{
		string name = "Some.Quite.Long.Namespace.That.Goes.On.And.On.SeatMapTests.Reserve_TwoCallersAtOnce_SellsOneSeatOnlyOnce";
		Func<Task> scenario = static () => throw new InvalidOperationException("sold twice");

		ConcurrencyTestResult found = await ConcurrencyTest.RunAsync(
			scenario, Options() with { TestName = name }, TestContext.Current.CancellationToken);

		Assert.NotNull(found.TracePath);
		Assert.True(File.Exists(found.TracePath));
		Assert.StartsWith(name[^80..] + ".", Path.GetFileName(found.TracePath), StringComparison.Ordinal);

		ConcurrencyTestResult replayed = await ConcurrencyTest.RunAsync(
			scenario, Options() with { TestName = name, ReplayTracePath = found.TracePath }, TestContext.Current.CancellationToken);

		Assert.True(replayed.Replayed);
		Assert.Equal(ConcurrencyVerdict.Failed, replayed.Verdict);
	}

	[Fact]
	public async Task RunAsync_FileThatIsNoTrace_Throws()
	{
		string path = Path.Combine(_directory, "broken.coyote-trace");
		await File.WriteAllTextAsync(path, "{}", TestContext.Current.CancellationToken);

		_ = await Assert.ThrowsAsync<InvalidDataException>(() => ConcurrencyTest.RunAsync(
			() => { },
			Options() with { ReplayTracePath = path },
			TestContext.Current.CancellationToken));
	}

	private static async Task<JsonDocument> ReadReportAsync(ConcurrencyTestResult result)
	{
		Assert.NotNull(result.ReportPath);
		return JsonDocument.Parse(await File.ReadAllBytesAsync(result.ReportPath, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	private ConcurrencyTestOptions Options() => new() { Iterations = 100, Seed = 1, ReportDirectory = _directory };
}
