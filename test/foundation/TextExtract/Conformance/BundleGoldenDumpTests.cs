// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Pins how the engine reads every template of the converted bundle, as format version 1 files. <see cref="TemplateDump"/> renders what the engine holds after reading a template (fields with their options, states, rules in
/// order, counts and diagnostics with code and position); the dump of every template the catalog uses is compared with the committed data files <c>Golden/bundled-templates.VENDOR.golden.txt</c>, one for each vendor
/// (see <see cref="BundleGolden"/>), and a difference fails the test with the templates and lines that changed.
/// </summary>
/// <remarks>
/// <para>
/// The templates are reached the way a consumer reaches them: through the catalog of the bundle and the source its library reads with (<see cref="BundledTemplates"/>), never by listing a folder. The curated fixtures resolve to
/// templates of the bundle through the same catalog, so the dump covers them; one test checks it.
/// </para>
/// <para>
/// To regenerate the data files deliberately, for example after the engine or a template was changed on purpose, set the environment variable <c>TEXTEXTRACT_GOLDEN_UPDATE</c> to <c>1</c> for one run of this class, for example
/// <c>TEXTEXTRACT_GOLDEN_UPDATE=1 dotnet test --project test/foundation/TextExtract/TextExtract.Tests.csproj -c Release --filter-class "*BundleGoldenDumpTests"</c>. The run writes the files (and deletes the file of a vendor that the
/// bundle no longer has) and then fails on purpose, so that a run with the variable set never counts as a check; review the diff of the files, unset the variable and run again. The variable is never set by the build or by CI.
/// </para>
/// </remarks>
/// <param name="bundle">The converted bundle.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleGoldenDumpTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	private const string HEADER_LINE = "textextract 1";

	/// <summary>The catalog lists templates, each once and in ordinal order, and each is a version 1 file (the header line is <c>textextract 1</c>). Which templates there are is pinned by the golden files, not by a number here.</summary>
	[Fact]
	public void Enumerate_Bundle_ListsEveryTemplateOfTheCatalogOnceAsAVersionOneFile()
	{
		// Arrange & Act
		IReadOnlyList<BundledTemplate> templates = BundledTemplates.Enumerate(bundle);

		// Assert
		string[] names = [.. templates.Select(static template => template.Name)];
		Assert.NotEmpty(names);
		Assert.Equal(names.Order(StringComparer.Ordinal), names);
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		string[] notVersionOne = [.. templates.Where(static template => !template.Text.Split('\n').Contains(HEADER_LINE)).Select(static template => template.Name)];
		Assert.True(notVersionOne.Length == 0, "Templates without the header line '" + HEADER_LINE + "': " + string.Join(", ", notVersionOne.Take(5)));
	}

	/// <summary>The dump of every template of the catalog equals the committed data files, one for each vendor; see the remarks of the class for how to regenerate them.</summary>
	[Fact]
	public void Dump_BundledTemplates_MatchTheGoldenFiles()
	{
		// Arrange
		IReadOnlyDictionary<string, string> actual = BundleGolden.BuildFiles(BundledTemplates.Enumerate(bundle));

		// Act
		string? difference = CompareWithGoldenFiles(actual);

		// Assert
		if (difference is not null)
		{
			Assert.Fail(difference);
		}
	}

	/// <summary>Every template that a curated fixture resolves to, through the catalog entry of its platform and command, has a section in the data files, so the curated templates are covered.</summary>
	[Fact]
	public void Dump_CuratedFixtureTemplates_HaveASectionInTheGoldenFiles()
	{
		// Arrange
		HashSet<string> sections = new(BundleGolden.Names(BundleGolden.ReadFiles()), StringComparer.Ordinal);

		// Act
		SortedSet<string> curated = new(StringComparer.Ordinal);
		List<string> unresolved = [];
		foreach (ConformanceFixture fixture in FixtureEnumerator.Enumerate(ConformanceLocations.CuratedFixturesDirectory))
		{
			LibraryLookup? lookup = bundle.Find(fixture.Platform, fixture.Command);
			if (lookup is null)
			{
				unresolved.Add(fixture.Id);
				continue;
			}

			curated.UnionWith(lookup.Entry.TemplateNames);
		}

		string[] missing = [.. curated.Where(name => !sections.Contains(name))];

		// Assert
		Assert.Empty(unresolved);
		Assert.NotEmpty(curated);
		Assert.True(missing.Length == 0, "Curated templates without a section in the data files: " + string.Join(", ", missing.Take(5)));
	}

	/// <summary>The comparison is not vacuous on the real data: one altered line of the first data file is reported with the template, the position in its section and both lines.</summary>
	[Fact]
	public void Compare_GoldenFileWithOneAlteredLine_NamesTheTemplateTheLineAndBothTexts()
	{
		// Arrange
		string golden = BundleGolden.ReadFiles().First().Value;
		string[] lines = golden.Split('\n');
		int index = Array.FindIndex(lines, static line => line.StartsWith("  rules: ", StringComparison.Ordinal));
		string original = lines[index];
		lines[index] = original + "9";
		string firstTemplate = BundleGolden.Names(golden)[0];

		// Act
		string? report = BundleGolden.Compare(golden, string.Join('\n', lines));

		// Assert
		Assert.NotNull(report);
		Assert.Contains("1 sections changed, 0 added, 0 removed", report, StringComparison.Ordinal);
		Assert.Contains("changed: " + firstTemplate + ", first difference at line 4 of the section", report, StringComparison.Ordinal);
		Assert.Contains("- " + original + "\n", report, StringComparison.Ordinal);
		Assert.Contains("+ " + original + "9\n", report, StringComparison.Ordinal);
	}

	/// <summary>
	/// Every golden data file is small enough for the scan of committed files, which does not read a file larger than 2 MiB. The size counted is the one with CRLF line ends, because a checkout converts the line ends
	/// of text files, so a file that fits here also fits there; a file that grows past it must be split further, or the scan would silently stop looking at it.
	/// </summary>
	[Fact]
	public void GoldenFiles_Folder_EachFileFitsTheScanOfCommittedFiles()
	{
		// Arrange
		const long maxScannedBytes = 2L * 1024 * 1024;
		IReadOnlyList<string> names = GoldenFile.FileNames("*.golden.txt");

		// Act
		string[] tooLarge = [.. names.Where(name =>
		{
			string text = GoldenFile.Read(name);
			return Encoding.UTF8.GetByteCount(text) + text.AsSpan().Count('\n') > maxScannedBytes;
		})];

		// Assert
		Assert.NotEmpty(names);
		Assert.True(tooLarge.Length == 0, "Golden files above 2 MiB with CRLF line ends, which the scan of committed files skips: " + string.Join(", ", tooLarge));
	}

	private static string? CompareWithGoldenFiles(IReadOnlyDictionary<string, string> actual)
	{
		string pattern = Path.Combine(GoldenFile.DirectoryPath(), BundleGolden.FILE_PATTERN);
		if (GoldenFile.IsUpdateRequested)
		{
			BundleGolden.WriteFiles(actual);
			return "The golden files " + pattern + " were regenerated because " + GoldenFile.UPDATE_VARIABLE + " is set. Review their diff, unset the variable and run the test again.";
		}

		IReadOnlyDictionary<string, string> expected = BundleGolden.ReadFiles();
		return expected.Count > 0
			? BundleGolden.Compare(expected, actual)
			: "There is no golden file " + pattern + ". Create them by running this test with " + GoldenFile.UPDATE_VARIABLE + "=1.";
	}
}
