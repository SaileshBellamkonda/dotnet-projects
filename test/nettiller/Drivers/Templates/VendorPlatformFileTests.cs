// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests of the reader of platform files: names and markers in the order of the file, comments and blank lines ignored, and a line that is not a platform line refused.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorPlatformFileTests
{
	// The grammar of the platform file, one row for each case, with the result that both readers give: the names in order, a trailing ! for a name that carries the marker no-templates, or REJECT for a file that is refused.
	// The same rows are in PlatformFileGrammarTests in the test project of the template bundle, which runs them through the reader that this project cannot link; a change in one reader that is not made in the other fails there.
	private static readonly GrammarRow[] _grammar =
	[
		new("EmptyFile", [], string.Empty),
		new("OnlyBlankAndCommentLines", [string.Empty, "   ", "# a", "\t# b"], string.Empty),
		new("OneName", ["acme_os"], "acme_os"),
		new("MarkedName", ["acme_os no-templates"], "acme_os!"),
		new("MarkerInUpperCase", ["acme_os NO-TEMPLATES"], "REJECT"),
		new("MarkerInMixedCase", ["acme_os No-Templates"], "REJECT"),
		new("WhiteSpaceAroundTheWords", ["  acme_os\t no-templates  "], "acme_os!"),
		new("CarriageReturnAtTheEnd", ["acme_os\r"], "acme_os"),
		new("CommentAfterTheName", ["acme_os # note"], "acme_os"),
		new("MarkerInsideAComment", ["acme_os # no-templates"], "acme_os"),
		new("CommentFromTheFirstColumn", ["#acme_os"], string.Empty),
		new("DuplicateNames", ["acme_os", "acme_os"], "acme_os,acme_os"),
		new("SameNameMarkedAndUnmarked", ["acme_os", "acme_os no-templates"], "acme_os,acme_os!"),
		new("UpperCaseNameKept", ["ACME_OS"], "ACME_OS"),
		new("OddCharactersInTheNameKept", ["acme-os.1"], "acme-os.1"),
		new("UnknownSecondWord", ["acme_os extra"], "REJECT"),
		new("ThirdWord", ["acme_os no-templates extra"], "REJECT"),
		new("OrderKept", ["zeta_os", "acme_os no-templates", "mid_os"], "zeta_os,acme_os!,mid_os"),
	];

	private sealed record GrammarRow(string Name, string[] Lines, string Expected);

	/// <summary>Gets the names of the grammar rows as theory data.</summary>
	public static TheoryData<string> GrammarRowNames => new(_grammar.Select(static row => row.Name));

	/// <summary>Verifies that the reader gives the result of a row of the grammar table: the names and markers in order, or a refusal.</summary>
	/// <param name="rowName">The name of the row.</param>
	[Theory]
	[MemberData(nameof(GrammarRowNames))]
	public void Parse_GivesTheResultOfTheGrammarRow(string rowName)
	{
		// Arrange
		GrammarRow row = Assert.Single(_grammar, candidate => string.Equals(candidate.Name, rowName, StringComparison.Ordinal));

		// Act
		string result;
		try
		{
			result = string.Join(',', VendorPlatformFile.Parse(row.Lines).Select(static platform => platform.Name + (platform.NoTemplates ? "!" : string.Empty)));
		}
		catch (FormatException)
		{
			result = "REJECT";
		}

		// Assert
		Assert.Equal(row.Expected, result);
	}

	/// <summary>Verifies that a file with a line that is not a platform line fails the read with a message that names the file and the line.</summary>
	[Fact]
	public void Read_AMalformedFile_ThrowsNamingTheFileAndTheLine()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string path = directory.WriteText("platforms.txt", "acme_os\nacme_ng wrong word\n");

		// Act
		FormatException error = Assert.Throws<FormatException>(() => VendorPlatformFile.Read(path));

		// Assert
		Assert.Equal("The platform file '" + path + "' is malformed: Not a platform line: 'acme_ng wrong word'.", error.Message);
	}

	/// <summary>Verifies that the reader returns the names in the order of the lines, marks the names that carry the marker, and skips comments, blank lines and white space around a name.</summary>
	[Fact]
	public void Parse_ReadsNamesInOrderWithMarkers_AndSkipsCommentsAndBlankLines()
	{
		// Arrange
		string[] lines = ["# the header", string.Empty, "acme_os", "acme_ng no-templates   # falls back to acme_os", "  zeta_os\t", "   # only a comment", "last_os no-templates\r"];

		// Act
		IReadOnlyList<ListedPlatform> platforms = VendorPlatformFile.Parse(lines);

		// Assert
		Assert.Equal([new ListedPlatform("acme_os", false), new ListedPlatform("acme_ng", true), new ListedPlatform("zeta_os", false), new ListedPlatform("last_os", true)], platforms);
	}

	/// <summary>Verifies that a comment in the middle of a line ends the line: a marker after the comment mark does not count.</summary>
	[Fact]
	public void Parse_AMarkerInsideAComment_IsNotAMarker()
	{
		// Act
		IReadOnlyList<ListedPlatform> platforms = VendorPlatformFile.Parse(["acme_os # no-templates"]);

		// Assert
		Assert.Equal([new ListedPlatform("acme_os", false)], platforms);
	}

	/// <summary>Verifies that a line with three words is refused and the message quotes the line.</summary>
	[Fact]
	public void Parse_ALineWithThreeWords_Throws()
	{
		// Act
		FormatException error = Assert.Throws<FormatException>(() => VendorPlatformFile.Parse(["acme_os no-templates extra"]));

		// Assert
		Assert.Equal("Not a platform line: 'acme_os no-templates extra'.", error.Message);
	}

	/// <summary>Verifies that a second word that is not the marker is refused.</summary>
	[Fact]
	public void Parse_ASecondWordThatIsNotTheMarker_Throws()
	{
		// Act
		FormatException error = Assert.Throws<FormatException>(() => VendorPlatformFile.Parse(["acme_os notemplates"]));

		// Assert
		Assert.Equal("Not a platform line: 'acme_os notemplates'.", error.Message);
	}

	/// <summary>Verifies that the reader reads the file at a path, line by line.</summary>
	[Fact]
	public void Read_AFile_ReturnsItsPlatforms()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string path = directory.WriteText("platforms.txt", "acme_os\nacme_ng no-templates\n");

		// Act
		IReadOnlyList<ListedPlatform> platforms = VendorPlatformFile.Read(path);

		// Assert
		Assert.Equal([new ListedPlatform("acme_os", false), new ListedPlatform("acme_ng", true)], platforms);
	}

	/// <summary>Verifies that a file that does not exist is an error that names the path.</summary>
	[Fact]
	public void Read_AFileThatDoesNotExist_Throws()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string path = Path.Combine(directory.FullPath, "absent.txt");

		// Act
		FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => VendorPlatformFile.Read(path));

		// Assert
		Assert.Equal(path, error.FileName);
	}

	/// <summary>Verifies that the file names and the marker are the literals that the bundle of the template engine uses.</summary>
	[Fact]
	public void Names_AreTheLiteralsOfTheBundle()
	{
		// Assert
		Assert.Equal("bundle-platforms.txt", VendorPlatformFile.FILE_NAME);
		Assert.Equal("no-templates", VendorPlatformFile.NO_TEMPLATES_MARKER);
	}
}
