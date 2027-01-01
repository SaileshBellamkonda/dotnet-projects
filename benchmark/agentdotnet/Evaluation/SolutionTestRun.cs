// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Runs the tests of every test project of a solution filter, one project at a time, so that each report and exit code
/// belongs to a known project.
/// </summary>
/// <param name="runner">Runs the commands.</param>
/// <param name="prefix">The command put before each run.</param>
/// <param name="configuration">The build configuration.</param>
/// <param name="excludedTraits">The trait filters that are left out.</param>
internal sealed class SolutionTestRun(
	ICommandRunner runner,
	IReadOnlyList<string> prefix,
	string configuration,
	IReadOnlyList<string> excludedTraits)
{
	// The build gate's code for a command it did not start.
	private const int DID_NOT_RUN = 75;

	private const int ZERO_TESTS = 8;

	/// <summary>
	/// Reads the test projects of a solution filter.
	/// </summary>
	/// <param name="filter">The solution filter file.</param>
	/// <returns>The project paths whose name ends in <c>.Tests</c>.</returns>
	public static IReadOnlyList<string> ReadTestProjects(string filter)
	{
		using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(filter));
		return
		[
			.. document.RootElement.GetProperty("solution").GetProperty("projects")
				.EnumerateArray()
				.Select(static project => project.GetString()!.Replace('\\', '/'))
				.Where(static project => project.EndsWith(".Tests.csproj", StringComparison.Ordinal)),
		];
	}

	/// <summary>
	/// Runs the projects.
	/// </summary>
	/// <param name="tree">The directory the tests run in.</param>
	/// <param name="projects">The test projects.</param>
	/// <param name="results">An empty directory for the reports.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what the run found.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the prefix did not start a run.</exception>
	public async Task<RunResult> RunAsync(
		string tree,
		IReadOnlyList<string> projects,
		string results,
		CancellationToken cancellationToken = default)
	{
		List<TestId> failed = [];
		List<TestId> skipped = [];
		List<string> broken = [];
		List<string> notRun = [];
		for (int index = 0; index < projects.Count; index++)
		{
			string project = projects[index];
			string reports = Path.Combine(results, index.ToString(CultureInfo.InvariantCulture));
			Directory.CreateDirectory(reports);
			List<string> command =
			[
				.. prefix,
				"dotnet", "test", "--project", project, "-c", configuration,
				"--results-directory", reports, "--report-xunit-trx",
			];
			foreach (string trait in excludedTraits)
			{
				command.Add("--filter-not-trait");
				command.Add(trait);
			}

			CommandResult run = await runner.RunAsync(command, tree, cancellationToken).ConfigureAwait(false);
			if (run.ExitCode == DID_NOT_RUN)
			{
				throw new InvalidOperationException($"The run of '{project}' did not start (exit code {DID_NOT_RUN}).");
			}

			List<TrxResult> rows = [.. Directory.EnumerateFiles(reports, "*.trx").SelectMany(TrxReport.Read)];
			List<TestId> failures =
			[
				.. rows.Where(static row => row.Outcome is not ("Passed" or "NotExecuted"))
					.Select(row => new TestId(project, row.Name))
					.Distinct(),
			];
			failed.AddRange(failures);
			skipped.AddRange(rows.Where(static row => row.Outcome == "NotExecuted").Select(row => new TestId(project, row.Name)).Distinct());
			if (failures.Count > 0)
			{
				continue;
			}

			if (run.ExitCode == ZERO_TESTS || (run.ExitCode == 0 && !rows.Any(static row => row.Outcome == "Passed")))
			{
				notRun.Add(project);
			}
			else if (run.ExitCode != 0)
			{
				broken.Add(project);
			}
		}

		return new RunResult { FailedTests = failed, BrokenProjects = broken, NotRunProjects = notRun, SkippedTests = skipped };
	}
}
