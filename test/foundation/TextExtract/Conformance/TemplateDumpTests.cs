// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Checks the dump helper on small templates that use every option and action, so the golden file of the bundle is not the only witness of the format: the exact lines, the escaping of strings, the refusal of a template and the
/// determinism of the text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateDumpTests
{
	// The expected dumps are written with one tab for each level of nesting, because the format check of the repository refuses a blank after a tab or at the start of a line; the dump nests by two blanks.
	private static string Dump(string raw)
	{
		StringBuilder builder = new();
		foreach (string line in Lf(raw).Split('\n'))
		{
			int tabs = line.Length - line.TrimStart('\t').Length;
			builder.Append(' ', tabs * 2).Append(line, tabs, line.Length - tabs).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>
	/// Every field option, every record action and every flow action show up in the dump, in the order of the template: a key and required field, a collected field with an empty placeholder, a collected required field with
	/// a placeholder, a carried field, a backfilled field, the discard policy, a goto, a fall-through, a reset, a reset-all with a stop, a finish, an abort without and with a text, and a rule that only the backtracking engine can run
	/// (no screen, and the info TX0310 at its position).
	/// </summary>
	[Fact]
	public void Render_TemplateWithEveryOptionAndAction_ListsFieldsStatesAndRulesInOrder()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"",
			"field NAME `\\S+` key required",
			"field TAGS `\\w+` collect placeholder \"\"",
			"field ITEM `\\d+` collect required placeholder \"n/a\"",
			"field NOTE `.+` carry",
			"field AGE `\\d+` backfill",
			"at-end discard",
			"",
			"state Start",
			"  match `^{{NAME}}$` then emit, goto Done",
			"  match `t:{{TAGS}}` then fall-through",
			"  match `i:{{ITEM}}` then reset",
			"  match `all` then reset-all, stop",
			"  match `(?=x)y` then finish",
			"  match `bad` then abort",
			"  match `worse` then abort \"stop here\"",
			"",
			"state Done",
			"  match `{{NAME}}-{{NOTE}} {{AGE}}` then finish");
		string expected = Dump("""
			result: succeeded
			at-end: discard
			rules: 8
			backtracking-rules: 1
			keys: "NAME"
			fields: 5
				field 1 "NAME" pattern "\\S+" carry=no backfill=no collect=no required=yes key=yes placeholder=none
				field 2 "TAGS" pattern "\\w+" carry=no backfill=no collect=yes required=no key=no placeholder=""
				field 3 "ITEM" pattern "\\d+" carry=no backfill=no collect=yes required=yes key=no placeholder="n/a"
				field 4 "NOTE" pattern ".+" carry=yes backfill=no collect=no required=no key=no placeholder=none
				field 5 "AGE" pattern "\\d+" carry=no backfill=yes collect=no required=no key=no placeholder=none
			states: 2
				state 1 "Start" rules=7
					rule 1 line 11 screen=yes record=emit flow=goto "Done"
						pattern "\\A(?:^(?<NAME>\\S+)$)"
						captures "NAME"=1
					rule 2 line 12 screen=yes record=none flow=fall-through
						pattern "\\A(?:t:(?<TAGS>\\w+))"
						captures "TAGS"=1
					rule 3 line 13 screen=yes record=reset flow=none
						pattern "\\A(?:i:(?<ITEM>\\d+))"
						captures "ITEM"=1
					rule 4 line 14 screen=yes record=reset-all flow=stop
						pattern "\\A(?:all)"
						captures none
					rule 5 line 15 screen=no record=none flow=finish
						pattern "\\A(?:(?=x)y)"
						captures none
					rule 6 line 16 screen=yes record=none flow=abort
						pattern "\\A(?:bad)"
						captures none
					rule 7 line 17 screen=yes record=none flow=abort "stop here"
						pattern "\\A(?:worse)"
						captures none
				state 2 "Done" rules=1
					rule 1 line 20 screen=yes record=none flow=finish
						pattern "\\A(?:(?<NAME>\\S+)-(?<NOTE>.+) (?<AGE>\\d+))"
						captures "NAME"=1, "NOTE"=2, "AGE"=3
			diagnostics: 1
				TX0310 Info 15:9
			""");

		// Act
		string dump = TemplateDump.Render(source);

		// Assert
		Assert.Equal(expected, dump);
	}

	/// <summary>A state that no rule goes to is a warning of a template that still reads; the dump lists the warning with its code and position and not its message.</summary>
	[Fact]
	public void Render_TemplateWithAnOrphanState_ListsTheWarningWithItsPosition()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"",
			"field A `x`",
			"",
			"state Start",
			"  match `{{A}}`",
			"",
			"state Orphan",
			"  match `.`");

		// Act
		string dump = TemplateDump.Render(source);

		// Assert
		Assert.StartsWith("result: succeeded\n", dump, StringComparison.Ordinal);
		Assert.EndsWith("diagnostics: 1\n  TX0206 Warning 8:7\n", dump, StringComparison.Ordinal);
		Assert.DoesNotContain("never the target", dump, StringComparison.Ordinal);
	}

	/// <summary>A template the engine refuses has no fields, states or counts to show: the dump is the failed result and the diagnostics with their positions.</summary>
	[Fact]
	public void Render_RefusedTemplate_ListsTheFailedResultAndTheDiagnostics()
	{
		// Arrange
		string source = "textextract 0\n";

		// Act
		string dump = TemplateDump.Render(source);

		// Assert
		Assert.StartsWith("result: failed\ndiagnostics: ", dump, StringComparison.Ordinal);
		Assert.Contains("\n  TX0003 Error 1:13\n", dump, StringComparison.Ordinal);
		Assert.DoesNotContain("states:", dump, StringComparison.Ordinal);
	}

	/// <summary>
	/// A quote and a character outside printable ASCII in a pattern are escaped, so the dump stays on one ASCII line per item; the regular-expression escape <c>\u00e9</c>, which is text and not the character, keeps its
	/// backslash doubled, so the two cannot be told apart by accident.
	/// </summary>
	[Fact]
	public void Render_PatternWithAQuoteAndANonAsciiCharacter_EscapesBothAndKeepsARegexEscapeApart()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"",
			"field WORD `caf\u00E9\"`",
			"field LITERAL `\\u00e9`",
			"",
			"state Start",
			"  match `{{WORD}} {{LITERAL}}`");

		// Act
		string dump = TemplateDump.Render(source);

		// Assert
		Assert.Contains("field 1 \"WORD\" pattern \"caf\\u00E9\\\"\" ", dump, StringComparison.Ordinal);
		Assert.Contains("field 2 \"LITERAL\" pattern \"\\\\u00e9\" ", dump, StringComparison.Ordinal);
		Assert.All(dump.Split('\n'), static line => Assert.True(line.All(static character => character is >= ' ' and <= '~'), "Not printable ASCII: " + line));
	}

	/// <summary>The dump is a function of the template text: two readings of the same text, and the text and its result, give the same dump.</summary>
	[Fact]
	public void Render_SameTemplateRepeatedly_GivesTheSameDump()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"",
			"field A `\\d+` collect",
			"",
			"state Start",
			"  match `{{A}}` then emit");

		// Act
		string first = TemplateDump.Render(source);
		string second = TemplateDump.Render(source);
		string fromResult = TemplateDump.Render(TextExtractTemplate.Parse(source));

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first, fromResult);
	}

	/// <summary>The helper refuses a missing text and a missing result.</summary>
	[Fact]
	public void Render_Null_Throws()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>(static () => TemplateDump.Render((string)null!));
		Assert.Throws<ArgumentNullException>(static () => TemplateDump.Render((TemplateParseResult)null!));
	}

	/// <summary>A string is quoted so that one item is one ASCII line: backslash, quote, line ends and tab have their escapes, any other character outside printable ASCII is <c>\uXXXX</c>.</summary>
	/// <param name="text">The text to quote.</param>
	/// <param name="expected">The quoted text.</param>
	[Theory]
	[InlineData("", "\"\"")]
	[InlineData("plain text", "\"plain text\"")]
	[InlineData("a\\b", "\"a\\\\b\"")]
	[InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
	[InlineData("a\nb\rc\td", "\"a\\nb\\rc\\td\"")]
	[InlineData("\u0001\u007F", "\"\\u0001\\u007F\"")]
	[InlineData("caf\u00E9", "\"caf\\u00E9\"")]
	[InlineData("\uD83D\uDE00", "\"\\uD83D\\uDE00\"")]
	public void Quote_Text_EscapesWhatWouldBreakALine(string text, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		string quoted = TemplateDump.Quote(text);

		// Assert
		Assert.Equal(expected, quoted);
	}
}
