// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the complete sample template of Appendix B: it reads without diagnostics and compiles to the documented shape. The
/// extraction over its input and the statistics the specification gives for it need the extraction runner and are covered elsewhere.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SampleTemplateTests
{
	private static string SampleSource()
	{
		return Lines(
			"textextract 1",
			"",
			"# Parses the output of an imaginary \"show lldp neighbors detail\" command.",
			"# One record per neighbor; the entry count printed at the end is copied into every record.",
			"",
			"field LOCAL_INTF   `\\S+`           required",
			"field CHASSIS_ID   `[0-9a-f.]+`",
			"field PORT_ID      `\\S+`",
			"field PORT_DESC    `.*`",
			"field SYSTEM_NAME  `\\S+`",
			"field CAPABILITIES `[A-Z,]+`",
			"field MGMT_ADDRS   `[0-9a-f:.]+`  collect",
			"field AGE_DAYS     `\\d+`",
			"field AGE_HOURS    `\\d+`",
			"field TOTAL        `\\d+`           backfill",
			"",
			"# Every record is emitted explicitly, so nothing is left to the end of the input.",
			"at-end discard",
			"",
			"state Start",
			"  match `Capability codes:`",
			"  match `\\s+\\(\\w\\)`",
			"  match `Local interface:\\s+{{LOCAL_INTF}}` then goto Neighbor",
			"",
			"state Neighbor",
			"  match `Local interface:\\s+{{LOCAL_INTF}}`",
			"  match `Chassis id:\\s+{{CHASSIS_ID}}`",
			"  match `Port id:\\s+{{PORT_ID}}`",
			"  match `Port description:\\s+{{PORT_DESC}}`",
			"  match `System name:\\s+{{SYSTEM_NAME}}`",
			"  match `System capabilities:\\s+{{CAPABILITIES}}`",
			"  # One line, two fields: the first rule hands the line on to the second.",
			"  match `Last change:.*?{{AGE_DAYS}}\\s+days?` then fall-through",
			"  match `Last change:.*?{{AGE_HOURS}}\\s+hours?`",
			"  match `Management addresses:`",
			"  match `\\s+IPv?6?:\\s+{{MGMT_ADDRS}}`",
			"  match `-{5,}` then emit",
			"  match `Total entries displayed:\\s+{{TOTAL}}` then emit, goto Footer",
			"",
			"state Footer",
			"  match `.` then abort \"unexpected text after the entry count\"");
	}

	/// <summary>The sample reads without a single diagnostic (Appendix B).</summary>
	[Fact]
	public void Parse_SampleTemplate_ReadsWithoutDiagnostics()
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(SampleSource());

		// Assert
		AssertDiagnostics(result);
		Assert.True(result.Succeeded);
		Assert.NotNull(result.Template);
	}

	/// <summary>The sample declares ten fields in the documented order (Appendix B).</summary>
	[Fact]
	public void Parse_SampleTemplate_DeclaresTheTenFieldsInOrder()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(SampleSource());

		// Assert
		AssertNames(
			template.FieldNames,
			"LOCAL_INTF",
			"CHASSIS_ID",
			"PORT_ID",
			"PORT_DESC",
			"SYSTEM_NAME",
			"CAPABILITIES",
			"MGMT_ADDRS",
			"AGE_DAYS",
			"AGE_HOURS",
			"TOTAL");
		AssertNames(
			template.Fields.Select(static field => field.Pattern),
			"\\S+",
			"[0-9a-f.]+",
			"\\S+",
			".*",
			"\\S+",
			"[A-Z,]+",
			"[0-9a-f:.]+",
			"\\d+",
			"\\d+",
			"\\d+");
	}

	/// <summary>Only the documented options are set: <c>required</c> on the local interface, <c>collect</c> on the addresses and <c>backfill</c> on the total (Appendix B).</summary>
	[Fact]
	public void Parse_SampleTemplate_SetsTheDocumentedOptions()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(SampleSource());

		// Assert
		foreach (FieldDefinition field in template.Fields)
		{
			Assert.Equal(field.Name == "LOCAL_INTF", field.IsRequired);
			Assert.Equal(field.Name == "MGMT_ADDRS", field.IsCollect);
			Assert.Equal(field.Name == "TOTAL", field.IsBackfill);
			Assert.False(field.IsCarry);
			Assert.False(field.IsKey);
			Assert.Null(field.Placeholder);
		}
	}

	/// <summary>The sample has three states, the first being the initial one, the explicit <c>at-end discard</c> and sixteen rules (Appendix B).</summary>
	[Fact]
	public void Parse_SampleTemplate_HasTheDocumentedStatesRulesAndPolicy()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(SampleSource());

		// Assert
		AssertNames(template.StateNames, "Start", "Neighbor", "Footer");
		Assert.Equal(3 + 12 + 1, template.RuleCount);
		Assert.Equal(AtEndBehavior.Discard, template.AtEnd);
		Assert.Empty(template.KeyFieldNames);
		Assert.Equal(0, template.BacktrackingRuleCount);
	}

	/// <summary>The sample reads the same with any line terminator and without a final one (section 2.3.1 of the TextExtract specification).</summary>
	/// <param name="terminator">The line terminator.</param>
	/// <param name="finalTerminator">Whether the text ends with one.</param>
	[Theory]
	[InlineData("\r\n", true)]
	[InlineData("\r", true)]
	[InlineData("\n", false)]
	[InlineData("\r\n", false)]
	public void Parse_SampleTemplateWithOtherTerminators_ReadsTheSame(string terminator, bool finalTerminator)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(terminator);
		string source = SampleSource().Replace("\n", terminator, StringComparison.Ordinal);
		if (!finalTerminator)
		{
			source = source[..^terminator.Length];
		}

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(10, template.FieldNames.Count);
		Assert.Equal(16, template.RuleCount);
		AssertNames(template.StateNames, "Start", "Neighbor", "Footer");
	}

	/// <summary>The sample is read within the default limits and within limits only slightly above its size (section 7.1).</summary>
	[Fact]
	public void Parse_SampleTemplate_FitsLimitsJustAboveItsSize()
	{
		// Arrange
		string source = SampleSource();
		TemplateLimits limits = TemplateLimits.Default with
		{
			MaxTemplateChars = source.Length,
			MaxFields = 10,
			MaxStates = 3,
			MaxRules = 16,
			MaxRulesPerState = 12,
			MaxPatternChars = 50,
			MaxNameChars = 12,
		};

		// Act
		TextExtractTemplate template = ParseClean(source, Limited(limits));

		// Assert
		Assert.Equal(16, template.RuleCount);
	}

	/// <summary>One limit below the sample's size is refused with the matching diagnostic (section 7.1).</summary>
	[Fact]
	public void Parse_SampleTemplate_IsRefusedByLimitsJustBelowItsSize()
	{
		// Arrange
		string source = SampleSource();

		// Act
		TemplateParseResult tooLong = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxTemplateChars = source.Length - 1 }));
		TemplateParseResult tooManyRules = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxRules = 15 }));
		TemplateParseResult tooManyInOneState = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxRulesPerState = 11 }));
		TemplateParseResult tooManyStates = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxStates = 2 }));
		TemplateParseResult tooManyFields = TextExtractTemplate.Parse(source, Limited(TemplateLimits.Default with { MaxFields = 9 }));

		// Assert
		Assert.Equal("TX0001", Assert.Single(tooLong.Diagnostics).Code);
		Assert.Equal("TX0218", tooManyRules.Diagnostics[^1].Code);
		Assert.Equal("TX0219", tooManyInOneState.Diagnostics[^1].Code);
		Assert.Equal("TX0205", tooManyStates.Diagnostics[^1].Code);
		Assert.Equal("TX0110", tooManyFields.Diagnostics[^1].Code);
		Assert.All((TemplateParseResult[])[tooLong, tooManyRules, tooManyInOneState, tooManyStates, tooManyFields], static result => Assert.False(result.Succeeded));
	}
}
