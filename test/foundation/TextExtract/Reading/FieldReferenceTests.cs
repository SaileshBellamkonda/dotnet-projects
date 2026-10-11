// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the field references and escaping inside patterns (section 2.6 of the TextExtract specification): the reference scan, escape pairs, character classes,
/// quantifiers after a reference, the one-problem-per-literal rule and the references that count as uses of a field.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FieldReferenceTests
{
	/// <summary>
	/// Rule patterns for the template with the fields <c>OK</c> and <c>X</c> (<c>OK</c> is used by an earlier rule, the pattern is
	/// the rule on line 6), each with the diagnostics of the whole template joined by a bar. The field <c>X</c> is declared on line 3.
	/// </summary>
	public static TheoryData<string, string> RulePatterns =>
		new()
		{
			{ "{{X}}", string.Empty },
			{ "a{{X}}b", string.Empty },
			{ "\\{{{X}}}", string.Empty },
			{ "flags=\\{{{X}}}", string.Empty },
			{ "\\\\{{X}}", string.Empty },
			{ "[{{]{{X}}", string.Empty },
			{ "{{X}}[{{]", string.Empty },
			{ "[]{{X}}]", "TX0112 3:7" },
			{ "[^]{{X}}]", "TX0112 3:7" },
			{ "[\\]{{X}}]", "TX0112 3:7" },
			{ "\\{{X}}", "TX0112 3:7" },
			{ "{{X}}?", string.Empty },
			{ "{{X}}*", string.Empty },
			{ "{{X}}+", string.Empty },
			{ "{{X}}{1,2}", string.Empty },
			{ "{{X}}{2}", string.Empty },
			{ "{{X}}??", string.Empty },
			{ "x{{X}}}", string.Empty },
			{ "a{2}{{X}}", string.Empty },
			{ "(a|b){{X}}", string.Empty },
			{ "{{X}}(?:a|b)", string.Empty },
			{ "(a|{{X}}|b)", string.Empty },
			{ "({{X}}\\s*)+", string.Empty },
			{ "^{{X}}", string.Empty },
			{ "{{OK}}{{X}}", string.Empty },
			{ "{{X}} {{X}}", "TX0307 6:9" },
			{ "{{X}}{{X}}{{X}}", "TX0307 6:9" },
			{ "{{ X }}", "TX0112 3:7|TX0305 6:9" },
			{ "{{}}", "TX0112 3:7|TX0305 6:9" },
			{ "{{X", "TX0112 3:7|TX0305 6:9" },
			{ "{{X}", "TX0112 3:7|TX0305 6:9" },
			{ "{{X }}", "TX0112 3:7|TX0305 6:9" },
			{ "{{ X}}", "TX0112 3:7|TX0305 6:9" },
			{ "{{X-Y}}", "TX0112 3:7|TX0305 6:9" },
			{ "{{X.Y}}", "TX0112 3:7|TX0305 6:9" },
			{ "{{1X}}", "TX0112 3:7|TX0305 6:9" },
			{ "{{Y}} {{X}}", "TX0306 6:9" },
			{ "{{X}} {{Y}}", "TX0306 6:9" },
			{ "{{x}}", "TX0112 3:7|TX0306 6:9" },
			{ "{{_Y}}", "TX0112 3:7|TX0306 6:9" },
			{ "{{Y1}} {{ bad }}", "TX0112 3:7|TX0306 6:9" },
			{ "{{ 1 }} {{X}}", "TX0305 6:9" },
			{ "{{ bad }} {{X}}", "TX0305 6:9" },
			{ "{{X}} {{ bad }}", "TX0305 6:9" },
			{ "{{Y}} {{ bad }} {{X}}", "TX0306 6:9" },
			{ "{{X}} {{X}} {{ bad }}", "TX0307 6:9" },
			{ "{{ bad }} {{X}} {{X}}", "TX0305 6:9" },
		};

	/// <summary>Field patterns for the template with the fields <c>OK</c> and <c>B</c> (the pattern of <c>B</c> is on line 3), each with the diagnostics joined by a bar.</summary>
	public static TheoryData<string, string> FieldPatterns =>
		new()
		{
			{ "{{OK}}", "TX0308 3:9" },
			{ "a{{", "TX0308 3:9" },
			{ "{{ x }}", "TX0308 3:9" },
			{ "\\\\{{", "TX0308 3:9" },
			{ "\\{{OK}}", string.Empty },
			{ "[{{]", string.Empty },
			{ "[]{{]", string.Empty },
			{ "x{2}", string.Empty },
			{ "a{", string.Empty },
			{ "a|b", string.Empty },
		};

	/// <summary>The references of a rule pattern are found by the scan of section 2.6, and each problem is reported once per literal.</summary>
	/// <param name="pattern">The rule pattern as written between the delimiters.</param>
	/// <param name="expected">The expected diagnostics of the whole template, joined by a bar (empty for none).</param>
	[Theory]
	[MemberData(nameof(RulePatterns))]
	public void Parse_RulePattern_ResolvesReferencesAsTheScanDefines(string pattern, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		string source = Lines("textextract 1", "field OK `y`", "field X `x`", "state S", "  match `{{OK}}`", "  match `" + pattern + "`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected.Length == 0 ? [] : expected.Split('|'));
	}

	/// <summary>A field pattern must not hold a reference, but a brace pair in a class or after an escape is not one (sections 2.5.1 and 2.6).</summary>
	/// <param name="pattern">The field pattern as written between the delimiters.</param>
	/// <param name="expected">The expected diagnostics of the whole template, joined by a bar (empty for none).</param>
	[Theory]
	[MemberData(nameof(FieldPatterns))]
	public void Parse_FieldPattern_RejectsReferencesOnly(string pattern, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		string source = Lines("textextract 1", "field OK `y`", "field B `" + pattern + "`", "state S", "  match `{{OK}}{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected.Length == 0 ? [] : expected.Split('|'));
	}

	/// <summary>The example of section 2.6: <c>flags=\{{{FLAGS}}}</c> is the text <c>flags={</c>, the capture and a closing brace.</summary>
	[Fact]
	public void Parse_EscapedBraceBeforeAReference_IsTheDocumentedExample()
	{
		// Arrange
		string source = Lines("textextract 1", "field FLAGS `\\w+`", "state S", "  match `flags=\\{{{FLAGS}}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.RuleCount);
		AssertNames(template.FieldNames, "FLAGS");
	}

	/// <summary>Three braces in a row are not a reference: the brace that touches it is written <c>\{</c> (section 2.6).</summary>
	[Fact]
	public void Parse_ThreeBracesInARow_AreMalformed()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{{OK}}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertContains(result, "TX0305", DiagnosticSeverity.Error, 5, 9);
		Assert.False(result.Succeeded);
	}

	/// <summary>Names are matched exactly: a reference in another case than the declaration is unknown, in both directions (section 2.6).</summary>
	/// <param name="declared">The declared field name.</param>
	/// <param name="referenced">The name used in the reference.</param>
	[Theory]
	[InlineData("Vlan", "VLAN")]
	[InlineData("VLAN", "Vlan")]
	[InlineData("vlan", "Vlan")]
	[InlineData("A_b", "a_b")]
	public void Parse_ReferenceInAnotherCase_IsAnUnknownField(string declared, string referenced)
	{
		// Arrange
		string source = Lines("textextract 1", "field " + declared + " `\\d+`", "state S", "  match `{{" + referenced + "}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 2:7", "TX0306 4:9");
	}

	/// <summary>A reference may use every character of a field name: letters, digits and underscores (section 2.6).</summary>
	[Fact]
	public void Parse_ReferenceToANameWithDigitsAndUnderscores_Resolves()
	{
		// Arrange
		string source = Lines("textextract 1", "field _a_1B2 `y`", "field Z9 `z`", "state S", "  match `{{_a_1B2}}{{Z9}}`");

		// Act & Assert
		AssertNames(ParseClean(source).FieldNames, "_a_1B2", "Z9");
	}

	/// <summary>A well-formed reference to a name too long for any field is unknown, not malformed (section 2.6).</summary>
	[Fact]
	public void Parse_ReferenceToAVeryLongName_IsUnknownNotMalformed()
	{
		// Arrange
		string name = new('A', 200);
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{" + name + "}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0306 5:9");
	}

	/// <summary>With a smaller name limit a reference to a name above it is unknown (section 7.1).</summary>
	[Fact]
	public void Parse_ReferenceToANameAboveTheNameLimit_IsUnknown()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{ABC}}`");
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxNameChars = 2 });

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0306 5:9");
	}

	/// <summary>The scan keeps looking after a problem, so every well-formed reference to a declared field still counts as a use (section 2.6).</summary>
	[Fact]
	public void Parse_ReferenceAfterAProblem_StillCountsAsAUse()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field A `a`",
			"field B `b`",
			"field C `c`",
			"state S",
			"  match `{{A}} {{MISSING}} {{B}}`",
			"  match `{{C}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0306 6:9");
	}

	/// <summary>A backslash and the character after it form an escape pair, so an escaped backslash does not hide the next brace (section 2.6).</summary>
	[Fact]
	public void Parse_EscapedBackslashBeforeAReference_DoesNotHideTheReference()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `\\\\{{OK}}`");

		// Act & Assert
		Assert.Equal(1, ParseClean(source).RuleCount);
	}

	/// <summary>A pattern ending in one backslash is passed to the regular-expression parser, which rejects it (section 2.6).</summary>
	[Fact]
	public void Parse_PatternEndingInASingleBackslash_IsAnInvalidPattern()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `a\\`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0301 5:9");
	}

	/// <summary>An unterminated character class swallows a following brace pair, so no reference is found and the pattern does not compile (section 2.6).</summary>
	[Fact]
	public void Parse_UnterminatedClassBeforeAReference_IsAnInvalidPatternNotAReference()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `[{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0301 5:9");
	}

	/// <summary>A quantifier after a reference applies to the capture group and is accepted (section 2.6).</summary>
	/// <param name="quantifier">The quantifier.</param>
	[Theory]
	[InlineData("?")]
	[InlineData("*")]
	[InlineData("+")]
	[InlineData("{2}")]
	[InlineData("{1,3}")]
	[InlineData("{2,}")]
	[InlineData("??")]
	[InlineData("*?")]
	[InlineData("+?")]
	public void Parse_QuantifierAfterAReference_IsAccepted(string quantifier)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}" + quantifier + "`");

		// Act & Assert
		Assert.Equal(1, ParseClean(source).RuleCount);
	}

	/// <summary>A reference inside a repeated or nested group is accepted (sections 2.6 and 3.4).</summary>
	[Fact]
	public void Parse_ReferenceInsideRepeatedAndNestedGroups_IsAccepted()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field A `a`",
			"field B `b`",
			"state S",
			"  match `({{A}}\\s*)+`",
			"  match `(?:x|(y{{B}}))`");

		// Act & Assert
		Assert.Equal(2, ParseClean(source).RuleCount);
	}
}
