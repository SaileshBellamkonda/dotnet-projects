// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the Value line (sections 3.1 and 3.3 of docs/dev/textextract/converter-spec.md, appendix A.2): its shape, its options, the regular expression and its first group,
/// the name rules, the order of the checks, the place of a Value line, and the whole-file check that a template declares values.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportValueTests
{
	/// <summary>Value lines whose shape is wrong (TX3003): no regular expression, no name, or too many words before it.</summary>
	public static TheoryData<string> MalformedValueLines => new()
	{
		"Value",
		"Value ",
		"Value\t",
		"Value A",
		"Value A B",
		"Value Required A",
		@"Value A(\S+)",
		@"Value Required A(\S+)",
		@"Value A B C (\S+)",
		@"Value Required, Key A (\S+)",
		@"Value Key Required A (\S+)",
		@"Value (\S+)",
		@"Value  (\S+)",
		@"Value A x(\S+)",
	};

	/// <summary>Option lists with an unknown or empty option (TX3004), wherever it stands, also next to a repeated one.</summary>
	public static TheoryData<string> UnknownOptionLists => new()
	{
		"Bogus",
		"Required,,Key",
		"Required,",
		",Required",
		",",
		"required",
		"Key,Bogus",
		"Bogus,Key",
		"Filldown,List,Nope",
		"Required,Required,Bogus",
		"Bogus,Bogus",
		"Key,Key,",
		"Filldown;List",
	};

	/// <summary>Option lists with a repeated option and no unknown one (TX3005).</summary>
	public static TheoryData<string> RepeatedOptionLists => new()
	{
		"Key,Key",
		"Required,Required",
		"Filldown,Required,Filldown",
		"List,List,List",
		"Fillup,Fillup",
		"Key,Required,Key",
	};

	/// <summary>Value lines whose regular expression is not a plain, balanced, closed first group (TX3006).</summary>
	public static TheoryData<string> InvalidValueRegexes => new()
	{
		@"Value A (\S+",
		@"Value A (\S+)x",
		@"Value A (?:\S+)",
		@"Value A (?=x)",
		@"Value A (?!x)",
		@"Value A (?<n>x)",
		@"Value A ((\S+)",
		@"Value A (\S+)(",
		@"Value A (\S+)(x",
		@"Value A (a\)",
		@"Value A ([)]",
		@"Value A (\S+) b",
		@"Value A ([]",
	};

	/// <summary>Value names that are not valid field names (TX3008): bad characters, a leading digit, reserved words.</summary>
	public static TheoryData<string> InvalidValueNames => new()
	{
		"1A",
		"9",
		"A-B",
		"A.B",
		"A:B",
		"key",
		"emit",
		"type",
		"as",
		"goto",
		"field",
		"state",
		"match",
		"then",
		"discard",
		"reset",
		"stop",
		"finish",
		"abort",
		"carry",
		"backfill",
		"collect",
		"required",
		"placeholder",
		"entry",
		"uses",
		"catalog",
		"default",
		"import",
		"include",
		"textextract",
		"at-end",
		"reset-all",
		"fall-through",
	};

	/// <summary>Value names that are valid field names, including names that look like options or reserved words in another case.</summary>
	public static TheoryData<string> ValidValueNames => new()
	{
		"A",
		"a",
		"Z9",
		"_x",
		"_",
		"A_b_C",
		"Key",
		"KEY",
		"Emit",
		"Type",
		"AS",
		"Required",
		"Filldown",
		"List",
		"NAME2",
		"x1y2",
	};

	/// <summary>The option sets that the engine cannot combine, as written in the legacy Value line; the verification parse reports TX0108.</summary>
	public static TheoryData<string> IncompatibleOptionLists => new()
	{
		"Fillup,Required",
		"Required,Fillup",
		"Fillup,List",
		"List,Fillup",
		"Fillup,Filldown",
		"Filldown,Fillup",
		"Fillup,Key",
		"Key,Fillup",
		"Key,List",
		"List,Key",
	};

	// ---------------------------------------------------------------- shape, options and regular expression

	/// <summary>A Value line without regular expression, without name, or with too many words before the regex is TX3003, and nothing else is reported for it.</summary>
	/// <param name="valueLine">The legacy Value line.</param>
	[Theory]
	[MemberData(nameof(MalformedValueLines))]
	public void Convert_MalformedValueLine_IsTx3003(string valueLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(valueLine);

		// Act
		ImportResult result = ConvertLegacy(Lines(valueLine, "", "Start", "  ^a"));

		// Assert
		AssertFailed(result, "TX3003 1:1");
	}

	/// <summary>An unknown or empty option is TX3004, wherever it stands in the list, and it is reported before a repeated option; the value is remembered as rejected.</summary>
	/// <param name="options">The option list as written.</param>
	[Theory]
	[MemberData(nameof(UnknownOptionLists))]
	public void Convert_UnknownOption_IsTx3004(string options)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(options);

		// Act
		ImportResult result = ConvertLegacy(Lines("Value " + options + @" A (\S+)", "", "Start", "  ^a ${A}"));

		// Assert
		AssertFailed(result, "TX3004 1:1");
	}

	/// <summary>A repeated option is TX3005; the value is remembered as rejected.</summary>
	/// <param name="options">The option list as written.</param>
	[Theory]
	[MemberData(nameof(RepeatedOptionLists))]
	public void Convert_RepeatedOption_IsTx3005(string options)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(options);

		// Act
		ImportResult result = ConvertLegacy(Lines("Value " + options + @" A (\S+)", "", "Start", "  ^a ${A}"));

		// Assert
		AssertFailed(result, "TX3005 1:1");
	}

	/// <summary>A regular expression that is not a plain capturing group that is balanced and closed by the last character is TX3006.</summary>
	/// <param name="valueLine">The legacy Value line.</param>
	[Theory]
	[MemberData(nameof(InvalidValueRegexes))]
	public void Convert_InvalidValueRegex_IsTx3006(string valueLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(valueLine);

		// Act
		ImportResult result = ConvertLegacy(Lines(valueLine, "", "Start", "  ^a ${A}"));

		// Assert
		AssertFailed(result, "TX3006 1:1");
	}

	/// <summary>The regular expression may be written after any number of blanks or tabs, and the first word that starts with an opening parenthesis begins it, even when it holds blanks.</summary>
	[Fact]
	public void Convert_RegexWithBlanks_ExtendsToTheEndOfTheLine()
	{
		// Arrange
		string legacy = Decode(Lines("Value<SP><SP>List<SP><SP>A<SP><SP>(a b  c d)<SP><TAB>", "", "Start", "  ^a ${A}"));

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(@"field A `a b  c d` collect placeholder ""None""", "", "state Start", "  match `a {{A}}`"), text);
	}

	/// <summary>One word before the regex is the name even when it is an option word; two words are the options and the name (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_OneOrTwoWordsBeforeTheRegex_AreNameOrOptionsAndName()
	{
		// Arrange
		string legacy = Lines(@"Value Required (\S+)", @"Value Key Key (\d+)", @"Value Filldown,Required Filldown (\w+)", "", "Start", "  ^a ${Required} ${Key} ${Filldown}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		string expected = Converted(
			@"field Required `\S+`",
			@"field Key `\d+` key",
			@"field Filldown `\w+` carry required",
			"",
			"state Start",
			"  match `a {{Required}} {{Key}} {{Filldown}}`");
		Assert.Equal(expected, text);
	}

	// ---------------------------------------------------------------- names

	/// <summary>A name that is not a valid field name, a leading digit, a character other than letters, digits and underscore, or a reserved word, is TX3008; the value is remembered as rejected.</summary>
	/// <param name="name">The Value name.</param>
	[Theory]
	[MemberData(nameof(InvalidValueNames))]
	public void Convert_InvalidValueName_IsTx3008(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act
		ImportResult result = ConvertLegacy(Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}"));

		// Assert
		AssertFailed(result, "TX3008 1:1");
	}

	/// <summary>A name with a non-ASCII letter is not a field name either (TX3008).</summary>
	[Fact]
	public void Convert_NonAsciiValueName_IsTx3008()
	{
		// Arrange
		string name = "caf" + (char)0xE9;

		// Act
		ImportResult result = ConvertLegacy(Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}"));

		// Assert
		AssertFailed(result, "TX3008 1:1");
	}

	/// <summary>A valid name converts to the field of that name, in the case written, and its references resolve.</summary>
	/// <param name="name">The Value name.</param>
	[Theory]
	[MemberData(nameof(ValidValueNames))]
	public void Convert_ValidValueName_IsKeptAsWritten(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act
		string text = ConvertText(Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}"));

		// Assert
		Assert.Equal(Converted(@"field " + name + @" `\S+`", "", "state Start", "  match `a {{" + name + "}}`"), text);
	}

	/// <summary>A name of exactly 64 characters is valid, one of 65 is not, whatever the name limit of the verification options says (E.TX3008.b).</summary>
	[Fact]
	public void Convert_ValueNameOf64And65Characters_IsAcceptedAndRejected()
	{
		// Arrange
		string name64 = new('N', 64);
		string name65 = new('N', 65);

		// Act
		string accepted = ConvertText(Lines("Value " + name64 + @" (\S+)", "", "Start", "  ^a ${" + name64 + "}"));
		ImportResult rejected = ConvertLegacy(Lines("Value " + name65 + @" (\S+)", "", "Start", "  ^a"));

		// Assert
		Assert.Equal(Converted(@"field " + name64 + @" `\S+`", "", "state Start", "  match `a {{" + name64 + "}}`"), accepted);
		AssertFailed(rejected, "TX3008 1:1");
	}

	/// <summary>Two names equal ignoring case are TX3007 at the second Value line; the first declaration stands, so its exact spelling still resolves and the other one is undeclared.</summary>
	[Fact]
	public void Convert_ValueNamesEqualIgnoringCase_AreTx3007AndTheFirstStands()
	{
		// Arrange
		string legacy = Lines(@"Value Name (\S+)", @"Value NAME (\d+)", @"Value name (\w+)", @"Value Name (\S+)", "", "Start", "  ^a ${Name}", "  ^b ${NAME}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3007 2:1", "TX3007 3:1", "TX3007 4:1", "TX3026 8:1");
	}

	/// <summary>The name rules are checked before the duplicate check: a second, invalid name that equals an earlier one ignoring case is TX3008 (E.TX3008.c).</summary>
	[Fact]
	public void Convert_InvalidNameEqualToAnEarlierOneIgnoringCase_IsTx3008NotTx3007()
	{
		// Arrange
		string legacy = Lines(@"Value Type (\S+)", @"Value type (\S+)", "", "Start", "  ^a ${Type}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3008 2:1");
	}

	// ---------------------------------------------------------------- order of the checks

	/// <summary>
	/// The checks of a Value line are made in the order place, shape, options, regex, name, translatability and only the first failure is
	/// reported (section 3.1 of docs/dev/textextract/converter-spec.md). Each line has two defects; the code is the earlier check.
	/// </summary>
	/// <param name="valueLine">The legacy Value line, with two defects.</param>
	/// <param name="code">The code of the earlier check.</param>
	[Theory]
	[InlineData(@"Value Bogus 1A (\S+", "TX3004")]
	[InlineData(@"Value Key,Key,Bogus 1A (\S+)", "TX3004")]
	[InlineData(@"Value Key,Key 1A (\S+", "TX3005")]
	[InlineData(@"Value Required 1A (\S+", "TX3006")]
	[InlineData(@"Value Required 1A (?:\S+)", "TX3006")]
	[InlineData(@"Value Required 1A (\S+)(?P<x>b)", "TX3008")]
	[InlineData(@"Value Required key (\S+)(?P<x>b)", "TX3008")]
	[InlineData(@"Value Required A (\S+)(?P<x>b)", "TX3029")]
	[InlineData(@"Value Required A (\S+)(?P<x>b)(", "TX3006")]
	public void Convert_ValueLineWithTwoDefects_ReportsTheEarlierCheck(string valueLine, string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(valueLine);
		ArgumentNullException.ThrowIfNull(code);

		// Act
		ImportResult result = ConvertLegacy(Lines(valueLine, @"Value Z (\S+)", "", "Start", "  ^z ${Z}"));

		// Assert
		AssertFailed(result, code + " 1:1");
	}

	// ---------------------------------------------------------------- the place of a Value line

	/// <summary>A Value line after a state header is TX3002, whatever else is wrong with it, and the line is dropped; every such line is reported.</summary>
	[Fact]
	public void Convert_ValueLinesAfterTheFirstState_AreAllTx3002()
	{
		// Arrange
		string legacy = Lines(
			@"Value A (\S+)",
			"",
			"Start",
			"  ^a ${A}",
			@"Value B (\S+)",
			"Value",
			@"Value 1C (\S+",
			"# comment",
			"",
			@"Value D (\S+)",
			"",
			"Other",
			"  ^o");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3002 5:1", "TX3002 6:1", "TX3002 7:1", "TX3002 10:1");
	}

	/// <summary>A Value line after the EOF or End header is TX3002 too, and so is one after a rejected header.</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("EOF")]
	[InlineData("End")]
	[InlineData("Not A Name")]
	public void Convert_ValueLineAfterAnyHeader_IsTx3002(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A}", "", header, @"Value B (\S+)");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Contains("TX3002 7:1", Positions(result));
	}

	/// <summary>A line that begins with <c>Value</c> but continues with a letter, a digit or an underscore is a state header, not a Value line.</summary>
	/// <param name="header">The header.</param>
	[Theory]
	[InlineData("Valuex")]
	[InlineData("Values")]
	[InlineData("Value2")]
	[InlineData("Value_")]
	[InlineData("VALUE")]
	[InlineData("value")]
	public void Convert_LineThatOnlyStartsWithValue_IsAStateHeader(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A}", "", header, "  ^b ${A}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}`", "", "state " + header, "  match `b {{A}}`"), text);
	}

	/// <summary>A Value line starts in column 1: an indented one is a rule line, and a rule line before any state header is TX3020 (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_ValueLineIndented_IsARuleLineNotAValueLine()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", @"  Value B (\S+)", "", "Start", "  ^a ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 2:1");
	}

	// ---------------------------------------------------------------- the values of a template

	/// <summary>A template without any Value line is TX3016 at 1:1, whatever comes after it.</summary>
	[Fact]
	public void Convert_TemplateWithoutValueLines_IsTx3016()
	{
		// Arrange
		string legacy = Lines("# only a comment", "", "Start", "  ^a", "", "Other", "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3016 1:1");
	}

	/// <summary>Values that were all rejected do not make a template without values: TX3016 is not reported then.</summary>
	[Fact]
	public void Convert_AllValueLinesRejected_DoesNotReportTx3016()
	{
		// Arrange
		string legacy = Lines(@"Value Bogus A (\S+)", @"Value 1B (\S+)", "", "Start", "  ^a");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3004 1:1", "TX3008 2:1");
	}

	/// <summary>An empty or blank legacy text is a template without values and without Start: TX3014 and TX3016 at 1:1, sorted by code (section 2 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="legacy">The legacy text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("\n")]
	[InlineData("   ")]
	[InlineData("\n\n\n")]
	[InlineData(" \t \n\t\n")]
	[InlineData("# nothing but a comment\n")]
	public void Convert_EmptyOrBlankLegacyText_IsTx3014AndTx3016(string legacy)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(legacy);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3014 1:1", "TX3016 1:1");
	}

	// ---------------------------------------------------------------- options the engine cannot combine

	/// <summary>
	/// A set of options that the engine cannot combine passes the importer, which converts options one by one: the verification parse
	/// reports TX0108, an error of the reader and no TX3xxx code, and the result fails (section 3.3 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="options">The option list as written.</param>
	[Theory]
	[MemberData(nameof(IncompatibleOptionLists))]
	public void Convert_IncompatibleOptions_AreReportedByTheVerificationParse(string options)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(options);

		// Act
		ImportResult result = ConvertLegacy(Lines("Value " + options + @" A (\S+)", "", "Start", "  ^a ${A}"));

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		Diagnostic error = Assert.Single(result.Diagnostics);
		Assert.Equal("TX0108", error.Code);
		Assert.Equal(DiagnosticSeverity.Error, error.Severity);
		Assert.Equal(3, error.Line);
	}

	/// <summary>The position of such a diagnostic is the option of the produced field line that the message names first: <c>backfill</c> of <c>Fillup,Required</c> is at column 15 of line 3.</summary>
	[Fact]
	public void Convert_FillupWithRequired_ReportsTx0108AtTheBackfillOption()
	{
		// Arrange
		string legacy = Lines(@"Value Fillup,Required A (\S+)", "", "Start", "  ^a ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX0108 3:15");
	}
}
