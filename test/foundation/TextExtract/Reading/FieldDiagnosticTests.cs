// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One or more tests for each of the template diagnostics TX0101 to TX0115 of section 6.2 of the TextExtract specification, the field and <c>at-end</c> directives:
/// each asserts code, severity, line and column, and the outcome of the read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FieldDiagnosticTests
{
	/// <summary>TX0101: a field after the first state is reported at the keyword, and the line is dropped.</summary>
	[Fact]
	public void Read_TX0101_FieldAfterAState_ReportsAtTheKeyword()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  field B `y`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0101", DiagnosticSeverity.Error, 5, 3);
	}

	/// <summary>TX0101: a state line that was rejected still counts as a state line.</summary>
	[Fact]
	public void Read_TX0101_FieldAfterARejectedState_IsStillTooLate()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state Bad-Name", "field B `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0202 3:7", "TX0101 4:1");
	}

	/// <summary>TX0101: a state line that was dropped for a lexical error does not count as a state line.</summary>
	[Fact]
	public void Read_TX0101_FieldAfterALexicallyDroppedStateLine_IsNotTooLate()
	{
		// Arrange
		string source = Lines("textextract 1", "state S $", "field OK `y`", "state T", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 2:9");
	}

	/// <summary>TX0102: a field line without a name word and a pattern literal is reported at the keyword.</summary>
	/// <param name="line">The field line.</param>
	[Theory]
	[InlineData("field")]
	[InlineData("field A")]
	[InlineData("field `x`")]
	[InlineData("field A \"x\"")]
	[InlineData("field A B `x`")]
	[InlineData("field 1A")]
	[InlineData("field A, `x`")]
	public void Read_TX0102_FieldWithoutNameAndPattern_ReportsAtTheKeyword(string line)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0102", DiagnosticSeverity.Error, 3, 1);
	}

	/// <summary>TX0102: the keyword position is the position, also when the line is indented.</summary>
	[Fact]
	public void Read_TX0102_IndentedMalformedField_ReportsAtTheKeyword()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "\t field A", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0102", DiagnosticSeverity.Error, 3, 3);
	}

	/// <summary>TX0103: a name of 65 characters, one above the default limit, is reported at the name.</summary>
	[Fact]
	public void Read_TX0103_NameOf65Characters_ReportsAtTheName()
	{
		// Arrange
		string name = "F" + new string('n', 64);
		string source = Lines("textextract 1", "field OK `y`", "field " + name + " `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(65, name.Length);
		AssertOnly(result, "TX0103", DiagnosticSeverity.Error, 3, 7);
	}

	/// <summary>TX0103: a name with a hyphen is reported at the name.</summary>
	[Fact]
	public void Read_TX0103_NameWithAHyphen_ReportsAtTheName()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field my-field `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0103", DiagnosticSeverity.Error, 3, 7);
	}

	/// <summary>TX0104: the same name twice is reported at the name of the second, and the first declaration stands.</summary>
	[Fact]
	public void Read_TX0104_SameNameTwice_ReportsAtTheSecond()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field   OK `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0104", DiagnosticSeverity.Error, 3, 9);
	}

	/// <summary>TX0104: names that differ only in case are duplicates, and the earlier declaration is the one that is referenced.</summary>
	[Fact]
	public void Read_TX0104_NamesDifferingInCase_KeepTheEarlierDeclaration()
	{
		// Arrange
		string source = Lines("textextract 1", "field Vlan `y`", "field VLAN `x`", "state S", "  match `{{Vlan}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0104", DiagnosticSeverity.Error, 3, 7);
	}

	/// <summary>TX0105: a word that is not an option is reported at the word; the field stays declared.</summary>
	/// <param name="word">The unknown word.</param>
	[Theory]
	[InlineData("filldown")]
	[InlineData("Carry")]
	[InlineData("REQUIRED")]
	[InlineData("list")]
	[InlineData("emit")]
	[InlineData("1")]
	public void Read_TX0105_UnknownOption_ReportsAtTheWord(string word)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` " + word, "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0105", DiagnosticSeverity.Error, 3, 13);
	}

	/// <summary>TX0105: the scan goes on after an unknown word, so every unknown word and the options around them are examined.</summary>
	[Fact]
	public void Read_TX0105_SeveralUnknownOptions_AreAllReported()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` foo carry bar", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0105 3:13", "TX0105 3:23");
	}

	/// <summary>TX0106: a repeated option is reported at each repetition, which is ignored.</summary>
	[Fact]
	public void Read_TX0106_OptionRepeatedSeveralTimes_IsReportedAtEveryRepetition()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` carry carry carry", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0106 3:19", "TX0106 3:25");
	}

	/// <summary>TX0106: the repeated option may be separated from the first by other options.</summary>
	[Fact]
	public void Read_TX0106_OptionRepeatedAfterOthers_ReportsAtTheRepetition()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` required carry required", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0106", DiagnosticSeverity.Error, 3, 28);
	}

	/// <summary>TX0107: a <c>placeholder</c> without a string right after it is reported at the keyword and ignored.</summary>
	/// <param name="options">The options after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("collect placeholder", 21)]
	[InlineData("collect placeholder carry", 21)]
	[InlineData("placeholder collect", 13)]
	[InlineData("collect placeholder `y`", 21)]
	public void Read_TX0107_PlaceholderWithoutAString_ReportsAtTheKeyword(string options, int column)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` " + options, "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Diagnostic diagnostic = Single(result, "TX0107");
		Assert.Equal(3, diagnostic.Line);
		Assert.Equal(column, diagnostic.Column);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.False(result.Succeeded);
	}

	/// <summary>
	/// TX0108: each incompatible pair of options is reported at the option that the message names first, whichever comes first in the
	/// source; <c>placeholder</c> without <c>collect</c> is reported at the keyword.
	/// </summary>
	/// <param name="options">The options after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("backfill collect", 13)]
	[InlineData("collect backfill", 21)]
	[InlineData("backfill required", 13)]
	[InlineData("required backfill", 22)]
	[InlineData("backfill carry", 13)]
	[InlineData("carry backfill", 19)]
	[InlineData("backfill key", 13)]
	[InlineData("key backfill", 17)]
	[InlineData("key collect", 13)]
	[InlineData("collect key", 21)]
	[InlineData("placeholder \"x\"", 13)]
	[InlineData("carry placeholder \"x\"", 19)]
	public void Read_TX0108_IncompatibleOptions_ReportsAtTheOptionNamedFirst(string options, int column)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` " + options, "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0108", DiagnosticSeverity.Error, 3, column);
	}

	/// <summary>TX0108: options that were ignored (a repeated one) take part in no pair.</summary>
	[Fact]
	public void Read_TX0108_IgnoredRepeatedOption_TakesPartInNoPair()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect collect", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0106", DiagnosticSeverity.Error, 3, 21);
	}

	/// <summary>TX0109: a template with a state but no field is reported at 1:1.</summary>
	[Fact]
	public void Read_TX0109_NoFieldAccepted_ReportsAtTheStartOfTheText()
	{
		// Arrange
		string source = Lines("textextract 1", "state S", "  match `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0109", DiagnosticSeverity.Error, 1, 1);
	}

	/// <summary>TX0109: a template whose only field line was dropped has no field, and the dropped line is reported too.</summary>
	[Fact]
	public void Read_TX0109_OnlyFieldLineDropped_ReportsBoth()
	{
		// Arrange
		string source = Lines("textextract 1", "field A = `x`", "state S", "  match `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0109 1:1", "TX0004 2:9");
	}

	/// <summary>TX0110: the first field above the limit is reported at its keyword and is fatal.</summary>
	[Fact]
	public void Read_TX0110_FieldAboveTheLimit_ReportsAtTheKeyword()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxFields = 1 });
		string source = Lines("textextract 1", "field OK `y`", "  field A `x`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertOnly(result, "TX0110", DiagnosticSeverity.Error, 3, 3);
		Assert.False(result.Succeeded);
	}

	/// <summary>TX0111: a reserved word as a field name is reported at the name.</summary>
	/// <param name="word">The reserved word.</param>
	[Theory]
	[InlineData("emit")]
	[InlineData("key")]
	[InlineData("reset-all")]
	[InlineData("textextract")]
	[InlineData("uses")]
	public void Read_TX0111_ReservedWordAsFieldName_ReportsAtTheName(string word)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field " + word + " `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0111", DiagnosticSeverity.Error, 3, 7);
	}

	/// <summary>TX0111: a reserved word as a state name is reported at the name; the state is rejected.</summary>
	[Fact]
	public void Read_TX0111_ReservedWordAsStateName_ReportsAtTheName()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state goto", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0111", DiagnosticSeverity.Error, 5, 7);
	}

	/// <summary>TX0112: a field that no rule references is a warning at the name, and the template is still valid.</summary>
	[Fact]
	public void Read_TX0112_UnusedField_IsAWarningAtTheName()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field Spare `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0112", DiagnosticSeverity.Warning, 3, 7);
		Assert.True(result.Succeeded);
		Assert.NotNull(result.Template);
		AssertNames(result.Template.FieldNames, "OK", "Spare");
	}

	/// <summary>TX0112: unused fields are reported in declaration order.</summary>
	[Fact]
	public void Read_TX0112_SeveralUnusedFields_AreReportedInOrder()
	{
		// Arrange
		string source = Lines("textextract 1", "field A `a`", "field B `b`", "field C `c`", "state S", "  match `{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 2:7", "TX0112 4:7");
		Assert.True(result.Succeeded);
	}

	/// <summary>TX0112: a field named only in a rule that was dropped for a syntax error is unused.</summary>
	[Fact]
	public void Read_TX0112_FieldUsedOnlyInADroppedRule_IsUnused()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x`", "state S", "  match `{{OK}}`", "  match `{{A}}` emit");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 3:7", "TX0212 6:17");
	}

	/// <summary>TX0112: a field named in a rule that later fails to compile still counts as used.</summary>
	[Fact]
	public void Read_TX0112_FieldUsedInARuleThatFailsToCompile_IsStillUsed()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x`", "state S", "  match `{{OK}}`", "  match `{{A}}(`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0301 6:9");
	}

	/// <summary>TX0113: an empty field pattern is reported at the pattern; the options after it are still read.</summary>
	/// <param name="line">The field line.</param>
	[Theory]
	[InlineData("field A ``")]
	[InlineData("field A `` carry")]
	[InlineData("field A``")]
	public void Read_TX0113_EmptyFieldPattern_ReportsAtThePattern(string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		string source = Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}{{A}}`");
		int column = line.IndexOf('`', StringComparison.Ordinal) + 1;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0113", DiagnosticSeverity.Error, 3, column);
	}

	/// <summary>TX0114: <c>at-end</c> not followed by <c>emit</c> or <c>discard</c> is reported at the keyword.</summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("at-end")]
	[InlineData("at-end keep")]
	[InlineData("at-end Emit")]
	[InlineData("at-end `emit`")]
	[InlineData("at-end \"emit\"")]
	[InlineData("at-end ,")]
	[InlineData("at-end 1")]
	public void Read_TX0114_AtEndWithoutEmitOrDiscard_ReportsAtTheKeyword(string line)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0114", DiagnosticSeverity.Error, 3, 1);
	}

	/// <summary>TX0115: a second <c>at-end</c> is reported at its keyword, also when it repeats the first and when it comes later.</summary>
	/// <param name="second">The second line.</param>
	[Theory]
	[InlineData("at-end emit")]
	[InlineData("at-end discard")]
	public void Read_TX0115_SecondAtEnd_ReportsAtItsKeyword(string second)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "at-end emit", "state S", second, "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0115", DiagnosticSeverity.Error, 5, 1);
	}
}
