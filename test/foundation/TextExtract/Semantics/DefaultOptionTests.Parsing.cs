// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

public sealed partial class DefaultOptionTests
{
	/// <summary>The definition of a field carries the default as written: none, the empty text or a text.</summary>
	[Fact]
	public void Parse_Default_IsExposedOnTheFieldDefinition()
	{
		// Arrange & Act
		TextExtractTemplate template = Compile(
			"""
			textextract 3
			field A `a`
			field B `b` default ""
			field C `c` default "x y \"z\" \\"
			state S
				match `{{A}}{{B}}{{C}}`
			""");

		// Assert
		Assert.Null(template.Fields[0].Default);
		Assert.Equal(string.Empty, template.Fields[1].Default);
		Assert.Equal("x y \"z\" \\", template.Fields[2].Default);
	}

	/// <summary>A field of an older version has no default.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Parse_FieldOfAnOlderVersion_HasNoDefault(int version)
	{
		// Arrange & Act
		TextExtractTemplate template = Compile("textextract " + Inv(version) + "\nfield A `a`\nstate S\n  match `{{A}}`\n");

		// Assert
		Assert.Null(template.Fields[0].Default);
	}

	/// <summary>The options that may stand beside <c>default</c> stay valid, in any order.</summary>
	/// <param name="options">The options after the pattern.</param>
	[Theory]
	[InlineData("carry default \"5\"")]
	[InlineData("default \"5\" carry")]
	[InlineData("backfill default \"5\"")]
	[InlineData("as int default \"5\"")]
	[InlineData("default \"5\" as int")]
	[InlineData("carry as int default \"5\"")]
	[InlineData("as int default \"\"")]
	public void Parse_DefaultBesideAllowedOptions_IsValid(string options)
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `\\d+` " + options);

		// Assert
		Assert.Empty(result.Diagnostics);
		Assert.True(result.Succeeded);
	}

	/// <summary>The rows of the specification table of reading errors.</summary>
	/// <param name="line">The field line, which is line 2.</param>
	/// <param name="expected">The diagnostics, joined by <c>|</c>.</param>
	[Theory]
	[InlineData("field A `x` collect default \"d\"", "TX0108 2:21")]
	[InlineData("field A `x` key default \"d\"", "TX0108 2:17")]
	[InlineData("field A `x` required default \"d\"", "TX0108 2:22")]
	[InlineData("field A `x` default", "TX0711 2:13")]
	[InlineData("field A `x` default carry", "TX0711 2:13")]
	[InlineData("field A `x` default \"a\" default \"b\"", "TX0106 2:25")]
	[InlineData("field A `x` default \"a\" default", "TX0106 2:25")]
	[InlineData("field A `\\d+` as int default \"x\"", "TX0712 2:30")]
	[InlineData("field A `\\d+` as bool default \"2\"", "TX0712 2:31")]
	[InlineData("field A `x` collect default", "TX0711 2:21")]
	[InlineData("field A `x` default \"a\" default \"b\" default \"c\"", "TX0106 2:25|TX0106 2:37")]
	[InlineData("field A `x` default \"x\" as int", "TX0712 2:21")]
	public void Parse_BadDefault_IsReported(string line, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		TemplateParseResult result = Read(line);

		// Assert
		Assert.Equal(expected.Split('|'), Rows(result));
		Assert.False(result.Succeeded);
	}

	/// <summary>The messages of the reading errors are those of the specification.</summary>
	[Fact]
	public void Parse_BadDefault_CarriesItsMessage()
	{
		// Arrange & Act & Assert
		Assert.Equal("'default' cannot be combined with 'collect'.", Assert.Single(Read("field A `x` collect default \"d\"").Diagnostics).Message);
		Assert.Equal("'default' cannot be combined with 'key'.", Assert.Single(Read("field A `x` key default \"d\"").Diagnostics).Message);
		Assert.Equal("'default' cannot be combined with 'required'.", Assert.Single(Read("field A `x` required default \"d\"").Diagnostics).Message);
		Assert.Equal("'default' must be followed by a double-quoted string.", Assert.Single(Read("field A `x` default").Diagnostics).Message);
		Assert.Equal("The default of field 'A' is not a valid int.", Assert.Single(Read("field A `\\d+` as int default \"x\"").Diagnostics).Message);
		Assert.Equal("Option 'default' is given twice.", Assert.Single(Read("field A `x` default \"a\" default \"b\"").Diagnostics).Message);
	}

	/// <summary>The combinations are checked after the others, in the order collect, key, required.</summary>
	[Fact]
	public void Parse_DefaultBesideSeveralIncompatibleOptions_ReportsThemInOrder()
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `x` required key collect default \"d\"");

		// Assert
		string[] messages = [.. result.Diagnostics.Where(static diagnostic => diagnostic.Column == 34).Select(static diagnostic => diagnostic.Message)];
		Assert.Equal(
			[
				"'default' cannot be combined with 'collect'.",
				"'default' cannot be combined with 'key'.",
				"'default' cannot be combined with 'required'.",
			],
			messages);
	}

	/// <summary>Before version 3 the word <c>default</c> is an unknown option and its string an unexpected token.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData("1")]
	[InlineData("2")]
	public void Parse_DefaultInAnOlderVersion_IsAnUnknownOption(string version)
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `x` default \"d\"", version);

		// Assert
		Assert.Equal(["TX0105 2:13", "TX0012 2:21"], Rows(result));
	}

	/// <summary>The word <c>default</c> is a reserved name in every version.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData("1")]
	[InlineData("2")]
	[InlineData("3")]
	public void Parse_FieldNamedDefault_IsReserved(string version)
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(Lines("textextract " + version, "field default `x`", "field A `a`", "state S", "  match `{{A}}`"));

		// Assert
		Assert.Equal(["TX0111 2:7"], Rows(result));
	}

	/// <summary>A field that no rule references but that has a default says so in its warning.</summary>
	/// <param name="options">The options of the unreferenced field.</param>
	/// <param name="message">The message of the warning.</param>
	[Theory]
	[InlineData("default \"d\"", "Field 'B' is never referenced by a rule; its value is always its default.")]
	[InlineData("default \"\"", "Field 'B' is never referenced by a rule; its value is always empty.")]
	[InlineData("", "Field 'B' is never referenced by a rule; its value is always empty.")]
	public void Parse_UnreferencedFieldWithADefault_WarnsAccordingly(string options, string message)
	{
		// Arrange
		string source = Lines("textextract 3", "field A `a`", "field B `b` " + options, "state S", "  match `{{A}}`");

		// Act
		Diagnostic warning = Assert.Single(TextExtractTemplate.Parse(source).Diagnostics);

		// Assert
		Assert.Equal(DiagnosticCodes.TX0112, warning.Code);
		Assert.Equal(message, warning.Message);
		Assert.Equal(["TX0112 3:7 Warning"], Findings(source));
	}

	/// <summary>A default that is not a value of the type of version 3 is refused.</summary>
	[Fact]
	public void Parse_DefaultThatIsNoDecimal_IsRefused()
	{
		// Arrange & Act
		TemplateParseResult result = Read("field A `x` as decimal default \"1e3\"");

		// Assert
		Assert.Equal(["TX0712 2:32"], Rows(result));
		Assert.Equal("The default of field 'A' is not a valid decimal.", result.Diagnostics[0].Message);
	}
}
