// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

public sealed partial class TemplateImportStateTests
{
	/// <summary>Header lines that are not valid state names (TX3011): spaces, other characters, reserved words of the engine.</summary>
	public static TheoryData<string> InvalidStateHeaders => new()
	{
		"Not A Name",
		"Bad-Name",
		"Name!",
		"a b",
		"a.b",
		"Start 2",
		"emit",
		"goto",
		"stop",
		"finish",
		"abort",
		"reset",
		"match",
		"field",
		"state",
		"then",
		"discard",
		"carry",
		"collect",
		"required",
		"key",
		"placeholder",
		"entry",
		"uses",
		"catalog",
		"type",
		"default",
	};

	/// <summary>Header lines that are valid state names, including a name that starts with a digit.</summary>
	public static TheoryData<string> ValidStateHeaders => new()
	{
		"Other",
		"80211n",
		"9",
		"Idle_2",
		"_x",
		"Done",
		"EMIT",
		"Emit",
		"Match",
		"Key",
		"S1",
		"a",
	};

	// ---------------------------------------------------------------- header names

	/// <summary>A header that is not a name of letters, digits and underscores, or is a reserved word of the engine, is TX3011 and opens an invalid block.</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[MemberData(nameof(InvalidStateHeaders))]
	public void Convert_InvalidStateHeader_IsTx3011(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", header, "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3011 6:1");
	}

	/// <summary>Trailing blanks are not part of the name: a valid name followed by blanks is a valid header, an invalid one stays invalid.</summary>
	/// <param name="header">The header line, with markers.</param>
	/// <param name="expectedState">The state line of the output, or <see langword="null"/> when the header is refused.</param>
	[Theory]
	[InlineData("Other<SP>", "state Other")]
	[InlineData("Other<TAB>", "state Other")]
	[InlineData("Other<SP><TAB><SP>", "state Other")]
	[InlineData("Not A Name<SP>", null)]
	public void Convert_StateHeaderWithTrailingBlanks_IsReadWithoutThem(string header, string? expectedState)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string legacy = Decode(Lines(VALUE_A, "", "Start", RULE_A, "", header, "  ^b"));

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		if (expectedState is null)
		{
			AssertFailed(result, "TX3011 6:1");
			return;
		}

		AssertConverted(result, Converted(FIELD_A, "", "state Start", MATCH_A, "", expectedState, "  match `b`"), "TX0206 8:7");
	}

	/// <summary>A valid header converts to a state of that name, with the rules under it; the names are case-sensitive and a digit may come first.</summary>
	/// <param name="name">The state name.</param>
	[Theory]
	[MemberData(nameof(ValidStateHeaders))]
	public void Convert_ValidStateHeader_IsKeptAsWritten(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} -> " + name, "", name, "  ^b");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "state Start", "  match `a {{A}}` then goto " + name, "", "state " + name, "  match `b`"), text);
	}

	/// <summary>A state name of exactly 64 characters is valid and one of 65 is not (E.TX3011.c), whatever name limit the options carry (the importer applies the fixed limit of 64).</summary>
	[Fact]
	public void Convert_StateNameOf64And65Characters_IsAcceptedAndRejected()
	{
		// Arrange
		string name64 = new('S', 64);
		string name65 = new('S', 65);

		// Act
		string accepted = ConvertText(Lines(VALUE_A, "", "Start", "  ^a ${A} -> " + name64, "", name64, "  ^b"));
		ImportResult rejected = ConvertLegacy(Lines(VALUE_A, "", "Start", RULE_A, "", name65, "  ^b"));

		// Assert
		Assert.Contains("state " + name64, SplitLines(accepted));
		AssertFailed(rejected, "TX3011 6:1");
	}

	/// <summary>Two headers with one name are TX3012 at the second; the names are compared case-sensitively, so two names that differ in case are two states.</summary>
	[Fact]
	public void Convert_DuplicateStateHeaders_AreTx3012ForTheSecondOnly()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "Other", "  ^b", "", "Other", "  ^c", "", "other", "  ^d", "", "Other", "  ^e");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3012 9:1", "TX3012 15:1");
	}

	/// <summary>A second EOF header is TX3012, and the rule under it is checked but not reported as outside a block.</summary>
	[Fact]
	public void Convert_DuplicateEofHeader_IsTx3012()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "EOF", "", "EOF");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3012 8:1");
	}

	// ---------------------------------------------------------------- the blank line between states

	/// <summary>A header that follows a rule line, a header or a comment-separated rule without a blank line is TX3010, and the name still decides what it opens.</summary>
	[Fact]
	public void Convert_HeaderWithoutBlankLine_IsTx3010AndOpensItsOwnBlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "Other", "  ^b ${A}", "# note", "Third", "  ^c");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3010 5:1", "TX3010 8:1");
	}

	/// <summary>A header that breaks the separation rule is read all the same: the rules under it are in place, and their own errors are reported.</summary>
	[Fact]
	public void Convert_HeaderWithoutBlankLine_KeepsItsRulesInPlaceAndChecksThem()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "Other", "  ^b ${Z}", "  ^c ${A} -> Recrod now");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3010 5:1", "TX3026 6:1", "TX3024 7:1");
	}

	/// <summary>A header that breaks the separation rule and is EOF opens the reserved block: a rule under it is TX3013.</summary>
	[Fact]
	public void Convert_EofHeaderWithoutBlankLine_IsTx3010AndOpensTheReservedBlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "EOF", "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3010 5:1", "TX3013 6:1");
	}

	/// <summary>A header with a name already declared and no blank line gives the one error TX3010: TX3012 is not reported, and the block it opens is invalid (no TX3020 for its rule).</summary>
	[Fact]
	public void Convert_DuplicateHeaderWithoutBlankLine_IsOnlyTx3010()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "Start", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3010 5:1");
	}

	/// <summary>The blank line between two states may hold blanks, and a comment line between a header and the previous rules does not count as the separation.</summary>
	[Fact]
	public void Convert_WhitespaceOnlyLineBetweenStates_IsABlankLine()
	{
		// Arrange
		string legacy = Decode(Lines(VALUE_A, "", "Start", RULE_A, "<SP><TAB>", "Other", "  ^b ${A}"));

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(FIELD_A, "", "state Start", MATCH_A, "", "state Other", "  match `b {{A}}`"), "TX0206 8:7");
	}

	/// <summary>A header that directly follows the Value lines, or only comments after them, needs no blank line: the Value lines are not a state (E.TX3010.e).</summary>
	[Fact]
	public void Convert_HeaderRightAfterTheValueLines_NeedsNoBlankLine()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "# a note", "Start", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(FIELD_A, "# a note", "state Start", MATCH_A));
	}

	/// <summary>A blank line ends the block of an invalid state as it ends any other: the rule after it is TX3020 (E.TX3011.b).</summary>
	[Fact]
	public void Convert_BlankLineInsideAnInvalidBlock_EndsIt()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "Bad Name", "  ^b ${Z}", "", "  ^c ${Y}", "  ^d");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3011 6:1", "TX3026 7:1", "TX3020 9:1", "TX3020 10:1");
	}
}
