// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the product-name policy: no third-party product or library name appears in our own code, comments, string
/// literals, test names, data or file names under <c>benchmark/</c>, <c>src/</c> and <c>test/</c>.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads every tracked text file below <c>benchmark/</c>, <c>src/</c> and <c>test/</c> and every file name. Names may stay only where
/// <see cref="ProductNameAllowList"/> says so, and each entry there carries an owner and a reason: the vendored folders
/// (hash-checked, never edited), the policy's own data, files that state a fact about a device or about the origin of data, and
/// the text that a rewrite in progress has not reached yet, each of which states the condition after which it is removed.
/// Notices, build scripts and <c>docs/</c> are outside the scanned trees.
/// </para>
/// <para>
/// Each rule has controls below that feed samples through the same pure functions, so a rule that stopped matching turns
/// the suite red instead of passing on an empty result.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ProductNameScanTests
{
	/// <summary>
	/// The path that the probe of the end-to-end control claims to have; it lies in the scanned trees and no entry covers it.
	/// </summary>
	private const string PROBE_PATH = "src/nettiller/Core/ProductNameProbe.cs";

	private static readonly ImmutableArray<string> _scannedTrees = ["benchmark", "src", "test"];

	/// <summary>
	/// Verifies that no file under <c>benchmark/</c>, <c>src/</c> or <c>test/</c> names a banned product outside the allow-list, in its text or
	/// in its file name, and that every allow-list entry is still needed.
	/// </summary>
	[Fact]
	public void SourceAndTestTrees_ShouldNameNoProductOutsideTheAllowList()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<SourceViolation> violations = ProductNameRules.Scan(ReadScannedFiles(root), ProductNameAllowList.Entries);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Product names outside the allow-list", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the scan really sees the trees, so that a moved folder cannot make the rule pass on an empty set.
	/// </summary>
	[Fact]
	public void SourceAndTestTrees_ShouldBeFoundByTheScan()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> paths = [.. ReadScannedFiles(root).Select(static file => file.Path)];

		// Assert
		Assert.True(paths.Count > 1000, $"The scan found only {paths.Count} files below src/ and test/.");
		Assert.Contains("src/nettiller/Core/NetTillerClient.cs", paths);
		Assert.Contains("src/nettiller/Templates/TextExtract/NetTiller.Templates.TextExtract.csproj", paths);
		Assert.Contains("src/foundation/TextExtract/Diagnostic.cs", paths);
		Assert.Contains("test/nettiller/Core/NetTillerClientTests.cs", paths);
		Assert.Contains("test/architecture/Architecture.Tests.csproj", paths);
		Assert.DoesNotContain(paths, static path => path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the structure of the allow-list: an owner and a reason per entry, no duplicates, a content hash on the vendored
	/// folders only, an end condition and a limit on the time-boxed entries only, and policy entries for the policy's own files.
	/// </summary>
	[Fact]
	public void AllowList_ShouldBeWellFormed()
	{
		// Arrange
		// Act
		IReadOnlyList<SourceViolation> violations = ProductNameRules.CheckList(ProductNameAllowList.Entries);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Malformed product-name allow-list entries", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the vendored folders are byte-identical to the recorded content: they hold third-party originals or data
	/// converted from them, and are never edited by hand, names included.
	/// </summary>
	/// <remarks>
	/// A re-sync or a regeneration of the folder changes the hash; the commit that does it updates the entry in
	/// <see cref="ProductNameAllowList"/> in the same change.
	/// </remarks>
	[Fact]
	public void VendoredFolders_ShouldMatchTheirRecordedContentHash()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<ProductNameAllowance> vendored = [.. ProductNameAllowList.Entries.Where(static entry => entry.Kind == AllowanceKind.Vendored)];

		// Act
		List<string> violations =
		[
			.. vendored
				.Select(entry => (Entry: entry, Actual: ProductNameRules.HashFolder(root, entry.Path[..^2].TrimEnd('/'))))
				.Where(static pair => !string.Equals(pair.Actual, pair.Entry.Sha256, StringComparison.Ordinal))
				.Select(static pair => $"{pair.Entry.Path}: expected {pair.Entry.Sha256}, found {pair.Actual ?? "no files"}; a vendored folder changes by a re-sync, or by a change that the folder lists")
		];

		// Assert
		Assert.NotEmpty(vendored);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Vendored folders changed", violations));
	}

	/// <summary>
	/// Control: names are found as whole words and as camel-case segments of identifiers, paths and prose.
	/// </summary>
	/// <param name="text">The text holding a banned name.</param>
	/// <param name="name">The banned name expected to be reported.</param>
	[Theory]
	[InlineData("EmbeddedNtcTemplateProvider", "ntc")]
	[InlineData("ntc-templates", "ntc")]
	[InlineData("NTC_TEMPLATES_VERSION", "ntc")]
	[InlineData("get_ntc_platform", "ntc")]
	[InlineData("GetNtcPlatform()", "ntc")]
	[InlineData("a scrapli-style device type", "scrapli")]
	[InlineData("Scrapli's send_command", "scrapli")]
	[InlineData("ScrapliStyleDeviceType", "scrapli")]
	[InlineData("NapalmGetter", "napalm")]
	[InlineData("NAPALM", "napalm")]
	[InlineData("pyATS testbed", "pyats")]
	[InlineData("from ncclient import manager", "ncclient")]
	[InlineData("ScrapliTransport, Nornir and Paramiko", "scrapli")]
	[InlineData("GenieParser", "genie")]
	[InlineData("Unicon dialogs", "unicon")]
	[InlineData("the ttp project", "ttp")]
	[InlineData("Oxidized model", "oxidized")]
	[InlineData("OxidizedVrpRule", "oxidized")]
	[InlineData("a rule of OXIDIZED", "oxidized")]
	[InlineData("NetconanPolicy", "netconan")]
	[InlineData("netconan-anonymize", "netconan")]
	[InlineData("Netconan's salt", "netconan")]
	[InlineData("RANCID", "rancid")]
	[InlineData("rancid-run", "rancid")]
	[InlineData("RancidConfigCollector", "rancid")]
	[InlineData("test/nettiller/Templates/TextExtract/NtcIndexTests.cs", "ntc")]
	public void Matcher_ShouldFindBannedNames(string text, string name)
	{
		// Arrange
		// Act
		IReadOnlyList<NameHit> hits = ProductNameMatcher.Find(text);

		// Assert
		Assert.Contains(hits, hit => hit.Name == name);
	}

	/// <summary>
	/// Control: ordinary words that merely contain a short banned name are not findings.
	/// </summary>
	/// <param name="text">A clean text.</param>
	[Theory]
	[InlineData("ClientCancellation")]
	[InlineData("NetTillerClientCancellationTests.cs")]
	[InlineData("HttpClient and https://example.org/index.html")]
	[InlineData("Unicode and UnicodeEncoding")]
	[InlineData("Genesis, general, generic")]
	[InlineData("oxidize, oxidizing, oxidation, deoxidized and oxidizer")]
	[InlineData("rancidity, Rancidity and rancidly")]
	[InlineData("Netcon, netconf, NetconfClient and netconfig")]
	[InlineData("Intact, fortune, mantra, ntpd and NTP")]
	[InlineData("TextFSM, NETCONF, RESTCONF, gNMI, SNMP, YANG, OpenConfig")]
	[InlineData("multi-vendor getter library, structured vendor parser, template platform")]
	public void Matcher_ShouldAcceptOrdinaryWords(string text)
	{
		// Arrange
		// Act
		IReadOnlyList<NameHit> hits = ProductNameMatcher.Find(text);

		// Assert
		Assert.Empty(hits);
	}

	/// <summary>
	/// Control: an unlisted file is reported with its path, its line and the rule, and a clean file is not.
	/// </summary>
	[Fact]
	public void Rule_ShouldNameFileLineAndRuleOfAnUnlistedOccurrence()
	{
		// Arrange
		ScannedFile dirty = new("src/nettiller/Core/Sessions/Sample.cs", "namespace X;\r\n\r\n// Behaves like napalm.\r\npublic sealed class Sample;\r\n");
		ScannedFile clean = new("src/nettiller/Core/Sessions/Clean.cs", "namespace X;\r\n// Ported from a CLI library.\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = ProductNameRules.Scan([dirty, clean], []);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal("src/nettiller/Core/Sessions/Sample.cs", violation.File);
		Assert.Equal(3, violation.Line);
		Assert.Equal(ProductNameRules.FILE_RULE, violation.Rule);
		Assert.Contains("src/nettiller/Core/Sessions/Sample.cs(3)", violation.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: each of the later banned names is reported in the text of a file and in a file name, so the scan of the tree
	/// refuses them like the first names on the list.
	/// </summary>
	/// <param name="name">The banned name, in lower case.</param>
	[Theory]
	[InlineData("oxidized")]
	[InlineData("netconan")]
	[InlineData("rancid")]
	public void Rule_ShouldFlagEachLaterBannedNameInTextAndInAFileName(string name)
	{
		// Arrange
		ScannedFile inText = new("src/nettiller/Core/Sessions/Sample.cs", $"namespace X;\r\n\r\n// Behaves like {name}.\r\n");
		ScannedFile inName = new($"test/nettiller/Core/{name}-fixture.txt", "clean\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = ProductNameRules.Scan([inText, inName], []);

		// Assert
		Assert.Contains(violations, violation => violation.File == inText.Path && violation.Line == 3 && violation.Detail.Contains($"'{name}'", StringComparison.Ordinal));
		Assert.Contains(violations, violation => violation.File == inName.Path && violation.Line == 0 && violation.Detail.Contains($"'{name}'", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: a banned name in a file name is reported even when the text is clean or binary.
	/// </summary>
	[Fact]
	public void Rule_ShouldFlagAProductNameInAFileName()
	{
		// Arrange
		ScannedFile file = new("test/nettiller/Core/NtcFixture.cs", "namespace X;\r\n");
		ScannedFile binary = new("test/nettiller/Core/napalm.bin", null);

		// Act
		IReadOnlyList<SourceViolation> violations = ProductNameRules.Scan([file, binary], []);

		// Assert
		Assert.Equal(2, violations.Count);
		Assert.All(violations, static violation => Assert.Equal(0, violation.Line));
	}

	/// <summary>
	/// Control: a listed file is tolerated up to its limit, fails when it grows, and an entry that no file needs any more
	/// fails, so the list shrinks with the code.
	/// </summary>
	[Fact]
	public void Rule_ShouldTolerateAListedFileUpToItsLimitAndFlagGrowthAndStaleEntries()
	{
		// Arrange
		ProductNameAllowance entry = new("test/Old/Sample.cs", AllowanceKind.TimeBoxed, "sample owner", "sample", "removed when the sample is rewritten", MaxHits: 2);
		ProductNameAllowance stale = new("test/Old/Gone.cs", AllowanceKind.TimeBoxed, "sample owner", "sample", "removed when the sample is rewritten", MaxHits: 1);
		ScannedFile within = new("test/Old/Sample.cs", "// scrapli\r\n// napalm\r\n");
		ScannedFile grown = new("test/Old/Sample.cs", "// scrapli\r\n// napalm\r\n// nornir\r\n");

		// Act
		IReadOnlyList<SourceViolation> forWithin = ProductNameRules.Scan([within], [entry]);
		IReadOnlyList<SourceViolation> forGrown = ProductNameRules.Scan([grown], [entry]);
		IReadOnlyList<SourceViolation> forStale = ProductNameRules.Scan([within], [entry, stale]);

		// Assert
		Assert.Empty(forWithin);
		Assert.NotEmpty(forGrown);
		Assert.All(forGrown, static violation => Assert.Contains("tolerates 2", violation.Detail, StringComparison.Ordinal));
		SourceViolation staleViolation = Assert.Single(forStale);
		Assert.Equal("test/Old/Gone.cs", staleViolation.File);
		Assert.Equal(ProductNameRules.LIST_RULE, staleViolation.Rule);
	}

	/// <summary>
	/// Control: an entry without a limit tolerates any number of occurrences in its file, a folder entry covers the files
	/// below it and no sibling folder, and an entry that lists its allowed names fails a file that names another product.
	/// </summary>
	[Fact]
	public void Rule_ShouldHonourUnlimitedAndFolderEntries()
	{
		// Arrange
		ProductNameAllowance folder = new("test/Data/**", AllowanceKind.DeviceData, "sample owner", "sample");
		ProductNameAllowance restricted = new("test/Origin/**", AllowanceKind.DeviceData, "sample owner", "sample", AllowedNames: ["ntc"]);
		ScannedFile covered = new("test/Data/Many.txt", "napalm scrapli nornir genie pyats unicon paramiko ncclient ntc ttp\r\n");
		ScannedFile sibling = new("test/DataOther/One.txt", "napalm\r\n");
		ScannedFile allowedName = new("test/Origin/Notice.txt", "# Converted from the ntc-templates project.\r\n");
		ScannedFile otherName = new("test/Origin/Mixed.txt", "# ntc-templates\r\n# napalm\r\n");

		// Act
		IReadOnlyList<SourceViolation> forCovered = ProductNameRules.Scan([covered], [folder]);
		IReadOnlyList<SourceViolation> forSibling = ProductNameRules.Scan([sibling], [folder]);
		IReadOnlyList<SourceViolation> forAllowedName = ProductNameRules.Scan([allowedName], [restricted]);
		IReadOnlyList<SourceViolation> forOtherName = ProductNameRules.Scan([otherName], [restricted]);

		// Assert
		Assert.Empty(forCovered);
		Assert.Contains(forSibling, static violation => violation.File == "test/DataOther/One.txt");
		Assert.Empty(forAllowedName);
		SourceViolation foreign = Assert.Single(forOtherName, static violation => violation.File == "test/Origin/Mixed.txt");
		Assert.Equal(2, foreign.Line);
		Assert.Contains("tolerates only ntc", foreign.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Control: a vendored folder is exempt from the name scan (its content hash is verified instead) and an entry for a
	/// folder that is gone fails.
	/// </summary>
	[Fact]
	public void Rule_ShouldSkipVendoredFoldersAndFlagAMissingOne()
	{
		// Arrange
		ProductNameAllowance vendored = new("src/Vendor/templates/**", AllowanceKind.Vendored, "sample owner", "sample", Sha256: new string('A', 64));
		ScannedFile inside = new("src/Vendor/templates/ntc_cisco_ios_show_version.textextract", "# scrapli napalm\r\n");

		// Act
		IReadOnlyList<SourceViolation> forPresent = ProductNameRules.Scan([inside], [vendored]);
		IReadOnlyList<SourceViolation> forMissing = ProductNameRules.Scan([], [vendored]);

		// Assert
		Assert.Empty(forPresent);
		Assert.Single(forMissing);
	}

	/// <summary>
	/// Control: a probe added to the real file set with the real allow-list is reported with its path and line, so the scan
	/// of the tree fails for a new occurrence and not only for the synthetic samples above.
	/// </summary>
	[Fact]
	public void Rule_ShouldFailForAProbeAddedToTheRealTree()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		ScannedFile probe = new(PROBE_PATH, "namespace X;\r\n\r\n// Behaves like napalm.\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = ProductNameRules.Scan([.. ReadScannedFiles(root), probe], ProductNameAllowList.Entries);

		// Assert
		Assert.Contains(violations, static violation => violation.File == PROBE_PATH && violation.Line == 3 && violation.Rule == ProductNameRules.FILE_RULE);
	}

	/// <summary>
	/// Control: the structure rules flag duplicate paths, a missing reason, a hash on a non-vendored entry, a vendored entry
	/// without a hash or without a folder path, a time-boxed entry without an end condition or without a limit, an end
	/// condition on an entry that is not time-boxed, an allowed name that is not a banned name, and a policy entry outside the
	/// architecture tests.
	/// </summary>
	[Fact]
	public void CheckList_ShouldFlagMalformedEntries()
	{
		// Arrange
		ProductNameAllowance good = new("test/Old/A.cs", AllowanceKind.TimeBoxed, "sample owner", "sample", "removed when the sample is rewritten", MaxHits: 1);
		ProductNameAllowance[] malformed =
		[
			good,
			good,
			new("test/Old/B.cs", AllowanceKind.TimeBoxed, "sample owner", string.Empty, "removed when the sample is rewritten", MaxHits: 1),
			new("test/Old/C.cs", AllowanceKind.TimeBoxed, "sample owner", "sample", "removed when the sample is rewritten", MaxHits: 1, Sha256: new string('A', 64)),
			new("test/Old/D.cs", AllowanceKind.TimeBoxed, "sample owner", "sample", MaxHits: 1),
			new("test/Old/E.cs", AllowanceKind.TimeBoxed, "sample owner", "sample", "removed when the sample is rewritten"),
			new("test/Old/F.cs", AllowanceKind.DeviceData, "sample owner", "sample", "removed when the sample is rewritten"),
			new("test/Old/Vendor/**", AllowanceKind.Vendored, "sample owner", "sample"),
			new("test/Old/Vendor.cs", AllowanceKind.Vendored, "sample owner", "sample", Sha256: new string('A', 64)),
			new("test/Old/Vendor2/**", AllowanceKind.Vendored, "sample owner", "sample", Sha256: "abc"),
			new("test/Old/G.cs", AllowanceKind.DeviceData, "sample owner", "sample", AllowedNames: ["Ntc"]),
			new("src/nettiller/Core/ProductNamePolicy.cs", AllowanceKind.Policy, "sample owner", "sample"),
		];
		ProductNameAllowance[] wellFormed =
		[
			good,
			new("test/Data/**", AllowanceKind.DeviceData, "sample owner", "sample", AllowedNames: ["ntc"]),
			new("test/Vendor/**", AllowanceKind.Vendored, "sample owner", "sample", Sha256: new string('A', 64)),
			new("test/architecture/ProductNamePolicy.cs", AllowanceKind.Policy, "sample owner", "sample"),
		];

		// Act
		IReadOnlyList<SourceViolation> forMalformed = ProductNameRules.CheckList(malformed);
		IReadOnlyList<SourceViolation> forWellFormed = ProductNameRules.CheckList(wellFormed);

		// Assert
		Assert.Contains(forMalformed, static violation => violation.Detail.Contains("listed more than once", StringComparison.Ordinal));
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/B.cs");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/C.cs");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/D.cs");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/E.cs");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/F.cs");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/Vendor/**");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/Vendor.cs");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/Vendor2/**");
		Assert.Contains(forMalformed, static violation => violation.File == "test/Old/G.cs");
		Assert.Contains(forMalformed, static violation => violation.File == "src/nettiller/Core/ProductNamePolicy.cs");
		Assert.Empty(forWellFormed);
	}

	/// <summary>
	/// Control: the content hash of a folder is stable between two calls, differs between folders, and is
	/// <see langword="null"/> for a folder without files.
	/// </summary>
	[Fact]
	public void HashFolder_ShouldBeStableAndDistinctPerFolder()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		const string FOLDER = "test/architecture";

		// Act
		string? first = ProductNameRules.HashFolder(root, FOLDER);
		string? again = ProductNameRules.HashFolder(root, FOLDER);
		string? other = ProductNameRules.HashFolder(root, "test/nettiller/Core");
		string? none = ProductNameRules.HashFolder(root, "test/architecture/NoSuchFolder");

		// Assert
		Assert.NotNull(first);
		Assert.Equal(first, again);
		Assert.NotEqual(first, other);
		Assert.Null(none);
	}

	private static IEnumerable<ScannedFile> ReadScannedFiles(string root)
	{
		List<ProductNameAllowance> vendored = [.. ProductNameAllowList.Entries.Where(static entry => entry.Kind == AllowanceKind.Vendored)];

		foreach (string tree in _scannedTrees)
		{
			foreach (string path in RepositoryFiles.Enumerate(root, tree))
			{
				yield return new ScannedFile(path, vendored.Exists(entry => entry.Covers(path)) ? null : RepositoryFiles.ReadText(root, path));
			}
		}
	}
}
