// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// One test per diagnostic code of the template importer (section 6.5): TX3002 to TX3052 and the reader's TX0001 for a text over the
/// limit. Each test converts one small legacy text that has exactly that defect, and asserts the single diagnostic with its name, its
/// severity, its line, its column 1, and a message that is not blank and names what the code says it names. The wording of a message
/// is not asserted (section 6.5: code, severity and line only).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateImportDiagnosticCodeTests
{
	private const string VALUE_A = @"Value A (\S+)";
	private const string RULE_A = "  ^a ${A}";

	/// <summary>The codes TX3001 and TX3027 are intentionally unassigned (section 6.5): they have no name.</summary>
	/// <param name="code">The code.</param>
	[Theory]
	[InlineData("TX3001")]
	[InlineData("TX3027")]
	public void Code_Unassigned_HasNoName(string code)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(code);

		// Act
		string? name = ImportDiagnosticCodes.GetName(code);

		// Assert
		Assert.Null(name);
	}

	/// <summary>TX0001: a legacy text longer than the size limit is rejected with the reader's TX0001 at 1:1, and nothing else is examined (E.IMPORT-3, E.IMPORT-4).</summary>
	[Fact]
	public void Convert_TextOverTheLimit_ReportsTx0001()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A);
		ImportOptions options = Plain(TemplateLimits.Default with { MaxTemplateChars = legacy.Length - 1 });

		// Act
		ImportResult result = LegacyTemplateImporter.Convert(legacy, options);

		// Assert
		AssertFailed(result, "TX0001 1:1");
		Diagnostic diagnostic = AssertOnly(result, "TX0001", DiagnosticSeverity.Error, 1, 1);
		Assert.Contains(Inv(legacy.Length), diagnostic.Message, StringComparison.Ordinal);
		Assert.Contains(Inv(legacy.Length - 1), diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3002: a Value line after a state header, here behind the EOF header.</summary>
	[Fact]
	public void Convert_ValueAfterState_ReportsTx3002()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "EOF", @"Value Required B (\S+)");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3002 7:1");
		AssertOnly(result, "TX3002", DiagnosticSeverity.Error, 7, 1);
	}

	/// <summary>TX3003: more than two words before the regular expression.</summary>
	[Fact]
	public void Convert_MalformedValue_ReportsTx3003()
	{
		// Arrange
		string legacy = Lines(@"Value A B C (\S+)", "", "Start", "  ^a");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3003 1:1");
		AssertOnly(result, "TX3003", DiagnosticSeverity.Error, 1, 1);
	}

	/// <summary>TX3004: an unknown option, which the message names.</summary>
	[Fact]
	public void Convert_UnknownValueOption_ReportsTx3004()
	{
		// Arrange
		string legacy = Lines(@"Value Required,Bogus A (\S+)", "", "Start", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3004 1:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3004", DiagnosticSeverity.Error, 1, 1);
		Assert.Contains("Bogus", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3005: a repeated option, which the message names.</summary>
	[Fact]
	public void Convert_DuplicateValueOption_ReportsTx3005()
	{
		// Arrange
		string legacy = Lines(@"Value Filldown,Required,Filldown A (\S+)", "", "Start", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3005 1:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3005", DiagnosticSeverity.Error, 1, 1);
		Assert.Contains("Filldown", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3006: a regular expression that does not end with a closing parenthesis.</summary>
	[Fact]
	public void Convert_InvalidValueRegex_ReportsTx3006()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)x", "", "Start", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3006 1:1");
		AssertOnly(result, "TX3006", DiagnosticSeverity.Error, 1, 1);
	}

	/// <summary>TX3007: two names equal ignoring case, reported at the second Value line with the name.</summary>
	[Fact]
	public void Convert_DuplicateValue_ReportsTx3007()
	{
		// Arrange
		string legacy = Lines(@"Value Alpha (\S+)", @"Value ALPHA (\d+)", "", "Start", "  ^a ${Alpha}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3007 2:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3007", DiagnosticSeverity.Error, 2, 1);
		Assert.Contains("alpha", diagnostic.Message, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>TX3008: a reserved word as a name, which the message names.</summary>
	[Fact]
	public void Convert_InvalidValueName_ReportsTx3008()
	{
		// Arrange
		string legacy = Lines(@"Value type (\S+)", "", "Start", "  ^a ${type}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3008 1:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3008", DiagnosticSeverity.Error, 1, 1);
		Assert.Contains("type", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3010: a header directly after the header of an empty state.</summary>
	[Fact]
	public void Convert_StateHeaderWithoutBlankLine_ReportsTx3010()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "Other", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3010 4:1");
		AssertOnly(result, "TX3010", DiagnosticSeverity.Error, 4, 1);
	}

	/// <summary>TX3011: a header that is not a name, which the message names.</summary>
	[Fact]
	public void Convert_InvalidStateHeader_ReportsTx3011()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "Bad-Name", "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3011 6:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3011", DiagnosticSeverity.Error, 6, 1);
		Assert.Contains("Bad-Name", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3012: a second header with one name, which the message names.</summary>
	[Fact]
	public void Convert_DuplicateStateHeader_ReportsTx3012()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "Other", "  ^b", "", "Other", "  ^c");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3012 9:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3012", DiagnosticSeverity.Error, 9, 1);
		Assert.Contains("Other", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3013: a rule under End, reported at the rule, with the state in the message.</summary>
	[Fact]
	public void Convert_ReservedStateWithRules_ReportsTx3013()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "End", "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3013 7:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3013", DiagnosticSeverity.Error, 7, 1);
		Assert.Contains("End", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3014: no state named Start, reported at 1:1.</summary>
	[Fact]
	public void Convert_MissingStartState_ReportsTx3014()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Main", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3014 1:1");
		AssertOnly(result, "TX3014", DiagnosticSeverity.Error, 1, 1);
	}

	/// <summary>TX3015: Start declared second, reported at the line of its header.</summary>
	[Fact]
	public void Convert_StartNotFirst_ReportsTx3015()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Main", RULE_A, "", "Start", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3015 6:1");
		AssertOnly(result, "TX3015", DiagnosticSeverity.Error, 6, 1);
	}

	/// <summary>TX3016: no Value line, reported at 1:1.</summary>
	[Fact]
	public void Convert_NoValues_ReportsTx3016()
	{
		// Arrange
		string legacy = Lines("# no values", "Start", "  ^a");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3016 1:1");
		AssertOnly(result, "TX3016", DiagnosticSeverity.Error, 1, 1);
	}

	/// <summary>TX3020: a rule line before the first state header.</summary>
	[Fact]
	public void Convert_RuleOutsideBlock_ReportsTx3020()
	{
		// Arrange
		string legacy = Lines(VALUE_A, RULE_A, "", "Start", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 2:1");
		AssertOnly(result, "TX3020", DiagnosticSeverity.Error, 2, 1);
	}

	/// <summary>TX3021: an indented line that does not start with a caret.</summary>
	[Fact]
	public void Convert_MalformedRuleLine_ReportsTx3021()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ${A} -> Record");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3021 4:1");
		AssertOnly(result, "TX3021", DiagnosticSeverity.Error, 4, 1);
	}

	/// <summary>TX3022: an arrow that is not followed by whitespace.</summary>
	[Fact]
	public void Convert_MalformedArrow_ReportsTx3022()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} ->Clear");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3022 4:1");
		AssertOnly(result, "TX3022", DiagnosticSeverity.Error, 4, 1);
	}

	/// <summary>TX3023: two arrows preceded by whitespace.</summary>
	[Fact]
	public void Convert_AmbiguousArrow_ReportsTx3023()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a -> b ${A} -> Record");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3023 4:1");
		AssertOnly(result, "TX3023", DiagnosticSeverity.Error, 4, 1);
	}

	/// <summary>TX3024: text after the arrow that is not an action, which the message shows.</summary>
	[Fact]
	public void Convert_MalformedAction_ReportsTx3024()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} -> Record Other extra");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3024 4:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3024", DiagnosticSeverity.Error, 4, 1);
		Assert.Contains("Record", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3025: a dollar that is neither a doubled dollar nor a reference.</summary>
	[Fact]
	public void Convert_UnsupportedDollar_ReportsTx3025()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} $");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3025 4:1");
		AssertOnly(result, "TX3025", DiagnosticSeverity.Error, 4, 1);
	}

	/// <summary>TX3026: a reference to a value that is not declared, which the message names.</summary>
	[Fact]
	public void Convert_UndeclaredValue_ReportsTx3026()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${Missing}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3026 4:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3026", DiagnosticSeverity.Error, 4, 1);
		Assert.Contains("Missing", diagnostic.Message, StringComparison.Ordinal);
	}

	/// <summary>TX3028: <c>Continue</c> together with a state.</summary>
	[Fact]
	public void Convert_ContinueWithState_ReportsTx3028()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} -> Continue.Clear Other", "", "Other", "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3028 4:1");
		AssertOnly(result, "TX3028", DiagnosticSeverity.Error, 4, 1);
	}

	/// <summary>TX3029: an atomic group in a rule pattern.</summary>
	[Fact]
	public void Convert_UntranslatablePattern_ReportsTx3029()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A}(?>b)");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3029 4:1");
		AssertOnly(result, "TX3029", DiagnosticSeverity.Error, 4, 1);
	}

	/// <summary>TX3050: a warning; the conversion succeeds and the rule keeps the arrow text as pattern.</summary>
	[Fact]
	public void Convert_ArrowKeptAsPattern_ReportsTx3050AsAWarning()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A}-> Clear");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(@"field A `\S+`", "", "state Start", "  match `a {{A}}-> Clear`"), "TX3050 4:1");
		AssertOnly(result, "TX3050", DiagnosticSeverity.Warning, 4, 1);
	}

	/// <summary>TX3051: an information; the conversion succeeds and the quantifier is rewritten.</summary>
	[Fact]
	public void Convert_BraceRewritten_ReportsTx3051AsAnInformation()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a{,9} ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(@"field A `\S+`", "", "state Start", "  match `a{0,9} {{A}}`"), "TX3051 4:1");
		AssertOnly(result, "TX3051", DiagnosticSeverity.Info, 4, 1);
	}

	/// <summary>TX3052: an information at the Value line of a value with text after its first group, which the message names.</summary>
	[Fact]
	public void Convert_ValueSuffixRepeated_ReportsTx3052AsAnInformation()
	{
		// Arrange
		string legacy = Lines(@"Value Sfx (\S+)(?:x)", "", "Start", "  ^a ${Sfx}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertConverted(result, Converted(@"field Sfx `\S+`", "", "state Start", "  match `a {{Sfx}}(?:x)`"), "TX3052 1:1");
		Diagnostic diagnostic = AssertOnly(result, "TX3052", DiagnosticSeverity.Info, 1, 1);
		Assert.Contains("Sfx", diagnostic.Message, StringComparison.Ordinal);
	}

	private static Diagnostic AssertOnly(ImportResult result, string code, DiagnosticSeverity severity, int line, int column)
	{
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(code, diagnostic.Code);
		Assert.Equal(severity, diagnostic.Severity);
		Assert.Equal(line, diagnostic.Line);
		Assert.Equal(column, diagnostic.Column);
		Assert.Null(diagnostic.Source);
		Assert.False(string.IsNullOrWhiteSpace(diagnostic.Message));
		Assert.False(diagnostic.Message.Contains('\n', StringComparison.Ordinal));
		Assert.NotNull(NameOf(code));
		Assert.Equal(ExpectedName(code), NameOf(code));
		foreach (string placeholder in (string[])["<name>", "<word>", "<text>", "<construct>", "<which>", "<value>", "<length>", "<limit>"])
		{
			Assert.DoesNotContain(placeholder, diagnostic.Message, StringComparison.Ordinal);
		}

		return diagnostic;
	}

	// The importer reports its own codes (TX3nnn) and the engine's TX0001 for a text over the size limit; each registry names its own.
	private static string? NameOf(string code)
	{
		return ImportDiagnosticCodes.GetName(code) ?? DiagnosticCodes.GetName(code);
	}

	private static string ExpectedName(string code)
	{
		return code switch
		{
			"TX0001" => "TextTooLarge",
			"TX3002" => "ValueAfterState",
			"TX3003" => "MalformedValue",
			"TX3004" => "UnknownValueOption",
			"TX3005" => "DuplicateValueOption",
			"TX3006" => "InvalidValueRegex",
			"TX3007" => "DuplicateValue",
			"TX3008" => "InvalidValueName",
			"TX3010" => "StateHeaderWithoutBlankLine",
			"TX3011" => "InvalidStateHeader",
			"TX3012" => "DuplicateStateHeader",
			"TX3013" => "ReservedStateWithRules",
			"TX3014" => "MissingStartState",
			"TX3015" => "StartNotFirst",
			"TX3016" => "NoValues",
			"TX3020" => "RuleOutsideBlock",
			"TX3021" => "MalformedRuleLine",
			"TX3022" => "MalformedArrow",
			"TX3023" => "AmbiguousArrow",
			"TX3024" => "MalformedAction",
			"TX3025" => "UnsupportedDollar",
			"TX3026" => "UndeclaredValue",
			"TX3028" => "ContinueWithState",
			"TX3029" => "UntranslatablePattern",
			"TX3050" => "ArrowKeptAsPattern",
			"TX3051" => "BraceRewritten",
			"TX3052" => "ValueSuffixRepeated",
			_ => throw new ArgumentOutOfRangeException(nameof(code), code, "No expected name for this code."),
		};
	}
}
