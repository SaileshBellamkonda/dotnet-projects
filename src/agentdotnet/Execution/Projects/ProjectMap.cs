// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Diagnostics;
using GoldBull.AgentDotNet.Selection;

using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;
using Microsoft.Build.Globbing;
using Microsoft.Build.Graph;

namespace GoldBull.AgentDotNet.Execution.Projects;

/// <summary>
/// Knows which projects own which files and which projects depend on which.
/// </summary>
/// <remarks>
/// <para>
/// A project owns its project file, the files it imports from inside the workspace and its <c>Compile</c>,
/// <c>Content</c>, <c>None</c>, <c>EmbeddedResource</c>, <c>AdditionalFiles</c>, <c>Protobuf</c>,
/// <c>UpToDateCheckInput</c>, <c>ApplicationDefinition</c>, <c>Page</c>, <c>Resource</c> and <c>SplashScreen</c> items.
/// The projects are evaluated, not built, with the MSBuild global properties of a plain load. Other inputs of code
/// generators are declared with <c>AgentDotNetInput</c> items.
/// </para>
/// <para>
/// The application must have registered an MSBuild with <c>MSBuildLocator</c> before the first use of this type.
/// </para>
/// </remarks>
public sealed class ProjectMap
{
	private static readonly string[] _itemTypes =
	[
		"Compile", "Content", "None", "EmbeddedResource", "AdditionalFiles",
		// Inputs of code generators: Grpc.Tools, the up-to-date check and the Windows Desktop SDK.
		"Protobuf", "UpToDateCheckInput", "ApplicationDefinition", "Page", "Resource", "SplashScreen",
	];

	private const string INPUT_ITEM = "AgentDotNetInput";

	private readonly string _root;
	private readonly HashSet<string> _built = new(PathResolver.Comparer);
	private readonly HashSet<string> _alwaysRun = new(PathResolver.Comparer);
	private readonly HashSet<string> _trustsChildren = new(PathResolver.Comparer);
	private readonly HashSet<string> _buildTools = new(PathResolver.Comparer);
	private readonly Dictionary<string, HashSet<string>> _inputs = new(PathResolver.Comparer);
	private readonly List<(string Project, IMSBuildGlob Glob)> _inputGlobs = [];
	private readonly List<(string Project, bool Compiled, IMSBuildGlob Glob)> _itemGlobs = [];

	// Owned file to owning projects, project folder to its projects, and project to the projects that reference it.
	private readonly Dictionary<string, HashSet<string>> _owners = new(PathResolver.Comparer);
	private readonly Dictionary<string, HashSet<string>> _folders = new(PathResolver.Comparer);
	private readonly Dictionary<string, HashSet<string>> _dependants = new(PathResolver.Comparer);
	private readonly SortedSet<string> _projects = new(StringComparer.Ordinal);
	private readonly HashSet<string> _tests = new(PathResolver.Comparer);
	private readonly HashSet<string> _declaredNotTests = new(PathResolver.Comparer);
	private readonly List<(string Project, string AssetsFile, string[] Packages)> _restores = [];
	private HashSet<string>? _unrestored;
	private HashSet<string>? _mayMissPackages;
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
		=> Load(path, workspaceRoot, true, cancellationToken);

	// The item globs need a second evaluation of every project, and only a file that is gone is matched against them.
	internal static ProjectMap Load(string path, string workspaceRoot, bool matchItemGlobs, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentException.ThrowIfNullOrWhiteSpace(workspaceRoot);

		string fullRoot = Path.GetFullPath(workspaceRoot);
		ProjectMap map = new(Path.TrimEndingDirectorySeparator(WorkspacePath.Resolve(fullRoot, fullRoot)));
		string fullPath = Path.GetFullPath(path);
		try
		{
			map.Evaluate(fullPath, matchItemGlobs, cancellationToken);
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
	/// <para>
	/// A file that a project declares as its input belongs to that project. A file that no project names, and that is gone
	/// or lies in the folder of a project that could not be evaluated, belongs to the projects of the nearest project folder
	/// above it. A file that is gone belongs to every project whose item glob matches it as well.
	/// </para>
	/// <para>
	/// A folder, as git lists a submodule or a nested repository, belongs to the projects that own, declare or have their
	/// project file below it.
	/// </para>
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
			string[] fileOwners = [.. OwnersOf(file).Union(FindDeclaring(file), PathResolver.Comparer)];
			if (fileOwners.Length == 0)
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

	/// <summary>Gets the existing project files among some files that the solution does not hold, so that nothing builds them.</summary>
	internal string[] FindOutsideSolution(IEnumerable<string> files)
	{
		PathResolver resolver = new();
		return
		[
			.. files.Where(file => Path.GetExtension(file).ToUpperInvariant() is ".CSPROJ" or ".FSPROJ" or ".VBPROJ"
				&& File.Exists(file)
				&& !_projects.Contains(resolver.Resolve(file), PathResolver.Comparer)),
		];
	}

	/// <summary>Determines whether a changed path is neither a file nor a folder any more.</summary>
	internal static bool IsGone(string path) => !File.Exists(path) && !Directory.Exists(path);

	/// <summary>Determines whether a project compiles, generates from, embeds or copies a file to its output.</summary>
	internal bool IsBuiltFrom(string file)
		=> _built.Contains(file) || (IsGone(file) && _itemGlobs.Any(item => item.Compiled && item.Glob.IsMatch(file)));

	/// <summary>Determines whether a project declares that it runs for every change.</summary>
	internal bool AlwaysRuns(string project) => _alwaysRun.Contains(project);

	/// <summary>
	/// Determines whether a project declares that the child processes and containers it starts run no code of the
	/// workspace.
	/// </summary>
	internal bool TrustsChildren(string project) => _trustsChildren.Contains(project);

	/// <summary>Gets a project and every project it references, directly or through others.</summary>
	internal HashSet<string> ReferenceClosure(string project)
	{
		Queue<string> pending = new([project]);
		HashSet<string> closure = new(PathResolver.Comparer) { project };
		while (pending.TryDequeue(out string? next))
		{
			foreach (string referenced in _dependants
				.Where(pair => pair.Value.Contains(next))
				.Select(static pair => pair.Key)
				.Where(closure.Add))
			{
				pending.Enqueue(referenced);
			}
		}

		return closure;
	}

	/// <summary>
	/// Gets the projects of a project's references that run at build time, such as source generators and analyzers, and
	/// what they reference.
	/// </summary>
	internal HashSet<string> BuildTimeClosure(string project)
	{
		HashSet<string> found = new(PathResolver.Comparer);
		foreach (string tool in ReferenceClosure(project).Where(_buildTools.Contains))
		{
			found.UnionWith(ReferenceClosure(tool));
		}

		return found;
	}

	/// <summary>Gets the files that some of the projects own.</summary>
	internal IReadOnlyList<string> FindFilesOf(HashSet<string> projects)
		=> [.. _owners.Where(pair => pair.Value.Overlaps(projects)).Select(static pair => pair.Key)];

	/// <summary>Gets the projects that declare a file as their input, in ordinal order.</summary>
	/// <remarks>A glob is matched as well as the evaluated items, so that a file that is gone still counts.</remarks>
	internal IReadOnlyList<string> FindDeclaring(string file)
	{
		HashSet<string> declaring = Directory.Exists(file) ? Below(_inputs, file) : new(_inputs.GetValueOrDefault(file, []), PathResolver.Comparer);
		declaring.UnionWith(_inputGlobs.Where(input => input.Glob.IsMatch(file)).Select(static input => input.Project));
		return [.. declaring.Order(StringComparer.Ordinal)];
	}

	/// <summary>Gets the projects of the nearest project folder above a file, in ordinal order.</summary>
	internal IReadOnlyList<string> FindFolderProjects(string file)
	{
		for (string? folder = Path.GetDirectoryName(file); folder is not null && IsInside(folder); folder = Path.GetDirectoryName(folder))
		{
			if (_folders.TryGetValue(folder, out HashSet<string>? projects))
			{
				return [.. projects.Order(StringComparer.Ordinal)];
			}
		}

		return [];
	}

	/// <summary>Gets the projects that own a file, in ordinal order.</summary>
	internal IReadOnlyList<string> FindOwners(string file) => [.. OwnersOf(file).Order(StringComparer.Ordinal)];

	/// <summary>Gets the projects that reference a project directly, in ordinal order.</summary>
	internal IReadOnlyList<string> DependantsOf(string project)
		=> [.. _dependants.GetValueOrDefault(project, []).Order(StringComparer.Ordinal)];

	/// <summary>Determines whether the evaluation marks a project as a test project.</summary>
	internal bool IsTestProject(string project) => _tests.Contains(project);

	/// <summary>Determines whether a project is a test project, or cannot be told apart from one.</summary>
	/// <remarks>A package of a referenced project can be what marks a test project, so its restore counts too.</remarks>
	internal bool MayBeTestProject(string project)
	{
		if (_tests.Contains(project) || _failures.Any(failure => PathResolver.Comparer.Equals(failure.ProjectPath, project)))
		{
			return true;
		}

		_mayMissPackages ??= FindDependantsOfUnrestored();
		return _mayMissPackages.Contains(project) && !_declaredNotTests.Contains(project);
	}

	private HashSet<string> FindDependantsOfUnrestored()
	{
		Queue<string> pending = new(_projects.Where(NeedsRestore));
		HashSet<string> found = new(pending, PathResolver.Comparer);
		while (pending.TryDequeue(out string? project))
		{
			foreach (string dependant in DependantsOf(project).Where(found.Add))
			{
				pending.Enqueue(dependant);
			}
		}

		return found;
	}

	/// <summary>Determines whether a package of a project is not restored, so that its properties are missing.</summary>
	internal bool NeedsRestore(string project)
	{
		_unrestored ??= FindUnrestored();
		return _unrestored.Contains(project);
	}

	private HashSet<string> FindUnrestored()
	{
		Dictionary<string, HashSet<string>?> restored = new(PathResolver.Comparer);
		HashSet<string> unrestored = new(PathResolver.Comparer);
		foreach ((string project, string assetsFile, string[] packages) in _restores)
		{
			if (!restored.TryGetValue(assetsFile, out HashSet<string>? libraries))
			{
				restored.Add(assetsFile, libraries = ReadLibraries(assetsFile));
			}

			if (libraries is null || !packages.All(libraries.Contains))
			{
				unrestored.Add(project);
			}
		}

		return unrestored;
	}

	private static HashSet<string>? ReadLibraries(string assetsFile)
	{
		try
		{
			using JsonDocument assets = JsonDocument.Parse(File.ReadAllBytes(assetsFile));
			return assets.RootElement.GetProperty("libraries").EnumerateObject()
				.Select(static library => library.Name.Split('/')[0])
				.ToHashSet(StringComparer.OrdinalIgnoreCase);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or JsonException or KeyNotFoundException or InvalidOperationException)
		{
			return null;
		}
	}

	// A file that is gone has left the items that a wildcard gave it, so its folder and the item globs speak for it too.
	private HashSet<string> OwnersOf(string file)
	{
		if (Directory.Exists(file))
		{
			return Below(_owners, file);
		}

		bool gone = !File.Exists(file);
		HashSet<string> named = new(_owners.GetValueOrDefault(file, []), PathResolver.Comparer);
		if (named.Count > 0 && !gone)
		{
			return named;
		}

		if (gone)
		{
			// A folder that is gone, as a removed submodule, can still be named by items that no wildcard gave.
			named.UnionWith(Below(_owners, file));
			named.UnionWith(_itemGlobs.Where(item => item.Glob.IsMatch(file)).Select(static item => item.Project));
		}

		for (string? folder = Path.GetDirectoryName(file); folder is not null && IsInside(folder); folder = Path.GetDirectoryName(folder))
		{
			if (_folders.TryGetValue(folder, out HashSet<string>? projects))
			{
				if (gone || projects.Any(project => _failures.Any(failure => PathResolver.Comparer.Equals(failure.ProjectPath, project))))
				{
					named.UnionWith(projects);
				}

				break;
			}
		}

		return named;
	}

	private static HashSet<string> Below(Dictionary<string, HashSet<string>> map, string folder)
	{
		string prefix = Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;
		HashSet<string> found = new(PathResolver.Comparer);
		foreach ((string file, HashSet<string> projects) in map)
		{
			if (file.Length > prefix.Length && PathResolver.Comparer.Equals(file[..prefix.Length], prefix))
			{
				found.UnionWith(projects);
			}
		}

		return found;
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

	private void Evaluate(string path, bool matchItemGlobs, CancellationToken cancellationToken)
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
		AddGlobs(graph, collection, failed, matchItemGlobs);
		PathResolver resolver = new();
		_failures.AddRange(failed
			.Select(pair => new ProjectLoadFailure(resolver.Resolve(pair.Key), SecretRedactor.Redact(pair.Value)))
			.OrderBy(static failure => failure.ProjectPath, StringComparer.Ordinal));
	}

	// The evaluated items hold only the files that exist, so the globs themselves are read too, which needs a second
	// evaluation. The input globs are wanted only from a project whose files mention the item.
	private void AddGlobs(ProjectGraph graph, ProjectCollection collection, ConcurrentDictionary<string, string> failed, bool matchItemGlobs)
	{
		PathResolver resolver = new();
		Dictionary<string, bool> mentions = new(PathResolver.Comparer);
		foreach (ProjectGraphNode node in graph.ProjectNodes)
		{
			ProjectInstance instance = node.ProjectInstance;
			string project = resolver.Resolve(instance.FullPath);
			if (failed.ContainsKey(instance.FullPath))
			{
				continue;
			}

			bool declares = instance.ImportPaths.Where(IsInside).Prepend(instance.FullPath).Any(Mentions);
			if (!declares && !matchItemGlobs)
			{
				continue;
			}

			try
			{
				Project evaluated = new(instance.FullPath, instance.GlobalProperties, null, collection);
				if (declares)
				{
					_inputGlobs.AddRange(evaluated.GetAllGlobs(INPUT_ITEM).Select(glob => (project, glob.MsBuildGlob)));
				}

				foreach (string type in matchItemGlobs ? _itemTypes : [])
				{
					_itemGlobs.AddRange(evaluated.GetAllGlobs(type).Select(glob => (project, IsCompiled(type), glob.MsBuildGlob)));
				}
			}
			catch (Exception exception) when (exception is not OperationCanceledException)
			{
				failed[instance.FullPath] = exception.Message;
			}
		}

		bool Mentions(string file)
		{
			if (!mentions.TryGetValue(file, out bool found))
			{
				mentions.Add(file, found = File.Exists(file) && File.ReadAllText(file).Contains(INPUT_ITEM, StringComparison.OrdinalIgnoreCase));
			}

			return found;
		}
	}

	private void AddInputs(string project, ProjectInstance instance, PathResolver resolver)
	{
		if (string.Equals(instance.GetPropertyValue("AgentDotNetAlwaysRun"), bool.TrueString, StringComparison.OrdinalIgnoreCase))
		{
			_ = _alwaysRun.Add(project);
		}

		if (string.Equals(instance.GetPropertyValue("AgentDotNetChildrenRunNoWorkspaceCode"), bool.TrueString, StringComparison.OrdinalIgnoreCase))
		{
			_ = _trustsChildren.Add(project);
		}

		foreach (ProjectItemInstance item in instance.GetItems(INPUT_ITEM))
		{
			Link(_inputs, resolver.Resolve(item.GetMetadataValue("FullPath")), project);
		}

		foreach (string type in _itemTypes)
		{
			bool compiled = IsCompiled(type);
			_built.UnionWith(instance.GetItems(type)
				.Where(item => compiled || (item.GetMetadataValue("CopyToOutputDirectory") is { Length: > 0 } copy && !copy.Equals("Never", StringComparison.OrdinalIgnoreCase)))
				.Select(item => resolver.Resolve(item.GetMetadataValue("FullPath"))));
		}
	}

	// Content and None items reach a build only when they are copied to the output.
	private static bool IsCompiled(string type) => type is not ("Content" or "None");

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
			AddTestFacts(project, instance);
			AddInputs(project, instance, resolver);
			if (string.Equals(instance.GetPropertyValue("IsRoslynComponent"), bool.TrueString, StringComparison.OrdinalIgnoreCase))
			{
				_ = _buildTools.Add(project);
			}

			IEnumerable<string> files = instance.ImportPaths.Concat(
				_itemTypes.SelectMany(instance.GetItems).Select(static item => item.GetMetadataValue("FullPath")));
			foreach (string file in files.Select(resolver.Resolve).Where(IsInside))
			{
				Link(_owners, file, project);
			}

			// The declared items, not the edges of the node: the SDK makes the graph add every transitive reference as a
			// direct one. The frameworks of a multi-targeted project are nodes of the same path.
			foreach (ProjectItemInstance reference in instance.GetItems("ProjectReference"))
			{
				string referenced = resolver.Resolve(reference.GetMetadataValue("FullPath"));
				if (!PathResolver.Comparer.Equals(referenced, project))
				{
					Link(_dependants, referenced, project);
				}

				// An output that is not referenced as an assembly is used by the build itself.
				if (reference.GetMetadataValue("OutputItemType").Length > 0
					|| string.Equals(reference.GetMetadataValue("ReferenceOutputAssembly"), bool.FalseString, StringComparison.OrdinalIgnoreCase))
				{
					_ = _buildTools.Add(referenced);
				}
			}
		}
	}

	private void AddTestFacts(string project, ProjectInstance instance)
	{
		string declared = instance.GetPropertyValue("IsTestProject");
		if (TestProjectRule.IsTestProject(declared, instance.GetPropertyValue("IsTestingPlatformApplication")))
		{
			_ = _tests.Add(project);
		}
		else if (string.Equals(declared, bool.FalseString, StringComparison.OrdinalIgnoreCase))
		{
			_ = _declaredNotTests.Add(project);
		}

		string[] packages = [.. instance.GetItems("PackageReference").Select(static item => item.EvaluatedInclude)];
		if (packages.Length > 0)
		{
			_restores.Add((project, instance.GetPropertyValue("ProjectAssetsFile"), packages));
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
