// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

public sealed partial class TemplateImportActionTests
{
	/// <summary>
	/// The actions of the table that are not valid: a text that is not an action is TX3024. <c>Error</c> is the abort keyword only as the
	/// first word of the action, so an <c>Error</c> after an operation, or joined to one with a dot, is such a text (section 3.1 of docs/dev/textextract/converter-spec.md and section 6.5 and A.4).
	/// </summary>
	public static TheoryData<string> MalformedActions => new()
	{
		"Recrod now",
		"Record Error",
		"Next Error",
		"Clear Error",
		"Next.Record Error",
		"Error.Record",
		"Record.Error",
		"Error a b",
		"Next.Bogus",
		"Bogus.Record",
		"Next.Next",
		"Record.Record",
		"Continue.Continue",
		"Record Other extra",
		"Next Other extra",
		"Record.Next",
		"Do-ne",
		"Error \"unclosed",
		"(Record)",
		"Record,Other",
	};

	/// <summary>The actions that combine <c>Continue</c> with a state: TX3028.</summary>
	public static TheoryData<string> ContinueWithState => new()
	{
		"Continue Other",
		"Continue.Record Other",
		"Continue.NoRecord Other",
		"Continue.Clear Done",
		"Continue.Clearall Other",
		"Continue End",
		"Continue EOF",
	};

	// ---------------------------------------------------------------- refused actions and arrows

	/// <summary>A text after the arrow that is not an action is TX3024, reported at the line of the rule and nothing else.</summary>
	/// <param name="action">The text after the arrow.</param>
	[Theory]
	[MemberData(nameof(MalformedActions))]
	public void Convert_MalformedAction_IsTx3024(string action)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(action);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold("  ^a ${A} -> " + action));

		// Assert
		AssertFailed(result, "TX3024 5:1");
	}

	/// <summary><c>Continue</c> together with a state is TX3028, not TX3024.</summary>
	/// <param name="action">The text after the arrow.</param>
	[Theory]
	[MemberData(nameof(ContinueWithState))]
	public void Convert_ContinueWithState_IsTx3028(string action)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(action);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold("  ^a ${A} -> " + action));

		// Assert
		AssertFailed(result, "TX3028 5:1");
	}

	/// <summary>An arrow preceded by whitespace and not followed by whitespace or the end of the line is TX3022.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[InlineData("  ^a ${A} ->Record")]
	[InlineData("  ^a ${A} ->(x)")]
	[InlineData("  ^a ${A} ->-")]
	[InlineData("  ^a ${A}\t->Record")]
	[InlineData("  ^a ${A}  ->Record")]
	public void Convert_ArrowNotFollowedByWhitespace_IsTx3022(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3022 5:1");
	}

	/// <summary>Two or more arrows preceded by whitespace are TX3023, also when one of them is not followed by whitespace: several arrows are checked first.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[InlineData("  ^a ${A} -> Next -> Record")]
	[InlineData("  ^a ${A} ->  -> ")]
	[InlineData("  ^a ${A}\t-> Record\t-> Other")]
	[InlineData("  ^a -> x ${A} -> Record")]
	[InlineData("  ^a ${A} ->Record -> x")]
	public void Convert_SeveralArrows_IsTx3023(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3023 5:1");
	}

	/// <summary>A rule line that does not start with <c>^</c> after its indentation is TX3021, whatever else it holds.</summary>
	/// <param name="rule">The legacy rule line.</param>
	[Theory]
	[InlineData("  a ${A}")]
	[InlineData("  -> Record")]
	[InlineData("  ${A}")]
	[InlineData("\ta ${A} -> Record")]
	[InlineData(" a")]
	[InlineData("  .*")]
	public void Convert_RuleWithoutCaret_IsTx3021(string rule)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rule);

		// Act
		ImportResult result = ConvertLegacy(RuleScaffold(rule));

		// Assert
		AssertFailed(result, "TX3021 5:1");
	}

	/// <summary>An indented line before any state header, or after a blank line, is TX3020, and every such line is reported (section 3.1 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_RuleLinesOutsideAnyBlock_AreAllReported()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "  ^a", "  ^b", "", "Start", "  ^c ${A}", "", "  ^d", "\t^e", "  ^f");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 2:1", "TX3020 3:1", "TX3020 8:1", "TX3020 9:1", "TX3020 10:1");
	}

	/// <summary>The place of a rule line is its first check: a rule outside a block is TX3020 even when it is also malformed in every other way.</summary>
	[Fact]
	public void Convert_RuleLineOutsideABlock_IsTx3020BeforeAnyOtherCheck()
	{
		// Arrange
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A}", "", "  not a rule $A ->x -> y -> z");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3020 6:1");
	}

	/// <summary>A rule under an EOF or End state is TX3013: the state of the rule is checked right after its place and before anything else, and every such rule is reported.</summary>
	/// <param name="state">The reserved state.</param>
	[Theory]
	[InlineData("EOF")]
	[InlineData("End")]
	public void Convert_RuleUnderReservedState_IsTx3013BeforeAnyOtherCheck(string state)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(state);
		string legacy = Lines(@"Value A (\S+)", "", "Start", "  ^a ${A}", "", state, "  not a rule $A -> x -> y", "  ^b ${Z}");

		// Act
		ImportResult result = ConvertLegacy(legacy);

		// Assert
		AssertFailed(result, "TX3013 7:1", "TX3013 8:1");
	}
}
