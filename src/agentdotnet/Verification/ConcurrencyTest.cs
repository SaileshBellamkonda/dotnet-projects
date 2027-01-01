// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Coyote;
using Microsoft.Coyote.SystematicTesting;

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// Runs a concurrency scenario under many schedules with Coyote, and replays a schedule that failed.
/// </summary>
/// <remarks>
/// Coyote controls only code in assemblies that it has rewritten, including the one that holds the scenario method.
/// A scenario in an assembly that was not rewritten is <see cref="ConcurrencyVerdict.Incomplete"/>. Coyote telemetry is off.
/// </remarks>
public static class ConcurrencyTest
{
	/// <summary>
	/// Runs an asynchronous scenario.
	/// </summary>
	/// <param name="scenario">The scenario. It runs once for each schedule, so it creates its own state; a thrown exception is a bug.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result; a bug is reported there and not thrown.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="scenario"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">Thrown when the trace to replay is not a trace file.</exception>
	public static Task<ConcurrencyTestResult> RunAsync(
		Func<Task> scenario,
		ConcurrencyTestOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(scenario);
		return RunCoreAsync(scenario, configuration => TestingEngine.Create(configuration, scenario), options ?? new(), cancellationToken);
	}

	/// <summary>
	/// Runs a synchronous scenario.
	/// </summary>
	/// <param name="scenario">The scenario. It runs once for each schedule, so it creates its own state; a thrown exception is a bug.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result; a bug is reported there and not thrown.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="scenario"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidDataException">Thrown when the trace to replay is not a trace file.</exception>
	public static Task<ConcurrencyTestResult> RunAsync(
		Action scenario,
		ConcurrencyTestOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(scenario);
		return RunCoreAsync(scenario, configuration => TestingEngine.Create(configuration, scenario), options ?? new(), cancellationToken);
	}

	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The seed only picks schedules and protects nothing.")]
	private static async Task<ConcurrencyTestResult> RunCoreAsync(
		Delegate scenario,
		Func<Configuration, TestingEngine> createEngine,
		ConcurrencyTestOptions options,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		string testName = options.TestName ?? ConcurrencyArtifacts.GetTestName(scenario.Method);
		string scenarioName = scenario.Method.Name;
		string? reportDirectory = ConcurrencyArtifacts.GetSetting(options.ReportDirectory, "AGENTDOTNET_REPORT_DIR");
		ConcurrencyTrace? replay = await ConcurrencyArtifacts
			.ReadReplayAsync(options.ReplayTracePath, testName, scenarioName, cancellationToken)
			.ConfigureAwait(false);
		uint seed = options.Seed ?? (uint)Random.Shared.Next();

		Configuration configuration = Configuration.Create()
			.WithTestingIterations(options.Iterations)
			.WithRandomGeneratorSeed(seed)
			.WithStrictBoundCheckingEnabled(true)
			.WithTelemetryEnabled(false);
		if (options.MaxSchedulingSteps is uint steps)
		{
			configuration = configuration.WithMaxSchedulingSteps(steps);
		}

		if (replay is not null)
		{
			configuration = configuration.WithReproducibleTrace(replay.Trace);
		}

		using TestingEngine engine = createEngine(configuration);
		await using (cancellationToken.Register(engine.Stop).ConfigureAwait(false))
		{
			// The engine blocks its thread until the exploration ends.
			await Task.Run(engine.Run, CancellationToken.None).ConfigureAwait(false);
		}

		TestReport report = engine.TestReport;
		ExplorationVerdict explored = report.GetVerdict();
		bool failed = report.NumOfFoundBugs > 0;
		if (!failed)
		{
			cancellationToken.ThrowIfCancellationRequested();
		}

		ConcurrencyVerdict verdict = ConcurrencyVerdict.Incomplete;
		List<string> reasons = [.. explored.Reasons.Select(reason => reason.ToString())];
		if (failed)
		{
			verdict = ConcurrencyVerdict.Failed;
		}
		else if (replay is not null)
		{
			// One schedule says nothing about the others.
			reasons.Add("ReplayOnly");
		}
		else if (explored.Status == ExplorationStatus.Complete)
		{
			verdict = ConcurrencyVerdict.Passed;
		}
		else if (explored.Status == ExplorationStatus.InternalError)
		{
			reasons.Add(nameof(ExplorationStatus.InternalError));
		}

		ConcurrencyTestResult result = new()
		{
			TestName = testName,
			Verdict = verdict,
			Iterations = report.NumOfExploredFairPaths + report.NumOfExploredUnfairPaths,
			Seed = seed,
			Replayed = replay is not null,
			TracePath = replay?.Path,
			Reasons = reasons,
			Bugs = [.. report.BugReports],
		};

		// The bug is already found, so a late cancellation must not lose its trace and report.
		if (failed && replay is null && engine.ReproducibleTrace is string trace)
		{
			result = result with
			{
				TracePath = await ConcurrencyArtifacts
					.WriteTraceAsync(reportDirectory, testName, scenarioName, trace, CancellationToken.None)
					.ConfigureAwait(false),
			};
		}

		return reportDirectory is null
			? result
			: result with
			{
				ReportPath = await ConcurrencyArtifacts.WriteReportAsync(reportDirectory, result, CancellationToken.None).ConfigureAwait(false),
			};
	}
}
