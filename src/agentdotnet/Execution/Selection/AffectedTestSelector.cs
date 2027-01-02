// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Selection;

using Microsoft.Build.Globbing;

namespace GoldBull.AgentDotNet.Execution.Selection;

/// <summary>
/// Selects the test projects that reach a changed project.
/// </summary>
/// <remarks>
/// <para>
/// What cannot be known widens the selection: when a project cannot be loaded or is not restored, or a changed file
/// is build-wide or belongs to no project, every test project is selected, and so is every project that may be one.
/// </para>
/// <para>
/// A file that matches a glob of <see cref="ExecutionSettings.IrrelevantFiles"/> selects nothing, unless a project
/// compiles, generates code from, embeds or copies it. An <c>AgentDotNetInput</c> item makes a matching change count as a change of the
/// declaring project, and the <c>AgentDotNetAlwaysRun</c> property selects a test project for every change.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first selection.
/// </para>
/// </remarks>
/// <param name="solutionPath">The solution, solution filter or project, full or relative to the workspace root.</param>
/// <param name="settings">The settings that name the irrelevant files, or <see langword="null"/> for the defaults.</param>
public sealed class AffectedTestSelector(string solutionPath, ExecutionSettings? settings = null) : IProjectSelector
{
	private const int MAX_NAMED = 3;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="changes"/> is <see langword="null"/>.</exception>
	public async Task<SelectionResult> SelectAsync(ChangeSet changes, CancellationToken cancellationToken = default)
		=> (await SelectDetailedAsync(changes, cancellationToken).ConfigureAwait(false)).Selection;

	// What the caller also needs comes with the selection, so the map is loaded once.
	internal Task<DetailedSelection> SelectDetailedAsync(ChangeSet changes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(changes);

		// MSBuild evaluation is synchronous.
		return Task.Run(() => Select(changes, cancellationToken), cancellationToken);
	}

	private DetailedSelection Select(ChangeSet changes, CancellationToken cancellationToken)
	{
		string root = WorkspacePath.Resolve(Path.GetFullPath(changes.WorkspaceRoot), Path.GetFullPath(changes.WorkspaceRoot));
		string[] files =
		[
			.. changes.ChangedPaths
				.Select(path => Resolve(Path.GetFullPath(path, root)))
				.Order(StringComparer.Ordinal),
		];
		ProjectMap map = ProjectMap.Load(Path.GetFullPath(solutionPath, root), root, files.Any(ProjectMap.IsGone), cancellationToken);
		Dictionary<string, HashSet<string>> reaching = new(PathResolver.Comparer);
		return new DetailedSelection(Select(map, root, files, reaching), map.FindOutsideSolution(files), map, root, reaching);
	}

	private SelectionResult Select(ProjectMap map, string root, string[] files, Dictionary<string, HashSet<string>> reaching)
	{
		string[] unrestored = [.. map.Projects.Where(map.NeedsRestore)];
		if (!map.IsComplete || unrestored.Length > 0)
		{
			string[] causes =
			[
				.. map.Failures.Select(failure => $"{Name(root, failure.ProjectPath)} could not be loaded"),
				.. unrestored.Select(project => $"{Name(root, project)} is not restored"),
			];
			return All(map, SelectionReason.IncompleteProjectMap, "The projects could not all be read: " + Join(causes) + ".");
		}

		string[] buildWide = [.. files.Where(IsBuildWide).Select(file => Name(root, file))];
		if (buildWide.Length > 0)
		{
			return All(map, SelectionReason.BuildWideFile, "Every project depends on " + Join(buildWide) + ".");
		}

		IMSBuildGlob[] irrelevant = [.. (settings ?? new ExecutionSettings()).IrrelevantFiles.Select(glob => MSBuildGlob.Parse(root, glob))];
		Dictionary<string, Reached> reached = new(PathResolver.Comparer);
		List<string> unowned = [];
		foreach (string file in files)
		{
			IReadOnlyList<string> declaring = map.FindDeclaring(file);
			IReadOnlyList<string> owners;
			if (irrelevant.Any(glob => glob.IsMatch(file)) && !map.IsBuiltFrom(file))
			{
				// A file that is gone may have been copied by the test project whose folder held it.
				owners = File.Exists(file) ? [] : [.. map.FindFolderProjects(file).Where(map.IsTestProject)];
			}
			else
			{
				owners = map.FindOwners(file);
				if (owners.Count == 0)
				{
					unowned.Add(Name(root, file));
				}
			}

			Walk(map, file, owners, false, reached, reaching);
			Walk(map, file, declaring, true, reached, reaching);
		}

		if (unowned.Count > 0)
		{
			return All(map, SelectionReason.UnownedFile, "No project owns " + Join(unowned) + ".");
		}

		IEnumerable<SelectedProject> selected = reached
			.Where(pair => map.IsTestProject(pair.Key))
			.Select(pair => Selected(root, pair.Key, pair.Value));
		if (files.Length > 0)
		{
			selected = selected.Concat(map.Projects
				.Where(project => map.AlwaysRuns(project) && map.IsTestProject(project) && !reached.ContainsKey(project))
				.Select(static project => new SelectedProject
				{
					ProjectPath = project,
					Reason = SelectionReason.AlwaysRun,
					Detail = "The project declares that it runs for every change.",
				}));
		}

		return new SelectionResult { Projects = [.. selected.OrderBy(static project => project.ProjectPath, StringComparer.Ordinal)] };
	}

	private static bool IsBuildWide(string file)
	{
		string name = Path.GetFileName(file);
		return name.Equals("global.json", StringComparison.OrdinalIgnoreCase)
			|| name.Equals(".editorconfig", StringComparison.OrdinalIgnoreCase)
			|| (name.StartsWith("Directory.", StringComparison.OrdinalIgnoreCase)
				&& (name.EndsWith(".props", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".targets", StringComparison.OrdinalIgnoreCase)));
	}

	// Keeps for every project the shortest chain of references from a project that a changed file belongs to.
	private static void Walk(
		ProjectMap map,
		string file,
		IReadOnlyList<string> starts,
		bool declared,
		Dictionary<string, Reached> reached,
		Dictionary<string, HashSet<string>> reaching)
	{
		Queue<List<string>> pending = new(starts.Select(static start => new List<string> { start }));
		HashSet<string> seen = new(starts, PathResolver.Comparer);
		while (pending.TryDequeue(out List<string>? chain))
		{
			string project = chain[^1];
			if (!reaching.TryGetValue(project, out HashSet<string>? files))
			{
				reaching.Add(project, files = new HashSet<string>(PathResolver.Comparer));
			}

			files.Add(file);
			if (!reached.TryGetValue(project, out Reached? known) || chain.Count < known.Chain.Count)
			{
				reached[project] = new Reached(file, chain, declared);
			}

			foreach (string dependant in map.DependantsOf(project).Where(seen.Add))
			{
				pending.Enqueue([.. chain, dependant]);
			}
		}
	}

	private static SelectedProject Selected(string root, string project, Reached reached)
	{
		(string file, List<string> chain, bool declared) = reached;
		string detail = declared
			? $"{Name(root, file)} is an input of {Name(root, chain[0])}"
			: $"{Name(root, file)} changed in {Name(root, chain[0])}";
		if (chain.Count > 1)
		{
			detail += ": " + string.Join(" -> ", chain.Select(step => Name(root, step)));
		}

		SelectionReason reason = declared
			? SelectionReason.DeclaredInput
			: chain.Count > 1 ? SelectionReason.ReferencesChangedProject : SelectionReason.ProjectChanged;
		return new SelectedProject { ProjectPath = project, Reason = reason, Detail = detail };
	}

	private static SelectionResult All(ProjectMap map, SelectionReason reason, string why) => new()
	{
		SelectedAllReason = why,
		Projects =
		[
			.. map.Projects
				.Where(map.MayBeTestProject)
				.Select(project => new SelectedProject { ProjectPath = project, Reason = reason, Detail = why }),
		],
	};

	private static string Join(IReadOnlyList<string> items)
	{
		string named = string.Join(", ", items.Take(MAX_NAMED));
		return items.Count > MAX_NAMED
			? string.Create(CultureInfo.InvariantCulture, $"{named} and {items.Count - MAX_NAMED} more")
			: named;
	}

	// A line break in a file name would forge lines of the output.
	private static string Name(string root, string path)
		=> SecretRedactor.Redact(Path.GetRelativePath(root, path).Replace('\\', '/').ReplaceLineEndings(" "));

	// The links of the folders are followed, as in the paths of the project map.
	private static string Resolve(string path)
		=> Path.GetDirectoryName(path) is string folder ? Path.Join(WorkspacePath.Resolve(folder, folder), Path.GetFileName(path)) : path;

	private sealed record Reached(string File, List<string> Chain, bool Declared);
}

/// <summary>
/// Represents a selection with what it was made from.
/// </summary>
/// <param name="Selection">The selected test projects.</param>
/// <param name="OutsideSolution">The changed project files that the solution does not hold.</param>
/// <param name="Map">The projects of the solution.</param>
/// <param name="Root">The workspace root, with its links followed.</param>
/// <param name="Reaching">For each project, the changed files that reach it.</param>
internal sealed record DetailedSelection(
	SelectionResult Selection,
	string[] OutsideSolution,
	ProjectMap Map,
	string Root,
	IReadOnlyDictionary<string, HashSet<string>> Reaching);
