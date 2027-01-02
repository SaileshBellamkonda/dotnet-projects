// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Check;
using GoldBull.AgentDotNet.Execution.Coverage;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Processes;
using GoldBull.AgentDotNet.Execution.Projects;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Compares the public API of the changed libraries with the one they have at a baseline ref.
/// </summary>
/// <remarks>
/// <para>
/// The libraries that own a changed file are compared, or every library when a build-wide file changed. A project that
/// was a library at the baseline and is none any more counts as a break. Each is built as
/// it is in the workspace and as it was at the baseline, in a temporary clone below the state folder, and the two
/// assemblies of every target framework are given to the <c>apicompat</c> tool. Builds and the tool run behind the
/// command prefix and under the parallelism cap.
/// </para>
/// <para>
/// The tool is the local tool <c>Microsoft.DotNet.ApiCompat.Tool</c> of the workspace's tool manifest; without it
/// nothing is compared. An added member is not a break, unless it breaks callers or implementers, such as a new member
/// of an interface.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first use.
/// </para>
/// </remarks>
public sealed class ApiCheck
{
	private const int MAX_BREAKS = 30;

	private readonly GitChangeSource _changes = new();

	/// <summary>
	/// Compares the changed libraries with the baseline.
	/// </summary>
	/// <param name="request">What to compare and how.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the report.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	public async Task<ApiCheckReport> RunAsync(ApiCheckRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string directory = Path.GetFullPath(request.Directory);
		GitChangeResult changes = await _changes.ReadAsync(directory, request.BaselineRef, cancellationToken).ConfigureAwait(false);
		if (!changes.Succeeded)
		{
			return NotRun(request, changes.Failure);
		}

		string root = changes.WorkTreeRoot;
		if (CheckService.FindSolution(directory, request.SolutionPath, root, out string? problem) is not string solution)
		{
			return NotRun(request, problem!, root);
		}

		// The checkout of the baseline, its builds and their logs are shared with other commands.
		using WorkTreeLock gate = await WorkTreeLock.AcquireAsync(root, request.Settings, cancellationToken).ConfigureAwait(false);
		if (gate.Failure is not null)
		{
			return NotRun(request, gate.Failure, root);
		}

		if (gate.Waited)
		{
			changes = await _changes.ReadAsync(directory, request.BaselineRef, cancellationToken).ConfigureAwait(false);
			if (!changes.Succeeded)
			{
				return NotRun(request, changes.Failure, root);
			}
		}

		ProjectMap map = ProjectMap.Load(solution, root, cancellationToken);
		AffectedProjects affected = map.Analyze(changes.Files);
		bool everything = changes.Files.Any(static change => BuildWideFiles.Contains(change.Path));
		// Only its project file or an import can have made a library a test project, so source changes alone cannot.
		string[] candidates =
		[
			.. (everything
					? map.Projects
					: affected.Projects
						.Where(project => project.IsOwner && (!map.IsTestProject(project.ProjectPath) || project.ChangedFiles.Any(static file => !IsSourceFile(file))))
						.Select(static project => project.ProjectPath))
				.Order(StringComparer.Ordinal),
		];
		string[] removed =
		[
			.. changes.Files.Where(static change => change.Kind == ChangeKind.Deleted && IsProjectFile(change.Path))
				.Select(static change => change.Path),
		];

		// A project that cannot be evaluated or that no build reaches may hide a break.
		string[] outside = map.FindOutsideSolution(changes.Files.Select(static change => change.Path));
		CheckOutcome outcome = map.IsComplete && outside.Length == 0 ? CheckOutcome.Clean : CheckOutcome.Unknown;
		string? detail = outcome == CheckOutcome.Clean
			? null
			: "Some changed or referenced projects could not be evaluated or are not in the solution, so not every API was compared.";

		if (candidates.Length == 0 && removed.Length == 0)
		{
			return Report(request, root, outcome, detail ?? $"No library changed since {request.BaselineRef}, so no API was compared.", []);
		}

		string state = Path.Join(request.StateFolder ?? CheckService.DefaultStateFolder(solution, request.Settings.Configuration), "api");
		(BaselineCheckout? checkout, string? failure) = await BaselineCheckout
			.CreateAsync(root, request.BaselineRef, state, cancellationToken)
			.ConfigureAwait(false);
		if (checkout is null)
		{
			return NotRun(request, failure!, root);
		}

		using (checkout)
		{
			Run run = new(request, root, checkout.Root, Path.Join(state, "logs", Guid.NewGuid().ToString("N")[..8]), changes.Files);
			List<ApiProjectResult> results = [];
			foreach (string project in candidates)
			{
				await CompareProjectAsync(run, project, results, cancellationToken).ConfigureAwait(false);
			}

			foreach (string project in removed)
			{
				LibraryFacts facts = LibraryFacts.Read(run.InBaseline(project));
				if (facts.Error is not null || facts.IsLibrary)
				{
					results.Add(new ApiProjectResult
					{
						Project = project,
						Outcome = facts.Error is null ? CheckOutcome.Findings : CheckOutcome.Unknown,
						Detail = facts.Error ?? "The library was removed.",
					});
				}
			}

			foreach (ApiProjectResult result in results)
			{
				outcome = CheckOutcomeRules.Combine(outcome, result.Outcome);
			}

			return Report(request, root, outcome, detail, results);
		}
	}

	private static async Task CompareProjectAsync(Run run, string project, List<ApiProjectResult> results, CancellationToken cancellationToken)
	{
		LibraryFacts current = LibraryFacts.Read(project);
		if (current.Error is not null)
		{
			results.Add(new ApiProjectResult { Project = project, Outcome = CheckOutcome.Unknown, Detail = current.Error });
			return;
		}

		string previous = run.InBaseline(run.Changes
			.FirstOrDefault(change => change.PreviousPath is not null && PathResolver.Comparer.Equals(change.Path, project))?.PreviousPath ?? project);
		if (!File.Exists(previous))
		{
			if (!current.IsLibrary)
			{
				return;
			}

			results.Add(new ApiProjectResult { Project = project, Outcome = CheckOutcome.Clean, Detail = "The library is new, so it has no baseline." });
			return;
		}

		LibraryFacts baseline = LibraryFacts.Read(previous);
		if (baseline.Error is not null)
		{
			results.Add(new ApiProjectResult { Project = project, Outcome = CheckOutcome.Unknown, Detail = baseline.Error });
			return;
		}

		if (!current.IsLibrary)
		{
			if (baseline.IsLibrary)
			{
				results.Add(new ApiProjectResult
				{
					Project = project,
					Outcome = CheckOutcome.Findings,
					Detail = "The project is no library any more, so its public API is gone.",
				});
			}

			return;
		}

		foreach (string framework in baseline.Frameworks)
		{
			results.Add(current.Frameworks.Contains(framework, StringComparer.OrdinalIgnoreCase)
				? await CompareFrameworkAsync(run, project, previous, framework, cancellationToken).ConfigureAwait(false)
				: new ApiProjectResult
				{
					Project = project,
					Framework = framework,
					Outcome = CheckOutcome.Findings,
					Detail = "The target framework was removed.",
				});
		}
	}

	private static async Task<ApiProjectResult> CompareFrameworkAsync(
		Run run,
		string project,
		string previous,
		string framework,
		CancellationToken cancellationToken)
	{
		string folder = Path.Join(run.Logs, Guid.NewGuid().ToString("N")[..8]);
		Directory.CreateDirectory(folder);
		(Built? current, string? problem, string log) = await BuildAsync(run, project, framework, Path.Join(folder, "current"), cancellationToken)
			.ConfigureAwait(false);
		Built? baseline = null;
		if (current is not null)
		{
			(baseline, problem, log) = await BuildAsync(run, previous, framework, Path.Join(folder, "baseline"), cancellationToken)
				.ConfigureAwait(false);
		}

		ApiProjectResult result = new() { Project = project, Framework = framework, Outcome = CheckOutcome.NotRun, LogPath = log };
		if (current is null || baseline is null)
		{
			return result with { Detail = problem };
		}

		List<string> arguments = ["tool", "run", "apicompat", "-l", baseline.Assembly, "-r", current.Assembly];
		if (baseline.References.Length > 0)
		{
			arguments.AddRange(["--lref", baseline.References]);
		}

		if (current.References.Length > 0)
		{
			arguments.AddRange(["--rref", current.References]);
		}

		log = Path.Join(folder, "apicompat.log");
		ProcessResult process = await new ProcessRunner(run.Request.Settings)
			.RunDotnetAsync(arguments, run.Root, log, cancellationToken: cancellationToken)
			.ConfigureAwait(false);
		if (process.ExitCode is not int exitCode)
		{
			return result with { Detail = SecretRedactor.Redact(process.Failure ?? "The comparison did not run."), LogPath = null };
		}

		string output = await File.ReadAllTextAsync(log, cancellationToken).ConfigureAwait(false);
		(CheckOutcome outcome, IReadOnlyList<string> breaks) = ApiCompatOutput.Read(exitCode, output, baseline.Assembly, current.Assembly);
		return result with
		{
			Outcome = outcome,
			Detail = outcome == CheckOutcome.NotRun
				? "The apicompat tool gave no result; it must be in the tool manifest and restored. See the log."
				: null,
			Breaks = [.. breaks.Take(MAX_BREAKS)],
			OmittedBreaks = Math.Max(0, breaks.Count - MAX_BREAKS),
			LogPath = log,
		};
	}

	private static async Task<(Built? Built, string? Problem, string Log)> BuildAsync(
		Run run,
		string project,
		string framework,
		string files,
		CancellationToken cancellationToken)
	{
		string log = files + ".log";
		string answer = files + ".json";

		// The build says where its assembly is and what it referenced; "-t:Build" makes both the values after the build.
		ProcessResult process = await new ProcessRunner(run.Request.Settings)
			.RunDotnetAsync(
				[
					"build", project, "-c", run.Request.Settings.Configuration, "-f", framework, "-t:Build",
					"-getProperty:TargetPath", "-getItem:ReferencePath", "-getResultOutputFile:" + answer,
				],
				Path.GetDirectoryName(project)!,
				log,
				cancellationToken: cancellationToken)
			.ConfigureAwait(false);
		if (process.ExitCode != 0 || !File.Exists(answer))
		{
			return (null, SecretRedactor.Redact(process.Failure ?? "A build failed, so nothing was compared; see the log."), log);
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(await File.ReadAllBytesAsync(answer, cancellationToken).ConfigureAwait(false));
			// A JSON null path fails the File.Exists check below.
			string assembly = document.RootElement.GetProperty("Properties").GetProperty("TargetPath").GetString()!;
			IEnumerable<string> folders = document.RootElement.GetProperty("Items").GetProperty("ReferencePath").EnumerateArray()
				.Select(static item => Path.GetDirectoryName(item.GetProperty("FullPath").GetString()))
				.OfType<string>()
				.Distinct(PathResolver.Comparer);
			return File.Exists(assembly)
				? (new Built(assembly, string.Join(',', folders)), null, log)
				: (null, "A build wrote no assembly, so nothing was compared.", log);
		}
		catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
		{
			return (null, "The answer of a build cannot be read, so nothing was compared.", log);
		}
	}

	private static bool IsSourceFile(string path) => Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase);

	private static bool IsProjectFile(string path) => Path.GetExtension(path).Equals(".csproj", StringComparison.OrdinalIgnoreCase);

	private static ApiCheckReport NotRun(ApiCheckRequest request, string detail, string? root = null)
		=> Report(request, root, CheckOutcome.NotRun, SecretRedactor.Redact(detail), []);

	private static ApiCheckReport Report(
		ApiCheckRequest request,
		string? root,
		CheckOutcome outcome,
		string? detail,
		IReadOnlyList<ApiProjectResult> projects)
		=> new()
		{
			Outcome = outcome,
			Baseline = request.BaselineRef,
			Detail = detail,
			WorkspaceRoot = root,
			Projects = projects,
		};

	private sealed record Built(string Assembly, string References);

	private sealed record Run(ApiCheckRequest Request, string Root, string BaselineRoot, string Logs, IReadOnlyList<ChangedFile> Changes)
	{
		public string InBaseline(string path) => Path.Join(BaselineRoot, Path.GetRelativePath(Root, path));
	}
}
