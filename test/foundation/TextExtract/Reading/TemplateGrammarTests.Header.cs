// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class TemplateGrammarTests
{
	/// <summary>Texts that hold no complete template, each with the diagnostics of section 3.9 of the TextExtract specification, joined by a bar.</summary>
	public static TheoryData<string, string> IncompleteTemplates =>
		new()
		{
			{ string.Empty, "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "# a template that holds nothing but a comment\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "\n\n  \t\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "# one\n\n# two\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "textextract 1\n", "TX0109 1:1|TX0204 1:1" },
			{ "# comment\n\ntextextract 1\n# comment\n", "TX0109 1:1|TX0204 1:1" },
		};

	/// <summary>A text without a complete template reports the missing parts (sections 3.9 and 6.2).</summary>
	/// <param name="source">The text.</param>
	/// <param name="expected">The expected diagnostics, joined by a bar.</param>
	[Theory]
	[MemberData(nameof(IncompleteTemplates))]
	public void Parse_TextWithoutACompleteTemplate_ReportsWhatIsMissing(string source, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected.Split('|'));
	}

	/// <summary>The first directive must be the header; a header that comes later is still accepted (section 2.2 and E.TX0002.c).</summary>
	[Fact]
	public void Parse_HeaderAfterAnotherDirective_IsStillTheHeader()
	{
		// Arrange
		string source = Lines("field OK `y`", "textextract 1", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0002 1:1");
	}

	/// <summary>Only the headers of versions 1, 2 and 3 are accepted; any other version word is TX0003 at the version token (sections 2.2 and 2.8).</summary>
	/// <param name="header">The header line.</param>
	/// <param name="column">The column of the version token.</param>
	[Theory]
	[InlineData("textextract 4", 13)]
	[InlineData("textextract 0", 13)]
	[InlineData("textextract 01", 13)]
	[InlineData("textextract 10", 13)]
	[InlineData("textextract 1a", 13)]
	[InlineData("textextract one", 13)]
	[InlineData("textextract -1", 13)]
	[InlineData("textextract  \t 4", 16)]
	public void Parse_UnsupportedVersion_IsRejectedAtTheVersionToken(string header, int column)
	{
		// Arrange
		string source = Lines(header, "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, column);
	}

	/// <summary>A header with a bad version still counts as the header: a second header line is a duplicate (section 6.1.1).</summary>
	[Fact]
	public void Parse_SecondHeaderAfterABadVersion_IsADuplicate()
	{
		// Arrange
		string source = Lines("textextract 4", "textextract 1", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:13", "TX0009 2:1");
	}

	/// <summary>The missing version is reported at the first column after the keyword, also with trailing whitespace or a comment (section 6.2).</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("textextract")]
	[InlineData("textextract   ")]
	[InlineData("textextract\t")]
	[InlineData("textextract # no version")]
	public void Parse_MissingVersion_IsReportedRightAfterTheKeyword(string header)
	{
		// Arrange
		string source = Lines(header, "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:12");
	}

	/// <summary>Extra tokens after a complete header are TX0012 at the first extra token; the header still takes effect (section 6.2).</summary>
	[Fact]
	public void Parse_ExtraTokenAfterTheHeader_IsReportedAtTheToken()
	{
		// Arrange
		string source = Lines("textextract 1 extra", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0012 1:15");
	}

	/// <summary>A comment after the header is not an extra token (section 2.3.3).</summary>
	[Fact]
	public void Parse_CommentAfterTheHeader_IsNotAnExtraToken()
	{
		// Arrange
		string source = Lines("textextract 1#comment", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act & Assert
		AssertDiagnostics(TextExtractTemplate.Parse(source));
	}

	/// <summary>A <c>field</c> line after the first <c>state</c> line is TX0101 at the keyword; the rest of the template is read as usual (section 2.2).</summary>
	[Fact]
	public void Parse_FieldAfterTheFirstState_IsRejected()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto T", "state T", "  match `{{OK}}`", "field B `z`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0101 7:1");
	}
}
