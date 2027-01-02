// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Check;
using GoldBull.AgentDotNet.Execution.Coverage;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Execution.Testing;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Runs Stryker.NET on the changed files and lists the mutants that no test catches.
/// </summary>
/// <remarks>
/// <para>
/// Only the changed C# files of projects that are not test projects are mutated, one project after the other, with the
/// test projects that reference it directly. The tool runs behind the command prefix and under the parallelism cap, and
/// its output folder below the state folder is removed afterwards.
/// </para>
/// <para>
/// The tool is the local tool <c>dotnet-stryker</c> of the workspace's tool manifest; without it nothing is mutated.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first use.
/// </para>
/// </remarks>
public sealed class MutantCheck
{
	private const int MAX_SURVIVORS = 30;
	private const string REPORT = "mutation-report.json";

	private readonly GitChangeSource _changes = new();

	/// <summary>
	/// Mutates the changed files and runs their tests.
	/// </summary>
	/// <param name="request">What to mutate and how.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<MutantReport> RunAsync(MutantCheckRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string directory = Path.GetFullPath(request.Directory);
		GitChangeResult changes = await _changes.ReadAsync(directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
		if (!changes.Succeeded)
		{
			return NotRun(changes.Failure);
		}

		string root = changes.WorkTreeRoot;
		if (CheckService.FindSolution(directory, request.SolutionPath, root, out string? problem) is not string solution)
		{
			return NotRun(problem!, root);
		}

		// The tool rewrites assemblies on disk, so nothing that builds or tests may be beside it.
		using WorkTreeLock gate = await WorkTreeLock.AcquireAsync(root, request.Settings, cancellationToken).ConfigureAwait(false);
		if (gate.Failure is not null)
		{
			return NotRun(gate.Failure, root);
		}

		if (gate.Waited)
		{
			changes = await _changes.ReadAsync(directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
			if (!changes.Succeeded)
			{
				return NotRun(changes.Failure);
			}
		}

		ProjectMap map = ProjectMap.Load(solution, root, cancellationToken);
		CheckOutcome outcome = map.IsComplete ? CheckOutcome.Clean : CheckOutcome.Unknown;
		string? detail = map.IsComplete ? null : "Some projects could not be evaluated, so not every changed file may be mutated.";
		(string Project, string[] Files)[] changed =
		[
			.. map.Analyze(changes.Files).Projects
				.Where(project => project.IsOwner && !map.IsTestProject(project.ProjectPath))
				.Select(static project => (
					project.ProjectPath,
					Files: project.ChangedFiles
						.Where(static file => Path.GetExtension(file).Equals(".cs", StringComparison.OrdinalIgnoreCase) && File.Exists(file))
						.ToArray()))
				.Where(static project => project.Files.Length > 0)
				.OrderBy(static project => project.ProjectPath, StringComparer.Ordinal),
		];
		if (changed.Length == 0)
		{
			return new MutantReport
			{
				Outcome = outcome,
				Detail = detail ?? "No C# file outside the test projects changed, so no mutant was tested.",
				WorkspaceRoot = root,
			};
		}

		string state = Path.Join(request.StateFolder ?? CheckService.DefaultStateFolder(solution, request.Settings.Configuration), "mutants");
		List<MutantProjectResult> results = [];
		foreach ((string project, string[] files) in changed)
		{
			string[] tests = [.. map.DependantsOf(project).Where(map.IsTestProject)];
			MutantProjectResult result = tests.Length == 0
				? new MutantProjectResult
				{
					Project = project,
					Outcome = CheckOutcome.Unknown,
					Detail = "No test project references it directly, so no mutant was tested.",
				}
				: await MutateAsync(request.Settings, root, project, files, tests, state, cancellationToken).ConfigureAwait(false);
			results.Add(result);
			outcome = CheckOutcomeRules.Combine(outcome, result.Outcome);
		}

		return new MutantReport { Outcome = outcome, Detail = detail, WorkspaceRoot = root, Projects = results };
	}

	private static async Task<MutantProjectResult> MutateAsync(
		ExecutionSettings settings,
		string root,
		string project,
		string[] files,
		string[] tests,
		string state,
		CancellationToken cancellationToken)
	{
		string id = Guid.NewGuid().ToString("N")[..8];
		string output = Path.Join(state, "output", id);
		string log = Path.Join(state, "logs", id + ".log");
		try
		{
			Directory.CreateDirectory(output);
			Directory.CreateDirectory(Path.GetDirectoryName(log)!);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new MutantProjectResult { Project = project, Outcome = CheckOutcome.NotRun, Detail = SecretRedactor.Redact(exception.Message) };
		}

		try
		{
			ProcessResult process = await new ProcessRunner(settings)
				.RunDotnetAsync(Arguments(settings, project, files, tests, output), Path.GetDirectoryName(tests[0])!, log, cancellationToken: cancellationToken)
				.ConfigureAwait(false);
			MutantProjectResult result = new() { Project = project, Outcome = CheckOutcome.NotRun, LogPath = log };
			if (process.ExitCode is not int exitCode)
			{
				return result with { Detail = SecretRedactor.Redact(process.Failure ?? "The mutation run did not run."), LogPath = null };
			}

			if (Directory.EnumerateFiles(output, REPORT, SearchOption.AllDirectories).FirstOrDefault() is not string report)
			{
				return result with
				{
					Detail = string.Create(
						CultureInfo.InvariantCulture,
						$"The mutation tool ended with exit code {exitCode} and wrote no report; it must be in the tool manifest and restored. See the log."),
				};
			}

			(int tested, IReadOnlyList<string> survivors, bool incomplete) = StrykerReportReader.Read(
				await File.ReadAllBytesAsync(report, cancellationToken).ConfigureAwait(false),
				root);

			// A survivor counts whatever else happened; without one, only a complete run with a mutant is clean.
			(CheckOutcome outcome, string? detail) = (survivors.Count, exitCode, incomplete, tested) switch
			{
				( > 0, _, _, _) => (CheckOutcome.Findings, (string?)null),
				(_, not 0, _, _) => (CheckOutcome.NotRun, "The mutation tool failed; see the log."),
				(_, _, true, _) => (CheckOutcome.Unknown, "Some mutants were not tested."),
				(_, _, _, 0) => (CheckOutcome.Unknown, "No mutant was tested in the changed files, so nothing is known about their tests."),
				_ => (CheckOutcome.Clean, null),
			};
			return result with
			{
				Outcome = outcome,
				Detail = detail,
				Tested = tested,
				Survivors = [.. survivors.Take(MAX_SURVIVORS)],
				OmittedSurvivors = Math.Max(0, survivors.Count - MAX_SURVIVORS),
			};
		}
		catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
		{
			return new MutantProjectResult
			{
				Project = project,
				Outcome = CheckOutcome.Unknown,
				Detail = "The report of the mutation tool cannot be read.",
				LogPath = log,
			};
		}
		finally
		{
			Remove(output);
		}
	}

	private static List<string> Arguments(ExecutionSettings settings, string project, string[] files, string[] tests, string output)
	{
		List<string> arguments =
		[
			"tool", "run", "dotnet-stryker",
			"--project", Path.GetFileName(project),
			"--reporter", "json",
			"--output", output,
			"--configuration", settings.Configuration,
			"--skip-version-check",
		];
		foreach (string test in tests)
		{
			arguments.Add("--test-project");
			arguments.Add(test);
		}

		foreach (string file in files)
		{
			arguments.Add("--mutate");
			arguments.Add(Glob(Path.GetDirectoryName(project)!, file));
		}

		// A project that can write a test report runs on Microsoft.Testing.Platform, which Stryker does not assume.
		if (TestProjectFacts.Read(tests[0]).ReportOption is not null)
		{
			arguments.Add("--test-runner");
			arguments.Add("mtp");
		}

		if (settings.MaxParallelism is int cap)
		{
			arguments.Add("--concurrency");
			arguments.Add(cap.ToString(CultureInfo.InvariantCulture));
		}

		return arguments;
	}

	// Brackets, braces and stars mean something in a glob, and a file name may hold some of them.
	private static string Glob(string folder, string file)
	{
		string relative = Path.GetRelativePath(folder, file).Replace('\\', '/');
		if (relative.StartsWith("../", StringComparison.Ordinal))
		{
			relative = Path.GetFileName(file);
		}

		return "**/" + string.Create(relative.Length, relative, static (span, value) =>
		{
			for (int index = 0; index < value.Length; index++)
			{
				span[index] = value[index] is '[' or ']' or '{' or '}' or '*' or '!' ? '?' : value[index];
			}
		});
	}

	private static void Remove(string folder)
	{
		try
		{
			Directory.Delete(folder, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// What cannot be removed stays in the state folder.
		}
	}

	private static MutantReport NotRun(string detail, string? root = null)
		=> new() { Outcome = CheckOutcome.NotRun, Detail = SecretRedactor.Redact(detail), WorkspaceRoot = root };
}
