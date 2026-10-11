// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Linting.LintSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of the findings about names: <c>TX0605</c> (a state name that differs from an earlier one only in case) and <c>TX0606</c>
/// (a field or state name of a template of format version 1 that is a keyword of format version 2). A duplicate field name is no
/// finding, because reading rejects it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NameFindingTests
{
	/// <summary>A state whose name differs only in case from an earlier state is reported at the later state, with the earlier name.</summary>
	[Fact]
	public void Lint_StateNameDifferingOnlyInCase_ReportsTheLaterState()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then goto START\nstate START\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0605);

		// Assert
		Assert.Single(findings);
		Assert.Equal("State 'START' differs only in case from state 'Start' declared earlier; state names are case-sensitive, so they are two states.", findings[0].Message);
		Assert.Equal(DiagnosticSeverity.Info, findings[0].Severity);
		Assert.Equal(["TX0605 5:7"], Render(findings));
	}

	/// <summary>The finding is at the name of the later state, wherever its line puts it.</summary>
	[Fact]
	public void Lint_StateNameDifferingOnlyInCaseWithExtraBlanks_GivesTheColumnOfTheLaterName()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then goto START\n\n  state     START\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0605);

		// Assert
		Assert.Equal(["TX0605 6:13"], Render(findings));
	}

	/// <summary>A third spelling names the first state that has the name, not the one before it.</summary>
	[Fact]
	public void Lint_ThreeSpellingsOfOneStateName_ReportsEachLaterOneAgainstTheFirst()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then goto START\nstate START\n  match `x` then goto start\nstate start\n  match `y` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0605);

		// Assert
		Assert.Equal(2, findings.Length);
		Assert.Contains("State 'START' differs only in case from state 'Start'", findings[0].Message, StringComparison.Ordinal);
		Assert.Contains("State 'start' differs only in case from state 'Start'", findings[1].Message, StringComparison.Ordinal);
	}

	/// <summary>The clean twin names the states differently.</summary>
	[Fact]
	public void Lint_StatesWithDifferentNames_ReportsNoStateNameDifferingInCase()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then goto Next\nstate Next\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0605);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A field cannot repeat the name of a field in another case: reading refuses the template, so the linter never sees one.</summary>
	[Fact]
	public void Parse_FieldNamesDifferingOnlyInCase_AreRefusedByReading()
	{
		// Arrange
		string template = "textextract 1\nfield Name `\\S+`\nfield NAME `\\S+`\nstate Start\n  match `{{Name}}` then emit\n";

		// Act
		TemplateParseResult parsed = TextExtractTemplate.Parse(template);

		// Assert
		Assert.False(parsed.Succeeded);
		Assert.Contains(parsed.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX0104);
	}

	/// <summary>The word <c>as</c> is reserved in every version, so reading refuses it as a name and the linter never sees one.</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("textextract 1")]
	[InlineData("textextract 2")]
	public void Parse_FieldOrStateNamedAs_IsRefusedByReading(string header)
	{
		// Arrange
		string asField = header + "\nfield as `\\S+`\nstate Start\n  match `x`\n";
		string asState = header + "\nfield A `\\S+`\nstate as\n  match `{{A}}`\n";

		// Act
		TemplateParseResult field = TextExtractTemplate.Parse(asField);
		TemplateParseResult state = TextExtractTemplate.Parse(asState);

		// Assert
		Assert.Contains(field.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX0111);
		Assert.Contains(state.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX0111);
		Assert.False(field.Succeeded);
		Assert.False(state.Succeeded);
	}

	/// <summary>A field or state of a template of format version 1 that is spelled like a keyword of version 2 is reported, field first and then state.</summary>
	[Fact]
	public void Lint_VersionOneNamesThatAreKeywordsOfVersionTwo_ReportsThem()
	{
		// Arrange
		string template = "textextract 1\nfield input `\\S+`\nstate Start\n  match `{{input}}` then goto expect\nstate expect\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0606);

		// Assert
		Assert.Equal(
			[
				"Field 'input' is spelled like a keyword of format version 2; the name stays valid, but another name avoids confusion if the template moves to format version 2.",
				"State 'expect' is spelled like a keyword of format version 2; the name stays valid, but another name avoids confusion if the template moves to format version 2.",
			],
			findings.Select(static finding => finding.Message));
		Assert.All(findings, static finding => Assert.Equal(DiagnosticSeverity.Info, finding.Severity));
		Assert.Equal(["TX0606 2:7", "TX0606 5:7"], Render(findings));
	}

	/// <summary>The findings for a field and for a state are each at their own name, wherever their lines put them.</summary>
	[Fact]
	public void Lint_VersionTwoKeywordNamesWithExtraBlanks_GiveTheColumnsOfTheNames()
	{
		// Arrange
		string template = "textextract 1\n# names\n\n   field   input `\\S+`\nstate Start\n  match `{{input}}` then goto expect\n  state  expect\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0606);

		// Assert
		Assert.Equal(["TX0606 4:12", "TX0606 7:10"], Render(findings));
	}

	/// <summary>Each of the three words is reported, as a field and as a state.</summary>
	/// <param name="word">The keyword of version 2.</param>
	[Theory]
	[InlineData("example")]
	[InlineData("input")]
	[InlineData("expect")]
	public void Lint_EachKeywordOfVersionTwo_IsReportedAsAFieldAndAsAState(string word)
	{
		// Arrange
		string asField = "textextract 1\nfield " + word + " `\\S+`\nstate Start\n  match `{{" + word + "}}` then emit\n";
		string asState = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then goto " + word + "\nstate " + word + "\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] fieldFindings = Lint(asField, DiagnosticCodes.TX0606);
		Diagnostic[] stateFindings = Lint(asState, DiagnosticCodes.TX0606);

		// Assert
		Assert.Equal("Field '" + word + "' is spelled like a keyword of format version 2; the name stays valid, but another name avoids confusion if the template moves to format version 2.", Assert.Single(fieldFindings).Message);
		Assert.Equal("State '" + word + "' is spelled like a keyword of format version 2; the name stays valid, but another name avoids confusion if the template moves to format version 2.", Assert.Single(stateFindings).Message);
	}

	/// <summary>The clean twin has the same names under the header of version 2, where the words are keywords already: nothing changes when the header is switched, so nothing is reported.</summary>
	[Fact]
	public void Lint_SameNamesInATemplateOfVersionTwo_ReportsNothing()
	{
		// Arrange
		string template = "textextract 2\nfield input `\\S+`\nstate Start\n  match `{{input}}` then goto expect\nstate expect\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0606);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>The finding is one of version 1 about the three words of version 2: version 3 reports nothing, and the word <c>fragment</c> is an ordinary name in version 1.</summary>
	/// <param name="version">The format version.</param>
	/// <param name="field">The field name.</param>
	/// <param name="state">The name of the second state.</param>
	[Theory]
	[InlineData("3", "input", "expect")]
	[InlineData("1", "fragment", "fragment")]
	public void Lint_NamesOfAnotherVersion_ReportNoKeywordName(string version, string field, string state)
	{
		// Arrange
		string template = "textextract " + version + "\nfield " + field + " `\\S+`\nstate Start\n  match `{{" + field + "}}` then goto " + state + "\nstate " + state + "\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0606);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>The keywords are lower case and compared as written: another spelling is an ordinary name.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("Input")]
	[InlineData("INPUT")]
	[InlineData("inputs")]
	[InlineData("line")]
	[InlineData("input_text")]
	public void Lint_NamesThatOnlyLookLikeKeywords_ReportsNothing(string name)
	{
		// Arrange
		string template = "textextract 1\nfield " + name + " `\\S+`\nstate Start\n  match `{{" + name + "}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0606);

		// Assert
		Assert.Empty(findings);
	}
}
