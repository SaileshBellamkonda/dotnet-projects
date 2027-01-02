// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Check;
using GoldBull.AgentDotNet.Execution.Coverage;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Execution.Selection;
using GoldBull.AgentDotNet.Execution.Verify;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Selects the test projects that a change affects, builds them and runs them.
/// </summary>
/// <remarks>
/// <para>
/// The solution is restored before the selection, because a project that is not restored widens it. The selected projects
/// are built first, so that a build that fails is reported with its errors and not as tests that did not run.
/// </para>
/// <para>
/// A changed project file that the solution does not hold is never clean: the outcome is at best unknown.
/// </para>
/// <para>
/// Where a coverage map of a test project is current, the test classes that it proves unrelated to the change are left out.
/// See <see cref="BuildCoverageMapAsync"/>.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first use.
/// </para>
/// </remarks>
public sealed class AffectedTestService
{
	private const int GATE_EXIT_CODE = 75;
	private const int MAX_NAMED = 3;

	private readonly GitChangeSource _changes = new();

	/// <summary>
	/// Selects and, unless only the list is wanted, runs the affected tests.
	/// </summary>
	/// <param name="request">What to select and how to run it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public Task<AffectedTestReport> RunAsync(AffectedTestRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync(request, false, cancellationToken);
	}

	// A caller that holds the lock of the work tree says so, because the lock is not reentrant.
	internal async Task<AffectedTestReport> RunAsync(AffectedTestRequest request, bool locked, CancellationToken cancellationToken)
	{

		GitChangeResult changes = await _changes.ReadAsync(request.Directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
		if (!changes.Succeeded)
		{
			return NotRun(changes.Failure);
		}

		string root = changes.WorkTreeRoot;
		if (CheckService.FindSolution(request.Directory, request.SolutionPath, root, out string? problem) is not string solution)
		{
			return NotRun(problem!, root);
		}

		using WorkTreeLock gate = locked
			? WorkTreeLock.None
			: await WorkTreeLock.AcquireAsync(root, request.Settings, cancellationToken).ConfigureAwait(false);
		if (gate.Failure is not null)
		{
			return NotRun(gate.Failure, root);
		}

		if (gate.Waited)
		{
			changes = await _changes.ReadAsync(request.Directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
			if (!changes.Succeeded)
			{
				return NotRun(changes.Failure, root);
			}
		}

		string state = Path.Join(request.StateFolder ?? CheckService.DefaultStateFolder(solution, request.Settings.Configuration), "test");
		if (request.ProjectName is not null)
		{
			return await RunNamedAsync(request, solution, root, state, changes.Files.Count, cancellationToken).ConfigureAwait(false);
		}

		if (changes.Files.Count > 0 && await RestoreAsync(request.Settings, solution, state, cancellationToken).ConfigureAwait(false) is string failure)
		{
			return NotRun(failure, root);
		}

		ChangeSet changeSet = new(
			root,
			changes.Files.Select(static file => file.Path),
			changes.Files.Where(static file => file.PreviousPath is not null).Select(static file => new FileRename(file.PreviousPath!, file.Path)));
		DetailedSelection detailed = await new AffectedTestSelector(solution, request.Settings)
			.SelectDetailedAsync(changeSet, cancellationToken)
			.ConfigureAwait(false);
		Dictionary<string, IReadOnlyList<string>> excluded = new(StringComparer.Ordinal);
		SelectionResult selection = request.UseCoverageMap
			? await NarrowAsync(detailed, request, excluded, cancellationToken).ConfigureAwait(false)
			: detailed.Selection;
		AffectedTestReport report = new()
		{
			Outcome = CheckOutcome.Clean,
			WorkspaceRoot = root,
			ChangedFiles = changes.Files.Count,
			SelectedAllReason = selection.SelectedAllReason,
			Selected = selection.Projects,
		};
		report = await RunSelectionAsync(request, solution, state, selection, excluded, report, cancellationToken).ConfigureAwait(false);
		report = NoteOutside(report, root, detailed.OutsideSolution);

		// Marked last: a listing that is clean must not read as a clean test run, and any other outcome already does not.
		return request.ListOnly && report is { Outcome: CheckOutcome.Clean, Selected.Count: > 0 }
			? report with { Outcome = CheckOutcome.NotRun, SelectionOnly = true, Detail = "Only the selection was listed; no test was run." }
			: report;
	}

	// The named project whatever the change, so neither the selection nor a coverage map applies.
	private static async Task<AffectedTestReport> RunNamedAsync(
		AffectedTestRequest request,
		string solution,
		string root,
		string state,
		int changedFiles,
		CancellationToken cancellationToken)
	{
		string name = request.ProjectName!;
		if (request.TestClass is string type && !ReplayArguments.IsTestClass(type))
		{
			return NotRun("A test class is named with its namespace, such as Namespace.Class.", root);
		}

		if (await RestoreAsync(request.Settings, solution, state, cancellationToken).ConfigureAwait(false) is string failure)
		{
			return NotRun(failure, root);
		}

		string resolved = WorkspacePath.Resolve(Path.GetFullPath(root), Path.GetFullPath(root));
		ProjectMap map = ProjectMap.Load(Path.GetFullPath(solution, resolved), resolved, false, cancellationToken);
		string? path = name.EndsWith("proj", StringComparison.OrdinalIgnoreCase)
			? WorkspacePath.Resolve(Path.GetFullPath(name, Path.GetFullPath(request.Directory)), resolved)
			: null;
		string[] found =
		[
			.. map.Projects.Where(project => map.IsTestProject(project)
				&& (path is null
					? string.Equals(Path.GetFileNameWithoutExtension(project), name, StringComparison.OrdinalIgnoreCase)
					: PathResolver.Comparer.Equals(project, path))),
		];
		if (found.Length != 1)
		{
			string shown = name.ReplaceLineEndings(" ");
			return NotRun(
				found.Length > 1
					? $"Several test projects are named '{shown}'; name one by its path."
					: $"No test project '{shown}' is in the solution" + (map.IsComplete ? "." : ", whose projects could not all be read."),
				root);
		}

		SelectionResult selection = new()
		{
			Projects = [new SelectedProject { ProjectPath = found[0], Reason = SelectionReason.ProjectChanged, Detail = "named by the caller" }],
		};
		AffectedTestReport report = new()
		{
			Outcome = CheckOutcome.Clean,
			WorkspaceRoot = root,
			ChangedFiles = changedFiles,
			Selected = selection.Projects,
		};
		report = await RunSelectionAsync(request, solution, state, selection, [], report, cancellationToken).ConfigureAwait(false);
		if (request.ListOnly)
		{
			return report with { Outcome = CheckOutcome.NotRun, SelectionOnly = true, Detail = "Only the selection was listed; no test was run." };
		}

		string scope = request.TestClass is null
			? "Only the named project was run, not the projects that the change affects."
			: "Only the named class of the named project was run, not the tests that the change affects.";
		return report with { Detail = report.Detail is null ? scope : report.Detail + "\n" + scope };
	}

	/// <summary>
	/// Records which source files each test class of the test projects of the solution executes, one coverage run for each
	/// class.
	/// </summary>
	/// <remarks>
	/// This takes minutes for a large project, so it belongs in the background or in CI. The maps are kept below
	/// <c>obj/agentdotnet</c> of the workspace. The excluded traits of the settings do not apply.
	/// </remarks>
	/// <param name="request">The workspace, the solution and how to run.</param>
	/// <param name="projects">Names of projects to map, without extension, or empty to map every test project.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report; its detail has a line for each project.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<AffectedTestReport> BuildCoverageMapAsync(
		AffectedTestRequest request,
		IReadOnlyCollection<string> projects,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(projects);

		GitChangeResult changes = await _changes.ReadAsync(request.Directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
		if (!changes.Succeeded)
		{
			return NotRun(changes.Failure);
		}

		string root = changes.WorkTreeRoot;
		if (CheckService.FindSolution(request.Directory, request.SolutionPath, root, out string? problem) is not string solution)
		{
			return NotRun(problem!, root);
		}

		root = WorkspacePath.Resolve(Path.GetFullPath(root), Path.GetFullPath(root));
		string state = Path.Join(request.StateFolder ?? CheckService.DefaultStateFolder(solution, request.Settings.Configuration), "map");
		using WorkTreeLock gate = await WorkTreeLock.AcquireAsync(root, request.Settings, cancellationToken).ConfigureAwait(false);
		if (gate.Failure is not null)
		{
			return NotRun(gate.Failure, root);
		}

		if (await RestoreAsync(request.Settings, solution, state, cancellationToken).ConfigureAwait(false) is string failure)
		{
			return NotRun(failure, root);
		}

		ProjectMap map = ProjectMap.Load(Path.GetFullPath(solution, root), root, false, cancellationToken);
		string[] wanted =
		[
			.. map.Projects.Where(project => map.IsTestProject(project)
				&& (projects.Count == 0 || projects.Contains(Path.GetFileNameWithoutExtension(project), StringComparer.OrdinalIgnoreCase))),
		];
		if (!map.IsComplete || wanted.Length == 0)
		{
			return NotRun(map.IsComplete ? "No such test project is in the solution." : "The projects could not all be read.", root);
		}

		string run = Path.Join(Path.GetFullPath(state), Guid.NewGuid().ToString("N"));
		CoverageMapBuilder builder = new(request.Settings, map, root);
		List<string> notes = [];
		bool all = true;
		for (int index = 0; index < wanted.Length; index++)
		{
			(bool stored, string note) = await builder
				.BuildAsync(wanted[index], Path.Join(run, index.ToString(CultureInfo.InvariantCulture)), cancellationToken)
				.ConfigureAwait(false);
			all &= stored;
			notes.Add(SecretRedactor.Redact($"{Path.GetRelativePath(root, wanted[index]).Replace('\\', '/')}: {note}"));
		}

		return new AffectedTestReport
		{
			Outcome = all ? CheckOutcome.Clean : CheckOutcome.NotRun,
			WorkspaceRoot = root,
			Detail = string.Join('\n', notes),
		};
	}

	// Says for each project what its map decided, and collects the classes to leave out.
	private static async Task<SelectionResult> NarrowAsync(
		DetailedSelection detailed,
		AffectedTestRequest request,
		Dictionary<string, IReadOnlyList<string>> excluded,
		CancellationToken cancellationToken)
	{
		ExecutionSettings settings = request.Settings;
		SelectionResult selection = detailed.Selection;
		if (selection.SelectedAllReason is not null)
		{
			return selection;
		}

		// Only a map makes the base worth reading.
		CoverageMapStore store = new(detailed.Root);
		IEnumerable<string> mapped = selection.Projects
			.Where(project => store.Load(project.ProjectPath, settings.Configuration) is not null)
			.SelectMany(project => detailed.Reaching.GetValueOrDefault(project.ProjectPath) ?? []);
		Dictionary<string, string> baseline = await BaselineSurfaces
			.ReadAsync(detailed.Root, request.BaseRef ?? "HEAD", mapped, cancellationToken)
			.ConfigureAwait(false);

		List<SelectedProject> projects = [];
		Dictionary<string, CoverageInput> known = new(StringComparer.Ordinal);
		foreach (SelectedProject project in selection.Projects)
		{
			HashSet<string> changed = detailed.Reaching.GetValueOrDefault(project.ProjectPath) ?? [];
			Narrowing narrowing = CoverageNarrower.Narrow(
				detailed.Map,
				detailed.Root,
				project.ProjectPath,
				settings.Configuration,
				changed,
				baseline,
				settings.IrrelevantFiles,
				known);
			if (narrowing.Excluded.Count > 0)
			{
				excluded[project.ProjectPath] = narrowing.Excluded;
			}

			projects.Add(narrowing.Note is null ? project : project with { Detail = project.Detail + "; " + narrowing.Note });
		}

		return selection with { Projects = projects };
	}

	private static async Task<AffectedTestReport> RunSelectionAsync(
		AffectedTestRequest request,
		string solution,
		string state,
		SelectionResult selection,
		Dictionary<string, IReadOnlyList<string>> excluded,
		AffectedTestReport report,
		CancellationToken cancellationToken)
	{
		if (selection.Projects.Count == 0)
		{
			return selection.SelectedAll
				? report with { Outcome = CheckOutcome.NotRun, Detail = "No test project is known, so no test was run." }
				: report with { Detail = "No test project is affected, so no test was run." };
		}

		if (request.ListOnly)
		{
			return report;
		}

		if (await BuildAsync(request, solution, report.WorkspaceRoot!, state, selection, cancellationToken).ConfigureAwait(false) is CheckReport build)
		{
			return report with { Outcome = build.Diagnostics.Outcome, Detail = "The build failed or did not run, so no test was run.", Build = build };
		}

		// Built above, so the runs build nothing and can run side by side without writing what they share.
		TestRunner runner = new(request.Settings)
		{
			ExcludedClasses = excluded,
			NoBuild = true,
			SolutionDirectory = Path.GetDirectoryName(solution),
			DurationsPath = Path.Join(state, "durations.txt"),
			StopAtFirstFailure = request.StopAtFirstFailure,
			DeferredProjects = request.DeferredProjects,
			DeferSlowerThan = request.DeferSlowerThan,
			FilterClass = request.TestClass,
			Completed = request.Progress,
		};
		TestRunResult run = await runner.RunAsync(selection, Path.Join(state, "results"), cancellationToken: cancellationToken)
			.ConfigureAwait(false);
		return report with { Outcome = run.Outcome, Detail = run.Detail, Results = run.Projects };
	}

	private static AffectedTestReport NoteOutside(AffectedTestReport report, string root, string[] outside)
	{
		if (outside.Length == 0)
		{
			return report;
		}

		// A line break in a file name would forge lines of the output.
		string names = string.Join(", ", outside.Take(MAX_NAMED).Select(file => SecretRedactor.Redact(Path.GetRelativePath(root, file).Replace('\\', '/').ReplaceLineEndings(" "))));
		if (outside.Length > MAX_NAMED)
		{
			names += string.Create(CultureInfo.InvariantCulture, $" and {outside.Length - MAX_NAMED} more");
		}

		string note = $"Not in the solution, so not checked: {names}.";
		return report with
		{
			Outcome = CheckOutcomeRules.Combine(report.Outcome, CheckOutcome.Unknown),
			Detail = report.Detail is null ? note : report.Detail + "\n" + note,
		};
	}

	// A restore that fails is left to the build, which reports its errors; only one that did not run ends here.
	private static async Task<string?> RestoreAsync(ExecutionSettings settings, string solution, string state, CancellationToken cancellationToken)
	{
		Directory.CreateDirectory(state);
		List<string> arguments = ["restore", solution, "-nodeReuse:false"];
		if (settings.MaxParallelism is int cap)
		{
			arguments.Add("-maxcpucount:" + cap.ToString(CultureInfo.InvariantCulture));
		}

		ProcessResult result = await new ProcessRunner(settings)
			.RunDotnetAsync(arguments, Path.GetDirectoryName(solution)!, Path.Join(state, "restore.log"), cancellationToken: cancellationToken)
			.ConfigureAwait(false);
		return result.ExitCode switch
		{
			null => SecretRedactor.Redact("The restore did not run: " + result.Failure),
			GATE_EXIT_CODE => "The restore did not run: the command ended with exit code 75.",
			_ => null,
		};
	}

	// Gets the errors of a build that did not succeed, or null when it did.
	private static async Task<CheckReport?> BuildAsync(
		AffectedTestRequest request,
		string solution,
		string root,
		string state,
		SelectionResult selection,
		CancellationToken cancellationToken)
	{
		BuildRequest build = new()
		{
			Projects = [.. selection.Projects.Select(static project => new ProjectInputs { Project = project.ProjectPath })],
			Collector = new SarifCollector(Path.Join(state, "records"), request.Settings.Configuration),
			OutputFolder = state,
			SolutionDirectory = Path.GetDirectoryName(solution),
		};
		BuildRunResult run = await new BuildRunner(request.Settings).BuildAsync(build, cancellationToken).ConfigureAwait(false);
		if (run.Status == BuildRunStatus.Succeeded)
		{
			return null;
		}

		CheckResult result;
		if (run.Status == BuildRunStatus.CouldNotRun)
		{
			result = new CheckResult { Status = CheckOutcome.NotRun, Detail = run.Detail };
		}
		else
		{
			CheckResult log = BuildLogReader.Read(await File.ReadAllLinesAsync(run.LogPath, cancellationToken).ConfigureAwait(false), run.ExitCode!.Value);
			result = log with { Diagnostics = [.. log.Diagnostics.Where(static diagnostic => diagnostic.Severity == BuildSeverity.Error)] };
		}

		return new CheckReport
		{
			Diagnostics = DiagnosticAggregator.Aggregate(result, request.Limits),
			WorkspaceRoot = root,
			CheckedProjects = build.Projects.Count,
			LogPath = run.LogPath,
		};
	}

	private static AffectedTestReport NotRun(string detail, string? root = null)
		=> new() { Outcome = CheckOutcome.NotRun, Detail = SecretRedactor.Redact(detail), WorkspaceRoot = root };
}
