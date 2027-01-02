// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Xml;

using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Runs the selected test projects one after the other, behind the command prefix and under the parallelism cap.
/// </summary>
/// <remarks>
/// <para>
/// Each run is <c>dotnet test --project</c>, which needs the Microsoft.Testing.Platform runner in <c>global.json</c>.
/// Every run writes into a new folder, so that no earlier report is read.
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
		List<TestProjectResult> results = [];
		CheckOutcome outcome = CheckOutcome.Clean;
		for (int index = 0; index < selection.Projects.Count; index++)
		{
			string folder = Path.Join(run, index.ToString(CultureInfo.InvariantCulture));
			IReadOnlyList<string> excluded = ExcludedClasses?.GetValueOrDefault(selection.Projects[index].ProjectPath) ?? [];
			TestProjectResult result = await RunProjectAsync(Path.GetFullPath(selection.Projects[index].ProjectPath), excluded, folder, deadline, cancellationToken)
				.ConfigureAwait(false);
			results.Add(result);
			outcome = CheckOutcomeRules.Combine(outcome, result.Outcome);
		}

		string[] traits = [.. results.SelectMany(static result => result.NotRunTraits).Distinct(StringComparer.Ordinal)];
		string? detail = traits.Length == 0 ? null : "Tests with these traits were not run: " + string.Join(", ", traits) + ".";
		return new TestRunResult(outcome, detail, results);
	}

	private async Task<TestProjectResult> RunProjectAsync(
		string project,
		IReadOnlyList<string> excluded,
		string folder,
		TimeSpan? deadline,
		CancellationToken cancellationToken)
	{
		TestProjectFacts facts = TestProjectFacts.Read(project);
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

		if (FilterMethod is not null && facts.ReportOption != XUNIT_REPORT)
		{
			return new TestProjectResult
			{
				Project = project,
				Outcome = CheckOutcome.NotRun,
				Detail = "A single test can only be run in an xUnit v3 project, so the project was not run.",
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
		if (facts.ReportOption is not null)
		{
			arguments.Add(facts.ReportOption);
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

		ProcessRunner processes = new(settings) { Variables = Variables };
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
