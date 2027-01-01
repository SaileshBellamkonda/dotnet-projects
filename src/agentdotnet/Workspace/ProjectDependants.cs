// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Graph;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Which project depends on which, and which are test projects, as MSBuild evaluates them. The workspace cannot be asked,
/// as it drops the references to analyzer projects.
/// </summary>
internal sealed class ProjectDependants
{
	private readonly Dictionary<string, SortedSet<string>> _dependants = new(PathComparer);

	private readonly HashSet<string> _testProjects = new(PathComparer);

	private ProjectDependants()
	{
	}

	private static StringComparer PathComparer => SolutionLoader.PathComparer;

	/// <summary>
	/// Gets whether a project names packages that no restore has resolved. The workspace loads such a project without them
	/// and reports nothing about it.
	/// </summary>
	public bool HasUnrestoredProjects { get; private set; }

	/// <summary>
	/// Evaluates the projects and everything they reference.
	/// </summary>
	/// <returns>The dependencies, or <see langword="null"/> when a project cannot be evaluated.</returns>
	public static ProjectDependants? Evaluate(IEnumerable<string> projects, IReadOnlyDictionary<string, string> properties)
	{
		Dictionary<string, string> globalProperties = new(properties, StringComparer.OrdinalIgnoreCase);
		using ProjectCollection collection = new();
		ProjectGraph graph;
		try
		{
			graph = new ProjectGraph(projects.Select(path => new ProjectGraphEntryPoint(path, globalProperties)), collection, projectInstanceFactory: null);
		}
		catch (Exception exception) when (exception is InvalidProjectFileException or AggregateException or InvalidOperationException)
		{
			return null;
		}

		ProjectDependants result = new();
		foreach (ProjectGraphNode node in graph.ProjectNodes)
		{
			// A multi-targeted project has one node for each framework and one over them.
			string path = node.ProjectInstance.FullPath;
			if (TestProjectRule.IsTestProject(
				node.ProjectInstance.GetPropertyValue("IsTestProject"),
				node.ProjectInstance.GetPropertyValue("IsTestingPlatformApplication")))
			{
				result._testProjects.Add(path);
			}

			result.HasUnrestoredProjects |= node.ProjectInstance.GetItems("PackageReference").Count > 0
				&& !File.Exists(node.ProjectInstance.GetPropertyValue("ProjectAssetsFile"));

			if (!result._dependants.TryGetValue(path, out SortedSet<string>? dependants))
			{
				result._dependants[path] = dependants = new SortedSet<string>(PathComparer);
			}

			dependants.UnionWith(node.ReferencingProjects
				.Select(static referencing => referencing.ProjectInstance.FullPath)
				.Where(referencing => !PathComparer.Equals(referencing, path)));
		}

		return result;
	}

	/// <summary>
	/// Gets the test projects that are, or depend on, one of the origins.
	/// </summary>
	/// <param name="origins">The projects to start from, each with what it does; the first ones win the reason.</param>
	public IReadOnlyList<ReachingTestProject> TestProjectsReaching(IEnumerable<(string Project, string What)> origins)
	{
		Dictionary<string, string> reasons = new(PathComparer);
		Queue<string> next = new();
		foreach ((string project, string what) in origins)
		{
			if (reasons.TryAdd(project, $"{what} the symbol"))
			{
				next.Enqueue(project);
			}
		}

		HashSet<string> starts = new(reasons.Keys, PathComparer);
		while (next.TryDequeue(out string? project))
		{
			// A project further away keeps the reason of the one it was reached through.
			string reason = starts.Contains(project)
				? $"depends on {Path.GetFileName(project)}, which {reasons[project]}"
				: reasons[project];
			foreach (string dependant in _dependants.GetValueOrDefault(project) ?? [])
			{
				if (reasons.TryAdd(dependant, reason))
				{
					next.Enqueue(dependant);
				}
			}
		}

		return
		[
			.. reasons.Where(pair => _testProjects.Contains(pair.Key))
				.OrderBy(static pair => pair.Key, PathComparer)
				.Select(static pair => new ReachingTestProject(pair.Key, pair.Value)),
		];
	}
}
