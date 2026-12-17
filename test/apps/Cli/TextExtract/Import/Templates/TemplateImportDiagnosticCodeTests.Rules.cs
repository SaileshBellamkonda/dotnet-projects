// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

public sealed partial class TemplateImportDiagnosticCodeTests
{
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
}
