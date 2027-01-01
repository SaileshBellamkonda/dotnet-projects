// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

internal static partial class NetTillerStandaloneRules
{
	/// <summary>
	/// Reads the package, framework and SDK references out of a project or props document.
	/// </summary>
	/// <param name="document">The parsed XML document.</param>
	/// <returns>The references the document declares, with semicolon-separated <c>Include</c> lists expanded.</returns>
	public static ProjectManifest ParseManifest(XDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);

		string? sdk = document.Root?.Attribute("Sdk")?.Value;

		return new ProjectManifest(
			IncludesOf(document, PackageReferenceElement, GlobalPackageReferenceElement),
			IncludesOf(document, FrameworkReferenceElement),
			sdk);
	}

	/// <summary>
	/// Reads a project's manifest from disk: its own project file plus every <c>build/*.props</c> and
	/// <c>build/*.targets</c> file beside it, because <c>Directory.Build.targets</c> imports those into every consumer.
	/// </summary>
	/// <param name="projectFile">The absolute path of the project file.</param>
	/// <returns>The merged manifest; the <see cref="ProjectManifest.Sdk"/> is the project file's own.</returns>
	public static ProjectManifest LoadManifest(string projectFile)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectFile);

		ProjectManifest own = ParseManifest(XDocument.Load(projectFile));
		string buildDirectory = Path.Combine(Path.GetDirectoryName(projectFile)!, "build");

		if (!Directory.Exists(buildDirectory))
		{
			return own;
		}

		List<ProjectManifest> buildFiles =
		[
			.. Directory.EnumerateFiles(buildDirectory, "*.props")
				.Concat(Directory.EnumerateFiles(buildDirectory, "*.targets"))
				.Select(static file => ParseManifest(XDocument.Load(file)))
		];

		return own with
		{
			PackageReferences = [.. own.PackageReferences.Concat(buildFiles.SelectMany(static file => file.PackageReferences))],
			FrameworkReferences = [.. own.FrameworkReferences.Concat(buildFiles.SelectMany(static file => file.FrameworkReferences))],
		};
	}

	/// <summary>
	/// Reads the manifest of every project in <paramref name="graph"/> from disk.
	/// </summary>
	/// <param name="graph">The parsed <c>src/</c> graph.</param>
	/// <returns>The manifests keyed by project name.</returns>
	public static IReadOnlyDictionary<string, ProjectManifest> LoadManifests(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return graph.Projects.ToDictionary(
			static project => project.Name,
			project => LoadManifest(Path.Combine(graph.RepositoryRoot, project.RelativePath)),
			StringComparer.Ordinal);
	}

	/// <summary>
	/// Reads a project that lives outside <c>src/</c> (such as a test project) into a <see cref="ProjectNode"/>.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="relativePath">The project file path relative to the repository root.</param>
	/// <returns>The node, with its product resolved by <see cref="ProductClassifier"/> and an arbitrary <see cref="ProjectTier"/> because it is not part of a <c>src/</c> tier.</returns>
	public static ProjectNode LoadProjectNode(string repositoryRoot, string relativePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

		string projectFile = Path.GetFullPath(Path.Combine(repositoryRoot, relativePath));
		string projectDirectory = Path.GetDirectoryName(projectFile)!;
		string normalizedRelativePath = relativePath.Replace('\\', '/');

		ImmutableArray<ProjectEdge> references =
		[
			.. XDocument.Load(projectFile)
				.Descendants(ProjectReferenceElement)
				.SelectMany(static element => IncludesOf(element), static (element, include) => (Include: include, AnalyzerOnly: ProjectReferenceGraph.IsAnalyzerReference(element)))
				.Select(reference => (FullPath: Path.GetFullPath(Path.Combine(projectDirectory, reference.Include.Replace('\\', Path.DirectorySeparatorChar))), reference.AnalyzerOnly))
				.Select(static reference => new ProjectEdge(Path.GetFileNameWithoutExtension(reference.FullPath), reference.FullPath, reference.AnalyzerOnly))
				.DistinctBy(static edge => edge.Name, StringComparer.Ordinal)
				.OrderBy(static edge => edge.Name, StringComparer.Ordinal)
		];

		string projectName = Path.GetFileNameWithoutExtension(projectFile);

		return new ProjectNode(
			projectName,
			normalizedRelativePath,
			ProjectTier.Library,
			ProductClassifier.Classify(projectName, normalizedRelativePath),
			references);
	}

	/// <summary>
	/// Reads a project that lives outside <c>src/</c> (such as a test project) together with every project it references beneath <c>test/</c>
	/// (such as the shared test library), recursively, so a closure walk does not stop at a node that is missing from the graph.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="relativePath">The project file path relative to the repository root.</param>
	/// <returns>The project and the <c>test/</c> projects it reaches, ordered by name, each a plain project node.</returns>
	public static List<ProjectNode> LoadTestProjectTree(string repositoryRoot, string relativePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

		string testRoot = Path.GetFullPath(Path.Combine(repositoryRoot, "test")) + Path.DirectorySeparatorChar;
		Dictionary<string, ProjectNode> loaded = new(StringComparer.Ordinal);
		Stack<string> pending = new();
		pending.Push(relativePath);

		while (pending.Count > 0)
		{
			ProjectNode node = LoadProjectNode(repositoryRoot, pending.Pop());

			if (!loaded.TryAdd(node.Name, node))
			{
				continue;
			}

			foreach (ProjectEdge edge in node.References.Where(edge => edge.FullPath.StartsWith(testRoot, StringComparison.Ordinal)))
			{
				pending.Push(Path.GetRelativePath(repositoryRoot, edge.FullPath));
			}
		}

		return [.. loaded.Values.OrderBy(static project => project.Name, StringComparer.Ordinal)];
	}

	/// <summary>
	/// Compares the <c>ProjectReference</c>s a project declares with the exact set it may declare. A project under
	/// <c>test/nettiller/</c> may also reference any project of <c>src/ssh/</c>.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <param name="allowed">The names of the projects it may reference, all of which it must reference.</param>
	/// <returns>One message for every reference that is not allowed and for every allowed project it does not reference.</returns>
	public static List<string> FindUnexpectedReferences(ProjectNode project, IEnumerable<string> allowed)
	{
		ArgumentNullException.ThrowIfNull(project);
		ArgumentNullException.ThrowIfNull(allowed);

		HashSet<string> allowedNames = new(allowed, StringComparer.Ordinal);
		bool mayTakeSsh = project.RelativePath.StartsWith("test/nettiller/", StringComparison.Ordinal);

		return
		[
			.. project.References
				.Where(edge => !edge.AnalyzerOnly && !allowedNames.Contains(edge.Name))
				.Where(edge => !(mayTakeSsh && edge.FullPath.Replace('\\', '/').Contains("/src/ssh/", StringComparison.Ordinal)))
				.Select(edge => $"{project.Name} references {edge.Name}"),
			.. allowedNames
				.Order(StringComparer.Ordinal)
				.Where(name => !project.DependencyNames.Contains(name, StringComparer.Ordinal))
				.Select(name => $"{project.Name} does not reference {name}"),
		];
	}

	/// <summary>
	/// Compares the <c>ProjectReference</c>s of a protocol package with the exact set it may declare, leaving out the
	/// references that <see cref="SshProductRules.MayReference"/> grants it into the <c>ssh</c> product.
	/// </summary>
	/// <param name="graph">The project graph, which says to which product a referenced project belongs.</param>
	/// <param name="project">The protocol package.</param>
	/// <param name="allowed">The names of the projects it must reference and, besides the granted ones, may reference.</param>
	/// <returns>The messages of <see cref="FindUnexpectedReferences"/> for the other references.</returns>
	public static List<string> FindUnexpectedProtocolReferences(ProjectReferenceGraph graph, ProjectNode project, IEnumerable<string> allowed)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(project);

		ProjectNode judged = project with
		{
			References =
			[
				.. project.References.Where(edge => !(graph.Find(edge.Name) is { Product: "ssh" } && SshProductRules.MayReference(project, edge.Name))),
			],
		};

		return FindUnexpectedReferences(judged, allowed);
	}

	/// <summary>
	/// Reads the items the shared build files inject into every project beneath the supplied project files: the
	/// <c>Directory.Build.props</c>/<c>.targets</c> chain from each project up to the repository root, the root
	/// <c>Directory.Packages.props</c> (for <c>GlobalPackageReference</c>) and every root <c>build/*.props|*.targets</c> file.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="projectFiles">The absolute paths of the project files whose ancestry is scanned.</param>
	/// <returns>The injected items, each with the conditions that guard it.</returns>
	public static CentralReferences LoadCentralReferences(string repositoryRoot, IEnumerable<string> projectFiles)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentNullException.ThrowIfNull(projectFiles);

		HashSet<string> files = new(StringComparer.Ordinal);
		string root = Path.GetFullPath(repositoryRoot);

		foreach (string projectFile in projectFiles)
		{
			for (DirectoryInfo? directory = new(Path.GetDirectoryName(Path.GetFullPath(projectFile))!);
				directory is not null && directory.FullName.StartsWith(root, StringComparison.Ordinal);
				directory = directory.Parent)
			{
				AddIfExists(files, Path.Combine(directory.FullName, "Directory.Build.props"));
				AddIfExists(files, Path.Combine(directory.FullName, "Directory.Build.targets"));
			}
		}

		AddIfExists(files, Path.Combine(root, "Directory.Packages.props"));

		string buildDirectory = Path.Combine(root, "build");
		if (Directory.Exists(buildDirectory))
		{
			foreach (string file in Directory.EnumerateFiles(buildDirectory, "*.props").Concat(Directory.EnumerateFiles(buildDirectory, "*.targets")))
			{
				files.Add(file);
			}
		}

		return new CentralReferences(files.Order(StringComparer.Ordinal).SelectMany(static file => CentralItemsOf(XDocument.Load(file))));
	}

	/// <summary>
	/// Reads the injected items out of one shared build file.
	/// </summary>
	/// <param name="document">The parsed props, targets or packages file.</param>
	/// <returns>The project, package and global package items, each with its guarding conditions.</returns>
	public static IEnumerable<CentralItem> CentralItemsOf(XDocument document)
	{
		ArgumentNullException.ThrowIfNull(document);

		foreach (XElement element in document.Descendants())
		{
			string kind = element.Name.LocalName;
			if (kind is not (ProjectReferenceElement or PackageReferenceElement or GlobalPackageReferenceElement))
			{
				continue;
			}

			ImmutableArray<string> conditions =
			[
				.. element.AncestorsAndSelf()
					.Reverse()
					.Select(static ancestor => ancestor.Attribute("Condition")?.Value)
					.Where(static condition => !string.IsNullOrWhiteSpace(condition))
					.Select(static condition => condition!.Trim())
			];

			foreach (string include in IncludesOf(element))
			{
				yield return kind == ProjectReferenceElement
					? new CentralItem(true, Path.GetFileNameWithoutExtension(include.Replace(SolutionDirToken, string.Empty, StringComparison.Ordinal).Replace('\\', '/')), conditions)
					: new CentralItem(false, include, conditions);
			}
		}
	}

	/// <summary>
	/// Computes the names of everything reachable from <paramref name="root"/>: its declared references plus the project
	/// references the shared build files inject into it and into each project it reaches. The root itself is excluded.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="root">The project to start from.</param>
	/// <param name="central">The centrally injected items, evaluated per project.</param>
	/// <returns>
	/// The reachable project names, including injected names that match no project in <paramref name="graph"/>, so a
	/// forbidden injection cannot hide by pointing outside <c>src/</c>.
	/// </returns>
	public static HashSet<string> ReachableNames(ProjectReferenceGraph graph, ProjectNode root, CentralReferences central)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(root);
		ArgumentNullException.ThrowIfNull(central);

		HashSet<string> reached = new(StringComparer.Ordinal) { root.Name };
		Stack<ProjectNode> pending = new();
		pending.Push(root);

		while (pending.Count > 0)
		{
			ProjectNode current = pending.Pop();

			foreach (string name in current.DependencyNames.Concat(central.ProjectsFor(current.Name)))
			{
				if (reached.Add(name) && graph.Find(name) is { } project)
				{
					pending.Push(project);
				}
			}
		}

		reached.Remove(root.Name);
		return reached;
	}

	/// <summary>
	/// Computes every project in <paramref name="graph"/> reachable from <paramref name="root"/>, as
	/// <see cref="ReachableNames"/> does. The root itself is excluded.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="root">The project to start from.</param>
	/// <param name="central">The centrally injected items, evaluated per project.</param>
	/// <returns>The projects <paramref name="root"/> reaches.</returns>
	public static List<ProjectNode> ClosureOf(ProjectReferenceGraph graph, ProjectNode root, CentralReferences central) =>
		[.. ReachableNames(graph, root, central).Select(graph.Find).OfType<ProjectNode>()];
}
