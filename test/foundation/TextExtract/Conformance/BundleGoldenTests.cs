// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Checks the golden file machinery on small texts: how the file is built from templates, how its sections are listed and how two files are compared, so that the report of a failed golden test names what changed
/// and stays short however much did.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleGoldenTests
{
	private const string SOURCE = "textextract 1\n\nfield A `x`\n\nstate Start\n  match `{{A}}`\n";

	// The report of a change is cut to at most six lines of 240 characters (and a marker line) on each of the two sides, so about 3,000 characters with the headings; the input of the test is fixed, so the bound cannot drift.
	private const int MAX_REPORT_CHARS = 4_000;

	private static string Golden(params ReadOnlySpan<(string Name, string Rules)> sections)
	{
		StringBuilder builder = new("# banner\n");
		foreach ((string name, string rules) in sections)
		{
			builder.Append("\ntemplate ").Append(name).Append("\n  result: succeeded\n  rules: ").Append(rules).Append("\n  diagnostics: 0\n");
		}

		return builder.ToString();
	}

	/// <summary>The file is a comment banner, a blank line and one section per template in the order given, separated by one blank line, with a final line feed and nothing after it.</summary>
	[Fact]
	public void Build_TwoTemplates_WritesTheBannerThenOneSectionEach()
	{
		// Arrange
		BundledTemplate[] templates = [new("first", SOURCE), new("second", SOURCE)];
		string dump = string.Join('\n', TemplateDump.Render(SOURCE).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => "  " + line));

		// Act
		string golden = BundleGolden.Build(templates);

		// Assert
		Assert.StartsWith("# ", golden, StringComparison.Ordinal);
		Assert.Contains(GoldenFile.UPDATE_VARIABLE + "=1", golden, StringComparison.Ordinal);
		Assert.EndsWith("\n\ntemplate first\n" + dump + "\n\ntemplate second\n" + dump + "\n", golden, StringComparison.Ordinal);
		Assert.DoesNotContain("\r", golden, StringComparison.Ordinal);
		Assert.Equal(["first", "second"], BundleGolden.Names(golden));
	}

	/// <summary>Without templates the file holds the banner only.</summary>
	[Fact]
	public void Build_NoTemplates_WritesOnlyTheBanner()
	{
		// Arrange & Act
		string golden = BundleGolden.Build([]);

		// Assert
		Assert.All(golden.TrimEnd('\n').Split('\n'), static line => Assert.True(line.Length == 0 || line.StartsWith('#'), "Not a comment: " + line));
		Assert.Empty(BundleGolden.Names(golden));
	}

	/// <summary>A name that is empty or holds a blank or a character outside printable ASCII could not stand in a section line, so it is refused.</summary>
	/// <param name="name">The template name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("two words")]
	[InlineData("tab\tname")]
	[InlineData("caf\u00E9")]
	public void Build_NameThatCannotStandInASectionLine_Throws(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		BundledTemplate[] templates = [new(name, SOURCE)];

		// Act & Assert
		Assert.Throws<ArgumentException>(() => BundleGolden.Build(templates));
	}

	/// <summary>The sections of a file are listed in the order they appear, and the comment lines are no section.</summary>
	[Fact]
	public void Names_File_ListsTheSectionsInOrder()
	{
		// Arrange
		string golden = Golden(("zeta", "1"), ("alpha", "2"));

		// Act
		IReadOnlyList<string> names = BundleGolden.Names(golden);

		// Assert
		Assert.Equal(["zeta", "alpha"], names);
	}

	/// <summary>The file of a template is named after its vendor, the part of the name before the first underscore, or after the whole name when there is no underscore.</summary>
	/// <param name="templateName">The name of the template.</param>
	/// <param name="expected">The expected file name.</param>
	[Theory]
	[InlineData("cisco_ios_show_version", "bundled-templates.cisco.golden.txt")]
	[InlineData("linux_arp", "bundled-templates.linux.golden.txt")]
	[InlineData("vyatta_vyos_show-interfaces", "bundled-templates.vyatta.golden.txt")]
	[InlineData("single", "bundled-templates.single.golden.txt")]
	[InlineData("mikrotik2-x_routeros_print", "bundled-templates.mikrotik2-x.golden.txt")]
	public void FileNameOf_TemplateName_IsTheFileOfItsVendor(string templateName, string expected)
	{
		// Arrange & Act
		string fileName = BundleGolden.FileNameOf(templateName);

		// Assert
		Assert.Equal(expected, fileName);
	}

	/// <summary>A vendor that is empty, or holds a character that is not a lower-case ASCII letter, a digit or a hyphen, could not stand in a file name on every file system, so it is refused.</summary>
	/// <param name="templateName">The name of the template.</param>
	[Theory]
	[InlineData("")]
	[InlineData("_leading_underscore")]
	[InlineData("Cisco_ios")]
	[InlineData("café_x")]
	[InlineData("two words_x")]
	[InlineData("a/b_x")]
	[InlineData("a.b_x")]
	public void FileNameOf_VendorThatCannotStandInAFileName_Throws(string templateName)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(templateName);

		// Act & Assert
		Assert.Throws<ArgumentException>(() => BundleGolden.FileNameOf(templateName));
	}

	/// <summary>The templates are grouped by vendor into one file each; the files come in ordinal order of the name and the templates of a file keep the order they were given in.</summary>
	[Fact]
	public void BuildFiles_TemplatesOfTwoVendors_GivesOneFileEachInOrderOfTheName()
	{
		// Arrange
		BundledTemplate[] templates = [new("b_one", SOURCE), new("a_one", SOURCE), new("b_two", SOURCE)];

		// Act
		IReadOnlyDictionary<string, string> files = BundleGolden.BuildFiles(templates);

		// Assert
		Assert.Equal(["bundled-templates.a.golden.txt", "bundled-templates.b.golden.txt"], files.Keys);
		Assert.Equal(["a_one"], BundleGolden.Names(files["bundled-templates.a.golden.txt"]));
		Assert.Equal(["b_one", "b_two"], BundleGolden.Names(files["bundled-templates.b.golden.txt"]));
		Assert.All(files.Values, static text => Assert.StartsWith("# ", text, StringComparison.Ordinal));
	}

	/// <summary>Without templates there is no file.</summary>
	[Fact]
	public void BuildFiles_NoTemplates_GivesNoFile()
	{
		// Arrange & Act
		IReadOnlyDictionary<string, string> files = BundleGolden.BuildFiles([]);

		// Assert
		Assert.Empty(files);
	}

	/// <summary>The sections of a set of files are listed file by file in ordinal order of the file names, whatever order the set was given in.</summary>
	[Fact]
	public void Names_Files_ListsTheSectionsFileByFileInOrderOfTheFileNames()
	{
		// Arrange
		Dictionary<string, string> files = new(StringComparer.Ordinal)
		{
			["b.golden.txt"] = Golden(("b_two", "1"), ("b_one", "2")),
			["a.golden.txt"] = Golden(("a_one", "3")),
		};

		// Act
		IReadOnlyList<string> names = BundleGolden.Names(files);

		// Assert
		Assert.Equal(["a_one", "b_two", "b_one"], names);
	}

	/// <summary>Two equal files have no difference.</summary>
	[Fact]
	public void Compare_EqualFiles_ReturnsNull()
	{
		// Arrange
		string golden = Golden(("a", "1"), ("b", "2"));

		// Act
		string? report = BundleGolden.Compare(golden, Golden(("a", "1"), ("b", "2")));

		// Assert
		Assert.Null(report);
	}

	/// <summary>One altered line is reported with the template, the position inside its section, the line of the golden file marked <c>-</c> and the line of the engine marked <c>+</c>, and how to regenerate.</summary>
	[Fact]
	public void Compare_OneAlteredLine_ReportsTheTemplateThePositionAndBothLines()
	{
		// Arrange
		string expected = Golden(("a", "1"), ("b", "2"), ("c", "3"));
		string actual = Golden(("a", "1"), ("b", "20"), ("c", "3"));

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("1 sections changed, 0 added, 0 removed", report, StringComparison.Ordinal);
		Assert.Contains("changed: b, first difference at line 3 of the section\n  -   rules: 2\n  +   rules: 20\n", report, StringComparison.Ordinal);
		Assert.DoesNotContain("changed: a", report, StringComparison.Ordinal);
		Assert.DoesNotContain("changed: c", report, StringComparison.Ordinal);
		Assert.Contains(GoldenFile.UPDATE_VARIABLE + "=1", report, StringComparison.Ordinal);
	}

	/// <summary>A template that is new to the engine's dump and one that is missing from it are listed by name.</summary>
	[Fact]
	public void Compare_AddedAndRemovedSections_AreListedByName()
	{
		// Arrange
		string expected = Golden(("a", "1"), ("gone", "2"));
		string actual = Golden(("a", "1"), ("new", "2"));

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("0 sections changed, 1 added, 1 removed", report, StringComparison.Ordinal);
		Assert.Contains("added: new\n", report, StringComparison.Ordinal);
		Assert.Contains("removed: gone\n", report, StringComparison.Ordinal);
	}

	/// <summary>However many sections changed, the report shows the first five and counts the rest.</summary>
	[Fact]
	public void Compare_ManyChangedSections_ShowsTheFirstFiveAndCountsTheRest()
	{
		// Arrange
		(string, string)[] before = [.. Enumerable.Range(1, 8).Select(static number => ("t" + Inv(number), "1"))];
		(string, string)[] after = [.. Enumerable.Range(1, 8).Select(static number => ("t" + Inv(number), "2"))];

		// Act
		string? report = BundleGolden.Compare(Golden(before), Golden(after));

		// Assert
		Assert.NotNull(report);
		Assert.Contains("8 sections changed, 0 added, 0 removed", report, StringComparison.Ordinal);
		Assert.Equal(5, report.Split('\n').Count(static line => line.StartsWith("changed: ", StringComparison.Ordinal)));
		Assert.Contains("... and 3 more changed sections.\n", report, StringComparison.Ordinal);
	}

	/// <summary>A change that spans many long lines is cut: the lines are shortened and only the first few of each side are shown.</summary>
	[Fact]
	public void Compare_LongAndNumerousLines_AreCut()
	{
		// Arrange
		string longLine = new('x', 1000);
		string expected = "template t\n" + string.Concat(Enumerable.Range(1, 10).Select(static number => "  old " + Inv(number) + "\n"));
		string actual = "template t\n" + string.Concat(Enumerable.Range(1, 10).Select(number => "  " + longLine + Inv(number) + "\n"));

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("  -   old 1\n", report, StringComparison.Ordinal);
		Assert.Contains("  - ... (4 more lines)\n", report, StringComparison.Ordinal);
		Assert.Contains("  + ... (4 more lines)\n", report, StringComparison.Ordinal);
		Assert.Contains("xxx...\n", report, StringComparison.Ordinal);
		Assert.True(report.Length < MAX_REPORT_CHARS, "The report is " + Inv(report.Length) + " characters long.");
	}

	/// <summary>The same sections in another order, or with other spacing between them, still differ, and the report says so instead of claiming no change.</summary>
	[Fact]
	public void Compare_SameSectionsInAnotherOrder_SaysOnlyTheOrderDiffers()
	{
		// Arrange
		string expected = Golden(("a", "1"), ("b", "2"));
		string actual = Golden(("b", "2"), ("a", "1"));

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("0 sections changed, 0 added, 0 removed", report, StringComparison.Ordinal);
		Assert.Contains("only the order of the sections, the spacing between them or the file they are in differs", report, StringComparison.Ordinal);
	}

	/// <summary>A change of the comment lines at the top is reported as a change of that part of the file.</summary>
	[Fact]
	public void Compare_ChangedBanner_NamesTheCommentLines()
	{
		// Arrange
		string expected = Golden(("a", "1"));
		string actual = expected.Replace("# banner", "# other banner", StringComparison.Ordinal);

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("changed: (the comment lines at the top), first difference at line 1 of the section\n", report, StringComparison.Ordinal);
	}

	/// <summary>Two sets of the same files with the same text have no difference.</summary>
	[Fact]
	public void Compare_EqualFileSets_ReturnsNull()
	{
		// Arrange
		Dictionary<string, string> expected = new(StringComparer.Ordinal) { ["a.golden.txt"] = Golden(("a_one", "1")), ["b.golden.txt"] = Golden(("b_one", "2")) };
		Dictionary<string, string> actual = new(StringComparer.Ordinal) { ["b.golden.txt"] = Golden(("b_one", "2")), ["a.golden.txt"] = Golden(("a_one", "1")) };

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.Null(report);
	}

	/// <summary>One altered line in the second of two files is reported once, over both files, with the template and both lines.</summary>
	[Fact]
	public void Compare_OneAlteredLineInTheSecondFile_NamesTheTemplateAndBothLines()
	{
		// Arrange
		Dictionary<string, string> expected = new(StringComparer.Ordinal) { ["a.golden.txt"] = Golden(("a_one", "1")), ["b.golden.txt"] = Golden(("b_one", "2"), ("b_two", "3")) };
		Dictionary<string, string> actual = new(StringComparer.Ordinal) { ["a.golden.txt"] = Golden(("a_one", "1")), ["b.golden.txt"] = Golden(("b_one", "2"), ("b_two", "30")) };

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("1 sections changed, 0 added, 0 removed", report, StringComparison.Ordinal);
		Assert.Contains("changed: b_two, first difference at line 3 of the section\n  -   rules: 3\n  +   rules: 30\n", report, StringComparison.Ordinal);
		Assert.DoesNotContain("changed: a_one", report, StringComparison.Ordinal);
		Assert.DoesNotContain("changed: b_one", report, StringComparison.Ordinal);
	}

	/// <summary>A golden file that the engine no longer gives, and a file that the engine gives but the golden set lacks, show up as removed and added sections, with the comment lines of the file named.</summary>
	[Fact]
	public void Compare_FileInOnlyOneSet_ListsItsSectionsAsAddedOrRemoved()
	{
		// Arrange
		Dictionary<string, string> expected = new(StringComparer.Ordinal) { ["a.golden.txt"] = Golden(("a_one", "1")), ["gone.golden.txt"] = Golden(("gone_one", "2")) };
		Dictionary<string, string> actual = new(StringComparer.Ordinal) { ["a.golden.txt"] = Golden(("a_one", "1")), ["new.golden.txt"] = Golden(("new_one", "3")) };

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("0 sections changed, 2 added, 2 removed", report, StringComparison.Ordinal);
		Assert.Contains("added: (the comment lines at the top of new.golden.txt), new_one\n", report, StringComparison.Ordinal);
		Assert.Contains("removed: (the comment lines at the top of gone.golden.txt), gone_one\n", report, StringComparison.Ordinal);
	}

	/// <summary>The same sections in other files still differ, and the report says that only the files they are in differ instead of claiming no change.</summary>
	[Fact]
	public void Compare_SectionInAnotherFile_SaysOnlyTheFileDiffers()
	{
		// Arrange
		Dictionary<string, string> expected = new(StringComparer.Ordinal) { ["a.golden.txt"] = Golden(("x_one", "1")), ["b.golden.txt"] = Golden() };
		Dictionary<string, string> actual = new(StringComparer.Ordinal) { ["a.golden.txt"] = Golden(), ["b.golden.txt"] = Golden(("x_one", "1")) };

		// Act
		string? report = BundleGolden.Compare(expected, actual);

		// Assert
		Assert.NotNull(report);
		Assert.Contains("0 sections changed, 0 added, 0 removed", report, StringComparison.Ordinal);
		Assert.Contains("or the file they are in differs", report, StringComparison.Ordinal);
	}
}
