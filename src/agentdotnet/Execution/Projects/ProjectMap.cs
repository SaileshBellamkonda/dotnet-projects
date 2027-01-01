// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Diagnostics;

using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;
using Microsoft.Build.Graph;

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Knows which projects own which files and which projects depend on which.
/// </summary>
/// <remarks>
/// <para>
/// A project owns its project file, the files it imports from inside the workspace and its <c>Compile</c>,
/// <c>Content</c>, <c>None</c>, <c>EmbeddedResource</c> and <c>AdditionalFiles</c> items. The projects are evaluated,
/// not built, with the MSBuild global properties of a plain load.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first use of this type.
/// </para>
/// </remarks>
public sealed class ProjectMap
{
	private static readonly string[] _itemTypes = ["Compile", "Content", "None", "EmbeddedResource", "AdditionalFiles"];

	private readonly string _root;

	// Owned file to owning projects, project folder to its projects, and project to the projects that reference it.
	private readonly Dictionary<string, HashSet<string>> _owners = new(PathResolver.Comparer);
	private readonly Dictionary<string, HashSet<string>> _folders = new(PathResolver.Comparer);
	private readonly Dictionary<string, HashSet<string>> _dependants = new(PathResolver.Comparer);
	private readonly SortedSet<string> _projects = new(StringComparer.Ordinal);
	private readonly List<ProjectLoadFailure> _failures = [];

	private ProjectMap(string root) => _root = root;

	/// <summary>Gets the evaluated projects.</summary>
	/// <value>The full paths of the project files, in ordinal order.</value>
	public IReadOnlyList<string> Projects => [.. _projects];

	/// <summary>Gets the projects that could not be evaluated.</summary>
	/// <value>The failures, empty when the map is complete.</value>
	public IReadOnlyList<ProjectLoadFailure> Failures => _failures;

	/// <summary>Gets a value indicating whether every project was evaluated.</summary>
	/// <value><see langword="false"/> when owners or references can be missing.</value>
	public bool IsComplete => _failures.Count == 0;

	/// <summary>
	/// Evaluates the projects of a solution and the projects they reference.
	/// </summary>
	/// <param name="path">A <c>.slnx</c>, <c>.sln</c>, <c>.slnf</c> or project file.</param>
	/// <param name="workspaceRoot">The root folder of the workspace; files outside it are not owned.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe during the evaluation.</param>
	/// <returns>The map; what could not be evaluated is in <see cref="Failures"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> or <paramref name="workspaceRoot"/> is blank.</exception>
	public static ProjectMap Load(string path, string workspaceRoot, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);

		string fullRoot = Path.GetFullPath(workspaceRoot);
		ProjectMap map = new(Path.TrimEndingDirectorySeparator(WorkspacePath.Resolve(fullRoot, fullRoot)));
		string fullPath = Path.GetFullPath(path);
		try
		{
			map.Evaluate(fullPath, cancellationToken);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			map._failures.Add(new ProjectLoadFailure(fullPath, SecretRedactor.Redact(exception.Message)));
		}

		return map;
	}

	/// <summary>
	/// Finds the projects that a change reaches.
	/// </summary>
	/// <remarks>
	/// A file that no project names, and that is gone or lies in the folder of a project that could not be evaluated,
	/// belongs to the projects of the nearest project folder above it.
	/// </remarks>
	/// <param name="changes">The changed files, with full paths; a rename counts under both of its paths.</param>
	/// <returns>The owners, their dependants and the files without an owner.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="changes"/> is <see langword="null"/>.</exception>
	public AffectedProjects Analyze(IEnumerable<ChangedFile> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);

		Dictionary<string, SortedSet<string>> affected = new(PathResolver.Comparer);
		HashSet<string> owners = new(PathResolver.Comparer);
		SortedSet<string> unowned = new(StringComparer.Ordinal);
		foreach (string file in changes.SelectMany(static change => new[] { change.Path, change.PreviousPath }).OfType<string>().Distinct(PathResolver.Comparer))
		{
			HashSet<string> fileOwners = OwnersOf(file);
			if (fileOwners.Count == 0)
			{
				unowned.Add(file);
			}

			foreach (string owner in fileOwners)
			{
				owners.Add(owner);
				Spread(owner, file, affected);
			}
		}

		AffectedProject[] projects =
		[
			.. affected
				.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
				.Select(pair => new AffectedProject(pair.Key, owners.Contains(pair.Key), [.. pair.Value])),
		];
		return new AffectedProjects(projects, [.. unowned], Failures);
	}

	private HashSet<string> OwnersOf(string file)
	{
		if (_owners.TryGetValue(file, out HashSet<string>? named))
		{
			return named;
		}

		bool gone = !File.Exists(file);
		for (string? folder = Path.GetDirectoryName(file); folder is not null && IsInside(folder); folder = Path.GetDirectoryName(folder))
		{
			if (_folders.TryGetValue(folder, out HashSet<string>? projects))
			{
				return gone || projects.Any(project => _failures.Any(failure => PathResolver.Comparer.Equals(failure.ProjectPath, project)))
					? projects
					: [];
			}
		}

		return [];
	}

	private void Spread(string owner, string file, Dictionary<string, SortedSet<string>> affected)
	{
		Queue<string> pending = new([owner]);
		HashSet<string> seen = new(PathResolver.Comparer) { owner };
		while (pending.TryDequeue(out string? project))
		{
			if (!affected.TryGetValue(project, out SortedSet<string>? files))
			{
				affected.Add(project, files = new SortedSet<string>(StringComparer.Ordinal));
			}

			files.Add(file);
			foreach (string dependant in _dependants.GetValueOrDefault(project, []).Where(seen.Add))
			{
				pending.Enqueue(dependant);
			}
		}
	}

	private bool IsInside(string path)
		=> PathResolver.Comparer.Equals(path, _root)
			|| (path.Length > _root.Length
				&& PathResolver.Comparer.Equals(path[.._root.Length], _root)
				&& (Path.EndsInDirectorySeparator(_root) || path[_root.Length] == Path.DirectorySeparatorChar));

	private void Evaluate(string path, CancellationToken cancellationToken)
	{
		ProjectGraphEntryPoint[] entryPoints = [.. SolutionProjectReader.Read(path).Select(static project => new ProjectGraphEntryPoint(project))];
		if (entryPoints.Length == 0)
		{
			throw new InvalidOperationException($"'{path}' names no project.");
		}

		ConcurrentDictionary<string, string> failed = new(PathResolver.Comparer);
		using ProjectCollection collection = new();
		using ProjectCollection stubs = new();
		ConcurrentDictionary<string, Lazy<ProjectRootElement>> empty = new(PathResolver.Comparer);
		ProjectGraph graph = new(
			entryPoints,
			collection,
			(projectPath, globalProperties, projects) =>
			{
				try
				{
					return new ProjectInstance(projectPath, globalProperties, null, projects);
				}
				catch (Exception exception) when (exception is not OperationCanceledException)
				{
					failed[projectPath] = exception.Message;

					// An empty stand-in keeps one broken project from losing the whole graph. A path can be asked for
					// more than once, and a collection takes one root element per path.
					Lazy<ProjectRootElement> root = empty.GetOrAdd(projectPath, file => new Lazy<ProjectRootElement>(() => CreateEmpty(file, stubs)));
					return new ProjectInstance(root.Value, globalProperties, null, stubs);
				}
			},
			cancellationToken);

		Add(graph);
		PathResolver resolver = new();
		_failures.AddRange(failed
			.Select(pair => new ProjectLoadFailure(resolver.Resolve(pair.Key), SecretRedactor.Redact(pair.Value)))
			.OrderBy(static failure => failure.ProjectPath, StringComparer.Ordinal));
	}

	private static ProjectRootElement CreateEmpty(string path, ProjectCollection collection)
	{
		ProjectRootElement root = ProjectRootElement.Create(collection);
		root.FullPath = path;
		return root;
	}

	private void Add(ProjectGraph graph)
	{
		PathResolver resolver = new();
		foreach (ProjectGraphNode node in graph.ProjectNodes)
		{
			ProjectInstance instance = node.ProjectInstance;
			string project = resolver.Resolve(instance.FullPath);
			_projects.Add(project);
			Link(_folders, Path.GetDirectoryName(project)!, project);
			Link(_owners, project, project);

			IEnumerable<string> files = instance.ImportPaths.Concat(
				_itemTypes.SelectMany(instance.GetItems).Select(static item => item.GetMetadataValue("FullPath")));
			foreach (string file in files.Select(resolver.Resolve).Where(IsInside))
			{
				Link(_owners, file, project);
			}

			// The frameworks of a multi-targeted project are nodes of the same path.
			foreach (ProjectGraphNode reference in node.ProjectReferences)
			{
				string referenced = resolver.Resolve(reference.ProjectInstance.FullPath);
				if (!PathResolver.Comparer.Equals(referenced, project))
				{
					Link(_dependants, referenced, project);
				}
			}
		}
	}

	private static void Link(Dictionary<string, HashSet<string>> map, string key, string project)
	{
		if (!map.TryGetValue(key, out HashSet<string>? projects))
		{
			map.Add(key, projects = new HashSet<string>(PathResolver.Comparer));
		}

		projects.Add(project);
	}
}
