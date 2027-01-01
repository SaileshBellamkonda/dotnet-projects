// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// Opens a solution or project with <see cref="MSBuildWorkspace"/> and says which parts are unknown.
/// </summary>
/// <remarks>
/// <para>
/// The application registers the installed MSBuild with <c>MSBuildLocator</c> once, before the first load; this type does
/// not. Loading evaluates and runs targets of the repository, so load only code that may be built.
/// </para>
/// <para>
/// A path given to the loader has to lie in the workspace root, links followed. A solution may name projects outside it;
/// they are loaded, but no result lists them or their files, and the load is not complete.
/// </para>
/// <para>
/// The projects have to be restored, and analyzer and generator projects used by reference have to be built, or the
/// projects that use them are reported as unknown.
/// </para>
/// </remarks>
public sealed class SolutionLoader
{
	internal const string NOT_LOADED = "was not loaded";

	internal const string NO_SOURCE_FILES = "has no source files";

	private readonly string _root;

	private readonly Dictionary<string, string> _properties;

	internal static StringComparer PathComparer { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
		? StringComparer.OrdinalIgnoreCase
		: StringComparer.Ordinal;

	/// <summary>
	/// Initializes a loader.
	/// </summary>
	/// <param name="root">The folder of the workspace; a relative one starts at the current directory.</param>
	/// <param name="properties">MSBuild global properties, such as the configuration; may be <see langword="null"/>.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="root"/> is blank.</exception>
	public SolutionLoader(string root, IReadOnlyDictionary<string, string>? properties = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(root);

		_root = WorkspacePath.Resolve(root, Environment.CurrentDirectory);

		// Source control data is not needed to read symbols, and without a repository each project reports a failure.
		_properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["EnableSourceLink"] = "false",
			["EnableSourceControlManagerQueries"] = "false",
		};

		foreach ((string name, string value) in properties ?? new Dictionary<string, string>())
		{
			_properties[name] = value;
		}
	}

	/// <summary>
	/// Loads a solution, solution filter or project.
	/// </summary>
	/// <param name="path">A <c>.sln</c>, <c>.slnx</c>, <c>.slnf</c> or <c>.csproj</c> file, relative to the root or full.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the loaded workspace, which the caller disposes.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="path"/> is blank, lies outside the workspace root or is another kind of file, or when a
	/// solution filter names a solution outside the root.
	/// </exception>
	/// <exception cref="FileNotFoundException">Thrown when the file does not exist.</exception>
	public async Task<LoadedWorkspace> LoadAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		string fullPath = ResolveWithinRoot(path);
		string extension = Path.GetExtension(fullPath).ToUpperInvariant();
		if (extension is not (".SLN" or ".SLNX" or ".SLNF" or ".CSPROJ"))
		{
			throw new ArgumentException($"'{path}' is not a solution, solution filter or C# project.", nameof(path));
		}

		if (!File.Exists(fullPath))
		{
			throw new FileNotFoundException($"'{path}' does not exist.", fullPath);
		}

		if (extension == ".SLNF")
		{
			_ = ResolveWithinRoot(SolutionProjects.ReadFilteredSolution(fullPath));
		}

		bool isProject = extension == ".CSPROJ";
		IReadOnlyList<string> expected = isProject ? [fullPath] : SolutionProjects.Read(fullPath);

		ConcurrentQueue<string> failures = new();
		MSBuildWorkspace workspace = MSBuildWorkspace.Create(_properties);
		try
		{
			workspace.SkipUnrecognizedProjects = true;
			using IDisposable registration = workspace.RegisterWorkspaceFailedHandler(arguments =>
			{
				if (arguments.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure)
				{
					failures.Enqueue(arguments.Diagnostic.Message);
				}
			});

			Solution solution = isProject
				? (await workspace.OpenProjectAsync(fullPath, cancellationToken: cancellationToken).ConfigureAwait(false)).Solution
				: await workspace.OpenSolutionAsync(fullPath, cancellationToken: cancellationToken).ConfigureAwait(false);

			WorkspaceFiles files = new(_root);
			bool reachesOutside = expected.Concat(solution.Projects.Select(static project => project.FilePath).OfType<string>())
				.Any(project => !files.Contains(project));
			return new LoadedWorkspace(
				workspace,
				solution,
				_properties,
				[.. failures],
				[.. FindUnknown(solution, expected).Where(project => files.Contains(project.Path))],
				files,
				reachesOutside);
		}
		catch
		{
			workspace.Dispose();
			throw;
		}
	}

	private string ResolveWithinRoot(string path) =>
		WorkspacePath.TryResolveWithin(_root, path, out string? fullPath)
			? fullPath
			: throw new ArgumentException($"'{path}' is outside the workspace '{_root}'.", nameof(path));

	private static IReadOnlyList<UnknownProject> FindUnknown(Solution solution, IReadOnlyList<string> expected)
	{
		HashSet<string> loaded = new(solution.Projects.Select(static project => project.FilePath).OfType<string>(), PathComparer);
		List<UnknownProject> unknown =
		[
			.. expected.Where(path => !loaded.Contains(path)).Select(static path => new UnknownProject(path, NOT_LOADED)),
		];

		foreach (Project project in solution.Projects)
		{
			string path = project.FilePath ?? project.Name;
			unknown.AddRange(FindGaps(solution, project).Select(reason => new UnknownProject(path, reason)));
		}

		return [.. unknown.Distinct().OrderBy(static project => project.Path, PathComparer).ThenBy(static project => project.Reason, StringComparer.Ordinal)];
	}

	private static IEnumerable<string> FindGaps(Solution solution, Project project)
	{
		if (project.DocumentIds.Count == 0)
		{
			yield return NO_SOURCE_FILES;
		}

		if (project.MetadataReferences.Count == 0)
		{
			yield return "has no references; is it restored?";
		}

		if (project.AllProjectReferences.Any(reference => !solution.ContainsProject(reference.ProjectId)))
		{
			yield return "references a project that was not loaded";
		}

		foreach (UnresolvedMetadataReference reference in project.MetadataReferences.OfType<UnresolvedMetadataReference>())
		{
			yield return $"has an unresolved reference: {reference.Reference}";
		}

		// The workspace keeps the reference to an analyzer that is not built and reports nothing about it.
		foreach (string file in project.AnalyzerReferences.Select(static reference => reference.FullPath).OfType<string>())
		{
			if (!File.Exists(file))
			{
				yield return $"uses an analyzer that is not built: {file}";
			}
		}
	}
}
