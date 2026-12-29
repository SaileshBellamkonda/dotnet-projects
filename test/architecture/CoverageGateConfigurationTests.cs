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

	private const string RESTCONF_COVERAGE_PACKAGE = "GoldBull.NetTiller.Protocol.RestConf";

	private const string RESTCONF_COVERAGE_ROOT = "src/nettiller/Protocol/RestConf";

	private const string RESTCONF_COVERAGE_LEG = "nettiller-restconf";

	private const string NETCONF_COVERAGE_PACKAGE = "GoldBull.NetTiller.Protocol.NetConf";

	private const string NETCONF_COVERAGE_ROOT = "src/nettiller/Protocol/NetConf";

	private const string NETCONF_COVERAGE_LEG = "nettiller-netconf";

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
	/// Verifies that the RESTCONF package is gated: the gate only judges the packages that the thresholds file lists, so a package without an entry is measured by nobody.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldGateTheRestConfPackage()
	{
		// Arrange
		JsonObject thresholds = ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Act
		List<string> violations = FindPackageGateViolations(thresholds, RESTCONF_COVERAGE_PACKAGE, RESTCONF_COVERAGE_ROOT, RESTCONF_COVERAGE_LEG);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{THRESHOLDS_PATH} does not gate the RESTCONF package", violations));
	}

	/// <summary>
	/// Control (positive and negative): an entry with the root and the feed of the package is accepted, and a missing entry, another root and another feed are each reported.
	/// </summary>
	/// <param name="json">The thresholds of the sample.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.RestConf":{"root":"src/nettiller/Protocol/RestConf","feeds":["nettiller-restconf"],"line":90,"branch":90}}}""", 0)]
	[InlineData("""{"packages":{}}""", 1)]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.RestConf":{"root":"src/nettiller/Protocol/Telnet","feeds":["nettiller-restconf"],"line":90,"branch":90}}}""", 1)]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.RestConf":{"root":"src/nettiller/Protocol/RestConf","feeds":["nettiller-telnet"],"line":90,"branch":90}}}""", 1)]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.RestConf":{"root":"src/nettiller/Protocol/RestConf","feeds":["nettiller-restconf"]}}}""", 1)]
	public void PackageGateRule_ReportsAMissingOrWrongEntry(string json, int expected)
	{
		// Arrange
		JsonObject thresholds = JsonNode.Parse(json)!.AsObject();

		// Act
		List<string> violations = FindPackageGateViolations(thresholds, RESTCONF_COVERAGE_PACKAGE, RESTCONF_COVERAGE_ROOT, RESTCONF_COVERAGE_LEG);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>
	/// Verifies that the NETCONF package is gated: the gate only judges the packages that the thresholds file lists, so a package without an entry is measured by nobody.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldGateTheNetConfPackage()
	{
		// Arrange
		JsonObject thresholds = ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Act
		List<string> violations = FindPackageGateViolations(thresholds, NETCONF_COVERAGE_PACKAGE, NETCONF_COVERAGE_ROOT, NETCONF_COVERAGE_LEG);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{THRESHOLDS_PATH} does not gate the NETCONF package", violations));
	}

	/// <summary>
	/// Control (positive and negative) for the entry of the NETCONF package: an entry with the root and the feed of the package is accepted, and a missing entry, another root and another feed are each reported.
	/// </summary>
	/// <param name="json">The thresholds of the sample.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.NetConf":{"root":"src/nettiller/Protocol/NetConf","feeds":["nettiller-netconf"],"line":90,"branch":90}}}""", 0)]
	[InlineData("""{"packages":{}}""", 1)]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.NetConf":{"root":"src/nettiller/Protocol/RestConf","feeds":["nettiller-netconf"],"line":90,"branch":90}}}""", 1)]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.NetConf":{"root":"src/nettiller/Protocol/NetConf","feeds":["nettiller-restconf"],"line":90,"branch":90}}}""", 1)]
	public void PackageGateRule_ReportsAMissingOrWrongNetConfEntry(string json, int expected)
	{
		// Arrange
		JsonObject thresholds = JsonNode.Parse(json)!.AsObject();

		// Act
		List<string> violations = FindPackageGateViolations(thresholds, NETCONF_COVERAGE_PACKAGE, NETCONF_COVERAGE_ROOT, NETCONF_COVERAGE_LEG);

		// Assert
		Assert.Equal(expected, violations.Count);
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
	/// Lists what keeps one package from being gated: no entry, another root, a feed that is not its leg, or a minimum that is missing.
	/// </summary>
	/// <param name="thresholds">The parsed thresholds file.</param>
	/// <param name="package">The package name.</param>
	/// <param name="root">The source folder the entry must name.</param>
	/// <param name="leg">The leg that must feed the entry.</param>
	/// <returns>One message per violation.</returns>
	private static List<string> FindPackageGateViolations(JsonObject thresholds, string package, string root, string leg)
	{
		if (thresholds["packages"]!.AsObject()[package] is not JsonObject entry)
		{
			return [$"'{package}' is not listed under 'packages'"];
		}

		List<string> violations = [];
		if (entry["root"]?.GetValue<string>() != root)
		{
			violations.Add($"'{package}' does not name the root '{root}'");
		}

		if (entry["feeds"]?.AsArray().Any(feed => feed!.GetValue<string>() == leg) != true)
		{
			violations.Add($"'{package}' is not fed by the leg '{leg}'");
		}

		if (entry["line"] is null || entry["branch"] is null)
		{
			violations.Add($"'{package}' lacks a line or a branch minimum");
		}

		return violations;
	}

	/// <summary>
	/// Joins the lines of the sample workflow.
	/// </summary>
	/// <returns>The sample as workflow text.</returns>
	private static string Sample() => string.Join('\n', _sampleLines);
}
