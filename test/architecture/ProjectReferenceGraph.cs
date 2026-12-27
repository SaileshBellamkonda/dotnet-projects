// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Classifies a project into the product-first architecture's structural role, derived purely from its path and
/// name — never declared per project. <c>src/apps/</c> and <c>src/foundation/</c> are structural locations, not
/// name prefixes, and the <c>.Abstractions</c> suffix is already load-bearing elsewhere (it drives
/// <c>RootNamespace</c> trimming in <c>build/AfterMicrosoftCommonProps.props</c>), so deriving the tier from them
/// carries no more rename risk than the path/name data every other rule in this graph already relies on.
/// </summary>
internal enum ProjectTier
{
	/// <summary>
	/// A dependency-sink, cross-cutting utility with no product knowledge (the target architecture's
	/// <c>foundation/</c>) — referenceable from every other tier, and itself referencing only other Foundation
	/// projects.
	/// </summary>
	Foundation = 1,

	/// <summary>
	/// A contracts project holding the interfaces its product's implementation satisfies — for example
	/// <c>Workflow.Abstractions</c> (the workflow product's storage SPI). Identified by the <c>.Abstractions</c>
	/// name suffix.
	/// </summary>
	Contract = 2,

	/// <summary>
	/// A concrete implementation library within one product, including its presentation projects.
	/// </summary>
	Library = 3,

	/// <summary>
	/// A runnable <c>Apps.*</c> composition root. Never published, and exempt from the cross-product whitelist the
	/// other tiers enforce, because wiring DI across products is exactly what a composition root is for.
	/// </summary>
	App = 4,
}

/// <summary>
/// Represents a single <c>ProjectReference</c> edge declared by a project file.
/// </summary>
/// <param name="Name">The referenced project's name without its <c>.csproj</c> extension.</param>
/// <param name="FullPath">The absolute path the <c>Include</c> attribute resolves to.</param>
/// <param name="AnalyzerOnly">
/// Whether the reference only runs the project as an analyzer while the referencing project is compiled, see
/// <see cref="ProjectReferenceGraph.IsAnalyzerReference"/>. Such an edge is no dependency: the assembly is not referenced and
/// nothing flows to a consumer.
/// </param>
internal sealed record ProjectEdge(string Name, string FullPath, bool AnalyzerOnly = false);

/// <summary>
/// Represents a single project in the source tree together with the references it declares.
/// </summary>
/// <param name="Name">The project name without its <c>.csproj</c> extension, for example <c>Workflow.Steps.Data</c>.</param>
/// <param name="RelativePath">The project path relative to the repository root, using forward slashes.</param>
/// <param name="Tier">The product-first structural role, derived from <paramref name="RelativePath"/>/<paramref name="Name"/> by <see cref="ProjectTier"/>'s own classification rule.</param>
/// <param name="Product">
/// The product the project belongs to (for example <c>workflow</c>, <c>foundation</c>), resolved by
/// <see cref="ProductClassifier"/>, or <see langword="null"/> when it resolves to none.
/// </param>
/// <param name="References">The <c>ProjectReference</c> edges the project declares, ordered by name.</param>
internal sealed record ProjectNode(
	string Name,
	string RelativePath,
	ProjectTier Tier,
	string? Product,
	ImmutableArray<ProjectEdge> References)
{
	/// <summary>
	/// Gets the names of the projects this one depends on: every reference but the analyzer-only ones.
	/// </summary>
	/// <value>The referenced project names, in the order of <see cref="References"/>.</value>
	public IEnumerable<string> DependencyNames => References.Where(static edge => !edge.AnalyzerOnly).Select(static edge => edge.Name);
}

/// <summary>
/// A lazily-loaded, immutable view of the <c>src/</c> project-reference graph, parsed straight from the
/// <c>.csproj</c> files on disk.
/// </summary>
/// <remarks>
/// <para>
/// The graph is built from the references each project <em>declares</em>. References injected centrally by
/// <c>build/BeforeMicrosoftNETSdkTargets.props</c> are excluded here and covered separately by
/// <see cref="BuildSystemInvariantTests"/>, which proves those injected edges can only ever point at foundation/.
/// </para>
/// <para>
/// Parsing the project files rather than reflecting over compiled assemblies keeps these tests independent of build
/// configuration and target framework, and lets them run without referencing every project in the solution. It also
/// matches how the dependency rules are actually written and reviewed.
/// </para>
/// </remarks>
internal sealed class ProjectReferenceGraph
{
	/// <summary>
	/// The solution file used to locate the repository root when walking up from the test output directory.
	/// </summary>
	public const string SOLUTION_FILE_NAME = "dotnet-projects.slnx";

	private static readonly Lazy<ProjectReferenceGraph> _lazyInstance = new(Load);

	private readonly Dictionary<string, ProjectNode> _projectsByName;

	private ProjectReferenceGraph(string repositoryRoot, ImmutableArray<ProjectNode> projects)
	{
		RepositoryRoot = repositoryRoot;
		Projects = projects;
		_projectsByName = projects.ToDictionary(static project => project.Name, StringComparer.Ordinal);
	}

	/// <summary>
	/// Gets the shared graph instance, parsed once per test run.
	/// </summary>
	public static ProjectReferenceGraph Instance => _lazyInstance.Value;

	/// <summary>
	/// Creates a graph over a caller-supplied set of projects instead of the <c>src/</c> tree on disk.
	/// </summary>
	/// <remarks>
	/// Exists so a rule test can prove that its rule <em>fails</em>: it feeds a synthetic graph containing a
	/// deliberate violation through the same <see cref="TransitiveDependenciesOf"/> walk the production rules use.
	/// The parsed <see cref="Instance"/> is unaffected.
	/// </remarks>
	/// <param name="repositoryRoot">The absolute path reported as <see cref="RepositoryRoot"/>.</param>
	/// <param name="projects">The projects making up the graph.</param>
	/// <returns>A graph over exactly <paramref name="projects"/>, ordered by name.</returns>
	public static ProjectReferenceGraph Create(string repositoryRoot, IEnumerable<ProjectNode> projects)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentNullException.ThrowIfNull(projects);

		return new ProjectReferenceGraph(
			repositoryRoot,
			[.. projects.OrderBy(static project => project.Name, StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Gets the absolute path of the repository root, that is, the directory containing the solution file.
	/// </summary>
	public string RepositoryRoot { get; }

	/// <summary>
	/// Gets every project discovered beneath <c>src/</c>, ordered by name.
	/// </summary>
	public ImmutableArray<ProjectNode> Projects { get; }

	/// <summary>
	/// Resolves a project by name.
	/// </summary>
	/// <param name="name">The project name without its extension.</param>
	/// <returns>The matching node, or <see langword="null"/> when the name refers to a project outside <c>src/</c>.</returns>
	public ProjectNode? Find(string name) => _projectsByName.GetValueOrDefault(name);

	/// <summary>
	/// Says whether a <c>ProjectReference</c> only runs an analyzer: <c>OutputItemType</c> Analyzer,
	/// <c>ReferenceOutputAssembly</c> false and <c>PrivateAssets</c> all. A reference that misses a part of this form is a dependency.
	/// </summary>
	/// <param name="reference">The <c>ProjectReference</c> element.</param>
	/// <returns><see langword="true"/> when the reference has the analyzer form.</returns>
	public static bool IsAnalyzerReference(XElement reference)
	{
		ArgumentNullException.ThrowIfNull(reference);

		return Has(reference, "OutputItemType", "Analyzer")
			&& Has(reference, "ReferenceOutputAssembly", "false")
			&& Has(reference, "PrivateAssets", "all");

		static bool Has(XElement element, string name, string value)
			=> string.Equals(element.Attribute(name)?.Value ?? element.Element(name)?.Value, value, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Walks the declared reference edges from <paramref name="project"/> and returns every project reachable from it,
	/// excluding the project itself. Analyzer-only edges are not followed.
	/// </summary>
	/// <param name="project">The project to start from.</param>
	/// <returns>The transitive closure of <paramref name="project"/>'s references.</returns>
	public IReadOnlyCollection<ProjectNode> TransitiveDependenciesOf(ProjectNode project)
	{
		ArgumentNullException.ThrowIfNull(project);

		Dictionary<string, ProjectNode> reachable = new(StringComparer.Ordinal);
		Stack<ProjectNode> pending = new();
		pending.Push(project);

		while (pending.Count > 0)
		{
			ProjectNode current = pending.Pop();

			foreach (ProjectEdge edge in current.References.Where(static edge => !edge.AnalyzerOnly))
			{
				if (Find(edge.Name) is not { } reference || !reachable.TryAdd(reference.Name, reference))
				{
					continue;
				}

				pending.Push(reference);
			}
		}

		reachable.Remove(project.Name);
		return reachable.Values;
	}

	/// <summary>
	/// Locates the repository root by walking up from the test output directory until the solution file is found.
	/// </summary>
	/// <returns>The absolute path of the repository root.</returns>
	/// <exception cref="InvalidOperationException">The solution file was not found in any ancestor directory.</exception>
	public static string FindRepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, SOLUTION_FILE_NAME)))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException(
			$"Could not locate '{SOLUTION_FILE_NAME}' in any ancestor of '{AppContext.BaseDirectory}'.");
	}

	private static ProjectReferenceGraph Load()
	{
		string repositoryRoot = FindRepositoryRoot();
		string sourceRoot = Path.Combine(repositoryRoot, "src");

		ImmutableArray<ProjectNode> projects =
		[
			.. Directory
				.EnumerateFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories)
				.Where(projectFile => !IsInExcludedDirectory(repositoryRoot, projectFile))
				.Select(projectFile => LoadProject(repositoryRoot, projectFile))
				.OrderBy(static project => project.Name, StringComparer.Ordinal)
		];

		return new ProjectReferenceGraph(repositoryRoot, projects);
	}

	/// <summary>
	/// Reports whether a discovered file sits inside a directory this graph never walks.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root. Folders above it are not examined.</param>
	/// <param name="file">The absolute path of the discovered file.</param>
	/// <returns><see langword="true"/> when the path below the root passes through an excluded directory.</returns>
	/// <remarks>
	/// A dependency tree can contain a project file that is not part of this solution, and picking one up would put
	/// a phantom node into the dependency graph — where it would either fail a rule the repository does not own, or
	/// pass one vacuously. Excluded from the outset rather than after a front end first lands under <c>src/</c>.
	/// </remarks>
	internal static bool IsInExcludedDirectory(string repositoryRoot, string file)
		=> Path
			.GetRelativePath(repositoryRoot, file)
			.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
			.Any(static segment =>
				segment.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
				|| segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
				|| segment.Equals("obj", StringComparison.OrdinalIgnoreCase));

	private static ProjectNode LoadProject(string repositoryRoot, string projectFile)
	{
		string projectName = Path.GetFileNameWithoutExtension(projectFile);
		string projectDirectory = Path.GetDirectoryName(projectFile)!;
		XDocument projectDocument = XDocument.Load(projectFile);

		ImmutableArray<ProjectEdge> references =
		[
			.. projectDocument
				.Descendants("ProjectReference")
				.Where(static element => !string.IsNullOrWhiteSpace(element.Attribute("Include")?.Value))
				.Select(element => Resolve(projectDirectory, element.Attribute("Include")!.Value) with { AnalyzerOnly = IsAnalyzerReference(element) })
				.DistinctBy(static edge => edge.Name, StringComparer.Ordinal)
				.OrderBy(static edge => edge.Name, StringComparer.Ordinal)
		];

		string relativePath = Path.GetRelativePath(repositoryRoot, projectFile).Replace('\\', '/');
		ProjectTier tier = ClassifyTier(projectName, relativePath);
		string? product = ProductClassifier.Classify(projectName, relativePath);

		return new ProjectNode(projectName, relativePath, tier, product, references);
	}

	private static ProjectEdge Resolve(string projectDirectory, string include)
	{
		string normalized = include.Replace('\\', Path.DirectorySeparatorChar);
		string fullPath = Path.GetFullPath(Path.Combine(projectDirectory, normalized));
		return new ProjectEdge(Path.GetFileNameWithoutExtension(fullPath), fullPath);
	}

	/// <summary>
	/// Classifies a project's <see cref="ProjectTier"/> purely from its path and name — no MSBuild property backs
	/// this, so there is nothing to evaluate or fall back through.
	/// </summary>
	/// <param name="projectName">The project name without its <c>.csproj</c> extension.</param>
	/// <param name="relativePath">The project path relative to the repository root, using forward slashes.</param>
	/// <returns>The classified tier.</returns>
	private static ProjectTier ClassifyTier(string projectName, string relativePath)
		=> relativePath.StartsWith("src/apps/", StringComparison.Ordinal) ? ProjectTier.App
		: relativePath.StartsWith("src/foundation/", StringComparison.Ordinal) ? ProjectTier.Foundation
		: projectName.EndsWith(".Abstractions", StringComparison.Ordinal) ? ProjectTier.Contract
		: ProjectTier.Library;
}
