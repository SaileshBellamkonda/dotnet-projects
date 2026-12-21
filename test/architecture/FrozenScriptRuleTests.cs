// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards that a listed database script is never edited or removed, that every script is listed and that no two scripts of a schema share a number.
/// The manifest <c>database/postgresql/frozen-scripts.json</c> carries the hashes of the listed scripts and the switch that arms the rule.
/// </summary>
/// <remarks>
/// The rule takes the manifest text and a map of script path to text, so these tests need no repository and no git. One test reads the repository.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FrozenScriptRuleTests
{
	private const string CORE_ONE = "core/00001-baseline.pgsql";

	private const string CORE_TWO = "core/00002-add-index.pgsql";

	private const string LOGGING_ONE = "logging/00001-baseline.pgsql";

	private const string CORE_FULL_TWO = "core/full/00002-baseline.pgsql";

	private const string CORE_ONE_TEXT = "-- Core\r\nCREATE SCHEMA IF NOT EXISTS core;\r\n";

	private const string LOGGING_ONE_TEXT = "-- Logging\r\nCREATE SCHEMA IF NOT EXISTS logging;\r\n";

	private const string UNFROZEN_EMPTY = """{ "frozen": false, "scripts": { } }""";

	/// <summary>
	/// Verifies that the committed manifest and the scripts of the repository satisfy the rule: the manifest is unfrozen and empty until the stable release, and frozen
	/// with the hashes of every script afterwards.
	/// </summary>
	[Fact]
	public void Repository_ShouldSatisfyTheFrozenScriptRule()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		string manifest = File.ReadAllText(Path.Combine(repositoryRoot, FrozenScriptRules.MANIFEST_PATH));
		Dictionary<string, string> scripts = FrozenScriptRules.ReadScripts(repositoryRoot);

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, scripts);

		// Assert
		Assert.True(findings.Count == 0, ViolationMessage.Describe("Published database scripts changed or numbered wrongly", findings));
	}

	/// <summary>
	/// Verifies that the scan of the repository sees the four schemas, so that a moved folder cannot make the rule pass on an empty set.
	/// </summary>
	[Fact]
	public void ScriptScan_ShouldFindTheBaselineOfEverySchema()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		Dictionary<string, string> scripts = FrozenScriptRules.ReadScripts(repositoryRoot);

		// Assert
		Assert.Contains("core/00001-baseline.pgsql", scripts.Keys);
		Assert.Contains("logging/00001-baseline.pgsql", scripts.Keys);
		Assert.Contains("opsrotaplus/00001-baseline.pgsql", scripts.Keys);
		Assert.Contains("workflow/00001-baseline.pgsql", scripts.Keys);
	}

	/// <summary>
	/// Verifies that an unfrozen, empty manifest blocks nothing, whatever scripts exist.
	/// </summary>
	[Fact]
	public void UnfrozenEmptyManifest_ShouldPass()
	{
		// Act
		List<string> findings = FrozenScriptRules.Evaluate(UNFROZEN_EMPTY, Scripts((CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"), (LOGGING_ONE, LOGGING_ONE_TEXT)));

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>
	/// Verifies that an unfrozen manifest that lists scripts is reported, so that nothing suggests a freeze that is not in force.
	/// </summary>
	[Fact]
	public void UnfrozenManifestWithEntries_ShouldReportTheContradiction()
	{
		// Arrange
		string manifest = Manifest(frozen: false, (CORE_ONE, CORE_ONE_TEXT));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, Scripts((CORE_ONE, CORE_ONE_TEXT)));

		// Assert
		string finding = Assert.Single(findings);
		Assert.Contains("frozen is false but the manifest lists 1 script", finding, StringComparison.Ordinal);
		Assert.Contains("Update-FrozenScripts.ps1 -Freeze", finding, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a frozen manifest whose hashes match passes, and that the line ends of the text do not change the hash.
	/// </summary>
	[Theory]
	[InlineData("\r\n")]
	[InlineData("\n")]
	public void FrozenManifestWithMatchingHashes_ShouldPassWhateverTheLineEnds(string lineEnd)
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT), (LOGGING_ONE, LOGGING_ONE_TEXT));
		IReadOnlyDictionary<string, string> scripts = Scripts(
			(CORE_ONE, CORE_ONE_TEXT.Replace("\r\n", lineEnd, StringComparison.Ordinal)),
			(LOGGING_ONE, "\uFEFF" + LOGGING_ONE_TEXT.Replace("\r\n", lineEnd, StringComparison.Ordinal)));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, scripts);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>
	/// Verifies the hash against a known value, so that the normalization the PowerShell script repeats stays the one the rule uses.
	/// </summary>
	[Fact]
	public void Hash_ShouldBeTheUpperCaseSha256OfTheTextWithLfLineEnds()
	{
		// Act
		string abc = FrozenScriptRules.ComputeHash("abc");
		string lines = FrozenScriptRules.ComputeHash("a\r\nb\r\n");

		// Assert
		Assert.Equal("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", abc);
		Assert.Equal(FrozenScriptRules.ComputeHash("a\nb\n"), lines);
		Assert.Equal(FrozenScriptRules.ComputeHash("\uFEFFa\nb\n"), lines);
		Assert.NotEqual(FrozenScriptRules.ComputeHash("a\nb"), lines);
	}

	/// <summary>
	/// Verifies that a changed byte in a published script is reported with the way out: a new numbered script.
	/// </summary>
	[Fact]
	public void ChangedScript_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, Scripts((CORE_ONE, CORE_ONE_TEXT.Replace("core", "Core", StringComparison.Ordinal))));

		// Assert
		string finding = Assert.Single(findings);
		Assert.Contains($"{CORE_ONE} was changed", finding, StringComparison.Ordinal);
		Assert.Contains("fix it with a new numbered script", finding, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a removed published script is reported.
	/// </summary>
	[Fact]
	public void RemovedScript_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT), (LOGGING_ONE, LOGGING_ONE_TEXT));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, Scripts((CORE_ONE, CORE_ONE_TEXT)));

		// Assert
		string finding = Assert.Single(findings);
		Assert.Contains($"{LOGGING_ONE} was removed", finding, StringComparison.Ordinal);
		Assert.Contains("fix it with a new numbered script", finding, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unlisted script at a number that a published script has is reported, and so is one below the highest published number.
	/// </summary>
	[Fact]
	public void NewScriptAtAPublishedNumber_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"));
		IReadOnlyDictionary<string, string> scripts = Scripts((CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"), ("core/00001-other.pgsql", "-- other"), ("core/00002-more.pgsql", "-- more"));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, scripts);

		// Assert
		Assert.Equal(2, findings.Count);
		Assert.All(findings, finding => Assert.Contains("takes a number that a published script of schema core has", finding, StringComparison.Ordinal));
		Assert.Contains("core/00001-other.pgsql", findings[0], StringComparison.Ordinal);
		Assert.Contains("core/00002-more.pgsql", findings[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unlisted script that leaves a gap after the published numbers is reported.
	/// </summary>
	[Fact]
	public void NewScriptWithAGap_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, Scripts((CORE_ONE, CORE_ONE_TEXT), ("core/00003-skipped.pgsql", "-- three")));

		// Assert
		string finding = Assert.Single(findings, static finding => finding.Contains("schema core has no script 00002", StringComparison.Ordinal));
		Assert.Contains("without a gap", finding, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every script the frozen manifest does not list is reported, the next number of a schema and the first script of a new schema included, so that the manifest
	/// is committed together with the script.
	/// </summary>
	[Fact]
	public void UnlistedScriptAtTheNextNumber_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT));
		IReadOnlyDictionary<string, string> scripts = Scripts((CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"), ("reporting/00001-baseline.pgsql", "-- reporting"));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, scripts);

		// Assert
		Assert.Equal(2, findings.Count);
		Assert.All(findings, static finding => Assert.Contains("is not listed", finding, StringComparison.Ordinal));
		Assert.All(findings, static finding => Assert.Contains("Update-FrozenScripts.ps1", finding, StringComparison.Ordinal));
		Assert.Contains(CORE_TWO, findings[0], StringComparison.Ordinal);
		Assert.Contains("reporting/00001-baseline.pgsql", findings[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two listed scripts that share a number are reported: the update command lists whatever scripts exist, so listing must not hide the clash.
	/// </summary>
	[Fact]
	public void TwoListedScriptsWithTheSameNumber_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"), ("core/00002-other.pgsql", "-- other"));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, Scripts((CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"), ("core/00002-other.pgsql", "-- other")));

		// Assert
		string finding = Assert.Single(findings);
		Assert.Contains("core/00002-add-index.pgsql and core/00002-other.pgsql share the number 00002", finding, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two unlisted scripts that share a number above the published ones are reported.
	/// </summary>
	[Fact]
	public void TwoNewScriptsWithTheSameNumber_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, Scripts((CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"), ("core/00002-other.pgsql", "-- other")));

		// Assert
		Assert.Equal(3, findings.Count);
		Assert.Single(findings, static finding => finding.Contains("core/00002-add-index.pgsql and core/00002-other.pgsql share the number 00002", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the scan reads the full-install scripts of a schema, which lie one folder below its numbered scripts.
	/// </summary>
	[Fact]
	public void ScriptScan_ShouldFindTheFullScripts()
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("goldbull-frozen-");

		try
		{
			string schema = Path.Combine(root.FullName, FrozenScriptRules.SCRIPT_ROOT, "core");
			Directory.CreateDirectory(Path.Combine(schema, "full"));
			File.WriteAllText(Path.Combine(schema, "00001-baseline.pgsql"), CORE_ONE_TEXT);
			File.WriteAllText(Path.Combine(schema, "full", "00002-baseline.pgsql"), "-- full");

			// Act
			Dictionary<string, string> scripts = FrozenScriptRules.ReadScripts(root.FullName);

			// Assert
			Assert.Equal([CORE_ONE, CORE_FULL_TWO], scripts.Keys.Order(StringComparer.Ordinal));
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	/// <summary>
	/// Verifies that listed full-install scripts pass, and that the gap rule of the numbered scripts does not apply to their numbers.
	/// </summary>
	[Fact]
	public void ListedFullScripts_ShouldPassWithoutANumberingRule()
	{
		// Arrange
		(string, string)[] scripts = [(CORE_ONE, CORE_ONE_TEXT), (CORE_TWO, "-- two"), (CORE_FULL_TWO, "-- full two"), ("core/full/00007-baseline.pgsql", "-- full seven")];

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(Manifest(frozen: true, scripts), Scripts(scripts));

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>
	/// Verifies that a changed and an unlisted full-install script are reported.
	/// </summary>
	[Fact]
	public void ChangedOrUnlistedFullScript_ShouldBeReported()
	{
		// Arrange
		string manifest = Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT), (CORE_FULL_TWO, "-- full"));

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(
			manifest,
			Scripts((CORE_ONE, CORE_ONE_TEXT), (CORE_FULL_TWO, "-- edited"), ("core/full/00003-baseline.pgsql", "-- three")));

		// Assert
		Assert.Equal(2, findings.Count);
		Assert.Contains($"{CORE_FULL_TWO} was changed", findings[0], StringComparison.Ordinal);
		Assert.Contains("core/full/00003-baseline.pgsql is not listed", findings[1], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two full-install scripts of a schema with one number are reported.
	/// </summary>
	[Fact]
	public void TwoFullScriptsWithTheSameNumber_ShouldBeReported()
	{
		// Arrange
		(string, string)[] scripts = [(CORE_ONE, CORE_ONE_TEXT), (CORE_FULL_TWO, "-- full"), ("core/full/00002-other.pgsql", "-- other")];

		// Act
		List<string> findings = FrozenScriptRules.Evaluate(Manifest(frozen: true, scripts), Scripts(scripts));

		// Assert
		string finding = Assert.Single(findings);
		Assert.Contains($"{CORE_FULL_TWO} and core/full/00002-other.pgsql share the number 00002", finding, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a manifest that is not valid is reported with what to fix, and the rule does not throw on it.
	/// </summary>
	/// <param name="manifest">The manifest text.</param>
	/// <param name="expectedFinding">A fragment of the finding the rule must report.</param>
	[Theory]
	[InlineData("", "not valid JSON")]
	[InlineData("[]", "must be an object")]
	[InlineData("""{ "scripts": { } }""", "needs a boolean 'frozen'")]
	[InlineData("""{ "frozen": "no", "scripts": { } }""", "needs a boolean 'frozen'")]
	[InlineData("""{ "frozen": false }""", "needs an object 'scripts'")]
	[InlineData("""{ "frozen": false, "scripts": { }, "extra": 1 }""", "unknown property 'extra'")]
	[InlineData("""{ "frozen": true, "scripts": { "core/00001-baseline.pgsql": "abc" } }""", "is not 64 upper-case hex characters")]
	[InlineData("""{ "frozen": true, "scripts": { "Core/baseline.sql": "0000000000000000000000000000000000000000000000000000000000000000" } }""", "is not <schema>/<nnnnn>-<slug>.pgsql")]
	public void InvalidManifest_ShouldBeReportedWithWhatToFix(string manifest, string expectedFinding)
	{
		// Act
		List<string> findings = FrozenScriptRules.Evaluate(manifest, Scripts((CORE_ONE, CORE_ONE_TEXT)));

		// Assert
		Assert.Contains(findings, finding => finding.Contains(expectedFinding, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that keys out of order and keys repeated are reported, so that the manifest stays a stable, reviewable list.
	/// </summary>
	[Fact]
	public void ManifestKeysOutOfOrderOrRepeated_ShouldBeReported()
	{
		// Arrange
		string hash = FrozenScriptRules.ComputeHash(CORE_ONE_TEXT);
		string otherHash = FrozenScriptRules.ComputeHash(LOGGING_ONE_TEXT);
		string unsorted = $$"""{ "frozen": true, "scripts": { "{{LOGGING_ONE}}": "{{otherHash}}", "{{CORE_ONE}}": "{{hash}}" } }""";
		string repeated = $$"""{ "frozen": true, "scripts": { "{{CORE_ONE}}": "{{hash}}", "{{CORE_ONE}}": "{{hash}}" } }""";
		IReadOnlyDictionary<string, string> scripts = Scripts((CORE_ONE, CORE_ONE_TEXT), (LOGGING_ONE, LOGGING_ONE_TEXT));

		// Act
		List<string> forUnsorted = FrozenScriptRules.Evaluate(unsorted, scripts);
		List<string> forRepeated = FrozenScriptRules.Evaluate(repeated, scripts);

		// Assert
		Assert.Contains(forUnsorted, static finding => finding.Contains("not in ordinal order", StringComparison.Ordinal));
		Assert.Contains(forRepeated, static finding => finding.Contains("is listed twice", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that, while the manifest is frozen, a script whose name is not <c>nnnnn-slug.pgsql</c> is reported, so that the numbering rule cannot be bypassed by a free-form
	/// name, and that an unfrozen manifest blocks nothing.
	/// </summary>
	[Fact]
	public void ScriptWithAnUnnumberedName_ShouldBeReportedOnlyWhileFrozen()
	{
		// Arrange
		IReadOnlyDictionary<string, string> scripts = Scripts((CORE_ONE, CORE_ONE_TEXT), ("core/add-index.pgsql", "-- x"));

		// Act
		List<string> unfrozen = FrozenScriptRules.Evaluate(UNFROZEN_EMPTY, scripts);
		List<string> findings = FrozenScriptRules.Evaluate(Manifest(frozen: true, (CORE_ONE, CORE_ONE_TEXT)), scripts);

		// Assert
		Assert.Empty(unfrozen);
		string finding = Assert.Single(findings);
		Assert.Contains("core/add-index.pgsql is not <schema>/<nnnnn>-<slug>.pgsql", finding, StringComparison.Ordinal);
	}

	private static Dictionary<string, string> Scripts(params (string Path, string Text)[] scripts) =>
		scripts.ToDictionary(static script => script.Path, static script => script.Text, StringComparer.Ordinal);

	private static string Manifest(bool frozen, params (string Path, string Text)[] scripts)
	{
		IEnumerable<string> entries = scripts
			.OrderBy(static script => script.Path, StringComparer.Ordinal)
			.Select(static script => $"\"{script.Path}\": \"{FrozenScriptRules.ComputeHash(script.Text)}\"");

		return $$"""{ "frozen": {{(frozen ? "true" : "false")}}, "scripts": { {{string.Join(", ", entries)}} } }""";
	}
}
