// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class FormatVersionTests
{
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
}
