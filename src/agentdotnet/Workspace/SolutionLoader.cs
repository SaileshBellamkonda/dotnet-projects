// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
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
/// projects concerned are reported as unknown, with the command that restores or builds them.
/// </para>
/// <para>
/// A repository may have a target that writes a build file which the evaluation of the project imports. A load that wrote
/// such a file did not see it, so the solution is then opened a second time.
/// </para>
/// </remarks>
public sealed class SolutionLoader
{
	private const string RESTORE = "dotnet restore ";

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

		// File times are coarser than the clock.
		DateTime started = DateTime.UtcNow - TimeSpan.FromSeconds(1);
		(MSBuildWorkspace workspace, Solution solution, IReadOnlyList<string> failures) =
			await OpenAsync(fullPath, isProject, cancellationToken).ConfigureAwait(false);
		try
		{
			if (WroteBuildFiles(solution, started))
			{
				workspace.Dispose();
				(workspace, solution, failures) = await OpenAsync(fullPath, isProject, cancellationToken).ConfigureAwait(false);
			}

			WorkspaceFiles files = new(_root);
			bool reachesOutside = expected.Concat(solution.Projects.Select(static project => project.FilePath).OfType<string>())
				.Any(project => !files.Contains(project));
			Gap[] gaps = [.. FindUnknown(solution, expected, fullPath).Where(gap => files.Contains(gap.Project.Path))];
			return new LoadedWorkspace(
				workspace,
				WithoutUnresolvedAnalyzers(solution),
				_properties,
				failures,
				[.. gaps.Select(static gap => gap.Project).Distinct()],
				files,
				reachesOutside)
			{
				// A restore comes before the builds.
				Commands =
				[
					.. gaps.Select(static gap => gap.Command)
						.OfType<string>()
						.Distinct(StringComparer.Ordinal)
						.OrderBy(static command => !command.StartsWith(RESTORE, StringComparison.Ordinal))
						.ThenBy(static command => command, StringComparer.Ordinal),
				],
			};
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

	private async Task<(MSBuildWorkspace Workspace, Solution Solution, IReadOnlyList<string> Failures)> OpenAsync(
		string fullPath,
		bool isProject,
		CancellationToken cancellationToken)
	{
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
			return (workspace, solution, [.. failures]);
		}
		catch
		{
			workspace.Dispose();
			throw;
		}
	}

	// Roslyn cannot hash such a reference and throws while it searches the projects that have one. The gaps name them.
	private static Solution WithoutUnresolvedAnalyzers(Solution solution)
	{
		foreach (Project project in solution.Projects)
		{
			if (project.AnalyzerReferences.Any(static reference => reference is UnresolvedAnalyzerReference))
			{
				solution = solution.WithProjectAnalyzerReferences(
					project.Id, project.AnalyzerReferences.Where(static reference => reference is not UnresolvedAnalyzerReference));
			}
		}

		return solution;
	}

	// A restore writes the files of NuGet, so a load does not change them.
	private static bool WroteBuildFiles(Solution solution, DateTime since) =>
		solution.Projects
			.SelectMany(static project => IntermediateFolders(project))
			.Distinct(PathComparer)
			.Where(Directory.Exists)
			.SelectMany(static folder => Directory.EnumerateFiles(folder, "*.props").Concat(Directory.EnumerateFiles(folder, "*.targets")))
			.Any(file => !file.Contains(".nuget.g.", StringComparison.OrdinalIgnoreCase) && File.GetLastWriteTimeUtc(file) >= since);

	// The obj folder, and the folder of the intermediate assembly with those above it, as the layout can be another one.
	private static IEnumerable<string> IntermediateFolders(Project project)
	{
		if (Path.GetDirectoryName(project.FilePath) is { } projectFolder)
		{
			yield return Path.Combine(projectFolder, "obj");
		}

		string? folder = Path.GetDirectoryName(project.CompilationOutputInfo.AssemblyPath);
		for (int level = 0; level < 4 && !string.IsNullOrEmpty(folder); level++)
		{
			yield return folder;
			folder = Path.GetDirectoryName(folder);
		}
	}

	private IEnumerable<Gap> FindUnknown(Solution solution, IReadOnlyList<string> expected, string loadedPath)
	{
		HashSet<string> loaded = new(solution.Projects.Select(static project => project.FilePath).OfType<string>(), PathComparer);
		List<Gap> unknown =
		[
			.. expected.Where(path => !loaded.Contains(path)).Select(static path => new Gap(new UnknownProject(path, NOT_LOADED), null)),
		];

		string restore = $"{RESTORE}\"{Relative(loadedPath)}\"";
		foreach (Project project in solution.Projects)
		{
			string path = project.FilePath ?? project.Name;
			unknown.AddRange(FindGaps(solution, project, restore).Select(gap => new Gap(new UnknownProject(path, gap.Reason), gap.Command)));
		}

		return unknown.OrderBy(static gap => gap.Project.Path, PathComparer).ThenBy(static gap => gap.Project.Reason, StringComparer.Ordinal);
	}

	private IEnumerable<(string Reason, string? Command)> FindGaps(Solution solution, Project project, string restore)
	{
		if (project.DocumentIds.Count == 0)
		{
			yield return (NO_SOURCE_FILES, null);
		}

		if (project.MetadataReferences.Count == 0)
		{
			yield return ("has no references; is it restored?", null);
		}

		// The workspace loads a project that is not restored without the packages and the indirect references.
		if (IsNotRestored(project))
		{
			yield return ($"is not restored; restore with: {restore}", restore);
		}

		if (project.AllProjectReferences.Any(reference => !solution.ContainsProject(reference.ProjectId)))
		{
			yield return ("references a project that was not loaded", null);
		}

		foreach (UnresolvedMetadataReference reference in project.MetadataReferences.OfType<UnresolvedMetadataReference>())
		{
			yield return ($"has an unresolved reference: {reference.Reference}", null);
		}

		// The workspace keeps the reference to an analyzer that is not built and reports nothing about it.
		foreach (string file in project.AnalyzerReferences.Select(static reference => reference.FullPath).OfType<string>())
		{
			if (File.Exists(file))
			{
				continue;
			}

			string reason = $"uses an analyzer that is not built: {file}";
			if (FindProjectOf(solution, file) is not { } source)
			{
				yield return (reason, null);
				continue;
			}

			string configuration = _properties.GetValueOrDefault("Configuration", "Debug");
			string command = $"dotnet build \"{Relative(source)}\" -c {configuration}";
			yield return ($"{reason}; build it with: {command}", command);
		}
	}

	private static bool IsNotRestored(Project project) =>
		project.FilePath is { } path
		&& File.Exists(path)
		&& File.ReadAllText(path).Contains("Sdk=", StringComparison.Ordinal)
		&& !IntermediateFolders(project).Any(static folder => File.Exists(Path.Combine(folder, "project.assets.json")));

	// The project that builds an assembly of the workspace: one of that name, or else the one of a folder above the file.
	private string? FindProjectOf(Solution solution, string assembly)
	{
		if (!WorkspacePath.TryResolveWithin(_root, assembly, out _))
		{
			return null;
		}

		string name = Path.GetFileNameWithoutExtension(assembly);
		if (solution.Projects.FirstOrDefault(project => PathComparer.Equals(project.AssemblyName, name))?.FilePath is { } loaded)
		{
			return loaded;
		}

		for (string? folder = Path.GetDirectoryName(assembly);
			folder is not null && WorkspacePath.TryResolveWithin(_root, folder, out _);
			folder = Path.GetDirectoryName(folder))
		{
			if (Directory.Exists(folder) && Directory.GetFiles(folder, "*.csproj") is [string only])
			{
				return only;
			}
		}

		return null;
	}

	private string Relative(string path) => Path.GetRelativePath(_root, path).Replace('\\', '/');

	private sealed record Gap(UnknownProject Project, string? Command);
}
