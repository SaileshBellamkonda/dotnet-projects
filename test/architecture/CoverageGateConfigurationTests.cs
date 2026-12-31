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
/// A leg is a run of <c>.github/ci/test-groups.json</c> that switches coverage on. The wiring of the gate is read from the workflows.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class CoverageGateConfigurationTests
{
	private const string THRESHOLDS_PATH = "coverage-thresholds.json";

	private const string SCRIPT_PATH = "scripts/pwsh/Test-CoverageGate.ps1";

	private const string CONFIG_PATH = CiConfig.PATH;

	private const string ROOT_FOLDER = "(root)";

	private const string RESTCONF_COVERAGE_PACKAGE = "GoldBull.NetTiller.Protocol.RestConf";

	private const string RESTCONF_COVERAGE_ROOT = "src/nettiller/Protocol/RestConf";

	private const string RESTCONF_COVERAGE_LEG = "nettiller-restconf";

	private const string NETCONF_COVERAGE_PACKAGE = "GoldBull.NetTiller.Protocol.NetConf";

	private const string NETCONF_COVERAGE_ROOT = "src/nettiller/Protocol/NetConf";

	private const string NETCONF_COVERAGE_LEG = "nettiller-netconf";

	private const string GNMI_COVERAGE_PACKAGE = "GoldBull.NetTiller.Protocol.Gnmi";

	private const string GNMI_COVERAGE_ROOT = "src/nettiller/Protocol/Gnmi";

	private const string GNMI_COVERAGE_LEG = "nettiller-gnmi";

	private const string SNMP_COVERAGE_PACKAGE = "GoldBull.NetTiller.Protocol.Snmp";

	private const string SNMP_COVERAGE_ROOT = "src/nettiller/Protocol/Snmp";

	private const string SNMP_COVERAGE_LEG = "nettiller-snmp";

	private const string CI_DOCUMENT_PATH = "docs/dev/ci.md";

	private const string SELF_TEST_COMMAND = "Test-CoverageGate.ps1 -SelfTest";

	private const string GATE_COMMAND = "Test-CoverageGate.ps1 @arguments";

	private static readonly string[] _metrics = ["line", "branch"];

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
	/// Verifies that every leg that feeds a package is a run that collects coverage, and that every package has a feed.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldBeFedOnlyByLegsThatCollectCoverageInCi()
	{
		HashSet<string> legs = CoverageLegsOf(CiConfig.Read());

		List<string> violations = FindFeedsWithoutLegs(FeedsOf(ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot)), legs);

		Assert.NotEmpty(legs);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("coverage-thresholds.json names a leg that CI does not run with coverage", violations));
	}

	/// <summary>
	/// Verifies that every run that collects coverage feeds at least one package: a leg nobody reads costs run time and measures nothing.
	/// </summary>
	[Fact]
	public void CiConfig_ShouldRunWithCoverageOnlyTheLegsThatFeedAPackage()
	{
		HashSet<string> legs = CoverageLegsOf(CiConfig.Read());

		List<string> violations = FindLegsWithoutFeeds(FeedsOf(ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot)), legs);

		Assert.NotEmpty(legs);
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{CONFIG_PATH} collects coverage in a leg that coverage-thresholds.json does not read", violations));
	}

	/// <summary>Verifies that the legs are unique, well named and run on Linux, where alone the script collects coverage.</summary>
	[Fact]
	public void CiConfig_ShouldNameEachLegOnceAndRunItOnLinux()
	{
		List<string> violations = FindLegViolations(CiConfig.Read());

		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{CONFIG_PATH} has a spoiled coverage leg", violations));
	}

	/// <summary>
	/// Verifies the wiring of the real workflows: the self-test of the gate script runs, the test jobs upload the coverage, the gate job waits for them, downloads it and runs the gate, and publish waits for the gate.
	/// </summary>
	[Fact]
	public void CiWorkflows_ShouldRunTheGateScriptAndItsSelfTestAndWireTheGateJob()
	{
		List<string> violations = FindWorkflowViolations(CiWorkflowText.Read(CiWorkflowText.MAIN), CiWorkflowText.Read(CiWorkflowText.TEST));

		Assert.True(File.Exists(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, SCRIPT_PATH)), $"{SCRIPT_PATH} is missing.");
		Assert.True(violations.Count == 0, ViolationMessage.Describe("the workflows do not wire the coverage gate", violations));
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
	/// Verifies that the gNMI package is gated: the gate only judges the packages that the thresholds file lists, so a package without an entry is measured by nobody.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldGateTheGnmiPackage()
	{
		// Arrange
		JsonObject thresholds = ReadThresholds(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Act
		List<string> violations = FindPackageGateViolations(thresholds, GNMI_COVERAGE_PACKAGE, GNMI_COVERAGE_ROOT, GNMI_COVERAGE_LEG);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{THRESHOLDS_PATH} does not gate the gNMI package", violations));
	}

	/// <summary>
	/// Control (positive and negative) for the entry of the gNMI package: an entry with the root and the feed of the package is accepted, and a missing entry, another root and another feed are each reported.
	/// </summary>
	/// <param name="json">The thresholds of the sample.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.Gnmi":{"root":"src/nettiller/Protocol/Gnmi","feeds":["nettiller-gnmi"],"line":90,"branch":90}}}""", 0)]
	[InlineData("""{"packages":{}}""", 1)]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.Gnmi":{"root":"src/nettiller/Protocol/NetConf","feeds":["nettiller-gnmi"],"line":90,"branch":90}}}""", 1)]
	[InlineData("""{"packages":{"GoldBull.NetTiller.Protocol.Gnmi":{"root":"src/nettiller/Protocol/Gnmi","feeds":["nettiller-netconf"],"line":90,"branch":90}}}""", 1)]
	public void PackageGateRule_ReportsAMissingOrWrongGnmiEntry(string json, int expected)
	{
		// Arrange
		JsonObject thresholds = JsonNode.Parse(json)!.AsObject();

		// Act
		List<string> violations = FindPackageGateViolations(thresholds, GNMI_COVERAGE_PACKAGE, GNMI_COVERAGE_ROOT, GNMI_COVERAGE_LEG);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>
	/// Verifies that somebody decided about the coverage of the SNMP package: it is gated, or it is ignored until it can be measured, with the reason in the table of the packages that are not gated.
	/// </summary>
	[Fact]
	public void Thresholds_ShouldGateOrIgnoreWithAReasonTheSnmpPackage()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		JsonObject thresholds = ReadThresholds(root);
		string document = RepositoryFiles.ReadText(root, CI_DOCUMENT_PATH) ?? string.Empty;

		// Act
		List<string> violations = FindPackageDecisionViolations(thresholds, document, SNMP_COVERAGE_PACKAGE, SNMP_COVERAGE_ROOT, SNMP_COVERAGE_LEG);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"{THRESHOLDS_PATH} does not decide about the SNMP package", violations));
	}

	/// <summary>
	/// Control (positive and negative) for the rule above: a gated entry and an ignored package with its reason are accepted; a package that nobody decided about, an ignored one without a row or with an empty reason, and a wrong
	/// entry are each reported.
	/// </summary>
	/// <param name="json">The thresholds of the sample.</param>
	/// <param name="document">The table of the sample.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("""{"ignoredPackages":[],"packages":{"GoldBull.NetTiller.Protocol.Snmp":{"root":"src/nettiller/Protocol/Snmp","feeds":["nettiller-snmp"],"line":90,"branch":90}}}""", "", 0)]
	[InlineData("""{"ignoredPackages":["GoldBull.NetTiller.Protocol.Snmp"],"packages":{}}""", "| `NetTiller.Protocol.Snmp` | not measured yet |", 0)]
	[InlineData("""{"ignoredPackages":[],"packages":{}}""", "| `NetTiller.Protocol.Snmp` | not measured yet |", 1)]
	[InlineData("""{"ignoredPackages":["GoldBull.NetTiller.Protocol.Snmp"],"packages":{}}""", "`NetTiller.Protocol.Snmp` is a package", 1)]
	[InlineData("""{"ignoredPackages":["GoldBull.NetTiller.Protocol.Snmp"],"packages":{}}""", "| `NetTiller.Protocol.Snmp` | |", 1)]
	[InlineData("""{"ignoredPackages":[],"packages":{"GoldBull.NetTiller.Protocol.Snmp":{"root":"src/nettiller/Protocol/Snmp","feeds":["nettiller-telnet"],"line":90,"branch":90}}}""", "", 1)]
	public void PackageDecisionRule_ReportsAPackageNobodyDecidedAbout(string json, string document, int expected)
	{
		// Arrange
		JsonObject thresholds = JsonNode.Parse(json)!.AsObject();

		// Act
		List<string> violations = FindPackageDecisionViolations(thresholds, document, SNMP_COVERAGE_PACKAGE, SNMP_COVERAGE_ROOT, SNMP_COVERAGE_LEG);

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
	/// Lists what is missing for a package that may still be ignored: an ignored package needs a row with a reason in the document, and any other package needs a complete entry.
	/// </summary>
	/// <param name="thresholds">The parsed thresholds file.</param>
	/// <param name="document">The text of the document that lists the packages that are not gated.</param>
	/// <param name="package">The package name.</param>
	/// <param name="root">The source folder the entry must name.</param>
	/// <param name="leg">The leg that must feed the entry.</param>
	/// <returns>One message per violation.</returns>
	private static List<string> FindPackageDecisionViolations(JsonObject thresholds, string document, string package, string root, string leg)
	{
		ArgumentNullException.ThrowIfNull(document);

		if (!thresholds["ignoredPackages"]!.AsArray().Any(name => name!.GetValue<string>() == package))
		{
			return FindPackageGateViolations(thresholds, package, root, leg);
		}

		// The document names the packages without the prefix of the repository.
		string start = $"| `{package["GoldBull.".Length..]}` |";
		bool hasReason = document.Split('\n')
			.Any(line => line.StartsWith(start, StringComparison.Ordinal) && line[start.Length..].Trim().TrimEnd('|').Trim().Length > 0);

		return hasReason ? [] : [$"'{package}' is ignored and {CI_DOCUMENT_PATH} has no row that gives the reason"];
	}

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
}
