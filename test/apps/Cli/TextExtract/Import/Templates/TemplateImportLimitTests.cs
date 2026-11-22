// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the limits of the importer's options (section 7.5 and sections 2 and 3.8 of docs/dev/textextract/converter-spec.md): a legacy text longer than
/// <see cref="TemplateLimits.MaxTemplateChars"/> is the diagnostic TX0001 and nothing else, the limits that the verification parse
/// applies to the produced text, and the fixed name limit of 64 that the importer applies itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportLimitTests
{
	private const string VALUE_A = @"Value A (\S+)";
	private const string RULE_A = "  ^a ${A}";

	/// <summary>The template limits that stop the reader of the verification parse: the limit, its value, and the diagnostic with its position in the produced text without notice.</summary>
	public static TheoryData<string, int, string> FatalLimits => new()
	{
		{ nameof(TemplateLimits.MaxFields), 1, "TX0110 4:1" },
		{ nameof(TemplateLimits.MaxStates), 1, "TX0205 10:1" },
		{ nameof(TemplateLimits.MaxRules), 2, "TX0218 11:3" },
		{ nameof(TemplateLimits.MaxRulesPerState), 1, "TX0219 8:3" },
	};

	/// <summary>A defective text just over the limit is TX0001 only; at the limit it is examined and reports its own defects (E.IMPORT-4).</summary>
	[Fact]
	public void Convert_DefectiveTextAroundTheLimit_IsRejectedOnlyBeyondIt()
	{
		// Arrange
		string legacy = Lines("Start", RULE_A);
		Assert.Equal(16, legacy.Length);

		// Act
		ImportResult atLimit = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = 16 }));
		ImportResult beyondLimit = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = 15 }));

		// Assert
		AssertFailed(atLimit, "TX3016 1:1", "TX3026 2:1");
		AssertFailed(beyondLimit, "TX0001 1:1");
		Assert.Contains("16", Assert.Single(beyondLimit.Diagnostics).Message, StringComparison.Ordinal);
		Assert.Contains("15", Assert.Single(beyondLimit.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>A defective text beyond the limit reports nothing of its defects: the size is checked before anything is examined, however many defects there are.</summary>
	[Fact]
	public void Convert_TextBeyondTheLimit_ReportsNoOtherDiagnostic()
	{
		// Arrange
		string legacy = Lines(@"Value Bogus A (\S+", "Value", "Begin", "  not a rule", "$$ ${", "Start", "  ^a ${Z}");

		// Act
		ImportResult result = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = legacy.Length - 1 }));

		// Assert
		AssertFailed(result, "TX0001 1:1");
	}

	/// <summary>The size limit counts the text as given, a leading byte-order mark included (section 6.1).</summary>
	[Fact]
	public void Convert_ByteOrderMark_CountsTowardTheLimit()
	{
		// Arrange
		string legacy = WithoutFinalLineFeed(Lines("Start", RULE_A));
		Assert.Equal(15, legacy.Length);

		// Act
		ImportResult withoutMark = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = 15 }));
		ImportResult withMarkAtLimit = ConvertLegacy(WithByteOrderMark(legacy), Plain(TemplateLimits.Default with { MaxTemplateChars = 16 }));
		ImportResult withMarkBeyondLimit = ConvertLegacy(WithByteOrderMark(legacy), Plain(TemplateLimits.Default with { MaxTemplateChars = 15 }));

		// Assert
		AssertFailed(withoutMark, "TX3016 1:1", "TX3026 2:1");
		AssertFailed(withMarkAtLimit, "TX3016 1:1", "TX3026 2:1");
		AssertFailed(withMarkBeyondLimit, "TX0001 1:1");
	}

	/// <summary>A limit of 1 is valid: any text longer than one character is TX0001, and the empty text and a single character are examined.</summary>
	[Fact]
	public void Convert_LimitOfOne_RejectsEverythingLonger()
	{
		// Arrange
		ImportOptions options = Plain(TemplateLimits.Default with { MaxTemplateChars = 1 });

		// Act
		ImportResult empty = ConvertLegacy(string.Empty, options);
		ImportResult single = ConvertLegacy("#", options);
		ImportResult two = ConvertLegacy("##", options);

		// Assert
		AssertFailed(empty, "TX3014 1:1", "TX3016 1:1");
		AssertFailed(single, "TX3014 1:1", "TX3016 1:1");
		AssertFailed(two, "TX0001 1:1");
	}

	/// <summary>The limit applies to the legacy text on the way in and to the produced text on the way out: a legacy text under the limit whose produced text is over it fails in the verification parse with the reader's TX0001.</summary>
	[Fact]
	public void Convert_ProducedTextOverTheLimit_IsTx0001FromTheVerificationParse()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A);
		string produced = Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}`");
		Assert.True(legacy.Length < produced.Length);

		// Act
		ImportResult atLimit = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = produced.Length }));
		ImportResult overLimit = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = produced.Length - 1 }));

		// Assert
		AssertConverted(atLimit, produced);
		AssertFailed(overLimit, "TX0001 1:1");
		Assert.Contains(Inv(produced.Length), Assert.Single(overLimit.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// E.IMPORT-7: a legacy text of 31 characters is under a limit of 59 and is converted; the produced text has 60 characters, and the
	/// verification parse, which applies the same limit, reports the reader's TX0001 for it and nothing else.
	/// </summary>
	[Fact]
	public void Convert_EImport7_ProducedTextOneOverTheLimit_IsOnlyTx0001OfTheReader()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A);
		string produced = Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}`");
		Assert.Equal(31, legacy.Length);
		Assert.Equal(60, produced.Length);

		// Act
		ImportResult overLimit = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = 59 }));
		ImportResult atLimit = ConvertLegacy(legacy, Plain(TemplateLimits.Default with { MaxTemplateChars = 60 }));

		// Assert
		AssertFailed(overLimit, "TX0001 1:1");
		Assert.Equal("The text has 60 characters; the limit is 59.", Assert.Single(overLimit.Diagnostics).Message);
		AssertConverted(atLimit, produced);
	}

	/// <summary>With the notice the produced text is longer by the notice, and the verification parse counts it.</summary>
	[Fact]
	public void Convert_ProducedTextWithNotice_CountsTheNoticeAgainstTheLimit()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A);
		string produced = Notice(SOURCE_PATH, UPSTREAM_TAG) + Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}`");

		// Act
		ImportResult atLimit = ConvertLegacy(legacy, Noticed(TemplateLimits.Default with { MaxTemplateChars = produced.Length }));
		ImportResult overLimit = ConvertLegacy(legacy, Noticed(TemplateLimits.Default with { MaxTemplateChars = produced.Length - 1 }));

		// Assert
		AssertConverted(atLimit, produced);
		AssertFailed(overLimit, "TX0001 1:1");
	}

	/// <summary>The other template limits are applied by the verification parse to the produced text: a limit that stops the reader gives its diagnostic alone, at the position in the produced text.</summary>
	/// <param name="limit">The name of the limit.</param>
	/// <param name="value">The value of the limit.</param>
	/// <param name="expected">The expected diagnostic.</param>
	[Theory]
	[MemberData(nameof(FatalLimits))]
	public void Convert_LimitOfTheReader_IsAppliedToTheProducedText(string limit, int value, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(limit);
		ArgumentNullException.ThrowIfNull(expected);
		string legacy = Lines(VALUE_A, @"Value B (\S+)", "", "Start", RULE_A, "  ^b ${B}", "", "Other", "  ^c");
		TemplateLimits limits = limit switch
		{
			nameof(TemplateLimits.MaxFields) => TemplateLimits.Default with { MaxFields = value },
			nameof(TemplateLimits.MaxStates) => TemplateLimits.Default with { MaxStates = value },
			nameof(TemplateLimits.MaxRules) => TemplateLimits.Default with { MaxRules = value },
			nameof(TemplateLimits.MaxRulesPerState) => TemplateLimits.Default with { MaxRulesPerState = value },
			_ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "Unknown limit."),
		};

		// Act
		ImportResult result = ConvertLegacy(legacy, Plain(limits));

		// Assert
		AssertFailed(result, expected);
	}

	/// <summary>The importer applies the fixed name limit of 64 itself: a lower limit in the options does not make the importer reject the name, the verification parse does, in its own codes (E.IMPORT-6).</summary>
	[Fact]
	public void Convert_LowerNameLimit_IsAppliedByTheVerificationParseNotByTheImporter()
	{
		// Arrange
		string name = new('n', 20);
		string legacy = Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}", "", "Other", "  ^o");
		ImportOptions options = Plain(TemplateLimits.Default with { MaxNameChars = 10 });

		// Act
		ImportResult result = ConvertLegacy(legacy, options);

		// Assert
		Assert.False(result.Succeeded);
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => IsImporterCode(diagnostic.Code));
		Assert.Contains("TX0103 3:7", Positions(result));
	}

	/// <summary>A higher name limit in the options does not raise the importer's own limit of 64: a name of 65 characters is TX3008 however high the option is.</summary>
	[Fact]
	public void Convert_HigherNameLimit_DoesNotRaiseTheImporterLimit()
	{
		// Arrange
		string name = new('n', 65);
		string legacy = Lines("Value " + name + @" (\S+)", "", "Start", "  ^a");
		ImportOptions options = Plain(TemplateLimits.Default with { MaxNameChars = 200 });

		// Act
		ImportResult result = ConvertLegacy(legacy, options);

		// Assert
		AssertFailed(result, "TX3008 1:1");
	}

	/// <summary>A template of a realistic size converts under the default limits: 150 values, 12 states and 600 rules.</summary>
	[Fact]
	public void Convert_LargeTemplateUnderTheDefaultLimits_Succeeds()
	{
		// Arrange
		StringBuilder legacy = new();
		for (int value = 0; value < 150; value++)
		{
			legacy.Append("Value V").Append(Inv(value)).Append(@" (\S+)").Append('\n');
		}

		legacy.Append('\n');
		for (int state = 0; state < 12; state++)
		{
			legacy.Append(state == 0 ? "Start" : "S" + Inv(state)).Append('\n');
			for (int rule = 0; rule < 50; rule++)
			{
				int value = ((state * 50) + rule) % 150;
				legacy.Append("  ^r").Append(Inv(rule)).Append(" ${V").Append(Inv(value)).Append('}');
				if (rule == 49)
				{
					legacy.Append(" -> S").Append(Inv((state + 1) % 12 == 0 ? 1 : (state + 1) % 12));
				}

				legacy.Append('\n');
			}

			legacy.Append('\n');
		}

		// Act
		ImportResult result = ConvertLegacy(legacy.ToString());

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		TemplateParseResult parsed = TextExtractTemplate.Parse(result.Text!);
		Assert.True(parsed.Succeeded, Describe(parsed.Diagnostics));
		Assert.Equal(150, parsed.Template!.FieldNames.Count);
		Assert.Equal(12, parsed.Template.StateNames.Count);
		Assert.Equal(600, parsed.Template.RuleCount);
	}
}
