// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

public sealed partial class TemplateImportPatternTests
{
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
