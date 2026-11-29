// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The package, framework and SDK references a project file contributes, which <see cref="ProjectNode"/> does not carry.
/// </summary>
/// <param name="PackageReferences">The package ids the project (and its own <c>build/</c> props) reference.</param>
/// <param name="FrameworkReferences">The <c>FrameworkReference</c> names the project declares.</param>
/// <param name="Sdk">The project's <c>Sdk</c> attribute, or <see langword="null"/> when it declares none.</param>
internal sealed record ProjectManifest(ImmutableArray<string> PackageReferences, ImmutableArray<string> FrameworkReferences, string? Sdk)
{
	/// <summary>
	/// Gets a manifest that contributes nothing.
	/// </summary>
	public static ProjectManifest Empty { get; } = new([], [], null);
}

/// <summary>
/// One <c>ProjectReference</c>, <c>PackageReference</c> or <c>GlobalPackageReference</c> item declared in a shared build
/// file, together with the <c>Condition</c> of the item and of every element that encloses it.
/// </summary>
/// <param name="IsProject"><see langword="true"/> for a <c>ProjectReference</c>; <see langword="false"/> for a package.</param>
/// <param name="Include">The project name (for a project) or package id (for a package).</param>
/// <param name="Conditions">The <c>Condition</c> attributes of the item and its ancestors; every one must hold.</param>
internal sealed record CentralItem(bool IsProject, string Include, ImmutableArray<string> Conditions);

/// <summary>
/// The references the shared build files inject into projects that never declare them, resolved per project name.
/// </summary>
internal sealed class CentralReferences
{
	private readonly ImmutableArray<CentralItem> _items;

	/// <summary>
	/// Initializes a new instance of the <see cref="CentralReferences"/> class.
	/// </summary>
	/// <param name="items">The injected items.</param>
	public CentralReferences(IEnumerable<CentralItem> items)
	{
		ArgumentNullException.ThrowIfNull(items);
		_items = [.. items];
	}

	/// <summary>
	/// Gets an injection set that contributes nothing.
	/// </summary>
	public static CentralReferences None { get; } = new([]);

	/// <summary>
	/// Creates an injection set whose items apply to every project.
	/// </summary>
	/// <param name="projects">The names of the injected projects.</param>
	/// <param name="packages">The ids of the injected packages.</param>
	/// <returns>The injection set.</returns>
	public static CentralReferences Unconditional(IEnumerable<string> projects, IEnumerable<string> packages)
	{
		ArgumentNullException.ThrowIfNull(projects);
		ArgumentNullException.ThrowIfNull(packages);

		return new([
			.. projects.Select(static name => new CentralItem(true, name, [])),
			.. packages.Select(static id => new CentralItem(false, id, [])),
		]);
	}

	/// <summary>
	/// Gets the projects injected into <paramref name="projectName"/>.
	/// </summary>
	/// <param name="projectName">The project the items are injected into.</param>
	/// <returns>The names of the injected projects.</returns>
	public IEnumerable<string> ProjectsFor(string projectName) => ItemsFor(projectName, isProject: true);

	/// <summary>
	/// Gets the packages injected into <paramref name="projectName"/>.
	/// </summary>
	/// <param name="projectName">The project the items are injected into.</param>
	/// <returns>The injected package ids.</returns>
	public IEnumerable<string> PackagesFor(string projectName) => ItemsFor(projectName, isProject: false);

	private IEnumerable<string> ItemsFor(string projectName, bool isProject) => _items
		.Where(item => item.IsProject == isProject
			&& item.Conditions.All(condition => MSBuildConditionEvaluator.AppliesTo(condition, projectName)))
		.Select(static item => item.Include)
		.Distinct(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// The rules and file readers behind <see cref="NetTillerStandaloneRuleTests"/>: proof that <c>NetTiller.Core</c>,
/// <c>NetTiller.Templates.TextExtract</c> (with the engine <c>TextExtract</c> behind it) work in any DI, Generic Host or ASP.NET application and never
/// need the workflow engine.
/// </summary>
/// <remarks>
/// <para>
/// The product-first dependency rules in <see cref="ProductArchitectureRuleTests"/> allow this, because the workflow
/// product's engine types (<c>[Step]</c>/<c>[Workflow]</c>, <c>WorkflowRunContext</c>, the worker-builder extensions)
/// are exactly what the nettiller product's own <c>NetTiller.Workflow*</c> siblings need, and those siblings are named
/// in <c>ProductArchitectureRuleTests</c>' sanctioned cross-product exceptions. Nothing in that layering guarantees
/// the standalone trio never grows the same reference: a stray <c>ProjectReference</c> from <c>NetTiller</c> itself to
/// the workflow product would pass every product-boundary rule (nettiller -> workflow is a real cross-product edge,
/// but that rule only forbids <em>unsanctioned</em> ones, and this exact edge exists for the sanctioned siblings).
/// These rules close that gap by naming the standalone trio explicitly, rather than trusting that no future sibling
/// project happens to reference the workflow engine on their behalf:
/// </para>
/// <list type="bullet">
/// <item>the transitive project closure of every standalone NetTiller project holds no workflow-product project;</item>
/// <item>no project in that closure (and no shared build file) declares a package whose id names the workflow product;</item>
/// <item>the engine <c>TextExtract</c> behind the template package declares no package at all and knows nothing of <c>NetTiller</c>;</item>
/// <item>no project in the closure references ASP.NET Core or the concrete generic host, only the DI/Options/Logging abstractions;</item>
/// <item>the standalone integration test project (<c>test/nettiller/Integration/Standalone</c>, which proves this by hosting a real ASP.NET Core application and a Generic Host
/// worker) references only <c>NetTiller</c> and <c>NetTiller.Templates.TextExtract</c> and passes the forbidden-project and forbidden-package rules; it legitimately references
/// the ASP.NET Core shared framework, the FxSsh package (a test dependency pin) and the Testcontainers package (a runtime dependency pin), which the shared test library and the integration projects use, so the web-host rule (d) does not apply to it;</item>
/// <item>the use-case profiles package <c>NetTiller.Profiles</c> is one of the standalone projects: it references only <c>NetTiller.Core</c> and declares no package (rule (h)), and the
/// bodies of the workflow and Durable Task layers (every <c>NetTiller</c> project with a <c>Workflow</c> or <c>DTFx</c> name segment that is not a step or an activity layer and not the step layer or the activity layer of a protocol pack:
/// <c>NetTiller.Workflow[.Abstractions]</c>, <c>NetTiller.DTFx[.Abstractions]</c> and the same layers of every pack, the contracts and bodies of a protocol pack included) reach neither it, nor the core, nor any pack, nor a step or an activity
/// layer (rule (i)); the step layer and the activity layer of a protocol pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c>, <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>) are governed by rule (g) instead.</item>
/// </list>
/// <para>
/// The rules read what project files <em>declare</em>. They cannot see the dependencies a NuGet package brings with it;
/// that half of the guarantee is covered by <c>dotnet list package --include-transitive</c>, by
/// <c>obj/project.assets.json</c> and by the nuspec of the packed projects. Centrally injected items are treated as
/// present in every project regardless of their <c>Condition</c>, which is deliberately conservative.
/// </para>
/// </remarks>
internal static class NetTillerStandaloneRules
{
	private const string ProjectReferenceElement = "ProjectReference";
	private const string PackageReferenceElement = "PackageReference";
	private const string GlobalPackageReferenceElement = "GlobalPackageReference";
	private const string FrameworkReferenceElement = "FrameworkReference";
	private const string SolutionDirToken = "$(SolutionDir)";

	private static readonly ImmutableArray<string> ForbiddenPackageMarkers = ["GoldBull.Workflow", "DurableTask", "LLL.", "GoldBull.DTFx"];

	private const string NETTILLER_SOURCE_ROOT = "src/nettiller";

	// NetTiller, Protocol and at least one segment of the protocol name come before the engine segment of a protocol-pack layer.
	private const int MIN_SEGMENTS_BEFORE_ENGINE = 3;

	private static readonly ImmutableArray<string> EngineSegments = ["Workflow", "DTFx"];

	private static readonly Lazy<ImmutableArray<string>> _netTillerProjects =
		new(static () => DeriveNetTillerProjects(RepositoryFiles.Enumerate(ProjectReferenceGraph.Instance.RepositoryRoot, NETTILLER_SOURCE_ROOT)));

	private static readonly ImmutableArray<string> WebHostSdks =
	[
		"Microsoft.NET.Sdk.Web",
		"Microsoft.NET.Sdk.Razor",
		"Microsoft.NET.Sdk.BlazorWebAssembly",
		"Microsoft.NET.Sdk.Worker",
	];

	/// <summary>
	/// Gets the standalone NetTiller projects: every project file under <c>src/nettiller</c> except those below a <c>Workflow</c> or <c>DTFx</c> folder or with a <c>Workflow</c> or <c>DTFx</c> name segment, derived from the tracked files.
	/// </summary>
	/// <value>The project names without their extension, in ordinal order.</value>
	/// <remarks>
	/// Derived rather than listed, so a package added under <c>src/nettiller</c> is held to the standalone rules without anyone editing a list.
	/// </remarks>
	public static ImmutableArray<string> NetTillerProjects => _netTillerProjects.Value;

	/// <summary>
	/// Derives the standalone NetTiller project names from repository-relative file paths.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths (forward slashes) to look at; only project files below <c>src/nettiller</c> count.</param>
	/// <returns>The project names without their extension, in ordinal order, without duplicates.</returns>
	/// <remarks>
	/// The rule is by project file, not by folder: a folder that holds only build output is not a project. A project with a <c>Workflow</c> or <c>DTFx</c> folder
	/// segment, or a name segment, belongs to an engine-facing layer, which legitimately references the engine, and is excluded. A segment is a whole dot-separated part
	/// of the name, so <c>NetTiller.Workflowish</c> is a standalone project. <see cref="FindEngineFolderMismatches"/> proves that folder and name agree.
	/// </remarks>
	public static ImmutableArray<string> DeriveNetTillerProjects(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		return
		[
			.. trackedPaths
				.Select(static path => path.Replace('\\', '/'))
				.Where(static path => path.StartsWith(NETTILLER_SOURCE_ROOT + "/", StringComparison.Ordinal) && path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
				.Where(static path => !path.Split('/')[..^1].Any(static segment => EngineSegments.Contains(segment, StringComparer.Ordinal)))
				.Select(static path => Path.GetFileNameWithoutExtension(path))
				.Where(static name => !HasEngineSegment(name))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Determines whether a project is one of the standalone NetTiller projects.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a name in <see cref="NetTillerProjects"/>.</returns>
	/// <remarks>
	/// Exact names, not a <c>NetTiller.</c> prefix match: the nettiller product's own workflow siblings (<c>NetTiller.Workflow</c>,
	/// <c>NetTiller.Workflow.Abstractions</c>, <c>NetTiller.Workflow.Steps</c>) also start with <c>NetTiller.</c> and legitimately
	/// reference the workflow engine — they are not part of the standalone set these rules protect.
	/// </remarks>
	public static bool IsNetTillerProject(string projectName) => NetTillerProjects.Contains(projectName, StringComparer.Ordinal);

	/// <summary>
	/// Determines whether a project has a <c>Workflow</c> or <c>DTFx</c> segment in its name.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> when a whole dot-separated part of the name is <c>Workflow</c> or <c>DTFx</c>.</returns>
	public static bool HasEngineSegment(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return projectName.Split('.').Any(static segment => EngineSegments.Contains(segment, StringComparer.Ordinal));
	}

	/// <summary>
	/// Determines whether a project is a wire-protocol plugin package of NetTiller (<c>NetTiller.Protocol.*</c>), which implements a transport for
	/// <c>NetTiller.Core</c> and which neither <c>NetTiller.Core*</c> nor another protocol package may reach.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> for <c>NetTiller.Protocol.*</c> projects without a <c>Workflow</c> or <c>DTFx</c> name segment: the engine layers of a protocol pack
	/// (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c>) are engine-facing projects, not protocol packages.
	/// </returns>
	public static bool IsProtocolProject(string projectName) =>
		projectName.StartsWith("NetTiller.Protocol.", StringComparison.Ordinal) && !HasEngineSegment(projectName);

	/// <summary>
	/// Determines whether a project is the step layer or the activity layer of a protocol pack: <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> or <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c>.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> when the name starts with <c>NetTiller.Protocol.</c>, holds at least one segment for the protocol before its first engine segment, and ends in that engine segment followed by its layer exactly
	/// (<c>Workflow.Steps</c>, <c>DTFx.Activities</c>); the match is on whole segments of the exact case, so <c>NetTiller.Protocol.&lt;X&gt;.Workflowish</c>, <c>NetTiller.Protocol.Workflow.Steps</c>, a layer of the other engine
	/// (<c>NetTiller.Protocol.&lt;X&gt;.Workflow.Activities</c>) and the contracts and bodies of the pack (<c>NetTiller.Protocol.&lt;X&gt;.Workflow</c>, <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Abstractions</c>) do not count.
	/// </returns>
	/// <remarks>
	/// Rule (g) governs such a project (it may reference the protocol package of its own pack and no other protocol package), so rule (i) does not take it for a body. Every other protocol-pack project with an engine segment is a body:
	/// its contracts and its bodies reach neither the core, nor the protocol package, nor a step layer. The pairing reads <c>NetTiller.Protocol.&lt;X&gt;.&lt;Engine&gt;.&lt;Layer&gt;</c>; the layer of an engine is its step layer
	/// (<c>Workflow</c>) or its activity layer (<c>DTFx</c>), the stricter of the readings that text allows.
	/// </remarks>
	public static bool IsProtocolPackSatellite(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return ProtocolPackageOf(projectName) is not null;
	}

	/// <summary>
	/// Determines whether a project is the step layer or the activity layer of the pack that a protocol package is the core of: <c>NetTiller.Protocol.&lt;X&gt;.Workflow.Steps</c> or
	/// <c>NetTiller.Protocol.&lt;X&gt;.DTFx.Activities</c> for the protocol package <c>NetTiller.Protocol.&lt;X&gt;</c>.
	/// </summary>
	/// <param name="referrerName">The name of the project that declares the reference.</param>
	/// <param name="protocolName">The name of the referenced protocol package.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="referrerName"/> is a layer in the sense of <see cref="IsProtocolPackSatellite"/> and <paramref name="protocolName"/> is its name up to its first engine segment; the match is on whole
	/// segments, so a package whose name only starts like the pack does not count, and the contracts and bodies of the pack are paired with nothing.
	/// </returns>
	public static bool IsPairedProtocolSatellite(string referrerName, string protocolName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(referrerName);
		ArgumentException.ThrowIfNullOrWhiteSpace(protocolName);

		return string.Equals(ProtocolPackageOf(referrerName), protocolName, StringComparison.Ordinal);
	}

	/// <summary>
	/// Determines whether a project must never be reachable from the standalone NetTiller trio: any project belonging
	/// to the workflow product or to the dtfx product.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> for <c>Workflow</c> and every <c>Workflow.*</c> project, and for <c>DTFx</c>, <c>DTFx.*</c> and any
	/// project with a <c>.DTFx</c> segment (<c>NetTiller.DTFx</c>, <c>ServiceNow.DTFx.Abstractions</c>, ...).
	/// </returns>
	/// <remarks>
	/// Matching is by name, not by looking up the project's <see cref="ProjectNode.Product"/> in the graph: this
	/// predicate also runs over names discovered only through a central injection, which never resolves to a real
	/// <see cref="ProjectNode"/>. By this repository's product-first naming convention, a project's name is prefixed
	/// with its product's name, so <c>Workflow</c>/<c>Workflow.*</c> reliably identifies the workflow product itself —
	/// it does not match the nettiller product's own <c>NetTiller.Workflow*</c> siblings, which start with <c>NetTiller.</c>.
	/// The Durable Task Framework layers of other products are caught by their <c>.DTFx</c> segment instead
	/// (<c>NetTiller.DTFx</c>, <c>NetTiller.DTFx.Activities</c>, <c>ServiceNow.DTFx</c>).
	/// </remarks>
	public static bool IsForbiddenProject(string projectName) =>
		string.Equals(projectName, "Workflow", StringComparison.Ordinal)
		|| projectName.StartsWith("Workflow.", StringComparison.Ordinal)
		|| string.Equals(projectName, "DTFx", StringComparison.Ordinal)
		|| projectName.StartsWith("DTFx.", StringComparison.Ordinal)
		|| projectName.EndsWith(".DTFx", StringComparison.Ordinal)
		|| projectName.Contains(".DTFx.", StringComparison.Ordinal);

	/// <summary>
	/// Determines whether a package id names the workflow engine, the Durable Task stack (<c>DurableTask</c> or the
	/// <c>LLL.</c> packages) or a GoldBull package wrapping either.
	/// </summary>
	/// <param name="packageId">The package id.</param>
	/// <returns><see langword="true"/> when the id contains one of the forbidden markers, ignoring case.</returns>
	public static bool IsForbiddenPackage(string packageId) =>
		ForbiddenPackageMarkers.Any(marker => packageId.Contains(marker, StringComparison.OrdinalIgnoreCase));

	/// <summary>
	/// Determines whether a package (or framework) id drags ASP.NET Core or the concrete generic host into a library.
	/// The hosting <em>abstractions</em> and the DI abstractions are fine; they run in every host.
	/// </summary>
	/// <param name="packageId">The package or framework id.</param>
	/// <returns><see langword="true"/> for <c>Microsoft.AspNetCore.*</c> and non-abstractions <c>Microsoft.Extensions.Hosting*</c>.</returns>
	public static bool IsWebHostPackage(string packageId)
	{
		if (string.Equals(packageId, "Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase)
			|| packageId.StartsWith("Microsoft.AspNetCore.", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		bool isHosting = string.Equals(packageId, "Microsoft.Extensions.Hosting", StringComparison.OrdinalIgnoreCase)
			|| packageId.StartsWith("Microsoft.Extensions.Hosting.", StringComparison.OrdinalIgnoreCase);

		return isHosting && !packageId.EndsWith(".Abstractions", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Determines whether an <c>Sdk</c> attribute pulls in a web or worker host framework.
	/// </summary>
	/// <param name="sdk">The project's <c>Sdk</c> attribute value.</param>
	/// <returns><see langword="true"/> for the Web, Razor, Blazor WebAssembly and Worker SDKs.</returns>
	public static bool IsWebHostSdk(string? sdk) =>
		!string.IsNullOrWhiteSpace(sdk)
		&& sdk.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(static entry => entry.Split('/')[0])
			.Any(entry => WebHostSdks.Contains(entry, StringComparer.OrdinalIgnoreCase));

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
			.. IncludesOf(XDocument.Load(projectFile), ProjectReferenceElement)
				.Select(include => Path.GetFullPath(Path.Combine(projectDirectory, include.Replace('\\', Path.DirectorySeparatorChar))))
				.Select(static fullPath => new ProjectEdge(Path.GetFileNameWithoutExtension(fullPath), fullPath))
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
	/// Compares the <c>ProjectReference</c>s a project declares with the exact set it may declare.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <param name="allowed">The names of the only projects it may reference, all of which it must reference.</param>
	/// <returns>One message for every reference outside <paramref name="allowed"/> and for every allowed project it does not reference.</returns>
	public static List<string> FindUnexpectedReferences(ProjectNode project, IEnumerable<string> allowed)
	{
		ArgumentNullException.ThrowIfNull(project);
		ArgumentNullException.ThrowIfNull(allowed);

		HashSet<string> allowedNames = new(allowed, StringComparer.Ordinal);

		return
		[
			.. project.References
				.Where(edge => !allowedNames.Contains(edge.Name))
				.Select(edge => $"{project.Name} references {edge.Name}"),
			.. allowedNames
				.Order(StringComparer.Ordinal)
				.Where(name => project.References.All(edge => !string.Equals(edge.Name, name, StringComparison.Ordinal)))
				.Select(name => $"{project.Name} does not reference {name}"),
		];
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

			foreach (string name in current.References.Select(static edge => edge.Name).Concat(central.ProjectsFor(current.Name)))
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
