// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.FormRuns;
using static GoldBull.TextExtract.Shared.TemplateBuilder;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of the join of a template set (section 3.11 of the TextExtract specification, steps 2 to 4, and D.19): the first template's records are the base rows, kept
/// in order and all of them; the later templates add their new columns by the key tuple; a missing partner gives the empty text.
/// Every test runs the set through all six input forms and requires the same result from each.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class SetJoinTests
{
	private static TemplateSet CreateSet(string[] templates, string[]? names = null)
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled, names ?? [.. templates.Select(static (_, index) => "t" + Inv(index + 1))]);
		Assert.True(created.Succeeded, "The set was not created: " + Describe(created.Diagnostics));
		Assert.NotNull(created.Set);
		return created.Set;
	}

	private static ExtractResult Join(TemplateSet set, string text, string expectedRecords, string[]? diagnostics = null)
	{
		return EveryForm(
			set,
			Fence(text),
			AllForms(),
			result => AssertSucceeded(result, expectedRecords, diagnostics ?? []));
	}

	/// <summary>D.19: the base rows keep their order, the first partner of a key is used, a missing partner gives the empty text and an unmatched partner is dropped.</summary>
	[Fact]
	public void Extract_D19_Hosts_JoinOnTheKeyThroughEveryForm()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES]);

		// Act & Assert
		Join(
			set,
			HOSTS_AND_ADDRESSES_TEXT,
			"""
			{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"]}
			{"ID": "2", "NAME": "b", "IP": ""}
			{"ID": "1", "NAME": "c", "IP": ["10.0.0.1"]}
			""");
	}

	/// <summary>The join goes by the names of the key fields, not by their position: the later template may declare the keys in another order.</summary>
	[Fact]
	public void Extract_LaterTemplateWithKeysInAnotherOrder_JoinsByName()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{A}}\s+{{B}}\s+{{V1}}", @"A `\d+` key", @"B `[a-z]+` key", @"V1 `\S+`"),
			OneRule(@"s\s+{{B}}\s+{{A}}\s+{{V2}}", @"B `[a-z]+` key", @"A `\d+` key", @"V2 `\S+`"),
		]);

		// Act & Assert
		Assert.Equal(["A", "B", "V1", "V2"], set.FieldNames.ToArray());
		Join(
			set,
			"""
			f 1 x one
			f 2 y two
			s x 1 uno
			s z 9 nine
			""",
			"""
			{"A": "1", "B": "x", "V1": "one", "V2": "uno"}
			{"A": "2", "B": "y", "V1": "two", "V2": ""}
			""");
	}

	/// <summary>With several key fields every one must match: a partner that matches only some of them is no partner.</summary>
	[Fact]
	public void Extract_SeveralKeyFields_AllMustMatch()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{A}}\s+{{B}}\s+{{V1}}", @"A `\d+` key", @"B `[a-z]+` key", @"V1 `\S+`"),
			OneRule(@"s\s+{{A}}\s+{{B}}\s+{{V2}}", @"A `\d+` key", @"B `[a-z]+` key", @"V2 `\S+`"),
		]);

		// Act & Assert
		Join(
			set,
			"""
			f 1 x one
			f 1 y two
			s 1 y dos
			s 2 x tres
			""",
			"""
			{"A": "1", "B": "x", "V1": "one", "V2": ""}
			{"A": "1", "B": "y", "V1": "two", "V2": "dos"}
			""");
	}

	/// <summary>Key field names are compared ignoring case, and the column keeps the spelling of the first template.</summary>
	[Fact]
	public void Extract_KeyNamesDifferingInCase_JoinAndKeepTheSpellingOfTheFirstTemplate()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{Id}}\s+{{V1}}", @"Id `\d+` key", @"V1 `\S+`"),
			OneRule(@"s\s+{{ID}}\s+{{V2}}", @"ID `\d+` key", @"V2 `\S+`"),
		]);

		// Act & Assert
		Assert.Equal(["Id", "V1", "V2"], set.FieldNames.ToArray());
		Join(
			set,
			"""
			f 1 one
			f 2 two
			s 2 dos
			""",
			"""
			{"Id": "1", "V1": "one", "V2": ""}
			{"Id": "2", "V1": "two", "V2": "dos"}
			""");
	}

	/// <summary>The values of the key fields are compared ordinally: <c>a</c> and <c>A</c> are different keys.</summary>
	[Fact]
	public void Extract_KeyValuesDifferingInCase_AreDifferentKeys()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{K}}\s+{{V1}}", @"K `[a-zA-Z]+` key", @"V1 `\S+`"),
			OneRule(@"s\s+{{K}}\s+{{V2}}", @"K `[a-zA-Z]+` key", @"V2 `\S+`"),
		]);

		// Act & Assert
		Join(
			set,
			"""
			f a 1
			f A 2
			s A x
			""",
			"""
			{"K": "a", "V1": "1", "V2": ""}
			{"K": "A", "V1": "2", "V2": "x"}
			""");
	}

	/// <summary>The empty text is a valid key value: it joins with the empty text of the other template.</summary>
	[Fact]
	public void Extract_EmptyKeyValue_IsAValidKey()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s*{{K}};{{V1}}", @"K `\d*` key", @"V1 `\S+`"),
			OneRule(@"s\s*{{K}};{{V2}}", @"K `\d*` key", @"V2 `\S+`"),
		]);

		// Act & Assert
		Join(
			set,
			"""
			f ;one
			f 5;five
			s ;uno
			""",
			"""
			{"K": "", "V1": "one", "V2": "uno"}
			{"K": "5", "V1": "five", "V2": ""}
			""");
	}

	/// <summary>Records with the same key tuple in the base each join independently; of the partners the first one is used, in every later template.</summary>
	[Fact]
	public void Extract_DuplicateKeys_EachBaseRowJoinsTheFirstPartnerOfEveryTemplate()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			HOSTS,
			ADDRESSES,
			OneRule(@"port\s+{{ID}}\s+{{PORT}}", @"ID `\d+` key", @"PORT `\S+`"),
		]);

		// Act & Assert
		Join(
			set,
			"""
			host 1 a
			host 2 b
			host 1 c
			ip 1 10.0.0.1
			ip 1 10.0.0.9
			port 1 p1
			port 1 p2
			port 2 p3
			""",
			"""
			{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"], "PORT": "p1"}
			{"ID": "2", "NAME": "b", "IP": "", "PORT": "p3"}
			{"ID": "1", "NAME": "c", "IP": ["10.0.0.1"], "PORT": "p1"}
			""");
	}

	/// <summary>The base rows keep the order of the first template whatever the order of the partners.</summary>
	[Fact]
	public void Extract_BaseRows_KeepTheirOrder()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES]);

		// Act & Assert
		Join(
			set,
			"""
			host 3 c
			host 1 a
			host 2 b
			ip 2 10.0.0.2
			ip 3 10.0.0.3
			ip 1 10.0.0.1
			""",
			"""
			{"ID": "3", "NAME": "c", "IP": ["10.0.0.3"]}
			{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"]}
			{"ID": "2", "NAME": "b", "IP": ["10.0.0.2"]}
			""");
	}

	/// <summary>Records of a later template whose key matches no base row are dropped; they still count in the statistics.</summary>
	[Fact]
	public void Extract_PartnersWithoutBaseRow_AreDroppedButCounted()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES]);

		// Act & Assert
		Join(
			set,
			"""
			host 1 a
			ip 2 10.0.0.2
			ip 3 10.0.0.3
			""",
			"""{"ID": "1", "NAME": "a", "IP": ""}""");
		ExtractResult result = set.Extract(Fence("host 1 a\nip 2 10.0.0.2\nip 3 10.0.0.3\n"));
		Assert.Equal(Stats(6, 3, 3, 3, 0), result.Statistics);
	}

	/// <summary>With drift signals, the records of the later templates that no row takes are reported by number through every input form, and the rows are the same.</summary>
	[Fact]
	public void Extract_D19_Hosts_WithDrift_ReportsThePartnersThatNoRowTakes()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES]);
		string text = Fence(HOSTS_AND_ADDRESSES_TEXT);
		ExtractOptions options = ExtractOptions.Default with { Drift = ExtractDriftOptions.Default };
		ExtractResult plain = set.Extract(text);
		DroppedJoinRecord[] expected = [new("t2", 2), new("t2", 3)];

		// Act & Assert
		Assert.Null(plain.Drift);
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(set, text, form, options);

			AssertSameResult(plain, result);
			Assert.Equal(expected, result.Drift!.DroppedJoinRecords.ToArray());
			Assert.Equal(2, result.Drift.DroppedJoinRecordCount);
		}
	}

	/// <summary>A non-key field that repeats an earlier name is ignored: the earlier column wins, even where its cell is empty.</summary>
	[Fact]
	public void Extract_RepeatedNonKeyField_EarlierColumnWinsEvenWhereItsCellIsEmpty()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{ID}}(\s+{{NAME}})?", @"ID `\d+` key", @"NAME `\S+`"),
			OneRule(@"s\s+{{ID}}\s+{{NAME}}\s+{{X}}", @"ID `\d+` key", @"NAME `\S+`", @"X `\S+`"),
		]);

		// Act & Assert
		Assert.Equal(["ID", "NAME", "X"], set.FieldNames.ToArray());
		Join(
			set,
			"""
			f 1
			f 2 bob
			s 1 alice x1
			s 2 carol x2
			""",
			"""
			{"ID": "1", "NAME": "", "X": "x1"}
			{"ID": "2", "NAME": "bob", "X": "x2"}
			""");
	}

	/// <summary>Three templates fill the columns in template order; each new column comes from the template that declares it first.</summary>
	[Fact]
	public void Extract_ThreeTemplates_FillTheColumnsInTemplateOrder()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{K}}\s+{{A}}\s+{{B}}", @"K `\d+` key", @"A `\S+`", @"B `\S+`"),
			OneRule(@"s\s+{{K}}\s+{{C}}\s+{{A}}\s+{{D}}", @"K `\d+` key", @"C `\S+`", @"A `\S+`", @"D `\S+`"),
			OneRule(@"t\s+{{K}}\s+{{D}}\s+{{E}}\s+{{B}}", @"K `\d+` key", @"D `\S+`", @"E `\S+`", @"B `\S+`"),
		]);

		// Act & Assert
		Assert.Equal(["K", "A", "B", "C", "D", "E"], set.FieldNames.ToArray());
		Join(
			set,
			"""
			f 1 a1 b1
			s 1 c1 a2 d1
			t 1 d2 e1 b2
			""",
			"""{"K": "1", "A": "a1", "B": "b1", "C": "c1", "D": "d1", "E": "e1"}""");
	}

	/// <summary>A base without records gives no record, whatever the other templates found; the columns are still those of the set and each silent template warns.</summary>
	[Fact]
	public void Extract_BaseWithoutRecords_YieldsNoRecordsAndTheSetColumns()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{K}}\s+{{A}}", @"K `\d+` key", @"A `\S+`"),
			OneRule(@"s\s+{{K}}\s+{{C}}", @"K `\d+` key", @"C `\S+`"),
			OneRule(@"t\s+{{K}}\s+{{E}}", @"K `\d+` key", @"E `\S+`"),
		]);

		// Act & Assert
		ExtractResult result = Join(set, "s 1 c1\n", string.Empty, ["TX1010 0:0 (Source t1)", "TX1010 0:0 (Source t3)"]);
		Assert.Equal(["K", "A", "C", "E"], result.FieldNames.ToArray());
		Assert.Equal(Stats(3, 2, 1, 1, 0), result.Statistics);
	}

	/// <summary>The cell of a <c>collect</c> column in a row without a partner is the empty text, a property of the value: the same column holds a list in other rows.</summary>
	[Fact]
	public void Extract_CollectColumnWithoutPartner_HoldsTheEmptyScalar()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES]);

		// Act
		ExtractResult result = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.Equal(3, result.Records.Count);
		Assert.True(result.Records[0]["IP"].IsList);
		Assert.False(result.Records[1]["IP"].IsList);
		Assert.Equal(FieldValue.FromText(string.Empty), result.Records[1]["IP"]);
		Assert.NotEqual(FieldValue.FromItems([]), result.Records[1]["IP"]);
		Assert.Equal(FieldValue.FromItems(["10.0.0.1"]), result.Records[0]["IP"]);
		Assert.Equal(FieldValue.FromItems(["10.0.0.1"]), result.Records[2]["IP"]);
	}

	/// <summary>The records of a set result carry the columns of the set in order, one cell each.</summary>
	[Fact]
	public void Extract_Records_HaveOneCellPerColumnOfTheSet()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES]);

		// Act
		ExtractResult result = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.Equal(set.FieldNames.ToArray(), result.FieldNames.ToArray());
		foreach (ExtractRecord record in result.Records)
		{
			Assert.Equal(set.FieldNames.ToArray(), record.FieldNames.ToArray());
			Assert.Equal(3, record.Count);
			Assert.Equal(set.FieldNames.Count, record.FieldNames.Count);
		}
	}

	/// <summary>The key columns of a later template are the base's columns: the value in the result is the base's.</summary>
	[Fact]
	public void Extract_KeyColumn_ComesFromTheBase()
	{
		// Arrange
		TemplateSet set = CreateSet(
		[
			OneRule(@"f\s+{{K}}\s+{{A}}", @"K `[a-z]+\d+` key", @"A `\S+`"),
			OneRule(@"s\s+{{K}}\s+{{C}}", @"K `[a-z]+\d+` key", @"C `\S+`"),
		]);

		// Act & Assert
		Join(
			set,
			"""
			f k1 a
			s k1 c
			""",
			"""{"K": "k1", "A": "a", "C": "c"}""");
	}

	/// <summary>Running a set twice gives the same result: a set keeps no state between runs.</summary>
	[Fact]
	public void Extract_TwiceOnTheSameSet_GivesTheSameResult()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES]);

		// Act
		ExtractResult first = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));
		ExtractResult second = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		AssertSameResult(first, second);
	}

	/// <summary>A set made of one template gives exactly the records of that template.</summary>
	[Fact]
	public void Extract_SetOfOneTemplate_GivesTheRecordsOfTheTemplate()
	{
		// Arrange
		TextExtractTemplate template = Compile(HOSTS);
		TemplateSet set = TemplateSet.Create("one", [template], ["only"]).Set!;
		string text = Fence(HOSTS_AND_ADDRESSES_TEXT);

		// Act
		ExtractResult viaSet = set.Extract(text);
		ExtractResult direct = template.Extract(text);

		// Assert
		Assert.Equal(Render(direct), Render(viaSet));
		Assert.Equal(direct.Statistics, viaSet.Statistics);
		Assert.Equal(direct.FieldNames.ToArray(), viaSet.FieldNames.ToArray());
	}
}
