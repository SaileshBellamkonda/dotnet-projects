// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Keeps <c>coverage-thresholds.json</c>, the gate script and the CI workflow consistent with one another and with the source tree: a threshold for a package or folder that is gone, or a leg
/// that no longer collects coverage, would otherwise be found only when the gate runs in CI.
/// </summary>
/// <remarks>
/// <para>
/// The gate itself (<c>scripts/pwsh/Test-CoverageGate.ps1</c>) compares the measured numbers with the minimums. These tests do not measure anything; they read the files that configure the gate.
/// </para>
/// <para>
/// The workflow is read line by line, with no YAML package, in the shape <c>build-and-publish.yml</c> has: a job is a key at two spaces below <c>jobs:</c>, its steps are list items at six spaces, and the inputs of a
/// step sit at ten. A leg is a step whose inputs name it (<c>name:</c>) and switch coverage on (<c>coverage: true</c>). The rules are plain functions of the workflow text, so the controls feed
/// them a sample workflow, and mutations of it, and the same function judges the real file.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class CoverageGateConfigurationTests
{
	private const string THRESHOLDS_PATH = "coverage-thresholds.json";

	private const string SCRIPT_PATH = "scripts/pwsh/Test-CoverageGate.ps1";

	private const string WORKFLOW_PATH = ".github/workflows/build-and-publish.yml";

	private const string ROOT_FOLDER = "(root)";

	private const string BUILD_JOB = "build";

	private const string GATE_JOB = "coverage-gate";

	private const string PACK_JOB = "pack";

	private const string SELF_TEST_COMMAND = "Test-CoverageGate.ps1 -SelfTest";

	private const string GATE_COMMAND = "Test-CoverageGate.ps1 @arguments";

	private const string UPLOAD_PATH_LINE = "path: artifacts/coverage";

	private const string DOWNLOAD_PATTERN_LINE = "pattern: coverage-*";

	private static readonly string[] _metrics = ["line", "branch"];

	/// <summary>
	/// A workflow of the shape the rules expect: the build job runs the self-test, two test jobs host coverage legs and upload them (one lists its dependency as a block, one inline), a Docker leg without
	/// coverage sits beside a coverage leg, the gate waits for both hosts and downloads the uploads, and the pack job waits for the gate.
	/// </summary>
	private static readonly string[] _sampleLines =
	[
		"name: Sample",
		"jobs:",
		"  build:",
		"    steps:",
		"      - name: Self-test the coverage gate",
		"        shell: pwsh",
		"        run: ./scripts/pwsh/Test-CoverageGate.ps1 -SelfTest",
		"  test-a:",
		"    needs: build",
		"    steps:",
		"      - name: A",
		"        uses: ./.github/actions/dotnet-test",
		"        with:",
		"          project: a.csproj",
		"          name: leg-a",
		"          coverage: true",
		"      - name: Upload coverage",
		"        uses: actions/upload-artifact@v7",
		"        with:",
		"          name: coverage-a",
		"          path: artifacts/coverage",
		"  test-b:",
		"    needs:",
		"      - build",
		"    steps:",
		"      - name: B",
		"        uses: ./.github/actions/dotnet-test",
		"        with:",
		"          project: b.csproj",
		"          filter: --filter-not-trait Category=Docker",
		"          name: leg-b",
		"          coverage: true",
		"      - name: B (Docker)",
		"        uses: ./.github/actions/dotnet-test",
		"        with:",
		"          project: b.csproj",
		"          filter: --filter-trait Category=Docker",
		"          name: leg-b-docker",
		"      - name: Upload coverage",
		"        uses: actions/upload-artifact@v7",
		"        with:",
		"          name: coverage-b",
		"          path: artifacts/coverage",
		"  coverage-gate:",
		"    needs: [test-a, test-b]",
		"    steps:",
		"      - name: Download coverage",
		"        uses: actions/download-artifact@v8",
		"        with:",
		"          pattern: coverage-*",
		"          path: artifacts/coverage",
		"      - name: Coverage gate",
		"        shell: pwsh",
		"        run: |",
		"          $arguments = @{ CoverageDirectory = 'artifacts/coverage' }",
		"          ./scripts/pwsh/Test-CoverageGate.ps1 @arguments",
		"  pack:",
		"    needs: [test-a, test-b, coverage-gate]",
		"    steps:",
		"      - run: echo pack",
	];

	/// <summary>
	/// Verifies that every package names a source folder that exists, with a project file in it, and that every folder entry is a folder of that project (or the root files of it).
	/// </summary>
	[Fact]
	public void Thresholds_ShouldNameExistingPackageRootsAndFolders()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		JsonObject packages = ReadThresholds(repositoryRoot)["packages"]!.AsObject();

		// Act
		List<string> violations = [];
		foreach ((string name, JsonNode? node) in packages)
		{
			JsonObject package = node!.AsObject();
			string root = Path.Combine(repositoryRoot, package["root"]!.GetValue<string>());
			if (!Directory.Exists(root) || Directory.GetFiles(root, "*.csproj").Length != 1)
			{
				violations.Add($"{name}: the root '{package["root"]}' is not a folder with one project file");
				continue;
			}

			violations.AddRange(
				package["folders"]!.AsObject()
					.Select(static folder => folder.Key)
					.Where(folder => folder != ROOT_FOLDER && !Directory.Exists(Path.Combine(root, folder)))
					.Select(folder => $"{name}: the folder '{folder}' does not exist below '{package["root"]}'"));
		}

		// Assert
		Assert.NotEmpty(packages);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("coverage-thresholds.json names a package or folder that is not in the tree", violations));
	}

	/// <summary>
	/// Verifies that every minimum is a percentage, the tolerance is small, and every group names listed packages.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldHoldPercentagesAndGroupsOfListedPackages()
	{
		// Arrange
		JsonObject thresholds = ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot);
		JsonObject packages = thresholds["packages"]!.AsObject();
		List<string> violations = [];

		// Act
		double tolerance = thresholds["tolerance"]!.GetValue<double>();
		if (tolerance is < 0 or > 5)
		{
			violations.Add($"the tolerance {tolerance} is not between 0 and 5 percentage points");
		}

		foreach ((string name, JsonNode? node) in packages)
		{
			violations.AddRange(MinimumsOutOfRange(name, node!.AsObject()));
			foreach ((string folder, JsonNode? entry) in node!["folders"]!.AsObject())
			{
				violations.AddRange(MinimumsOutOfRange($"{name} / {folder}", entry!.AsObject()));
			}
		}

		foreach ((string name, JsonNode? node) in thresholds["groups"]!.AsObject())
		{
			violations.AddRange(MinimumsOutOfRange($"group {name}", node!.AsObject()));
			violations.AddRange(
				node["packages"]!.AsArray()
					.Select(static member => member!.GetValue<string>())
					.Where(member => !packages.ContainsKey(member))
					.Select(member => $"group {name}: '{member}' is not a listed package"));
		}

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("coverage-thresholds.json holds a value out of range", violations));
	}

	/// <summary>
	/// Verifies that no package is both gated and ignored: the gate would measure it, and the file would also say nobody decided anything about it.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldNotBothListAndIgnoreAPackage()
	{
		// Arrange
		JsonObject thresholds = ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot);
		JsonObject packages = thresholds["packages"]!.AsObject();

		// Act
		List<string> violations =
		[
			.. thresholds["ignoredPackages"]!.AsArray()
				.Select(static name => name!.GetValue<string>())
				.Where(packages.ContainsKey)
				.Select(static name => $"'{name}' is listed under 'packages' and under 'ignoredPackages'")
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("coverage-thresholds.json both gates and ignores a package", violations));
	}

	/// <summary>
	/// Verifies that every leg that feeds a package is a step of the CI workflow that switches coverage on, under that name, and that every package has at least one feed.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldBeFedOnlyByLegsThatCollectCoverageInCi()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		HashSet<string> legs = CoverageLegsOf(ReadWorkflow(repositoryRoot));

		// Act
		List<string> violations = FindFeedsWithoutLegs(FeedsOf(ReadThresholds(repositoryRoot)), legs);

		// Assert
		Assert.NotEmpty(legs);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("coverage-thresholds.json names a leg that CI does not run with coverage", violations));
	}

	/// <summary>
	/// Verifies that every leg of the workflow that switches coverage on feeds at least one package: a leg nobody reads costs run time and measures nothing.
	/// </summary>
	[Fact]
	public void CiWorkflow_ShouldRunWithCoverageOnlyTheLegsThatFeedAPackage()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		HashSet<string> legs = CoverageLegsOf(ReadWorkflow(repositoryRoot));

		// Act
		List<string> violations = FindLegsWithoutFeeds(FeedsOf(ReadThresholds(repositoryRoot)), legs);

		// Assert
		Assert.NotEmpty(legs);
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{WORKFLOW_PATH} collects coverage in a leg that coverage-thresholds.json does not read", violations));
	}

	/// <summary>
	/// Verifies the wiring of the real workflow: the build job runs the self-test of the gate script, the gate job runs the gate and waits for every job that hosts a coverage leg,
	/// each host uploads the coverage directory, and the pack job waits for the gate. The gate script must be in the tree.
	/// </summary>
	[Fact]
	public void CiWorkflow_ShouldRunTheGateScriptAndItsSelfTestAndWireTheGateJob()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		string workflow = ReadWorkflow(repositoryRoot);

		// Act
		List<string> violations = FindWorkflowViolations(workflow);

		// Assert
		Assert.True(File.Exists(Path.Combine(repositoryRoot, SCRIPT_PATH)), $"{SCRIPT_PATH} is missing.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{WORKFLOW_PATH} does not wire the coverage gate", violations));
	}

	/// <summary>
	/// Verifies that the thresholds file is in the working tree and visible to git, and that no ignore rule matches it, whether it is tracked or not: a file that git ignores is never
	/// committed, and the gate then fails on every clean checkout.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldBeVisibleToGitAndNotIgnored()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations = FindGitVisibilityViolations(repositoryRoot);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{THRESHOLDS_PATH} would not be committed", violations));
	}

	/// <summary>
	/// Control (positive and negative): a step with the coverage switch is a leg, a step without it or with another value is not, and the name comes from the step's inputs, not from its display name.
	/// </summary>
	[Fact]
	public void LegReader_ShouldAcceptOnlyStepsWithCoverageSwitchedOn()
	{
		// Arrange
		string workflow = string.Join(
			'\n',
			[
				"jobs:",
				"  test:",
				"    steps:",
				"      - name: With coverage",
				"        uses: ./.github/actions/dotnet-test",
				"        with:",
				"          project: a.csproj",
				"          name: leg-a",
				"          coverage: true",
				"      - name: Without coverage",
				"        uses: ./.github/actions/dotnet-test",
				"        with:",
				"          project: b.csproj",
				"          name: leg-b",
				"      - name: Switched off",
				"        uses: ./.github/actions/dotnet-test",
				"        with:",
				"          name: leg-c",
				"          coverage: false",
				"      - uses: ./.github/actions/dotnet-test",
				"        with:",
				"          name: leg-d",
				"          coverage: true",
			]);

		// Act
		HashSet<string> legs = CoverageLegsOf(workflow);

		// Assert
		Assert.Equal(["leg-a", "leg-d"], legs.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Control (positive): the sample workflow has no violation, so the reports of the mutations below are caused by the change made to it. The reader finds the legs, the needs of an inline and a block
	/// list, and the uploads of the sample.
	/// </summary>
	[Fact]
	public void Rules_AcceptAWorkflowOfTheRightShape()
	{
		// Arrange
		string workflow = Sample();

		// Act
		List<string> violations = FindWorkflowViolations(workflow);
		Dictionary<string, GateJob> jobs = ReadJobs(workflow);

		// Assert
		Assert.Empty(violations);
		Assert.Equal(["leg-a", "leg-b"], CoverageLegsOf(workflow).Order(StringComparer.Ordinal));
		Assert.Equal(["build"], jobs["test-a"].Needs);
		Assert.Equal(["build"], jobs["test-b"].Needs);
		Assert.Equal(["test-a", "test-b"], jobs[GATE_JOB].Needs);
		Assert.Equal(["test-a", "test-b", GATE_JOB], jobs[PACK_JOB].Needs);
	}

	/// <summary>
	/// Control (mutations of the sample): each change that unwires the gate or spoils a leg is reported, and the report names the job or the leg.
	/// </summary>
	/// <param name="job">The job of the sample whose lines are searched.</param>
	/// <param name="find">The line of that job to replace.</param>
	/// <param name="replacement">The line that replaces it; empty removes the line.</param>
	/// <param name="expected">A part of the message the change must cause.</param>
	[Theory]
	[InlineData("build", "        run: ./scripts/pwsh/Test-CoverageGate.ps1 -SelfTest", "", "build: no step runs Test-CoverageGate.ps1 -SelfTest")]
	[InlineData("build", "        run: ./scripts/pwsh/Test-CoverageGate.ps1 -SelfTest", "        run: ./scripts/pwsh/Test-CoverageGate.ps1", "build: no step runs Test-CoverageGate.ps1 -SelfTest")]
	[InlineData("build", "  build:", "  compile:", "build: the job is missing")]
	[InlineData("coverage-gate", "    needs: [test-a, test-b]", "    needs: [test-a]", "coverage-gate: does not wait for 'test-b'")]
	[InlineData("coverage-gate", "    needs: [test-a, test-b]", "", "coverage-gate: does not wait for 'test-a'")]
	[InlineData("coverage-gate", "          ./scripts/pwsh/Test-CoverageGate.ps1 @arguments", "          echo skipped", "coverage-gate: no step runs Test-CoverageGate.ps1 @arguments")]
	[InlineData("coverage-gate", "          pattern: coverage-*", "          pattern: results-*", "coverage-gate: no step downloads 'pattern: coverage-*'")]
	[InlineData("coverage-gate", "  coverage-gate:", "  gate:", "coverage-gate: the job is missing")]
	[InlineData("pack", "    needs: [test-a, test-b, coverage-gate]", "    needs: [test-a, test-b]", "pack: does not wait for 'coverage-gate'")]
	[InlineData("pack", "  pack:", "  publish:", "pack: the job is missing")]
	[InlineData("test-a", "          path: artifacts/coverage", "          path: artifacts/test-results", "test-a: runs a coverage leg but no step uploads 'path: artifacts/coverage'")]
	[InlineData("test-b", "          path: artifacts/coverage", "", "test-b: runs a coverage leg but no step uploads 'path: artifacts/coverage'")]
	[InlineData("test-b", "          name: leg-b", "          name: leg-a", "the leg 'leg-a' is named by 2 steps")]
	[InlineData("test-b", "          name: leg-b", "          name: Leg_B", "the leg 'Leg_B' is not lower-case words joined by hyphens")]
	public void Rules_ReportAWorkflowWhoseGateIsUnwiredOrWhoseLegIsSpoiled(string job, string find, string replacement, string expected)
	{
		// Arrange
		string workflow = Mutate(job, find, replacement);

		// Act
		List<string> violations = FindWorkflowViolations(workflow);

		// Assert
		Assert.Contains(violations, violation => violation.Contains(expected, StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutations of the real workflow): switching coverage off in a leg that feeds a package, and misspelling a feed in the thresholds, are each reported against the very text that CI runs.
	/// </summary>
	[Fact]
	public void Rules_ReportTheRealWorkflowWhenALegLosesCoverageOrAFeedIsMisspelled()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		string workflow = ReadWorkflow(repositoryRoot);
		Dictionary<string, List<string>> feeds = FeedsOf(ReadThresholds(repositoryRoot));
		string firstFeed = feeds.Values.SelectMany(static list => list).Order(StringComparer.Ordinal).First();
		string withoutCoverage = WithoutCoverageOf(workflow, firstFeed);
		Dictionary<string, List<string>> misspelled = feeds.ToDictionary(static pair => pair.Key, pair => pair.Value.Select(feed => feed == firstFeed ? feed + "x" : feed).ToList(), StringComparer.Ordinal);

		// Act
		List<string> unfed = FindFeedsWithoutLegs(feeds, CoverageLegsOf(withoutCoverage));
		List<string> misspelledFeeds = FindFeedsWithoutLegs(misspelled, CoverageLegsOf(workflow));
		List<string> unreadLegs = FindLegsWithoutFeeds(misspelled, CoverageLegsOf(workflow));

		// Assert
		Assert.Empty(FindFeedsWithoutLegs(feeds, CoverageLegsOf(workflow)));
		Assert.Empty(FindLegsWithoutFeeds(feeds, CoverageLegsOf(workflow)));
		Assert.NotEqual(workflow, withoutCoverage);
		Assert.Contains(unfed, violation => violation.Contains($"the leg '{firstFeed}' has no step", StringComparison.Ordinal));
		Assert.Contains(misspelledFeeds, violation => violation.Contains($"the leg '{firstFeed}x' has no step", StringComparison.Ordinal));
		Assert.Contains(unreadLegs, violation => violation.Contains($"the leg '{firstFeed}' feeds no package", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (mutations of the real workflow): removing the self-test step from the build job, the gate from the pack job's needs, or a host job from the gate's needs turns the rule red on the text that CI runs.
	/// </summary>
	[Fact]
	public void Rules_ReportTheRealWorkflowWhenTheGateIsUnwired()
	{
		// Arrange
		string workflow = ReadWorkflow(ProjectReferenceGraph.Instance.RepositoryRoot);
		string withoutSelfTest = workflow.Replace(SELF_TEST_COMMAND, "Validate-FileFormat.ps1", StringComparison.Ordinal);
		string packWithoutGate = ReplaceNeedsOf(workflow, PACK_JOB, GATE_JOB);
		string gateWithoutHosts = ReplaceNeedsOf(workflow, GATE_JOB, null);

		// Act
		List<string> selfTestViolations = FindWorkflowViolations(withoutSelfTest);
		List<string> packViolations = FindWorkflowViolations(packWithoutGate);
		List<string> gateViolations = FindWorkflowViolations(gateWithoutHosts);

		// Assert
		Assert.Empty(FindWorkflowViolations(workflow));
		Assert.NotEqual(workflow, withoutSelfTest);
		Assert.NotEqual(workflow, packWithoutGate);
		Assert.NotEqual(workflow, gateWithoutHosts);
		Assert.Contains(selfTestViolations, static violation => violation.StartsWith("build: no step runs", StringComparison.Ordinal));
		Assert.Contains(packViolations, static violation => violation.StartsWith("pack: does not wait for 'coverage-gate'", StringComparison.Ordinal));
		Assert.Contains(gateViolations, static violation => violation.StartsWith("coverage-gate: does not wait for", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (throwaway git repository): the visibility rule accepts a thresholds file that a negated ignore rule frees, and reports one that an ignore rule matches, whether the file is tracked
	/// (added with force) or not, and one that is missing.
	/// </summary>
	[Fact]
	public void GitVisibilityRule_ShouldReportAnIgnoredOrMissingThresholdsFile()
	{
		// Arrange
		DirectoryInfo freed = Directory.CreateTempSubdirectory("coverage-gate-freed-");
		DirectoryInfo ignored = Directory.CreateTempSubdirectory("coverage-gate-ignored-");
		DirectoryInfo forced = Directory.CreateTempSubdirectory("coverage-gate-forced-");
		DirectoryInfo missing = Directory.CreateTempSubdirectory("coverage-gate-missing-");

		try
		{
			foreach ((DirectoryInfo root, string rules) in new[] { (freed, "coverage*.json\n!coverage-thresholds.json\n"), (ignored, "coverage*.json\n"), (forced, "coverage*.json\n"), (missing, "\n") })
			{
				CommittedReferenceRules.RunGit(root.FullName, "init", "--quiet");
				File.WriteAllText(Path.Combine(root.FullName, ".gitignore"), rules);
				if (root != missing)
				{
					File.WriteAllText(Path.Combine(root.FullName, THRESHOLDS_PATH), "{}\n");
				}
			}

			CommittedReferenceRules.RunGit(forced.FullName, "add", "--force", THRESHOLDS_PATH);

			// Act
			List<string> freedViolations = FindGitVisibilityViolations(freed.FullName);
			List<string> ignoredViolations = FindGitVisibilityViolations(ignored.FullName);
			List<string> forcedViolations = FindGitVisibilityViolations(forced.FullName);
			List<string> missingViolations = FindGitVisibilityViolations(missing.FullName);

			// Assert
			Assert.Empty(freedViolations);
			Assert.Contains(ignoredViolations, static violation => violation.Contains("an ignore rule matches", StringComparison.Ordinal));
			Assert.Contains(ignoredViolations, static violation => violation.Contains("does not list", StringComparison.Ordinal));
			Assert.Contains(forcedViolations, static violation => violation.Contains("an ignore rule matches", StringComparison.Ordinal));
			Assert.Contains(missingViolations, static violation => violation.Contains("does not exist", StringComparison.Ordinal));
		}
		finally
		{
			foreach (DirectoryInfo root in new[] { freed, ignored, forced, missing })
			{
				root.Delete(recursive: true);
			}
		}
	}

	/// <summary>
	/// Reads the thresholds file.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>The parsed file.</returns>
	private static JsonObject ReadThresholds(string repositoryRoot) =>
		JsonNode.Parse(RepositoryFiles.ReadText(repositoryRoot, THRESHOLDS_PATH) ?? throw new InvalidOperationException($"{THRESHOLDS_PATH} is missing."))!.AsObject();

	/// <summary>
	/// Reads the text of the real workflow.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <returns>The text of the workflow file.</returns>
	private static string ReadWorkflow(string repositoryRoot) => RepositoryFiles.ReadText(repositoryRoot, WORKFLOW_PATH) ?? string.Empty;

	/// <summary>
	/// Joins the lines of the sample workflow.
	/// </summary>
	/// <returns>The sample as workflow text.</returns>
	private static string Sample() => string.Join('\n', _sampleLines);

	/// <summary>
	/// Lists the legs that feed each package.
	/// </summary>
	/// <param name="thresholds">The parsed thresholds file.</param>
	/// <returns>The package names with the names of their feeds.</returns>
	private static Dictionary<string, List<string>> FeedsOf(JsonObject thresholds) =>
		thresholds["packages"]!.AsObject()
			.ToDictionary(
				static package => package.Key,
				static package => package.Value!["feeds"]!.AsArray().Select(static feed => feed!.GetValue<string>()).ToList(),
				StringComparer.Ordinal);

	/// <summary>
	/// Yields the violations of a minimum that is not a percentage.
	/// </summary>
	/// <param name="scope">The name of the scope, for the message.</param>
	/// <param name="entry">The object with the <c>line</c> and <c>branch</c> minimums.</param>
	/// <returns>One message per minimum out of range; a minimum that is absent or null is not judged.</returns>
	private static IEnumerable<string> MinimumsOutOfRange(string scope, JsonObject entry)
	{
		foreach (string metric in _metrics)
		{
			if (entry[metric] is { } value && value.GetValue<double>() is < 0 or > 100)
			{
				yield return $"{scope}: the {metric} minimum {value} is not a percentage";
			}
		}
	}

	/// <summary>
	/// Judges the feeds of the packages against the legs the workflow collects.
	/// </summary>
	/// <param name="feeds">The package names with the names of their feeds.</param>
	/// <param name="legs">The legs of the workflow that switch coverage on.</param>
	/// <returns>One message per package without a feed, and per feed that is not a leg.</returns>
	private static List<string> FindFeedsWithoutLegs(IReadOnlyDictionary<string, List<string>> feeds, HashSet<string> legs)
	{
		List<string> violations = [];
		foreach ((string package, List<string> list) in feeds.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => (pair.Key, pair.Value)))
		{
			if (list.Count == 0)
			{
				violations.Add($"{package}: no leg feeds the package");
			}

			violations.AddRange(
				list.Where(feed => !legs.Contains(feed))
					.Select(feed => $"{package}: the leg '{feed}' has no step with 'name: {feed}' and 'coverage: true' in {WORKFLOW_PATH}"));
		}

		return violations;
	}

	/// <summary>
	/// Judges the legs the workflow collects against the feeds of the packages.
	/// </summary>
	/// <param name="feeds">The package names with the names of their feeds.</param>
	/// <param name="legs">The legs of the workflow that switch coverage on.</param>
	/// <returns>One message per leg that feeds no package.</returns>
	private static List<string> FindLegsWithoutFeeds(IReadOnlyDictionary<string, List<string>> feeds, HashSet<string> legs)
	{
		HashSet<string> fed = new(feeds.Values.SelectMany(static list => list), StringComparer.Ordinal);

		return [.. legs.Order(StringComparer.Ordinal).Where(leg => !fed.Contains(leg)).Select(leg => $"the leg '{leg}' feeds no package in {THRESHOLDS_PATH}")];
	}

	/// <summary>
	/// Judges the wiring of the gate in a workflow.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>One message per problem, each naming the job or the leg; empty when the gate is wired.</returns>
	private static List<string> FindWorkflowViolations(string workflow)
	{
		Dictionary<string, GateJob> jobs = ReadJobs(workflow);
		List<(string Job, string Leg)> legs = [.. jobs.Values.SelectMany(static job => job.Legs.Select(leg => (Job: job.Name, Leg: leg)))];
		List<string> violations = [];

		if (legs.Count == 0)
		{
			violations.Add("no step switches coverage on ('coverage: true'), so the gate has nothing to read");
		}

		violations.AddRange(
			legs.GroupBy(static pair => pair.Leg, StringComparer.Ordinal)
				.Where(static group => group.Count() > 1)
				.Select(static group => $"the leg '{group.Key}' is named by {group.Count()} steps; the name of a leg is the name of its coverage file and must be unique"));
		violations.AddRange(
			legs.Select(static pair => pair.Leg)
				.Distinct(StringComparer.Ordinal)
				.Where(static leg => !LegName().IsMatch(leg))
				.Select(static leg => $"the leg '{leg}' is not lower-case words joined by hyphens"));

		if (!jobs.TryGetValue(BUILD_JOB, out GateJob? build))
		{
			violations.Add($"{BUILD_JOB}: the job is missing from {WORKFLOW_PATH}");
		}
		else if (!build.Lines.Any(static line => line.Contains(SELF_TEST_COMMAND, StringComparison.Ordinal)))
		{
			violations.Add($"{BUILD_JOB}: no step runs {SELF_TEST_COMMAND}");
		}

		string[] hosts = [.. legs.Select(static pair => pair.Job).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		violations.AddRange(
			hosts.Select(host => jobs[host])
				.Where(static job => !job.Lines.Contains(UPLOAD_PATH_LINE))
				.Select(static job => $"{job.Name}: runs a coverage leg but no step uploads '{UPLOAD_PATH_LINE}'"));

		if (!jobs.TryGetValue(GATE_JOB, out GateJob? gate))
		{
			violations.Add($"{GATE_JOB}: the job is missing from {WORKFLOW_PATH}");
		}
		else
		{
			if (!gate.Lines.Any(static line => line.Contains(GATE_COMMAND, StringComparison.Ordinal)))
			{
				violations.Add($"{GATE_JOB}: no step runs {GATE_COMMAND}");
			}

			if (!gate.Lines.Contains(DOWNLOAD_PATTERN_LINE))
			{
				violations.Add($"{GATE_JOB}: no step downloads '{DOWNLOAD_PATTERN_LINE}'");
			}

			violations.AddRange(hosts.Where(host => !gate.Needs.Contains(host, StringComparer.Ordinal)).Select(host => $"{GATE_JOB}: does not wait for '{host}', which runs a coverage leg"));
		}

		if (!jobs.TryGetValue(PACK_JOB, out GateJob? pack))
		{
			violations.Add($"{PACK_JOB}: the job is missing from {WORKFLOW_PATH}");
		}
		else if (!pack.Needs.Contains(GATE_JOB, StringComparer.Ordinal))
		{
			violations.Add($"{PACK_JOB}: does not wait for '{GATE_JOB}', so packages could be made from a run whose coverage gate failed");
		}

		return violations;
	}

	/// <summary>
	/// Judges whether the thresholds file would be committed: it exists, git lists it (tracked, or untracked and not ignored) and no ignore rule matches it.
	/// </summary>
	/// <param name="repositoryRoot">The root of a git repository.</param>
	/// <returns>One message per problem; empty when the file is visible and not ignored.</returns>
	/// <remarks>
	/// <c>git check-ignore</c> never reports a tracked file as ignored, so the rule asks <c>git ls-files --ignored</c>, which lists a tracked file that a rule matches. That keeps the check
	/// meaningful after the file is committed.
	/// </remarks>
	private static List<string> FindGitVisibilityViolations(string repositoryRoot)
	{
		List<string> violations = [];
		if (!File.Exists(Path.Combine(repositoryRoot, THRESHOLDS_PATH)))
		{
			violations.Add($"{THRESHOLDS_PATH} does not exist in the working tree");
			return violations;
		}

		string visible = CommittedReferenceRules.RunGit(repositoryRoot, "--literal-pathspecs", "ls-files", "--cached", "--others", "--exclude-standard", "--", THRESHOLDS_PATH);
		string ignoredTracked = CommittedReferenceRules.RunGit(repositoryRoot, "--literal-pathspecs", "ls-files", "--cached", "--ignored", "--exclude-standard", "--", THRESHOLDS_PATH);
		string ignoredUntracked = CommittedReferenceRules.RunGit(repositoryRoot, "--literal-pathspecs", "ls-files", "--others", "--ignored", "--exclude-standard", "--", THRESHOLDS_PATH);

		if (string.IsNullOrWhiteSpace(visible))
		{
			violations.Add($"git does not list {THRESHOLDS_PATH}: it is neither tracked nor an untracked file that no rule ignores");
		}

		if (!string.IsNullOrWhiteSpace(ignoredTracked) || !string.IsNullOrWhiteSpace(ignoredUntracked))
		{
			violations.Add($"an ignore rule matches {THRESHOLDS_PATH}; add a '!{THRESHOLDS_PATH}' rule below the rule that matches it");
		}

		return violations;
	}

	/// <summary>
	/// Replaces or removes one line of the sample, searched only in the lines of one job.
	/// </summary>
	/// <param name="job">The job whose lines are searched, from its key line to the line before the next job.</param>
	/// <param name="find">The line to replace.</param>
	/// <param name="replacement">The line that replaces it; empty removes the line.</param>
	/// <returns>The changed sample as workflow text.</returns>
	private static string Mutate(string job, string find, string replacement)
	{
		List<string> lines = [.. _sampleLines];
		int start = lines.IndexOf($"  {job}:");
		Assert.True(start >= 0, $"The sample has no job '{job}'.");
		int next = lines.FindIndex(start + 1, static line => line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ');
		int end = next < 0 ? lines.Count : next;
		int index = lines.FindIndex(start, end - start, line => string.Equals(line, find, StringComparison.Ordinal));
		Assert.True(index >= 0, $"The job '{job}' of the sample has no line '{find}'.");

		if (string.IsNullOrEmpty(replacement))
		{
			lines.RemoveAt(index);
		}
		else
		{
			lines[index] = replacement;
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Removes the <c>coverage: true</c> line of the step that names a leg in the real workflow.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="leg">The name of the leg.</param>
	/// <returns>The workflow without that line, or unchanged when the leg or the line is missing.</returns>
	private static string WithoutCoverageOf(string workflow, string leg)
	{
		List<string> lines = [.. workflow.Split('\n')];
		int at = lines.FindIndex(line => InputName().Match(line.TrimEnd('\r')) is { Success: true } match && match.Groups["value"].Value == leg);
		int coverage = at < 0 ? -1 : lines.FindIndex(at + 1, line => CoverageOn().IsMatch(line.TrimEnd('\r')));
		if (coverage == at + 1)
		{
			lines.RemoveAt(coverage);
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Rewrites the <c>needs</c> of one job of the real workflow so that it lacks what the gate rule needs: the pack job loses the gate, the gate job loses every host.
	/// </summary>
	/// <param name="workflow">The workflow text.</param>
	/// <param name="job">The job whose <c>needs:</c> line is rewritten.</param>
	/// <param name="removed">The one name to take out of the list, or <see langword="null"/> to empty the list down to <c>build</c>.</param>
	/// <returns>The workflow with the rewritten line, or unchanged when the job has no <c>needs:</c> line.</returns>
	private static string ReplaceNeedsOf(string workflow, string job, string? removed)
	{
		List<string> lines = [.. workflow.Split('\n')];
		int start = lines.FindIndex(line => string.Equals(line.TrimEnd('\r'), $"  {job}:", StringComparison.Ordinal));
		int at = start < 0 ? -1 : lines.FindIndex(start + 1, static line => line.StartsWith("    needs:", StringComparison.Ordinal));
		if (at >= 0)
		{
			string[] names = [.. lines[at].TrimEnd('\r')["    needs:".Length..].Trim().Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
			lines[at] = removed is null ? "    needs: [build]" : $"    needs: [{string.Join(", ", names.Where(name => name != removed))}]";
		}

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Reads the legs of a workflow: the steps whose inputs name them and switch coverage on.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>The names of the legs.</returns>
	private static HashSet<string> CoverageLegsOf(string workflow) => new(ReadJobs(workflow).Values.SelectMany(static job => job.Legs), StringComparer.Ordinal);

	/// <summary>
	/// Reads the jobs of a workflow: the jobs they wait for, the coverage legs their steps run and their lines.
	/// </summary>
	/// <param name="workflow">The text of the workflow file.</param>
	/// <returns>The jobs by name.</returns>
	private static Dictionary<string, GateJob> ReadJobs(string workflow)
	{
		Dictionary<string, GateJob> jobs = new(StringComparer.Ordinal);
		GateJob? job = null;
		string? name = null;
		bool coverage = false;
		bool inJobs = false;
		bool inNeedsList = false;

		void EndStep()
		{
			if (job is not null && name is not null && coverage)
			{
				job.Legs.Add(name);
			}

			name = null;
			coverage = false;
		}

		foreach (string raw in workflow.Split('\n'))
		{
			string line = raw.TrimEnd('\r');
			string trimmed = line.TrimStart();
			if (trimmed.Length == 0 || trimmed[0] == '#')
			{
				continue;
			}

			int indent = line.Length - trimmed.Length;
			if (indent == 0)
			{
				EndStep();
				inJobs = trimmed.StartsWith("jobs:", StringComparison.Ordinal);
				job = null;
				inNeedsList = false;
				continue;
			}

			if (!inJobs)
			{
				continue;
			}

			if (indent == 2 && JobKey().Match(trimmed) is { Success: true } key)
			{
				EndStep();
				job = new GateJob(key.Groups["name"].Value);
				jobs[job.Name] = job;
				inNeedsList = false;
				continue;
			}

			if (job is null)
			{
				continue;
			}

			job.Lines.Add(trimmed);

			if (indent == 4)
			{
				EndStep();
				inNeedsList = false;
				if (NeedsKey().Match(trimmed) is { Success: true } needs)
				{
					string value = needs.Groups["value"].Value;
					inNeedsList = value.Length == 0;
					job.Needs.AddRange(value.Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
				}

				continue;
			}

			if (inNeedsList && trimmed.StartsWith("- ", StringComparison.Ordinal))
			{
				job.Needs.Add(trimmed[2..].Trim());
				continue;
			}

			if (indent == 6 && trimmed.StartsWith("- ", StringComparison.Ordinal))
			{
				EndStep();
			}

			if (InputName().Match(line) is { Success: true } input)
			{
				name = input.Groups["value"].Value;
			}
			else if (CoverageOn().IsMatch(line))
			{
				coverage = true;
			}
		}

		EndStep();
		return jobs;
	}

	[GeneratedRegex(@"^(?<name>[A-Za-z0-9_-]+):\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex JobKey();

	[GeneratedRegex(@"^needs:\s*(?<value>[^#]*?)\s*(?:#.*)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NeedsKey();

	[GeneratedRegex(@"^\s{10,}name:\s*(?<value>[A-Za-z0-9._-]+)\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex InputName();

	[GeneratedRegex(@"^\s{10,}coverage:\s*true\s*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CoverageOn();

	[GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex LegName();

	/// <summary>
	/// One job of the workflow, as far as the coverage rules need it.
	/// </summary>
	/// <param name="name">The key of the job below <c>jobs:</c>.</param>
	private sealed class GateJob(string name)
	{
		/// <summary>
		/// Gets the key of the job below <c>jobs:</c>.
		/// </summary>
		public string Name { get; } = name;

		/// <summary>
		/// Gets the jobs this job waits for (<c>needs:</c>), as an inline list, a single name or a block list.
		/// </summary>
		public List<string> Needs { get; } = [];

		/// <summary>
		/// Gets the names of the coverage legs that the steps of this job run.
		/// </summary>
		public List<string> Legs { get; } = [];

		/// <summary>
		/// Gets the lines of the job below its key, without indentation, comments and blank lines.
		/// </summary>
		public List<string> Lines { get; } = [];
	}
}
