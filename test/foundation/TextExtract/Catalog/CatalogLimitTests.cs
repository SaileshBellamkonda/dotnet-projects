// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Catalog;

/// <summary>
/// Tests of the limits of the catalog reader (sections 7.4 and 7.5): the size of the text (TX0001), the length of a pattern
/// (TX0302), the number of entries (TX2016), the number of names of an entry and their length (TX2012), each at its boundary and
/// with the default values.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogLimitTests
{
	private const string ENTRY_TEXT = "catalog 1\nentry `a` `b` uses t\n";

	/// <summary>The text is longer than <c>MaxCatalogChars</c>: TX0001 at 1:1 is the only diagnostic, and the message gives the length and the limit.</summary>
	[Fact]
	public void Parse_TextLongerThanTheLimit_ReportsTextTooLargeAlone()
	{
		// Act
		CatalogParseResult result = TemplateCatalog.Parse(ENTRY_TEXT, CatalogOptions.Default with { MaxCatalogChars = 20 });

		// Assert
		AssertRejected(result, "TX0001 1:1");
		Assert.Equal("The text has " + Inv(ENTRY_TEXT.Length) + " characters; the limit is 20.", result.Diagnostics[0].Message);
	}

	/// <summary>A text of exactly <c>MaxCatalogChars</c> characters is read; one character more is refused.</summary>
	[Fact]
	public void Parse_TextOfExactlyTheLimit_IsAcceptedAndOneMoreIsNot()
	{
		// Act
		CatalogParseResult atLimit = TemplateCatalog.Parse(ENTRY_TEXT, CatalogOptions.Default with { MaxCatalogChars = ENTRY_TEXT.Length });
		CatalogParseResult overLimit = TemplateCatalog.Parse(ENTRY_TEXT, CatalogOptions.Default with { MaxCatalogChars = ENTRY_TEXT.Length - 1 });

		// Assert
		Assert.True(atLimit.Succeeded, Describe(atLimit.Diagnostics));
		AssertRejected(overLimit, "TX0001 1:1");
	}

	/// <summary>The length counts a leading byte-order mark, which is otherwise ignored.</summary>
	[Fact]
	public void Parse_ByteOrderMark_CountsInTheSizeOfTheText()
	{
		// Arrange
		const string TEXT = "﻿catalog 1\n";

		// Act
		CatalogParseResult atLimit = TemplateCatalog.Parse(TEXT, CatalogOptions.Default with { MaxCatalogChars = TEXT.Length });
		CatalogParseResult overLimit = TemplateCatalog.Parse(TEXT, CatalogOptions.Default with { MaxCatalogChars = TEXT.Length - 1 });

		// Assert
		Assert.True(atLimit.Succeeded, Describe(atLimit.Diagnostics));
		AssertRejected(overLimit, "TX0001 1:1");
	}

	/// <summary>The size is checked before anything else: a text that is also invalid reports the size only.</summary>
	[Fact]
	public void Parse_TextTooLargeAndInvalid_ReportsOnlyTheSize()
	{
		// Act
		CatalogParseResult result = TemplateCatalog.Parse("entry\nentry `(`\n", CatalogOptions.Default with { MaxCatalogChars = 5 });

		// Assert
		AssertRejected(result, "TX0001 1:1");
	}

	/// <summary>The default limit on the text is 2,097,152 characters.</summary>
	[Fact]
	public void Parse_DefaultTextLimit_Is2097152Characters()
	{
		// Arrange
		string header = "catalog 1\n";
		string atLimit = header + new string('#', 2_097_152 - header.Length);
		string overLimit = atLimit + "#";

		// Act
		CatalogParseResult accepted = TemplateCatalog.Parse(atLimit);
		CatalogParseResult refused = TemplateCatalog.Parse(overLimit);

		// Assert
		Assert.Equal(2_097_152, atLimit.Length);
		Assert.True(accepted.Succeeded, Describe(accepted.Diagnostics));
		Assert.Empty(accepted.Catalog!.Entries);
		AssertRejected(refused, "TX0001 1:1");
		Assert.Equal("The text has 2097153 characters; the limit is 2097152.", refused.Diagnostics[0].Message);
	}

	/// <summary>A pattern longer than <c>MaxPatternChars</c> is TX0302 at its opening backtick, the platform pattern and the command pattern alike.</summary>
	[Fact]
	public void Parse_PatternLongerThanTheLimit_ReportsPatternTooLongAtItsBacktick()
	{
		// Arrange
		CatalogOptions options = CatalogOptions.Default with { MaxPatternChars = 5 };

		// Act
		CatalogParseResult platform = Parse("catalog 1\nentry `abcdef` `b` uses t", options);
		CatalogParseResult command = Parse("catalog 1\nentry `a` `abcdef` uses t", options);
		CatalogParseResult both = Parse("catalog 1\nentry `abcdef` `abcdef` uses t", options);

		// Assert
		AssertRejected(platform, "TX0302 2:7");
		AssertRejected(command, "TX0302 2:11");
		AssertRejected(both, "TX0302 2:7", "TX0302 2:16");
		Assert.Contains("6", platform.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.Contains("5", platform.Diagnostics[0].Message, StringComparison.Ordinal);
	}

	/// <summary>A pattern of exactly <c>MaxPatternChars</c> characters is accepted.</summary>
	[Fact]
	public void Parse_PatternOfExactlyTheLimit_IsAccepted()
	{
		// Act
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `abcde` `fghij` uses t", CatalogOptions.Default with { MaxPatternChars = 5 });

		// Assert
		Assert.Equal("abcde", catalog.Entries[0].PlatformPattern);
		Assert.Equal("fghij", catalog.Entries[0].CommandPattern);
	}

	/// <summary>The length of a pattern is that of its decoded text: a doubled backtick counts one.</summary>
	[Fact]
	public void Parse_DoubledBacktick_CountsOneCharacterAgainstThePatternLimit()
	{
		// Arrange
		CatalogOptions options = CatalogOptions.Default with { MaxPatternChars = 3 };

		// Act
		CatalogParseResult accepted = Parse("catalog 1\nentry `a``b` `c` uses t", options);
		CatalogParseResult refused = Parse("catalog 1\nentry `a``bc` `c` uses t", options);

		// Assert
		Assert.True(accepted.Succeeded, Describe(accepted.Diagnostics));
		AssertRejected(refused, "TX0302 2:7");
	}

	/// <summary>A pattern over the limit is not compiled, so an invalid one reports only its length; the other pattern is still checked.</summary>
	[Fact]
	public void Parse_LongInvalidPattern_ReportsItsLengthOnly()
	{
		// Arrange
		CatalogOptions options = CatalogOptions.Default with { MaxPatternChars = 5 };

		// Act
		CatalogParseResult longInvalid = Parse("catalog 1\nentry `(((((((` `b` uses t", options);
		CatalogParseResult mixed = Parse("catalog 1\nentry `abcdef` `(` uses t", options);

		// Assert
		AssertRejected(longInvalid, "TX0302 2:7");
		AssertRejected(mixed, "TX0302 2:7", "TX2013 2:16");
	}

	/// <summary>The default limit on a pattern is 4,096 characters.</summary>
	[Fact]
	public void Parse_DefaultPatternLimit_Is4096Characters()
	{
		// Arrange
		string atLimit = new('a', 4096);
		string overLimit = new('a', 4097);

		// Act
		CatalogParseResult accepted = Parse("catalog 1\nentry `" + atLimit + "` `b` uses t");
		CatalogParseResult refused = Parse("catalog 1\nentry `a` `" + overLimit + "` uses t");

		// Assert
		Assert.True(accepted.Succeeded, Describe(accepted.Diagnostics));
		AssertRejected(refused, "TX0302 2:11");
	}

	/// <summary>The default limit on entries is 20,000: that many are accepted, one more is TX2016 at its line.</summary>
	[Fact]
	public void Parse_DefaultEntryLimit_Is20000Entries()
	{
		// Act
		CatalogParseResult accepted = Parse(ManyEntries(20_000));
		CatalogParseResult refused = Parse(ManyEntries(20_001));

		// Assert
		Assert.True(accepted.Succeeded, Describe(accepted.Diagnostics));
		Assert.Equal(20_000, accepted.Catalog!.Entries.Count);
		Assert.Equal(20_001, accepted.Catalog.Entries[^1].Line);
		AssertRejected(refused, "TX2016 20002:1");
		Assert.Equal("More than 20000 entries are declared.", refused.Diagnostics[0].Message);
	}

	/// <summary>The number of names of an entry is limited to 16 and the length of a name to 128, whatever the options.</summary>
	[Fact]
	public void Parse_FixedBoundsOfAnEntry_DoNotDependOnTheOptions()
	{
		// Arrange
		CatalogOptions generous = CatalogOptions.Default with { MaxCatalogChars = int.MaxValue, MaxEntries = int.MaxValue, MaxPatternChars = int.MaxValue };
		string seventeen = string.Join(", ", Enumerable.Range(0, 17).Select(static i => "t" + Inv(i)));

		// Act
		CatalogParseResult names = Parse("catalog 1\nentry `a` `b` uses " + seventeen, generous);
		CatalogParseResult length = Parse("catalog 1\nentry `a` `b` uses " + new string('n', 129), generous);

		// Assert
		AssertRejected(names, "TX2012 2:1");
		AssertRejected(length, "TX2012 2:1");
	}
}
