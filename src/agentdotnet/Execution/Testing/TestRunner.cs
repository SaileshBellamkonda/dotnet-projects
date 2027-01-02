// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Xml;

using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Runs the selected test projects, behind the command prefix and under the parallelism cap.
/// </summary>
/// <remarks>
/// <para>
/// Each run is <c>dotnet test --project</c>, which needs the Microsoft.Testing.Platform runner in <c>global.json</c>.
/// Every run writes into a new folder, one for each project, so that no earlier report and no report of another project
/// is read.
/// </para>
/// <para>
/// Projects run side by side only where they were built before, because runs that build would write the outputs of the
/// projects that they share. The projects whose last run was shortest start first. The results keep the order of the
/// selection, whatever the order of the runs.
/// </para>
/// <para>
/// A run is clean only when it ended with the exit code 0 and its report shows at least one passed test and no failed
/// one; without a report it is unknown. The application must have registered an MSBuild with <c>MSBuildLocator</c>.
/// </para>
/// <para>
/// With <see cref="ExecutionSettings.ExcludedTraits"/> the traits are passed as <c>--filter-not-trait</c>, and no run is
/// clean: what was left out is reported as not run. Only xUnit v3 takes that option, so another project is not started,
/// rather than run with the tests that were to be left out.
/// </para>
/// </remarks>
/// <param name="settings">The command prefix, the parallelism cap and the configuration.</param>
public sealed class TestRunner(ExecutionSettings settings)
{
	private const int FAILED_TESTS = 2;
	private const int ZERO_TESTS = 8;
	private const int MAX_FAILURES = 20;
	private const int MAX_DEFAULT_PARALLEL = 4;
	private const string XUNIT_REPORT = TestProjectFacts.XUNIT_REPORT;

	// A command line of Windows holds 32767 characters, and one that goes through cmd far less.
	private const int MAX_FILTER = 24_000;
	private const int MAX_PREFIXED_FILTER = 6_000;

	/// <summary>
	/// Gets the variables of the test processes; see <see cref="ProcessRunner.Variables"/>.
	/// </summary>
	internal IReadOnlyDictionary<string, string?>? Variables { get; init; }

	/// <summary>
	/// Gets the only test method to run, which needs xUnit v3, or <see langword="null"/> to run all.
	/// </summary>
	internal string? FilterMethod { get; init; }

	/// <summary>
	/// Gets the test classes to leave out, by project path. Only classes known not to be reached belong here: every other
	/// class of the project runs.
	/// </summary>
	internal IReadOnlyDictionary<string, IReadOnlyList<string>>? ExcludedClasses { get; init; }

	/// <summary>
	/// Gets the only test class to run, which needs xUnit v3, or <see langword="null"/> to run all.
	/// </summary>
	internal string? FilterClass { get; init; }

	/// <summary>
	/// Gets whether the projects were built already, so that the runs build nothing. Only then do projects run side by side.
	/// </summary>
	internal bool NoBuild { get; init; }

	/// <summary>
	/// Gets the solution folder of the earlier build, which the runs must share to find its outputs, or
	/// <see langword="null"/>.
	/// </summary>
	internal string? SolutionDirectory { get; init; }

	/// <summary>
	/// Gets the file that keeps how long each project ran, or <see langword="null"/> to run in the order of the selection.
	/// </summary>
	internal string? DurationsPath { get; init; }

	/// <summary>
	/// Gets whether no further project is started after one with a failed test. Projects that already run are finished.
	/// </summary>
	internal bool StopAtFirstFailure { get; init; }

	/// <summary>
	/// Gets the names, without extension, of projects that are not run now.
	/// </summary>
	internal IReadOnlyCollection<string> DeferredProjects { get; init; } = [];

	/// <summary>
	/// Gets the time above which a project whose last run took longer is not run now, or <see langword="null"/>.
	/// </summary>
	internal TimeSpan? DeferSlowerThan { get; init; }

	/// <summary>
	/// Gets what is told each result as its run ends, one call at a time.
	/// </summary>
	internal Action<TestProjectResult>? Completed { get; init; }

	/// <summary>
	/// Runs the projects of a selection.
	/// </summary>
	/// <param name="selection">The selected test projects.</param>
	/// <param name="resultsFolder">The folder below which each run gets its own folder for the log and the reports.</param>
	/// <param name="deadline">How long the run of one project may take, or <see langword="null"/> for no limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the results; a selection of everything without a known project is not run.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="selection"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="resultsFolder"/> is blank.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<TestRunResult> RunAsync(
		SelectionResult selection,
		string resultsFolder,
		TimeSpan? deadline = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(selection);
		ArgumentException.ThrowIfNullOrWhiteSpace(resultsFolder);

		if (selection.Projects.Count == 0)
		{
			return selection.SelectedAll
				? new TestRunResult(CheckOutcome.NotRun, selection.SelectedAllReason, [])
				: new TestRunResult(CheckOutcome.Clean, "No test project is affected, so no test was run.", []);
		}

		string run = Path.Join(Path.GetFullPath(resultsFolder), Guid.NewGuid().ToString("N"));
		string[] projects = [.. selection.Projects.Select(static project => Path.GetFullPath(project.ProjectPath))];
		TestDurations durations = TestDurations.Load(DurationsPath);
		TestProjectResult?[] results = new TestProjectResult?[projects.Length];
		List<string> deferred = [];
		for (int index = 0; index < projects.Length; index++)
		{
			if (Deferral(projects[index], durations) is string reason)
			{
				results[index] = new TestProjectResult { Project = projects[index], Outcome = CheckOutcome.NotRun, Detail = reason };
				deferred.Add(Name(projects[index]));
			}
		}

		// A project without a recorded time comes after those with one, because it may be slow.
		(int Index, TestProjectFacts Facts)[] queue =
		[
			.. Enumerable.Range(0, projects.Length)
				.Where(index => results[index] is null)
				.OrderBy(index => durations.Find(projects[index]) ?? TimeSpan.MaxValue)
				.Select(index => (index, TestProjectFacts.Read(projects[index]))),
		];

		int parallel = Parallelism(queue.Length);

		// The cap holds for the projects together, so each one gets a share of it.
		ExecutionSettings share = parallel > 1 && settings.MaxParallelism is int cap
			? settings with { MaxParallelism = Math.Max(1, cap / parallel) }
			: settings;
		Lock sync = new();
		bool stopped = false;
		ParallelOptions options = new() { MaxDegreeOfParallelism = parallel, CancellationToken = cancellationToken };
		await Parallel.ForEachAsync(queue, options, async (entry, token) =>
		{
			lock (sync)
			{
				if (stopped)
				{
					return;
				}
			}

			string project = projects[entry.Index];
			IReadOnlyList<string> excluded = ExcludedClasses?.GetValueOrDefault(selection.Projects[entry.Index].ProjectPath) ?? [];
			string folder = Path.Join(run, entry.Index.ToString(CultureInfo.InvariantCulture));
			TestProjectResult result = await RunProjectAsync(share, project, entry.Facts, excluded, folder, deadline, token).ConfigureAwait(false);
			lock (sync)
			{
				results[entry.Index] = result;
				stopped |= StopAtFirstFailure && result.Outcome == CheckOutcome.Findings;

				// A filtered run says nothing about how long the project takes.
				if (FilterClass is null && FilterMethod is null && result is { ExitCode: 0 or FAILED_TESTS, Seconds: double seconds })
				{
					durations.Record(project, TimeSpan.FromSeconds(seconds));
				}

				Completed?.Invoke(result);
			}
		}).ConfigureAwait(false);
		durations.Save();

		List<string> unstarted = [];
		for (int index = 0; index < projects.Length; index++)
		{
			if (results[index] is null)
			{
				results[index] = new TestProjectResult { Project = projects[index], Outcome = CheckOutcome.NotRun, Detail = "Not started, because an earlier project failed." };
				unstarted.Add(Name(projects[index]));
			}
		}

		TestProjectResult[] done = [.. results.Select(static result => result!)];
		CheckOutcome outcome = done.Aggregate(CheckOutcome.Clean, static (all, result) => CheckOutcomeRules.Combine(all, result.Outcome));
		List<string> notes = [];
		string[] traits = [.. done.SelectMany(static result => result.NotRunTraits).Distinct(StringComparer.Ordinal)];
		if (traits.Length > 0)
		{
			notes.Add("Tests with these traits were not run: " + string.Join(", ", traits) + ".");
		}

		if (deferred.Count > 0)
		{
			notes.Add("Deferred, so not run: " + string.Join(", ", deferred) + ".");
		}

		if (unstarted.Count > 0)
		{
			notes.Add("Stopped at the first failure, so not run: " + string.Join(", ", unstarted) + ".");
		}

		return new TestRunResult(outcome, notes.Count == 0 ? null : string.Join('\n', notes), done);
	}

	private static string Name(string project)
		=> SecretRedactor.Redact(Path.GetFileNameWithoutExtension(project).ReplaceLineEndings(" "));

	private string? Deferral(string project, TestDurations durations)
	{
		if (DeferredProjects.Contains(Path.GetFileNameWithoutExtension(project), StringComparer.OrdinalIgnoreCase))
		{
			return "Deferred by name, so not run.";
		}

		return DeferSlowerThan is TimeSpan limit && durations.Find(project) is TimeSpan last && last > limit
			? string.Create(CultureInfo.InvariantCulture, $"Deferred, so not run: its last run took {last.TotalSeconds:0.#} s.")
			: null;
	}

	private int Parallelism(int projects)
	{
		if (!NoBuild)
		{
			return 1;
		}

		int limit = settings.MaxParallelProjects ?? Math.Clamp(Environment.ProcessorCount / 4, 1, MAX_DEFAULT_PARALLEL);
		return Math.Max(1, Math.Min(Math.Min(limit, settings.MaxParallelism ?? int.MaxValue), projects));
	}

	private async Task<TestProjectResult> RunProjectAsync(
		ExecutionSettings share,
		string project,
		TestProjectFacts facts,
		IReadOnlyList<string> excluded,
		string folder,
		TimeSpan? deadline,
		CancellationToken cancellationToken)
	{
		string log = Path.Join(folder, "test.log");
		IReadOnlyList<string> traits = settings.ExcludedTraits;
		if (traits.Count > 0 && facts.ReportOption != XUNIT_REPORT)
		{
			return new TestProjectResult
			{
				Project = project,
				Outcome = CheckOutcome.NotRun,
				Detail = "Traits can only be excluded from an xUnit v3 project, so the project was not run.",
				NotRunTraits = traits,
			};
		}

		if ((FilterMethod is not null || FilterClass is not null) && facts.ReportOption != XUNIT_REPORT)
		{
			return new TestProjectResult
			{
				Project = project,
				Outcome = CheckOutcome.NotRun,
				Detail = "A single test or class can only be run in an xUnit v3 project, so the project was not run.",
			};
		}

		try
		{
			Directory.CreateDirectory(folder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new TestProjectResult { Project = project, Outcome = CheckOutcome.NotRun, Detail = SecretRedactor.Redact(exception.Message) };
		}

		// No report file name: a project with several frameworks would write every report over the one before.
		List<string> arguments = ["test", "--project", project, "-c", settings.Configuration, "--results-directory", folder];
		if (NoBuild)
		{
			arguments.Add("--no-build");
		}

		if (SolutionDirectory is not null)
		{
			string solutionDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(SolutionDirectory)) + Path.DirectorySeparatorChar;
			arguments.Add("-p:SolutionDir=" + SarifCollector.Escape(solutionDirectory));
		}

		if (facts.ReportOption is not null)
		{
			arguments.Add(facts.ReportOption);
		}

		if (FilterClass is not null)
		{
			arguments.Add("--filter-class");
			arguments.Add(FilterClass);
		}

		if (FilterMethod is not null)
		{
			arguments.Add("--filter-method");
			arguments.Add(FilterMethod);
		}

		if (traits.Count > 0)
		{
			// One option with every value: a repeated option may be refused.
			arguments.Add("--filter-not-trait");
			arguments.AddRange(traits);
		}

		// A filter that does not fit the command line is dropped, which runs the whole project.
		bool prefixed = OperatingSystem.IsWindows() && settings.CommandPrefix.Count > 0;
		if (excluded.Count > 0
			&& facts.ReportOption == XUNIT_REPORT
			&& excluded.Sum(static name => name.Length + 1) <= (prefixed ? MAX_PREFIXED_FILTER : MAX_FILTER))
		{
			arguments.Add("--filter-not-class");
			arguments.AddRange(excluded);
		}

		ProcessRunner processes = new(share) { Variables = Variables };
		long start = Stopwatch.GetTimestamp();
		ProcessResult process = await processes
			.RunDotnetAsync(arguments, Path.GetDirectoryName(project)!, log, deadline, cancellationToken)
			.ConfigureAwait(false);
		if (process.ExitCode is not int exitCode)
		{
			return new TestProjectResult
			{
				Project = project,
				Outcome = CheckOutcome.NotRun,
				Detail = SecretRedactor.Redact(process.Failure ?? "The tests did not run."),
				NotRunTraits = traits,
				LogPath = File.Exists(log) ? log : null,
			};
		}

		TestProjectResult judged = Judge(project, exitCode, facts, ReadReports(folder, out int reports, out bool unreadable), reports, unreadable);
		return judged with
		{
			// The tests that were left out did not run, however well the others did.
			Outcome = traits.Count > 0 ? CheckOutcomeRules.Combine(judged.Outcome, CheckOutcome.NotRun) : judged.Outcome,
			NotRunTraits = traits,
			ExitCode = exitCode,
			LogPath = log,
			Seconds = Math.Round(Stopwatch.GetElapsedTime(start).TotalSeconds, 1),
		};
	}

	private static TrxSummary ReadReports(string folder, out int reports, out bool unreadable)
	{
		reports = 0;
		unreadable = false;
		int passed = 0;
		int skipped = 0;
		List<TestFailure> failures = [];
		foreach (string path in Directory.EnumerateFiles(folder, "*.trx", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
		{
			try
			{
				TrxSummary summary = TrxReader.Read(path);
				passed += summary.Passed;
				skipped += summary.Skipped;
				failures.AddRange(summary.Failures);
				reports++;
			}
			catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException)
			{
				unreadable = true;
			}
		}

		return new TrxSummary(passed, failures.Count, skipped, failures);
	}

	private static string NoReport(TestProjectFacts facts)
		=> facts.Error is null
			? "The run wrote no test report, so no test is known to have passed; reference Microsoft.Testing.Extensions.TrxReport."
			: "The project could not be evaluated, so no test report was asked for and no test is known to have passed: " + facts.Error;

	// A failure in a report counts whatever the exit code says; a pass needs the exit code and a full set of reports.
	private static TestProjectResult Judge(string project, int exitCode, TestProjectFacts facts, TrxSummary summary, int reports, bool unreadable)
	{
		bool complete = facts.ReportOption is not null && !unreadable && reports >= facts.Frameworks;
		(CheckOutcome outcome, string? detail) = (exitCode, summary.Failed) switch
		{
			(_, > 0) or (FAILED_TESTS, _) => (CheckOutcome.Findings, null),
			(ZERO_TESTS, _) => (CheckOutcome.NotRun, "The run executed no test."),
			(not 0, _) => (CheckOutcome.NotRun, $"The test command ended with exit code {exitCode.ToString(CultureInfo.InvariantCulture)}; see the log."),
			_ when facts.ReportOption is null => (CheckOutcome.Unknown, NoReport(facts)),
			_ when !complete => (CheckOutcome.Unknown, "A test report is missing or cannot be read."),
			_ when summary.Passed == 0 => (CheckOutcome.NotRun, "Every test was skipped."),
			_ => (CheckOutcome.Clean, (string?)null),
		};

		// Counts of a part of the reports would read as the counts of the run.
		bool counted = complete && reports > 0;
		return new TestProjectResult
		{
			Project = project,
			Outcome = outcome,
			Detail = detail,
			Passed = counted ? summary.Passed : null,
			Failed = counted ? summary.Failed : null,
			Skipped = counted ? summary.Skipped : null,
			Failures = [.. summary.Failures.Take(MAX_FAILURES)],
			OmittedFailures = Math.Max(0, summary.Failures.Count - MAX_FAILURES),
		};
	}
}
