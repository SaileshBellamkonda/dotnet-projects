// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the rule actions and of the arrow (sections 3.1 and 3.3 of docs/dev/textextract/converter-spec.md, appendix A.4): the table of legacy actions and the
/// TextExtract actions they become, the message of <c>Error</c>, the end and the end-of-input states, the whitespace around the arrow,
/// <c>-&gt;</c> text inside a pattern, and the rule lines whose action or arrow is refused.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportActionTests
{
	private const string MATCH_A = "  match `a {{A}}`";

	/// <summary>The action table of section 3.3 of docs/dev/textextract/converter-spec.md: the legacy action (empty for a rule without arrow) and the text after <c>then</c> (empty for none).</summary>
	public static TheoryData<string, string> ActionCases => new()
	{
		{ "", "" },
		{ "Next", "" },
		{ "Continue", "fall-through" },
		{ "Record", "emit" },
		{ "Next.Record", "emit" },
		{ "NoRecord", "" },
		{ "Next.NoRecord", "" },
		{ "Clear", "reset" },
		{ "Next.Clear", "reset" },
		{ "Clearall", "reset-all" },
		{ "Next.Clearall", "reset-all" },
		{ "Continue.Record", "emit, fall-through" },
		{ "Continue.NoRecord", "fall-through" },
		{ "Continue.Clear", "reset, fall-through" },
		{ "Continue.Clearall", "reset-all, fall-through" },
		{ "Other", "goto Other" },
		{ "Done", "goto Done" },
		{ "Next Other", "goto Other" },
		{ "NoRecord Other", "goto Other" },
		{ "Next.NoRecord Other", "goto Other" },
		{ "Record Other", "emit, goto Other" },
		{ "Clear Other", "reset, goto Other" },
		{ "Clearall Other", "reset-all, goto Other" },
		{ "Next.Record Other", "emit, goto Other" },
		{ "Next.Clear Other", "reset, goto Other" },
		{ "Next.Clearall Other", "reset-all, goto Other" },
		{ "End", "stop" },
		{ "Next End", "stop" },
		{ "Record End", "emit, stop" },
		{ "Next.Record End", "emit, stop" },
		{ "Clear End", "reset, stop" },
		{ "Clearall End", "reset-all, stop" },
		{ "EOF", "finish" },
		{ "Next EOF", "finish" },
		{ "Record EOF", "emit, finish" },
		{ "Clearall EOF", "reset-all, finish" },
		{ "Error", "abort" },
		{ "Error \"\"", "abort" },
		{ "Error \"text\"", "abort \"text\"" },
		{ "Error \"two words\"", "abort \"two words\"" },
		{ "Error \"  padded  \"", "abort \"  padded  \"" },
		{ "Error word", "abort \"word\"" },
		{ "Error Other", "abort \"Other\"" },
		{ "Error End", "abort \"End\"" },
		{ "Error Record", "abort \"Record\"" },
		{ "Error \"see # note\"", "abort \"see # note\"" },
		{ "Error \"a`b\"", "abort \"a`b\"" },
		{ "Error \"{{A}}\"", "abort \"{{A}}\"" },
		{ "Error \"a\\b\"", "abort \"a\\\\b\"" },
		{ "Error \"a\\\\b\"", "abort \"a\\\\\\\\b\"" },
		{ "Error \"no \\good\\ path\"", "abort \"no \\\\good\\\\ path\"" },
		{ "Error \"ends with backslash\\\"", "abort \"ends with backslash\\\\\"" },
	};

	/// <summary>Actions with irregular spacing: the action is the text after the arrow, trimmed, and the words inside it may be separated by any number of blanks.</summary>
	public static TheoryData<string, string> SpacingCases => new()
	{
		{ "->    Record", "emit" },
		{ "->\tRecord", "emit" },
		{ "-> Record  ", "emit" },
		{ "-> Record\t", "emit" },
		{ "-> Record     Other", "emit, goto Other" },
		{ "-> Record\tOther", "emit, goto Other" },
		{ "-> Next.Record   Other  ", "emit, goto Other" },
		{ "->   Continue.Record", "emit, fall-through" },
		{ "->   Error   \"x\"  ", "abort \"x\"" },
		{ "->    Error     word   ", "abort \"word\"" },
	};

	/// <summary>
	/// The actions of the table that are not valid: a text that is not an action is TX3024. <c>Error</c> is the abort keyword only as the
	/// first word of the action, so an <c>Error</c> after an operation, or joined to one with a dot, is such a text (section 3.1 of docs/dev/textextract/converter-spec.md and section 6.5 and A.4).
	/// </summary>
	public static TheoryData<string> MalformedActions => new()
	{
		"Recrod now",
		"Record Error",
		"Next Error",
		"Clear Error",
		"Next.Record Error",
		"Error.Record",
		"Record.Error",
		"Error a b",
		"Next.Bogus",
		"Bogus.Record",
		"Next.Next",
		"Record.Record",
		"Continue.Continue",
		"Record Other extra",
		"Next Other extra",
		"Record.Next",
		"Do-ne",
		"Error \"unclosed",
		"(Record)",
		"Record,Other",
	};

	/// <summary>The actions that combine <c>Continue</c> with a state: TX3028.</summary>
	public static TheoryData<string> ContinueWithState => new()
	{
		"Continue Other",
		"Continue.Record Other",
		"Continue.NoRecord Other",
		"Continue.Clear Done",
		"Continue.Clearall Other",
		"Continue End",
		"Continue EOF",
	};

	// ---------------------------------------------------------------- the action table

	/// <summary>Every row of the action table of section 3.3 of docs/dev/textextract/converter-spec.md converts to the TextExtract actions listed there, and nothing else is reported as an error.</summary>
	/// <param name="action">The legacy action, empty for a rule without arrow.</param>
	/// <param name="expected">The text after <c>then</c>, empty for a rule without actions.</param>
	[Theory]
	[MemberData(nameof(ActionCases))]
	public void Convert_RuleAction_FollowsTheActionTable(string action, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(action);
		ArgumentNullException.ThrowIfNull(expected);
		string rule = "  ^a ${A}" + (action.Length == 0 ? string.Empty : " -> " + action);

		// Act
		string line = ConvertedRuleLine(rule);

		// Assert
		Assert.Equal(MATCH_A + (expected.Length == 0 ? string.Empty : " then " + expected), line);
	}

	/// <summary>The same action written after a tab-preceded arrow, with the blanks of the action as written, converts to the same actions.</summary>
	/// <param name="written">The arrow and the action as written.</param>
	/// <param name="expected">The text after <c>then</c>.</param>
	[Theory]
	[MemberData(nameof(SpacingCases))]
	public void Convert_RuleActionWithIrregularSpacing_FollowsTheActionTable(string written, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(written);
		ArgumentNullException.ThrowIfNull(expected);
		string rule = "  ^a ${A} " + written;

		// Act
		string line = ConvertedRuleLine(rule);

		// Assert
		Assert.Equal(MATCH_A + " then " + expected, line);
	}

	/// <summary>Where a record action and a flow action both occur, the record action is written first, as the grammar allows either order (section 3.3 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_RecordActionWithTransition_WritesTheRecordActionFirst()
	{
		// Arrange
		string[] rules = ["  ^a ${A} -> Record Other", "  ^b ${B} -> Continue.Clearall"];

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rules));

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		string[] lines = SplitLines(result.Text!);
		Assert.Contains("  match `a {{A}}` then emit, goto Other", lines);
		Assert.Contains("  match `b {{B}}` then reset-all, fall-through", lines);
	}

	// ---------------------------------------------------------------- End and EOF

	/// <summary>A transition to an undeclared End or EOF is <c>stop</c> or <c>finish</c> and leaves the end-of-input policy at its default: no <c>at-end</c> line.</summary>
	[Fact]
	public void Convert_TransitionToUndeclaredEndAndEof_GivesStopAndFinishWithoutAtEnd()
	{
		// Arrange
		string legacy = RuleScaffold("  ^a ${A} -> End", "  ^b ${B} -> EOF");

		// Act
		string text = ConvertText(legacy);

		// Assert
		string[] lines = SplitLines(text);
		Assert.Contains("  match `a {{A}}` then stop", lines);
		Assert.Contains("  match `b {{B}}` then finish", lines);
		Assert.DoesNotContain(lines, static line => line.StartsWith("at-end", StringComparison.Ordinal));
	}

	/// <summary>A declared empty End state disappears and its transitions are <c>stop</c>; a declared empty EOF state becomes <c>at-end discard</c> and its transitions are <c>finish</c> (section 3.3 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_DeclaredEndAndEofStates_GiveStopFinishAndAtEndDiscard()
	{
		// Arrange
		string legacy = Lines(
			@"Value A (\S+)",
			"",
			"Start",
			"  ^a ${A} -> End",
			"  ^b ${A} -> EOF",
			"",
			"End",
			"",
			"EOF");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(
			Converted(
				@"field A `\S+`",
				"",
				"state Start",
				"  match `a {{A}}` then stop",
				"  match `b {{A}}` then finish",
				"",
				"",
				"at-end discard"),
			text);
	}

	/// <summary>An EOF state in the middle of the file writes <c>at-end discard</c> in its place in the source order.</summary>
	[Fact]
	public void Convert_EofHeaderInTheMiddle_WritesAtEndDiscardInPlace()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A} -> Other", "", "EOF", "", "Other", "  ^b ${A}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(
			Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}` then goto Other", "", "at-end discard", "", "state Other", "  match `b {{A}}`"),
			text);
		TemplateParseResult parsed = TextExtractTemplate.Parse(text);
		Assert.True(parsed.Succeeded, Describe(parsed.Diagnostics));
		Assert.Equal(AtEndBehavior.Discard, parsed.Template!.AtEnd);
	}

	/// <summary>Without an EOF state the template keeps the default policy <c>at-end emit</c>.</summary>
	[Fact]
	public void Convert_WithoutEofState_KeepsTheDefaultEndOfInputPolicy()
	{
		// Arrange
		string legacy = RuleScaffold("  ^a ${A}");

		// Act
		TemplateParseResult parsed = TextExtractTemplate.Parse(ConvertText(legacy));

		// Assert
		Assert.True(parsed.Succeeded, Describe(parsed.Diagnostics));
		Assert.Equal(AtEndBehavior.Emit, parsed.Template!.AtEnd);
	}

	/// <summary>A state named like End or EOF but not equal to it (different case, extra letters) is an ordinary state (the names are case-sensitive).</summary>
	/// <param name="name">The state name.</param>
	[Theory]
	[InlineData("End2")]
	[InlineData("EndState")]
	[InlineData("EOFX")]
	[InlineData("Eof")]
	[InlineData("end")]
	public void Convert_StateNamedLikeEndOrEofButNotEqual_IsAnOrdinaryState(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A} -> " + name, "", name, "  ^b ${A}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(
			Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}` then goto " + name, "", "state " + name, "  match `b {{A}}`"),
			text);
	}

	/// <summary>
	/// The words of the format are matched exactly as section 3.1 of docs/dev/textextract/converter-spec.md writes them: an action word in lower case is the name of a state, so
	/// <c>record</c> after the arrow is a transition to the state <c>record</c> and not the record operation.
	/// </summary>
	/// <param name="word">The word after the arrow, which is also the name of the state it targets.</param>
	[Theory]
	[InlineData("record")]
	[InlineData("next")]
	[InlineData("error")]
	[InlineData("continue")]
	[InlineData("noRecord")]
	[InlineData("clear")]
	public void Convert_ActionWordInLowerCase_IsAStateName(string word)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(word);
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A} -> " + word, "", word, "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(
			result,
			Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}` then goto " + word, "", "state " + word, "  match `b`"));
	}

	/// <summary>
	/// A tab inside the pattern or inside the message of <c>Error</c> is copied unchanged (sections 3.3 and 3.7 of docs/dev/textextract/converter-spec.md): the produced rule
	/// keeps both tabs, and the engine's reader accepts them in a pattern literal and in a string literal (sections 2.3.5 and 2.3.6).
	/// </summary>
	[Fact]
	public void Convert_TabsInAPatternAndInAMessage_AreCopiedUnchanged()
	{
		// Arrange
		string legacy = Decode(Lines(@"Value A (\S+)", "", "Start", "  ^a<TAB>b ${A} -> Error \"x<TAB>y\""));

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(
			result,
			Converted(@"field A `\S+`", "", "state Start", Decode("  match `a<TAB>b {{A}}` then abort \"x<TAB>y\"")));
	}

	// ---------------------------------------------------------------- the arrow

	/// <summary>Whitespace before the arrow beyond the one character of the arrow stays in the pattern, and whitespace after it is ignored (section 3.1 of docs/dev/textextract/converter-spec.md, appendix A.4).</summary>
	/// <param name="rule">The legacy rule line, with markers.</param>
	/// <param name="expected">The output rule line.</param>
	[Theory]
	[InlineData("  ^a ${A}<SP>-> Record", "  match `a {{A}}` then emit")]
	[InlineData("  ^a ${A}<SP><SP>-> Record", "  match `a {{A}}<SP>` then emit")]
	[InlineData("  ^a ${A}<SP><SP><SP>-> Record", "  match `a {{A}}<SP><SP>` then emit")]
	[InlineData("  ^a ${A}<TAB>-> Record", "  match `a {{A}}` then emit")]
	[InlineData("  ^a ${A}<SP><TAB>-> Record", "  match `a {{A}}<SP>` then emit")]
	[InlineData("  ^a<SP><SP>${A}<SP>->Record", null)]
	[InlineData("  ^a ${A}<SP>-><SP><SP>Record", "  match `a {{A}}` then emit")]
	[InlineData("  ^a ${A}<SP>-><TAB>Record", "  match `a {{A}}` then emit")]
	public void Convert_WhitespaceAroundTheArrow_StaysInThePatternBeforeIt(string rule, string? expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);
		string legacy = Decode(RuleScaffold(rule));

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		if (expected is null)
		{
			AssertFailed(result, "TX3022 5:1");
			return;
		}

		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		string[] lines = SplitLines(result.Text!);
		Assert.Contains(Decode(expected), lines);
	}

	/// <summary>A <c>-&gt;</c> that is not preceded by a space or a tab is pattern text: the rule keeps it and has no action (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="rule">The legacy rule line.</param>
	/// <param name="expected">The output rule line.</param>
	[Theory]
	[InlineData(@"  ^a\s+->\s+${A}", @"  match `a\s+->\s+{{A}}`")]
	[InlineData("  ^up->mcast ${A}", "  match `up->mcast {{A}}`")]
	[InlineData("  ^Any-->x ${A}", "  match `Any-->x {{A}}`")]
	[InlineData("  ^a${A}->", "  match `a{{A}}->`")]
	[InlineData("  ^a${A}->Record", "  match `a{{A}}->Record`")]
	[InlineData("  ^a${A}-> (x)", "  match `a{{A}}-> (x)`")]
	public void Convert_ArrowWithoutLeadingWhitespace_IsPatternText(string rule, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		string line = ConvertedRuleLine(rule);

		// Assert
		Assert.Equal(expected, line);
	}

	/// <summary>A pattern text arrow does not hide the real arrow of the rule: the whitespace-preceded one is the arrow and the earlier one stays in the pattern.</summary>
	[Fact]
	public void Convert_PatternTextArrowBeforeTheRealArrow_KeepsThePatternTextAndTheAction()
	{
		// Arrange
		string rule = @"  ^a\s+->\s+${A} -> Record";

		// Act
		string line = ConvertedRuleLine(rule);

		// Assert
		Assert.Equal(@"  match `a\s+->\s+{{A}}` then emit", line);
	}

	/// <summary>An arrow with nothing after it, or with blanks only, is a rule without action (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="rule">The legacy rule line, with markers.</param>
	[Theory]
	[InlineData("  ^a ${A} ->")]
	[InlineData("  ^a ${A} -> ")]
	[InlineData("  ^a ${A} -><SP><SP><SP>")]
	[InlineData("  ^a ${A} -><TAB>")]
	[InlineData("  ^a ${A}<TAB>->")]
	public void Convert_ArrowWithoutAction_IsARuleWithoutAction(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);
		string legacy = Decode(RuleScaffold(rule));

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Contains(MATCH_A, SplitLines(result.Text!));
	}

	// ---------------------------------------------------------------- refused actions and arrows

	/// <summary>A text after the arrow that is not an action is TX3024, reported at the line of the rule and nothing else.</summary>
	/// <param name="action">The text after the arrow.</param>
	[Theory]
	[MemberData(nameof(MalformedActions))]
	public void Convert_MalformedAction_IsTx3024(string action)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(action);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold("  ^a ${A} -> " + action));

		// Assert
		AssertFailed(result, "TX3024 5:1");
	}

	/// <summary><c>Continue</c> together with a state is TX3028, not TX3024.</summary>
	/// <param name="action">The text after the arrow.</param>
	[Theory]
	[MemberData(nameof(ContinueWithState))]
	public void Convert_ContinueWithState_IsTx3028(string action)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(action);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold("  ^a ${A} -> " + action));

		// Assert
		AssertFailed(result, "TX3028 5:1");
	}

	/// <summary>An arrow preceded by whitespace and not followed by whitespace or the end of the line is TX3022.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[InlineData("  ^a ${A} ->Record")]
	[InlineData("  ^a ${A} ->(x)")]
	[InlineData("  ^a ${A} ->-")]
	[InlineData("  ^a ${A}\t->Record")]
	[InlineData("  ^a ${A}  ->Record")]
	public void Convert_ArrowNotFollowedByWhitespace_IsTx3022(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3022 5:1");
	}

	/// <summary>Two or more arrows preceded by whitespace are TX3023, also when one of them is not followed by whitespace: several arrows are checked first.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[InlineData("  ^a ${A} -> Next -> Record")]
	[InlineData("  ^a ${A} ->  -> ")]
	[InlineData("  ^a ${A}\t-> Record\t-> Other")]
	[InlineData("  ^a -> x ${A} -> Record")]
	[InlineData("  ^a ${A} ->Record -> x")]
	public void Convert_SeveralArrows_IsTx3023(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3023 5:1");
	}

	/// <summary>A rule line that does not start with <c>^</c> after its indentation is TX3021, whatever else it holds.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[InlineData("  a ${A}")]
	[InlineData("  -> Record")]
	[InlineData("  ${A}")]
	[InlineData("\ta ${A} -> Record")]
	[InlineData(" a")]
	[InlineData("  .*")]
	public void Convert_RuleWithoutCaret_IsTx3021(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3021 5:1");
	}

	/// <summary>An indented line before any state header, or after a blank line, is TX3020, and every such line is reported (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_RuleLinesOutsideAnyBlock_AreAllReported()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "  ^a", "  ^b", "", "Start", "  ^c ${A}", "", "  ^d", "\t^e", "  ^f");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 2:1", "TX3020 3:1", "TX3020 8:1", "TX3020 9:1", "TX3020 10:1");
	}

	/// <summary>The place of a rule line is its first check: a rule outside a block is TX3020 even when it is also malformed in every other way.</summary>
	[Fact]
	public void Convert_RuleLineOutsideABlock_IsTx3020BeforeAnyOtherCheck()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A}", "", "  not a rule $A ->x -> y -> z");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 6:1");
	}

	/// <summary>A rule under an EOF or End state is TX3013: the state of the rule is checked right after its place and before anything else, and every such rule is reported.</summary>
	/// <param name="state">The reserved state.</param>
	[Theory]
	[InlineData("EOF")]
	[InlineData("End")]
	public void Convert_RuleUnderReservedState_IsTx3013BeforeAnyOtherCheck(string state)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(state);
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A}", "", state, "  not a rule $A -> x -> y", "  ^b ${Z}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3013 7:1", "TX3013 8:1");
	}
}
