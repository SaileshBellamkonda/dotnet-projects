// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the type annotation of a field under the header <c>textextract 2</c> (sections 2.5.1 and 6.2): the cases that the vectors of
/// Appendix E do not spell out, such as a repetition that is ignored together with its word, an operand that is itself an option word, and the
/// words that stay unknown options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FieldTypeOptionTests
{
	private const string OPTIONS_VERSION_2 = "the options are carry, backfill, collect, required, key, placeholder and as.";

	/// <summary>The tail of the field line <c>N</c> in column 15, the diagnostics it gives under version 2 in order, separated by a vertical bar.</summary>
	public static TheoryData<string, string> FieldTails => new()
	{
		{ "as int as int as int", "TX0106 3:22|TX0106 3:29" },
		{ "as int as", "TX0106 3:22" },
		{ "as int as carry", "TX0106 3:22" },
		{ "as int as foo", "TX0106 3:22" },
		{ "as as", "TX0401 3:18" },
		{ "as text", "TX0401 3:18" },
		{ "as Int", "TX0401 3:18" },
		{ "as int8", "TX0401 3:18" },
		{ "as bool collect", "TX0108 3:15" },
		{ "collect placeholder \"x\" as int", "TX0108 3:39" },
		{ "placeholder \"x\" as int", "TX0108 3:15" },
		{ "as int backfill required", "TX0108 3:22" },
		{ "as , carry", "TX0402 3:15|TX0012 3:18" },
		{ "as int type int", "TX0105 3:22|TX0105 3:27" },
		{ "carry as", "TX0402 3:21" },
		{ "as foo as", "TX0401 3:18|TX0402 3:22" },
	};

	/// <summary>Each tail is reported as the specification says: one diagnostic per problem, at the token it names, and nothing for an ignored repetition.</summary>
	/// <param name="tail">The text after the pattern of the field <c>N</c>.</param>
	/// <param name="expected">The diagnostics in order, separated by a vertical bar.</param>
	[Theory]
	[MemberData(nameof(FieldTails))]
	public void Parse_FieldTailUnderVersion2_ReportsTheExactDiagnostics(string tail, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);
		string source = Lines("textextract 2", "field OK `y`", "field N `\\d+` " + tail, "state S", "  match `{{OK}}{{N}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, expected.Split('|'));
	}

	/// <summary>An annotation with every other option, in any order, is valid and keeps the type (E.TYPE-1).</summary>
	/// <param name="tail">The text after the pattern of the field <c>N</c>.</param>
	[Theory]
	[InlineData("as int carry key required")]
	[InlineData("carry as int key required")]
	[InlineData("key required carry as int")]
	[InlineData("required as int  carry   key")]
	public void Parse_AsAmongTheOtherOptions_IsValidInAnyOrder(string tail)
	{
		// Arrange
		string source = Lines("textextract 2", "field OK `y`", "field N `\\d+` " + tail, "state S", "  match `{{OK}}{{N}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		FieldDefinition field = template.Fields[1];
		Assert.True(field.IsCarry);
		Assert.True(field.IsKey);
		Assert.True(field.IsRequired);
		Assert.Equal(FieldType.Int, field.Type);
	}

	/// <summary><c>as</c> written after <c>collect</c> is the error of the combination, reported at <c>as</c> (section 2.5.1 of the TextExtract specification).</summary>
	[Fact]
	public void Parse_AsAfterCollect_ReportsTheCombinationAtAs()
	{
		// Arrange
		string source = Lines("textextract 2", "field OK `y`", "field N `\\d+` collect as int", "state S", "  match `{{OK}}{{N}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0108 3:23");
		Assert.Equal("'as' cannot be combined with 'collect'.", Single(result, "TX0108").Message);
	}

	/// <summary>The message of an option that is not known ends with the word <c>as</c> from the header of version 2 on (section 6.2).</summary>
	[Fact]
	public void Parse_UnknownOptionUnderVersion2_NamesAsAmongTheOptions()
	{
		// Arrange
		string source = Lines("textextract 2", "field OK `y` filldown", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0105 2:14");
		Assert.Equal("'filldown' is not a field option; " + OPTIONS_VERSION_2, result.Diagnostics[0].Message);
	}

	/// <summary>A field line that comes before the header is read by the rules of version 1: <c>as</c> is an unknown option with the version 1 wording (section 2.8).</summary>
	[Fact]
	public void Parse_AsBeforeTheHeader_IsAnUnknownOptionOfVersion1()
	{
		// Arrange
		string source = Lines("field N `\\d+` as int", "textextract 2", "field OK `y`", "state S", "  match `{{OK}}{{N}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0002 1:1", "TX0105 1:15", "TX0105 1:18");
		Assert.Equal("'as' is not a field option; the options are carry, backfill, collect, required, key and placeholder.", result.Diagnostics[1].Message);
	}

	/// <summary>The messages of TX0401 and TX0402 show the word as written, cut to 64 characters like every text taken from a template (section 6.1).</summary>
	[Fact]
	public void Parse_TypeWordLongerThan64Characters_IsCutInTheMessage()
	{
		// Arrange
		string source = Lines("textextract 2", "field OK `y`", "field N `\\d+` as " + new string('q', 100), "state S", "  match `{{OK}}{{N}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0401 3:18");
		Assert.Equal("'" + new string('q', 64) + "...' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes.", result.Diagnostics[0].Message);
	}

	/// <summary>A field whose type option is ignored is still declared, so the rule that references it reports nothing more (section 6.1.1).</summary>
	[Fact]
	public void Parse_RuleReferencingAFieldWithAnIgnoredTypeOption_ReportsNoUnknownReference()
	{
		// Arrange
		string source = Lines("textextract 2", "field OK `y`", "field N `\\d+` as integer", "state S", "  match `{{OK}}{{N}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0401 3:18");
	}

	/// <summary>The three types of version 3 are read there, in any place among the options, and name the type of the field.</summary>
	/// <param name="word">The type word.</param>
	/// <param name="expected">The type.</param>
	[Theory]
	[InlineData("decimal", FieldType.Decimal)]
	[InlineData("cidr4", FieldType.Cidr4)]
	[InlineData("cidr6", FieldType.Cidr6)]
	public void Parse_TypeOfVersion3_NamesTheType(string word, FieldType expected)
	{
		// Arrange
		string source = "textextract 3\nfield A `x` carry as " + word + "\nstate S\n  match `{{A}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Empty(result.Diagnostics);
		Assert.Equal(expected, result.Template!.Fields[0].Type);
	}

	/// <summary>In version 2 the words of version 3 are unknown types, with the message of that version.</summary>
	/// <param name="word">The type word.</param>
	[Theory]
	[InlineData("decimal")]
	[InlineData("cidr4")]
	[InlineData("cidr6")]
	public void Parse_TypeOfVersion3UnderVersion2_IsAnUnknownType(string word)
	{
		// Arrange
		string source = "textextract 2\nfield A `x` as " + word + "\nstate S\n  match `{{A}}`\n";

		// Act
		Diagnostic diagnostic = Assert.Single(TextExtractTemplate.Parse(source).Diagnostics);

		// Assert
		Assert.Equal("TX0401", diagnostic.Code);
		Assert.Equal(2, diagnostic.Line);
		Assert.Equal(16, diagnostic.Column);
		Assert.Equal("'" + word + "' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes.", diagnostic.Message);
	}

	/// <summary>The message of version 3 names the eleven types.</summary>
	[Fact]
	public void Parse_UnknownTypeUnderVersion3_NamesElevenTypes()
	{
		// Arrange
		string source = "textextract 3\nfield A `x` as integer\nstate S\n  match `{{A}}`\n";

		// Act
		Diagnostic diagnostic = Assert.Single(TextExtractTemplate.Parse(source).Diagnostics);

		// Assert
		Assert.Equal("'integer' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration, bytes, decimal, cidr4 and cidr6.", diagnostic.Message);
	}

	/// <summary>The new types are for scalar fields only, like the others.</summary>
	/// <param name="word">The type word.</param>
	[Theory]
	[InlineData("decimal")]
	[InlineData("cidr4")]
	[InlineData("cidr6")]
	public void Parse_TypeOfVersion3OnAList_CannotBeCombinedWithCollect(string word)
	{
		// Arrange
		string source = "textextract 3\nfield A `x` collect as " + word + "\nstate S\n  match `{{A}}`\n";

		// Act
		Diagnostic diagnostic = Assert.Single(TextExtractTemplate.Parse(source).Diagnostics);

		// Assert
		Assert.Equal("TX0108", diagnostic.Code);
		Assert.Equal("'as' cannot be combined with 'collect'.", diagnostic.Message);
	}

	/// <summary>The words of version 3 are read after <c>as</c> only: they are not keywords, so a field or a state may bear one of them as its name.</summary>
	/// <param name="word">The type word.</param>
	[Theory]
	[InlineData("decimal")]
	[InlineData("cidr4")]
	[InlineData("cidr6")]
	public void Parse_TypeWordOfVersion3AsAName_IsValid(string word)
	{
		// Arrange
		string source = "textextract 3\nfield " + word + " `x` as " + word + "\nstate " + word + "\n  match `{{" + word + "}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Empty(result.Diagnostics);
		Assert.Equal([word], result.Template!.StateNames);
	}
}
