// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Check;
using GoldBull.AgentDotNet.Execution.Coverage;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Execution.Testing;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Runs the property and concurrency tests and reports every failure with the commands that replay it.
/// </summary>
/// <remarks>
/// <para>
/// Each project runs through <see cref="TestRunner"/>, so behind the command prefix and under the parallelism cap, which
/// is also given to CsCheck as <c>CsCheck_Threads</c>. The seed and the trace to replay are set on the test process; ones
/// that the caller's environment already holds are removed.
/// </para>
/// <para>
/// The concurrency reports and traces are written into a new folder below <c>.agentdotnet</c> in the workspace, which
/// git ignores, because only a trace inside the workspace can be replayed.
/// </para>
/// <para>
/// Without a project, a changed project file that the solution does not hold is never clean: the outcome is at best
/// unknown.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first use.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
public sealed class VerifyService
{
	private const string WORK_FOLDER = ".agentdotnet";
	private const string REPLAY_ONLY = "ReplayOnly";
	private const int MAX_CONCURRENCY = 20;

	private readonly GitChangeSource _changes = new();
	private readonly AffectedTestService _affected = new();

	/// <summary>
	/// Determines why the values of a replay cannot be used.
	/// </summary>
	/// <param name="project">The test project, or <see langword="null"/>.</param>
	/// <param name="test">The test method, or <see langword="null"/>.</param>
	/// <param name="seed">The CsCheck seed, or <see langword="null"/>.</param>
	/// <param name="trace">The Coyote trace file, or <see langword="null"/>.</param>
	/// <returns>The problem, or <see langword="null"/> when the values can be used.</returns>
	public static string? FindProblem(string? project, string? test, string? seed, string? trace)
	{
		if (test is not null && !ReplayArguments.IsTestMethod(test))
		{
			return "A test is named by its class and method, such as Namespace.Class.Method.";
		}

		if (seed is not null && !CsCheckFailureReader.SeedText().IsMatch(seed))
		{
			return "A seed holds up to 32 letters, digits, '_' and '-'.";
		}

		// A seed applies to every property of a process, so a replay runs one method only.
		return (seed is not null || trace is not null) && (project is null || test is null)
			? "A seed or a trace is replayed with the project and the test it belongs to."
			: null;
	}

	/// <summary>
	/// Runs the tests and reads their property and concurrency failures.
	/// </summary>
	/// <param name="request">What to run and how.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<VerifyReport> RunAsync(VerifyRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (FindProblem(request.ProjectPath, request.Test, request.Seed, request.TracePath) is string problem)
		{
			return NotRun(problem);
		}

		string directory = Path.GetFullPath(request.Directory);
		string root;
		IReadOnlyList<string> projects;
		CheckOutcome outcome = CheckOutcome.Clean;
		string? detail = null;
		if (request.ProjectPath is null)
		{
			AffectedTestReport selection = await _affected.RunAsync(
				new AffectedTestRequest
				{
					Directory = directory,
					SolutionPath = request.SolutionPath,
					BaseRef = request.BaseRef,
					Settings = request.Settings,
					StateFolder = request.StateFolder,
					ListOnly = true,
				},
				cancellationToken).ConfigureAwait(false);
			if (selection.WorkspaceRoot is null || selection.Selected.Count == 0)
			{
				return NotRun(selection.Detail ?? "No test project is affected, so no test was run.", selection.WorkspaceRoot);
			}

			// A selection that is not clean, such as one that left out a project, bounds what the runs can show.
			if (selection is { SelectionOnly: false, Outcome: not CheckOutcome.Clean })
			{
				outcome = selection.Outcome;
				detail = selection.Detail;
			}

			root = selection.WorkspaceRoot;
			projects = [.. selection.Selected.Select(static project => project.ProjectPath)];
		}
		else
		{
			GitChangeResult changes = await _changes.ReadAsync(directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
			if (!changes.Succeeded)
			{
				return NotRun(changes.Failure);
			}

			root = changes.WorkTreeRoot;
			if (FileWithin(root, request.ProjectPath, directory) is not string project)
			{
				return NotRun("The project is not a file inside the workspace.", root);
			}

			projects = [project];
		}

		string? trace = null;
		if (request.TracePath is not null)
		{
			trace = FileWithin(root, request.TracePath, directory);
			if (trace is null)
			{
				return NotRun("The trace is not a file inside the workspace.", root);
			}
		}

		if (CreateReportFolder(root, out string? failure) is not string reports)
		{
			return NotRun(failure!, root);
		}

		string state = Path.Join(request.StateFolder ?? CheckService.DefaultStateFolder(root, request.Settings.Configuration), "verify");
		// A mutation run or a coverage map rewrites the assemblies these tests load.
		using IDisposable? held = new CoverageMapStore(root).Lock(exclusive: false);
		if (held is null)
		{
			return NotRun("A mutation run or a coverage map is rewriting build outputs, or the lock below obj/agentdotnet cannot be made, so no test was run.", root);
		}

		List<VerifyProjectResult> results = [];
		for (int index = 0; index < projects.Count; index++)
		{
			string folder = Path.Join(reports, index.ToString(CultureInfo.InvariantCulture));
			VerifyProjectResult result = await VerifyProjectAsync(request, root, projects[index], trace, folder, state, cancellationToken)
				.ConfigureAwait(false);
			results.Add(result);
			outcome = CheckOutcomeRules.Combine(outcome, result.Outcome);
		}

		return new VerifyReport
		{
			Outcome = outcome,
			Evidence = Label(outcome),
			Detail = detail,
			WorkspaceRoot = root,
			Projects = results,
		};
	}

	private static async Task<VerifyProjectResult> VerifyProjectAsync(
		VerifyRequest request,
		string root,
		string project,
		string? trace,
		string reports,
		string state,
		CancellationToken cancellationToken)
	{
		Dictionary<string, string?> variables = new(StringComparer.Ordinal)
		{
			["CsCheck_Seed"] = request.Seed,
			["AGENTDOTNET_REPLAY_TRACE"] = trace,
			["AGENTDOTNET_REPORT_DIR"] = reports,
		};
		if (request.Settings.MaxParallelism is int cap)
		{
			variables["CsCheck_Threads"] = cap.ToString(CultureInfo.InvariantCulture);
		}

		TestRunner runner = new(request.Settings) { Variables = variables, FilterMethod = request.Test };
		SelectionResult selection = new()
		{
			Projects = [new SelectedProject { ProjectPath = project, Reason = SelectionReason.ProjectChanged, Detail = "verify" }],
		};
		TestProjectResult run = (await runner.RunAsync(selection, Path.Join(state, "results"), cancellationToken: cancellationToken)
			.ConfigureAwait(false)).Projects[0];
		IReadOnlyList<CoyoteResult> concurrency = await CoyoteReportReader.ReadFolderAsync(reports, project, root, cancellationToken)
			.ConfigureAwait(false);

		CheckOutcome outcome = run.Outcome;
		string? detail = run.Detail;
		if (outcome == CheckOutcome.Clean && run.Passed is null)
		{
			outcome = CheckOutcome.Unknown;
			detail = "The run gave no readable report, so what it executed is not known.";
		}

		foreach (CoyoteResult result in concurrency)
		{
			outcome = CheckOutcomeRules.Combine(outcome, result.Verdict switch
			{
				CoyoteVerdict.Passed => CheckOutcome.Clean,
				CoyoteVerdict.Failed => CheckOutcome.Findings,
				_ => CheckOutcome.Unknown,
			});
		}

		if (trace is not null && !concurrency.Any(result => Replayed(result, trace)))
		{
			outcome = CheckOutcomeRules.Combine(outcome, CheckOutcome.Unknown);
			detail = "No test reported a replay of the trace, so the run says nothing about it.";
		}
		else if (request.Seed is not null && outcome == CheckOutcome.Clean)
		{
			detail = "The replay did not fail. This does not show a fix: a SampleParallel failure may not reproduce.";
		}

		CsCheckFailure[] properties =
		[
			.. run.Failures.Select(failure => CsCheckFailureReader.Read(failure, project)).OfType<CsCheckFailure>(),
		];
		CoyoteResult[] shown = [.. concurrency.OrderBy(Order).Take(MAX_CONCURRENCY)];

		return new VerifyProjectResult
		{
			Project = project,
			Outcome = outcome,
			Evidence = Label(outcome),
			Detail = detail,
			Passed = run.Passed,
			Failed = run.Failed,
			Skipped = run.Skipped,
			Failures = run.Failures,
			OmittedFailures = run.OmittedFailures,
			Properties = properties,
			Concurrency = shown,
			OmittedConcurrency = concurrency.Count - shown.Length,
			LogPath = run.LogPath,
		};
	}

	private static bool Replayed(CoyoteResult result, string trace)
		=> result.Reasons.Contains(REPLAY_ONLY)
			|| (result.Verdict == CoyoteVerdict.Failed && PathResolver.Comparer.Equals(result.TracePath, trace));

	// What needs attention first, so that the cap cuts the passes.
	private static int Order(CoyoteResult result) => result.Verdict switch
	{
		CoyoteVerdict.Failed => 0,
		CoyoteVerdict.Unknown => 1,
		CoyoteVerdict.Incomplete => 2,
		_ => 3,
	};

	private static VerifyEvidence Label(CheckOutcome outcome)
		=> outcome is CheckOutcome.Clean or CheckOutcome.Findings ? VerifyEvidence.Tested : VerifyEvidence.Unverified;

	private static string? FileWithin(string root, string path, string directory)
	{
		try
		{
			return WorkspacePath.TryResolveWithin(root, Path.GetFullPath(path, directory), out string? fullPath) && File.Exists(fullPath)
				? fullPath
				: null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			return null;
		}
	}

	// A new folder in the workspace that git does not see, so that it does not count as a change.
	private static string? CreateReportFolder(string root, out string? failure)
	{
		failure = null;
		try
		{
			if (!WorkspacePath.TryResolveWithin(root, WORK_FOLDER, out string? work))
			{
				failure = $"The folder {WORK_FOLDER} leads out of the workspace.";
				return null;
			}

			string folder = Path.Join(work, "verify", Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			string ignore = Path.Join(work, ".gitignore");
			if (!File.Exists(ignore))
			{
				File.WriteAllText(ignore, "*\n");
			}

			return folder;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			failure = exception.Message;
			return null;
		}
	}

	private static VerifyReport NotRun(string detail, string? root = null)
		=> new() { Outcome = CheckOutcome.NotRun, Detail = SecretRedactor.Redact(detail), WorkspaceRoot = root };
}
