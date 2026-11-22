// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the verification parse (section 3.8 of docs/dev/textextract/converter-spec.md): after a conversion without error the importer reads its own output with the
/// engine's reader and appends that reader's diagnostics unchanged, with the positions of the produced text. This is how an unused
/// field, an unreachable state, an unknown transition target or a rule on the backtracking engine surface.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportVerificationTests
{
	private const string VALUE_A = @"Value A (\S+)";
	private const string RULE_A = "  ^a ${A}";
	private const string FIELD_A = @"field A `\S+`";
	private const string MATCH_A = "  match `a {{A}}`";

	/// <summary>A value that no rule references is converted as it is, and the engine warns with TX0112 at the name of the field line (section 3.3 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_ValueNeverReferenced_ConvertsAsIsAndWarnsWithTx0112()
	{
		// Arrange
		string legacy = Lines(VALUE_A, @"Value B (\S+)", "", "Start", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(FIELD_A, @"field B `\S+`", "", "state Start", MATCH_A), "TX0112 4:7");
		Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(result.Diagnostics).Severity);
	}

	/// <summary>A state that no rule targets and that is not the first is converted, and the engine warns with TX0206 at the name of the state line.</summary>
	[Fact]
	public void Convert_StateNeverTargeted_ConvertsAndWarnsWithTx0206()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "Orphan", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(FIELD_A, "", "state Start", MATCH_A, "", "state Orphan", "  match `b {{A}}`"), "TX0206 8:7");
		Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(result.Diagnostics).Severity);
	}

	/// <summary>A transition to a state that is not declared is found by the verification parse: TX0220 at the target name of the produced rule, and the result fails.</summary>
	[Fact]
	public void Convert_TransitionToAnUndeclaredState_IsTx0220FromTheVerificationParse()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} -> Nowhere");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX0220 6:29");
	}

	/// <summary>A transition target is case-sensitive: <c>done</c> is not the declared state <c>Done</c>.</summary>
	[Fact]
	public void Convert_TransitionTargetInAnotherCase_IsTx0220()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} -> done", "", "Done", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		Assert.Contains("TX0220 6:29", Positions(result));
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => IsImporterCode(diagnostic.Code));
	}

	/// <summary>A rule that runs on the backtracking engine is reported as TX0310, an information, at the opening backtick of the produced rule; the conversion succeeds.</summary>
	[Fact]
	public void Convert_LookAheadInARule_ReportsTx0310AsAnInformation()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A}(?=x)");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(FIELD_A, "", "state Start", "  match `a {{A}}(?=x)`"), "TX0310 6:9");
		Assert.Equal(DiagnosticSeverity.Info, Assert.Single(result.Diagnostics).Severity);
	}

	/// <summary>A look-around in the body of a value makes the rules that reference it run on the backtracking engine.</summary>
	[Fact]
	public void Convert_LookAroundInAValueBody_ReportsTx0310ForTheRulesThatUseIt()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+(?<!x))", @"Value B (\d+)", "", "Start", "  ^a ${A}", "  ^b ${B}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(
			result,
			Converted(@"field A `\S+(?<!x)`", @"field B `\d+`", "", "state Start", "  match `a {{A}}`", "  match `b {{B}}`"),
			"TX0310 7:9");
	}

	/// <summary>The warnings and informations of the reader do not fail the conversion: the result has its text and keeps them all, importer diagnostics first.</summary>
	[Fact]
	public void Convert_WarningsAndInformations_DoNotFailTheConversion()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)(?=\s)", @"Value B (\S+)", "", "Start", "  ^a{,2} ${A}", "", "Orphan", "  ^o ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.NotNull(result.Text);
		AssertDiagnostics(result, "TX3052 1:1", "TX3051 5:1", "TX0112 4:7", "TX0310 7:9", "TX0206 9:7", "TX0310 10:9");
	}

	/// <summary>With the notice the diagnostics of the reader refer to the produced text and move down by five lines; the importer's own keep the line of the legacy source.</summary>
	[Fact]
	public void Convert_WithNotice_ShiftsTheReaderDiagnosticsByFiveLines()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)(?=\s)", "", "Start", "  ^a ${A}");

		// Act
		ImportResult plain = ConvertLegacy(legacy, Plain());
		ImportResult noticed = ConvertLegacy(legacy, Noticed());

		// Assert
		AssertDiagnostics(plain, "TX3052 1:1", "TX0310 6:9");
		AssertDiagnostics(noticed, "TX3052 1:1", "TX0310 11:9");
		Assert.Equal(Notice(SOURCE_PATH, UPSTREAM_TAG) + plain.Text, noticed.Text);
	}

	/// <summary>The reader's file-level diagnostics keep the position 1:1 whatever the notice: a template left without a field is TX0109 at 1:1.</summary>
	[Fact]
	public void Convert_WithNoticeAndATemplateWithoutAcceptedField_ReportsTx0109AtOneOne()
	{
		// Arrange
		string name = new('n', 20);
		string legacy = Lines("Value " + name + @" (\S+)", "", "Start", "  ^a ${" + name + "}");
		ImportOptions options = Noticed(TemplateLimits.Default with { MaxNameChars = 10 });

		// Act
		ImportResult result = ConvertLegacy(legacy, options);

		// Assert
		AssertFailed(result, "TX0109 1:1", "TX0103 8:7", "TX0306 11:9");
	}

	/// <summary>The result of the verification parse is exactly what the engine's reader says about the produced text: the same diagnostics, in the same order.</summary>
	[Fact]
	public void Convert_SucceededResult_CarriesTheReaderDiagnosticsOfTheProducedTextUnchanged()
	{
		// Arrange
		string legacy = Lines(VALUE_A, @"Value B (\S+)", "", "Start", "  ^a ${A}(?=x)", "", "Orphan", "  ^o ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy, Noticed());

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		TemplateParseResult parsed = TextExtractTemplate.Parse(result.Text!);
		Diagnostic[] fromReader = [.. parsed.Diagnostics];
		Diagnostic[] fromImporter = [.. result.Diagnostics.Where(static diagnostic => !IsImporterCode(diagnostic.Code))];
		Assert.Equal(fromReader, fromImporter);
		Assert.NotEmpty(fromReader);
	}

	/// <summary>A conversion that succeeds produces text that the engine's reader accepts without any error, whatever warnings it carries.</summary>
	[Fact]
	public void Convert_SucceededResult_TextParsesWithoutErrors()
	{
		// Arrange
		string legacy = TemplateImportGoldenTests.GoldenLegacy();

		// Act
		ImportResult result = ConvertLegacy(legacy, Noticed());
		TemplateParseResult parsed = TextExtractTemplate.Parse(result.Text!);

		// Assert
		Assert.True(result.Succeeded);
		Assert.True(parsed.Succeeded, Describe(parsed.Diagnostics));
		Assert.DoesNotContain(parsed.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}
}
