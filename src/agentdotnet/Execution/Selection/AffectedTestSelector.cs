// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Execution.Projects;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Selection;

/// <summary>
/// Selects the test projects that reach a changed project.
/// </summary>
/// <remarks>
/// <para>
/// What cannot be known widens the selection: when a project cannot be loaded or is not restored, or a changed file
/// belongs to no project, every test project is selected, and so is every project that may be one.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first selection.
/// </para>
/// </remarks>
/// <param name="solutionPath">The solution, solution filter or project, full or relative to the workspace root.</param>
public sealed class AffectedTestSelector(string solutionPath) : IProjectSelector
{
	private const int MAX_NAMED = 3;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="changes"/> is <see langword="null"/>.</exception>
	public Task<SelectionResult> SelectAsync(ChangeSet changes, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(changes);

		// MSBuild evaluation is synchronous.
		return Task.Run(() => Select(changes, cancellationToken), cancellationToken);
	}

	private SelectionResult Select(ChangeSet changes, CancellationToken cancellationToken)
	{
		string root = WorkspacePath.Resolve(Path.GetFullPath(changes.WorkspaceRoot), Path.GetFullPath(changes.WorkspaceRoot));
		ProjectMap map = ProjectMap.Load(Path.GetFullPath(solutionPath, root), root, cancellationToken);
		string[] files =
		[
			.. changes.ChangedPaths
				.Select(path => Resolve(Path.GetFullPath(path, root)))
				.Order(StringComparer.Ordinal),
		];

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

		Dictionary<string, List<string>> chains = new(PathResolver.Comparer);
		Dictionary<string, string> causedBy = new(PathResolver.Comparer);
		List<string> unowned = [];
		foreach (string file in files)
		{
			IReadOnlyList<string> owners = map.FindOwners(file);
			if (owners.Count == 0)
			{
				unowned.Add(Name(root, file));
				continue;
			}

			Walk(map, file, owners, chains, causedBy);
		}

		if (unowned.Count > 0)
		{
			return All(map, SelectionReason.UnownedFile, "No project owns " + Join(unowned) + ".");
		}

		return new SelectionResult
		{
			Projects =
			[
				.. chains
					.Where(pair => map.IsTestProject(pair.Key))
					.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
					.Select(pair => Selected(root, pair.Key, pair.Value, causedBy[pair.Key])),
			],
		};
	}

	// Keeps for every project the shortest chain of references from an owner of a changed file.
	private static void Walk(
		ProjectMap map,
		string file,
		IReadOnlyList<string> owners,
		Dictionary<string, List<string>> chains,
		Dictionary<string, string> causedBy)
	{
		Queue<List<string>> pending = new(owners.Select(static owner => new List<string> { owner }));
		HashSet<string> seen = new(owners, PathResolver.Comparer);
		while (pending.TryDequeue(out List<string>? chain))
		{
			string project = chain[^1];
			if (!chains.TryGetValue(project, out List<string>? known) || chain.Count < known.Count)
			{
				chains[project] = chain;
				causedBy[project] = file;
			}

			foreach (string dependant in map.DependantsOf(project).Where(seen.Add))
			{
				pending.Enqueue([.. chain, dependant]);
			}
		}
	}

	private static SelectedProject Selected(string root, string project, List<string> chain, string file)
	{
		string detail = $"{Name(root, file)} changed in {Name(root, chain[0])}";
		if (chain.Count > 1)
		{
			detail += ": " + string.Join(" -> ", chain.Select(step => Name(root, step)));
		}

		return new SelectedProject
		{
			ProjectPath = project,
			Reason = chain.Count > 1 ? SelectionReason.ReferencesChangedProject : SelectionReason.ProjectChanged,
			Detail = detail,
		};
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

	private static string Name(string root, string path) => SecretRedactor.Redact(Path.GetRelativePath(root, path).Replace('\\', '/'));

	// The links of the folders are followed, as in the paths of the project map.
	private static string Resolve(string path)
		=> Path.GetDirectoryName(path) is string folder ? Path.Join(WorkspacePath.Resolve(folder, folder), Path.GetFileName(path)) : path;
}
