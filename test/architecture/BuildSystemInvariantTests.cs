// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards the invariants of the centralized MSBuild configuration that are otherwise only discovered when a build
/// breaks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class BuildSystemInvariantTests
{
	/// <summary>
	/// The shared props file that injects project references into projects which never declare them.
	/// </summary>
	private const string INJECTION_PROPS_PATH = "build/BeforeMicrosoftNETSdkTargets.props";

	/// <summary>
	/// The shared props file that sets the build, symbol and packaging properties of every project.
	/// </summary>
	private const string SDK_PROPS_PATH = "build/AfterMicrosoftNetSdkProps.props";

	/// <summary>
	/// The MSBuild property every injected reference is rooted at.
	/// </summary>
	private const string SOLUTION_DIR_TOKEN = "$(SolutionDir)";

	/// <summary>
	/// The solution filter of the projects for Linux and macOS, which CI builds, tests and packs. See docs/dev/ci.md#ci-build-scope.
	/// </summary>
	private const string LINUX_SOLUTION_FILTER_FILE_NAME = "dotnet-projects.linux.slnf";

	/// <summary>
	/// The solution filter of every project that builds on a Windows developer machine that has the SAP NCo binaries.
	/// </summary>
	private const string WINDOWS_SOLUTION_FILTER_FILE_NAME = "dotnet-projects.windows.slnf";

	/// <summary>
	/// The solution filter that the <c>windows-x64</c> build leg of CI builds.
	/// </summary>
	private const string WINDOWS_CI_SOLUTION_FILTER_FILE_NAME = "dotnet-projects.windows-ci.slnf";

	/// <summary>
	/// The repository-relative path of the CI workflow.
	/// </summary>
	private const string CI_WORKFLOW_PATH = CiWorkflowText.BUILD;

	/// <summary>
	/// Projects intentionally missing from <see cref="LINUX_SOLUTION_FILTER_FILE_NAME"/>: <c>Sap.NCo</c> needs binaries CI cannot restore, the tests of <c>Sap.GuiScripting</c> and its testing package
	/// target Windows, <c>WinNative.Tests</c> belongs to Windows, and the NetTiller, JSON, SSH and both Lode AOT smoke hosts are tested by publishing them from source, not by the solution filter's build.
	/// <c>Lode.Tests</c>, <c>Lode.AspNetCore.Tests</c>, <c>Lode.Expressions.Tests</c>, <c>Lode.Generators.Tests</c>, <c>Lode.Http.Tests</c> and <c>Lode.Schema.Tests</c> are left out as well: the CI workflow has no test step for them. Update this set, not the filter alone, when adding or removing such a project.
	/// </summary>
	private static readonly ImmutableArray<string> _excludedFromLinuxFilter =
	[
		"src/sap/NCo/Sap.NCo.csproj",
		"test/sap/NCo/Sap.NCo.Tests.csproj",
		"test/sap/GuiScripting/Sap.GuiScripting.Tests.csproj",
		"test/sap/Testing/Sap.GuiScripting.Testing.Tests.csproj",
		"test/foundation/WinNative/WinNative.Tests.csproj",
		"test/foundation/JsonAotSmoke/Json.AotSmoke.csproj",
		"test/foundation/LodeAspNetCoreAotSmoke/Lode.AspNetCore.AotSmoke.csproj",
		"test/foundation/LodeAotSmoke/Lode.AotSmoke.csproj",
		"test/nettiller/Integration/AotSmoke/NetTiller.Integration.AotSmoke.csproj",
		"test/ssh/AotSmoke/Ssh.AotSmoke.csproj",
		"test/foundation/Lode/Lode.Tests.csproj",
		"test/foundation/Lode/AspNetCore/Lode.AspNetCore.Tests.csproj",
		"test/foundation/Lode/Generators/Lode.Generators.Tests.csproj",
		"test/foundation/Lode/Http/Lode.Http.Tests.csproj",
		"test/foundation/Lode/Expressions/Lode.Expressions.Tests.csproj",
		"test/foundation/Lode/Schema/Lode.Schema.Tests.csproj",
	];

	/// <summary>
	/// Projects intentionally missing from <see cref="WINDOWS_SOLUTION_FILTER_FILE_NAME"/>: none.
	/// </summary>
	private static readonly ImmutableArray<string> _excludedFromWindowsFilter = [];

	/// <summary>
	/// Projects intentionally missing from <see cref="WINDOWS_CI_SOLUTION_FILTER_FILE_NAME"/>: <c>Sap.NCo</c> needs binaries CI cannot restore. A project that references it belongs here too.
	/// <c>Lode.Tests</c>, <c>Lode.AspNetCore.Tests</c>, <c>Lode.Expressions.Tests</c>, <c>Lode.Generators.Tests</c>, <c>Lode.Http.Tests</c> and <c>Lode.Schema.Tests</c> are left out because the CI workflow has no test step for them.
	/// </summary>
	private static readonly ImmutableArray<string> _excludedFromWindowsCiFilter =
	[
		"src/sap/NCo/Sap.NCo.csproj",
		"test/sap/NCo/Sap.NCo.Tests.csproj",
		"test/foundation/Lode/Lode.Tests.csproj",
		"test/foundation/Lode/AspNetCore/Lode.AspNetCore.Tests.csproj",
		"test/foundation/Lode/Generators/Lode.Generators.Tests.csproj",
		"test/foundation/Lode/Http/Lode.Http.Tests.csproj",
		"test/foundation/Lode/Expressions/Lode.Expressions.Tests.csproj",
		"test/foundation/Lode/Schema/Lode.Schema.Tests.csproj",
	];

	/// <summary>
	/// The MSBuild file kinds under <c>test/</c> that may declare source items.
	/// </summary>
	private static readonly ImmutableArray<string> _testBuildFilePatterns = ["*.csproj", "*.props", "*.targets"];

	/// <summary>
	/// The MSBuild file kinds that may set a property.
	/// </summary>
	private static readonly ImmutableArray<string> _msBuildFilePatterns = ["*.csproj", "*.props", "*.targets"];

	/// <summary>
	/// The files a package of a Razor class library lists its static web assets in.
	/// </summary>
	private static readonly ImmutableArray<string> _staticWebAssetPropsFiles = ["Microsoft.AspNetCore.StaticWebAssets.props", "Microsoft.AspNetCore.StaticWebAssetEndpoints.props"];

	/// <summary>
	/// Verifies that every <c>ProjectReference</c> injected by the shared build props points at a foundation/
	/// project.
	/// </summary>
	/// <remarks>
	/// The graph rules (<see cref="ProductArchitectureRuleTests"/>) read only the references a project declares in
	/// its own file. Injected references are invisible to them, so this rule closes the gap: because foundation/ is
	/// reachable from every product, an injected edge that targets foundation/ can never violate the dependency
	/// rules, whichever project receives it.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CentrallyInjectedProjectReferences_ShouldTargetOnlyFoundationProjects()
	{
		// Arrange
		string propsFile = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, INJECTION_PROPS_PATH);

		// Act
		List<string> violations = [.. XDocument.Load(propsFile)
			.Descendants("ProjectReference")
			.Select(static element => element.Attribute("Include")?.Value)
			.Where(static include => !string.IsNullOrWhiteSpace(include))
			.Select(static include => include!
				.Replace('\\', '/')
				.Replace(SOLUTION_DIR_TOKEN, string.Empty, StringComparison.Ordinal))
			.Where(static include => !include.StartsWith("src/foundation/", StringComparison.OrdinalIgnoreCase))];

		// Assert
		Assert.True(
			violations.Count == 0,
			ViolationMessage.Describe($"Non-foundation project references injected by {INJECTION_PROPS_PATH}", violations));
	}

	/// <summary>
	/// Verifies that every declared <c>ProjectReference</c> resolves to a file that exists. A stale relative path
	/// survives an editor reload but fails the build with a message that names only the referencing project.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryDeclaredProjectReference_ShouldResolveToAnExistingFile()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = [.. graph.Projects
			.SelectMany(static project => project.References.Select(edge => (Project: project, Edge: edge)))
			.Where(static pair => !File.Exists(pair.Edge.FullPath))
			.Select(static pair => $"{pair.Project.RelativePath} -> {pair.Edge.FullPath}")];

		// Assert
		ViolationMessage.AssertNone("Project references pointing at a missing file", violations);
	}

	/// <summary>
	/// Verifies that the set of projects on disk under <c>src/</c> is exactly the set the solution registers under
	/// <c>src/</c>.
	/// </summary>
	/// <remarks>
	/// Both directions matter. A project on disk but absent from the solution is never restored, built, analyzed or
	/// packed, so it silently rots. A project in the solution but absent from disk means the discovery that feeds every
	/// other rule in this assembly is broken — without this direction, an empty graph would let the whole suite pass
	/// vacuously.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SourceProjectsOnDisk_ShouldExactlyMatchTheSolutionRegistrations()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string solutionFile = Path.Combine(graph.RepositoryRoot, ProjectReferenceGraph.SOLUTION_FILE_NAME);

		HashSet<string> registered = new(
			XDocument.Load(solutionFile)
				.Descendants("Project")
				.Select(static element => element.Attribute("Path")?.Value)
				.Where(static path => !string.IsNullOrWhiteSpace(path))
				// The filter above leaves no null path.
				.Select(static path => path!.Replace('\\', '/'))
				.Where(static path => path.StartsWith("src/", StringComparison.OrdinalIgnoreCase)),
			StringComparer.OrdinalIgnoreCase);

		HashSet<string> discovered = new(
			graph.Projects.Select(static project => project.RelativePath),
			StringComparer.OrdinalIgnoreCase);

		// Act
		List<string> violations =
		[
			.. discovered.Except(registered, StringComparer.OrdinalIgnoreCase)
				.Select(static path => $"on disk but not in the solution: {path}"),
			.. registered.Except(discovered, StringComparer.OrdinalIgnoreCase)
				.Select(static path => $"in the solution but not discovered on disk: {path}"),
		];

		// Assert
		Assert.True(
			violations.Count == 0,
			ViolationMessage.Describe($"Source projects out of sync with {ProjectReferenceGraph.SOLUTION_FILE_NAME}", violations));
	}

	/// <summary>
	/// Verifies that each solution filter contains every project registered in <see cref="ProjectReferenceGraph.SOLUTION_FILE_NAME"/> except the ones declared for it, and that no project
	/// it holds references one of those.
	/// </summary>
	/// <param name="filterName">The file name of the solution filter.</param>
	/// <remarks>
	/// A solution filter is include-only — it cannot express "everything except X." Without this check, a project
	/// added to the solution and forgotten in a filter silently stops being built, tested, and packed in CI:
	/// nothing goes red, there's no signal at all.
	/// </remarks>
	[Theory]
	[InlineData(LINUX_SOLUTION_FILTER_FILE_NAME)]
	[InlineData(WINDOWS_SOLUTION_FILTER_FILE_NAME)]
	[InlineData(WINDOWS_CI_SOLUTION_FILTER_FILE_NAME)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CiSolutionFilter_ShouldMatchSolutionMinusIntentionalExclusions(string filterName)
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string solutionFile = Path.Combine(graph.RepositoryRoot, ProjectReferenceGraph.SOLUTION_FILE_NAME);
		string filterFile = Path.Combine(graph.RepositoryRoot, filterName);
		ImmutableArray<string> excluded = filterName switch
		{
			LINUX_SOLUTION_FILTER_FILE_NAME => _excludedFromLinuxFilter,
			WINDOWS_SOLUTION_FILTER_FILE_NAME => _excludedFromWindowsFilter,
			WINDOWS_CI_SOLUTION_FILTER_FILE_NAME => _excludedFromWindowsCiFilter,
			_ => throw new ArgumentOutOfRangeException(nameof(filterName), filterName, "No exclusion list is declared for this filter."),
		};

		HashSet<string> registered = new(
			XDocument.Load(solutionFile)
				.Descendants("Project")
				.Select(static element => element.Attribute("Path")?.Value)
				.Where(static path => !string.IsNullOrWhiteSpace(path))
				// The filter above leaves no null path.
				.Select(static path => path!.Replace('\\', '/')),
			StringComparer.OrdinalIgnoreCase);

		HashSet<string> filtered = new(
			// A solution filter has a solution object with a projects array.
			JsonNode.Parse(File.ReadAllText(filterFile))!["solution"]!["projects"]!.AsArray()
				// The projects array holds only strings.
				.Select(static node => node!.GetValue<string>().Replace('\\', '/')),
			StringComparer.OrdinalIgnoreCase);

		// Act
		List<string> violations = FilterViolations(filterName, registered, filtered, excluded, DeclaredReferences(graph.RepositoryRoot, filtered));

		// Assert
		Assert.True(
			violations.Count == 0,
			ViolationMessage.Describe($"{filterName} out of sync with {ProjectReferenceGraph.SOLUTION_FILE_NAME}", violations));
	}

	/// <summary>
	/// Verifies that the solution filter rule reports a forgotten project, a declared exclusion that the filter still holds, an entry that the solution does not register and a reference to a
	/// declared exclusion.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FilterRule_ShouldReportAForgottenAnExcludedAnUnregisteredAndADependentProject()
	{
		// Act
		List<string> violations = FilterViolations(
			"sample.slnf",
			["Kept.csproj", "Forgotten.csproj", "Excluded.csproj"],
			["Kept.csproj", "Excluded.csproj", "Gone.csproj"],
			["Excluded.csproj"],
			[("Kept.csproj", "Excluded.csproj"), ("Kept.csproj", "Forgotten.csproj")]);

		// Assert
		Assert.Equal(
			[
				"missing from sample.slnf, and not a declared intentional exclusion: Forgotten.csproj",
				"declared as an intentional exclusion but still present in sample.slnf: Excluded.csproj",
				$"present in sample.slnf but not registered in {ProjectReferenceGraph.SOLUTION_FILE_NAME}: Gone.csproj",
				"sample.slnf holds Kept.csproj, which references Excluded.csproj, a project declared as left out of it",
			],
			violations);
	}

	// The project references that the given projects declare, each end relative to the repository root. A build of a filter builds them too.
	private static IEnumerable<(string Project, string Reference)> DeclaredReferences(string repositoryRoot, IEnumerable<string> projects) =>
		from project in projects
		let projectFile = Path.Combine(repositoryRoot, project)
		where File.Exists(projectFile)
		from element in XDocument.Load(projectFile).Descendants("ProjectReference")
		let include = element.Attribute("Include")?.Value
		where !string.IsNullOrWhiteSpace(include)
		// A project file path has a directory.
		let target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(projectFile)!, include.Replace(SOLUTION_DIR_TOKEN, repositoryRoot + "/", StringComparison.Ordinal).Replace('\\', '/')))
		select (project, Path.GetRelativePath(repositoryRoot, target).Replace('\\', '/'));

	// How a solution filter differs from the solution minus the projects declared as left out of it.
	private static List<string> FilterViolations(string filterName, IReadOnlyCollection<string> registered, IReadOnlyCollection<string> filtered, ImmutableArray<string> excluded, IEnumerable<(string Project, string Reference)> references) =>
	[
		.. registered.Except(filtered, StringComparer.OrdinalIgnoreCase)
			.Except(excluded, StringComparer.OrdinalIgnoreCase)
			.Select(path => $"missing from {filterName}, and not a declared intentional exclusion: {path}"),
		.. excluded
			.Where(path => filtered.Contains(path, StringComparer.OrdinalIgnoreCase))
			.Select(path => $"declared as an intentional exclusion but still present in {filterName}: {path}"),
		.. filtered.Except(registered, StringComparer.OrdinalIgnoreCase)
			.Select(path => $"present in {filterName} but not registered in {ProjectReferenceGraph.SOLUTION_FILE_NAME}: {path}"),
		.. references
			.Where(edge => excluded.Contains(edge.Reference, StringComparer.OrdinalIgnoreCase))
			.Select(edge => $"{filterName} holds {edge.Project}, which references {edge.Reference}, a project declared as left out of it"),
	];

	/// <summary>
	/// Verifies that the job which builds and packs restores in the <c>Release</c> configuration, as a continuous integration build.
	/// </summary>
	/// <remarks>
	/// A restore without a configuration evaluates <c>Debug</c>, where <c>IsPackable</c> is <see langword="false"/> and the pinned Source Link package of
	/// <see cref="INJECTION_PROPS_PATH"/> is not in the restore graph; the <c>--no-restore</c> build that follows in <c>Release</c> would then pack without it.
	/// <c>ContinuousIntegrationBuild</c> selects the package validation baseline, which only a restore can download.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CiWorkflow_ShouldRestoreTheBuildJobInRelease()
	{
		List<string> job = CiWorkflowText.Jobs(CiWorkflowText.Read(CI_WORKFLOW_PATH))["build"];

		string restore = Assert.Single(job, static line => line.StartsWith("run: dotnet restore", StringComparison.Ordinal));

		Assert.Contains("-p:Configuration=Release", restore.Split(' '));
		Assert.Contains("-p:ContinuousIntegrationBuild=true", restore.Split(' '));
	}

	/// <summary>
	/// Verifies that every Razor class library which ships a <c>build/Project.props</c> imports its static web asset lists
	/// there.
	/// </summary>
	/// <remarks>
	/// <c>build/Project.props</c> is packed to the paths of the two files in which the SDK would import those lists, so the
	/// shared props switch the SDK's files off. A library without the imports would ship its assets and never load them.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RazorLibrariesWithShippedProps_ShouldImportTheirStaticWebAssets()
	{
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		List<string> shippedProps =
		[
			.. graph.Projects
				.Select(project => Path.Combine(graph.RepositoryRoot, project.RelativePath))
				.Where(static projectFile => string.Equals((string?)XDocument.Load(projectFile).Root?.Attribute("Sdk"), "Microsoft.NET.Sdk.Razor", StringComparison.OrdinalIgnoreCase))
				// A project file path has a directory.
				.Select(static projectFile => Path.Combine(Path.GetDirectoryName(projectFile)!, "build", "Project.props"))
				.Where(File.Exists)
				.Order(StringComparer.Ordinal),
		];

		List<string> missing =
		[
			.. shippedProps.SelectMany(props => _staticWebAssetPropsFiles
				.Where(file => !XDocument.Load(props).Descendants("Import")
					.Any(import => import.Attribute("Project")?.Value.EndsWith("/build/" + file, StringComparison.Ordinal) == true))
				.Select(file => $"{Path.GetRelativePath(graph.RepositoryRoot, props)} does not import {file}")),
		];

		Assert.NotEmpty(shippedProps);
		ViolationMessage.AssertNone("Razor class libraries whose package would not load its static web assets", missing);
	}

	/// <summary>
	/// Verifies that a Razor class library which names more static web assets to compress also names them in the
	/// <c>build/Project.props</c> it ships.
	/// </summary>
	/// <remarks>
	/// A package holds no compressed variants: the application that takes it compresses its assets, with its own patterns.
	/// A pattern set only in the project file works for a project reference and is lost for a package reference.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RazorLibrariesWithCompressionPatterns_ShouldShipThemToTheirConsumers()
	{
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		List<(string RelativePath, List<string> Own, List<string> Shipped)> patterns =
		(
			from project in graph.Projects
			let projectFile = Path.Combine(graph.RepositoryRoot, project.RelativePath)
			let own = CompressionPatterns(projectFile)
			where own.Count > 0
			// A project file path has a directory.
			let props = Path.Combine(Path.GetDirectoryName(projectFile)!, "build", "Project.props")
			select (project.RelativePath, Own: own, Shipped: File.Exists(props) ? CompressionPatterns(props) : [])
		).ToList();

		List<string> missing =
		[
			.. patterns.SelectMany(static entry => entry.Own.Except(entry.Shipped, StringComparer.Ordinal)
				.Select(pattern => $"{entry.RelativePath} compresses '{pattern}' and its build/Project.props does not")),
		];

		Assert.NotEmpty(patterns);
		ViolationMessage.AssertNone("Razor class libraries whose package would be served uncompressed", missing);
	}

	private static string Normalize(string? condition) => (condition ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Replace("\"", "'", StringComparison.Ordinal);

	private static List<string> CompressionPatterns(string file)
		=> [.. XDocument.Load(file).Descendants("CompressionIncludePatterns").Select(static property => property.Value.Trim())];

	private static List<string> TestBuildFiles(string repositoryRoot)
	{
		string testRoot = Path.Combine(repositoryRoot, "test");

		return
		[
			.. _testBuildFilePatterns
				.SelectMany(pattern => Directory.EnumerateFiles(testRoot, pattern, SearchOption.AllDirectories))
				.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, file))
				.Order(StringComparer.Ordinal)
		];
	}

	private static IEnumerable<string> FindLinkedCompileItems(XDocument document) =>
		document.Descendants("Compile")
			.Where(static item => item.Attribute("Include") is not null
				&& (item.Attribute("Link") is not null
					|| item.Element("Link") is not null
					// The first condition requires the Include attribute, here and in the selection below.
					|| item.Attribute("Include")!.Value.Replace('\\', '/').Contains("../", StringComparison.Ordinal)))
			.Select(static item => $"Compile Include=\"{item.Attribute("Include")!.Value}\"");
}
