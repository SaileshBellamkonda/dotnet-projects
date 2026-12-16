// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Catalog;

public sealed partial class CatalogDiagnosticTests
{
	/// <summary>E.TX0004.cat: a character outside the alphabet of names is a lexical error, at that character.</summary>
	[Fact]
	public void Parse_ETX0004cat_SlashInATemplateName_ReportsInvalidCharacter()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses bad/name");

		// Assert
		AssertSingle(result, "TX0004 2:23");
	}

	/// <summary>Other characters outside the alphabet are TX0004 too, at their column, and the line is dropped without any other diagnostic.</summary>
	/// <param name="line">The entry line.</param>
	/// <param name="diagnostic">The expected diagnostic.</param>
	[Theory]
	[InlineData("entry `a` `b` uses t = x", "TX0004 2:22")]
	[InlineData("entry `a` `b` uses a:b", "TX0004 2:21")]
	[InlineData("entry `a` `b` uses caf\u00e9", "TX0004 2:23")]
	public void Parse_CharacterOutsideTheAlphabet_ReportsAtTheCharacter(string line, string diagnostic)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(diagnostic);

		// Act
		CatalogParseResult result = Parse("catalog 1\n" + line);

		// Assert
		AssertSingle(result, diagnostic);
	}

	/// <summary>E.TX0009.cat: a second header line is reported at its keyword, and the message names the catalog header.</summary>
	[Fact]
	public void Parse_ETX0009cat_SecondHeader_ReportsDuplicateHeader()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\ncatalog 1\nentry `a` `b` uses t");

		// Assert
		AssertSingle(result, "TX0009 2:1", "The header 'catalog 1' appears more than once.");
	}

	/// <summary>A second header is reported whatever its version, and the first header stands.</summary>
	[Fact]
	public void Parse_SecondHeaderOfAnotherVersion_IsStillADuplicateHeader()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t\ncatalog 2");

		// Assert
		AssertSingle(result, "TX0009 3:1");
	}

	/// <summary>Extra tokens after the header are reported at the first of them.</summary>
	[Fact]
	public void Parse_ExtraTokensAfterTheHeader_ReportUnexpectedToken()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1 extra\nentry `a` `b` uses t");

		// Assert
		AssertSingle(result, "TX0012 1:11", "Unexpected 'extra'; the line should end here.");
	}

	/// <summary>A pattern in a control-character-free line that is not closed is TX0006 at its opening backtick; the line is dropped.</summary>
	[Fact]
	public void Parse_UnterminatedPattern_ReportsAtTheOpeningBacktick()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b uses t");

		// Assert
		AssertSingle(result, "TX0006 2:11");
	}

	/// <summary>A control character inside a pattern is TX0005 at that character.</summary>
	[Fact]
	public void Parse_ControlCharacterInAPattern_ReportsAtTheCharacter()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a\u0001` `b` uses t");

		// Assert
		AssertSingle(result, "TX0005 2:9");
	}

	/// <summary>A tab inside a pattern is allowed.</summary>
	[Fact]
	public void Parse_TabInAPattern_IsAccepted()
	{
		// Act
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `a\tb` `c` uses t");

		// Assert
		Assert.Equal("a\tb", catalog.Entries[0].PlatformPattern);
	}

	/// <summary>A string literal that is not closed is TX0007 at its opening quote.</summary>
	[Fact]
	public void Parse_UnterminatedString_ReportsAtTheOpeningQuote()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t \"abc");

		// Assert
		AssertSingle(result, "TX0007 2:22");
	}

	/// <summary>A line that starts with a pattern literal is TX0010 and names the keywords of a catalog, not those of a template.</summary>
	[Fact]
	public void Parse_LineStartingWithALiteral_ReportsExpectedKeyword()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\n`x`");

		// Assert
		AssertSingle(result, "TX0010 2:1");
		Assert.Contains("catalog", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.Contains("entry", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.DoesNotContain("textextract", result.Diagnostics[0].Message, StringComparison.Ordinal);
	}

	/// <summary>An unknown first word is TX0011, also a keyword of the template language, which a catalog does not have.</summary>
	/// <param name="line">The line.</param>
	/// <param name="word">The word the message names.</param>
	[Theory]
	[InlineData("feild a", "feild")]
	[InlineData("field A `x`", "field")]
	[InlineData("state S", "state")]
	[InlineData("match `x`", "match")]
	[InlineData("uses t", "uses")]
	public void Parse_UnknownKeyword_ReportsUnknownKeyword(string line, string word)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(word);

		// Act
		CatalogParseResult result = Parse("catalog 1\n" + line);

		// Assert
		AssertSingle(result, "TX0011 2:1", "Unknown keyword '" + word + "'.");
	}

	/// <summary>The diagnostics of a catalog are sorted by line and column, whichever check found them.</summary>
	[Fact]
	public void Parse_SeveralProblems_AreReportedInPositionOrder()
	{
		// Act
		CatalogParseResult result = Parse("catalog 2\nentry `(` `)` uses t\nentry `a`\n\tentry `b` `c` uses bad/name\nunknown");

		// Assert
		AssertRejected(result, "TX2011 1:9", "TX2013 2:7", "TX2013 2:11", "TX2012 3:1", "TX0004 4:24", "TX0011 5:1");
		int[] lines = [.. result.Diagnostics.Select(static diagnostic => diagnostic.Line)];
		Assert.Equal(lines.Order().ToArray(), lines);
	}

	/// <summary>A text that is not a catalog at all gives diagnostics and never an exception.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("`")]
	[InlineData("\"")]
	[InlineData("catalog 1\nentry `a` `b` uses \"x\"")]
	[InlineData("textextract 1\nfield A `x`\nstate S\n  match `{{A}}`")]
	[InlineData("catalog 1 catalog 1")]
	public void Parse_TextThatIsNotACatalog_GivesDiagnosticsWithoutThrowing(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(text);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Catalog);
		Assert.NotEmpty(result.Diagnostics);
	}

	/// <summary>The line and the column of a diagnostic of a catalog are 1-based, and the source is null.</summary>
	[Fact]
	public void Parse_Diagnostics_HaveOneBasedPositionsAndNoSource()
	{
		// Act
		CatalogParseResult result = Parse("catalog 2\nentry `(` `)` uses t\nentry `a`");

		// Assert
		Assert.NotEmpty(result.Diagnostics);
		Assert.All(
			result.Diagnostics,
			static diagnostic =>
			{
				Assert.True(diagnostic.Line >= 1);
				Assert.True(diagnostic.Column >= 1);
				Assert.Null(diagnostic.Source);
			});
	}
}
