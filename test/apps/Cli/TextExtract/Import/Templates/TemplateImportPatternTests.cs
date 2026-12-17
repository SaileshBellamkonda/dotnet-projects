// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the translation of the pattern of a rule and of a value (sections 3.3 and 3.4 of docs/dev/textextract/converter-spec.md, appendix A.3): the leading caret, the
/// dollar and reference rules, the brace rules, the table of constructs that pass unchanged, the list of constructs that are
/// refused as untranslatable (TX3029), and the reference problems (TX3025, TX3026).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateImportPatternTests
{
	/// <summary>The pattern rows: the legacy rule line and the pattern literal (without the backticks) it becomes.</summary>
	public static TheoryData<string, string> PatternCases => new()
	{
		// the leading caret and plain text
		{ "  ^abc", "abc" },
		{ "  ^a ${A}", "a {{A}}" },
		{ "  ^${A}", "{{A}}" },
		{ "  ^", "" },
		{ "  ^  ", "" },
		{ "  ^  a", "  a" },
		{ "  ^^a", "^a" },
		{ "  ^a^b", "a^b" },
		{ "  ^a|^b", "a|^b" },
		{ "  ^a|b ${A}", "a|b {{A}}" },
		{ "  ^(a|)b", "(a|)b" },
		{ "  ^(?:a|b)(c)", "(?:a|b)(c)" },
		// the dollar rules
		{ "  ^$$", "$" },
		{ "  ^a$$", "a$" },
		{ "  ^a ${A}$$", "a {{A}}$" },
		{ "  ^a $$b", "a $b" },
		{ "  ^a$$$$", "a$$" },
		{ "  ^a $${A}", "a ${A}" },
		{ @"  ^a\$$", @"a\$" },
		{ @"  ^a\\$$", @"a\\$" },
		{ @"  ^a\\${A}", @"a\\{{A}}" },
		// references and quantifiers after them
		{ "  ^a ${A}${B}", "a {{A}}{{B}}" },
		{ "  ^a ${A}?", "a {{A}}?" },
		{ "  ^a ${A}*", "a {{A}}*" },
		{ "  ^a ${A}+", "a {{A}}+" },
		{ "  ^a ${A}{2}", "a {{A}}{2}" },
		{ "  ^a ${A}{1,3}", "a {{A}}{1,3}" },
		{ "  ^(?:${A}|${B})", "(?:{{A}}|{{B}})" },
		{ "  ^a ${A}\\s+${B}$$", "a {{A}}\\s+{{B}}$" },
		// braces that touch a reference or another brace
		{ "  ^a{{b}", @"a\{{b}" },
		{ "  ^x{${A}}", @"x\{{{A}}}" },
		{ @"  ^\{${A}}", @"\{{{A}}}" },
		{ "  ^x{${A}}${B}", @"x\{{{A}}}{{B}}" },
		{ "  ^a{b}", "a{b}" },
		{ "  ^a]b", "a]b" },
		{ "  ^a}b", "a}b" },
		{ "  ^a{b", "a{b" },
		{ "  ^a{2}", "a{2}" },
		{ "  ^a{2,}", "a{2,}" },
		{ "  ^a{1,3}", "a{1,3}" },
		// the brace quantifier without lower bound
		{ "  ^a{,3}", "a{0,3}" },
		{ "  ^a{,12}", "a{0,12}" },
		{ "  ^a{,3}${A}{,2}", "a{0,3}{{A}}{0,2}" },
		{ "  ^(ab){,3}", "(ab){0,3}" },
		{ "  ^a{,}", "a{,}" },
		{ "  ^a{,x}", "a{,x}" },
		{ "  ^a{,3", "a{,3" },
		{ "  ^[a{,3}]", "[a{,3}]" },
		{ "  ^[^a{,3}]", "[^a{,3}]" },
		{ "  ^[]{,3}]b{,2}", "[]{,3}]b{0,2}" },
		{ "  ^[^]{,3}]b{,2}", "[^]{,3}]b{0,2}" },
		{ @"  ^\[{,3}", @"\[{0,3}" },
		{ @"  ^[\]{,3}]", @"[\]{,3}]" },
		{ @"  ^[\]]{,3}", @"[\]]{0,3}" },
		// the backtick is doubled
		{ "  ^a`b", "a``b" },
		{ "  ^`${A}`", "``{{A}}``" },
		// escapes and classes pass unchanged
		{ @"  ^a\.b\\c", @"a\.b\\c" },
		{ @"  ^\d\D\s\S\w\W\t\b", @"\d\D\s\S\w\W\t\b" },
		{ @"  ^\.\/\-\""\<\>\!\#\&\%\;\=\,\:\'\{\}\[\]\(\)\|\*\+\?\^${A}", @"\.\/\-\""\<\>\!\#\&\%\;\=\,\:\'\{\}\[\]\(\)\|\*\+\?\^{{A}}" },
		{ @"  ^[^\s]+${A}", @"[^\s]+{{A}}" },
		{ @"  ^[0-9a-f]+${A}", @"[0-9a-f]+{{A}}" },
		{ @"  ^[\w\.]+${A}", @"[\w\.]+{{A}}" },
		{ @"  ^[]a]+${A}", @"[]a]+{{A}}" },
		{ @"  ^[^]a]+${A}", @"[^]a]+{{A}}" },
		{ @"  ^[A-z]+${A}", @"[A-z]+{{A}}" },
		{ @"  ^[a-]+${A}", @"[a-]+{{A}}" },
		{ @"  ^[-a]+${A}", @"[-a]+{{A}}" },
		{ @"  ^[&|~]+${A}", @"[&|~]+{{A}}" },
		{ @"  ^[\1]${A}", @"[\1]{{A}}" },
		{ @"  ^[\[]+${A}", @"[\[]+{{A}}" },
		{ @"  ^[a\]]+${A}", @"[a\]]+{{A}}" },
		// a reference next to a class is a reference; an escaped bracket opens no class and a literal dollar is no reference
		{ @"  ^\[${A}]", @"\[{{A}}]" },
		{ "  ^[$${A}]", "[${A}]" },
		{ "  ^[a]${A}[b]", "[a]{{A}}[b]" },
		// a brace is judged on its own, also inside a class
		{ "  ^[{{a]${A}", @"[\{{a]{{A}}" },
		{ "  ^#a # b ${A}", "#a # b {{A}}" },
		{ "  ^a-b ${A}", "a-b {{A}}" },
		{ "  ^a--b ${A}", "a--b {{A}}" },
		{ "  ^a&&b ${A}", "a&&b {{A}}" },
		{ "  ^a||b ${A}", "a||b {{A}}" },
		{ @"  ^a\\1${A}", @"a\\1{{A}}" },
		{ @"  ^a\\Z${A}", @"a\\Z{{A}}" },
		{ @"  ^a\\U${A}", @"a\\U{{A}}" },
		// quantifiers, lazy and not possessive
		{ @"  ^a*${A}", "a*{{A}}" },
		{ @"  ^a+?${A}", "a+?{{A}}" },
		{ @"  ^a*?${A}", "a*?{{A}}" },
		{ @"  ^a??${A}", "a??{{A}}" },
		{ @"  ^a{2,3}?${A}", "a{2,3}?{{A}}" },
		{ @"  ^.*?${A}", ".*?{{A}}" },
		{ @"  ^.+?${A}", ".+?{{A}}" },
		{ @"  ^(a+)+${A}", "(a+)+{{A}}" },
		{ @"  ^a\++${A}", @"a\++{{A}}" },
		{ @"  ^a\*+${A}", @"a\*+{{A}}" },
		{ @"  ^a\?+${A}", @"a\?+{{A}}" },
		{ @"  ^[+*?]+${A}", "[+*?]+{{A}}" },
		// look-around, comment groups and spellings of the platform
		{ "  ^a(?=b)${A}", "a(?=b){{A}}" },
		{ "  ^a(?!b)${A}", "a(?!b){{A}}" },
		{ "  ^(?<=a)b${A}", "(?<=a)b{{A}}" },
		{ "  ^(?<!a)b${A}", "(?<!a)b{{A}}" },
		{ "  ^a(?#note)${A}", "a(?#note){{A}}" },
		{ @"  ^a\z${A}", @"a\z{{A}}" },
		{ @"  ^a\e${A}", @"a\e{{A}}" },
		{ @"  ^\p{L}+${A}", @"\p{L}+{{A}}" },
	};

	/// <summary>The value lines whose first group becomes the pattern of the field: the legacy value line and the field line.</summary>
	public static TheoryData<string, string> ValueBodyCases => new()
	{
		{ @"Value A (\S+)", @"field A `\S+`" },
		{ @"Value A (\S+)   ", @"field A `\S+`" },
		{ @"Value A (\S+ \d+)", @"field A `\S+ \d+`" },
		{ "Value A ((a|b)c)", "field A `(a|b)c`" },
		{ "Value A (a|b|)", "field A `a|b|`" },
		{ "Value A (.*?)", "field A `.*?`" },
		{ @"Value A ([()]+)", "field A `[()]+`" },
		{ @"Value A ([)]+)", "field A `[)]+`" },
		{ @"Value A ([(]+)", "field A `[(]+`" },
		{ @"Value A ([]a)]+)", "field A `[]a)]+`" },
		{ @"Value A ([^]a)]+)", "field A `[^]a)]+`" },
		{ @"Value A ([\]]+)", @"field A `[\]]+`" },
		{ @"Value A (\)+)", @"field A `\)+`" },
		{ @"Value A (\(+)", @"field A `\(+`" },
		{ @"Value A (\\)", @"field A `\\`" },
		{ @"Value A (\\\))", @"field A `\\\)`" },
		{ "Value A (a`b)", "field A `a``b`" },
		{ @"Value A (\S+$)", @"field A `\S+$`" },
		{ @"Value A (^\S+)", @"field A `^\S+`" },
		{ @"Value A (\d{,2})", @"field A `\d{0,2}`" },
		{ @"Value A ([a{,2}]x{,2})", @"field A `[a{,2}]x{0,2}`" },
		{ "Value A ([{{a]+)", @"field A `[\{{a]+`" },
		{ @"Value A (\d{1,3}(\.\d{1,3}){3})", @"field A `\d{1,3}(\.\d{1,3}){3}`" },
		{ @"Value A ((?:a|b)+)", "field A `(?:a|b)+`" },
		{ @"Value A (\S+(?=\s))", @"field A `\S+(?=\s)`" },
		{ @"Value  A  (\S+)", @"field A `\S+`" },
		{ "Value\tA\t(\\S+)", @"field A `\S+`" },
	};

	// ---------------------------------------------------------------- translation

	/// <summary>
	/// Every row of the rule-pattern translation of sections 3.3 and 3.4 of docs/dev/textextract/converter-spec.md converts to the pattern literal listed: the leading caret is
	/// dropped, <c>$$</c> becomes <c>$</c>, a reference becomes <c>{{NAME}}</c>, a brace that touches a reference or a brace is escaped,
	/// <c>{,m}</c> outside a class becomes <c>{0,m}</c>, a backtick is doubled and everything else is copied.
	/// </summary>
	/// <param name="rule">The legacy rule line.</param>
	/// <param name="literal">The pattern literal without the backticks.</param>
	[Theory]
	[MemberData(nameof(PatternCases))]
	public void Convert_RulePattern_FollowsTheTranslationRules(string rule, string literal)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);
		ArgumentNullException.ThrowIfNull(literal);

		// Act
		string line = ConvertedRuleLine(rule);

		// Assert
		Assert.Equal("  match `" + literal + "`", line);
	}

	/// <summary>The body of a value is the content of its first group, with the same brace rewrite, a doubled backtick and no other change.</summary>
	/// <param name="valueLine">The legacy Value line.</param>
	/// <param name="fieldLine">The field line.</param>
	[Theory]
	[MemberData(nameof(ValueBodyCases))]
	public void Convert_ValueBody_IsTheContentOfTheFirstGroup(string valueLine, string fieldLine)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(valueLine);
		ArgumentNullException.ThrowIfNull(fieldLine);
		string legacy = Lines(valueLine, "", "Start", "  ^a ${A}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(fieldLine, "", "state Start", "  match `a {{A}}`"), text);
	}

	/// <summary>The text after the first group is the suffix of the value and is repeated after every reference, in every rule, and not after the references of other values (section 3.3 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_ValueSuffix_IsRepeatedAfterEveryReference()
	{
		// Arrange
		string legacy = Lines(
			@"Value A (\S+)(?=\s)",
			@"Value B (\d+)",
			"",
			"Start",
			"  ^a ${A}",
			"  ^b ${A} ${B}x",
			"  ^c ${B}${A}",
			"  ^d ${B}");

		// Act
		string text = ConvertText(legacy);

		// Assert
		string expected = Converted(
			@"field A `\S+`",
			@"field B `\d+`",
			"",
			"state Start",
			@"  match `a {{A}}(?=\s)`",
			@"  match `b {{A}}(?=\s) {{B}}x`",
			@"  match `c {{B}}{{A}}(?=\s)`",
			"  match `d {{B}}`");
		Assert.Equal(expected, text);
	}

	/// <summary>
	/// The suffix of a value is reported once, as TX3052 at the Value line, however often the value is referenced; a value without
	/// suffix is not reported.
	/// </summary>
	[Fact]
	public void Convert_ValueWithSuffixReferencedOften_ReportsTx3052Once()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)(?=\s)", @"Value B (\d+)", "", "Start", "  ^a ${A}", "  ^b ${A}${B}", "  ^c ${B} ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Diagnostic[] suffix = [.. result.Diagnostics.Where(static diagnostic => diagnostic.Code == "TX3052")];
		Diagnostic only = Assert.Single(suffix);
		Assert.Equal(DiagnosticSeverity.Info, only.Severity);
		Assert.Equal(1, only.Line);
		Assert.Equal(1, only.Column);
	}

	/// <summary>The suffix of a value is translated like any pattern: <c>{,m}</c> is rewritten in it, outside a class only, and each occurrence is reported at the Value line.</summary>
	[Fact]
	public void Convert_ValueSuffixWithBraceQuantifier_IsRewrittenAndReportedPerOccurrence()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)(?:x{,2}|y{,3}|[z{,4}])", "", "Start", "  ^a ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(
			result,
			Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}(?:x{0,2}|y{0,3}|[z{,4}])`"),
			"TX3051 1:1",
			"TX3051 1:1",
			"TX3052 1:1");
	}

	/// <summary>Each occurrence of <c>{,m}</c> is reported once at the line of the legacy source it comes from, in a rule pattern as in a value body.</summary>
	[Fact]
	public void Convert_BraceQuantifiers_AreReportedOncePerOccurrenceAtTheirLine()
	{
		// Arrange
		string legacy = Lines(@"Value A (a{,1}b{,2})", "", "Start", "  ^x{,3}y{,4}${A}", "  ^plain", "  ^z{,5}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(
			result,
			Converted(
				@"field A `a{0,1}b{0,2}`",
				"",
				"state Start",
				"  match `x{0,3}y{0,4}{{A}}`",
				"  match `plain`",
				"  match `z{0,5}`"),
			"TX3051 1:1",
			"TX3051 1:1",
			"TX3051 4:1",
			"TX3051 4:1",
			"TX3051 6:1");
	}
}
