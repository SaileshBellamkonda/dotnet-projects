// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One or more tests for each of the template diagnostics TX0301 to TX0310 of section 6.2 of the TextExtract specification, the checks of field and rule patterns:
/// each asserts code, severity, line and column, and the outcome of the read. A rule line in these tests is line 5, after the four
/// lines of the base template, and its opening backtick is at column 9.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatternDiagnosticTests
{
	/// <summary>Rule patterns that are not a valid regular expression once every reference is an empty group, or that swallow their reference.</summary>
	public static TheoryData<string> InvalidRulePatterns =>
		new()
		{
			"(",
			")",
			"a)|(b",
			"*a",
			"[",
			"\\",
			"a{2,1}",
			"(?<",
			"\\1",
			"\\k<OK>",
			"{{OK}}\\1",
			"{{OK}}(",
			"(?#{{OK}}",
			"(?x)# {{OK}}",
		};

	/// <summary>Rule patterns that define a capture group of their own.</summary>
	public static TheoryData<string> ForeignCapturePatterns =>
		new()
		{
			"(?<extra>y){{OK}}",
			"(?'extra'y){{OK}}",
			"(?<1>y){{OK}}",
			"(?<OK>y){{OK}}",
			"(?<a>x)",
			"{{OK}}(?<tail>z)",
			"(?<a>x)(?<b>y)",
		};

	/// <summary>Rule patterns that use a construct the non-backtracking engine does not support.</summary>
	public static TheoryData<string> BacktrackingPatterns =>
		new()
		{
			"{{OK}}(?=\\s)",
			"{{OK}}(?!x)",
			"(?<=x){{OK}}",
			"(?<!x){{OK}}",
			"(?>x){{OK}}",
			"(?(a)b|c){{OK}}",
			"\\G{{OK}}",
			"{{OK}}(?#note (?=x)",
			"x(?:(?=y)z){{OK}}",
			"{{OK}}[(](?=a)",
		};

	/// <summary>Rule patterns that look like the unsupported constructs but are not.</summary>
	public static TheoryData<string> SupportedPatterns =>
		new()
		{
			"{{OK}}(?:x)",
			"(?i){{OK}}",
			"(?i:x){{OK}}",
			"\\(?=x{{OK}}",
			"[(?=]{{OK}}",
			"{{OK}}(?#comment)",
			"(a|b){{OK}}",
			"(?s)(?m){{OK}}",
			"\\\\{{OK}}",
			"{{OK}}\\(?!",
		};

	// ---------------------------------------------------------------- TX0301

	/// <summary>TX0301: a rule pattern that does not compile, or whose reference a comment swallows, is reported at the opening backtick.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[MemberData(nameof(InvalidRulePatterns))]
	public void Read_TX0301_InvalidRulePattern_ReportsAtTheOpeningBacktick(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0301", DiagnosticSeverity.Error, 5, 9);
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
	}

	/// <summary>TX0301: the position is the opening backtick whatever precedes it on the line.</summary>
	[Fact]
	public void Read_TX0301_IndentedRule_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = BASE_TEMPLATE + "\t\t  match   `(`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0301", DiagnosticSeverity.Error, 5, 13);
	}

	/// <summary>TX0301: a rule never produces two pattern diagnostics: the first check that fails ends the examination.</summary>
	[Fact]
	public void Read_TX0301_RuleWithSeveralProblems_ReportsOnlyTheFirstCheck()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `{{OK}} {{OK}} (`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0307", DiagnosticSeverity.Error, 5, 9);
	}

	// ---------------------------------------------------------------- TX0302 and TX0303

	/// <summary>TX0302: a rule literal over <c>MaxPatternChars</c> is reported at the opening backtick.</summary>
	[Fact]
	public void Read_TX0302_RuleLiteralOverTheLimit_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxPatternChars = 8 });
		string source = BASE_TEMPLATE + "  match `abcdefghi`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertOnly(result, "TX0302", DiagnosticSeverity.Error, 5, 9);
	}

	/// <summary>TX0302: a field literal over <c>MaxPatternChars</c> is reported at the opening backtick of the field pattern.</summary>
	[Fact]
	public void Read_TX0302_FieldLiteralOverTheLimit_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxPatternChars = 6 });
		string source = Lines("textextract 1", "field   A   `abcdefg`", "state S", "  match `{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertOnly(result, "TX0302", DiagnosticSeverity.Error, 2, 13);
	}

	/// <summary>TX0303: an expansion over <c>MaxExpandedPatternChars</c> is reported at the opening backtick of the rule.</summary>
	[Fact]
	public void Read_TX0303_ExpansionOverTheLimit_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 });
		string source = BASE_TEMPLATE + "  match `{{OK}}a`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertOnly(result, "TX0303", DiagnosticSeverity.Error, 5, 9);
	}

	// ---------------------------------------------------------------- TX0304

	/// <summary>TX0304: a rule pattern that defines a capture group of its own is reported at the opening backtick, whatever the group is called.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[MemberData(nameof(ForeignCapturePatterns))]
	public void Read_TX0304_RulePatternWithItsOwnCaptureGroup_ReportsAtTheOpeningBacktick(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0304", DiagnosticSeverity.Error, 5, 9);
	}

	/// <summary>TX0304: a field pattern that defines a capture group is reported at the opening backtick of the field pattern.</summary>
	[Fact]
	public void Read_TX0304_FieldPatternWithACaptureGroup_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field B `(?<x>y)`", "state S", "  match `{{OK}}{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0304", DiagnosticSeverity.Error, 3, 9);
	}

	/// <summary>TX0304: unnamed groups do not capture in this engine, so they are not foreign captures.</summary>
	[Fact]
	public void Read_TX0304_UnnamedGroups_AreAccepted()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `(a|b)+`", "state S", "  match `(x|y)(z){{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("(a|b)+", template.Fields[0].Pattern);
	}

	// ---------------------------------------------------------------- TX0305 to TX0307

	/// <summary>TX0305: a malformed reference is reported at the opening backtick of the rule.</summary>
	[Fact]
	public void Read_TX0305_MalformedReference_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `{{OK}} {{ OK }}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0305", DiagnosticSeverity.Error, 5, 9);
	}

	/// <summary>TX0306: a reference to an undeclared field is reported at the opening backtick of the rule.</summary>
	[Fact]
	public void Read_TX0306_UnknownField_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `{{NOPE}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0306", DiagnosticSeverity.Error, 5, 9);
	}

	/// <summary>TX0306: a name too long to be a field is unknown, not malformed; the message cuts the name for display.</summary>
	[Fact]
	public void Read_TX0306_NameLongerThanAnyField_IsUnknownAndCutInTheMessage()
	{
		// Arrange
		string name = new('A', 70);
		string source = BASE_TEMPLATE + "  match `{{" + name + "}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0306", DiagnosticSeverity.Error, 5, 9);
		string message = result.Diagnostics[0].Message;
		Assert.StartsWith("Field '" + new string('A', 64), message, StringComparison.Ordinal);
		Assert.EndsWith("is not declared.", message, StringComparison.Ordinal);
	}

	/// <summary>TX0307: a field referenced twice in one rule is reported at the opening backtick of the rule.</summary>
	[Fact]
	public void Read_TX0307_FieldReferencedTwice_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `{{OK}}-{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0307", DiagnosticSeverity.Error, 5, 9);
	}

	// ---------------------------------------------------------------- TX0308 and TX0309

	/// <summary>TX0308: a reference in a field pattern is reported at the opening backtick of the field pattern; the rules that use the field are not expanded.</summary>
	[Fact]
	public void Read_TX0308_ReferenceInAFieldPattern_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field   B   `z{{OK}}`", "state S", "  match `{{OK}}{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0308", DiagnosticSeverity.Error, 3, 13);
	}

	/// <summary>TX0309: a field pattern that does not compile on its own is reported at its opening backtick; no TX0301 follows.</summary>
	/// <param name="pattern">The field pattern.</param>
	[Theory]
	[InlineData("(x")]
	[InlineData("x)")]
	[InlineData("[")]
	[InlineData("*")]
	[InlineData("\\")]
	[InlineData("\\1")]
	[InlineData("a{2,1}")]
	[InlineData("(?<")]
	public void Read_TX0309_InvalidFieldPattern_ReportsAtTheOpeningBacktick(string pattern)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field B `" + pattern + "`", "state S", "  match `{{OK}}{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0309", DiagnosticSeverity.Error, 3, 9);
	}

	// ---------------------------------------------------------------- TX0310

	/// <summary>TX0310: a rule that uses a construct the non-backtracking engine lacks is an information at the opening backtick; the template stays valid.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[MemberData(nameof(BacktrackingPatterns))]
	public void Read_TX0310_RuleWithAnUnsupportedConstruct_IsAnInformationAtTheOpeningBacktick(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0310", DiagnosticSeverity.Info, 5, 9);
		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Template!.RuleCount);
		Assert.Equal(1, result.Template.BacktrackingRuleCount);
	}

	/// <summary>TX0310: constructs that look similar but are supported, or are escaped or in a class, report nothing.</summary>
	/// <param name="pattern">The rule pattern.</param>
	[Theory]
	[MemberData(nameof(SupportedPatterns))]
	public void Read_TX0310_SupportedConstruct_ReportsNothing(string pattern)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `" + pattern + "`\n";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(2, template.RuleCount);
		Assert.Equal(0, template.BacktrackingRuleCount);
	}

	/// <summary>TX0310: the field patterns are part of the expanded pattern, so a look-ahead in a field makes the rules that use it backtracking.</summary>
	[Fact]
	public void Read_TX0310_LookAheadInAFieldPattern_MakesTheRuleBacktracking()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field B `y(?=z)`", "state S", "  match `{{OK}}{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0310", DiagnosticSeverity.Info, 5, 9);
		Assert.Equal(1, result.Template!.BacktrackingRuleCount);
	}

	/// <summary>TX0310: every such rule is reported and counted, in the order of the file.</summary>
	[Fact]
	public void Read_TX0310_SeveralBacktrackingRules_AreAllReportedAndCounted()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state S",
			"  match `{{OK}}`",
			"  match `{{OK}}(?=a)`",
			"  match `b{{OK}}`",
			"  match `(?<!c){{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0310 5:9", "TX0310 7:9");
		Assert.True(result.Succeeded);
		Assert.Equal(4, result.Template!.RuleCount);
		Assert.Equal(2, result.Template.BacktrackingRuleCount);
	}

	/// <summary>TX0310: a template without such a rule has a backtracking rule count of zero.</summary>
	[Fact]
	public void Read_TX0310_TemplateWithoutUnsupportedConstructs_CountsNoBacktrackingRule()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(BASE_TEMPLATE);

		// Assert
		Assert.Equal(0, template.BacktrackingRuleCount);
	}
}
