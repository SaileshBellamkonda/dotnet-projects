// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class TemplateLimitBoundaryTests
{
	// ---------------------------------------------------------------- MaxPatternChars

	/// <summary>A rule literal exactly as long as <c>MaxPatternChars</c> is read; one character more is TX0302 (section 7.1).</summary>
	[Fact]
	public void Parse_RuleLiteral_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxPatternChars = 6 }));
		TemplateParseResult tooLong = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxPatternChars = 5 }));

		// Assert
		AssertDiagnostics(fits);
		AssertDiagnostics(tooLong, "TX0112 2:7", "TX0302 4:9");
		Assert.Equal("The pattern has 6 characters; the limit is 5.", Single(tooLong, "TX0302").Message);
	}

	/// <summary>A rule literal over the limit is accepted but neither scanned nor compiled, so an invalid one reports only TX0302 (section 6.1.1).</summary>
	[Fact]
	public void Parse_InvalidRuleLiteralOverTheLimit_IsNotCompiled()
	{
		// Arrange
		string over = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `(((((((`");
		string exact = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `((((((`");
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxPatternChars = 6 });

		// Act
		TemplateParseResult overResult = TextExtractTemplate.Parse(over, options);
		TemplateParseResult exactResult = TextExtractTemplate.Parse(exact, options);

		// Assert
		AssertDiagnostics(overResult, "TX0302 5:9");
		AssertDiagnostics(exactResult, "TX0301 5:9");
	}

	/// <summary>A field pattern is a literal like any other: exactly the limit is read, one more is TX0302 at the pattern (section 7.1).</summary>
	[Fact]
	public void Parse_FieldPattern_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxPatternChars = 5 });
		string exact = Lines("textextract 1", "field A `abcde`", "state S", "  match `{{A}}`");
		string over = Lines("textextract 1", "field A `abcdef`", "state S", "  match `{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(exact, options);
		TemplateParseResult result = TextExtractTemplate.Parse(over, options);

		// Assert
		Assert.Equal("abcde", template.Fields[0].Pattern);
		AssertDiagnostics(result, "TX0302 2:9");
	}

	/// <summary>An invalid field pattern over the limit reports only TX0302: it is not compiled (section 6.1.1).</summary>
	[Fact]
	public void Parse_InvalidFieldPatternOverTheLimit_IsNotCompiled()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxPatternChars = 5 });
		string source = Lines("textextract 1", "field A `((((((`", "state S", "  match `{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0302 2:9");
	}

	/// <summary>The default pattern limit is 4,096 characters: exactly that is read, one more is TX0302 (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultPatternLimit_Is4096()
	{
		// Arrange
		string exact = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `" + new string('a', 4_096) + "`");
		string over = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `" + new string('a', 4_097) + "`");

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(exact);
		TemplateParseResult tooLong = TextExtractTemplate.Parse(over);

		// Assert
		AssertDiagnostics(fits);
		AssertDiagnostics(tooLong, "TX0302 5:9");
		Assert.Equal("The pattern has 4097 characters; the limit is 4096.", Single(tooLong, "TX0302").Message);
	}

	// ---------------------------------------------------------------- MaxExpandedPatternChars

	/// <summary>The expanded text of <c>{{OK}}</c> is <c>(?&lt;OK&gt;y)</c>, 8 characters: that passes and 7 is TX0303, the anchor wrapper not counted (section 4.2).</summary>
	[Fact]
	public void Parse_ExpandedPattern_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 }));
		TemplateParseResult tooLong = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 7 }));

		// Assert
		AssertDiagnostics(fits);
		AssertDiagnostics(tooLong, "TX0303 4:9");
		Assert.Equal("The pattern has 8 characters after field patterns are inserted; the limit is 7.", Single(tooLong, "TX0303").Message);
	}

	/// <summary>Text around a reference counts towards the expanded length (section 4.2).</summary>
	[Fact]
	public void Parse_ExpandedPatternWithSurroundingText_CountsTheWholeExpansion()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `ab{{OK}}`");

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 10 }));
		TemplateParseResult tooLong = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 9 }));

		// Assert
		AssertDiagnostics(fits);
		AssertDiagnostics(tooLong, "TX0303 5:9");
	}

	/// <summary>The expanded length is examined after the references are resolved: a reference problem hides TX0303 (section 4.2).</summary>
	[Fact]
	public void Parse_ReferenceProblemInALongRule_IsReportedInsteadOfTheExpandedLength()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{MISSING}}`");
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 });

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0306 5:9");
	}

	/// <summary>The expanded length is examined before the stand-alone check: an invalid pattern over the limit is TX0303 (section 4.2).</summary>
	[Fact]
	public void Parse_InvalidPatternOverTheExpandedLimit_IsReportedAsTooLongNotInvalid()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `(((((((((`");
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 });

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0303 5:9");
	}

	/// <summary>The default expanded limit is 16,384 characters: exactly that is read, one more is TX0303 (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultExpandedPatternLimit_Is16384()
	{
		// Arrange
		string exact = ExpandedTemplate(4_089, 4_089);
		string over = ExpandedTemplate(4_089, 4_090);

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(exact);
		TemplateParseResult tooLong = TextExtractTemplate.Parse(over);

		// Assert
		AssertDiagnostics(fits);
		AssertDiagnostics(tooLong, "TX0303 7:9");
		Assert.Equal("The pattern has 16385 characters after field patterns are inserted; the limit is 16384.", Single(tooLong, "TX0303").Message);
	}

	private static string ExpandedTemplate(int firstThreeBodyLength, int lastBodyLength)
	{
		string body = new('a', firstThreeBodyLength);
		return Lines(
			"textextract 1",
			"field FA `" + body + "`",
			"field FB `" + body + "`",
			"field FC `" + body + "`",
			"field FD `" + new string('a', lastBodyLength) + "`",
			"state S",
			"  match `{{FA}}{{FB}}{{FC}}{{FD}}`");
	}
}
