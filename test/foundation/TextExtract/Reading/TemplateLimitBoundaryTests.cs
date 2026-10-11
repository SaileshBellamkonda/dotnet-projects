// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the template limits of section 7.1 of the TextExtract specification at their boundaries: a value exactly at the limit passes and the next one fails, with
/// the diagnostic and the position the specification names, for small limits and for the documented defaults.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateLimitBoundaryTests
{
	// ---------------------------------------------------------------- MaxTemplateChars

	/// <summary>A text exactly as long as <c>MaxTemplateChars</c> is read; one character less of room is TX0001 (section 7.1).</summary>
	[Fact]
	public void Parse_TextOfExactlyTheLimit_IsReadAndOneMoreCharacterIsTooLarge()
	{
		// Arrange
		int length = BASE_TEMPLATE.Length;
		TemplateOptions atLimit = Limited(TemplateLimits.Default with { MaxTemplateChars = length });
		TemplateOptions below = Limited(TemplateLimits.Default with { MaxTemplateChars = length - 1 });

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(BASE_TEMPLATE, atLimit);
		TemplateParseResult tooLarge = TextExtractTemplate.Parse(BASE_TEMPLATE, below);

		// Assert
		AssertDiagnostics(fits);
		AssertDiagnostics(tooLarge, "TX0001 1:1");
		Assert.Equal(
			"The text has " + Inv(length) + " characters; the limit is " + Inv(length - 1) + ".",
			tooLarge.Diagnostics[0].Message);
	}

	/// <summary>The length that is compared with the limit counts a leading byte-order mark (sections 6.2 and 7.1).</summary>
	[Fact]
	public void Parse_LeadingByteOrderMark_CountsTowardsTheTextLimit()
	{
		// Arrange
		string source = "﻿" + BASE_TEMPLATE;
		TemplateOptions withoutMark = Limited(TemplateLimits.Default with { MaxTemplateChars = BASE_TEMPLATE.Length });
		TemplateOptions withMark = Limited(TemplateLimits.Default with { MaxTemplateChars = source.Length });

		// Act
		TemplateParseResult tooLarge = TextExtractTemplate.Parse(source, withoutMark);
		TemplateParseResult fits = TextExtractTemplate.Parse(source, withMark);

		// Assert
		AssertDiagnostics(tooLarge, "TX0001 1:1");
		Assert.Equal(
			"The text has " + Inv(source.Length) + " characters; the limit is " + Inv(BASE_TEMPLATE.Length) + ".",
			tooLarge.Diagnostics[0].Message);
		AssertDiagnostics(fits);
	}

	/// <summary>A text over the limit reports only TX0001: nothing else of it is examined (section 6.1.1).</summary>
	[Fact]
	public void Parse_TextOverTheLimitWithOtherErrors_ReportsOnlyTooLarge()
	{
		// Arrange
		string source = Lines("this is not valid =", "field = `x`", "match", "state");
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxTemplateChars = 10 });

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0001 1:1");
	}

	/// <summary>The default text limit is 262,144 characters: exactly that is read, one more is too large (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultTextLimit_IsTwoHundredSixtyTwoThousandOneHundredFortyFour()
	{
		// Arrange
		const int limit = 262_144;
		int padding = limit - BASE_TEMPLATE.Length - 2;
		string exact = BASE_TEMPLATE + "#" + new string('x', padding) + "\n";
		string over = BASE_TEMPLATE + "#" + new string('x', padding + 1) + "\n";

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(exact);
		TemplateParseResult tooLarge = TextExtractTemplate.Parse(over);

		// Assert
		Assert.Equal(limit, exact.Length);
		AssertDiagnostics(fits);
		AssertDiagnostics(tooLarge, "TX0001 1:1");
		Assert.Equal("The text has 262145 characters; the limit is 262144.", tooLarge.Diagnostics[0].Message);
	}

	/// <summary>The numbers in the message of the size diagnostic do not depend on the current culture (sections 4.6 and 6.1).</summary>
	[Fact]
	public void Parse_TextOverTheDefaultLimit_WritesNumbersWithoutCultureFormatting()
	{
		// Arrange
		string over = BASE_TEMPLATE + "#" + new string('x', 262_144 - BASE_TEMPLATE.Length - 1) + "\n";
		if (!TryGetCulture("fr-FR", out CultureInfo? french))
		{
			Assert.Skip("The culture fr-FR is not available on this platform.");
		}

		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = french!;

			// Act
			TemplateParseResult result = TextExtractTemplate.Parse(over);

			// Assert
			Assert.Equal("The text has 262145 characters; the limit is 262144.", Assert.Single(result.Diagnostics).Message);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	// ---------------------------------------------------------------- MaxFields

	/// <summary>With <c>MaxFields</c> of two, two fields are read and a third is TX0110 at its keyword (section 7.1).</summary>
	[Fact]
	public void Parse_FieldCount_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxFields = 2 });
		string two = Lines("textextract 1", "field FA `a`", "field FB `b`", "state S", "  match `{{FA}}{{FB}}`");
		string three = Lines("textextract 1", "field FA `a`", "field FB `b`", "field FC `c`", "state S", "  match `{{FA}}{{FB}}{{FC}}`");

		// Act
		TextExtractTemplate template = ParseClean(two, options);
		TemplateParseResult result = TextExtractTemplate.Parse(three, options);

		// Assert
		AssertNames(template.FieldNames, "FA", "FB");
		AssertDiagnostics(result, "TX0110 4:1");
	}

	/// <summary>A field line that was dropped does not count towards <c>MaxFields</c> (section 6.1.1).</summary>
	[Fact]
	public void Parse_DroppedFieldLine_DoesNotCountTowardsTheFieldLimit()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxFields = 1 });
		string source = Lines("textextract 1", "field A = `x`", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0004 2:9");
	}

	/// <summary>The default field limit is 512: that many fields are read, 513 are TX0110 at the 513th (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultFieldLimit_Is512()
	{
		// Arrange
		string atLimit = ManyFields(512);
		string above = ManyFields(513);

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(atLimit);
		TemplateParseResult tooMany = TextExtractTemplate.Parse(above);

		// Assert
		Assert.True(fits.Succeeded);
		Assert.Equal(512, fits.Template!.FieldNames.Count);
		Assert.All(fits.Diagnostics, static diagnostic => Assert.Equal("TX0112", diagnostic.Code));
		AssertDiagnostics(tooMany, "TX0110 514:1");
	}

	// ---------------------------------------------------------------- MaxStates

	/// <summary>With <c>MaxStates</c> of two, two states are read and a third is TX0205 at its keyword (section 7.1).</summary>
	[Fact]
	public void Parse_StateCount_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxStates = 2 });
		string two = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto T", "state T", "  match `{{OK}}`");
		string three = Lines(
			"textextract 1",
			"field OK `y`",
			"state S",
			"  match `{{OK}}` then goto T",
			"state T",
			"  match `{{OK}}` then goto U",
			"state U",
			"  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(two, options);
		TemplateParseResult result = TextExtractTemplate.Parse(three, options);

		// Assert
		AssertNames(template.StateNames, "S", "T");
		AssertDiagnostics(result, "TX0205 7:1");
	}

	/// <summary>A rejected state does not count towards <c>MaxStates</c> (section 6.1.1).</summary>
	[Fact]
	public void Parse_RejectedState_DoesNotCountTowardsTheStateLimit()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxStates = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state Bad-Name", "  match `{{OK}}`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0202 3:7");
	}

	/// <summary>A duplicate state is rejected and does not count towards <c>MaxStates</c> (section 6.1.1).</summary>
	[Fact]
	public void Parse_DuplicateState_DoesNotCountTowardsTheStateLimit()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxStates = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0203 5:7");
	}

	/// <summary>The default state limit is 64: that many states are read, 65 are TX0205 at the 65th (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultStateLimit_Is64()
	{
		// Arrange
		string atLimit = ManyStates(64);
		string above = ManyStates(65);

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(atLimit);
		TemplateParseResult tooMany = TextExtractTemplate.Parse(above);

		// Assert
		Assert.True(fits.Succeeded);
		Assert.Equal(64, fits.Template!.StateNames.Count);
		Assert.All(fits.Diagnostics, static diagnostic => Assert.Equal("TX0206", diagnostic.Code));
		AssertDiagnostics(tooMany, "TX0205 131:1");
	}

	// ---------------------------------------------------------------- MaxRules and MaxRulesPerState

	/// <summary>With <c>MaxRules</c> of two, two rules are read and a third is TX0218 at its keyword (section 7.1).</summary>
	[Fact]
	public void Parse_RuleCount_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 2 });
		string two = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `x`");
		string three = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `x`", "  match `z`");

		// Act
		TextExtractTemplate template = ParseClean(two, options);
		TemplateParseResult result = TextExtractTemplate.Parse(three, options);

		// Assert
		Assert.Equal(2, template.RuleCount);
		AssertDiagnostics(result, "TX0218 6:3");
	}

	/// <summary><c>MaxRules</c> counts the rules of all states together (section 7.1).</summary>
	[Fact]
	public void Parse_RuleLimit_CountsAllStatesTogether()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 2 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto T", "state T", "  match `x`", "state U", "  match `y`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0218 8:3");
	}

	/// <summary>A rule line that was dropped does not count towards <c>MaxRules</c> (section 6.1.1).</summary>
	[Fact]
	public void Parse_DroppedRuleLine_DoesNotCountTowardsTheRuleLimit()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0211 5:3");
	}

	/// <summary>The count of rules is checked before the count of rules per state (section 6.1.1).</summary>
	[Fact]
	public void Parse_RuleOverBothLimits_ReportsTheTotalFirst()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 1, MaxRulesPerState = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0218 5:3");
	}

	/// <summary>With <c>MaxRulesPerState</c> of one, one rule per state is read and a second in a state is TX0219 (section 7.1).</summary>
	[Fact]
	public void Parse_RulesPerState_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRulesPerState = 1 });
		string oneEach = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto T", "state T", "  match `{{OK}}`");
		string two = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `x`");

		// Act
		TextExtractTemplate template = ParseClean(oneEach, options);
		TemplateParseResult result = TextExtractTemplate.Parse(two, options);

		// Assert
		Assert.Equal(2, template.RuleCount);
		AssertDiagnostics(result, "TX0219 5:3");
	}

	/// <summary>The per-state limit applies to an invalid state too (section 6.2: TX0219).</summary>
	[Fact]
	public void Parse_RulesInARejectedState_CountTowardsThePerStateLimit()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRulesPerState = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state Bad-Name", "  match `{{OK}}`", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0202 5:7", "TX0219 7:3");
	}

	/// <summary>The default per-state limit is 1,024: that many rules are read, 1,025 are TX0219 at the 1,025th (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultRulesPerStateLimit_Is1024()
	{
		// Arrange
		string atLimit = ManyRulesInOneState(1_024);
		string above = ManyRulesInOneState(1_025);

		// Act
		TextExtractTemplate template = ParseClean(atLimit);
		TemplateParseResult tooMany = TextExtractTemplate.Parse(above);

		// Assert
		Assert.Equal(1_024, template.RuleCount);
		AssertDiagnostics(tooMany, "TX0219 1028:3");
	}

	/// <summary>The default total rule limit is 4,096: that many rules are read, one more is TX0218 (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultRuleLimit_Is4096()
	{
		// Arrange
		List<string> lines = ["textextract 1", "field OK `y`"];
		for (int state = 0; state < 4; state++)
		{
			lines.Add("state S" + Inv(state));
			for (int rule = 0; rule < 1_024; rule++)
			{
				lines.Add("  match `{{OK}}`");
			}
		}

		string atLimit = Lines(lines.ToArray());
		lines.Add("state Extra");
		lines.Add("  match `{{OK}}`");
		string above = Lines(lines.ToArray());

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(atLimit);
		TemplateParseResult tooMany = TextExtractTemplate.Parse(above);

		// Assert
		Assert.True(fits.Succeeded);
		Assert.Equal(4_096, fits.Template!.RuleCount);
		AssertDiagnostics(tooMany, "TX0218 4104:3");
	}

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

	// ---------------------------------------------------------------- MaxNameChars

	/// <summary>With <c>MaxNameChars</c> of two, a field name of two characters is valid and one of three is TX0103 (section 7.1).</summary>
	[Fact]
	public void Parse_FieldNameLength_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxNameChars = 2 });
		string exact = Lines("textextract 1", "field AB `y`", "state S", "  match `{{AB}}`");
		string over = Lines("textextract 1", "field OK `y`", "field ABC `y`", "state S", "  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(exact, options);
		TemplateParseResult result = TextExtractTemplate.Parse(over, options);

		// Assert
		AssertNames(template.FieldNames, "AB");
		AssertDiagnostics(result, "TX0103 3:7");
		Assert.Equal(
			"'ABC' is not a valid field name: use letters, digits and underscores, do not start with a digit, at most 2 characters.",
			Single(result, "TX0103").Message);
	}

	/// <summary>With <c>MaxNameChars</c> of two, a state name of two characters is valid and one of three is TX0202 (section 7.1).</summary>
	[Fact]
	public void Parse_StateNameLength_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxNameChars = 2 });
		string exact = Lines("textextract 1", "field OK `y`", "state AB", "  match `{{OK}}`");
		string over = Lines("textextract 1", "field OK `y`", "state S1", "  match `{{OK}}` then goto ABC", "state ABC", "  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(exact, options);
		TemplateParseResult result = TextExtractTemplate.Parse(over, options);

		// Assert
		AssertNames(template.StateNames, "AB");
		AssertDiagnostics(result, "TX0220 4:28", "TX0202 5:7");
	}

	// ---------------------------------------------------------------- reading stops

	/// <summary>TX0110 stops the reading: earlier diagnostics are kept, later lines are not examined, the final checks do not run (section 6.1.1).</summary>
	[Fact]
	public void Parse_TooManyFields_StopsReading()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxFields = 1 });
		string source = Lines("textextract 1", "field OK `y`", "field A = `x`", "field B `y`", "state S =", "  match `(`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0004 3:9", "TX0110 4:1");
	}

	/// <summary>TX0205 stops the reading: later lines are not examined (section 6.1.1).</summary>
	[Fact]
	public void Parse_TooManyStates_StopsReading()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxStates = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state T", "  match `(`", "= bad");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0205 5:1");
	}

	/// <summary>TX0218 stops the reading: later lines are not examined (section 6.1.1).</summary>
	[Fact]
	public void Parse_TooManyRules_StopsReading()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `x`", "= bad", "  match `(`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0218 5:3");
	}

	private static string ManyFields(int count)
	{
		List<string> lines = ["textextract 1"];
		for (int index = 0; index < count; index++)
		{
			lines.Add("field F" + Inv(index) + " `x`");
		}

		lines.Add("state S");
		lines.Add("  match `{{F0}}`");
		return Lines(lines.ToArray());
	}

	private static string ManyStates(int count)
	{
		List<string> lines = ["textextract 1", "field OK `y`"];
		for (int index = 0; index < count; index++)
		{
			lines.Add("state S" + Inv(index));
			lines.Add("  match `{{OK}}`");
		}

		return Lines(lines.ToArray());
	}

	private static string ManyRulesInOneState(int count)
	{
		List<string> lines = ["textextract 1", "field OK `y`", "state S"];
		for (int index = 0; index < count; index++)
		{
			lines.Add("  match `{{OK}}`");
		}

		return Lines(lines.ToArray());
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
