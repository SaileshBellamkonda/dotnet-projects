// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Tests of the state headers, the blocks and the recovery model (sections 3.1 and 3.6 of docs/dev/textextract/converter-spec.md, appendix A.5): header names, the blank line
/// between states, invalid blocks and their cascades, the whole-file checks, and the order and the content of the diagnostics when
/// several problems occur.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateImportStateTests
{
	private const string VALUE_A = @"Value A (\S+)";
	private const string RULE_A = "  ^a ${A}";
	private const string FIELD_A = @"field A `\S+`";
	private const string MATCH_A = "  match `a {{A}}`";

	/// <summary>The rules of an invalid block are read and checked like any others, but they are not written: no TX3020 for them, and their own errors are reported.</summary>
	[Fact]
	public void Convert_RulesUnderAnInvalidHeader_AreCheckedButNotReportedAsOutsideABlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "Bad Name", "  ^b", "  x", "  ^c ${A} ->Record");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3011 6:1", "TX3021 8:1", "TX3022 9:1");
	}

	// ---------------------------------------------------------------- reserved states

	/// <summary>A rule under EOF or End is TX3013 at the rule, every such rule is reported, and a blank line ends the block as usual.</summary>
	/// <param name="state">The reserved state.</param>
	[Theory]
	[InlineData("EOF")]
	[InlineData("End")]
	public void Convert_RulesUnderAReservedState_AreTx3013(string state)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(state);
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", state, "  ^b", "  ^c ${A} -> Record", "", "  ^d");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3013 7:1", "TX3013 8:1", "TX3020 10:1");
	}

	/// <summary>An empty End state, an empty EOF state, and comments inside them, are accepted.</summary>
	[Fact]
	public void Convert_ReservedStatesWithOnlyComments_AreAccepted()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "End", "# nothing here", "", "EOF", "  # nor here");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "state Start", MATCH_A, "", "# nothing here", "", "at-end discard", "  # nor here"), text);
	}

	/// <summary>A state without rules other than End and EOF converts to a state line alone (appendix A.5).</summary>
	[Fact]
	public void Convert_StateWithoutRules_IsAStateLineAlone()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${A} -> Done", "", "Done");

		// Act
		string text = ConvertText(legacy);

		// Assert
		Assert.Equal(Converted(FIELD_A, "", "state Start", "  match `a {{A}}` then goto Done", "", "state Done"), text);
	}

	// ---------------------------------------------------------------- Start

	/// <summary>A template without a state named Start is TX3014 at 1:1; the name is case-sensitive.</summary>
	/// <param name="header">The only header of the template.</param>
	[Theory]
	[InlineData("Begin")]
	[InlineData("start")]
	[InlineData("START")]
	[InlineData("Start2")]
	[InlineData("End")]
	[InlineData("EOF")]
	public void Convert_TemplateWithoutStart_IsTx3014(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);

		// Act
		ImportResult result = ConvertLegacy(Lines(VALUE_A, "", header));

		// Assert
		AssertFailed(result, "TX3014 1:1");
	}

	/// <summary>A Start that is not the first header is TX3015 at the line of the Start header, however many headers come before it.</summary>
	[Fact]
	public void Convert_StartNotFirst_IsTx3015AtTheStartHeader()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "One", "  ^a ${A}", "", "Two", "  ^b", "", "Start", "  ^c");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3015 9:1");
	}

	/// <summary>EOF or End before Start is a first header that is not Start: TX3015.</summary>
	/// <param name="first">The first header.</param>
	[Theory]
	[InlineData("EOF")]
	[InlineData("End")]
	public void Convert_ReservedStateBeforeStart_IsTx3015(string first)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(first);

		// Act
		ImportResult result = ConvertLegacy(Lines(VALUE_A, "", first, "", "Start", RULE_A));

		// Assert
		AssertFailed(result, "TX3015 5:1");
	}

	/// <summary>The whole-file checks run whatever else was found: a template with no Start, no values and a bad rule reports them together, sorted.</summary>
	[Fact]
	public void Convert_WholeFileChecks_RunAfterOtherErrorsAndSortIntoPlace()
	{
		// Arrange
		string legacy = Lines("Begin", "  ^a ${B}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3014 1:1", "TX3016 1:1", "TX3026 2:1");
	}

	// ---------------------------------------------------------------- blocks and headers around lines that fail

	/// <summary>A Value line after a state header is TX3002 and leaves the block as it was, like a comment: the rule after it still belongs to the state above (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_ValueLineInsideABlock_IsTx3002AndTheRuleAfterItStaysInTheBlock()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, @"Value B (\S+)", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3002 5:1");
	}

	/// <summary>A header right after a misplaced Value line still follows the last line of the state above it: TX3010 (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_HeaderRightAfterAMisplacedValueLine_IsTx3010()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, @"Value B (\S+)", "Other", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3002 5:1", "TX3010 6:1");
	}

	/// <summary>A rule line outside every block (TX3020) belongs to no state: a header that directly follows it is not TX3010 (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_HeaderRightAfterARuleOutsideABlock_IsNotTx3010()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "  ^a", "Start", "  ^b ${A}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 2:1");
	}

	/// <summary>A second End header is TX3012 like a second EOF header: End is a name like the others for the duplicate check (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_DuplicateEndHeader_IsTx3012()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "End", "", "End");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3012 8:1");
	}

	/// <summary>
	/// A rule under a repeated EOF or End header is checked like a rule of any invalid block and is not TX3013, which is for the first
	/// header of the reserved name (section 6.5 and section 3.6 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="state">The reserved state, written twice.</param>
	[Theory]
	[InlineData("EOF")]
	[InlineData("End")]
	public void Convert_RuleUnderARepeatedReservedHeader_IsNotTx3013(string state)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(state);
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", state, "", state, "  ^b");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3012 8:1");
	}

	/// <summary>A header rejected for its name is still a header: a Start behind it is not the first header, TX3015 at the line of the Start header (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_RejectedHeaderBeforeStart_CountsForTx3015()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Not A Name", "", "Start", RULE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3011 3:1", "TX3015 5:1");
	}

	/// <summary>An empty reference <c>${}</c> names no Value: TX3026, and the message quotes the empty name (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_EmptyReference_IsTx3026WithTheEmptyName()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a ${}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3026 4:1");
		Assert.Equal("Value '' is not declared.", Assert.Single(result.Diagnostics).Message);
	}

	/// <summary>The brace rewrite is reported for a rule line that passes every check, also under a header rejected for its name (section 6.5 and section 3.6 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_BraceQuantifierUnderAnInvalidHeader_IsReported()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", RULE_A, "", "Not A Name", "  ^b{,3}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3011 6:1", "TX3051 7:1");
		Assert.Equal(DiagnosticSeverity.Info, result.Diagnostics[1].Severity);
	}

	/// <summary>A misplaced Value line is a line of the Value kind: a template whose only Value line is misplaced is not a template without values, no TX3016 (section 3.6 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_OnlyAMisplacedValueLine_DoesNotReportTx3016()
	{
		// Arrange
		string legacy = Lines("Start", "  ^a", "", VALUE_A);

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3002 4:1");
	}

	// ---------------------------------------------------------------- order and content of the diagnostics

	/// <summary>The diagnostics come sorted by line, so a problem found at the end of the file (Start not first) stands between earlier and later ones.</summary>
	[Fact]
	public void Convert_DiagnosticsFoundOutOfOrder_AreSortedByLine()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Other", "  ^b ${B}", "", "Start", "  ^c ${C}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3026 4:1", "TX3015 6:1", "TX3026 7:1");
	}

	/// <summary>
	/// Several diagnostics of one line are sorted by code, not by the order in which they were found: TX3050 can precede a failure on
	/// its line, and the sort puts the lower code first (section 6.1 and section 3.6 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	[Fact]
	public void Convert_Tx3050BeforeAFailureOnTheSameLine_IsSortedByCode()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a-> x ${B}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3026 4:1", "TX3050 4:1");
	}

	/// <summary>The warning TX3050 stays in the result whatever the rest of its line reports, and a later code of the line (TX3029) sorts after it by number.</summary>
	[Fact]
	public void Convert_Tx3050WithAnUntranslatableConstruct_ReportsBoth()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a-> x ${A}(?P<n>b)");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3029 4:1", "TX3050 4:1");
		Assert.Equal(DiagnosticSeverity.Warning, result.Diagnostics[1].Severity);
	}

	/// <summary>TX3050 is reported once per rule line, however many such arrows the line holds, and for each line that holds one.</summary>
	[Fact]
	public void Convert_Tx3050_IsReportedOncePerRuleLine()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a-> b-> c ${A}", "  ^d ${A}-> Record", "  ^e", "  ^f-> g");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		AssertDiagnostics(result, "TX3050 4:1", "TX3050 5:1", "TX3050 7:1");
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity));
	}

	/// <summary>A rule that has a whitespace-preceded arrow gets no TX3050 even when the arrow is malformed: the warning is for rules without any arrow (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_RuleWithAMalformedArrowAndAPatternTextArrow_ReportsOnlyTheArrowProblem()
	{
		// Arrange
		string legacy = Lines(VALUE_A, "", "Start", "  ^a-> x ${A} ->Record");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3022 4:1");
	}

	/// <summary>The importer goes on after an error: one pass reports every independent problem, each line at most one error (section 3.6 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_ManyIndependentProblems_AreAllReportedInOnePass()
	{
		// Arrange
		string legacy = Lines(
			@"Value Bogus A (\S+)",
			@"Value B (\S+)",
			@"Value B (\d+)",
			@"Value 1C (\S+)",
			"",
			"Start",
			"  ^a ${B}",
			"  ^b ${A} ->",
			"  ^c ${Z}",
			"  ^d ->Record",
			"",
			"Bad Name",
			"  ^e",
			"",
			"Start",
			"  ^f");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3004 1:1", "TX3007 3:1", "TX3008 4:1", "TX3026 9:1", "TX3022 10:1", "TX3011 12:1", "TX3012 15:1");
	}

	/// <summary>A conversion that fails produces no text, and its diagnostics are the importer's own only: the verification parse does not run (section 3.6 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_FailedConversion_DoesNotRunTheVerificationParse()
	{
		// Arrange
		string legacy = Lines(VALUE_A, @"Value B (\S+)", "", "Start", "  ^a ${A} -> Nowhere", "  ^b ${Z}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3026 6:1");
		Assert.All(result.Diagnostics, static diagnostic => Assert.True(IsImporterCode(diagnostic.Code)));
	}
}
