// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Collection;

/// <summary>
/// The converter on the real ntc-templates collection (section 4 of docs/dev/textextract/converter-spec.md). The collection comes from a checkout of the tag that the committed bundles were made from:
/// the environment variable <c>NTC_TEMPLATES_TESTS_DIR</c> names its <c>tests</c> folder, and the tests are skipped when it is not set. The checkout is copied into a
/// temporary staging directory (with the tag file the converter requires); the checkout itself is read, never written. The first test converts the whole collection without
/// a platform file: the report ends with the three closing lines of the specification (the two files the index does not reference and the summary), the exit code is 0, the output
/// holds 982 files (979 templates, the catalog, <c>LICENSE</c> and <c>NTC_TEMPLATES_VERSION</c>), every converted file starts with its change notice and ends with a line feed, and
/// the committed bundles, the template folders of the nine vendor packages (MikroTik, PaloAlto, Juniper, Fortinet, Huawei, Linux, Vyos, Arista and Cisco), are together the kept part of that output: the same templates (but those that a folder lists as changed by hand), licence and version file byte for byte, and the catalog entries of the platforms that the packages serve (the template engine holds no template and has no bundle of its own).
/// The second test converts the same collection with the platform file of the repository (<c>--platforms</c>): the platform lines of the shared platform file of the template engine and of the platform file of every vendor package, joined into one file because the converter takes one; the report says that 549 templates and 544 entries were kept, and the
/// output holds, file for file, what the nine folders commit: the templates (but those that a folder lists as changed by hand), the licence and the version file byte for byte, and the catalog entries (the catalogs are compared line by line, because the one catalog of the run is the union of the catalogs of the folders).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RealCollectionTests
{
	private const string PLATFORMS_FILE_KEY = "BundlePlatformsFile";

	private const string TESTS_VARIABLE = "NTC_TEMPLATES_TESTS_DIR";

	private const string VERSION_FILE = "NTC_TEMPLATES_VERSION";

	private const string SKIP_REASON = "The environment variable NTC_TEMPLATES_TESTS_DIR is not set; it names the tests folder of a checkout of ntc-templates v9.3.0.";

	private const string TEMPLATE_EXTENSION = ".textfsm";

	private const string BUNDLE_TEMPLATE_EXTENSION = ".textextract";

	private const string CATALOG_FILE = "index.textextract-catalog";

	private const string PLATFORM_FILE = "bundle-platforms.txt";

	private const string GIT_ATTRIBUTES = ".gitattributes";

	private const string LOCAL_TEMPLATES = "LOCAL_TEMPLATES";

	private const string TAG = "v9.3.0";

	private const int TEMPLATE_COUNT = 979;

	private const int BUNDLE_FILE_COUNT = 982;

	private const int COLLECTION_TIMEOUT_MINUTES = 10;

	private const int FILTERED_TEMPLATE_COUNT = 549;

	private const int FILTERED_ENTRY_COUNT = 544;

	private const string REMOVAL_CLAUSE_START = "; the entries of platforms not listed in ";

	private const string REMOVAL_CLAUSE_END = " were removed";

	/// <summary>The platform patterns of the entries that the bundles keep, the ones of the nine vendor folders together: the literal pattern text of the index, one per supported platform. The converter's own matching is not used to read them.</summary>
	private static readonly string[] _keptPatterns =
	[
		"arista_eos",
		"cisco_asa",
		"cisco_(asa|ftd)",
		"cisco_ios",
		"cisco_nxos",
		"cisco_xr",
		"fortinet",
		"huawei_vrp",
		"juniper_junos",
		"linux",
		".*vyos.*",
		"mikrotik_routeros",
		"paloalto_panos",
	];

	/// <summary>
	/// One conversion of the whole collection, then every assertion of the specification about the report and the bundle: the closing
	/// report lines, the exit code, the number of files, the notice and the final line feed of each converted file, the licence and
	/// the version file, and the order of the diagnostics in the report.
	/// </summary>
	[Fact]
	public void Run_RealCollection_WritesTheBundleAndEndsTheReportAsTheSpecificationSays()
	{
		// Arrange
		string? checkout = CheckoutDirectory();
		Assert.SkipUnless(checkout is not null, SKIP_REASON);
		using BundleWorkspace workspace = new();
		string collection = Stage(checkout!, Path.Combine(workspace.Root, "collection"));

		// Act
		ProbeResult result = workspace.RunWith(["convert", collection, workspace.Output], workspace.Root, TimeSpan.FromMinutes(COLLECTION_TIMEOUT_MINUTES));

		// Assert
		result.AssertExitCode(0);
		AssertReport(result, ClosingLines());
		TreeSnapshot snapshot = workspace.SnapshotOutput();
		AssertBundle(collection, snapshot);
		AssertCommittedBundlesAreTheKeptPartOf(snapshot);
	}

	/// <summary>
	/// One conversion of the whole collection with the platform file of the repository (the platform lines of every platform file of the repository in one file): the report shows the same diagnostics as the unfiltered run and the numbers kept and
	/// dropped, and the output directory is the committed bundle byte for byte, the same 552 files (549 templates, the catalog, <c>LICENSE</c> and the version file); the second
	/// line of the notice of the catalog says that the entries of the other platforms were removed and names the platform file.
	/// </summary>
	[Fact]
	public void Run_RealCollectionWithTheRepositoryPlatformFile_WritesTheCommittedBundleByteForByte()
	{
		// Arrange
		string? checkout = CheckoutDirectory();
		Assert.SkipUnless(checkout is not null, SKIP_REASON);
		using BundleWorkspace workspace = new();
		string collection = Stage(checkout!, Path.Combine(workspace.Root, "collection"));
		string platforms = WriteRepositoryPlatformsFile(workspace);

		// Act
		ProbeResult result = workspace.RunWith(["convert", collection, workspace.Output, "--platforms", platforms], workspace.Root, TimeSpan.FromMinutes(COLLECTION_TIMEOUT_MINUTES));

		// Assert
		result.AssertExitCode(0);
		AssertReport(
			result,
			[
				"aruba_aoscx_show_bgp_all_all-vrfs_summary.textfsm: not referenced by the index",
				"bogus_for_testing.textfsm: not referenced by the index",
				"kept 549 templates and 544 index entries; dropped 430 templates and 426 index entries.",
				"converted 979 templates and 970 index entries; 0 errors, 9 warnings, 66 infos.",
			]);
		TreeSnapshot snapshot = workspace.SnapshotOutput();
		AssertMatchesCommittedBundles(snapshot);
		Assert.Equal(FILTERED_TEMPLATE_COUNT, snapshot.Paths.Count(static path => path.EndsWith(BUNDLE_TEMPLATE_EXTENSION, StringComparison.Ordinal)));
		Assert.Equal(FILTERED_TEMPLATE_COUNT + 3, snapshot.Paths.Count);

		string[] catalog = [.. Texts.SplitLines(snapshot.TextOf(CATALOG_FILE))];
		Assert.Equal(FILTERED_ENTRY_COUNT, catalog.Count(IsEntryLine));
		Assert.Equal(
			"# Changed: converted to the TextExtract catalog syntax" + REMOVAL_CLAUSE_START + Path.GetFileName(platforms) + REMOVAL_CLAUSE_END + "; otherwise unmodified.",
			catalog[1]);
		Assert.Single(catalog, static line => line.Contains(REMOVAL_CLAUSE_START, StringComparison.Ordinal));
		for (int i = 1; i < catalog.Length; i++)
		{
			Assert.False(catalog[i].Length == 0 && catalog[i - 1].Length == 0, $"Line {i + 1} of the catalog is a second blank line in a row.");
		}

		Assert.NotEqual(0, catalog[^1].Length);
	}

	/// <summary>Gets the root of the ntc-templates checkout (the parent of its <c>tests</c> folder), or <see langword="null"/> when the variable is not set.</summary>
	private static string? CheckoutDirectory()
	{
		string? tests = Environment.GetEnvironmentVariable(TESTS_VARIABLE);
		if (string.IsNullOrWhiteSpace(tests))
		{
			return null;
		}

		string checkout = Path.GetFullPath(Path.Combine(tests, ".."));
		Assert.True(Directory.Exists(Path.Combine(checkout, "ntc_templates", "templates")), $"'{checkout}' is not a checkout of ntc-templates (no ntc_templates/templates).");
		return checkout;
	}

	/// <summary>Copies the templates, the index and the licence of the checkout into a staging directory and writes the tag file the converter requires.</summary>
	private static string Stage(string checkout, string staging)
	{
		string templates = Path.Combine(checkout, "ntc_templates", "templates");
		Directory.CreateDirectory(staging);
		foreach (string file in Directory.EnumerateFiles(templates, "*", SearchOption.TopDirectoryOnly))
		{
			File.Copy(file, Path.Combine(staging, Path.GetFileName(file)));
		}

		File.Copy(Path.Combine(checkout, "LICENSE"), Path.Combine(staging, "LICENSE"));
		File.WriteAllBytes(Path.Combine(staging, VERSION_FILE), Texts.Utf8().GetBytes(TAG + "\n"));
		return staging;
	}

	/// <summary>
	/// Writes the platform file of the repository for a conversion: the platform lines of the shared platform file of the template engine (the names that no vendor package serves) and of the platform file of every committed vendor folder, in one file because the converter takes
	/// one, named like each of them because the notice of the catalog names the platform file.
	/// </summary>
	private static string WriteRepositoryPlatformsFile(BundleWorkspace workspace)
	{
		string[] files = [CommittedPlatformsFile(), .. BundleFolders.Committed().Select(static folder => Path.Combine(folder, PLATFORM_FILE))];
		Assert.All(files, static file => Assert.True(File.Exists(file), $"The platform file '{file}' does not exist."));
		string[] lines = [.. files.SelectMany(static file => Texts.SplitLines(Texts.StrictUtf8(File.ReadAllBytes(file)))).Where(static line => line.Trim().Length > 0 && !line.TrimStart().StartsWith('#'))];
		string directory = Path.Combine(workspace.Root, "platforms");
		Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, PLATFORM_FILE);
		File.WriteAllBytes(path, Texts.Utf8().GetBytes(string.Join('\n', lines) + "\n"));
		return path;
	}

	private static string CommittedPlatformsFile()
	{
		string path = Metadata(PLATFORMS_FILE_KEY);
		Assert.True(File.Exists(path), $"The platform file '{path}' does not exist.");
		return path;
	}

	private static string Metadata(string key)
	{
		AssemblyMetadataAttribute? attribute = typeof(RealCollectionTests).Assembly
			.GetCustomAttributes<AssemblyMetadataAttribute>()
			.FirstOrDefault(candidate => candidate.Key == key);
		Assert.NotNull(attribute);
		Assert.False(string.IsNullOrEmpty(attribute.Value), $"The assembly metadata '{key}' is empty.");
		return RepositoryPaths.Rebase(typeof(RealCollectionTests).Assembly, attribute.Value);
	}

	/// <summary>
	/// The names of the files of a committed bundle folder that the converter writes: every file but the <c>.gitattributes</c>, the platform file and the list of the templates changed by hand, which the repository adds. Each folder holds nothing else.
	/// </summary>
	private static string[] CommittedNames(string committed)
	{
		Assert.True(Directory.Exists(committed), $"The committed bundle '{committed}' does not exist.");
		return [.. Directory.EnumerateFiles(committed, "*", SearchOption.TopDirectoryOnly).Select(Path.GetFileName).Select(static name => name!).Where(static name => name is not (GIT_ATTRIBUTES or PLATFORM_FILE or LOCAL_TEMPLATES)).Order(StringComparer.Ordinal)];
	}

	/// <summary>The templates of a committed folder that were changed by hand after the conversion, as its <c>LOCAL_TEMPLATES</c> lists them: their bytes are not the converter's.</summary>
	private static HashSet<string> ChangedByHand(string committed)
	{
		string list = Path.Combine(committed, LOCAL_TEMPLATES);
		return File.Exists(list)
			? new(File.ReadLines(list).Select(static line => line.Split('#')[0].Trim()).Where(static name => name.Length > 0), StringComparer.Ordinal)
			: new(StringComparer.Ordinal);
	}

	/// <summary>
	/// The written files are the files of the committed folders, byte for byte (the templates that a folder lists as changed by hand aside): the templates, the licence and the version file; the templates of the nine folders are the templates of the output and no template lies in two folders, and the catalogs of the folders together
	/// hold the entries of the written catalog (see <see cref="AssertCommittedCatalogs"/>).
	/// </summary>
	private static void AssertMatchesCommittedBundles(TreeSnapshot output)
	{
		HashSet<string> committedTemplates = new(StringComparer.Ordinal);
		foreach (string committed in BundleFolders.Committed())
		{
			string[] committedNames = CommittedNames(committed);
			HashSet<string> changed = ChangedByHand(committed);
			Assert.Equal(["LICENSE", VERSION_FILE, CATALOG_FILE], committedNames.Where(static name => !name.EndsWith(BUNDLE_TEMPLATE_EXTENSION, StringComparison.Ordinal)).ToArray());
			foreach (string name in committedNames.Where(static name => name != CATALOG_FILE))
			{
				Assert.Contains(name, output.Paths);
				Assert.True(changed.Contains(name) || File.ReadAllBytes(Path.Combine(committed, name)).AsSpan().SequenceEqual(output.BytesOf(name)), $"The converted '{name}' differs from the committed bundle '{committed}'.");
				if (name.EndsWith(BUNDLE_TEMPLATE_EXTENSION, StringComparison.Ordinal))
				{
					Assert.True(committedTemplates.Add(name), $"The template '{name}' lies in two committed bundles.");
				}
			}
		}

		string[] expectedNames = [.. committedTemplates.Append(CATALOG_FILE).Append("LICENSE").Append(VERSION_FILE).Order(StringComparer.Ordinal)];
		Assert.Equal(expectedNames, output.Paths.Order(StringComparer.Ordinal).ToArray());
		AssertCommittedCatalogs([.. Texts.SplitLines(output.TextOf(CATALOG_FILE)).Select(WithoutRemovalClause)]);
	}

	private static string[] ClosingLines() =>
	[
		"aruba_aoscx_show_bgp_all_all-vrfs_summary.textfsm: not referenced by the index",
		"bogus_for_testing.textfsm: not referenced by the index",
		"converted 979 templates and 970 index entries; 0 errors, 9 warnings, 66 infos.",
	];

	private static void AssertReport(ProbeResult result, string[] closing)
	{
		byte[] bytes = result.StandardOutputBytes;
		Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "Standard output starts with a byte-order mark.");
		Assert.DoesNotContain((byte)'\r', bytes);
		Assert.Equal((byte)'\n', bytes[^1]);

		IReadOnlyList<string> lines = result.ReportLines;
		Assert.True(lines.Count >= closing.Length, $"The report has fewer than {closing.Length} lines.");
		Assert.Equal(closing, lines.Skip(lines.Count - closing.Length).ToArray());

		// Item 1 of the report: every line before the closing lines is a diagnostic; their counts are those of the summary.
		string[] diagnostics = [.. lines.Take(lines.Count - closing.Length)];
		int errors = 0;
		int warnings = 0;
		int infos = 0;
		foreach (string line in diagnostics)
		{
			Match match = DiagnosticLine().Match(line);
			Assert.True(match.Success, $"Not a diagnostic line: '{line}'");
			switch (match.Groups["severity"].Value)
			{
				case "Error":
					errors++;
					break;
				case "Warning":
					warnings++;
					break;
				default:
					infos++;
					break;
			}
		}

		Assert.Equal((0, 9, 66), (errors, warnings, infos));

		// Files in ordinal order of the source name, the index last.
		string[] keys = [.. diagnostics.Select(static line => SourceKey(DiagnosticLine().Match(line).Groups["file"].Value))];
		string[] ordered = [.. keys.OrderBy(static key => key == "index" ? 1 : 0).ThenBy(static key => key, StringComparer.Ordinal)];
		Assert.Equal(ordered, keys);
	}

	private static void AssertBundle(string collection, TreeSnapshot output)
	{
		IReadOnlyList<string> paths = output.Paths;
		Assert.Equal(BUNDLE_FILE_COUNT, paths.Count);
		Assert.Equal(BUNDLE_FILE_COUNT, output.TopLevelFiles.Count);

		string[] templates = [.. paths.Where(static path => path.EndsWith(BUNDLE_TEMPLATE_EXTENSION, StringComparison.Ordinal))];
		Assert.Equal(TEMPLATE_COUNT, templates.Length);
		Assert.Contains("LICENSE", paths);
		Assert.Contains(VERSION_FILE, paths);
		Assert.Contains(CATALOG_FILE, paths);

		// The set of templates is the set of the .textfsm files of the collection, one for one.
		string[] sources = [.. Directory.EnumerateFiles(collection, "*" + TEMPLATE_EXTENSION, SearchOption.TopDirectoryOnly).Select(Path.GetFileName).Select(static name => name!)];
		Assert.Equal(TEMPLATE_COUNT, sources.Length);
		Assert.Equal(
			sources.Select(static name => name[..^TEMPLATE_EXTENSION.Length] + BUNDLE_TEMPLATE_EXTENSION).Order(StringComparer.Ordinal).ToArray(),
			templates);

		string tag = ReadTag(collection);
		Assert.Equal(TAG, tag);

		foreach (string template in templates)
		{
			string baseName = template[..^BUNDLE_TEMPLATE_EXTENSION.Length];
			byte[] bytes = output.BytesOf(template);
			string[] notice = SampleTexts.Notice(SampleTexts.DEFAULT_PREFIX + baseName + TEMPLATE_EXTENSION, tag, catalog: false);
			AssertWellFormed(template, bytes, notice);
		}

		AssertWellFormed(CATALOG_FILE, output.BytesOf(CATALOG_FILE), SampleTexts.Notice(SampleTexts.DEFAULT_PREFIX + "index", tag, catalog: true));
		Assert.Equal(File.ReadAllBytes(Path.Combine(collection, "LICENSE")), output.BytesOf("LICENSE"));
		Assert.Equal(Texts.Utf8().GetBytes(tag + "\n"), output.BytesOf(VERSION_FILE));
	}

	/// <summary>
	/// The committed bundles are the kept part of the unfiltered output. Every committed file but the catalog, the platform file and the templates changed by hand is the converted file byte for byte (the templates, the licence and the version file) and no template is in two folders, there are 549 templates
	/// in all, and the committed catalogs hold the comments of the converted catalog each and, together, the entries of the converted catalog whose platform pattern is one of the literal patterns of the platforms
	/// that the vendor packages serve (544 entries), each folder in the order of the converted catalog. The catalogs are compared without the clause of the notice that says that entries were removed, and without blank lines: the lines are compared, so the
	/// check does not use the converter's own matching.
	/// </summary>
	private static void AssertCommittedBundlesAreTheKeptPartOf(TreeSnapshot unfiltered)
	{
		HashSet<string> committedTemplates = new(StringComparer.Ordinal);
		foreach (string committed in BundleFolders.Committed())
		{
			string[] committedNames = CommittedNames(committed);
			HashSet<string> changed = ChangedByHand(committed);
			Assert.Equal(["LICENSE", VERSION_FILE, CATALOG_FILE], committedNames.Where(static name => !name.EndsWith(BUNDLE_TEMPLATE_EXTENSION, StringComparison.Ordinal)).ToArray());

			foreach (string name in committedNames.Where(static name => name != CATALOG_FILE))
			{
				Assert.Contains(name, unfiltered.Paths);
				Assert.True(changed.Contains(name) || File.ReadAllBytes(Path.Combine(committed, name)).AsSpan().SequenceEqual(unfiltered.BytesOf(name)), $"The converted '{name}' differs from the committed bundle '{committed}'.");
				if (name.EndsWith(BUNDLE_TEMPLATE_EXTENSION, StringComparison.Ordinal))
				{
					Assert.True(committedTemplates.Add(name), $"The template '{name}' lies in two committed bundles.");
				}
			}
		}

		Assert.Equal(FILTERED_TEMPLATE_COUNT, committedTemplates.Count);

		string[] converted = [.. Texts.SplitLines(unfiltered.TextOf(CATALOG_FILE))];
		AssertCommittedCatalogs([.. converted.Where(static line => !IsEntryLine(line) || _keptPatterns.Contains(PlatformPatternOf(line), StringComparer.Ordinal))]);
	}

	/// <summary>
	/// The catalogs of the committed folders against the lines that the one catalog of the whole repository holds (without the clause of the notice that says that entries were removed): each committed catalog holds the comment lines of that catalog, and its own entries
	/// in the order of the expected catalog, and all committed catalogs together hold the entries of the expected catalog, no more and no fewer.
	/// </summary>
	private static void AssertCommittedCatalogs(string[] expectedCatalog)
	{
		string[] expectedLines = [.. expectedCatalog.Where(static line => line.Length > 0)];
		string[] expectedComments = [.. expectedLines.Where(static line => !IsEntryLine(line))];
		string[] expectedEntries = [.. expectedLines.Where(IsEntryLine)];
		List<string> committedEntries = [];
		foreach (string committed in BundleFolders.Committed())
		{
			string[] committedLines = [.. Texts.SplitLines(Texts.StrictUtf8(File.ReadAllBytes(Path.Combine(committed, CATALOG_FILE)))).Select(WithoutRemovalClause).Where(static line => line.Length > 0)];
			string[] own = [.. committedLines.Where(IsEntryLine)];
			HashSet<string> ownSet = new(own, StringComparer.Ordinal);
			Assert.Equal(expectedComments, committedLines.Where(static line => !IsEntryLine(line)).ToArray());
			Assert.Equal(expectedEntries.Where(ownSet.Contains).ToArray(), own);
			committedEntries.AddRange(own);
		}

		Assert.Equal(FILTERED_ENTRY_COUNT, committedEntries.Count);
		Assert.Equal(expectedEntries.Order(StringComparer.Ordinal).ToArray(), committedEntries.Order(StringComparer.Ordinal).ToArray());
	}

	/// <summary>Cuts the clause that says that entries were removed out of a line of a notice; any other line is returned as it is.</summary>
	private static string WithoutRemovalClause(string line)
	{
		int start = line.IndexOf(REMOVAL_CLAUSE_START, StringComparison.Ordinal);
		if (start < 0)
		{
			return line;
		}

		int end = line.IndexOf(REMOVAL_CLAUSE_END, start, StringComparison.Ordinal);
		Assert.True(end > start, $"The line has no end of the clause: '{line}'");
		return line.Remove(start, end + REMOVAL_CLAUSE_END.Length - start);
	}

	private static bool IsEntryLine(string line) => line.StartsWith("entry `", StringComparison.Ordinal);

	private static string PlatformPatternOf(string entryLine)
	{
		const int START = 7;
		int end = entryLine.IndexOf('`', START);
		Assert.True(end > START, $"Not an entry line: '{entryLine}'");
		return entryLine[START..end];
	}

	private static void AssertWellFormed(string name, byte[] bytes, string[] notice)
	{
		Assert.False(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }), $"'{name}' starts with a byte-order mark.");
		Assert.DoesNotContain((byte)'\r', bytes);
		Assert.True(bytes.Length > 0 && bytes[^1] == (byte)'\n', $"'{name}' does not end with a line feed.");

		string text = Texts.StrictUtf8(bytes);
		string expectedStart = string.Join('\n', notice) + "\n\n";
		Assert.True(text.StartsWith(expectedStart, StringComparison.Ordinal), $"'{name}' does not start with its notice and a blank line.");
	}

	private static string ReadTag(string collection)
	{
		string text = Texts.StrictUtf8(File.ReadAllBytes(Path.Combine(collection, VERSION_FILE)));
		int end = text.IndexOfAny(['\r', '\n']);
		return (end < 0 ? text : text[..end]).Trim(' ', '\t');
	}

	/// <summary>Maps the label of a diagnostic line to the key of the source file it belongs to (the index sorts last).</summary>
	private static string SourceKey(string file)
	{
		if (file is "index" or CATALOG_FILE)
		{
			return "index";
		}

		return file.EndsWith(BUNDLE_TEMPLATE_EXTENSION, StringComparison.Ordinal)
			? file[..^BUNDLE_TEMPLATE_EXTENSION.Length] + TEMPLATE_EXTENSION
			: file;
	}

	[GeneratedRegex(@"^(?<file>.+?): TX\d{4} (?<severity>Error|Warning|Info)( at \d+:\d+)?: .+$")]
	private static partial Regex DiagnosticLine();
}
