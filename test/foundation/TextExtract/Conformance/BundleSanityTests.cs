// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Sanity tests of every converted bundle folder (section 4 of docs/dev/textextract/converter-spec.md): its layout (the templates, the catalog, <c>LICENSE</c> and
/// <c>NTC_TEMPLATES_VERSION</c>), the bytes of its files, the catalog (every template an entry names exists and every template is named by an entry), and the
/// engine's reading of every template without error and with the known diagnostic totals (section 3.8 of docs/dev/textextract/converter-spec.md). A bundle folder is the converted collection
/// trimmed to the platforms of its platform file, so the numbers are those of the kept part, not of the whole collection: the folder of the MikroTik package keeps 47 templates and 47
/// entries, the folder of the PaloAlto package 21 and 21, the folder of the Juniper package 21 and 21, the folder of the Fortinet package 20 and 20, the folder of the Huawei package 38 and 39, the folder of the Linux package 20 and 20, the folder of the Vyos package 3 and 3, the folder of the Arista package 47 and 47 and the folder of the Cisco package 332 and 326, which together are the 549 templates and 544 entries that the one bundle held before the folder of a vendor existed (the template engine holds none of them now). The numbers belong to a folder: a folder without a row in
/// <see cref="_layouts"/> fails every test, so a folder cannot join the bundles without its numbers being pinned.
/// </summary>
/// <param name="bundle">The converted bundles.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleSanityTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	private const string GIT_ATTRIBUTES = ".gitattributes";
	private const string LOCAL_TEMPLATES = "LOCAL_TEMPLATES";
	private const string PLATFORM_FILE = "bundle-platforms.txt";
	private const int MAX_LISTED_NAMES = 5;

	/// <summary>The pinned numbers of a bundle folder, found by the end of its path.</summary>
	private static readonly (string PathEnd, Layout Layout)[] _layouts =
	[
		("Drivers/MikroTik/templates", new Layout(47, 47, "v9.3.0\n", ["TX0310=8"], 0, 8, 8)),
		("Drivers/PaloAlto/templates", new Layout(21, 21, "v9.3.0\n", [], 0, 0, 0)),
		("Drivers/Juniper/templates", new Layout(21, 21, "v9.3.0\n", [], 0, 0, 0)),
		("Drivers/Fortinet/templates", new Layout(20, 20, "v9.3.0\n", ["TX0310=5"], 0, 5, 5)),
		("Drivers/Huawei/templates", new Layout(38, 39, "v9.3.0\n", ["TX0310=1"], 0, 1, 1)),
		("Drivers/Linux/templates", new Layout(20, 20, "v9.3.0\n", [], 0, 0, 0)),
		("Drivers/Vyos/templates", new Layout(3, 3, "v9.3.0\n", [], 0, 0, 0)),
		("Drivers/Arista/templates", new Layout(47, 47, "v9.3.0\n", ["TX0310=1"], 0, 1, 1)),
		("Drivers/Cisco/templates", new Layout(332, 326, "v9.3.0\n", ["TX0206=1", "TX0310=36"], 1, 36, 36)),
	];

	private static Layout LayoutOf(BundleFolder folder) => LayoutOf(folder.Directory, _layouts);

	/// <summary>Finds the pinned numbers of a bundle folder, by the end of its path.</summary>
	/// <param name="directory">The directory of the folder.</param>
	/// <param name="layouts">The rows: the end of a path, as folder names joined with slashes, and the numbers pinned for the folder.</param>
	/// <returns>The numbers of the first row whose path end is the end of <paramref name="directory"/>, on whole folder names.</returns>
	/// <exception cref="InvalidOperationException">No row fits the folder, so its numbers are not pinned.</exception>
	internal static Layout LayoutOf(string directory, IReadOnlyList<(string PathEnd, Layout Layout)> layouts)
	{
		ArgumentNullException.ThrowIfNull(directory);
		ArgumentNullException.ThrowIfNull(layouts);

		string path = directory.Replace('\\', '/');
		foreach ((string pathEnd, Layout layout) in layouts)
		{
			if (path.EndsWith("/" + pathEnd, StringComparison.Ordinal))
			{
				return layout;
			}
		}

		throw new InvalidOperationException("The bundle folder '" + directory + "' has no row in the pinned layouts of BundleSanityTests; add its numbers.");
	}

	private static string[] FileNames(BundleFolder folder)
	{
		return [.. Directory.GetFiles(folder.Directory).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
	}

	private static string[] TemplateNames(BundleFolder folder)
	{
		return
		[
			.. FileNames(folder)
				.Where(static name => name.EndsWith(ConformanceBundle.TEMPLATE_EXTENSION, StringComparison.Ordinal))
				.Select(static name => name[..^ConformanceBundle.TEMPLATE_EXTENSION.Length]),
		];
	}

	private static string Listed(IEnumerable<string> names)
	{
		string[] all = [.. names];
		return string.Join(", ", all.Take(MAX_LISTED_NAMES)) + (all.Length > MAX_LISTED_NAMES ? ", ... (" + Inv(all.Length) + " in all)" : string.Empty);
	}

	/// <summary>Section 4 of docs/dev/textextract/converter-spec.md: a bundle folder holds its templates, the catalog, LICENSE and the version file and no folder; the files that the repository adds are the storage guard <c>.gitattributes</c> and, in the folder of a vendor, its platform file and, where templates were changed by hand, their list <c>LOCAL_TEMPLATES</c>.</summary>
	[Fact]
	public void Directory_Layout_HoldsTheFilesOfTheConverterOutput()
	{
		foreach (BundleFolder folder in bundle.Folders)
		{
			// Arrange
			Layout expected = LayoutOf(folder);
			string[] names = FileNames(folder);

			// Act
			string[] templates = [.. names.Where(static name => name.EndsWith(ConformanceBundle.TEMPLATE_EXTENSION, StringComparison.Ordinal))];
			string[] others = [.. names.Where(static name => !name.EndsWith(ConformanceBundle.TEMPLATE_EXTENSION, StringComparison.Ordinal) && name is not (GIT_ATTRIBUTES or LOCAL_TEMPLATES))];

			// Assert
			Assert.Empty(Directory.GetDirectories(folder.Directory));
			Assert.Equal(expected.Templates, templates.Length);
			List<string> expectedOthers = ["LICENSE", "NTC_TEMPLATES_VERSION", PLATFORM_FILE, ConformanceBundle.CATALOG_FILE];
			Assert.Equal(expectedOthers, others);
			Assert.Equal(names.Length, templates.Length + others.Length + names.Count(static name => name is GIT_ATTRIBUTES or LOCAL_TEMPLATES));
		}
	}

	/// <summary>Section 4 of docs/dev/textextract/converter-spec.md: the version file holds the release tag and a line feed.</summary>
	[Fact]
	public void VersionFile_HoldsTheReleaseTagAndALineFeed()
	{
		foreach (BundleFolder folder in bundle.Folders)
		{
			// Arrange
			Layout expected = LayoutOf(folder);
			string path = Path.Combine(folder.Directory, "NTC_TEMPLATES_VERSION");

			// Act
			string text = Utf8Text.ReadAllText(path);

			// Assert
			Assert.Equal(expected.Version, text);
		}
	}

	/// <summary>Section 4 of docs/dev/textextract/converter-spec.md: the templates and the catalog are UTF-8 without a byte-order mark, with LF line ends and a final LF (the tests compare bytes, so a checkout must not convert them).</summary>
	[Fact]
	public void Files_TemplatesAndCatalog_AreUtf8WithoutBomWithLfLineEndsAndAFinalLf()
	{
		foreach (BundleFolder folder in bundle.Folders)
		{
			// Arrange
			Layout expected = LayoutOf(folder);
			string[] files = [.. FileNames(folder).Where(static name => name.EndsWith(ConformanceBundle.TEMPLATE_EXTENSION, StringComparison.Ordinal) || string.Equals(name, ConformanceBundle.CATALOG_FILE, StringComparison.Ordinal))];

			// Act
			List<string> offenders = [];
			foreach (string name in files)
			{
				byte[] bytes = File.ReadAllBytes(Path.Combine(folder.Directory, name));
				bool startsWithBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
				bool hasCarriageReturn = Array.IndexOf(bytes, (byte)'\r') >= 0;
				bool endsWithLineFeed = bytes.Length > 0 && bytes[^1] == (byte)'\n';
				bool validUtf8 = true;
				try
				{
					_ = Utf8Text.Decode(bytes);
				}
				catch (DecoderFallbackException)
				{
					validUtf8 = false;
				}

				if (startsWithBom || hasCarriageReturn || !endsWithLineFeed || !validUtf8)
				{
					offenders.Add(name);
				}
			}

			// Assert
			Assert.True(offenders.Count == 0, "Files with a byte-order mark, a carriage return, no final line feed or invalid UTF-8: " + Listed(offenders));
			Assert.Equal(expected.Templates + 1, files.Length);
		}
	}

	/// <summary>Section 4 of docs/dev/textextract/converter-spec.md: the catalog parses without any diagnostic and holds the pinned number of entries, in the fixture's own parse and in a fresh one.</summary>
	[Fact]
	public void Catalog_Parse_HasThePinnedNumberOfEntriesAndNoDiagnostics()
	{
		foreach (BundleFolder folder in bundle.Folders)
		{
			// Arrange
			Layout expected = LayoutOf(folder);
			string text = Utf8Text.ReadAllText(Path.Combine(folder.Directory, ConformanceBundle.CATALOG_FILE));

			// Act
			CatalogParseResult result = TemplateCatalog.Parse(text);

			// Assert
			Assert.True(result.Succeeded, "The catalog does not parse: " + string.Join("; ", result.Diagnostics));
			Assert.Empty(result.Diagnostics);
			Assert.NotNull(result.Catalog);
			Assert.Equal(expected.Entries, result.Catalog.Entries.Count);
			Assert.Equal(expected.Entries, folder.Catalog.Entries.Count);
		}
	}

	/// <summary>Section 4 of docs/dev/textextract/converter-spec.md: every template an entry names has a file in the bundle, and every template file is named by an entry (the converter does not write a template that no kept entry names).</summary>
	[Fact]
	public void Catalog_Entries_NameTemplatesThatExistAndNoFileIsUnreferenced()
	{
		foreach (BundleFolder folder in bundle.Folders)
		{
			// Arrange
			string[] files = TemplateNames(folder);
			HashSet<string> present = new(files, StringComparer.Ordinal);

			// Act
			SortedSet<string> referenced = new(StringComparer.Ordinal);
			List<string> missing = [];
			foreach (CatalogEntry entry in folder.Catalog.Entries)
			{
				foreach (string name in entry.TemplateNames)
				{
					referenced.Add(name);
					if (!present.Contains(name))
					{
						missing.Add(name + " (entry at line " + Inv(entry.Line) + ")");
					}
				}
			}

			string[] unreferenced = [.. files.Where(name => !referenced.Contains(name))];

			// Assert
			Assert.True(missing.Count == 0, "Entries name templates without a file: " + Listed(missing));
			Assert.True(unreferenced.Length == 0, "Template files that no entry names: " + Listed(unreferenced));
			Assert.Equal(files.Length, referenced.Count);
		}
	}

	/// <summary>
	/// Sections 3.8 and 4 of docs/dev/textextract/converter-spec.md: the engine reads every converted template without an error. The diagnostics of reading the converted text
	/// are those of the verification parse only: over the nine folders together TX0206 for 1 state (a warning, in the folder of Cisco) and TX0310 for 49 rules (information, 36 in the folder of Cisco, 6 in the folder of MikroTik,
	/// none in the folders of PaloAlto, Juniper, Linux and Vyos, 5 in the folder of Fortinet, 1 in the folder of Huawei and 1 in the folder of Arista), the sum of the backtracking rules of the 549 templates, which are the numbers that the one bundle had before the folder of a vendor existed. The converter's report for the whole collection counts more (9 warnings and 66 infos), because it also covers the templates of the platforms that
	/// the bundle does not keep and the diagnostics of the importer (TX3050 to TX3052), which cannot appear in the converted text.
	/// </summary>
	[Fact]
	public void Templates_ReadByTheEngine_HaveNoErrorAndTheKnownDiagnosticTotals()
	{
		foreach (BundleFolder folder in bundle.Folders)
		{
			// Arrange
			Layout expected = LayoutOf(folder);
			string[] names = TemplateNames(folder);

			// Act
			SortedDictionary<string, int> codes = new(StringComparer.Ordinal);
			List<string> failed = [];
			int warnings = 0;
			int infos = 0;
			int errors = 0;
			int backtracking = 0;
			foreach (string name in names)
			{
				TemplateParseResult result = folder.Library.GetTemplate(name);
				if (!result.Succeeded || result.Template is null)
				{
					failed.Add(name + ": " + string.Join("; ", result.Diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error)));
					continue;
				}

				backtracking += result.Template.BacktrackingRuleCount;
				foreach (Diagnostic diagnostic in result.Diagnostics)
				{
					codes[diagnostic.Code] = codes.GetValueOrDefault(diagnostic.Code) + 1;
					switch (diagnostic.Severity)
					{
						case DiagnosticSeverity.Warning:
							warnings++;
							break;
						case DiagnosticSeverity.Info:
							infos++;
							break;
						default:
							errors++;
							break;
					}
				}
			}

			// Assert
			Assert.True(failed.Count == 0, "Templates that do not read: " + Listed(failed));
			Assert.Equal(expected.Templates, names.Length);
			Assert.Equal(0, errors);
			Assert.Equal(expected.Codes, codes.Select(static pair => pair.Key + "=" + Inv(pair.Value)).ToArray());
			Assert.Equal(expected.Warnings, warnings);
			Assert.Equal(expected.Infos, infos);
			Assert.Equal(expected.Backtracking, backtracking);
		}
	}

	/// <summary>The numbers that a bundle folder is pinned to.</summary>
	/// <param name="Templates">The number of template files.</param>
	/// <param name="Entries">The number of catalog entries.</param>
	/// <param name="Version">The content of the version file.</param>
	/// <param name="Codes">The diagnostic codes of reading every template, with their counts, in ordinal order.</param>
	/// <param name="Warnings">The number of warnings.</param>
	/// <param name="Infos">The number of infos.</param>
	/// <param name="Backtracking">The sum of the backtracking rules.</param>
	internal sealed record Layout(int Templates, int Entries, string Version, string[] Codes, int Warnings, int Infos, int Backtracking);
}
