// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rules behind <see cref="EngineSeamRuleTests"/>: what the engine layers of a pack (the satellites) may reference, who may see the internals of the façade projects they build on, and what public surface the façade projects and
/// the contribution types of the core export.
/// </summary>
/// <remarks>
/// <para>
/// A satellite is found by its name (<c>NetTiller.&lt;Pack&gt;.Workflow.Steps</c>, <c>NetTiller.&lt;Pack&gt;.DTFx.Activities</c>) and its place below <c>src/nettiller</c>, never from a list of packs. The reference rule reads the
/// <c>ProjectReference</c> items that the project files declare, not the references that the shared build files add to every project, and a reference to a foundation project is never a finding. The grant rule names the test
/// assemblies that each façade project may grant its internals to, as literals. The surface rules read the declarations of C# files with the syntax parser the other source rules use, so they need no type information and no
/// project reference; a C# 14 extension block is the one declaration they cannot read, which <see cref="FindExtensionBlocks"/> keeps out of the pinned assemblies.
/// </para>
/// </remarks>
internal static partial class EngineSeamRules
{
	private const string NETTILLER_PREFIX = "NetTiller.";

	private const string NETTILLER_FOLDER = "src/nettiller/";

	private const string FOUNDATION_FOLDER = "src/foundation/";

	private const string INTERNAL_SEGMENT = "Internal";

	private const string CONSTRUCTOR_NAME = "#ctor";

	private static readonly ImmutableArray<EngineSeam> Seams = [new("Workflow", "Steps", "Workflow"), new("DTFx", "Activities", "DTFx.Core")];

	// The test assemblies that each façade project grants its internals to today, as the project files name them (without the assembly prefix and suffix properties). A new test assembly is added here on purpose.
	private static readonly ImmutableArray<FacadeGrants> Facades =
	[
		new("NetTiller.Workflow.Steps", ["NetTiller.Workflow.Steps.Tests", "NetTiller.Workflow.Tests"]),
		new("NetTiller.DTFx.Activities", ["NetTiller.DTFx.Activities.Tests", "NetTiller.DTFx.Tests"]),
		new("NetTiller.DTFx", ["NetTiller.DTFx.Tests"]),
	];

	/// <summary>
	/// Gets the façade projects: the projects that the satellites of the packs build on, whose internals only the test assemblies listed by <see cref="AllowedGrantsOf"/> may see.
	/// </summary>
	/// <value>The project names, in the order of the list.</value>
	public static ImmutableArray<string> FacadeProjects => [.. Facades.Select(static facade => facade.Project)];

	/// <summary>
	/// Determines whether a project is the step layer or the activity layer of a pack, by its name alone.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> for <c>NetTiller.&lt;Pack&gt;.Workflow.Steps</c> and <c>NetTiller.&lt;Pack&gt;.DTFx.Activities</c> where the pack name is not empty and holds no engine segment; the built-in layers
	/// (<c>NetTiller.Workflow.Steps</c>, <c>NetTiller.DTFx.Activities</c>) have no pack and are the façade projects.
	/// </returns>
	public static bool IsSatelliteLayer(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return SatelliteOf(projectName) is not null;
	}

	/// <summary>
	/// Determines whether a project is the step layer or the activity layer of the engines, by its name alone: the built-in layers, those of a pack and those of a protocol pack.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns>
	/// <see langword="true"/> for a name that starts with <c>NetTiller.</c> and ends in <c>.Workflow.Steps</c> or <c>.DTFx.Activities</c>, in exactly that case; the contracts and bodies of an engine, the test projects, the projects of other
	/// products and the layer of the wrong engine do not count.
	/// </returns>
	public static bool IsEngineLayer(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return projectName.StartsWith(NETTILLER_PREFIX, StringComparison.Ordinal)
			&& Seams.Any(seam => projectName.EndsWith($".{seam.Segment}.{seam.Layer}", StringComparison.Ordinal));
	}

	/// <summary>
	/// Finds the protocol packages that a step layer or an activity layer reaches: no layer of the engines may reference a protocol package, directly, through any chain of projects or through a shared build file, because the session
	/// protocol is selected by the host. The one exception is the layer of a protocol pack, which may reach the protocol package of its own pack (<see cref="NetTillerStandaloneRules.IsPairedProtocolSatellite"/>).
	/// </summary>
	/// <param name="graph">The project graph; to judge the layers that sit outside <c>src</c> (the samples) the graph holds their nodes too.</param>
	/// <param name="roots">The projects to judge; those that <see cref="IsEngineLayer"/> does not recognize are left out.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <returns>One <c>"A reaches B"</c> line per offending reach, in the order of the roots and then in the ordinal order of the reached names; empty when no layer reaches a protocol package.</returns>
	public static List<string> FindProtocolReaches(ProjectReferenceGraph graph, IEnumerable<ProjectNode> roots, CentralReferences central)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(roots);
		ArgumentNullException.ThrowIfNull(central);

		List<string> violations = [];

		foreach (ProjectNode root in roots.Where(static project => IsEngineLayer(project.Name)))
		{
			violations.AddRange(NetTillerStandaloneRules.ReachableNames(graph, root, central)
				.Where(name => NetTillerStandaloneRules.IsProtocolProject(name) && !NetTillerStandaloneRules.IsPairedProtocolSatellite(root.Name, name))
				.Order(StringComparer.Ordinal)
				.Select(name => $"{root.Name} reaches {name}"));
		}

		return violations;
	}

	/// <summary>
	/// Lists the projects that a layer of a pack may reference, and nothing else.
	/// </summary>
	/// <param name="satelliteName">The name of a layer of a pack, which <see cref="IsSatelliteLayer"/> recognizes.</param>
	/// <returns>
	/// The core of the pack, the contracts of the pack for the engine, the bodies of the pack for the engine, the façade project of the engine, the engine contracts of the nettiller product, the engine itself and
	/// <c>NetTiller.Core</c>, in that order.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="satelliteName"/> is not the name of a layer of a pack.</exception>
	public static IReadOnlyList<string> AllowedReferencesOf(string satelliteName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(satelliteName);

		(EngineSeam seam, string pack) = SatelliteOf(satelliteName) ?? throw new ArgumentException($"'{satelliteName}' is not the name of a layer of a pack.", nameof(satelliteName));
		string packCore = NETTILLER_PREFIX + pack;

		return
		[
			packCore,
			$"{packCore}.{seam.Segment}.Abstractions",
			$"{packCore}.{seam.Segment}",
			$"{NETTILLER_PREFIX}{seam.Segment}.{seam.Layer}",
			$"{NETTILLER_PREFIX}{seam.Segment}.Abstractions",
			seam.Engine,
			"NetTiller.Core",
		];
	}

	/// <summary>
	/// Finds the references of the layers of the packs that go beyond what their template allows (<see cref="AllowedReferencesOf"/>): a protocol package other than the core of the pack, a project of the other engine, the
	/// pieces of another pack, the profiles or template packages and the built-in bodies.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A references B"</c> line per offending reference, in project order and then in the ordinal order of the referenced names; empty when every layer keeps to its template.</returns>
	/// <remarks>
	/// A reference to a foundation project (a project below <c>src/foundation</c>) is not judged: every project may reference the foundation, and the shared build files add three of its projects to every project. The edges are
	/// the <c>ProjectReference</c> items of the project files, so what the shared build files add centrally is not read.
	/// </remarks>
	public static List<string> FindSatelliteReferenceViolations(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static project => project.RelativePath.StartsWith(NETTILLER_FOLDER, StringComparison.Ordinal) && IsSatelliteLayer(project.Name)))
		{
			HashSet<string> allowed = new(AllowedReferencesOf(project.Name), StringComparer.Ordinal);

			violations.AddRange(project.References
				.Where(edge => !IsFoundationProject(graph, edge) && !allowed.Contains(edge.Name))
				.OrderBy(static edge => edge.Name, StringComparer.Ordinal)
				.Select(edge => $"{project.Name} references {edge.Name}"));
		}

		return violations;
	}

	/// <summary>
	/// Lists the test assemblies that a façade project may grant its internals to, and nothing else.
	/// </summary>
	/// <param name="facadeProject">The name of a project of <see cref="FacadeProjects"/>.</param>
	/// <returns>The assembly names, as the project files name them.</returns>
	/// <exception cref="ArgumentException"><paramref name="facadeProject"/> is not a façade project.</exception>
	public static IReadOnlyList<string> AllowedGrantsOf(string facadeProject)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(facadeProject);

		foreach (FacadeGrants facade in Facades)
		{
			if (string.Equals(facade.Project, facadeProject, StringComparison.Ordinal))
			{
				return facade.TestAssemblies;
			}
		}

		throw new ArgumentException($"'{facadeProject}' is not a façade project.", nameof(facadeProject));
	}

	/// <summary>
	/// Finds the grants of a façade project that name an assembly other than the test assemblies listed for it (<see cref="AllowedGrantsOf"/>).
	/// </summary>
	/// <param name="projectName">The façade project.</param>
	/// <param name="grants">The assembly names that the project grants its internals to, in the order they are declared.</param>
	/// <returns>
	/// One line per grant that is not listed for the project, in the order given. The names are compared exactly, so a satellite, the test assembly of a satellite or of another façade project, and a name in another case are findings.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="projectName"/> is not a façade project.</exception>
	public static List<string> FindUnexpectedGrants(string projectName, IEnumerable<string> grants)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);
		ArgumentNullException.ThrowIfNull(grants);

		IReadOnlyList<string> allowed = AllowedGrantsOf(projectName);

		return
		[
			.. grants
				.Where(grant => !allowed.Contains(grant, StringComparer.Ordinal))
				.Select(grant => $"{projectName} grants InternalsVisibleTo to {grant}"),
		];
	}

	/// <summary>
	/// Reads the assemblies that a project grants its internals to.
	/// </summary>
	/// <param name="projectDocuments">The project and build documents that apply to the project, in the order they should be read.</param>
	/// <param name="sources">The C# sources of the project, whose assembly attributes grant as well.</param>
	/// <returns>The assembly names of the documents in document order, then those of the assembly attributes; property references around a name are dropped.</returns>
	public static IReadOnlyList<string> ReadFacadeGrants(IEnumerable<XDocument> projectDocuments, IEnumerable<CSharpSourceFile> sources)
	{
		ArgumentNullException.ThrowIfNull(projectDocuments);
		ArgumentNullException.ThrowIfNull(sources);

		return
		[
			.. projectDocuments.SelectMany(static document => CorePurityRules.ReadGrants(document)),
			.. CorePurityRules.FindAssemblyGrants(sources),
		];
	}

	/// <summary>
	/// Loads the documents that can grant a project's internals: its project file, the <c>build/*.props</c> and <c>build/*.targets</c> files beside it, and the <c>Directory.Build.props</c> and <c>Directory.Build.targets</c> files of its
	/// folder and of every folder above it up to the repository root.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="projectRelativePath">The repository-relative path of the project file, with forward slashes.</param>
	/// <returns>The documents: the project file, the build props, the build targets, then the folder files nearest first (props before targets within a folder).</returns>
	public static IReadOnlyList<XDocument> LoadGrantDocuments(string repositoryRoot, string projectRelativePath)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentException.ThrowIfNullOrWhiteSpace(projectRelativePath);

		string root = Path.GetFullPath(repositoryRoot);
		string projectFile = Path.GetFullPath(Path.Combine(root, projectRelativePath.Replace('/', Path.DirectorySeparatorChar)));
		string projectDirectory = Path.GetDirectoryName(projectFile)!;
		string buildDirectory = Path.Combine(projectDirectory, "build");
		List<string> files = [projectFile];

		if (Directory.Exists(buildDirectory))
		{
			files.AddRange(Directory.EnumerateFiles(buildDirectory, "*.props").Order(StringComparer.Ordinal));
			files.AddRange(Directory.EnumerateFiles(buildDirectory, "*.targets").Order(StringComparer.Ordinal));
		}

		for (DirectoryInfo? directory = new(projectDirectory); directory is not null && directory.FullName.StartsWith(root, StringComparison.Ordinal); directory = directory.Parent)
		{
			foreach (string name in (string[])["Directory.Build.props", "Directory.Build.targets"])
			{
				string file = Path.Combine(directory.FullName, name);

				if (File.Exists(file))
				{
					files.Add(file);
				}
			}
		}

		return [.. files.Select(static file => XDocument.Load(file))];
	}

	/// <summary>
	/// Selects the files that belong to a project itself.
	/// </summary>
	/// <param name="projectRelativePath">The repository-relative path of the project file.</param>
	/// <param name="trackedPaths">The repository-relative paths of the tracked files (forward slashes).</param>
	/// <returns>The files below the folder of the project file, in the order given, without the files of a project that sits in a folder below it.</returns>
	public static IReadOnlyList<string> SelectOwnFiles(string projectRelativePath, IEnumerable<string> trackedPaths)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectRelativePath);
		ArgumentNullException.ThrowIfNull(trackedPaths);

		string folder = projectRelativePath[..(projectRelativePath.LastIndexOf('/') + 1)];
		string[] below = [.. trackedPaths.Where(path => path.StartsWith(folder, StringComparison.Ordinal))];
		string[] nested =
		[
			.. below
				.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
				.Select(static path => path[..(path.LastIndexOf('/') + 1)])
				.Where(candidate => !string.Equals(candidate, folder, StringComparison.Ordinal))
				.Distinct(StringComparer.Ordinal),
		];

		return [.. below.Where(path => !nested.Any(inner => path.StartsWith(inner, StringComparison.Ordinal)))];
	}

	// A project below src/foundation: every project may reference one, and the shared build files add three of them to every project.
	private static bool IsFoundationProject(ProjectReferenceGraph graph, ProjectEdge edge) =>
		Path.GetRelativePath(graph.RepositoryRoot, edge.FullPath).Replace('\\', '/').StartsWith(FOUNDATION_FOLDER, StringComparison.Ordinal);

	private static (EngineSeam Seam, string Pack)? SatelliteOf(string projectName)
	{
		if (!projectName.StartsWith(NETTILLER_PREFIX, StringComparison.Ordinal))
		{
			return null;
		}

		foreach (EngineSeam seam in Seams)
		{
			string suffix = $".{seam.Segment}.{seam.Layer}";

			if (projectName.EndsWith(suffix, StringComparison.Ordinal) && projectName.Length > NETTILLER_PREFIX.Length + suffix.Length)
			{
				string pack = projectName[NETTILLER_PREFIX.Length..^suffix.Length];

				if (!NetTillerStandaloneRules.HasEngineSegment(pack))
				{
					return (seam, pack);
				}
			}
		}

		return null;
	}

	private sealed record EngineSeam(string Segment, string Layer, string Engine);

	private sealed record FacadeGrants(string Project, ImmutableArray<string> TestAssemblies);
}
