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
public class BuildSystemInvariantTests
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
	private const string CI_WORKFLOW_PATH = ".github/workflows/build-and-publish.yml";

	/// <summary>
	/// Projects intentionally missing from <see cref="LINUX_SOLUTION_FILTER_FILE_NAME"/>: <c>Sap.NCo</c> needs binaries CI cannot restore, <c>Sap.GuiScripting</c> (with its tests) drives
	/// SAP GUI for Windows, <c>WinNative.Tests</c> belongs to Windows, and the NetTiller and JSON AOT smoke hosts are published from source by the <c>aot-smoke</c> job. Update this set — not
	/// the filter alone — when adding or removing such a project.
	/// </summary>
	private static readonly ImmutableArray<string> ExcludedFromLinuxFilter =
	[
		"src/foundation/Sap/NCo/Sap.NCo.csproj",
		"src/foundation/Sap/GuiScripting/Sap.GuiScripting.csproj",
		"test/foundation/Sap/GuiScripting/Sap.GuiScripting.Tests.csproj",
		"test/foundation/WinNative/WinNative.Tests.csproj",
		"test/foundation/JsonAotSmoke/Json.AotSmoke.csproj",
		"test/nettiller/Integration/AotSmoke/NetTiller.Integration.AotSmoke.csproj",
	];

	/// <summary>
	/// Projects intentionally missing from <see cref="WINDOWS_SOLUTION_FILTER_FILE_NAME"/>: none.
	/// </summary>
	private static readonly ImmutableArray<string> ExcludedFromWindowsFilter = [];

	/// <summary>
	/// Projects intentionally missing from <see cref="WINDOWS_CI_SOLUTION_FILTER_FILE_NAME"/>: <c>Sap.NCo</c> needs binaries CI cannot restore. A project that references it belongs here too.
	/// </summary>
	private static readonly ImmutableArray<string> ExcludedFromWindowsCiFilter =
	[
		"src/foundation/Sap/NCo/Sap.NCo.csproj",
	];

	/// <summary>
	/// The MSBuild file kinds under <c>test/</c> that may declare source items.
	/// </summary>
	private static readonly ImmutableArray<string> TestBuildFilePatterns = ["*.csproj", "*.props", "*.targets"];

	/// <summary>
	/// The MSBuild file kinds that may set a property.
	/// </summary>
	private static readonly ImmutableArray<string> MSBuildFilePatterns = ["*.csproj", "*.props", "*.targets"];

	/// <summary>
	/// The files a package of a Razor class library lists its static web assets in.
	/// </summary>
	private static readonly ImmutableArray<string> StaticWebAssetPropsFiles = ["Microsoft.AspNetCore.StaticWebAssets.props", "Microsoft.AspNetCore.StaticWebAssetEndpoints.props"];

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
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project references pointing at a missing file", violations));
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
			LINUX_SOLUTION_FILTER_FILE_NAME => ExcludedFromLinuxFilter,
			WINDOWS_SOLUTION_FILTER_FILE_NAME => ExcludedFromWindowsFilter,
			WINDOWS_CI_SOLUTION_FILTER_FILE_NAME => ExcludedFromWindowsCiFilter,
			_ => throw new ArgumentOutOfRangeException(nameof(filterName), filterName, "No exclusion list is declared for this filter."),
		};

		HashSet<string> registered = new(
			XDocument.Load(solutionFile)
				.Descendants("Project")
				.Select(static element => element.Attribute("Path")?.Value)
				.Where(static path => !string.IsNullOrWhiteSpace(path))
				.Select(static path => path!.Replace('\\', '/')),
			StringComparer.OrdinalIgnoreCase);

		HashSet<string> filtered = new(
			JsonNode.Parse(File.ReadAllText(filterFile))!["solution"]!["projects"]!.AsArray()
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
	/// Verifies that no project or shared build file under <c>test/</c> compiles a source file by link: a <c>Compile</c> item with an <c>Include</c> that carries a <c>Link</c>
	/// or points out of the project directory. A test project that needs the code of another shares it through a project reference (the shared test library, with
	/// <c>InternalsVisibleTo</c> where it needs internals), because a linked file is compiled into every project that links it, which duplicates its types and statics.
	/// </summary>
	[Fact]
	public void TestProjects_ShouldLinkNoSourceFiles()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<string> files = TestBuildFiles(repositoryRoot);

		// Act
		List<string> violations =
		[
			.. files.SelectMany(file => FindLinkedCompileItems(XDocument.Load(file))
				.Select(item => $"{Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/')}: {item}"))
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Linked source files in test project files", violations));
	}

	/// <summary>
	/// Verifies that the scan behind <see cref="TestProjects_ShouldLinkNoSourceFiles"/> really sees the test project files, including the shared test library, so that a moved
	/// folder cannot make the rule pass on an empty set.
	/// </summary>
	[Fact]
	public void TestBuildFileScan_ShouldFindTheTestProjects()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> relative = [.. TestBuildFiles(repositoryRoot).Select(file => Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/'))];

		// Assert
		Assert.Contains("test/nettiller/TestKit/NetTiller.TestKit.csproj", relative);
		Assert.Contains("test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj", relative);
		Assert.Contains("test/Directory.Build.props", relative);
		Assert.DoesNotContain(relative, static path => path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the test build file scan judges only the path below the repository root, so a checkout under a
	/// folder named <c>bin</c> or <c>obj</c> is still scanned and build output inside it is still skipped.
	/// </summary>
	/// <param name="folderAboveRoot">The excluded folder name the repository sits below.</param>
	[Theory]
	[InlineData("bin")]
	[InlineData("obj")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TestBuildFileScan_ShouldIgnoreFolderNamesAboveTheRepositoryRoot(string folderAboveRoot)
	{
		// Arrange
		DirectoryInfo temporary = Directory.CreateTempSubdirectory("arch-build-files-");

		try
		{
			string repositoryRoot = Path.Combine(temporary.FullName, folderAboveRoot, "repo");
			string project = Path.Combine(repositoryRoot, "test", "lib", "Lib.Tests.csproj");
			string buildOutput = Path.Combine(repositoryRoot, "test", "lib", "obj", "Phantom.props");
			Directory.CreateDirectory(Path.GetDirectoryName(buildOutput)!);
			File.WriteAllText(project, "<Project />");
			File.WriteAllText(buildOutput, "<Project />");

			// Act
			List<string> files = TestBuildFiles(repositoryRoot);

			// Assert
			Assert.Equal([project], files);
		}
		finally
		{
			temporary.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Negative and positive control for <see cref="TestProjects_ShouldLinkNoSourceFiles"/>: an item that links a file (by attribute, by element, or only by pointing out of the
	/// project directory) is flagged, and the removals, plain globs and non-source items a test project really declares are not.
	/// </summary>
	[Fact]
	public void LinkedSourceRule_ShouldFlagLinkedItemsAndAcceptOrdinaryOnes()
	{
		// Arrange
		XDocument linked = XDocument.Parse(
			"""
			<Project>
				<ItemGroup>
					<Compile Include="..\Standalone\Fixtures\SshTarget.cs" Link="Fixtures\Shared\SshTarget.cs" />
					<Compile Include="Shared/Other.cs"><Link>Shared/Other.cs</Link></Compile>
					<Compile Include="../../core/NetTiller/TestDoubles/ScriptChunk.cs" />
				</ItemGroup>
			</Project>
			""");
		XDocument ordinary = XDocument.Parse(
			"""
			<Project>
				<ItemGroup>
					<Compile Remove="NetTiller\**\*" />
					<Compile Update="Generated.cs" DependentUpon="Generated.tt" />
					<Compile Include="Fixtures\Local.cs" />
					<None Include="..\Standalone\data.json" Link="data.json" />
					<ProjectReference Include="..\TestKit\NetTiller.TestKit.csproj" />
				</ItemGroup>
			</Project>
			""");

		// Act
		List<string> forLinked = [.. FindLinkedCompileItems(linked)];
		List<string> forOrdinary = [.. FindLinkedCompileItems(ordinary)];

		// Assert
		Assert.Equal(3, forLinked.Count);
		Assert.Empty(forOrdinary);
	}

	/// <summary>
	/// Verifies that <c>CodeTools</c> packs as an analyzer package: a development dependency whose build output goes to <c>analyzers/dotnet/cs</c> instead of <c>lib/</c>, with no
	/// dependency of its own, and that the target it ships in <c>build/Project.targets</c> (packed as <c>build/GoldBull.CodeTools.targets</c> by the shared packaging rules)
	/// hooks <c>CoreCompile</c> alone and can be switched off, with the default the injection props give the projects of this repository.
	/// </summary>
	/// <remarks>
	/// The package is the only way a project outside this repository gets the log-message generator, and nothing in the build breaks when its layout drifts: the analyzer simply
	/// stops loading, or the translations stop reaching it. A dependency on a sibling package is not possible either, because every project, <c>Logging.Abstractions</c> included,
	/// is built with the generator.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CodeTools_ShouldPackAsAnAnalyzerWithItsResxTarget()
	{
		// Arrange
		string codeTools = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, "src", "foundation", "CodeTools");
		XDocument project = XDocument.Load(Path.Combine(codeTools, "CodeTools.csproj"));
		XDocument targets = XDocument.Load(Path.Combine(codeTools, "build", "Project.targets"));
		string injection = File.ReadAllText(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, INJECTION_PROPS_PATH));

		// Act
		string? includeBuildOutput = project.Descendants("IncludeBuildOutput").SingleOrDefault()?.Value.Trim();
		string? developmentDependency = project.Descendants("DevelopmentDependency").SingleOrDefault()?.Value.Trim();
		List<string> packedPaths = [.. project.Descendants("TfmSpecificPackageFile").Select(static element => element.Attribute("PackagePath")?.Value ?? string.Empty)];
		List<string> dependencies =
		[
			.. project.Descendants("ProjectReference").Select(static element => $"ProjectReference {element.Attribute("Include")?.Value}"),
			.. project.Descendants("PackageReference")
				.Where(static element => !string.Equals(element.Attribute("PrivateAssets")?.Value, "all", StringComparison.Ordinal))
				.Select(static element => $"PackageReference {element.Attribute("Include")?.Value}"),
		];
		XElement? target = targets.Descendants("Target").SingleOrDefault(static element => element.Attribute("Name")?.Value == "AddResxFilesAsLogMessageSources");

		// Assert
		Assert.Equal("false", includeBuildOutput);
		Assert.Equal("true", developmentDependency);
		Assert.Equal(["analyzers/dotnet/cs"], packedPaths);
		Assert.True(dependencies.Count == 0, ViolationMessage.Describe("Dependencies the CodeTools package would declare", dependencies));
		Assert.NotNull(target);
		Assert.Equal("CoreCompile", target.Attribute("BeforeTargets")?.Value);
		Assert.Contains("SkipAddResxFilesAsLogMessageSources", target.Attribute("Condition")?.Value, StringComparison.Ordinal);
		Assert.Contains("SkipAddResxFilesAsLogMessageSources", injection, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the settings that put the portable PDB of an assembly into its package: symbols in every configuration, <c>.pdb</c> among the build outputs a package takes into
	/// <c>lib/</c>, the PDB beside the assembly of the analyzer package, untracked sources set to be embedded, the build check that SourceLink ran, and no symbol package.
	/// </summary>
	/// <remarks>
	/// A package without its PDB builds, packs and passes every other test. <c>DebugSymbols</c> has to be assigned without a condition: the SDK has already set it to
	/// <see langword="false"/> outside <c>Debug</c> when the shared props are imported, so a default for an empty value never applies.
	/// </remarks>
	[Fact]
	public void Packages_ShouldCarryTheirPortableSymbols()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		XDocument shared = XDocument.Load(Path.Combine(repositoryRoot, SDK_PROPS_PATH));
		XDocument codeTools = XDocument.Load(Path.Combine(repositoryRoot, "src", "foundation", "CodeTools", "CodeTools.csproj"));
		List<XElement> packable = [.. shared.Descendants("PropertyGroup")
			.Where(static group => group.Attribute("Condition")?.Value.Trim() == "'$(IsPackable)' == 'true'")
			.Elements()];

		string[] sharedAndSourceFolders = ["build", "src"];

		// Act
		List<XElement> debugSymbols = [.. shared.Descendants("DebugSymbols")];
		List<string> debugTypes = [.. shared.Descendants("DebugType").Select(static element => element.Value.Trim())];
		string? embedUntrackedSources = packable.SingleOrDefault(static element => element.Name.LocalName == "EmbedUntrackedSources")?.Value.Trim();
		string? packedExtensions = packable.SingleOrDefault(static element => element.Name.LocalName == "AllowedOutputExtensionsInPackageBuildOutputFolder")?.Value.Trim();
		List<string> analyzerFiles = [.. codeTools.Descendants("TfmSpecificPackageFile").SelectMany(static element => (element.Attribute("Include")?.Value ?? string.Empty).Split(';'))];
		List<string> symbolPackageSettings =
		[
			.. Directory.EnumerateFiles(repositoryRoot, "Directory.Build.*", SearchOption.TopDirectoryOnly)
				.Concat(sharedAndSourceFolders.SelectMany(folder => MSBuildFilePatterns
					.SelectMany(pattern => Directory.EnumerateFiles(Path.Combine(repositoryRoot, folder), pattern, SearchOption.AllDirectories))))
				.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, file))
				.Where(static file => XDocument.Load(file).Descendants().Any(static element => element.Name.LocalName is "IncludeSymbols" or "SymbolPackageFormat"))
				.Select(file => Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/')),
		];

		// Assert
		Assert.Single(shared.Descendants("Target"), static target => target.Attribute("Name")?.Value == "VerifyPackageSourceLink");
		XElement assignment = Assert.Single(debugSymbols);
		Assert.Equal("true", assignment.Value.Trim());
		Assert.Null(assignment.Attribute("Condition"));
		Assert.Null(assignment.Parent!.Attribute("Condition"));
		Assert.All(debugTypes, static value => Assert.Equal("portable", value));
		Assert.Equal("true", embedUntrackedSources);
		Assert.Equal("$(AllowedOutputExtensionsInPackageBuildOutputFolder);.pdb", packedExtensions);
		Assert.Contains("$(TargetDir)$(TargetName).pdb", analyzerFiles);
		Assert.True(symbolPackageSettings.Count == 0, ViolationMessage.Describe("Build files that set up a symbol package", symbolPackageSettings));
	}

	/// <summary>
	/// Verifies that a project which drops only the AOT claim keeps the single-file analyzer: the shared props set <c>EnableSingleFileAnalyzer</c> to <see langword="true"/> for
	/// a project with <c>IsAotCompatible</c> <see langword="false"/> and the trim analyzer on, and some project opts out that way.
	/// </summary>
	/// <remarks>
	/// <c>IsAotCompatible</c> also switches the single-file analyzer on. A project that sets it to <see langword="false"/> and turns the trim and AOT analyzers on by hand would lose the
	/// single-file one, and a new <c>Assembly.Location</c> (IL3000) in it would go unreported. The group runs after the project body, so it needs no edit in each opt-out.
	/// </remarks>
	[Fact]
	public void ProjectsThatDropOnlyTheAotClaim_ShouldKeepTheSingleFileAnalyzer()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		XDocument injection = XDocument.Load(Path.Combine(repositoryRoot, INJECTION_PROPS_PATH));
		string[] clauses = ["'$(IsAotCompatible)'=='false'", "'$(EnableTrimAnalyzer)'=='true'", "'$(EnableSingleFileAnalyzer)'==''"];

		// Act
		List<XElement> groups =
		[
			.. injection.Descendants("PropertyGroup").Where(group => clauses.All(clause => Normalize(group.Attribute("Condition")?.Value).Contains(clause, StringComparison.Ordinal))),
		];
		List<string> optOuts =
		[
			.. Directory.EnumerateFiles(Path.Combine(repositoryRoot, "src"), "*.csproj", SearchOption.AllDirectories)
				.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, file))
				.Where(static file => XDocument.Load(file).Descendants("EnableTrimAnalyzer").Any(static element => element.Value.Trim() == "true"))
				.Select(file => Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/')),
		];

		// Assert
		XElement group = Assert.Single(groups);
		XElement property = Assert.Single(group.Elements());
		Assert.Equal("EnableSingleFileAnalyzer", property.Name.LocalName);
		Assert.Equal("true", property.Value.Trim());
		Assert.NotEmpty(optOuts);
	}

	/// <summary>
	/// Verifies that the jobs which build and pack the packages restore them in the <c>Release</c> configuration.
	/// </summary>
	/// <param name="job">The key of the job in the workflow.</param>
	/// <remarks>
	/// A restore without a configuration evaluates <c>Debug</c>, where <c>IsPackable</c> is <see langword="false"/> and the pinned Source Link package of
	/// <see cref="INJECTION_PROPS_PATH"/> is not in the restore graph; the <c>--no-restore</c> build and pack that follow in <c>Release</c> would then run without it.
	/// </remarks>
	[Theory]
	[InlineData("build")]
	[InlineData("pack")]
	public void CiWorkflow_ShouldRestoreTheBuildAndPackJobsInRelease(string job)
	{
		// Arrange
		string[] workflow = File.ReadAllLines(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, CI_WORKFLOW_PATH));

		// Act
		List<string> restores = RestoreCommands(workflow, job);

		// Assert
		string restore = Assert.Single(restores);
		Assert.Contains("-p:Configuration=Release", restore.Split(' '));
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
				.Select(static projectFile => Path.Combine(Path.GetDirectoryName(projectFile)!, "build", "Project.props"))
				.Where(File.Exists)
				.Order(StringComparer.Ordinal),
		];

		List<string> missing =
		[
			.. shippedProps.SelectMany(props => StaticWebAssetPropsFiles
				.Where(file => !XDocument.Load(props).Descendants("Import")
					.Any(import => import.Attribute("Project")?.Value.EndsWith("/build/" + file, StringComparison.Ordinal) == true))
				.Select(file => $"{Path.GetRelativePath(graph.RepositoryRoot, props)} does not import {file}")),
		];

		Assert.NotEmpty(shippedProps);
		Assert.True(missing.Count == 0, ViolationMessage.Describe("Razor class libraries whose package would not load its static web assets", missing));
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

		var patterns =
		(
			from project in graph.Projects
			let projectFile = Path.Combine(graph.RepositoryRoot, project.RelativePath)
			let own = CompressionPatterns(projectFile)
			where own.Count > 0
			let props = Path.Combine(Path.GetDirectoryName(projectFile)!, "build", "Project.props")
			select new { project.RelativePath, Own = own, Shipped = File.Exists(props) ? CompressionPatterns(props) : [] }
		).ToList();

		List<string> missing =
		[
			.. patterns.SelectMany(static entry => entry.Own.Except(entry.Shipped, StringComparer.Ordinal)
				.Select(pattern => $"{entry.RelativePath} compresses '{pattern}' and its build/Project.props does not")),
		];

		Assert.NotEmpty(patterns);
		Assert.True(missing.Count == 0, ViolationMessage.Describe("Razor class libraries whose package would be served uncompressed", missing));
	}

	private static string Normalize(string? condition) => (condition ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Replace("\"", "'", StringComparison.Ordinal);

	// The restore commands of one job of the workflow: a job is a key at two spaces below jobs:, and a restore step runs a line that starts with "dotnet restore".
	private static List<string> RestoreCommands(string[] workflow, string job)
	{
		int start = Array.IndexOf(workflow, $"  {job}:");
		Assert.True(start >= 0, $"{CI_WORKFLOW_PATH} has no job '{job}'.");

		return
		[
			.. workflow.Skip(start + 1)
				.TakeWhile(static line => !(line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ' && line[2] != '#'))
				.Select(static line => line.Trim())
				.Where(static line => line.StartsWith("run: dotnet restore", StringComparison.Ordinal)),
		];
	}

	private static List<string> CompressionPatterns(string file)
		=> [.. XDocument.Load(file).Descendants("CompressionIncludePatterns").Select(static property => property.Value.Trim())];

	private static List<string> TestBuildFiles(string repositoryRoot)
	{
		string testRoot = Path.Combine(repositoryRoot, "test");

		return
		[
			.. TestBuildFilePatterns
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
					|| item.Attribute("Include")!.Value.Replace('\\', '/').Contains("../", StringComparison.Ordinal)))
			.Select(static item => $"Compile Include=\"{item.Attribute("Include")!.Value}\"");
}
