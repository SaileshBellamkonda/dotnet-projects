// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Check;

/// <summary>
/// Builds the projects that a change reaches and reports their diagnostics.
/// </summary>
/// <remarks>
/// <para>
/// The check is clean only when git listed the changes, every project was loaded and every checked project left a
/// current SARIF log without a finding.
/// </para>
/// <para>
/// A changed file that belongs to no project is listed and counted in the detail, but not checked. A changed project file
/// that the solution does not hold makes the check unknown.
/// </para>
/// <para>
/// A check that builds first waits for other commands of this tool on the same work tree; see
/// <see cref="ExecutionSettings.LockWait"/>.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first check.
/// </para>
/// </remarks>
public sealed class CheckService
{
	private const int MAX_UNOWNED = 10;

	private readonly GitChangeSource _changes = new();

	/// <summary>
	/// Checks the change of a workspace.
	/// </summary>
	/// <param name="request">What to check and how.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report; a check that could not run has the outcome <see cref="CheckOutcome.NotRun"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<CheckReport> CheckAsync(CheckRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		GitChangeResult changes = await _changes.ReadAsync(request.Directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
		if (!changes.Succeeded)
		{
			return NotRun(request, changes.Failure);
		}

		string root = changes.WorkTreeRoot;
		if (FindSolution(request.Directory, request.SolutionPath, root, out string? problem) is not string solution)
		{
			return NotRun(request, problem!, root);
		}

		// A tree without a change builds nothing, so it does not wait for another command.
		using WorkTreeLock gate = changes.Files.Count == 0
			? WorkTreeLock.None
			: await WorkTreeLock.AcquireAsync(root, request.Settings, cancellationToken).ConfigureAwait(false);
		if (gate.Failure is not null)
		{
			return NotRun(request, gate.Failure, root);
		}

		// The tree may have changed during the wait, and the check must cover what is there now.
		if (gate.Waited)
		{
			changes = await _changes.ReadAsync(request.Directory, request.BaseRef, cancellationToken).ConfigureAwait(false);
			if (!changes.Succeeded)
			{
				return NotRun(request, changes.Failure, root);
			}
		}

		bool gone = changes.Files
			.SelectMany(static change => new[] { change.Path, change.PreviousPath })
			.OfType<string>()
			.Any(ProjectMap.IsGone);
		ProjectMap map = ProjectMap.Load(solution, root, gone, cancellationToken);
		ProjectDiagnostics[] unloaded =
		[
			.. map.Failures.Select(static failure => new ProjectDiagnostics
			{
				Project = failure.ProjectPath,
				Status = CheckOutcome.Unknown,
				Detail = "The project could not be loaded: " + failure.Message,
			}),
		];
		if (map.Projects.Count == 0)
		{
			return Report(request, new CheckResult { Status = CheckOutcome.NotRun, Detail = "No project could be loaded.", Projects = unloaded }, root, changes.Files.Count);
		}

		List<ProjectInputs> inputs = Select(map, changes.Files, out string[] unowned);
		string[] outside = map.FindOutsideSolution(changes.Files.Select(static change => change.Path));
		unowned = [.. unowned.Except(outside)];
		unloaded =
		[
			.. unloaded,
			.. outside.Select(static project => new ProjectDiagnostics
			{
				Project = project,
				Status = CheckOutcome.Unknown,
				Detail = "The project is not in the solution, so not checked.",
			}),
		];
		CheckReport report;
		if (inputs.Count == 0)
		{
			string detail = changes.Files.Count == 0
				? "Nothing changed, so nothing was built."
				: "No project is affected by the change, so nothing was built.";
			report = Report(request, new CheckResult { Status = CheckOutcome.Clean, Detail = detail, Projects = unloaded }, root, changes.Files.Count);
		}
		else
		{
			report = await BuildAsync(request, solution, root, inputs, unloaded, cancellationToken).ConfigureAwait(false) with
			{
				ChangedFiles = changes.Files.Count,
				CheckedProjects = inputs.Count,
			};
		}

		return report with
		{
			Diagnostics = NoteUnowned(report.Diagnostics, unowned.Length),
			UnownedFiles = [.. unowned.Take(MAX_UNOWNED).Select(static file => SecretRedactor.Redact(file.ReplaceLineEndings(" ")))],
			OmittedUnownedFiles = Math.Max(0, unowned.Length - MAX_UNOWNED),
		};
	}

	private static async Task<CheckReport> BuildAsync(
		CheckRequest request,
		string solution,
		string root,
		List<ProjectInputs> inputs,
		ProjectDiagnostics[] unloaded,
		CancellationToken cancellationToken)
	{
		string state = request.StateFolder ?? DefaultStateFolder(solution, request.Settings.Configuration);
		SarifCollector collector = new(Path.Join(state, "records"), request.Settings.Configuration);
		BuildRequest build = new()
		{
			Projects = inputs,
			Collector = collector,
			OutputFolder = state,
			SolutionDirectory = Path.GetDirectoryName(solution),
		};
		BuildRunResult run = await new BuildRunner(request.Settings).BuildAsync(build, cancellationToken).ConfigureAwait(false);
		if (run.Status == BuildRunStatus.CouldNotRun)
		{
			return Report(request, new CheckResult { Status = CheckOutcome.NotRun, Detail = run.Detail, Projects = unloaded }, root, 0, run.LogPath);
		}

		CheckResult log = BuildLogReader.Read(await File.ReadAllLinesAsync(run.LogPath, cancellationToken).ConfigureAwait(false), run.ExitCode!.Value);
		StringComparer comparer = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
		ProjectInputs[] loaded = [.. inputs.Where(input => !unloaded.Any(failure => comparer.Equals(failure.Project, input.Project)))];
		IReadOnlyList<ProjectDiagnostics> projects = await collector.CollectAsync(loaded, cancellationToken).ConfigureAwait(false);

		return Report(request, log with { Projects = [.. unloaded, .. projects] }, root, 0, run.LogPath);
	}

	// The affected projects, or every project when a file that no project names changes how all of them build.
	private static List<ProjectInputs> Select(ProjectMap map, IReadOnlyList<ChangedFile> changes, out string[] unowned)
	{
		AffectedProjects affected = map.Analyze(changes);
		HashSet<string> nobody = [.. affected.UnownedFiles];
		string[] buildWide =
		[
			.. changes
				.SelectMany(static change => new[] { change.Path, change.PreviousPath })
				.OfType<string>()
				.Where(file => BuildWideFiles.Contains(file) && (nobody.Contains(file) || !File.Exists(file))),
		];
		unowned = [.. affected.UnownedFiles.Except(buildWide)];

		if (buildWide.Length == 0)
		{
			return [.. affected.Projects.Select(static project => new ProjectInputs { Project = project.ProjectPath, ChangedFiles = project.ChangedFiles })];
		}

		Dictionary<string, IReadOnlyList<string>> changed = affected.Projects.ToDictionary(static project => project.ProjectPath, static project => project.ChangedFiles);
		return
		[
			.. map.Projects.Select(project => new ProjectInputs
			{
				Project = project,
				ChangedFiles = [.. changed.GetValueOrDefault(project, []).Union(buildWide)],
			}),
		];
	}

	private static DiagnosticReport NoteUnowned(DiagnosticReport report, int unowned)
	{
		if (unowned == 0 || report.Outcome == CheckOutcome.NotRun)
		{
			return report;
		}

		string note = unowned == 1
			? "1 changed file belongs to no project and was not checked."
			: string.Create(CultureInfo.InvariantCulture, $"{unowned} changed files belong to no project and were not checked.");
		return report with { Detail = report.Detail is null ? note : report.Detail + "\n" + note };
	}

	// The given solution, or the only one of the folder or of a folder above it inside the workspace.
	internal static string? FindSolution(string from, string? solutionPath, string root, out string? problem)
	{
		problem = null;
		string directory = WorkspacePath.Resolve(Path.GetFullPath(from), Path.GetFullPath(from));
		if (solutionPath is not null)
		{
			if (!WorkspacePath.TryResolveWithin(root, Path.GetFullPath(solutionPath, directory), out string? given))
			{
				problem = $"'{solutionPath}' is outside the workspace '{root}'.";
				return null;
			}

			if (!File.Exists(given))
			{
				problem = $"'{solutionPath}' does not exist.";
				return null;
			}

			return given;
		}

		for (string? folder = directory; folder is not null && WorkspacePath.TryResolveWithin(root, folder, out _); folder = Path.GetDirectoryName(folder))
		{
			string[] found = [.. Directory.EnumerateFiles(folder, "*.slnx"), .. Directory.EnumerateFiles(folder, "*.sln")];
			if (found.Length == 1)
			{
				return found[0];
			}

			if (found.Length > 1)
			{
				problem = $"'{folder}' holds several solutions; name one of them.";
				return null;
			}
		}

		problem = "There is no solution in the folder or above it in the workspace; name one.";
		return null;
	}

	internal static string DefaultStateFolder(string solution, string configuration)
	{
		string data = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(solution + "|" + configuration));
		return Path.Join(data.Length > 0 ? data : Path.GetTempPath(), "agentdotnet", Convert.ToHexString(hash, 0, 8));
	}

	private static CheckReport NotRun(CheckRequest request, string detail, string? root = null)
		=> Report(request, new CheckResult { Status = CheckOutcome.NotRun, Detail = detail }, root, 0);

	private static CheckReport Report(CheckRequest request, CheckResult result, string? root, int changedFiles, string? logPath = null)
		=> new()
		{
			Diagnostics = DiagnosticAggregator.Aggregate(result, request.Limits),
			WorkspaceRoot = root,
			ChangedFiles = changedFiles,
			LogPath = logPath,
		};
}
