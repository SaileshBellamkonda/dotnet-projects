// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

internal static partial class NetTillerStandaloneRules
{
	/// <summary>
	/// Rule (a): no root reaches <c>Workflow</c> or any <c>Workflow.*</c> project, however many hops away or through
	/// whichever central injection.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="roots">The standalone NetTiller projects (or the standalone integration test project) to check.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <returns>One line per offending reach; empty when the rule holds.</returns>
	public static List<string> FindForbiddenProjectReferences(ProjectReferenceGraph graph, IEnumerable<ProjectNode> roots, CentralReferences central)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(roots);
		ArgumentNullException.ThrowIfNull(central);

		List<string> violations = [];

		foreach (ProjectNode root in roots)
		{
			violations.AddRange(ReachableNames(graph, root, central)
				.Where(static name => IsForbiddenProject(name))
				.Order(StringComparer.Ordinal)
				.Select(name => $"{root.Name} reaches {name}"));
		}

		return violations;
	}

	/// <summary>
	/// Rule (b): no project in any root's closure declares, or has injected into it, a package whose id names the
	/// workflow engine.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="roots">The standalone NetTiller projects (or the standalone integration test project) to check.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <returns>One line per offending package reference; empty when the rule holds.</returns>
	public static List<string> FindForbiddenPackageReferences(
		ProjectReferenceGraph graph,
		IEnumerable<ProjectNode> roots,
		CentralReferences central,
		IReadOnlyDictionary<string, ProjectManifest> manifests)
	{
		ArgumentNullException.ThrowIfNull(central);

		List<string> violations = [];

		foreach (ProjectNode project in RootsAndClosures(graph, roots, central))
		{
			violations.AddRange(ManifestOf(manifests, project).PackageReferences
				.Where(static id => IsForbiddenPackage(id))
				.Select(id => $"{project.Name} declares package {id}"));

			violations.AddRange(central.PackagesFor(project.Name)
				.Where(static id => IsForbiddenPackage(id))
				.Select(id => $"{project.Name} gets package {id} injected by the shared build files"));
		}

		return violations;
	}

	/// <summary>
	/// Rule (d): no project in any root's closure references <c>Microsoft.AspNetCore.*</c>, the concrete
	/// <c>Microsoft.Extensions.Hosting</c> packages, the ASP.NET shared framework, or a web/worker SDK, whether declared
	/// or injected by the shared build files.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="roots">The standalone NetTiller projects to check.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <returns>One line per offending reference; empty when the rule holds.</returns>
	public static List<string> FindWebHostReferences(
		ProjectReferenceGraph graph,
		IEnumerable<ProjectNode> roots,
		CentralReferences central,
		IReadOnlyDictionary<string, ProjectManifest> manifests)
	{
		ArgumentNullException.ThrowIfNull(central);

		List<string> violations = [];

		foreach (ProjectNode project in RootsAndClosures(graph, roots, central))
		{
			ProjectManifest manifest = ManifestOf(manifests, project);

			violations.AddRange(manifest.PackageReferences
				.Where(static id => IsWebHostPackage(id))
				.Select(id => $"{project.Name} declares package {id}"));

			violations.AddRange(manifest.FrameworkReferences
				.Where(static id => IsWebHostPackage(id))
				.Select(id => $"{project.Name} declares FrameworkReference {id}"));

			violations.AddRange(central.PackagesFor(project.Name)
				.Where(static id => IsWebHostPackage(id))
				.Select(id => $"{project.Name} gets package {id} injected by the shared build files"));

			if (IsWebHostSdk(manifest.Sdk))
			{
				violations.Add($"{project.Name} uses SDK {manifest.Sdk}");
			}
		}

		return violations;
	}

	/// <summary>
	/// Rule (c): the supplied projects declare no package reference at all.
	/// </summary>
	/// <param name="projects">The projects that must declare no package references.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <returns>One line per declared package reference; empty when the rule holds.</returns>
	public static List<string> FindDeclaredPackageReferences(IEnumerable<ProjectNode> projects, IReadOnlyDictionary<string, ProjectManifest> manifests)
	{
		ArgumentNullException.ThrowIfNull(projects);

		return
		[
			.. projects.SelectMany(project => ManifestOf(manifests, project).PackageReferences
				.Select(id => $"{project.Name} declares package {id}"))
		];
	}

	/// <summary>
	/// Rule (e): a wire-protocol plugin package is reached by nothing but its own tests. No root reaches a <c>NetTiller.Protocol.*</c> project other than itself, so the
	/// core, the template packages and the plugins stay independent of one another and the dependency points one way, from the plugin to <c>NetTiller.Core</c>.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="roots">The <c>NetTiller.Core*</c> projects to check.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <returns>One line per offending reach; empty when the rule holds.</returns>
	public static List<string> FindProtocolPackageReaches(ProjectReferenceGraph graph, IEnumerable<ProjectNode> roots, CentralReferences central)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(roots);
		ArgumentNullException.ThrowIfNull(central);

		List<string> violations = [];

		foreach (ProjectNode root in roots)
		{
			violations.AddRange(ReachableNames(graph, root, central)
				.Where(static name => IsProtocolProject(name))
				.Order(StringComparer.Ordinal)
				.Select(name => $"{root.Name} reaches {name}"));
		}

		return violations;
	}

	/// <summary>
	/// Determines whether a project is the body of a workflow or Durable Task layer: a <c>NetTiller</c> project with a <c>Workflow</c> or <c>DTFx</c> name segment that is not a step layer (<c>.Steps</c>) or an activity
	/// layer (<c>.Activities</c>). The workflow classes, the orchestrations, their contract projects and the helpers that build their input are bodies; they work from plain data that the step and activity layers serve.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a body of the built-in layers or of a pack.</returns>
	/// <remarks>
	/// Projects of other products (the workflow engine itself, <c>ServiceNow.Workflow</c>) are not bodies in this sense, whatever their names. Inside a protocol pack (a name that starts with <c>NetTiller.Protocol.</c>) only the step layer
	/// and the activity layer (<see cref="IsProtocolPackSatellite"/>) are no bodies: rule (g) governs them, and it lets them reference the protocol package of their own pack, whose closure holds the core. The contracts and the bodies
	/// of a protocol pack, and a name that only ends like such a layer, are bodies, so they reach neither the core, nor the protocol package, nor a step layer.
	/// </remarks>
	public static bool IsBodyProject(string projectName) =>
		projectName.StartsWith("NetTiller.", StringComparison.Ordinal)
		&& HasEngineSegment(projectName)
		&& !(projectName.StartsWith("NetTiller.Protocol.", StringComparison.Ordinal) ? IsProtocolPackSatellite(projectName) : IsStepOrActivityLayer(projectName));

	/// <summary>
	/// Determines whether a project must not be reached from a body: any <c>NetTiller</c> project that has no engine segment (the core, the profiles package, a protocol package, the core of a pack, a template package) and
	/// any step or activity layer, the built-in one or a pack's.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a project that only the step and activity layers may reference.</returns>
	public static bool IsForbiddenForBody(string projectName) =>
		projectName.StartsWith("NetTiller.", StringComparison.Ordinal) && (!HasEngineSegment(projectName) || IsStepOrActivityLayer(projectName));

	/// <summary>
	/// Rule (i): no body of the workflow and Durable Task layers, of the built-in layers or of any pack, reaches <c>NetTiller.Core</c>, the profiles package, the core of a pack or a step or activity layer, directly, through any
	/// chain of projects or through a shared build file. The bodies work from plain data; only the step and activity layers, which run against a device, may reference those projects.
	/// </summary>
	/// <param name="graph">The project graph; its bodies are found by <see cref="IsBodyProject"/>.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <returns>One line per offending reach; empty when the rule holds.</returns>
	public static List<string> FindBodyReaches(ProjectReferenceGraph graph, CentralReferences central)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(central);

		List<string> violations = [];

		foreach (ProjectNode root in graph.Projects.Where(static project => IsBodyProject(project.Name)))
		{
			violations.AddRange(ReachableNames(graph, root, central)
				.Where(static name => IsForbiddenForBody(name))
				.Order(StringComparer.Ordinal)
				.Select(name => $"{root.Name} reaches {name}"));
		}

		return violations;
	}

	/// <summary>
	/// Compares the engine folders of the project files below <c>src/nettiller</c> with the engine segments of their names, so that the derivation of the standalone projects can exclude by folder or by name alike.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths to look at; only project files below <c>src/nettiller</c> count.</param>
	/// <returns>
	/// One line per finding, in path order: a project below a <c>Workflow</c> or <c>DTFx</c> folder whose name has no engine segment, a project with an engine segment in its name that sits below no such folder, and an engine folder
	/// that is not directly under <c>src/nettiller</c> or under a folder that holds a project (the core of the pack; an ancestor of that folder does not count), and a project below a built-in engine folder
	/// (<c>src/nettiller/Workflow</c>, <c>src/nettiller/DTFx</c>) that is not a layer of the built-in engine (<c>NetTiller.&lt;Engine&gt;</c>, <c>NetTiller.&lt;Engine&gt;.*</c>), because a pack keeps its engine layers below its own folder;
	/// empty when folder and name agree everywhere. For one project the findings come in that order.
	/// </returns>
	public static List<string> FindEngineFolderMismatches(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		List<string> projectPaths =
		[
			.. trackedPaths
				.Select(static path => path.Replace('\\', '/'))
				.Where(static path => path.StartsWith(NETTILLER_SOURCE_ROOT + "/", StringComparison.Ordinal) && path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
		HashSet<string> projectFolders = new(projectPaths.Select(static path => path[..path.LastIndexOf('/')]), StringComparer.Ordinal);
		List<string> violations = [];

		foreach (string path in projectPaths)
		{
			string[] segments = path.Split('/');
			int engineFolder = Array.FindIndex(segments, 0, segments.Length - 1, static segment => EngineSegments.Contains(segment, StringComparer.Ordinal));
			bool nameHasSegment = HasEngineSegment(Path.GetFileNameWithoutExtension(path));

			if (engineFolder < 0)
			{
				if (nameHasSegment)
				{
					violations.Add($"{path}: has a Workflow or DTFx name segment but sits outside a Workflow or DTFx folder");
				}

				continue;
			}

			if (!nameHasSegment)
			{
				violations.Add($"{path}: sits below the {segments[engineFolder]} folder but its name has no Workflow or DTFx segment");
			}

			string parent = string.Join('/', segments[..engineFolder]);

			if (string.Equals(parent, NETTILLER_SOURCE_ROOT, StringComparison.Ordinal))
			{
				string name = Path.GetFileNameWithoutExtension(path);
				string builtIn = $"NetTiller.{segments[engineFolder]}";

				if (!string.Equals(name, builtIn, StringComparison.Ordinal) && !name.StartsWith(builtIn + ".", StringComparison.Ordinal))
				{
					violations.Add($"{path}: below the built-in {segments[engineFolder]} folder only {builtIn} and its layers ({builtIn}.*) belong");
				}
			}
			else if (!projectFolders.Contains(parent))
			{
				violations.Add($"{path}: the {segments[engineFolder]} folder is not directly under src/nettiller or under a folder that holds a project");
			}
		}

		return violations;
	}

	// The protocol package that the step layer or the activity layer of a protocol pack is paired with: the segments of the name before its first engine segment, when they are NetTiller.Protocol and at least one segment for the
	// protocol and the engine segment is followed by exactly its layer (Workflow.Steps, DTFx.Activities); null for every other name, the contracts and the bodies of a protocol pack included.
	private static string? ProtocolPackageOf(string projectName)
	{
		string[] segments = projectName.Split('.');
		int engine = Array.FindIndex(segments, static segment => EngineSegments.Contains(segment, StringComparer.Ordinal));

		return engine >= MIN_SEGMENTS_BEFORE_ENGINE
			&& segments.Length == engine + 2
			&& string.Equals(segments[0], "NetTiller", StringComparison.Ordinal)
			&& string.Equals(segments[1], "Protocol", StringComparison.Ordinal)
			&& IsLayerOfEngine(segments[engine], segments[engine + 1])
				? string.Join('.', segments[..engine])
				: null;
	}

	private static bool IsLayerOfEngine(string engine, string layer) =>
		(string.Equals(engine, "Workflow", StringComparison.Ordinal) && string.Equals(layer, "Steps", StringComparison.Ordinal))
		|| (string.Equals(engine, "DTFx", StringComparison.Ordinal) && string.Equals(layer, "Activities", StringComparison.Ordinal));

	private static bool IsStepOrActivityLayer(string projectName) =>
		projectName.EndsWith(".Steps", StringComparison.Ordinal) || projectName.EndsWith(".Activities", StringComparison.Ordinal);

	/// <summary>
	/// Rule (g): a protocol package is referenced under <c>src/</c> only by the composition roots and by the step layer and the activity layer of its own pack (<see cref="IsPairedProtocolSatellite"/>), and by nobody else: such
	/// a layer reaches the protocol package of its own pack and no other, and the contracts and bodies of a protocol pack reach none. Tests, the test kit and the hosts under <c>samples/</c> sit outside the source graph and have
	/// rules of their own.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One line per offending <c>ProjectReference</c>; empty when the rule holds.</returns>
	public static List<string> FindUnexpectedProtocolReferrers(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		return
		[
			.. graph.Projects
				.Where(static project => project.Tier != ProjectTier.App)
				.SelectMany(project => project.References
					.Where(edge => IsProtocolProject(edge.Name) && !IsPairedProtocolSatellite(project.Name, edge.Name))
					.Select(edge => $"{project.Name} references {edge.Name}"))
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Rule (f): a package is declared by no project in any root's closure, whether in the project file, in its own <c>build/</c> props or injected by the shared build files. Used to
	/// keep a wire library (the SSH package) out of every project that is not its plugin, so the core and the other plugins never depend on it.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="roots">The projects to check together with everything they reach.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <param name="packageId">The package id, compared ignoring case.</param>
	/// <returns>One line per offending declaration; empty when the rule holds.</returns>
	public static List<string> FindPackageInClosure(
		ProjectReferenceGraph graph,
		IEnumerable<ProjectNode> roots,
		CentralReferences central,
		IReadOnlyDictionary<string, ProjectManifest> manifests,
		string packageId)
	{
		ArgumentNullException.ThrowIfNull(central);
		ArgumentException.ThrowIfNullOrWhiteSpace(packageId);

		List<string> violations = [];

		foreach (ProjectNode project in RootsAndClosures(graph, roots, central))
		{
			if (ManifestOf(manifests, project).PackageReferences.Contains(packageId, StringComparer.OrdinalIgnoreCase))
			{
				violations.Add($"{project.Name} declares package {packageId}");
			}

			if (central.PackagesFor(project.Name).Contains(packageId, StringComparer.OrdinalIgnoreCase))
			{
				violations.Add($"{project.Name} gets package {packageId} injected by the shared build files");
			}
		}

		return violations;
	}

	/// <summary>
	/// A package is named by no build file: no <c>PackageReference</c> or <c>GlobalPackageReference</c> declares it and no <c>PackageVersion</c> pins it.
	/// </summary>
	/// <param name="buildFiles">The parsed project and build files, keyed by the path that a finding names.</param>
	/// <param name="packageId">The package id, compared ignoring case.</param>
	/// <returns>One line per offending item, in the order of the paths; empty when the rule holds.</returns>
	public static List<string> FindPackageMentions(IReadOnlyDictionary<string, XDocument> buildFiles, string packageId)
	{
		ArgumentNullException.ThrowIfNull(buildFiles);
		ArgumentException.ThrowIfNullOrWhiteSpace(packageId);

		return
		[
			.. buildFiles.OrderBy(static file => file.Key, StringComparer.Ordinal)
				.SelectMany(file => file.Value.Descendants()
					.Where(static item => item.Name.LocalName is "PackageReference" or "GlobalPackageReference" or "PackageVersion")
					.Where(item => ((string?)item.Attribute("Include") ?? (string?)item.Attribute("Update") ?? string.Empty)
						.Split(';', StringSplitOptions.TrimEntries)
						.Contains(packageId, StringComparer.OrdinalIgnoreCase))
					.Select(item => $"{file.Key} {(item.Name.LocalName == "PackageVersion" ? "pins" : "declares")} {packageId}")),
		];
	}

	private static List<ProjectNode> RootsAndClosures(ProjectReferenceGraph graph, IEnumerable<ProjectNode> roots, CentralReferences central)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(roots);

		Dictionary<string, ProjectNode> all = new(StringComparer.Ordinal);

		foreach (ProjectNode root in roots)
		{
			all.TryAdd(root.Name, root);

			foreach (ProjectNode dependency in ClosureOf(graph, root, central))
			{
				all.TryAdd(dependency.Name, dependency);
			}
		}

		return [.. all.Values];
	}

	private static ProjectManifest ManifestOf(IReadOnlyDictionary<string, ProjectManifest> manifests, ProjectNode project) =>
		manifests.GetValueOrDefault(project.Name) ?? ProjectManifest.Empty;

	private static string[] IncludesOf(XElement element) =>
		(element.Attribute("Include")?.Value ?? string.Empty)
			.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

	private static ImmutableArray<string> IncludesOf(XDocument document, params string[] elementNames) =>
	[
		.. document
			.Descendants()
			.Where(element => elementNames.Contains(element.Name.LocalName, StringComparer.Ordinal))
			.SelectMany(static element => IncludesOf(element))
	];

	private static void AddIfExists(HashSet<string> files, string path)
	{
		if (File.Exists(path))
		{
			files.Add(path);
		}
	}
}
