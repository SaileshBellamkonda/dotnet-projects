// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The rules behind <see cref="VendorDriverRuleTests"/>: the weight budget of the vendor driver projects (<c>NetTiller.Drivers.&lt;Vendor&gt;</c>) and of the umbrella package of the device drivers (<c>NetTiller.Drivers</c>), so that a
/// consumer that adds a vendor carries the core, the profiles package and nothing else, and a consumer that adds the umbrella carries the core and the vendors the umbrella names.
/// </summary>
/// <remarks>
/// <para>
/// A vendor project is a project below <c>src/nettiller</c> whose name is <c>NetTiller.Drivers.</c> followed by exactly one segment (<see cref="IsVendorProject"/>). The umbrella (<c>NetTiller.Drivers</c>), a test project (a name that ends in
/// <c>.Tests</c>), a project with a <c>Workflow</c> or <c>DTFx</c> name segment (an engine-facing layer, which other rules govern) and a name with a further segment after the vendor are not vendors and are not judged here. The set is
/// derived from the project files, so it may be empty: every rule passes on an empty set and is proven by the fixtures of <see cref="VendorDriverRuleTests"/>.
/// </para>
/// <para>
/// A vendor project references <c>NetTiller.Core</c> (it must) and may reference <c>NetTiller.Profiles</c>, and nothing else: no other project, so no TextExtract project, no other vendor, no protocol package and no Workflow, DTFx or
/// ASP.NET project; it declares no package; it uses no web SDK and declares no ASP.NET framework reference; and it grants <c>InternalsVisibleTo</c> exactly once, to its own test project (<c>NetTiller.Drivers.&lt;Vendor&gt;.Tests</c>).
/// A finding of the reference clause says what the offending project is (a TextExtract project, another vendor, a protocol package, a Workflow or DTFx project) so that each forbidden thing has a line of its own.
/// </para>
/// <para>
/// The umbrella references <c>NetTiller.Core</c> (it must) and may reference vendor projects, and nothing else: not the profiles package, not a protocol package, not a TextExtract project, not any other project; it declares no package.
/// It need not reference every vendor, because the set of vendors it adds is the umbrella's own choice.
/// </para>
/// <para>
/// The projects below <c>src/nettiller/Drivers</c> are found by their path and not by their name, so that a project that the name-based classification skips cannot escape the budget. The only project files allowed there are the umbrella at
/// <c>src/nettiller/Drivers/NetTiller.Drivers.csproj</c> and each vendor at <c>src/nettiller/Drivers/&lt;Vendor&gt;/NetTiller.Drivers.&lt;Vendor&gt;.csproj</c>, where the folder is named like the vendor segment of the project name
/// (<see cref="FindMisplacedProjects"/>). Any other project file there is a finding of the vendor rule: a name with a further segment (<c>NetTiller.Drivers.Acme.Helper</c>), a prefix in another case (<c>Nettiller.Drivers.Acme</c>), a test project,
/// an engine-facing layer, a project whose name differs from its folder, a project nested deeper. A vendor-owned helper project is deliberately not allowed: the layout has no place for one, so it would be a project that no clause judges.
/// </para>
/// <para>
/// The rules read what project files declare: the project file and the <c>build/*.props</c> and <c>build/*.targets</c> files beside it (<see cref="NetTillerStandaloneRules.LoadManifest"/>), and the grants of the project items, the
/// <c>AssemblyAttribute</c> items and the assembly attributes of the C# sources (<see cref="ReadGrants"/>). They cannot see what a package brings with it. The grants and the packages of a <c>Directory.Build.props</c> or
/// <c>Directory.Build.targets</c> file are not read.
/// </para>
/// <para>
/// A <c>ProjectReference</c> that a build file adds is invisible to the project graph, which holds what the project files declare. The reference clauses therefore judge a graph in which those references are merged
/// (<see cref="WithBuildReferences"/>): the <c>ProjectReference</c> items of the <c>build/*.props</c> and <c>build/*.targets</c> files beside a project and, for a project at or below <c>src/nettiller/Drivers</c>, of the
/// <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> files of its folder and of each folder above it up to and including <c>src/nettiller/Drivers</c> (<see cref="LoadBuildReferences"/>). The shared graph is not changed.
/// </para>
/// <para>
/// The umbrella pulls every vendor it references into the closure of its consumer, so only the umbrella itself and the composition roots under <c>src/apps</c> may reference it (<see cref="FindUmbrellaReferrers"/>). Hosts and test projects
/// outside <c>src</c> are held to the exact reference sets that other rules pin.
/// </para>
/// <para>
/// The folder of the drivers is a scan root of the reflection and banned-API scans, and a root that must exist, because vendor projects are in it: <see cref="FindDriversFolderNotRequired"/> turns a scan that treats the
/// folder as optional while a vendor project exists into a finding, so that the folder cannot become optional again.
/// </para>
/// </remarks>
internal static class VendorDriverRules
{
	/// <summary>
	/// The name of the umbrella package of the device drivers.
	/// </summary>
	public const string UMBRELLA_NAME = "NetTiller.Drivers";

	private const string DRIVERS_FOLDER = "src/nettiller/Drivers";

	private const string PROJECT_EXTENSION = ".csproj";

	private const string SOURCE_FOLDER = "src/";

	private const string COMPOSITION_ROOT_FOLDER = "src/apps/";

	private const string VENDOR_PREFIX = UMBRELLA_NAME + ".";

	private const string CORE_NAME = "NetTiller.Core";

	private const string PROFILES_NAME = "NetTiller.Profiles";

	private const string TEST_PROJECT_SUFFIX = ".Tests";

	private const string TEXT_EXTRACT_SEGMENT = "TextExtract";

	/// <summary>
	/// Determines whether a project is a vendor driver project: <c>NetTiller.Drivers.&lt;Vendor&gt;</c>.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> when the name is <c>NetTiller.Drivers.</c> followed by exactly one segment, that segment is not <c>Tests</c> and it is not a <c>Workflow</c> or <c>DTFx</c> segment; the match is on the exact case. The umbrella
	/// (<c>NetTiller.Drivers</c>), a name that only starts like the prefix (<c>NetTiller.DriversLike.Acme</c>) and a name with a further segment after the vendor (a test project or a helper) are not vendors.
	/// </returns>
	public static bool IsVendorProject(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return projectName.StartsWith(VENDOR_PREFIX, StringComparison.Ordinal)
			&& projectName.Length > VENDOR_PREFIX.Length
			&& !projectName.AsSpan(VENDOR_PREFIX.Length).Contains('.')
			&& !projectName.EndsWith(TEST_PROJECT_SUFFIX, StringComparison.Ordinal)
			&& !NetTillerStandaloneRules.HasEngineSegment(projectName);
	}

	/// <summary>
	/// Derives the vendor project names from repository-relative file paths.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths (forward slashes) to look at; only project files below <c>src/nettiller</c> count.</param>
	/// <returns>The names of the standalone NetTiller projects that are vendor projects, in ordinal order; empty when there is none.</returns>
	public static ImmutableArray<string> DeriveVendorProjects(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		return [.. NetTillerStandaloneRules.DeriveNetTillerProjects(trackedPaths).Where(static name => IsVendorProject(name))];
	}

	/// <summary>
	/// Finds the vendor projects of a graph.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>The projects for which <see cref="IsVendorProject"/> holds, in the order of the graph (by name); empty when there is none.</returns>
	public static List<ProjectNode> FindVendors(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return [.. graph.Projects.Where(static project => IsVendorProject(project.Name))];
	}

	/// <summary>
	/// Reads the assembly names that a project grants <c>InternalsVisibleTo</c> access to: the items of its project file, those of the build files beside it and the assembly attributes of its C# sources.
	/// </summary>
	/// <param name="project">The parsed project file.</param>
	/// <param name="buildFiles">The parsed <c>build/*.props</c> and <c>build/*.targets</c> files beside the project file.</param>
	/// <param name="sources">The parsed C# sources of the project.</param>
	/// <returns>The names in the order project file, build files, sources; a <c>$(...)</c> property reference in a name is removed, so a name written with the assembly name prefix and suffix reads as the bare name.</returns>
	public static IReadOnlyList<string> ReadGrants(XDocument project, IEnumerable<XDocument> buildFiles, IEnumerable<CSharpSourceFile> sources)
	{
		ArgumentNullException.ThrowIfNull(project);
		ArgumentNullException.ThrowIfNull(buildFiles);
		ArgumentNullException.ThrowIfNull(sources);

		return
		[
			.. CorePurityRules.ReadGrants(project),
			.. buildFiles.SelectMany(static file => CorePurityRules.ReadGrants(file)),
			.. CorePurityRules.FindAssemblyGrants(sources),
		];
	}

	/// <summary>
	/// Reads the grants of a project from disk: the project file, the build files beside it and the C# sources among the given tracked files that belong to the project itself.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="project">The project; its <see cref="ProjectNode.RelativePath"/> locates the folder.</param>
	/// <param name="trackedPaths">The repository-relative paths (forward slashes) of the tracked files; a C# source counts when it lies below the folder of the project file, whole folders compared, and below no project that sits in a folder below it.</param>
	/// <returns>The grants, as <see cref="ReadGrants"/> reads them; a source that is not in <paramref name="trackedPaths"/> is not read.</returns>
	public static IReadOnlyList<string> LoadGrants(string repositoryRoot, ProjectNode project, IEnumerable<string> trackedPaths)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentNullException.ThrowIfNull(project);
		ArgumentNullException.ThrowIfNull(trackedPaths);

		string projectFile = Path.Combine(repositoryRoot, project.RelativePath);
		string buildDirectory = Path.Combine(Path.GetDirectoryName(projectFile)!, "build");
		XDocument[] buildFiles = Directory.Exists(buildDirectory)
			? [.. Directory.EnumerateFiles(buildDirectory, "*.props").Concat(Directory.EnumerateFiles(buildDirectory, "*.targets")).Order(StringComparer.Ordinal).Select(static file => XDocument.Load(file))]
			: [];
		CSharpSourceFile[] sources =
		[
			.. EngineSeamRules.SelectOwnFiles(project.RelativePath, trackedPaths)
				.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
				.Select(path => CSharpSourceFile.Load(repositoryRoot, path)),
		];

		return ReadGrants(XDocument.Load(projectFile), buildFiles, sources);
	}

	/// <summary>
	/// Reads the names of the projects that build files reference with <c>ProjectReference</c> items.
	/// </summary>
	/// <param name="buildFiles">The parsed props and targets files.</param>
	/// <returns>
	/// The names without their extension, in file and document order, duplicates kept; a semicolon-separated <c>Include</c> list is expanded, the folder part of a path (with either kind of separator and with property references) is dropped, and an
	/// item without an <c>Include</c> (an <c>Update</c> or a <c>Remove</c>) adds nothing.
	/// </returns>
	public static IReadOnlyList<string> ReadBuildReferences(IEnumerable<XDocument> buildFiles)
	{
		ArgumentNullException.ThrowIfNull(buildFiles);

		return
		[
			.. buildFiles
				.SelectMany(static file => file.Descendants("ProjectReference"))
				.Select(static element => element.Attribute("Include")?.Value)
				.Where(static include => !string.IsNullOrWhiteSpace(include))
				.SelectMany(static include => include!.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
				.Select(static include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
				.Where(static name => !string.IsNullOrWhiteSpace(name)),
		];
	}

	/// <summary>
	/// Reads, from disk, the names of the projects that the build files of a project reference: the <c>build/*.props</c> and <c>build/*.targets</c> files beside it and, for a project at or below <c>src/nettiller/Drivers</c>, the
	/// <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> files of its folder and of every folder above it up to and including <c>src/nettiller/Drivers</c>.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="project">The project; its <see cref="ProjectNode.RelativePath"/> locates the folder.</param>
	/// <returns>The names, as <see cref="ReadBuildReferences"/> reads them; empty when no such file exists. The <c>Directory.Build</c> files of a sibling folder and those of the folders above <c>src/nettiller/Drivers</c> are not read.</returns>
	public static IReadOnlyList<string> LoadBuildReferences(string repositoryRoot, ProjectNode project)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentNullException.ThrowIfNull(project);

		string folder = project.RelativePath[..project.RelativePath.LastIndexOf('/')];
		string buildDirectory = Path.Combine(repositoryRoot, folder, "build");
		List<string> files = [];

		if (Directory.Exists(buildDirectory))
		{
			files.AddRange(Directory.EnumerateFiles(buildDirectory, "*.props").Order(StringComparer.Ordinal));
			files.AddRange(Directory.EnumerateFiles(buildDirectory, "*.targets").Order(StringComparer.Ordinal));
		}

		if (string.Equals(folder, DRIVERS_FOLDER, StringComparison.Ordinal) || folder.StartsWith(DRIVERS_FOLDER + "/", StringComparison.Ordinal))
		{
			for (string current = folder; ; current = current[..current.LastIndexOf('/')])
			{
				foreach (string name in (string[])["Directory.Build.props", "Directory.Build.targets"])
				{
					string file = Path.Combine(repositoryRoot, current, name);

					if (File.Exists(file))
					{
						files.Add(file);
					}
				}

				if (string.Equals(current, DRIVERS_FOLDER, StringComparison.Ordinal))
				{
					break;
				}
			}
		}

		return ReadBuildReferences(files.Select(static file => XDocument.Load(file)));
	}

	/// <summary>
	/// Reads, from disk, the names of the projects that the build files of every project of a graph reference.
	/// </summary>
	/// <param name="graph">The project graph; its <see cref="ProjectReferenceGraph.RepositoryRoot"/> locates the files.</param>
	/// <returns>The names of the projects that each project's build files reference (see <see cref="LoadBuildReferences"/>), keyed by project name; a project without such a reference has an empty entry.</returns>
	public static IReadOnlyDictionary<string, IReadOnlyList<string>> LoadAllBuildReferences(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return graph.Projects.ToDictionary(static project => project.Name, project => LoadBuildReferences(graph.RepositoryRoot, project), StringComparer.Ordinal);
	}

	/// <summary>
	/// Merges the references that build files add into the references of the projects of a graph.
	/// </summary>
	/// <param name="graph">The project graph, which holds what the project files declare.</param>
	/// <param name="buildReferences">The names of the projects that each project's build files reference, keyed by project name; a missing entry adds nothing.</param>
	/// <returns>
	/// A new graph over the same projects whose references are those of the project file together with the ones of the build files, each name once and in name order; the edge of a reference that only a build file declares carries an empty
	/// <see cref="ProjectEdge.FullPath"/>, because an <c>Include</c> with a property reference cannot be resolved. The given graph is not changed.
	/// </returns>
	public static ProjectReferenceGraph WithBuildReferences(ProjectReferenceGraph graph, IReadOnlyDictionary<string, IReadOnlyList<string>> buildReferences)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(buildReferences);

		return ProjectReferenceGraph.Create(
			graph.RepositoryRoot,
			graph.Projects.Select(project => project with
			{
				References =
				[
					.. project.References
						.Concat((buildReferences.GetValueOrDefault(project.Name) ?? []).Select(static name => new ProjectEdge(name, string.Empty)))
						.DistinctBy(static edge => edge.Name, StringComparer.Ordinal)
						.OrderBy(static edge => edge.Name, StringComparer.Ordinal),
				],
			}));
	}

	/// <summary>
	/// Finds the project files below <c>src/nettiller/Drivers</c> that are neither the umbrella nor a vendor project in the folder of its vendor.
	/// </summary>
	/// <param name="projectPaths">The repository-relative paths (forward slashes) to look at; only project files below <c>src/nettiller/Drivers</c> count.</param>
	/// <returns>
	/// One line per misplaced project file, in ordinal order of the paths, without duplicates; empty when every project file there is <c>src/nettiller/Drivers/NetTiller.Drivers.csproj</c> or
	/// <c>src/nettiller/Drivers/&lt;Vendor&gt;/NetTiller.Drivers.&lt;Vendor&gt;.csproj</c> with a name that <see cref="IsVendorProject"/> accepts and a folder named exactly like the vendor segment.
	/// </returns>
	public static List<string> FindMisplacedProjects(IEnumerable<string> projectPaths)
	{
		ArgumentNullException.ThrowIfNull(projectPaths);

		return
		[
			.. projectPaths
				.Where(static path => path.StartsWith(DRIVERS_FOLDER + "/", StringComparison.Ordinal) && path.EndsWith(PROJECT_EXTENSION, StringComparison.OrdinalIgnoreCase))
				.Where(static path => !IsConformingLocation(path))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal)
				.Select(static path => $"{path} is below {DRIVERS_FOLDER} but is neither {UMBRELLA_NAME} nor a vendor project {VENDOR_PREFIX}<Vendor> in the folder <Vendor>"),
		];
	}

	/// <summary>
	/// Checks that the folder of the drivers is a required root once a vendor project exists.
	/// </summary>
	/// <param name="vendors">The names of the vendor projects that exist; the folder may be optional while there is none.</param>
	/// <param name="requiredRoots">The roots that the scan requires to exist or to hold a file.</param>
	/// <param name="optionalRoots">The roots that the scan reads when they exist and skips when they do not.</param>
	/// <param name="scan">What the roots belong to, for the line (for example the reflection scan).</param>
	/// <returns>
	/// Empty when there is no vendor, and when <c>src/nettiller/Drivers</c> is among <paramref name="requiredRoots"/> and not among <paramref name="optionalRoots"/> (the names compared exactly); otherwise one line that says so. A folder that is
	/// optional, or that is in both lists, or in neither, does not count as required.
	/// </returns>
	public static List<string> FindDriversFolderNotRequired(IReadOnlyCollection<string> vendors, IEnumerable<string> requiredRoots, IEnumerable<string> optionalRoots, string scan)
	{
		ArgumentNullException.ThrowIfNull(vendors);
		ArgumentNullException.ThrowIfNull(requiredRoots);
		ArgumentNullException.ThrowIfNull(optionalRoots);
		ArgumentException.ThrowIfNullOrWhiteSpace(scan);

		if (vendors.Count == 0)
		{
			return [];
		}

		bool required = requiredRoots.Contains(DRIVERS_FOLDER, StringComparer.Ordinal) && !optionalRoots.Contains(DRIVERS_FOLDER, StringComparer.Ordinal);

		return required ? [] : [$"{scan} does not require {DRIVERS_FOLDER} while vendor projects exist ({string.Join(", ", vendors)}); make it a required root and not an optional one"];
	}

	/// <summary>
	/// Finds the projects that reference the umbrella without being allowed to: any project below <c>src</c> other than the composition roots below <c>src/apps</c>.
	/// </summary>
	/// <param name="graph">The project graph; give it the references that build files add (see <see cref="WithBuildReferences"/>) to see them as well.</param>
	/// <returns>
	/// One line per referrer, in the order of the graph (by name); empty when only the composition roots reference the umbrella. A project outside <c>src</c> (a sample, a test project) is not judged here, and the folders are compared whole, so
	/// <c>src/appsLike</c> is not <c>src/apps</c>.
	/// </returns>
	public static List<string> FindUmbrellaReferrers(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return
		[
			.. graph.Projects
				.Where(static project => project.RelativePath.StartsWith(SOURCE_FOLDER, StringComparison.Ordinal)
					&& !project.RelativePath.StartsWith(COMPOSITION_ROOT_FOLDER, StringComparison.Ordinal)
					&& project.References.Any(static edge => string.Equals(edge.Name, UMBRELLA_NAME, StringComparison.Ordinal)))
				.Select(static project => $"{project.Name} references {UMBRELLA_NAME}, which only the composition roots under src/apps may reference"),
		];
	}

	/// <summary>
	/// Checks every vendor project of a graph.
	/// </summary>
	/// <param name="graph">The project graph; its vendors are found by <see cref="IsVendorProject"/>.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <param name="grants">The grants keyed by project name, as <see cref="ReadGrants"/> reads them; a missing entry means the project grants nothing.</param>
	/// <returns>
	/// One line per finding; empty when every vendor holds to the shape, and when there is no vendor. The projects below <c>src/nettiller/Drivers</c> that are neither the umbrella nor a vendor in its own folder come first
	/// (see <see cref="FindMisplacedProjects"/>, by path, whatever their name). The vendors follow in name order; for one vendor the lines come in this order: the references (in name order, each with what the project is), the missing core,
	/// the declared packages, the ASP.NET framework references, the web SDK, the grants. A vendor without an entry in <paramref name="grants"/> grants nothing, so it is reported for the missing grant.
	/// </returns>
	public static List<string> FindVendorViolations(
		ProjectReferenceGraph graph,
		IReadOnlyDictionary<string, ProjectManifest> manifests,
		IReadOnlyDictionary<string, IReadOnlyList<string>> grants)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(manifests);
		ArgumentNullException.ThrowIfNull(grants);

		List<string> violations = FindMisplacedProjects(graph.Projects.Select(static project => project.RelativePath));

		foreach (ProjectNode vendor in FindVendors(graph))
		{
			ProjectManifest manifest = manifests.GetValueOrDefault(vendor.Name) ?? ProjectManifest.Empty;

			violations.AddRange(CheckVendorReferences(vendor));
			violations.AddRange(CheckVendorManifest(vendor.Name, manifest));
			violations.AddRange(CheckVendorGrants(vendor.Name, grants.GetValueOrDefault(vendor.Name) ?? []));
		}

		return violations;
	}

	/// <summary>
	/// Checks the umbrella package of the device drivers.
	/// </summary>
	/// <param name="graph">The project graph; it must hold <see cref="UMBRELLA_NAME"/>.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <returns>
	/// One line per finding; empty when the umbrella references <c>NetTiller.Core</c> and vendor projects only and declares no package. A graph without the umbrella is a finding, so the rule cannot pass on a missing project. The lines come
	/// in this order: the references (in name order, each with what the project is), the missing core, the declared packages.
	/// </returns>
	public static List<string> FindUmbrellaViolations(ProjectReferenceGraph graph, IReadOnlyDictionary<string, ProjectManifest> manifests)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(manifests);

		if (graph.Find(UMBRELLA_NAME) is not { } umbrella)
		{
			return [$"{UMBRELLA_NAME} is not a project of the graph, so its shape cannot be checked"];
		}

		List<string> violations = [];

		foreach (ProjectEdge edge in umbrella.References.OrderBy(static edge => edge.Name, StringComparer.Ordinal))
		{
			if (string.Equals(edge.Name, CORE_NAME, StringComparison.Ordinal) || IsVendorProject(edge.Name))
			{
				continue;
			}

			violations.Add($"{umbrella.Name} references {edge.Name}{DescribeForUmbrella(edge.Name)}");
		}

		if (!ReferencesCore(umbrella))
		{
			violations.Add($"{umbrella.Name} does not reference {CORE_NAME}");
		}

		violations.AddRange((manifests.GetValueOrDefault(umbrella.Name) ?? ProjectManifest.Empty).PackageReferences.Select(id => $"{umbrella.Name} declares package {id}"));

		return violations;
	}

	private static IEnumerable<string> CheckVendorReferences(ProjectNode vendor)
	{
		foreach (ProjectEdge edge in vendor.References.OrderBy(static edge => edge.Name, StringComparer.Ordinal))
		{
			if (edge.Name is CORE_NAME or PROFILES_NAME)
			{
				continue;
			}

			yield return $"{vendor.Name} references {edge.Name}{DescribeForVendor(edge.Name)}";
		}

		if (!ReferencesCore(vendor))
		{
			yield return $"{vendor.Name} does not reference {CORE_NAME}";
		}
	}

	private static IEnumerable<string> CheckVendorManifest(string name, ProjectManifest manifest)
	{
		foreach (string id in manifest.PackageReferences)
		{
			yield return $"{name} declares package {id}";
		}

		foreach (string id in manifest.FrameworkReferences.Where(static id => NetTillerStandaloneRules.IsWebHostPackage(id)))
		{
			yield return $"{name} declares FrameworkReference {id}";
		}

		if (NetTillerStandaloneRules.IsWebHostSdk(manifest.Sdk))
		{
			yield return $"{name} uses SDK {manifest.Sdk}";
		}
	}

	private static IEnumerable<string> CheckVendorGrants(string name, IReadOnlyList<string> grants)
	{
		string ownTests = name + TEST_PROJECT_SUFFIX;

		if (grants.Count == 0)
		{
			yield return $"{name} grants no InternalsVisibleTo, but its test project {ownTests} needs one";
		}

		foreach (string grant in grants.Where(grant => !string.Equals(grant, ownTests, StringComparison.Ordinal)))
		{
			yield return $"{name} grants InternalsVisibleTo to {grant}, which is not its own test project {ownTests}";
		}

		if (grants.Count > 1)
		{
			yield return $"{name} grants {grants.Count} InternalsVisibleTo items, but exactly one is allowed";
		}
	}

	// The two shapes that a project file below the drivers folder may have: the umbrella in the folder itself, and a vendor in a folder named like its vendor segment.
	private static bool IsConformingLocation(string path)
	{
		string withoutExtension = path[..^PROJECT_EXTENSION.Length];
		string name = withoutExtension[(withoutExtension.LastIndexOf('/') + 1)..];

		return string.Equals(withoutExtension, $"{DRIVERS_FOLDER}/{UMBRELLA_NAME}", StringComparison.Ordinal)
			|| (!string.IsNullOrWhiteSpace(name) && IsVendorProject(name) && string.Equals(withoutExtension, $"{DRIVERS_FOLDER}/{name[VENDOR_PREFIX.Length..]}/{name}", StringComparison.Ordinal));
	}

	private static bool ReferencesCore(ProjectNode project) =>
		project.References.Any(static edge => string.Equals(edge.Name, CORE_NAME, StringComparison.Ordinal));

	// What a referenced project is, for the line that names it; empty for a project that falls under none of the forbidden things, which is then forbidden only for not being allowed.
	private static string DescribeForVendor(string referenced) => referenced switch
	{
		_ when IsTextExtractProject(referenced) => ", a TextExtract project",
		_ when IsVendorProject(referenced) => ", another vendor project",
		_ when NetTillerStandaloneRules.IsProtocolProject(referenced) => ", a protocol package",
		_ when NetTillerStandaloneRules.HasEngineSegment(referenced) => ", a Workflow or DTFx project",
		_ => string.Empty,
	};

	private static string DescribeForUmbrella(string referenced) => referenced switch
	{
		PROFILES_NAME => ", the profiles package that only the vendor projects reference",
		_ when IsTextExtractProject(referenced) => ", a TextExtract project",
		_ when NetTillerStandaloneRules.IsProtocolProject(referenced) => ", a protocol package",
		_ when NetTillerStandaloneRules.HasEngineSegment(referenced) => ", a Workflow or DTFx project",
		_ => string.Empty,
	};

	// A whole dot-separated segment, so NetTiller.Templates.TextExtract and TextExtract count and NetTiller.TextExtractLike does not.
	private static bool IsTextExtractProject(string name) =>
		name.Split('.').Contains(TEXT_EXTRACT_SEGMENT, StringComparer.Ordinal);
}
