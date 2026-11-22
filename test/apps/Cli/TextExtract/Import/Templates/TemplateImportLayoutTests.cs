// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the output layout of section 3.7 of docs/dev/textextract/converter-spec.md and of the way section 3.3 of docs/dev/textextract/converter-spec.md copies blank lines and comments: no trailing whitespace,
/// the order of the field options, the comment column rule, a tab inside a comment, the final line feed, blank lines at the end of
/// the text, and byte-identical output for the same input.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportLayoutTests
{
	private const string VALUE_A = @"Value A (\S+)";
	private const string FIELD_A = @"field A `\S+`";
	private const string RULE_A = "  ^a ${A}";
	private const string MATCH_A = "  match `a {{A}}`";

	/// <summary>Some non-ASCII text: e acute, u umlaut and a CJK character, built from code points so that the source file stays ASCII.</summary>
	private static string NonAscii => string.Concat((char)0xE9, (char)0xFC, (char)0x4E2D);

	/// <summary>The comment cases: the legacy comment line (written with markers) and the line it becomes in the output.</summary>
	public static TheoryData<string, string> CommentCases => new()
	{
		{ "# note", "# note" },
		{ "#note", "#note" },
		{ "#", "#" },
		{ "##", "##" },
		{ "###  spaced  text", "###  spaced  text" },
		{ "# trailing blanks<SP><SP><SP>", "# trailing blanks" },
		{ "# trailing tab<TAB>", "# trailing tab" },
		{ "# trailing mixed<SP><TAB><SP>", "# trailing mixed" },
		{ "<SP># one space indent", "  # one space indent" },
		{ "<SP><SP># two spaces indent", "  # two spaces indent" },
		{ "<SP><SP><SP><SP><SP><SP># six spaces indent", "  # six spaces indent" },
		{ "<TAB># tab indent", "  # tab indent" },
		{ "<SP><TAB><SP># mixed indent", "  # mixed indent" },
		{ "<TAB><TAB>#<SP>deeper tab indent<SP>", "  # deeper tab indent" },
		{ "# a<TAB>tab inside", "# a<TAB>tab inside" },
		{ "<SP><SP>#<TAB>tab after the hash<TAB><TAB>", "  #<TAB>tab after the hash" },
		{ "# Value DISABLED (\\S+)", "# Value DISABLED (\\S+)" },
		{ "# ^rule ${A} -> Record", "# ^rule ${A} -> Record" },
		{ "# `backtick` and \"quote\" and {{braces}}", "# `backtick` and \"quote\" and {{braces}}" },
		{ "# non-ascii: " + NonAscii, "# non-ascii: " + NonAscii },
	};

	/// <summary>The option cases: the options of the Value line as written, and the options of the field line, in source order, with <c>placeholder "None"</c> last.</summary>
	public static TheoryData<string, string> OptionOrderCases => new()
	{
		{ "Filldown", "carry" },
		{ "Fillup", "backfill" },
		{ "Key", "key" },
		{ "List", @"collect placeholder ""None""" },
		{ "Required", "required" },
		{ "Filldown,Required", "carry required" },
		{ "Required,Filldown", "required carry" },
		{ "Required,List", @"required collect placeholder ""None""" },
		{ "List,Required", @"collect required placeholder ""None""" },
		{ "Filldown,List", @"carry collect placeholder ""None""" },
		{ "List,Filldown", @"collect carry placeholder ""None""" },
		{ "Key,Required", "key required" },
		{ "Required,Key", "required key" },
		{ "Key,Filldown", "key carry" },
		{ "Filldown,Key", "carry key" },
		{ "Key,Required,Filldown", "key required carry" },
		{ "Required,Filldown,List", @"required carry collect placeholder ""None""" },
		{ "List,Required,Filldown", @"collect required carry placeholder ""None""" },
		{ "Filldown,List,Required", @"carry collect required placeholder ""None""" },
	};

	// ---------------------------------------------------------------- trailing whitespace

	/// <summary>No output line ends with a space or a tab, whatever the legacy line ended with (section 3.7 of docs/dev/textextract/converter-spec.md, A.1).</summary>
	[Fact]
	public void Convert_LegacyLinesWithTrailingBlanks_ProduceNoTrailingWhitespace()
	{
		// Arrange
		string legacy = Decode(Lines(
			@"Value Filldown HOST (\S+)<SP><TAB>",
			@"Value Required IP (\d+)<TAB><TAB>",
			@"Value PLAIN (\w+)<SP>",
			"# comment<SP><SP>",
			"",
			"Start<SP><TAB>",
			"  ^host ${HOST}<SP>",
			"  ^ip ${IP}$$<TAB>",
			"  ^plain ${PLAIN} -> Record<SP><SP>",
			"  ^bad -> Error<TAB>",
			"  ^msg -> Error \"text\"<SP>",
			"  ^arrow ${HOST} ->",
			"  ^arrow2 ${HOST} -> <TAB>",
			"  # indented comment<TAB><SP>",
			"<SP><SP><SP>",
			"<TAB>"));

		// Act
		string text = ConvertText(legacy);

		// Assert
		string[] lines = SplitLines(text);
		Assert.All(lines, static line => Assert.Equal(line.TrimEnd(' ', '\t'), line));
		Assert.Contains(@"field HOST `\S+` carry", lines);
		Assert.Contains(@"field IP `\d+` required", lines);
		Assert.Contains(@"field PLAIN `\w+`", lines);
		Assert.Contains("state Start", lines);
		Assert.Contains("  match `host {{HOST}}`", lines);
		Assert.Contains("  match `ip {{IP}}$`", lines);
		Assert.Contains("  match `plain {{PLAIN}}` then emit", lines);
		Assert.Contains("  match `bad` then abort", lines);
		Assert.Contains(@"  match `msg` then abort ""text""", lines);
		Assert.Contains("  # indented comment", lines);
	}

	/// <summary>Whitespace-only lines, with spaces, with tabs or with both, become empty lines (section 3.3 of docs/dev/textextract/converter-spec.md, item 2).</summary>
	[Fact]
	public void Convert_WhitespaceOnlyLines_BecomeEmptyLines()
	{
		// Arrange
		string legacy = Decode(Lines(
			VALUE_A,
			"<SP>",
			"<TAB>",
			"<SP><TAB><SP>",
			"Start",
			RULE_A));

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "", "", "state Start", MATCH_A), text);
	}

	/// <summary>A run of blank lines stays a run of the same length, up to four in a row as in the bundled collection (section 3.3 of docs/dev/textextract/converter-spec.md, item 2).</summary>
	[Fact]
	public void Convert_RunsOfBlankLines_KeepTheirLength()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "", "", "", "Start", RULE_A, "", "", "", "Other", "  ^b ${A}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "", "", "", "state Start", MATCH_A, "", "", "", "state Other", "  match `b {{A}}`"), text);
	}

	/// <summary>No output line holds a tab outside a comment: tab indentation of rules, tabs between the words of a Value line and tabs around the arrow disappear (section 3.7 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_TabsOutsideComments_DoNotReachTheOutput()
	{
		// Arrange
		string legacy = Decode(Lines(
			"Value<TAB>Required<TAB>A<TAB>(\\S+)<TAB>",
			"",
			"Start",
			"<TAB>^a ${A}<TAB>-><TAB>Record",
			"<SP><TAB>^b ${A}<TAB>"));

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(@"field A `\S+` required", "", "state Start", "  match `a {{A}}` then emit", "  match `b {{A}}`"), text);
	}

	// ---------------------------------------------------------------- option order

	/// <summary>The options of a Value line are written in source order and <c>placeholder "None"</c> comes last, whatever the order of the source (sections 3.3 and 3.7 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="written">The options as written in the legacy Value line.</param>
	/// <param name="expected">The options of the field line.</param>
	[Theory]
	[MemberData(nameof(OptionOrderCases))]
	public void Convert_ValueOptions_AreWrittenInSourceOrderWithPlaceholderLast(string written, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(written);
		ArgumentNullException.ThrowIfNull(expected);
		string legacy = Lines("Value " + written + @" A (\S+)", "", "Start", RULE_A);

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A + " " + expected, "", "state Start", MATCH_A), text);
	}

	// ---------------------------------------------------------------- comments

	/// <summary>
	/// A template comment keeps <c>#</c> and everything after it with trailing whitespace removed, is in column 1 when the source comment
	/// started in column 1, and is indented by exactly two spaces otherwise; a tab inside the comment is kept (sections 3.3 and 3.7 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="written">The legacy comment line, with markers.</param>
	/// <param name="expected">The output line, with markers.</param>
	[Theory]
	[MemberData(nameof(CommentCases))]
	public void Convert_CommentLine_FollowsTheColumnRule(string written, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(written);
		ArgumentNullException.ThrowIfNull(expected);
		string legacy = Decode(Lines(VALUE_A, written, "", "Start", RULE_A));

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Decode(Converted(FIELD_A, expected, "", "state Start", MATCH_A)), text);
	}

	/// <summary>A tab inside a comment is copied unchanged, and it is the only tab that can appear in the output (section 3.7 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_TabInsideAComment_IsKept()
	{
		// Arrange
		string legacy = Decode(Lines("# a<TAB>b<TAB>c", VALUE_A, "", "Start", "  # d<TAB>e", RULE_A));

		// Act
		string text = ConvertText(legacy);

		// Assert
		string[] lines = SplitLines(text);
		Assert.Contains(Decode("# a<TAB>b<TAB>c"), lines);
		Assert.Contains(Decode("  # d<TAB>e"), lines);
		Assert.All(lines.Where(static line => !line.TrimStart().StartsWith('#')), static line => Assert.False(line.Contains('\t', StringComparison.Ordinal)));
	}

	/// <summary>Comments keep their position: before the first Value, among the Values, between the Values and the first state, inside a state, after a blank line and after the last state (appendix A.6).</summary>
	[Fact]
	public void Convert_CommentsAtEveryPosition_KeepTheirPosition()
	{
		// Arrange
		string legacy = Lines(
			"# before everything",
			"# second",
			VALUE_A,
			"# among the values",
			@"Value B (\d+)",
			"# after the values",
			"",
			"# after a blank line",
			"Start",
			"# between header and rule",
			RULE_A,
			"  # inside",
			"  ^b ${B}",
			"# between two rules, column 1",
			"",
			"# before the second header",
			"Other",
			"  ^c",
			"# after the last state");

		// Act
		string text = ConvertText(legacy);

		// Assert
		string expected = Converted(
			"# before everything",
			"# second",
			FIELD_A,
			"# among the values",
			@"field B `\d+`",
			"# after the values",
			"",
			"# after a blank line",
			"state Start",
			"# between header and rule",
			MATCH_A,
			"  # inside",
			"  match `b {{B}}`",
			"# between two rules, column 1",
			"",
			"# before the second header",
			"state Other",
			"  match `c`",
			"# after the last state");
		Assert.Equal(expected, text);
	}

	/// <summary>A comment between a state header and the rules, or between two rules, does not end the block of the state (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_CommentInsideABlock_DoesNotEndTheBlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "# c1", RULE_A, "# c2", "# c3", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(FIELD_A, "", "state Start", "# c1", MATCH_A, "# c2", "# c3", "  match `b {{A}}`"));
	}

	/// <summary>A comment after a blank line does not restart a block: the rule behind it is still outside any block (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_CommentAfterBlankLine_DoesNotRestartTheBlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "# note", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 7:1");
	}

	/// <summary>Non-ASCII text passes through comments and patterns unchanged, and the output carries no byte-order mark (appendix A.1).</summary>
	[Fact]
	public void Convert_NonAsciiText_PassesThrough()
	{
		// Arrange
		string legacy = Lines("# caf" + NonAscii, VALUE_A, "", "Start", "  ^caf" + NonAscii + " ${A}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted("# caf" + NonAscii, FIELD_A, "", "state Start", "  match `caf" + NonAscii + " {{A}}`"), text);
		Assert.False(text.StartsWith(BYTE_ORDER_MARK));
		Assert.NotEqual((byte)0xEF, Encoding.UTF8.GetBytes(text)[0]);
	}

	// ---------------------------------------------------------------- line structure

	/// <summary>The text always ends with the line feed of its last line, whether or not the legacy text ends with a terminator (section 3.3 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="terminatorKind">The kind of terminator of the legacy text: 0 none, 1 LF, 2 CR LF, 3 CR.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void Convert_TextEndsWithExactlyOneFinalLineFeed(int terminatorKind)
	{
		// Arrange
		string terminator = terminatorKind switch
		{
			2 => "\r\n",
			3 => "\r",
			_ => "\n",
		};
		string legacy = string.Join(terminator, VALUE_A, string.Empty, "Start", RULE_A) + (terminatorKind == 0 ? string.Empty : terminator);

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "state Start", MATCH_A), text);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
		Assert.False(text.EndsWith("\n\n", StringComparison.Ordinal));
		Assert.False(text.Contains('\r', StringComparison.Ordinal));
	}

	/// <summary>A template that ends in blank lines ends with those empty lines: none is added or dropped (section 3.7 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="blankLines">The number of blank lines at the end of the legacy text.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public void Convert_TextEndingInBlankLines_KeepsThem(int blankLines)
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A) + new string('\n', blankLines);

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "state Start", MATCH_A) + new string('\n', blankLines), text);
	}

	/// <summary>Whitespace-only lines at the end of the text count as blank lines too, and the last one needs no terminator.</summary>
	[Fact]
	public void Convert_TextEndingInWhitespaceOnlyLines_KeepsThemAsEmptyLines()
	{
		// Arrange
		string legacy = Decode(Lines(VALUE_A, "", "Start", RULE_A, "<SP><SP>") + "<TAB>");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "state Start", MATCH_A, "", ""), text);
	}

	/// <summary>An empty End state and the blank line after it give no line of their own, but the blank lines of the source stay (section 3.3 of docs/dev/textextract/converter-spec.md, item 5).</summary>
	[Fact]
	public void Convert_EndHeader_GivesNoLineAndBlankLinesRemain()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "End", "", "Other", "  ^b ${A}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "state Start", MATCH_A, "", "", "state Other", "  match `b {{A}}`"), text);
	}

	/// <summary>The output starts with the header and a blank line when there is no notice, and with the notice, a blank line, the header and a blank line when there is one (section 3.3 of docs/dev/textextract/converter-spec.md, item 1).</summary>
	[Fact]
	public void Convert_Start_IsTheHeaderPossiblyBehindTheNotice()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A);

		// Act
		string plain = ConvertText(legacy, Plain());
		string noticed = ConvertText(legacy, Noticed());

		// Assert
		Assert.StartsWith("textextract 1\n\nfield A", plain, StringComparison.Ordinal);
		Assert.Equal(Notice(SOURCE_PATH, UPSTREAM_TAG) + plain, noticed);
		string[] lines = SplitLines(noticed);
		Assert.Equal(string.Empty, lines[4]);
		Assert.Equal("textextract 1", lines[5]);
		Assert.Equal(string.Empty, lines[6]);
	}

	/// <summary>Separators are single spaces: the field line, the rule line and the action list follow the grammar of section 3.7 of docs/dev/textextract/converter-spec.md exactly, whatever spacing the legacy lines used.</summary>
	[Fact]
	public void Convert_LegacySpacing_IsNormalizedToSingleSpaces()
	{
		// Arrange
		string legacy = Decode(Lines(
			@"Value<SP><SP>Required<SP><SP>A<SP><SP><SP>(\S+)",
			"",
			"Start",
			"<SP>^a ${A} ->   Continue.Record",
			"<TAB><TAB>^b ${A}<TAB>->     Record   Other",
			"",
			"Other",
			"  ^c ${A}"));

		// Act
		string text = ConvertText(legacy);

		// Assert
		string expected = Converted(
			@"field A `\S+` required",
			"",
			"state Start",
			"  match `a {{A}}` then emit, fall-through",
			"  match `b {{A}}` then emit, goto Other",
			"",
			"state Other",
			"  match `c {{A}}`");
		Assert.Equal(expected, text);
	}

	// ---------------------------------------------------------------- determinism

	/// <summary>The same input and options give byte-identical output: two conversions, and one on another thread, agree to the byte (section 3.8 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_SameInputAndOptions_GivesByteIdenticalOutput()
	{
		// Arrange
		string legacy = TemplateImportGoldenTests.GoldenLegacy();
		ImportOptions options = Noticed();

		// Act
		ImportResult first = LegacyTemplateImporter.Convert(legacy, options);
		ImportResult second = LegacyTemplateImporter.Convert(legacy, options);
		ImportResult? third = null;
		Thread thread = new(() => third = LegacyTemplateImporter.Convert(legacy, options));
		thread.Start();
		thread.Join();

		// Assert
		Assert.NotNull(third);
		byte[] bytes = Encoding.UTF8.GetBytes(first.Text!);
		Assert.Equal(bytes, Encoding.UTF8.GetBytes(second.Text!));
		Assert.Equal(bytes, Encoding.UTF8.GetBytes(third.Text!));
		Assert.Equal(first.Diagnostics, second.Diagnostics);
		Assert.Equal(first.Diagnostics, third.Diagnostics);
	}

	/// <summary>The output does not depend on the current culture (section 3.8 of docs/dev/textextract/converter-spec.md: no environment).</summary>
	[Fact]
	public void Convert_UnderAnotherCulture_GivesTheSameOutput()
	{
		// Arrange
		string legacy = TemplateImportGoldenTests.GoldenLegacy();
		string expected = ConvertText(legacy, Noticed());
		CultureInfo original = CultureInfo.CurrentCulture;
		CultureInfo originalUi = CultureInfo.CurrentUICulture;

		try
		{
			// Act
			CultureInfo.CurrentCulture = CultureOrInvariant("tr-TR");
			CultureInfo.CurrentUICulture = CultureOrInvariant("de-DE");
			ImportResult result = LegacyTemplateImporter.Convert(legacy, Noticed());

			// Assert
			AssertConverted(result, expected, "TX3051 11:1");
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
			CultureInfo.CurrentUICulture = originalUi;
		}
	}

	/// <summary>The conversion does not alter its input or its options.</summary>
	[Fact]
	public void Convert_DoesNotChangeOptions()
	{
		// Arrange
		ImportOptions options = Noticed();
		ImportOptions copy = options with { };

		// Act
		_ = LegacyTemplateImporter.Convert(Lines(VALUE_A, "", "Start", RULE_A), options);

		// Assert
		Assert.Equal(copy, options);
		Assert.True(options.IncludeNotice);
	}
}
