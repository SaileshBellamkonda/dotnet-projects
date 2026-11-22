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
public sealed class TemplateImportPatternTests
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

	/// <summary>The untranslatable constructs of section 3.4 of docs/dev/textextract/converter-spec.md, as they stand in a rule pattern or in a value body.</summary>
	public static TheoryData<string> UntranslatableConstructs => new()
	{
		"(?P<x>b)",
		"(?P=x)",
		@"\1",
		@"\9",
		@"(a)\1",
		@"\Z",
		@"\U",
		@"\N",
		"(?i)",
		"(?m)",
		"(?s)",
		"(?x)",
		"(?i:b)",
		"(?-i:b)",
		"(?>b)",
		"(?(1)a|b)",
		"b*+",
		"b++",
		"b?+",
		"b{2,3}+",
		"[[:alpha:]]",
		"[a[b]",
		"[a&&b]",
		"[a||b]",
		"[a~~b]",
		"[a--b]",
	};

	/// <summary>The reference problems of a pattern that are TX3025: a misused dollar.</summary>
	public static TheoryData<string> MisusedDollars => new()
	{
		"  ^a $A",
		"  ^a $",
		"  ^a $ b",
		"  ^a ${A}$",
		"  ^a $$$",
		"  ^a ${",
		"  ^a ${A",
		"  ^a $(x)",
		"  ^a $-",
		@"  ^a \${A}",
		@"  ^a\\\${A}",
		@"  ^a \$A",
		"  ^[${A}] $x",
	};

	/// <summary>The reference problems of a pattern that are TX3026: a reference to a name that is not declared exactly so.</summary>
	public static TheoryData<string> UndeclaredReferences => new()
	{
		"  ^a ${Z}",
		"  ^a ${a}",
		"  ^a ${AB}",
		"  ^a ${ A }",
		"  ^a ${A B}",
		"  ^a ${A}${Z}",
		"  ^a ${Z}${A}",
		"  ^[${Z}]",
		"  ^[${A}] ${Z}",
	};

	/// <summary>
	/// The rule patterns that hold a field reference inside a character class (section 3.4 of docs/dev/textextract/converter-spec.md): the class starts at <c>[</c>, an optional
	/// <c>^</c> and a <c>]</c> that comes first are members, an escaped bracket is skipped, and a class that is never closed runs to the
	/// end of the pattern.
	/// </summary>
	public static TheoryData<string> ReferencesInsideAClass => new()
	{
		"  ^[${A}]",
		"  ^[^${A}]",
		"  ^x[^a-c${A}]",
		"  ^[]${A}]",
		"  ^[^]${A}]",
		"  ^[{${A}]",
		"  ^[a${A}",
		@"  ^[\]${A}]",
		"  ^[a-${A}]",
		"  ^(?:[${A}])",
		"  ^[${A}${B}]",
		"  ^${A}[${B}]",
		"  ^[a]b[${B}]",
		"  ^[a]${B}[${A}]",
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

	// ---------------------------------------------------------------- untranslatable constructs

	/// <summary>A construct of the untranslatable list in a rule pattern is TX3029 at the line of the rule, and the line is dropped.</summary>
	/// <param name="construct">The construct.</param>
	[Theory]
	[MemberData(nameof(UntranslatableConstructs))]
	public void Convert_UntranslatableConstructInARule_IsTx3029(string construct)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(construct);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold("  ^a ${A} " + construct));

		// Assert
		AssertFailed(result, "TX3029 5:1");
	}

	/// <summary>The same constructs in the body of a value are TX3029 at the Value line, and the value is remembered as rejected: its reference is not reported again.</summary>
	/// <param name="construct">The construct.</param>
	[Theory]
	[MemberData(nameof(UntranslatableConstructs))]
	public void Convert_UntranslatableConstructInAValueBody_IsTx3029AtTheValueLine(string construct)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(construct);
		string legacy = Lines(@"Value A (\S+" + construct + ")", "", "Start", "  ^a ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3029 1:1");
	}

	/// <summary>The same constructs in the suffix of a value are TX3029 at the Value line too.</summary>
	/// <param name="construct">The construct.</param>
	[Theory]
	[MemberData(nameof(UntranslatableConstructs))]
	public void Convert_UntranslatableConstructInAValueSuffix_IsTx3029AtTheValueLine(string construct)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(construct);
		string legacy = Lines(@"Value A (\S+)(?:" + construct + ")", "", "Start", "  ^a ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3029 1:1");
	}

	/// <summary>An untranslatable construct is found wherever it stands in the pattern, also behind text and references, and in a class.</summary>
	[Fact]
	public void Convert_UntranslatableConstructBehindOtherText_IsStillFound()
	{
		// Arrange
		string legacy = RuleScaffold(
			@"  ^abc ${A} \s+ ${B} (?P<x>q)",
			"  ^[a-z]+ [[:digit:]]",
			@"  ^(a|b)+ \1");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3029 5:1", "TX3029 6:1", "TX3029 7:1");
	}

	/// <summary>
	/// A field reference inside a character class of a rule pattern is TX3029 at the line of the rule (section 6.5 and sections 3.3 step 7 and
	/// 3.4 of docs/dev/textextract/converter-spec.md): the converted <c>[{{A}}]</c> would silently mean a class of ordinary characters, not the capture.
	/// </summary>
	/// <param name="rule">The legacy rule line, which references <c>A</c> or <c>B</c> inside a class.</param>
	[Theory]
	[MemberData(nameof(ReferencesInsideAClass))]
	public void Convert_ReferenceInsideAClass_IsTx3029(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3029 5:1");
	}

	/// <summary>The body of a value has no reference syntax: the text <c>${A}</c> inside a class of a body is ordinary text and the value is accepted (section 3.3 of docs/dev/textextract/converter-spec.md, E.TX3029.c).</summary>
	[Fact]
	public void Convert_ReferenceTextInsideAClassOfAValueBody_IsOrdinaryText()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "Value B ([${A}])", "", "Start", "  ^a ${A}", "  ^b ${B}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(
			result,
			Converted(@"field A `\S+`", "field B `[${A}]`", "", "state Start", "  match `a {{A}}`", "  match `b {{B}}`"));
	}

	/// <summary>
	/// A reference to a value that was rejected earlier is not reported as undeclared (section 3.6 of docs/dev/textextract/converter-spec.md), so inside a class it is the
	/// untranslatable construct: the Value line keeps its own code and the rule is TX3029 (section 3.4 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	[Fact]
	public void Convert_ReferenceToARejectedValueInsideAClass_IsTx3029()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", @"Value Bogus B (\S+)", "", "Start", "  ^a ${A}", "  ^[${B}]");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3004 2:1", "TX3029 6:1");
	}

	/// <summary>Only the first construct found is reported: a rule with a reference inside a class and a named group gives one TX3029.</summary>
	[Fact]
	public void Convert_ReferenceInsideAClassAndAnotherConstruct_ReportsTheRuleOnce()
	{
		// Arrange
		string legacy = RuleScaffold("  ^[${A}] (?P<x>b)");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3029 5:1");
		Assert.Single(result.Diagnostics);
	}

	/// <summary>A construct that is not on either list is not examined by the importer: the verification parse decides, and a spelling of the platform passes unchanged.</summary>
	[Fact]
	public void Convert_PlatformSpellingThatThePythonDialectRejects_PassesUnchanged()
	{
		// Arrange
		string[] rules = [@"  ^a\z", @"  ^b\e", @"  ^\p{L}+ ${A}"];

		// Act
		string text = ConvertText(RuleScaffold(rules));

		// Assert
		string[] lines = SplitLines(text);
		Assert.Contains(@"  match `a\z`", lines);
		Assert.Contains(@"  match `b\e`", lines);
		Assert.Contains(@"  match `\p{L}+ {{A}}`", lines);
	}

	/// <summary>
	/// A named group written in the platform spelling passes the importer (it is on neither list) and is refused by the verification
	/// parse as a capture other than a reference: no TX3xxx code, the reader's TX0304, and no text.
	/// </summary>
	[Fact]
	public void Convert_PlatformNamedGroup_IsRefusedByTheVerificationParse()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a (?<x>b) ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX0304 6:9");
	}

	// ---------------------------------------------------------------- references

	/// <summary>A misused dollar (<c>$NAME</c>, a lone dollar, an unclosed <c>${</c>, a reference behind a backslash) is TX3025.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[MemberData(nameof(MisusedDollars))]
	public void Convert_MisusedDollar_IsTx3025(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3025 5:1");
	}

	/// <summary>A reference to a name that is not declared exactly so (case included) is TX3026.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[MemberData(nameof(UndeclaredReferences))]
	public void Convert_UndeclaredReference_IsTx3026(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3026 5:1");
	}

	/// <summary>The first reference problem in the text decides the code: a misused dollar before an undeclared reference is TX3025, the other order TX3026; one error for the line (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_TwoReferenceProblemsInOneRule_ReportTheFirstOne()
	{
		// Arrange
		string[] rules = ["  ^a $x ${Z}", "  ^b ${Z} $x", "  ^c ${Y} ${Z}"];

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rules));

		// Assert
		AssertFailed(result, "TX3025 5:1", "TX3026 6:1", "TX3026 7:1");
	}

	/// <summary>A reference to a value that was rejected is not reported (no TX3026) and converts without suffix; the rejected value is reported once.</summary>
	/// <param name="valueLine">A Value line that is rejected for an error whose cascade is suppressed (section 3.6 of docs/dev/textextract/converter-spec.md).</param>
	/// <param name="code">The code of the Value line.</param>
	[Theory]
	[InlineData(@"Value Bogus A (\S+)", "TX3004")]
	[InlineData(@"Value Key,Key A (\S+)", "TX3005")]
	[InlineData(@"Value A (\S+", "TX3006")]
	[InlineData(@"Value 1A (\S+)", "TX3008")]
	[InlineData(@"Value A (\S+)(?P<x>b)", "TX3029")]
	public void Convert_ReferenceToARejectedValue_IsNotReportedAgain(string valueLine, string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(valueLine);
		ArgumentNullException.ThrowIfNull(code);
		string name = valueLine.Contains("1A", StringComparison.Ordinal) ? "1A" : "A";
		string legacy = Lines(valueLine, @"Value B (\S+)", "", "Start", "  ^a ${" + name + "} ${B}", "  ^b ${B}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, code + " 1:1");
	}

	/// <summary>A value rejected for TX3003, TX3002 or TX3007 leaves nothing behind: a reference to a name that was not read is TX3026.</summary>
	[Fact]
	public void Convert_ReferenceToAValueThatLeftNothingBehind_IsTx3026()
	{
		// Arrange
		string legacy = Lines("Value A", @"Value B (\S+)", "", "Start", "  ^a ${A} ${B}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3003 1:1", "TX3026 5:1");
	}

	/// <summary>A reference to the same value twice in one rule passes the importer and is refused by the verification parse as TX0307 at the pattern.</summary>
	[Fact]
	public void Convert_SameValueTwiceInOneRule_IsRefusedByTheVerificationParse()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A} ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX0307 6:9");
	}

	/// <summary>
	/// A pattern that the importer accepts and the engine's reader refuses is reported by the verification parse, never by a TX3xxx code
	/// (section 3.6 of docs/dev/textextract/converter-spec.md): a lone backslash at the end, an unbalanced group, an unterminated class. The position is the opening backtick of the
	/// rule in the produced text.
	/// </summary>
	/// <param name="pattern">The rule pattern after the caret, which references <c>A</c>.</param>
	[Theory]
	[InlineData(@"${A}a\")]
	[InlineData("${A}(b")]
	[InlineData("${A})b")]
	[InlineData("${A}[a")]
	public void Convert_PatternTheReaderRefuses_IsReportedByTheVerificationParse(string pattern)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(pattern);
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^" + pattern);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX0301 6:9");
	}

	/// <summary>A control character inside a pattern passes the importer and is refused by the verification parse as TX0005 at the character, in the produced text.</summary>
	[Fact]
	public void Convert_ControlCharacterInAPattern_IsReportedByTheVerificationParse()
	{
		// Arrange
		char control = (char)1;
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^x" + control + "y", "  ^a ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX0005 6:11");
	}
}
