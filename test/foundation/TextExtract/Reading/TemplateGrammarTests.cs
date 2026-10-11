// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the file layout and the grammar of sections 2.2 and 2.4: the header, the order of fields, the end-of-input policy and
/// states, indentation and blank lines, and the shape that reading a template compiles.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateGrammarTests
{
	/// <summary>Texts that hold no complete template, each with the diagnostics of section 3.9 of the TextExtract specification, joined by a bar.</summary>
	public static TheoryData<string, string> IncompleteTemplates =>
		new()
		{
			{ string.Empty, "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "# a template that holds nothing but a comment\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "\n\n  \t\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "# one\n\n# two\n", "TX0002 1:1|TX0109 1:1|TX0204 1:1" },
			{ "textextract 1\n", "TX0109 1:1|TX0204 1:1" },
			{ "# comment\n\ntextextract 1\n# comment\n", "TX0109 1:1|TX0204 1:1" },
		};

	/// <summary>A minimal template compiles to one field, one state and one rule with every option off (sections 2.2 and 8.5).</summary>
	[Fact]
	public void Parse_MinimalTemplate_HasTheDocumentedShape()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(BASE_TEMPLATE);

		// Assert
		AssertNames(template.FieldNames, "OK");
		Assert.Empty(template.KeyFieldNames);
		AssertNames(template.StateNames, "S");
		Assert.Equal(AtEndBehavior.Emit, template.AtEnd);
		Assert.Equal(1, template.RuleCount);
		Assert.Equal(0, template.BacktrackingRuleCount);
		FieldDefinition field = Assert.Single(template.Fields);
		Assert.Equal("OK", field.Name);
		Assert.Equal("y", field.Pattern);
		Assert.False(field.IsCarry);
		Assert.False(field.IsBackfill);
		Assert.False(field.IsCollect);
		Assert.False(field.IsRequired);
		Assert.False(field.IsKey);
		Assert.Null(field.Placeholder);
	}

	/// <summary>The template of section 2.1 reads without diagnostics.</summary>
	[Fact]
	public void Parse_FirstLookTemplate_HasTheDocumentedShape()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			string.Empty,
			"field IFACE  `\\S+`",
			"field STATUS `up|down`",
			"field VLAN   `\\d+`",
			string.Empty,
			"state Start",
			"  match `Interface\\s+Status`",
			"  match `{{IFACE}}\\s+{{STATUS}}\\s+{{VLAN}}\\s*$` then emit");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "IFACE", "STATUS", "VLAN");
		AssertNames(template.Fields.Select(static field => field.Pattern), "\\S+", "up|down", "\\d+");
		AssertNames(template.StateNames, "Start");
		Assert.Equal(2, template.RuleCount);
		Assert.Equal(AtEndBehavior.Emit, template.AtEnd);
	}

	/// <summary>The templates of the worked traces of section 3.12 read without diagnostics.</summary>
	[Fact]
	public void Parse_WorkedTraceTemplates_ReadWithoutDiagnostics()
	{
		// Arrange
		string trivial = Lines("textextract 1", string.Empty, "field UPTIME `.+`", string.Empty, "state Start", "  match `Uptime:\\s+{{UPTIME}}`");
		string carry = Lines(
			"textextract 1",
			string.Empty,
			"field VRF      `\\S+`   carry",
			"field PREFIX   `\\S+`   required",
			"field NEXT_HOP `\\S+`",
			"field TOTAL    `\\d+`   backfill",
			string.Empty,
			"state Start",
			"  match `VRF:\\s+{{VRF}}`",
			"  match `{{PREFIX}}\\s+via\\s+{{NEXT_HOP}}` then emit",
			"  match `Total routes:\\s+{{TOTAL}}`");

		// Act
		TextExtractTemplate first = ParseClean(trivial);
		TextExtractTemplate second = ParseClean(carry);

		// Assert
		AssertNames(first.FieldNames, "UPTIME");
		Assert.Equal(1, first.RuleCount);
		AssertNames(second.FieldNames, "VRF", "PREFIX", "NEXT_HOP", "TOTAL");
		Assert.True(second.Fields[0].IsCarry);
		Assert.True(second.Fields[1].IsRequired);
		Assert.False(second.Fields[2].IsCarry || second.Fields[2].IsRequired || second.Fields[2].IsBackfill);
		Assert.True(second.Fields[3].IsBackfill);
		Assert.Equal(3, second.RuleCount);
	}

	/// <summary>A template that uses every directive and option compiles to the matching members (sections 2.2, 2.4 and 2.5).</summary>
	[Fact]
	public void Parse_TemplateWithEveryDirective_HasAllMembersPopulated()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"# comment",
			"field IFACE `\\S+` key required",
			"field NOTE `.*`",
			"field ADDR `\\d+(\\.\\d+){3}` collect placeholder \"-\"",
			"field TOTAL `\\d+` backfill",
			"field VRF `\\S+` carry key",
			"at-end discard",
			"state Start",
			"  match `Interface {{IFACE}}` then goto Body",
			"state Body",
			"  match `Note: {{NOTE}}`",
			"  match `Addr: {{ADDR}}`",
			"  match `Total: {{TOTAL}}` then emit",
			"  match `VRF {{VRF}}` then reset, fall-through",
			"  match `end` then finish");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "IFACE", "NOTE", "ADDR", "TOTAL", "VRF");
		AssertNames(template.KeyFieldNames, "IFACE", "VRF");
		AssertNames(template.StateNames, "Start", "Body");
		Assert.Equal(AtEndBehavior.Discard, template.AtEnd);
		Assert.Equal(6, template.RuleCount);
		Assert.Equal(0, template.BacktrackingRuleCount);
		Assert.True(template.Fields[0].IsKey && template.Fields[0].IsRequired);
		Assert.True(template.Fields[2].IsCollect);
		Assert.Equal("-", template.Fields[2].Placeholder);
		Assert.Equal("\\d+(\\.\\d+){3}", template.Fields[2].Pattern);
		Assert.True(template.Fields[3].IsBackfill);
		Assert.True(template.Fields[4].IsCarry && template.Fields[4].IsKey);
	}

	/// <summary>The end-of-input policy defaults to <c>emit</c> (section 2.5.2).</summary>
	[Fact]
	public void Parse_WithoutAtEnd_DefaultsToEmit()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(BASE_TEMPLATE);

		// Assert
		Assert.Equal(AtEndBehavior.Emit, template.AtEnd);
	}

	/// <summary><c>at-end emit</c> and <c>at-end discard</c> set the policy (section 2.5.2).</summary>
	/// <param name="word">The policy word.</param>
	/// <param name="expected">The expected policy.</param>
	[Theory]
	[InlineData("emit", AtEndBehavior.Emit)]
	[InlineData("discard", AtEndBehavior.Discard)]
	public void Parse_AtEnd_SetsThePolicy(string word, AtEndBehavior expected)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "at-end " + word, "state S", "  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(expected, template.AtEnd);
	}

	/// <summary><c>at-end</c> may appear anywhere after the header, even between a state line and its rules (section 2.2).</summary>
	/// <param name="slot">Where the directive goes: 0 after the header, 1 between fields, 2 before the first state, 3 after the state line, 4 after the last rule.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	public void Parse_AtEndAtAnyPositionAfterTheHeader_IsAccepted(int slot)
	{
		// Arrange
		List<string> lines =
		[
			"textextract 1",
			"field OK `y`",
			"field B `z`",
			"state S",
			"  match `{{OK}}{{B}}`",
		];
		int[] insertAt = [1, 2, 3, 4, 5];
		lines.Insert(insertAt[slot], "at-end discard");
		string source = Lines(lines.ToArray());

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(AtEndBehavior.Discard, template.AtEnd);
		AssertNames(template.FieldNames, "OK", "B");
		Assert.Equal(1, template.RuleCount);
	}

	/// <summary>The fields of the result are listed in declaration order (sections 2.5.1 and 8.5).</summary>
	[Fact]
	public void Parse_Fields_AreKeptInDeclarationOrder()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field Zeta `z`",
			"field alpha `a`",
			"field Mid_1 `m`",
			"field _x `x`",
			"state S",
			"  match `{{Zeta}}{{alpha}}{{Mid_1}}{{_x}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "Zeta", "alpha", "Mid_1", "_x");
		AssertNames(template.Fields.Select(static field => field.Name), "Zeta", "alpha", "Mid_1", "_x");
		AssertNames(template.Fields.Select(static field => field.Pattern), "z", "a", "m", "x");
	}

	/// <summary>The first state declared is the initial state, and the states are listed in declaration order (section 2.2).</summary>
	[Fact]
	public void Parse_States_AreKeptInDeclarationOrderWithTheFirstInitial()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state Zeta",
			"  match `{{OK}}` then goto Alpha",
			"state Alpha",
			"  match `{{OK}}` then goto Mid",
			"state Mid",
			"  match `{{OK}}` then goto Zeta");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, "Zeta", "Alpha", "Mid");
		Assert.Equal(3, template.RuleCount);
	}

	/// <summary>A <c>goto</c> may name a state declared later in the file (section 2.4: a goto target is a declared state).</summary>
	[Fact]
	public void Parse_GotoToALaterState_IsAccepted()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state A", "  match `{{OK}}` then goto B", "state B", "  match `{{OK}}` then goto A");

		// Act & Assert
		AssertNames(ParseClean(source).StateNames, "A", "B");
	}

	/// <summary>A state may have no rules (section 2.5.3).</summary>
	[Fact]
	public void Parse_StateWithoutRules_IsValid()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto Empty", "state Empty");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, "S", "Empty");
		Assert.Equal(1, template.RuleCount);
	}

	/// <summary>A template whose only state has no rules is valid; its field is merely unused (sections 2.5.3 and 6.2).</summary>
	[Fact]
	public void Parse_OnlyStateWithoutRules_IsValidWithAnUnusedFieldWarning()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 2:7");
		Assert.True(result.Succeeded);
		Assert.Equal(0, result.Template!.RuleCount);
	}

	/// <summary>A <c>match</c> line belongs to the closest preceding <c>state</c> line: the per-state rule limit shows which (section 2.2).</summary>
	[Fact]
	public void Parse_MatchLine_BelongsToTheClosestPrecedingState()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRulesPerState = 2 });
		string twoAndOne = Lines(
			"textextract 1",
			"field OK `y`",
			"state A",
			"  match `{{OK}}`",
			"  match `{{OK}}` then goto B",
			"state B",
			"  match `{{OK}}` then goto A");
		string oneAndThree = Lines(
			"textextract 1",
			"field OK `y`",
			"state A",
			"  match `{{OK}}` then goto B",
			"state B",
			"  match `{{OK}}`",
			"  match `{{OK}}`",
			"  match `{{OK}}`");

		// Act
		TextExtractTemplate fits = ParseClean(twoAndOne, options);
		TemplateParseResult exceeds = TextExtractTemplate.Parse(oneAndThree, options);

		// Assert
		Assert.Equal(3, fits.RuleCount);
		AssertDiagnostics(exceeds, "TX0219 8:3");
		Assert.Equal("State 'B' has more than 2 rules.", Single(exceeds, "TX0219").Message);
	}

	/// <summary>Indentation and blank lines carry no meaning: rules need not be indented and blank lines may go anywhere (section 2.2).</summary>
	[Fact]
	public void Parse_UnindentedRulesAndScatteredBlankLines_AreAccepted()
	{
		// Arrange
		string source = Lines(
			string.Empty,
			"textextract 1",
			string.Empty,
			string.Empty,
			"field OK `y`",
			string.Empty,
			"field B `z`",
			"state S",
			string.Empty,
			"match `{{OK}}`",
			string.Empty,
			"              match `{{B}}` then goto T",
			"state T",
			"\t\t\tmatch `{{OK}}` then goto S",
			string.Empty);

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, "S", "T");
		Assert.Equal(3, template.RuleCount);
	}

	/// <summary>Positions follow the actual columns, whatever the indentation (sections 2.2 and 6.1).</summary>
	/// <param name="indent">The indentation of the faulty <c>match</c> line.</param>
	/// <param name="expected">The expected diagnostic.</param>
	[Theory]
	[InlineData("", "TX0211 5:1")]
	[InlineData(" ", "TX0211 5:2")]
	[InlineData("\t", "TX0211 5:2")]
	[InlineData("  ", "TX0211 5:3")]
	[InlineData("\t\t  ", "TX0211 5:5")]
	public void Parse_IndentedFaultyRule_ReportsTheActualColumn(string indent, string expected)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", indent + "match");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected);
	}

	/// <summary>A text without a complete template reports the missing parts (sections 3.9 and 6.2).</summary>
	/// <param name="source">The text.</param>
	/// <param name="expected">The expected diagnostics, joined by a bar.</param>
	[Theory]
	[MemberData(nameof(IncompleteTemplates))]
	public void Parse_TextWithoutACompleteTemplate_ReportsWhatIsMissing(string source, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected.Split('|'));
	}

	/// <summary>The first directive must be the header; a header that comes later is still accepted (section 2.2 and E.TX0002.c).</summary>
	[Fact]
	public void Parse_HeaderAfterAnotherDirective_IsStillTheHeader()
	{
		// Arrange
		string source = Lines("field OK `y`", "textextract 1", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0002 1:1");
	}

	/// <summary>Only the headers of versions 1, 2 and 3 are accepted; any other version word is TX0003 at the version token (sections 2.2 and 2.8).</summary>
	/// <param name="header">The header line.</param>
	/// <param name="column">The column of the version token.</param>
	[Theory]
	[InlineData("textextract 4", 13)]
	[InlineData("textextract 0", 13)]
	[InlineData("textextract 01", 13)]
	[InlineData("textextract 10", 13)]
	[InlineData("textextract 1a", 13)]
	[InlineData("textextract one", 13)]
	[InlineData("textextract -1", 13)]
	[InlineData("textextract  \t 4", 16)]
	public void Parse_UnsupportedVersion_IsRejectedAtTheVersionToken(string header, int column)
	{
		// Arrange
		string source = Lines(header, "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, column);
	}

	/// <summary>A header with a bad version still counts as the header: a second header line is a duplicate (section 6.1.1).</summary>
	[Fact]
	public void Parse_SecondHeaderAfterABadVersion_IsADuplicate()
	{
		// Arrange
		string source = Lines("textextract 4", "textextract 1", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:13", "TX0009 2:1");
	}

	/// <summary>The missing version is reported at the first column after the keyword, also with trailing whitespace or a comment (section 6.2).</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("textextract")]
	[InlineData("textextract   ")]
	[InlineData("textextract\t")]
	[InlineData("textextract # no version")]
	public void Parse_MissingVersion_IsReportedRightAfterTheKeyword(string header)
	{
		// Arrange
		string source = Lines(header, "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:12");
	}

	/// <summary>Extra tokens after a complete header are TX0012 at the first extra token; the header still takes effect (section 6.2).</summary>
	[Fact]
	public void Parse_ExtraTokenAfterTheHeader_IsReportedAtTheToken()
	{
		// Arrange
		string source = Lines("textextract 1 extra", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0012 1:15");
	}

	/// <summary>A comment after the header is not an extra token (section 2.3.3).</summary>
	[Fact]
	public void Parse_CommentAfterTheHeader_IsNotAnExtraToken()
	{
		// Arrange
		string source = Lines("textextract 1#comment", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act & Assert
		AssertDiagnostics(TextExtractTemplate.Parse(source));
	}

	/// <summary>A <c>field</c> line after the first <c>state</c> line is TX0101 at the keyword; the rest of the template is read as usual (section 2.2).</summary>
	[Fact]
	public void Parse_FieldAfterTheFirstState_IsRejected()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto T", "state T", "  match `{{OK}}`", "field B `z`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0101 7:1");
	}
}
