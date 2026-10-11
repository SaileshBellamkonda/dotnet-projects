// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of the column descriptions of a template and of a template set: one per field name, in the order of the field names, with the
/// type and the options of the field that fills the column and the position of the template that provides it. Every expected column is
/// written out, so that no expectation is read from the code under test.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class ColumnMetadataTests
{
	private const string INVENTORY = """
		textextract 2
		field ID    `\d+`  key
		field NAME  `\S+`  required
		field TAGS  `\S+`  collect
		field MTU   `\d+`  as int
		field NOTE  `\S+`  carry
		state Start
				match `{{ID}}\s+{{NAME}}\s+{{TAGS}}\s+{{MTU}}\s+{{NOTE}}` then emit
		""";

	private const string ADDRESSES = """
		textextract 2
		field ID    `\d+`  key
		field IP    `\S+`  collect
		field SPEED `\d+`  required as uint
		state Start
				match `ip\s+{{ID}}\s+{{IP}}\s+{{SPEED}}` then emit
		""";

	private static TemplateSet CreateSet(params IReadOnlyList<string> templates)
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled);
		Assert.True(created.Succeeded, "The set was not created: " + Describe(created.Diagnostics));
		return created.Set!;
	}

	/// <summary>A template describes every field, in declaration order, with its type, its list, key and required options and the template position 0.</summary>
	[Fact]
	public void Template_Columns_DescribeEveryFieldInDeclarationOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(INVENTORY);

		// Act
		IReadOnlyList<ColumnDefinition> columns = template.Columns;

		// Assert
		Assert.Equal(
			[
				new ColumnDefinition("ID", FieldType.Text, IsList: false, IsKey: true, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("NAME", FieldType.Text, IsList: false, IsKey: false, IsRequired: true, TemplateIndex: 0),
				new ColumnDefinition("TAGS", FieldType.Text, IsList: true, IsKey: false, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("MTU", FieldType.Int, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("NOTE", FieldType.Text, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 0),
			],
			columns.ToArray());
		Assert.Equal(["ID", "NAME", "TAGS", "MTU", "NOTE"], template.FieldNames.ToArray());
	}

	/// <summary>Each type word gives its type.</summary>
	[Fact]
	public void Template_Columns_EveryTypeWordGivesItsType()
	{
		// Arrange
		TextExtractTemplate template = Compile("""
			textextract 2
			field A `\S+` as int
			field B `\S+` as uint
			field C `\S+` as bool
			field D `\S+` as ipv4
			field E `\S+` as ipv6
			field F `\S+` as mac
			field G `\S+` as duration
			field H `\S+` as bytes
			state Start
					match `{{A}} {{B}} {{C}} {{D}} {{E}} {{F}} {{G}} {{H}}` then emit
			""");

		// Act
		FieldType[] types = [.. template.Columns.Select(static column => column.Type)];

		// Assert
		Assert.Equal(
			[FieldType.Int, FieldType.UInt, FieldType.Bool, FieldType.IPv4, FieldType.IPv6, FieldType.Mac, FieldType.Duration, FieldType.Bytes],
			types);
	}

	/// <summary>The options of one field are reported together, and an option that is not part of the description changes nothing.</summary>
	[Fact]
	public void Template_Columns_OfAVersionOneTemplate_AreTextWithTheirOptions()
	{
		// Arrange
		TextExtractTemplate template = Compile("""
			textextract 1
			field ID   `\d+` key required
			field TAGS `\S+` collect required placeholder "-"
			field UP   `\S+` backfill
			state Start
					match `{{ID}} {{TAGS}} {{UP}}` then emit
			""");

		// Act
		IReadOnlyList<ColumnDefinition> columns = template.Columns;

		// Assert
		Assert.Equal(
			[
				new ColumnDefinition("ID", FieldType.Text, IsList: false, IsKey: true, IsRequired: true, TemplateIndex: 0),
				new ColumnDefinition("TAGS", FieldType.Text, IsList: true, IsKey: false, IsRequired: true, TemplateIndex: 0),
				new ColumnDefinition("UP", FieldType.Text, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 0),
			],
			columns.ToArray());
	}

	/// <summary>The columns of a set follow its field names, and each names the template that provides it.</summary>
	[Fact]
	public void Set_Columns_FollowTheFieldNamesAndNameTheProvidingTemplate()
	{
		// Arrange
		TemplateSet set = CreateSet(INVENTORY, ADDRESSES);

		// Act
		IReadOnlyList<ColumnDefinition> columns = set.Columns;

		// Assert
		Assert.Equal(
			[
				new ColumnDefinition("ID", FieldType.Text, IsList: false, IsKey: true, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("NAME", FieldType.Text, IsList: false, IsKey: false, IsRequired: true, TemplateIndex: 0),
				new ColumnDefinition("TAGS", FieldType.Text, IsList: true, IsKey: false, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("MTU", FieldType.Int, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("NOTE", FieldType.Text, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("IP", FieldType.Text, IsList: true, IsKey: false, IsRequired: false, TemplateIndex: 1),
				new ColumnDefinition("SPEED", FieldType.UInt, IsList: false, IsKey: false, IsRequired: true, TemplateIndex: 1),
			],
			columns.ToArray());
		Assert.Equal(["ID", "NAME", "TAGS", "MTU", "NOTE", "IP", "SPEED"], set.FieldNames.ToArray());
	}

	/// <summary>A name that two templates declare is described by the first one, as the join fills the column from it.</summary>
	[Fact]
	public void Set_Columns_NameInTwoTemplates_TheFirstTemplateDecides()
	{
		// Arrange
		TemplateSet set = CreateSet(
			"""
			textextract 2
			field ID    `\d+` key
			field VALUE `\d+` as int
			state Start
					match `{{ID}} {{VALUE}}` then emit
			""",
			"""
			textextract 2
			field ID    `\d+` key
			field VALUE `\S+` collect required
			field EXTRA `\S+`
			state Start
					match `x {{ID}} {{VALUE}} {{EXTRA}}` then emit
			""");

		// Act
		IReadOnlyList<ColumnDefinition> columns = set.Columns;

		// Assert
		Assert.Equal(
			[
				new ColumnDefinition("ID", FieldType.Text, IsList: false, IsKey: true, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("VALUE", FieldType.Int, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("EXTRA", FieldType.Text, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 1),
			],
			columns.ToArray());
	}

	/// <summary>A name that first appears in a later template is described by that template, not by a later one that repeats it in another case.</summary>
	[Fact]
	public void Set_Columns_NameFirstSeenInALaterTemplate_KeepsItsSpellingAndDefinition()
	{
		// Arrange
		TemplateSet set = CreateSet(
			"""
			textextract 2
			field ID `\d+` key
			state Start
					match `{{ID}}` then emit
			""",
			"""
			textextract 2
			field id   `\d+` key
			field Port `\d+` as uint
			state Start
					match `b {{id}} {{Port}}` then emit
			""",
			"""
			textextract 2
			field Id   `\d+` key
			field PORT `\S+` collect
			field LAST `\S+`
			state Start
					match `c {{Id}} {{PORT}} {{LAST}}` then emit
			""");

		// Act
		IReadOnlyList<ColumnDefinition> columns = set.Columns;

		// Assert
		Assert.Equal(
			[
				new ColumnDefinition("ID", FieldType.Text, IsList: false, IsKey: true, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("Port", FieldType.UInt, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 1),
				new ColumnDefinition("LAST", FieldType.Text, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 2),
			],
			columns.ToArray());
		Assert.Equal(["ID", "Port", "LAST"], set.FieldNames.ToArray());
	}

	/// <summary>A set of one template describes its columns like the template, without needing a key.</summary>
	[Fact]
	public void Set_Columns_OfASetOfOneTemplate_AreThoseOfTheTemplate()
	{
		// Arrange
		TemplateSet set = CreateSet("""
			textextract 2
			field NAME `\S+` required
			field SIZE `\S+` as bytes
			state Start
					match `{{NAME}} {{SIZE}}` then emit
			""");

		// Act
		IReadOnlyList<ColumnDefinition> columns = set.Columns;

		// Assert
		Assert.Equal(
			[
				new ColumnDefinition("NAME", FieldType.Text, IsList: false, IsKey: false, IsRequired: true, TemplateIndex: 0),
				new ColumnDefinition("SIZE", FieldType.Bytes, IsList: false, IsKey: false, IsRequired: false, TemplateIndex: 0),
			],
			columns.ToArray());
	}

	/// <summary>Later templates that add no column leave the columns of the first template.</summary>
	[Fact]
	public void Set_Columns_LaterTemplatesAddingNothing_AreThoseOfTheFirst()
	{
		// Arrange
		TemplateSet set = CreateSet(
			"""
			textextract 2
			field ID   `\d+` key
			field NAME `\S+` required
			state Start
					match `{{ID}} {{NAME}}` then emit
			""",
			"""
			textextract 2
			field ID   `\d+` key
			field NAME `\d+` collect
			state Start
					match `b {{ID}} {{NAME}}` then emit
			""");

		// Act
		IReadOnlyList<ColumnDefinition> columns = set.Columns;

		// Assert
		Assert.Equal(
			[
				new ColumnDefinition("ID", FieldType.Text, IsList: false, IsKey: true, IsRequired: false, TemplateIndex: 0),
				new ColumnDefinition("NAME", FieldType.Text, IsList: false, IsKey: false, IsRequired: true, TemplateIndex: 0),
			],
			columns.ToArray());
	}

	/// <summary>A row without a partner holds the empty text in a list column and in a typed column, whatever the description says.</summary>
	[Fact]
	public void Set_RowWithoutPartner_HoldsTheEmptyTextInAListAndATypedColumn()
	{
		// Arrange
		TemplateSet set = CreateSet(INVENTORY, ADDRESSES);

		// Act
		ExtractResult result = set.Extract("1 a t 1500 x\n2 b t 9000 y\nip 1 10.0.0.1 100\n");

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(2, result.Records.Count);
		Assert.True(result.Records[0]["IP"].IsList);
		Assert.False(result.Records[1]["IP"].IsList);
		Assert.Equal(string.Empty, result.Records[1]["IP"].Text);
		Assert.Equal(string.Empty, result.Records[1]["SPEED"].Text);
		Assert.True(set.Columns[5].IsList);
		Assert.Equal(FieldType.UInt, set.Columns[6].Type);
	}
}
