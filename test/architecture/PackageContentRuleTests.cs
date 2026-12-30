// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Holds <c>package-content.json</c> and the CI workflow to <see cref="PackageContentRules"/>, and proves with samples
/// that the rules report a file that is dropped from the list or removed from a project.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class PackageContentRuleTests
{
	private const string SAMPLE_ID = "GoldBull.Lib";

	private const string SAMPLE_PROJECT = "src/lib/Lib.csproj";

	private static readonly ImmutableArray<string> _sampleAssets =
		["staticwebassets/fonts/x/OFL.txt", "staticwebassets/fonts/x/a.woff2", "staticwebassets/site.css", "staticwebassets/vendor/x/lib.js"];

	private static readonly ImmutableArray<string> _sampleFiles =
	[
		.. _sampleAssets,
		"THIRD-PARTY-NOTICES.Fonts.md",
		"THIRD-PARTY-NOTICES.Scripts.md",
		"build/GoldBull.Lib.props",
		"build/Microsoft.AspNetCore.StaticWebAssetEndpoints.props",
		"build/Microsoft.AspNetCore.StaticWebAssets.props",
		"buildTransitive/GoldBull.Lib.props",
	];

	private static readonly ImmutableArray<string> _sampleWorkflow =
	[
		"jobs:",
		"  prepare:",
		"    steps:",
		"      - name: Self-test",
		"        run: " + PackageContentRules.SELF_TEST_COMMAND,
		"  publish:",
		"    needs: [verify-packages]",
	];

	private static readonly ImmutableArray<string> _sampleVerify =
	[
		"jobs:",
		"  verify:",
		"    steps:",
		"      - name: Check",
		"        run: " + PackageContentRules.CHECK_COMMAND,
		"      - name: Attest",
		"        uses: actions/attest@v4",
	];

	/// <summary>
	/// Verifies that the list names every static file and read-me that the library projects pack, and nothing they do not have.
	/// </summary>
	[Fact]
	public void List_ShouldNameEveryStaticFileAndReadmeOfTheLibraries()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		ImmutableArray<ListedPackage> listed = PackageContentRules.ParseList(RepositoryFiles.ReadText(graph.RepositoryRoot, PackageContentRules.MANIFEST_PATH)!);

		// Act
		List<string> violations = PackageContentRules.FindListViolations(listed, PackageContentRules.ReadProjects(graph));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{PackageContentRules.MANIFEST_PATH} and the projects disagree", violations));
	}

	/// <summary>
	/// Verifies that the reader sees the fonts, the collocated scripts and the read-me, so that the list rule cannot pass
	/// on an empty set.
	/// </summary>
	[Fact]
	public void Reader_ShouldSeeTheStaticFilesAndTheReadmeOfTheUiProjects()
	{
		// Act
		ImmutableArray<PackingProject> projects = PackageContentRules.ReadProjects(ProjectReferenceGraph.Instance);

		// Assert
		PackingProject shell = Assert.Single(projects, static project => string.Equals(project.PackageId, "GoldBull.Ui.Shell", StringComparison.Ordinal));
		PackingProject kit = Assert.Single(projects, static project => string.Equals(project.PackageId, "GoldBull.Ui", StringComparison.Ordinal));
		PackingProject screens = Assert.Single(projects, static project => string.Equals(project.PackageId, "GoldBull.Workflow.Ui", StringComparison.Ordinal));
		Assert.Contains("staticwebassets/fonts/inter/InterVariable.woff2", shell.StaticAssets);
		Assert.Contains("staticwebassets/ui.css", kit.StaticAssets);
		Assert.DoesNotContain("staticwebassets/shell.css", kit.StaticAssets);
		Assert.Contains("staticwebassets/Components/RunGraphCanvas.razor.js", screens.StaticAssets);
		Assert.Equal("README.md", screens.Readme);
	}

	/// <summary>
	/// Verifies that the workflows check the script and, before anything is published, the packages.
	/// </summary>
	[Fact]
	public void Workflow_ShouldCheckThePackagesBeforePublishingThem()
	{
		List<string> violations = PackageContentRules.FindWorkflowViolations(CiWorkflowText.Read(CiWorkflowText.MAIN), CiWorkflowText.Read(CiWorkflowText.VERIFY));

		Assert.True(violations.Count == 0, ViolationMessage.Describe("the workflows do not check the packages", violations));
	}

	/// <summary>
	/// Control: a list that matches its project is clean.
	/// </summary>
	[Fact]
	public void ListRule_ShouldAcceptAListThatMatches()
	{
		// Act
		List<string> violations = PackageContentRules.FindListViolations([Listed(_sampleFiles)], [Project(_sampleAssets)]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: each file a package needs is missed when the list drops it.
	/// </summary>
	/// <param name="file">The file the list drops.</param>
	[Theory]
	[InlineData("staticwebassets/site.css")]
	[InlineData("staticwebassets/fonts/x/a.woff2")]
	[InlineData("staticwebassets/fonts/x/OFL.txt")]
	[InlineData("THIRD-PARTY-NOTICES.Fonts.md")]
	[InlineData("staticwebassets/vendor/x/lib.js")]
	[InlineData("THIRD-PARTY-NOTICES.Scripts.md")]
	[InlineData("build/GoldBull.Lib.props")]
	[InlineData("build/Microsoft.AspNetCore.StaticWebAssetEndpoints.props")]
	[InlineData("build/Microsoft.AspNetCore.StaticWebAssets.props")]
	[InlineData("buildTransitive/GoldBull.Lib.props")]
	public void ListRule_ShouldReportAFileDroppedFromTheList(string file)
	{
		// Act
		List<string> violations = PackageContentRules.FindListViolations(
			[Listed([.. _sampleFiles.Where(listed => !string.Equals(listed, file, StringComparison.Ordinal))])],
			[Project(_sampleAssets)]);

		// Assert
		Assert.Contains(violations, violation => violation.Contains($"'{file}'", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: an asset removed from a project is reported while the list still names it.
	/// </summary>
	/// <param name="asset">The asset the project loses.</param>
	[Theory]
	[InlineData("staticwebassets/site.css")]
	[InlineData("staticwebassets/fonts/x/a.woff2")]
	public void ListRule_ShouldReportAnAssetRemovedFromTheProject(string asset)
	{
		// Act
		List<string> violations = PackageContentRules.FindListViolations(
			[Listed(_sampleFiles)],
			[Project([.. _sampleAssets.Where(existing => !string.Equals(existing, asset, StringComparison.Ordinal))])]);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal($"{SAMPLE_ID}: '{asset}' is listed and the project has no such file", violation);
	}

	/// <summary>
	/// Control: a lost read-me, a project the list does not know and a listed project that is gone are each reported.
	/// </summary>
	[Fact]
	public void ListRule_ShouldReportALostReadmeAndAProjectOrAPackageWithoutItsPartner()
	{
		// Arrange
		PackingProject withoutReadme = Project(_sampleAssets) with { Readme = null };

		// Act
		List<string> lostReadme = PackageContentRules.FindListViolations([Listed(_sampleFiles)], [withoutReadme]);
		List<string> unlisted = PackageContentRules.FindListViolations([], [Project(_sampleAssets)]);
		List<string> gone = PackageContentRules.FindListViolations([Listed(_sampleFiles)], []);

		// Assert
		Assert.Contains("read-me", Assert.Single(lostReadme), StringComparison.Ordinal);
		Assert.Contains("does not list its package", Assert.Single(unlisted), StringComparison.Ordinal);
		Assert.Contains("is not a library project", Assert.Single(gone), StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a project with copied code is reported while the list does not know it or does not name its notice.
	/// </summary>
	[Fact]
	public void ListRule_ShouldReportAProjectWithCopiedCodeThatLacksItsEntryOrItsNotice()
	{
		// Arrange
		const string project = "src/berth/Lib/Lib.csproj";
		const string notice = "THIRD-PARTY-NOTICES.testcontainers-dotnet.md";
		PackingProject copied = new(project, SAMPLE_ID, null, []);

		// Act
		List<string> complete = PackageContentRules.FindListViolations([new ListedPackage(SAMPLE_ID, project, null, [notice])], [copied]);
		List<string> unlisted = PackageContentRules.FindListViolations([], [copied]);
		List<string> withoutNotice = PackageContentRules.FindListViolations([new ListedPackage(SAMPLE_ID, project, null, ["README.md"])], [copied]);

		// Assert
		Assert.Empty(complete);
		Assert.Contains("does not list its package", Assert.Single(unlisted), StringComparison.Ordinal);
		Assert.Contains($"'{notice}'", Assert.Single(withoutNotice), StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: the assets of a project are its <c>wwwroot</c> and collocated scripts, and not those of a project nested in it.
	/// </summary>
	[Fact]
	public void Assets_ShouldBeTheWebRootAndTheCollocatedScriptsWithoutNestedProjects()
	{
		// Arrange
		string[] files =
		[
			"src/lib/wwwroot/site.css",
			"src/lib/Components/Graph.razor.js",
			"src/lib/Components/Graph.razor",
			"src/lib/Nested/wwwroot/other.css",
			"src/lib/Nested/Other.razor.js",
			"src/library/wwwroot/not-mine.css",
		];

		// Act
		ImmutableArray<string> assets = PackageContentRules.StaticAssetsOf(files, "src/lib", ["src/lib/Nested"]);

		// Assert
		Assert.Equal(["staticwebassets/Components/Graph.razor.js", "staticwebassets/site.css"], assets.AsEnumerable());
	}

	/// <summary>
	/// Control: the workflow samples are clean, and lose that when a command is removed, the check runs after the attestation or publish does not wait.
	/// </summary>
	[Fact]
	public void WorkflowRule_ShouldReportARemovedOrMisplacedStep()
	{
		string main = string.Join('\n', _sampleWorkflow);
		string verify = string.Join('\n', _sampleVerify);
		string check = "        run: " + PackageContentRules.CHECK_COMMAND;
		string withoutCheck = verify.Replace(check, "        run: true", StringComparison.Ordinal);

		List<string> clean = PackageContentRules.FindWorkflowViolations(main, verify);
		List<string> noSelfTest = PackageContentRules.FindWorkflowViolations(main.Replace(PackageContentRules.SELF_TEST_COMMAND, "true", StringComparison.Ordinal), verify);
		List<string> noCheck = PackageContentRules.FindWorkflowViolations(main, withoutCheck);
		List<string> late = PackageContentRules.FindWorkflowViolations(main, withoutCheck + "\n      - name: Late\n" + check);
		List<string> noWait = PackageContentRules.FindWorkflowViolations(main.Replace("[verify-packages]", "[]", StringComparison.Ordinal), verify);

		Assert.Empty(clean);
		Assert.StartsWith("prepare:", Assert.Single(noSelfTest), StringComparison.Ordinal);
		Assert.StartsWith("verify:", Assert.Single(noCheck), StringComparison.Ordinal);
		Assert.StartsWith("verify:", Assert.Single(late), StringComparison.Ordinal);
		Assert.StartsWith("publish:", Assert.Single(noWait), StringComparison.Ordinal);
	}

	/// <summary>
	/// Builds the listed package of the sample.
	/// </summary>
	/// <param name="files">The files it lists.</param>
	/// <returns>The listed package.</returns>
	private static ListedPackage Listed(ImmutableArray<string> files) => new(SAMPLE_ID, SAMPLE_PROJECT, "README.md", files);

	/// <summary>
	/// Builds the project of the sample.
	/// </summary>
	/// <param name="assets">The static files it has.</param>
	/// <returns>The project.</returns>
	private static PackingProject Project(ImmutableArray<string> assets) => new(SAMPLE_PROJECT, SAMPLE_ID, "README.md", assets);
}
