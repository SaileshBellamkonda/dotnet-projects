// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of what a template of format version 2 reports about itself (sections 2.8, 5.1 and 8.5): the format version, the number of examples, the type of
/// each field, and the one version that the four header messages name for each of the two readers.
/// </summary>
[Trait("Spec", "FormatVersion2")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FormatVersion2ApiTests
{
	private const string BODY = "field OK `y`\nstate S\n  match `{{OK}}`\n";
	private const string CATALOG_BODY = "entry `p` `c` uses t\n";

	/// <summary>The type names of section 5.1 of the TextExtract specification, one field each, in the order of the vector E.TYPE-1.</summary>
	public static TheoryData<string, FieldType> TypeNames => new()
	{
		{ "int", FieldType.Int },
		{ "uint", FieldType.UInt },
		{ "bool", FieldType.Bool },
		{ "ipv4", FieldType.IPv4 },
		{ "ipv6", FieldType.IPv6 },
		{ "mac", FieldType.Mac },
		{ "duration", FieldType.Duration },
		{ "bytes", FieldType.Bytes },
	};

	/// <summary>A template of version 1 reports <c>FormatVersion</c> 1 and no example.</summary>
	[Fact]
	public void Parse_Version1Header_ReportsFormatVersion1AndNoExample()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean("textextract 1\n" + BODY);

		// Assert
		Assert.Equal(1, template.FormatVersion);
		Assert.Equal(0, template.ExampleCount);
	}

	/// <summary>A template of version 2 reports <c>FormatVersion</c> 2.</summary>
	[Fact]
	public void Parse_Version2Header_ReportsFormatVersion2()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean("textextract 2\n" + BODY);

		// Assert
		Assert.Equal(2, template.FormatVersion);
		Assert.Equal(0, template.ExampleCount);
	}

	/// <summary>The version is read from the header that is in force, also when comments and blank lines precede it and when a byte-order mark opens the text.</summary>
	[Fact]
	public void Parse_Version2HeaderAfterCommentsAndByteOrderMark_ReportsFormatVersion2()
	{
		// Arrange
		string source = string.Concat("\uFEFF", "# a note\n\n  textextract 2 # the version\n", BODY);

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(2, template.FormatVersion);
	}

	/// <summary>Every example block is counted, whatever its name, its content or the number of its lines (E.EXAMPLE-1, E.EXAMPLE-3).</summary>
	[Fact]
	public void Parse_ExampleBlocks_CountsEachExample()
	{
		// Arrange
		string one = "textextract 2\n" + BODY + "example \"e\"\n  input `y`\n  expect OK \"y\"\n";
		string three = one + "example \"e\"\nexample \"\"\n  input ``\n";

		// Act
		TextExtractTemplate single = ParseClean(one);
		TextExtractTemplate several = ParseClean(three);

		// Assert
		Assert.Equal(1, single.ExampleCount);
		Assert.Equal(3, several.ExampleCount);
	}

	/// <summary><c>at-end</c> may follow the examples: it is a directive of the template and not a clause of an example (E.EXAMPLE-2).</summary>
	[Fact]
	public void Parse_AtEndAfterAnExample_IsAcceptedAndTheExampleIsCounted()
	{
		// Arrange
		string source = "textextract 2\n" + BODY + "example \"e\"\n  input `y`\nat-end discard\n";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.ExampleCount);
		Assert.Equal(AtEndBehavior.Discard, template.AtEnd);
	}

	/// <summary>Each type name gives its field the matching <c>FieldDefinition.Type</c> (E.TYPE-1), and the other fields stay <c>Text</c>.</summary>
	/// <param name="typeName">The word after <c>as</c>.</param>
	/// <param name="expected">The expected type.</param>
	[Theory]
	[MemberData(nameof(TypeNames))]
	public void Parse_FieldWithAs_ReportsTheTypeOfTheField(string typeName, FieldType expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(typeName);
		string source = "textextract 2\nfield OK `y`\nfield N `x` as " + typeName + "\nstate S\n  match `{{OK}}{{N}}`\n";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(FieldType.Text, template.Fields[0].Type);
		Assert.Equal(expected, template.Fields[1].Type);
	}

	/// <summary>A field of a template of version 1 is a text field, and so is a field without <c>as</c> in version 2 (E.TYPE-1).</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("textextract 1")]
	[InlineData("textextract 2")]
	public void Parse_FieldWithoutAs_IsATextField(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);

		// Act
		TextExtractTemplate template = ParseClean(header + "\n" + BODY);

		// Assert
		Assert.Equal(FieldType.Text, Assert.Single(template.Fields).Type);
	}

	/// <summary>The options <c>carry</c>, <c>backfill</c>, <c>required</c> and <c>key</c> combine with <c>as</c> and keep their own meaning (E.TYPE-1).</summary>
	[Fact]
	public void Parse_AsWithOtherOptions_KeepsBothTheTypeAndTheOptions()
	{
		// Arrange
		string source = "textextract 2\nfield A `x` as int key required\nfield B `x` as uint carry\nfield C `x` as ipv6 backfill\nstate S\n  match `{{A}}{{B}}{{C}}`\n";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.True(template.Fields[0].IsKey);
		Assert.True(template.Fields[0].IsRequired);
		Assert.Equal(FieldType.Int, template.Fields[0].Type);
		Assert.True(template.Fields[1].IsCarry);
		Assert.Equal(FieldType.UInt, template.Fields[1].Type);
		Assert.True(template.Fields[2].IsBackfill);
		Assert.Equal(FieldType.IPv6, template.Fields[2].Type);
	}

	/// <summary>
	/// The template reader accepts the versions 1 to 3 and says so in its two messages, the catalog reader accepts the version 1 and says so in its two
	/// messages: each message names the versions that its reader accepts and no others (section 2.8).
	/// </summary>
	[Fact]
	public void Parse_Headers_EveryMessageNamesTheVersionsItsReaderAccepts()
	{
		// Arrange
		int[] candidates = [0, 1, 2, 3, 4, 5];

		// Act
		int[] acceptedTemplates = [.. candidates.Where(static number => TextExtractTemplate.Parse("textextract " + Inv(number) + "\n" + BODY).Succeeded)];
		int[] acceptedCatalogs = [.. candidates.Where(static number => TemplateCatalog.Parse("catalog " + Inv(number) + "\n" + CATALOG_BODY).Succeeded)];
		Diagnostic refusedTemplate = Assert.Single(TextExtractTemplate.Parse("textextract 4\n" + BODY).Diagnostics);
		Diagnostic missingTemplate = Assert.Single(TextExtractTemplate.Parse(BODY).Diagnostics, static diagnostic => diagnostic.Code == "TX0002");
		Diagnostic refusedCatalog = Assert.Single(TemplateCatalog.Parse("catalog 2\n" + CATALOG_BODY).Diagnostics);
		Diagnostic missingCatalog = Assert.Single(TemplateCatalog.Parse(CATALOG_BODY).Diagnostics);

		// Assert
		Assert.Equal([1, 2, 3], acceptedTemplates);
		Assert.Equal([1], acceptedCatalogs);
		Assert.Equal("Format version '4' is not supported; this engine reads versions 1 to 3.", refusedTemplate.Message);
		Assert.Equal("The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.", missingTemplate.Message);
		Assert.Equal("Catalog format version '2' is not supported; this engine reads version 1.", refusedCatalog.Message);
		Assert.Equal("The first directive must be 'catalog 1'.", missingCatalog.Message);
	}

	/// <summary>The code names of the four header messages are unchanged.</summary>
	/// <param name="code">The code.</param>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("TX0002", "MissingHeader")]
	[InlineData("TX0003", "UnsupportedVersion")]
	[InlineData("TX2010", "CatalogMissingHeader")]
	[InlineData("TX2011", "CatalogUnsupportedVersion")]
	public void GetName_HeaderCode_IsUnchanged(string code, string name)
	{
		// Arrange & Act
		string? actual = DiagnosticCodes.GetName(code);

		// Assert
		Assert.Equal(name, actual);
	}

	/// <summary>The codes that format version 2 adds have their names (section 6.2, 6.3).</summary>
	/// <param name="code">The code.</param>
	/// <param name="name">The name.</param>
	[Theory]
	[InlineData("TX0401", "UnknownFieldType")]
	[InlineData("TX0402", "TypeNeedsName")]
	[InlineData("TX0501", "MalformedExample")]
	[InlineData("TX0503", "ClauseOutsideExample")]
	[InlineData("TX0504", "MalformedInput")]
	[InlineData("TX0505", "MalformedExpectation")]
	[InlineData("TX0506", "MalformedCellList")]
	[InlineData("TX0507", "UnknownExampleField")]
	[InlineData("TX0508", "DuplicateExampleCell")]
	[InlineData("TX0509", "InvalidExampleValue")]
	[InlineData("TX0510", "DirectiveAfterExamples")]
	[InlineData("TX1101", "InvalidTypedValue")]
	[InlineData("TX1102", "TypedValueRejected")]
	[InlineData("TX1110", "ExampleRecordCount")]
	[InlineData("TX1111", "ExampleCellDiffers")]
	[InlineData("TX1112", "ExampleRunFailed")]
	public void GetName_CodeOfFormatVersion2_HasItsName(string code, string name)
	{
		// Arrange & Act
		string? actual = DiagnosticCodes.GetName(code);

		// Assert
		Assert.Equal(name, actual);
	}

	/// <summary>The number TX0502 is intentionally unassigned: example names need not be unique, so no code names a repeated name (section 6.2).</summary>
	[Fact]
	public void GetName_UnassignedExampleCode_IsNull()
	{
		// Arrange & Act
		string? actual = DiagnosticCodes.GetName("TX0502");

		// Assert
		Assert.Null(actual);
	}
}
