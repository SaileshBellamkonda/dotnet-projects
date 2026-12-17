// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class LexicalRulesTests
{
	// ---------------------------------------------------------------- 2.3.4 words and names

	/// <summary>Field names are letters, digits and underscores, not starting with a digit; their case is kept (section 2.3.4).</summary>
	/// <param name="name">The field name.</param>
	[Theory]
	[InlineData("A")]
	[InlineData("_")]
	[InlineData("_1")]
	[InlineData("a1_B")]
	[InlineData("Z9")]
	[InlineData("Vlan")]
	[InlineData("vlan_id")]
	public void Parse_ValidFieldName_IsKeptUnchanged(string name)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field " + name + " `x`", "state S", "  match `{{OK}}{{" + name + "}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK", name);
		Assert.Equal(name, template.Fields[1].Name);
	}

	/// <summary>A field name of exactly 64 characters, the default limit, is valid (section 2.3.4).</summary>
	[Fact]
	public void Parse_FieldNameOf64Characters_IsValid()
	{
		// Arrange
		string name = "F" + new string('n', 63);
		string source = Lines("textextract 1", "field " + name + " `y`", "state S", "  match `{{" + name + "}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(64, name.Length);
		AssertNames(template.FieldNames, name);
	}

	/// <summary>A field name that breaks section 2.3.4 is TX0103 at the name.</summary>
	/// <param name="name">The field name.</param>
	[Theory]
	[InlineData("1A")]
	[InlineData("9")]
	[InlineData("a-b")]
	[InlineData("-a")]
	[InlineData("a-")]
	[InlineData("a--b")]
	public void Parse_InvalidFieldName_IsRejectedAtTheName(string name)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field " + name + " `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0103 3:7");
	}

	/// <summary>Field names are unique ignoring case (section 2.3.4).</summary>
	/// <param name="first">The first name.</param>
	/// <param name="second">The second name.</param>
	[Theory]
	[InlineData("Vlan", "VLAN")]
	[InlineData("vlan", "Vlan")]
	[InlineData("OK", "OK")]
	[InlineData("Id", "iD")]
	public void Parse_FieldNamesDifferingOnlyInCase_AreDuplicates(string first, string second)
	{
		// Arrange
		string source = Lines("textextract 1", "field " + first + " `x`", "field " + second + " `x`", "state S", "  match `{{" + first + "}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0104 3:7");
	}

	/// <summary>State names are letters, digits and underscores, a digit may come first; their case is kept (section 2.3.4).</summary>
	/// <param name="name">The state name.</param>
	[Theory]
	[InlineData("S1")]
	[InlineData("1")]
	[InlineData("80211n")]
	[InlineData("_x")]
	[InlineData("a_b")]
	[InlineData("Start")]
	[InlineData("s")]
	public void Parse_ValidStateName_IsKeptUnchanged(string name)
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state S",
			"  match `{{OK}}` then goto " + name,
			"state " + name,
			"  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, "S", name);
	}

	/// <summary>State names are case-sensitive: <c>s</c> and <c>S</c> are two states (section 2.3.4).</summary>
	[Fact]
	public void Parse_StateNamesDifferingOnlyInCase_AreDistinct()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state S",
			"  match `{{OK}}` then goto s",
			"state s",
			"  match `{{OK}}` then goto S");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, "S", "s");
	}

	/// <summary>A state name of exactly 64 characters, the default limit, is valid (section 2.3.4).</summary>
	[Fact]
	public void Parse_StateNameOf64Characters_IsValid()
	{
		// Arrange
		string name = new('9', 64);
		string source = Lines("textextract 1", "field OK `y`", "state " + name, "  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, name);
	}

	/// <summary>A state name that breaks section 2.3.4 is TX0202 at the name.</summary>
	/// <param name="name">The state name.</param>
	[Theory]
	[InlineData("Bad-Name")]
	[InlineData("a-b")]
	[InlineData("-x")]
	[InlineData("x-")]
	public void Parse_InvalidStateName_IsRejectedAtTheName(string name)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state " + name, "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0202 5:7");
	}

	/// <summary>A reserved word is not a field name, with the hyphenated ones reported as reserved rather than as invalid (section 2.3.8).</summary>
	/// <param name="word">The reserved word.</param>
	[Theory]
	[MemberData(nameof(ReservedWords))]
	public void Parse_ReservedWordAsFieldName_IsRejected(string word)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field " + word + " `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0111 3:7");
	}

	/// <summary>A reserved word is not a state name, with the hyphenated ones reported as reserved rather than as invalid (section 2.3.8).</summary>
	/// <param name="word">The reserved word.</param>
	[Theory]
	[MemberData(nameof(ReservedWords))]
	public void Parse_ReservedWordAsStateName_IsRejected(string word)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state " + word, "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0111 5:7");
	}

	/// <summary>Reserved words are matched case-sensitively, so the same words in another case are valid field names (section 2.3.4).</summary>
	/// <param name="name">The field name.</param>
	[Theory]
	[InlineData("KEY")]
	[InlineData("Emit")]
	[InlineData("FIELD")]
	[InlineData("Type")]
	[InlineData("STATE")]
	[InlineData("Carry")]
	[InlineData("Placeholder")]
	public void Parse_ReservedWordInAnotherCaseAsFieldName_IsAccepted(string name)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field " + name + " `x`", "state S", "  match `{{OK}}{{" + name + "}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK", name);
	}

	/// <summary>Reserved words are matched case-sensitively, so the same words in another case are valid state names (section 2.3.4).</summary>
	/// <param name="name">The state name.</param>
	[Theory]
	[InlineData("Start")]
	[InlineData("Emit")]
	[InlineData("STATE")]
	[InlineData("Goto")]
	[InlineData("Stop")]
	public void Parse_ReservedWordInAnotherCaseAsStateName_IsAccepted(string name)
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state S",
			"  match `{{OK}}` then goto " + name,
			"state " + name,
			"  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, "S", name);
	}

	/// <summary>Keywords are case-sensitive: an upper-case directive keyword is an unknown keyword (section 2.3.8).</summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("FIELD A `x`")]
	[InlineData("Field A `x`")]
	[InlineData("AT-END emit")]
	[InlineData("STATE X")]
	[InlineData("Match `x`")]
	public void Parse_KeywordInAnotherCase_IsAnUnknownKeyword(string line)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0011 3:1");
	}
}
