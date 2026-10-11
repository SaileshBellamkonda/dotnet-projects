// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the format version of templates and catalogs (sections 2.2, 2.8, 6.2 and 6.4): the headers that the template reader
/// (versions 1 to 3) and the catalog reader (version 1) accept, the diagnostics for a missing header (TX0002, TX2010) and for a
/// version they do not read (TX0003, TX2011) with their code, name, severity, position and exact message, the versions that every
/// message names, what the reader does with the rest of a text whose version it refuses, and how it treats the words that
/// version 1 reserves.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FormatVersionTests
{
	private const string TEMPLATE_BODY = "field OK `y`\nstate S\n  match `{{OK}}`\n";

	private const string CATALOG_BODY = "entry `p` `c` uses t\n";

	private const string TEMPLATE_MISSING_HEADER_MESSAGE = "The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.";

	private const string CATALOG_MISSING_HEADER_MESSAGE = "The first directive must be 'catalog 1'.";

	/// <summary>Template texts that start with the version 1 header, each followed by the body of the base template.</summary>
	public static TheoryData<string> AcceptedTemplateHeaders => new()
	{
		"textextract 1\n",
		"textextract\t1\n",
		"  textextract \t 1  \n",
		"textextract 1 # the format version\n",
		"# a note\n\n   # another note\ntextextract 1\n",
		"\n\n\ttextextract 1\n",
	};

	/// <summary>Template texts that start with the version 2 header, written with the same whitespace and comments as the version 1 header.</summary>
	public static TheoryData<string> AcceptedVersion2TemplateHeaders => new()
	{
		"textextract 2\n",
		"textextract\t2\n",
		"  textextract \t 2  \n",
		"textextract 2 # the format version\n",
		"# a note\n\n   # another note\ntextextract 2\n",
		"\n\n\ttextextract 2\n",
	};

	/// <summary>Template texts that start with the version 3 header, written with the same whitespace and comments as the version 1 header.</summary>
	public static TheoryData<string> AcceptedVersion3TemplateHeaders => new()
	{
		"textextract 3\n",
		"textextract\t3\n",
		"  textextract \t 3  \n",
		"textextract 3 # the format version\n",
		"# a note\n\n   # another note\ntextextract 3\n",
		"\n\n\ttextextract 3\n",
	};

	/// <summary>Catalog texts that start with the version 1 header, each followed by one entry.</summary>
	public static TheoryData<string> AcceptedCatalogHeaders => new()
	{
		"catalog 1\n",
		"catalog\t1\n",
		"  catalog \t 1  \n",
		"catalog 1 # the format version\n",
		"# a note\n\n   # another note\ncatalog 1\n",
		"\n\n\tcatalog 1\n",
	};

	/// <summary>Template texts without a version 1 header, the diagnostics the engine reports in order, and the position of the TX0002 among them.</summary>
	public static TheoryData<string, string> TemplatesWithoutTheHeader => new()
	{
		{ TEMPLATE_BODY, "TX0002 1:1" },
		{ "# note\n\n  " + TEMPLATE_BODY, "TX0002 3:3" },
		{ "field OK `y`\ntextextract 1\nstate S\n  match `{{OK}}`\n", "TX0002 1:1" },
		{ string.Empty, "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
		{ "# a template that holds nothing but a comment\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
		{ "Textextract 1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "TEXTEXTRACT 1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "textextract1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "catalog 1\n" + TEMPLATE_BODY, "TX0002 1:1|TX0011 1:1" },
		{ "textextract = 1\n" + TEMPLATE_BODY, "TX0004 1:13|TX0002 2:1" },
	};

	/// <summary>Catalog texts without a version 1 header, and the diagnostics the engine reports in order.</summary>
	public static TheoryData<string, string> CatalogsWithoutTheHeader => new()
	{
		{ CATALOG_BODY, "TX2010 1:1" },
		{ "# note\n\n  " + CATALOG_BODY, "TX2010 3:3" },
		{ "entry `p` `c` uses t\ncatalog 1\n", "TX2010 1:1" },
		{ string.Empty, "TX2010 1:1" },
		{ "# a catalog that holds nothing but a comment\n", "TX2010 1:1" },
		{ "Catalog 1\n" + CATALOG_BODY, "TX0011 1:1|TX2010 1:1" },
		{ "catalog1\n" + CATALOG_BODY, "TX0011 1:1|TX2010 1:1" },
		{ "textextract 1\n" + CATALOG_BODY, "TX0011 1:1|TX2010 1:1" },
	};

	/// <summary>The words that the last row of section 2.3.8 of the TextExtract specification reserves for later versions and for the catalog language.</summary>
	public static TheoryData<string> ReservedForLaterVersions => new()
	{
		"type", "as", "include", "default", "import", "catalog", "entry", "uses",
	};

	/// <summary>The codes of the four messages and the names that <see cref="DiagnosticCodes.GetName(string)"/> returns for them.</summary>
	public static TheoryData<string, string> HeaderCodeNames => new()
	{
		{ "TX0002", "MissingHeader" },
		{ "TX0003", "UnsupportedVersion" },
		{ "TX2010", "CatalogMissingHeader" },
		{ "TX2011", "CatalogUnsupportedVersion" },
	};

	private static string UnsupportedVersionMessage(string shown) => "Format version '" + shown + "' is not supported; this engine reads versions 1 to 3.";

	private static string CatalogUnsupportedVersionMessage(string shown) => "Catalog format version '" + shown + "' is not supported; this engine reads version 1.";

	private static void AssertRejectedCatalog(CatalogParseResult result, params ReadOnlySpan<string> expected)
	{
		Assert.False(result.Succeeded);
		Assert.Null(result.Catalog);
		Assert.Equal(expected.ToArray(), result.Diagnostics.Select(Position).ToArray());
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity));
		Assert.All(result.Diagnostics, static diagnostic => Assert.Null(diagnostic.Source));
	}

	// ---------------------------------------------------------------- version 1 is accepted

	/// <summary>The version 1 header is accepted with any whitespace, a trailing comment, and comments and blank lines before it (section 2.2).</summary>
	/// <param name="header">The text before the body of the base template.</param>
	[Theory]
	[MemberData(nameof(AcceptedTemplateHeaders))]
	public void Parse_Version1Header_IsAccepted(string header)
	{
		// Arrange
		string source = header + TEMPLATE_BODY;

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK");
	}

	/// <summary>The version 2 header is accepted with any whitespace, a trailing comment, and comments and blank lines before it (section 2.8).</summary>
	/// <param name="header">The text before the body of the base template.</param>
	[Theory]
	[MemberData(nameof(AcceptedVersion2TemplateHeaders))]
	public void Parse_Version2Header_IsAccepted(string header)
	{
		// Arrange
		string source = header + TEMPLATE_BODY;

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK");
	}

	/// <summary>The version 3 header is accepted with any whitespace, a trailing comment, and comments and blank lines before it.</summary>
	/// <param name="header">The text before the body of the base template.</param>
	[Theory]
	[MemberData(nameof(AcceptedVersion3TemplateHeaders))]
	public void Parse_Version3Header_IsAccepted(string header)
	{
		// Arrange
		string source = header + TEMPLATE_BODY;

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK");
		Assert.Equal(3, template.FormatVersion);
	}

	/// <summary>The catalog header of version 1 is accepted in the same ways (section 8.7).</summary>
	/// <param name="header">The text before the entry.</param>
	[Theory]
	[MemberData(nameof(AcceptedCatalogHeaders))]
	public void Parse_CatalogVersion1Header_IsAccepted(string header)
	{
		// Arrange
		string source = header + CATALOG_BODY;

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.NotNull(result.Catalog);
		Assert.Single(result.Catalog.Entries);
	}

	// ---------------------------------------------------------------- TX0003: a template version the reader does not read

	/// <summary>
	/// Only the words <c>1</c>, <c>2</c> and <c>3</c> are the versions the reader accepts: a higher number, <c>0</c>, a number with a leading zero or a
	/// suffix, a word, a negative number and a literal (the literals <c>`2`</c> and <c>"2"</c> included) are each TX0003 at the version token,
	/// with the token as written in the message.
	/// </summary>
	/// <param name="header">The header line.</param>
	/// <param name="column">The column of the version token.</param>
	/// <param name="shown">The version as the message shows it.</param>
	[Theory]
	[InlineData("textextract 4", 13, "4")]
	[InlineData("textextract 0", 13, "0")]
	[InlineData("textextract 01", 13, "01")]
	[InlineData("textextract 02", 13, "02")]
	[InlineData("textextract 03", 13, "03")]
	[InlineData("textextract three", 13, "three")]
	[InlineData("textextract `3`", 13, "`3`")]
	[InlineData("textextract \"3\"", 13, "\"3\"")]
	[InlineData("textextract 10", 13, "10")]
	[InlineData("textextract 1a", 13, "1a")]
	[InlineData("textextract one", 13, "one")]
	[InlineData("textextract -1", 13, "-1")]
	[InlineData("textextract `1`", 13, "`1`")]
	[InlineData("textextract `2`", 13, "`2`")]
	[InlineData("textextract \"1\"", 13, "\"1\"")]
	[InlineData("textextract \"2\"", 13, "\"2\"")]
	[InlineData("textextract \t 4", 15, "4")]
	[InlineData("textextract 4 # next", 13, "4")]
	public void Parse_VersionTheReaderDoesNotAccept_ReportsTheExactDiagnosticAtTheVersionToken(string header, int column, string shown)
	{
		// Arrange
		string source = header + "\n" + TEMPLATE_BODY;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, column);
		Assert.Equal(UnsupportedVersionMessage(shown), result.Diagnostics[0].Message);
	}

	/// <summary>A header without a version is TX0003 at the first column after the keyword, with an empty version in the message.</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("textextract")]
	[InlineData("textextract   ")]
	[InlineData("textextract # no version")]
	public void Parse_HeaderWithoutAVersion_ReportsAnEmptyVersionRightAfterTheKeyword(string header)
	{
		// Arrange
		string source = header + "\n" + TEMPLATE_BODY;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, 12);
		Assert.Equal(UnsupportedVersionMessage(string.Empty), result.Diagnostics[0].Message);
	}

	/// <summary>The version in the message is cut to 64 characters followed by <c>...</c>, like every text taken from a template (section 6.1).</summary>
	[Fact]
	public void Parse_VersionLongerThan64Characters_IsCutInTheMessage()
	{
		// Arrange
		string source = "textextract " + new string('9', 100) + "\n" + TEMPLATE_BODY;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, 13);
		Assert.Equal(UnsupportedVersionMessage(new string('9', 64) + "..."), result.Diagnostics[0].Message);
	}

	/// <summary>A refused header does not stop the reading, but its diagnostic is the first of the list; a valid body adds no other.</summary>
	[Fact]
	public void Parse_HigherVersionWithAVersion1Body_ReportsOnlyTheVersion()
	{
		// Arrange
		string source = "textextract 4\n" + TEMPLATE_BODY;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:13");
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
	}

	/// <summary>
	/// The rest of a text of a higher version is read as version 1: a directive that version 1 does not know is reported after the
	/// version, so the version diagnostic stays the first one.
	/// </summary>
	[Fact]
	public void Parse_HigherVersionWithADirectiveOfALaterVersion_ReportsTheVersionFirst()
	{
		// Arrange
		string source = "textextract 4\ninclude common\n" + TEMPLATE_BODY;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:13", "TX0011 2:1");
		Assert.Equal(UnsupportedVersionMessage("4"), result.Diagnostics[0].Message);
		Assert.Equal("Unknown keyword 'include'.", result.Diagnostics[1].Message);
	}

	/// <summary>The line with a refused version still counts as the header, so a version 1 header after it is a second header (section 6.1.1).</summary>
	[Fact]
	public void Parse_HigherVersionFollowedByVersion1Header_ReportsTheSecondHeader()
	{
		// Arrange
		string source = "textextract 4\ntextextract 1\n" + TEMPLATE_BODY;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:13", "TX0009 2:1");
	}

	/// <summary>
	/// The message of TX0009 names the first header line as written: the keyword and its version token, whatever whitespace separates them and
	/// whatever the token is (a refused version, a literal, no version at all), the token cut to 64 characters (section 2.8).
	/// </summary>
	/// <param name="first">The first header line.</param>
	/// <param name="shown">The header as the message shows it.</param>
	[Theory]
	[InlineData("textextract 1", "textextract 1")]
	[InlineData("textextract 2", "textextract 2")]
	[InlineData("textextract \t 2", "textextract 2")]
	[InlineData("textextract 3", "textextract 3")]
	[InlineData("textextract 4", "textextract 4")]
	[InlineData("textextract `2`", "textextract `2`")]
	[InlineData("textextract", "textextract")]
	[InlineData("textextract # no version", "textextract")]
	public void Parse_SecondHeader_NamesTheFirstHeaderLineAsWritten(string first, string shown)
	{
		// Arrange
		string source = Lines(first, "textextract 2", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Diagnostic duplicate = Single(result, "TX0009");
		Assert.Equal(2, duplicate.Line);
		Assert.Equal(1, duplicate.Column);
		Assert.Equal("The header '" + shown + "' appears more than once.", duplicate.Message);
	}

	/// <summary>The version token in the message of TX0009 is cut to 64 characters followed by <c>...</c>, like every text taken from a template (section 6.1).</summary>
	[Fact]
	public void Parse_SecondHeaderAfterAVersionLongerThan64Characters_CutsTheVersionInTheMessage()
	{
		// Arrange
		string source = Lines("textextract " + new string('7', 100), "textextract 1", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal("The header 'textextract " + new string('7', 64) + "...' appears more than once.", Single(result, "TX0009").Message);
	}

	/// <summary>A host that asks for a template or nothing gets the first error as the message of the exception, with its code, severity and position, and the diagnostics with it.</summary>
	[Fact]
	public void ParseOrThrow_HigherVersion_ThrowsWithTheVersionMessage()
	{
		// Arrange
		string source = "textextract 4\n" + TEMPLATE_BODY;

		// Act
		TemplateException exception = Assert.Throws<TemplateException>(() => TextExtractTemplate.ParseOrThrow(source));

		// Assert
		Assert.Equal("TX0003 Error at 1:13: " + UnsupportedVersionMessage("4"), exception.Message);
		Diagnostic diagnostic = Assert.Single(exception.Diagnostics);
		Assert.Equal("TX0003", diagnostic.Code);
	}

	/// <summary>A diagnostic prints as its code, severity, position and message, which is how the version diagnostics reach a log.</summary>
	[Fact]
	public void Diagnostic_ToString_PrintsCodeSeverityPositionAndMessage()
	{
		// Arrange
		TemplateParseResult unsupported = TextExtractTemplate.Parse("textextract 4\n" + TEMPLATE_BODY);
		TemplateParseResult missing = TextExtractTemplate.Parse(TEMPLATE_BODY);
		CatalogParseResult catalogUnsupported = TemplateCatalog.Parse("catalog 2\n" + CATALOG_BODY);
		CatalogParseResult catalogMissing = TemplateCatalog.Parse(CATALOG_BODY);

		// Act
		string[] texts =
		[
			unsupported.Diagnostics[0].ToString(),
			missing.Diagnostics[0].ToString(),
			catalogUnsupported.Diagnostics[0].ToString(),
			catalogMissing.Diagnostics[0].ToString(),
		];

		// Assert
		Assert.Equal(
			[
				"TX0003 Error at 1:13: Format version '4' is not supported; this engine reads versions 1 to 3.",
				"TX0002 Error at 1:1: The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.",
				"TX2011 Error at 1:9: Catalog format version '2' is not supported; this engine reads version 1.",
				"TX2010 Error at 1:1: The first directive must be 'catalog 1'.",
			],
			texts);
	}

	// ---------------------------------------------------------------- TX0002: no header

	/// <summary>
	/// A template whose first directive is not a header of version 1, 2 or 3 is TX0002 at the first token of that line (at 1:1 when there is
	/// no directive), with the message that names the three headers; the diagnostics the engine reports around it are pinned as well.
	/// </summary>
	/// <param name="source">The template text.</param>
	/// <param name="expected">The diagnostics in order, separated by a vertical bar.</param>
	[Theory]
	[MemberData(nameof(TemplatesWithoutTheHeader))]
	public void Parse_NoHeaderAsTheFirstDirective_ReportsTheMissingHeader(string source, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected.Split('|'));
		Diagnostic header = Single(result, "TX0002");
		Assert.Equal(DiagnosticSeverity.Error, header.Severity);
		Assert.Equal(TEMPLATE_MISSING_HEADER_MESSAGE, header.Message);
	}

	/// <summary>
	/// The header of version 3 behaves like any accepted header: a directive of no version and a second header are the only
	/// diagnostics beside it, and the message for a line without a keyword names the same five directives.
	/// </summary>
	/// <param name="first">The first line.</param>
	/// <param name="second">The second line.</param>
	/// <param name="expected">The diagnostics in order, separated by a vertical bar.</param>
	/// <param name="message">The message of the last diagnostic.</param>
	[Theory]
	[InlineData("textextract 3", "include common", "TX0011 2:1", "Unknown keyword 'include'.")]
	[InlineData("textextract 3", "textextract 2", "TX0009 2:1", "The header 'textextract 3' appears more than once.")]
	[InlineData("textextract 3", "`x`", "TX0010 2:1", "A line must start with a keyword: textextract, field, at-end, state, match.")]
	public void Parse_LinesAfterTheHeaderOfVersion3_ReportTheirDiagnostics(string first, string second, string expected, string? message)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		string source = Lines(first, second, "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected.Split('|'));
		if (message is not null)
		{
			Assert.Equal(message, result.Diagnostics[^1].Message);
		}
	}

	/// <summary>A point after the 3 of the header drops the line, so the next directive is the first and is no header.</summary>
	[Fact]
	public void Parse_HeaderWithAPointAfterThree_ReportsThePointAndTheMissingHeader()
	{
		// Arrange
		string source = Lines("textextract 3.0", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 1:14", "TX0002 2:1");
	}

	// ---------------------------------------------------------------- reserved words

	/// <summary>A word reserved for later versions is not a keyword of version 1: at the start of a line it is an unknown keyword.</summary>
	/// <param name="word">The reserved word.</param>
	[Theory]
	[MemberData(nameof(ReservedForLaterVersions))]
	public void Parse_ReservedWordAtTheStartOfALine_IsAnUnknownKeyword(string word)
	{
		// Arrange
		string source = Lines("textextract 1", word + " x", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0011 2:1");
		Assert.Equal("Unknown keyword '" + word + "'.", result.Diagnostics[0].Message);
	}

	/// <summary>A word reserved for later versions is not an option of version 1: after a field pattern it is an unknown option.</summary>
	/// <param name="word">The reserved word.</param>
	[Theory]
	[MemberData(nameof(ReservedForLaterVersions))]
	public void Parse_ReservedWordAfterAFieldPattern_IsAnUnknownOption(string word)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y` " + word, "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0105 2:14");
		Assert.Equal("'" + word + "' is not a field option; the options are carry, backfill, collect, required, key and placeholder.", result.Diagnostics[0].Message);
	}

	// ---------------------------------------------------------------- TX2011 and TX2010: catalogs

	/// <summary>A catalog is refused for the same versions as a template, TX2011 at the version token, with the token as written in the message.</summary>
	/// <param name="header">The header line.</param>
	/// <param name="column">The column of the version token.</param>
	/// <param name="shown">The version as the message shows it.</param>
	[Theory]
	[InlineData("catalog 2", 9, "2")]
	[InlineData("catalog 3", 9, "3")]
	[InlineData("catalog 0", 9, "0")]
	[InlineData("catalog 01", 9, "01")]
	[InlineData("catalog 10", 9, "10")]
	[InlineData("catalog 1.0", 9, "1.0")]
	[InlineData("catalog 1a", 9, "1a")]
	[InlineData("catalog one", 9, "one")]
	[InlineData("catalog -1", 9, "-1")]
	[InlineData("catalog `1`", 9, "`1`")]
	[InlineData("catalog \"1\"", 9, "\"1\"")]
	[InlineData("catalog \t 2", 11, "2")]
	[InlineData("catalog 2 # next", 9, "2")]
	public void Parse_CatalogVersionOtherThanOne_ReportsTheExactDiagnosticAtTheVersionToken(string header, int column, string shown)
	{
		// Arrange
		string source = header + "\n" + CATALOG_BODY;

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		AssertRejectedCatalog(result, "TX2011 1:" + Inv(column));
		Assert.Equal(CatalogUnsupportedVersionMessage(shown), result.Diagnostics[0].Message);
	}

	/// <summary>A catalog header without a version is TX2011 at the first column after the keyword, with an empty version in the message.</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("catalog")]
	[InlineData("catalog   ")]
	[InlineData("catalog # no version")]
	public void Parse_CatalogHeaderWithoutAVersion_ReportsAnEmptyVersionRightAfterTheKeyword(string header)
	{
		// Arrange
		string source = header + "\n" + CATALOG_BODY;

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		AssertRejectedCatalog(result, "TX2011 1:8");
		Assert.Equal(CatalogUnsupportedVersionMessage(string.Empty), result.Diagnostics[0].Message);
	}

	/// <summary>The version of a catalog is cut to 64 characters followed by <c>...</c> in the message.</summary>
	[Fact]
	public void Parse_CatalogVersionLongerThan64Characters_IsCutInTheMessage()
	{
		// Arrange
		string source = "catalog " + new string('9', 100) + "\n" + CATALOG_BODY;

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		AssertRejectedCatalog(result, "TX2011 1:9");
		Assert.Equal(CatalogUnsupportedVersionMessage(new string('9', 64) + "..."), result.Diagnostics[0].Message);
	}

	/// <summary>A refused catalog header does not stop the reading; the entries of a version 1 body add no other diagnostic.</summary>
	[Fact]
	public void Parse_CatalogHigherVersionWithAVersion1Body_ReportsOnlyTheVersion()
	{
		// Arrange
		string source = "catalog 2\n" + CATALOG_BODY + "entry `q` `d` uses u\n";

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		AssertRejectedCatalog(result, "TX2011 1:9");
	}

	/// <summary>The rest of a catalog of a higher version is read as version 1, so a directive of a later version is reported after the version.</summary>
	[Fact]
	public void Parse_CatalogHigherVersionWithADirectiveOfALaterVersion_ReportsTheVersionFirst()
	{
		// Arrange
		string source = "catalog 2\ninclude common\n" + CATALOG_BODY;

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		AssertRejectedCatalog(result, "TX2011 1:9", "TX0011 2:1");
		Assert.Equal(CatalogUnsupportedVersionMessage("2"), result.Diagnostics[0].Message);
		Assert.Equal("Unknown keyword 'include'.", result.Diagnostics[1].Message);
	}

	/// <summary>
	/// A catalog whose first directive is not the version 1 header is TX2010 at the first token of that line, or at 1:1 when there is
	/// none; the diagnostics are sorted by position and then by code, so the unknown keyword of the first line (TX0011) comes first.
	/// </summary>
	/// <param name="source">The catalog text.</param>
	/// <param name="expected">The diagnostics in order, separated by a vertical bar.</param>
	[Theory]
	[MemberData(nameof(CatalogsWithoutTheHeader))]
	public void Parse_CatalogNoHeaderAsTheFirstDirective_ReportsTheMissingHeader(string source, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		AssertRejectedCatalog(result, expected.Split('|'));
		Diagnostic header = Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Code == "TX2010");
		Assert.Equal(CATALOG_MISSING_HEADER_MESSAGE, header.Message);
	}

	// ---------------------------------------------------------------- the version the messages name

	/// <summary>The four codes of the header diagnostics keep their names.</summary>
	/// <param name="code">The code.</param>
	/// <param name="name">The name of the code.</param>
	[Theory]
	[MemberData(nameof(HeaderCodeNames))]
	public void GetName_HeaderDiagnostic_ReturnsTheNameOfTheCatalogue(string code, string name)
	{
		// Act
		string? actual = DiagnosticCodes.GetName(code);

		// Assert
		Assert.Equal(name, actual);
	}

	/// <summary>
	/// The versions that the four messages name are the versions their readers accept. The template reader accepts 1 to 3 and says so in both
	/// messages (the range of TX0003, the three quoted headers of TX0002); the catalog reader accepts 1 and says so in both messages. Each
	/// reader refuses the number before its first version and the number after its last, because a version is counted from 1.
	/// </summary>
	[Fact]
	public void Messages_NameTheVersionTheReadersAccept()
	{
		// Arrange
		string templateMissing = Single(TextExtractTemplate.Parse(TEMPLATE_BODY), "TX0002").Message;
		string templateRefused = Single(TextExtractTemplate.Parse("textextract 4\n" + TEMPLATE_BODY), "TX0003").Message;
		string catalogMissing = Assert.Single(TemplateCatalog.Parse(CATALOG_BODY).Diagnostics).Message;
		string catalogRefused = Assert.Single(TemplateCatalog.Parse("catalog 2\n" + CATALOG_BODY).Diagnostics).Message;

		// Act
		int[] namedByTemplateMissing = [.. VersionsInHeaders().Matches(templateMissing).Select(static match => ParseVersion(match.Groups["version"].Value))];
		int[] namedByTemplateRefused = VersionsNamedByReads(templateRefused);
		int[] namedByCatalogMissing = [.. VersionsInHeaders().Matches(catalogMissing).Select(static match => ParseVersion(match.Groups["version"].Value))];
		int[] namedByCatalogRefused = VersionsNamedByReads(catalogRefused);
		int[] acceptedTemplates = [.. Enumerable.Range(0, 5).Where(static number => TextExtractTemplate.Parse("textextract " + Inv(number) + "\n" + TEMPLATE_BODY).Succeeded)];
		int[] acceptedCatalogs = [.. Enumerable.Range(0, 5).Where(static number => TemplateCatalog.Parse("catalog " + Inv(number) + "\n" + CATALOG_BODY).Succeeded)];

		// Assert
		Assert.Equal([1, 2, 3], acceptedTemplates);
		Assert.Equal(acceptedTemplates, namedByTemplateMissing);
		Assert.Equal(acceptedTemplates, namedByTemplateRefused);
		Assert.Equal([1], acceptedCatalogs);
		Assert.Equal(acceptedCatalogs, namedByCatalogMissing);
		Assert.Equal(acceptedCatalogs, namedByCatalogRefused);
		Assert.Equal("TX0003", Single(TextExtractTemplate.Parse("textextract " + Inv(acceptedTemplates[0] - 1) + "\n" + TEMPLATE_BODY), "TX0003").Code);
		Assert.Equal("TX0003", Single(TextExtractTemplate.Parse("textextract " + Inv(acceptedTemplates[^1] + 1) + "\n" + TEMPLATE_BODY), "TX0003").Code);
		Assert.Equal("TX2011", Assert.Single(TemplateCatalog.Parse("catalog " + Inv(acceptedCatalogs[0] - 1) + "\n" + CATALOG_BODY).Diagnostics).Code);
		Assert.Equal("TX2011", Assert.Single(TemplateCatalog.Parse("catalog " + Inv(acceptedCatalogs[^1] + 1) + "\n" + CATALOG_BODY).Diagnostics).Code);
	}

	private static int ParseVersion(string digits) => int.Parse(digits, CultureInfo.InvariantCulture);

	/// <summary>Expands the clause "reads version N." or "reads versions A to B." of a refusal message into the list of versions it names.</summary>
	private static int[] VersionsNamedByReads(string message)
	{
		Match range = VersionRangeInMessage().Match(message);
		if (range.Success)
		{
			int first = ParseVersion(range.Groups["first"].Value);
			int last = ParseVersion(range.Groups["last"].Value);
			return [.. Enumerable.Range(first, last - first + 1)];
		}

		Match single = SingleVersionInMessage().Match(message);
		Assert.True(single.Success, "The message names no version: " + message);
		return [ParseVersion(single.Groups["version"].Value)];
	}

	[GeneratedRegex(@"'(?:textextract|catalog) (?<version>\d+)'")]
	private static partial Regex VersionsInHeaders();

	[GeneratedRegex(@"reads versions (?<first>\d+) to (?<last>\d+)\.")]
	private static partial Regex VersionRangeInMessage();

	[GeneratedRegex(@"reads version (?<version>\d+)\.")]
	private static partial Regex SingleVersionInMessage();
}
