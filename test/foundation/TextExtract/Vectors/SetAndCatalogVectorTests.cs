// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// The two vectors of Appendix D that are not single-template extractions: D.19, a template set that joins on the key fields, and D.20,
/// a catalog lookup. The tests of sets and catalogs in general are elsewhere; these two are here because every vector of Appendix D has a test.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class SetAndCatalogVectorTests
{
	private const string FIRST_TEMPLATE = """
		textextract 1

		field ID    `\d+`  key
		field NAME  `\S+`

		state Start
				match `host\s+{{ID}}\s+{{NAME}}` then emit
		""";

	private const string SECOND_TEMPLATE = """
		textextract 1

		field ID  `\d+`  key
		field IP  `\S+`  collect

		state Start
				match `ip\s+{{ID}}\s+{{IP}}` then emit
		""";

	private const string D19_INPUT = """
		host 1 a
		host 2 b
		host 1 c
		ip 1 10.0.0.1
		ip 3 10.0.0.3
		ip 1 10.0.0.9
		""";

	private const string CATALOG = """
		catalog 1
		entry `cisco_ios` `sh(o(w)?)? ver(s(i(o(n)?)?)?)?` uses cisco_ios_show_version
		entry `cisco_ios` `show` uses cisco_ios_show_general
		entry `(a|b)_os` `show ip route$` uses ab_show_ip_route
		""";

	/// <summary>D.19: the first template alone yields its three rows.</summary>
	[Fact]
	public void Extract_D19_FirstTemplateAlone_YieldsItsRows()
	{
		AssertVector(
			FIRST_TEMPLATE,
			D19_INPUT,
			"""
			{"ID": "1", "NAME": "a"}
			{"ID": "2", "NAME": "b"}
			{"ID": "1", "NAME": "c"}
			""",
			Stats(6, 3, 3, 3, 0));
	}

	/// <summary>D.19: the second template alone yields its three rows, with lists.</summary>
	[Fact]
	public void Extract_D19_SecondTemplateAlone_YieldsItsRows()
	{
		AssertVector(
			SECOND_TEMPLATE,
			D19_INPUT,
			"""
			{"ID": "1", "IP": ["10.0.0.1"]}
			{"ID": "3", "IP": ["10.0.0.3"]}
			{"ID": "1", "IP": ["10.0.0.9"]}
			""",
			Stats(6, 3, 3, 3, 0));
	}

	/// <summary>D.19: a template set joins on the key fields; the base rows keep their order, the first partner of a key is used, a missing partner gives the empty text, and an unmatched partner is dropped.</summary>
	[Fact]
	public void Extract_D19_TemplateSet_JoinsOnTheKeyFields()
	{
		// Arrange
		TemplateSetResult created = TemplateSet.Create("hosts", [Compile(FIRST_TEMPLATE), Compile(SECOND_TEMPLATE)]);
		Assert.True(created.Succeeded, string.Join("; ", created.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.Empty(created.Diagnostics);
		TemplateSet set = created.Set!;

		// Act & Assert
		Assert.Equal("hosts", set.Name);
		Assert.Equal(["ID", "NAME", "IP"], set.FieldNames.ToArray());
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(set, Fence(D19_INPUT), form);
			Assert.True(result.Succeeded, form.ToString());
			Assert.Empty(result.Diagnostics);
			Assert.Equal(
				[
					"""{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"]}""",
					"""{"ID": "2", "NAME": "b", "IP": ""}""",
					"""{"ID": "1", "NAME": "c", "IP": ["10.0.0.1"]}""",
				],
				Render(result));
			Assert.Equal(["ID", "NAME", "IP"], result.FieldNames.ToArray());
			Assert.Equal(Stats(12, 6, 6, 6, 0), result.Statistics);
		}
	}

	/// <summary>D.19: the cell of a <c>collect</c> column in a row without a partner is the empty text, not an empty list.</summary>
	[Fact]
	public void Extract_D19_RowWithoutPartner_HoldsAnEmptyTextNotAnEmptyList()
	{
		// Arrange
		TemplateSet set = TemplateSet.Create("hosts", [Compile(FIRST_TEMPLATE), Compile(SECOND_TEMPLATE)]).Set!;

		// Act
		ExtractResult result = set.Extract(Fence(D19_INPUT));

		// Assert
		ExtractRecord withoutPartner = result.Records[1];
		Assert.False(withoutPartner["IP"].IsList);
		Assert.Equal(string.Empty, withoutPartner["IP"].Text);
		Assert.True(result.Records[0]["IP"].IsList);
		Assert.Equal(FieldValue.FromItems(["10.0.0.1"]), result.Records[2]["IP"]);
	}

	/// <summary>D.20: the catalog has three entries in file order with their template names.</summary>
	[Fact]
	public void Parse_D20_Catalog_HasThreeEntriesInFileOrder()
	{
		// Act
		CatalogParseResult parsed = TemplateCatalog.Parse(Fence(CATALOG));

		// Assert
		Assert.True(parsed.Succeeded, string.Join("; ", parsed.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.Empty(parsed.Diagnostics);
		TemplateCatalog catalog = parsed.Catalog!;
		Assert.Equal(3, catalog.Entries.Count);
		Assert.Equal([0, 1, 2], catalog.Entries.Select(static entry => entry.Position).ToArray());
		Assert.Equal([2, 3, 4], catalog.Entries.Select(static entry => entry.Line).ToArray());
		Assert.Equal(["cisco_ios_show_version"], catalog.Entries[0].TemplateNames.ToArray());
		Assert.Equal(["cisco_ios_show_general"], catalog.Entries[1].TemplateNames.ToArray());
		Assert.Equal(["ab_show_ip_route"], catalog.Entries[2].TemplateNames.ToArray());
		Assert.Equal("cisco_ios", catalog.Entries[0].PlatformPattern);
		Assert.Equal("show ip route$", catalog.Entries[2].CommandPattern);
	}

	/// <summary>D.20: <c>Find</c> returns the first entry that matches, the platform matching whole and the command from its start, case-sensitively and untrimmed.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="command">The command.</param>
	/// <param name="position">The expected position of the entry found, or -1 for none.</param>
	[Theory]
	[InlineData("cisco_ios", "show version", 0)]
	[InlineData("cisco_ios", "sh ver", 0)]
	[InlineData("cisco_ios", "show versionx", 0)]
	[InlineData("cisco_ios", "show vlan", 1)]
	[InlineData("cisco_ios_xe", "show version", -1)]
	[InlineData("a_os", "show ip route", 2)]
	[InlineData("b_os", "show ip route", 2)]
	[InlineData("a_os", "show ip route vrf x", -1)]
	[InlineData("cisco_ios", "SHOW VERSION", -1)]
	[InlineData("cisco_ios", " show version", -1)]
	public void Find_D20_Catalog_ReturnsTheFirstMatchingEntry(string platform, string command, int position)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		TemplateCatalog catalog = TemplateCatalog.Parse(Fence(CATALOG)).Catalog!;

		// Act
		CatalogEntry? entry = catalog.Find(platform, command);

		// Assert
		if (position < 0)
		{
			Assert.Null(entry);
		}
		else
		{
			Assert.NotNull(entry);
			Assert.Equal(position, entry.Position);
			Assert.True(entry.IsMatch(platform, command));
		}
	}
}
