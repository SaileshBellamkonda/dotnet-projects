// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Tests of the core purity rule: the scan of the real <c>src/nettiller/Core</c> tree against the shrink-only allow-list and the
/// folder, package and grant budgets, and probes that prove each check fails on a seeded violation and stays quiet on the
/// allowed shapes.
/// </summary>
/// <remarks>
/// <para>
/// The repository tests judge the tracked tree, as every source-scan rule does. The probes feed synthetic files and synthetic
/// budgets to the same pure functions, so a check that stopped matching turns the suite red. Set the variable named by
/// <see cref="CorePurityRules.REPORT_VARIABLE"/> to a file path and run the report test to write the allow-list entries that
/// the current tree would need (see <see cref="CorePurityRules.RenderReport"/>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class CorePurityRuleTests
{
	/// <summary>
	/// The folder that the synthetic files claim to live in.
	/// </summary>
	private const string CORE = "src/nettiller/Core/";

	/// <summary>
	/// The fewest C# files that the scan of the real tree may find; the empty-root check covers emptiness, this floor only
	/// catches a scan that lost most of the folder.
	/// </summary>
	private const int MIN_CORE_FILES = 10;

	/// <summary>
	/// The name of the check that the findings of the protocol-word probe carry.
	/// </summary>
	private const string PROTOCOL_CHECK = CorePurityRules.RULE + " protocol";

	/// <summary>
	/// The start of the remover label of an entry for a vendor file that moves into the driver project of its vendor; only such
	/// an entry may hold a protocol word.
	/// </summary>
	private const string VENDOR_PROJECT_PREFIX = "NetTiller.Drivers.";

	/// <summary>
	/// The parsed C# files below the scan root, parsed once and shared by every repository test.
	/// </summary>
	private static readonly Lazy<IReadOnlyList<CSharpSourceFile>> _coreSources = new(static () => LoadCoreSources(ProjectReferenceGraph.Instance.RepositoryRoot));

	/// <summary>
	/// Verifies that the real core sources hold no vendor or protocol word beyond the allow-list, and that no entry is left
	/// over.
	/// </summary>
	[Fact]
	public void CoreSources_ShouldHoldNoVocabularyBeyondTheAllowList()
	{
		// Arrange
		IReadOnlyList<CSharpSourceFile> sources = _coreSources.Value;

		// Act
		List<SourceViolation> violations =
		[
			.. CorePurityRules.FindEmptyScanRoot([.. sources.Select(static source => source.RelativePath)]),
			.. CorePurityRules.Scan(sources, CorePurityAllowList.Entries),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Vendor or protocol names in the device core", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the allow-list has an entry for exactly the two files that keep vendor words for good, the built-in redaction rows and the redactor, so that a further entry fails even when it matches the words of its file,
	/// and a dropped one fails as well. The counts are not asserted here: <see cref="CoreSources_ShouldHoldNoVocabularyBeyondTheAllowList"/> holds each of them to its file.
	/// </summary>
	[Fact]
	public void AllowListEntries_ShouldCoverExactlyTheTwoPermanentFiles()
	{
		// Arrange
		string[] permanent =
		[
			"src/nettiller/Core/Configuration/BuiltInRedactionRules.cs",
			"src/nettiller/Core/Configuration/ConfigRedactor.cs",
		];

		// Act
		string[] listed = [.. CorePurityAllowList.Entries.Select(static entry => entry.Path).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(permanent, listed);
	}

	/// <summary>
	/// Verifies that the real core sources name no protocol anywhere except in a vendor file whose entry is labelled with the
	/// driver project that takes it, so that a protocol word cannot sit in a file that no vendor label covers; the excused ones
	/// are pinned by <see cref="CoreSources_ShouldHoldExactlyTheRecordedProtocolHitsInTheVendorFiles"/>.
	/// </summary>
	[Fact]
	public void CoreSources_ShouldNameNoProtocolOutsideTheVendorFilesThatMove()
	{
		// Arrange
		IReadOnlyList<CSharpSourceFile> sources = _coreSources.Value;

		// Act
		List<SourceViolation> violations = FindProtocolWordsOutsideVendorFiles(sources, CorePurityAllowList.Entries);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Protocol names in the device core", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the protocol words that the vendor files of the real core still hold equal the recorded hits (file below
	/// the core folder, word, count), so that a vendor entry cannot hide a protocol word behind its count of vendor words and a
	/// recorded word cannot spread. A row leaves the list with the word.
	/// </summary>
	[Fact]
	public void CoreSources_ShouldHoldExactlyTheRecordedProtocolHitsInTheVendorFiles()
	{
		// Arrange
		(string Path, string Word, int Count)[] recorded = [];

		// Act
		List<(string Path, string Word, int Count)> excused = FindExcusedProtocolHits(_coreSources.Value, CorePurityAllowList.Entries);

		// Assert
		Assert.True(
			recorded.SequenceEqual(excused),
			$"A row leaves the recorded list together with its protocol word when a vendor file is moved out of the core; any other row means a protocol word entered a vendor file. Recorded: [{DescribeProtocolHits(recorded)}]. Found: [{DescribeProtocolHits(excused)}].");
	}

	/// <summary>
	/// Verifies that the scan really sees the core folder and nothing outside it, so that a moved folder cannot make the rule
	/// pass on an empty set.
	/// </summary>
	[Fact]
	public void CoreScope_ShouldHoldTheCoreSourcesOnly()
	{
		// Arrange / Act
		string[] paths = [.. _coreSources.Value.Select(static source => source.RelativePath)];

		// Assert
		Assert.True(paths.Length >= MIN_CORE_FILES, $"The scan found only {paths.Length} source files.");
		Assert.Empty(CorePurityRules.FindEmptyScanRoot(paths));
		Assert.All(paths, static path => Assert.StartsWith(CorePurityRules.SCAN_ROOT + "/", path, StringComparison.Ordinal));
		Assert.DoesNotContain(paths, static path => path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the top-level and second-level folders of the core equal the recorded folders.
	/// </summary>
	[Fact]
	public void CoreFolders_ShouldEqualTheRecordedFolders()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<string> folders = CorePurityRules.FindFolders(RepositoryFiles.Enumerate(root, CorePurityRules.SCAN_ROOT));
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckFolders(folders, CorePurityAllowList.Folders);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Core folders that differ from the recorded set", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the package references of the core project equal the recorded packages.
	/// </summary>
	[Fact]
	public void CorePackages_ShouldEqualTheRecordedPackages()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckPackages(ReadDeclaredPackages(root), CorePurityAllowList.Packages);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Core packages that differ from the recorded set", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the grants of the core (project items and assembly attributes) equal the recorded grants.
	/// </summary>
	[Fact]
	public void CoreGrants_ShouldEqualTheRecordedGrants()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		IReadOnlyList<SourceViolation> violations = CorePurityRules.CheckGrants(ReadDeclaredGrants(root, _coreSources.Value), CorePurityAllowList.Grants);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Core InternalsVisibleTo grants that differ from the recorded set", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies the structure of the allow-list, the three budgets and the vocabulary: names, labels, reasons and no
	/// duplicates.
	/// </summary>
	[Fact]
	public void AllowListAndVocabulary_ShouldBeWellFormed()
	{
		// Arrange / Act
		List<SourceViolation> violations =
		[
			.. CorePurityRules.CheckVocabulary(),
			.. CorePurityRules.CheckList(CorePurityAllowList.Entries),
			.. CorePurityRules.CheckBudgetList("core-purity folders", CorePurityAllowList.Folders),
			.. CorePurityRules.CheckBudgetList("core-purity packages", CorePurityAllowList.Packages),
			.. CorePurityRules.CheckBudgetList("core-purity grants", CorePurityAllowList.Grants),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Malformed core purity allow-list or vocabulary", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Report mode. When the variable named by <see cref="CorePurityRules.REPORT_VARIABLE"/> holds a file path, writes the
	/// allow-list entries that the current tree needs, the hit totals and the budgets to that file; it asserts nothing about
	/// them, so the allow-list can be regenerated while the enforcing tests are red. Without the variable it does nothing.
	/// </summary>
	[Fact]
	public void CoreSources_WhenAReportIsRequested_ShouldWriteTheAllowListEntries()
	{
		// Arrange
		string? path = Environment.GetEnvironmentVariable(CorePurityRules.REPORT_VARIABLE);

		if (string.IsNullOrWhiteSpace(path))
		{
			return;
		}

		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<CSharpSourceFile> sources = _coreSources.Value;
		IReadOnlyList<string> folders = CorePurityRules.FindFolders(RepositoryFiles.Enumerate(root, CorePurityRules.SCAN_ROOT));

		// Act
		string report = CorePurityRules.RenderReport(sources, CorePurityAllowList.Entries, folders, ReadDeclaredPackages(root), ReadDeclaredGrants(root, sources));
		File.WriteAllText(path, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

		// Assert
		Assert.True(File.Exists(path));
	}

	/// <summary>
	/// The pinned vocabulary: every word and its class. A word is added or dropped here and in the rule in the same change.
	/// </summary>
	private static readonly (string Word, PurityWordClass Class)[] _pinnedWords =
	[
		("cisco", PurityWordClass.Vendor),
		("ios", PurityWordClass.Vendor),
		("xr", PurityWordClass.Vendor),
		("nxos", PurityWordClass.Vendor),
		("asa", PurityWordClass.Vendor),
		("arista", PurityWordClass.Vendor),
		("eos", PurityWordClass.Vendor),
		("juniper", PurityWordClass.Vendor),
		("junos", PurityWordClass.Vendor),
		("huawei", PurityWordClass.Vendor),
		("vrp", PurityWordClass.Vendor),
		("vrpv8", PurityWordClass.Vendor),
		("paloalto", PurityWordClass.Vendor),
		("panos", PurityWordClass.Vendor),
		("fortinet", PurityWordClass.Vendor),
		("forti", PurityWordClass.Vendor),
		("fortios", PurityWordClass.Vendor),
		("mikrotik", PurityWordClass.Vendor),
		("routeros", PurityWordClass.Vendor),
		("nokia", PurityWordClass.Vendor),
		("srl", PurityWordClass.Vendor),
		("linux", PurityWordClass.Vendor),
		("frr", PurityWordClass.Vendor),
		("vyos", PurityWordClass.Vendor),
		("vyatta", PurityWordClass.Vendor),
		("ssh", PurityWordClass.Protocol),
		("telnet", PurityWordClass.Protocol),
		("netconf", PurityWordClass.Protocol),
		("restconf", PurityWordClass.Protocol),
		("gnmi", PurityWordClass.Protocol),
		("gnoi", PurityWordClass.Protocol),
		("grpc", PurityWordClass.Protocol),
		("scp", PurityWordClass.Protocol),
		("sftp", PurityWordClass.Protocol),
	];

	private static CSharpSourceFile Source(string code, string name = "Sample.cs") => CSharpSourceFile.Parse(CORE + name, code);

	/// <summary>
	/// Finds every protocol word in the given files, except in a file whose entry is labelled with the driver project of a
	/// vendor (such a file leaves the core with its vendor).
	/// </summary>
	/// <param name="sources">The parsed files.</param>
	/// <param name="allowances">The allow-list that labels the vendor files.</param>
	/// <returns>One finding per protocol word that no vendor label excuses.</returns>
	private static List<SourceViolation> FindProtocolWordsOutsideVendorFiles(IReadOnlyList<CSharpSourceFile> sources, IReadOnlyList<PurityAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(allowances);

		Dictionary<string, PurityAllowance> entries = IndexByPath(allowances);
		List<SourceViolation> violations = [];

		foreach (CSharpSourceFile source in sources)
		{
			if (IsVendorFile(entries, source.RelativePath))
			{
				continue;
			}

			foreach (PurityHit hit in CorePurityRules.FindHits(source).Where(static hit => hit.Class == PurityWordClass.Protocol))
			{
				violations.Add(new SourceViolation(source.RelativePath, hit.Line, PROTOCOL_CHECK, $"the protocol word '{hit.Word}' is named here; only a vendor file whose allow-list entry is labelled with its driver project may name one"));
			}
		}

		return violations;
	}

	/// <summary>
	/// Counts the protocol words that the files excused by a vendor label still hold, so that a test can pin them: the count of
	/// the entry itself covers vendor and protocol words together and cannot tell a swapped word.
	/// </summary>
	/// <param name="sources">The parsed files.</param>
	/// <param name="allowances">The allow-list that labels the vendor files.</param>
	/// <returns>
	/// One row per file below the core folder and protocol word, with the number of hits, ordered by path and then by word; files
	/// without an excusing label and files without a protocol word contribute no row.
	/// </returns>
	private static List<(string Path, string Word, int Count)> FindExcusedProtocolHits(IReadOnlyList<CSharpSourceFile> sources, IReadOnlyList<PurityAllowance> allowances)
	{
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(allowances);

		Dictionary<string, PurityAllowance> entries = IndexByPath(allowances);
		List<(string Path, string Word, int Count)> excused = [];

		foreach (CSharpSourceFile source in sources.OrderBy(static source => source.RelativePath, StringComparer.Ordinal))
		{
			if (!IsVendorFile(entries, source.RelativePath))
			{
				continue;
			}

			IEnumerable<IGrouping<string, PurityHit>> words = CorePurityRules.FindHits(source)
				.Where(static hit => hit.Class == PurityWordClass.Protocol)
				.GroupBy(static hit => hit.Word, StringComparer.Ordinal)
				.OrderBy(static group => group.Key, StringComparer.Ordinal);

			foreach (IGrouping<string, PurityHit> word in words)
			{
				excused.Add((source.RelativePath[CORE.Length..], word.Key, word.Count()));
			}
		}

		return excused;
	}

	private static string DescribeProtocolHits(IEnumerable<(string Path, string Word, int Count)> hits) =>
		string.Join(", ", hits.Select(static hit => $"{hit.Path} {hit.Word} x{hit.Count.ToString(CultureInfo.InvariantCulture)}"));

	private static Dictionary<string, PurityAllowance> IndexByPath(IReadOnlyList<PurityAllowance> allowances)
	{
		Dictionary<string, PurityAllowance> entries = new(StringComparer.Ordinal);

		foreach (PurityAllowance allowance in allowances)
		{
			entries.TryAdd(allowance.Path, allowance);
		}

		return entries;
	}

	private static bool IsVendorFile(Dictionary<string, PurityAllowance> entries, string path) =>
		entries.TryGetValue(path, out PurityAllowance? entry) && entry.Remover.StartsWith(VENDOR_PROJECT_PREFIX, StringComparison.Ordinal);

	private static IReadOnlyList<CSharpSourceFile> LoadCoreSources(string root) =>
	[
		.. RepositoryFiles.Enumerate(root, CorePurityRules.SCAN_ROOT)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];

	private static ImmutableArray<string> ReadDeclaredPackages(string root) =>
		NetTillerStandaloneRules.LoadManifest(Path.Combine(root, CorePurityRules.PROJECT_FILE.Replace('/', Path.DirectorySeparatorChar))).PackageReferences;

	private static List<string> ReadDeclaredGrants(string root, IReadOnlyList<CSharpSourceFile> sources)
	{
		string projectFile = Path.Combine(root, CorePurityRules.PROJECT_FILE.Replace('/', Path.DirectorySeparatorChar));
		string buildFolder = Path.Combine(Path.GetDirectoryName(projectFile)!, "build");
		List<string> grants = [.. CorePurityRules.ReadGrants(XDocument.Load(projectFile))];

		if (Directory.Exists(buildFolder))
		{
			foreach (string file in Directory.EnumerateFiles(buildFolder, "*.props").Concat(Directory.EnumerateFiles(buildFolder, "*.targets")))
			{
				grants.AddRange(CorePurityRules.ReadGrants(XDocument.Load(file)));
			}
		}

		grants.AddRange(CorePurityRules.FindAssemblyGrants(sources));
		return grants;
	}
}
