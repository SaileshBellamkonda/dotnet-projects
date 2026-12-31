// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class BuildSystemInvariantTests
{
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
				.Concat(sharedAndSourceFolders.SelectMany(folder => _msBuildFilePatterns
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
}
