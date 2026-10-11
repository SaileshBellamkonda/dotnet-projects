// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.ListContract;
using static GoldBull.TextExtract.Shared.ThreadRunner;

namespace GoldBull.TextExtract.Catalog;

/// <summary>
/// Tests of the contracts of <see cref="TemplateCatalog"/>, <see cref="CatalogEntry"/> and <see cref="CatalogParseResult"/> (sections
/// 8.1, 8.7 and 8.9): the arguments, the relation between <c>Succeeded</c>, <c>Catalog</c> and the diagnostics, read-only lists that
/// stay as they are, and use from several threads.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogApiTests
{
	private const string CATALOG = """
		catalog 1
		entry `cisco_ios` `sh(o(w)?)? ver(s(i(o(n)?)?)?)?` uses cisco_ios_show_version
		entry `cisco_ios` `show` uses cisco_ios_show_general, cisco_ios_show_extra
		entry `(a|b)_os` `show ip route$` uses ab_show_ip_route
		""";

	/// <summary>Texts that are accepted and texts that are not, to check the relation between the members of the result.</summary>
	public static TheoryData<string> Texts => new()
	{
		"catalog 1\n",
		"catalog 1\nentry `a` `b` uses t\n",
		string.Empty,
		"entry `a` `b` uses t\n",
		"catalog 2\n",
		"catalog 1\nentry `(` `b` uses t\n",
		"catalog 1\nentry\n",
	};

	/// <summary>A null text is an <see cref="ArgumentNullException"/> naming <c>source</c>.</summary>
	[Fact]
	public void Parse_NullSource_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => TemplateCatalog.Parse(null!));

		// Assert
		Assert.Equal("source", exception.ParamName);
	}

	/// <summary>The empty text is not an exception: it is a catalog without header.</summary>
	[Fact]
	public void Parse_EmptyText_IsADiagnosticAndNotAnException()
	{
		// Act
		CatalogParseResult result = TemplateCatalog.Parse(string.Empty);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Catalog);
		Assert.Equal("TX2010", Assert.Single(result.Diagnostics).Code);
	}

	/// <summary><c>Succeeded</c> is true exactly when there is no error, and <c>Catalog</c> is null exactly when it is false.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Texts))]
	public void Parse_Result_SucceededCatalogAndDiagnosticsAgree(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(text);

		// Assert
		bool hasError = result.Diagnostics.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(!hasError, result.Succeeded);
		Assert.Equal(result.Succeeded, result.Catalog is not null);
		Assert.NotNull(result.Diagnostics);
	}

	/// <summary>The lists that the API exposes are read-only: the entries of the catalog, the names of an entry and the diagnostics of a result.</summary>
	[Fact]
	public void Lists_HandedOutByTheApi_AreReadOnly()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);
		CatalogParseResult failed = TemplateCatalog.Parse("catalog 2\n");

		// Act & Assert
		AssertReadOnlyList(catalog.Entries, catalog.Entries[0]);
		AssertReadOnlyList(catalog.Entries[1].TemplateNames, "x");
		AssertReadOnlyList(failed.Diagnostics, failed.Diagnostics[0]);
	}

	/// <summary>Reading a member twice gives the same content: nothing the caller does to the lists it receives changes the catalog.</summary>
	[Fact]
	public void Entries_RepeatedReads_ReturnTheSameContent()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);

		// Act
		IReadOnlyList<CatalogEntry> first = catalog.Entries;
		IReadOnlyList<CatalogEntry> second = catalog.Entries;

		// Assert
		Assert.Equal(first.Count, second.Count);
		for (int i = 0; i < first.Count; i++)
		{
			Assert.Equal(first[i].Position, second[i].Position);
			Assert.Equal(first[i].PlatformPattern, second[i].PlatformPattern);
			Assert.Equal(first[i].TemplateNames.ToArray(), second[i].TemplateNames.ToArray());
		}
	}

	/// <summary>The entry that <c>Find</c> returns is the entry of the catalog at its position.</summary>
	[Fact]
	public void Find_ReturnsTheEntryAtItsPosition()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);

		// Act
		CatalogEntry? found = catalog.Find("a_os", "show ip route");

		// Assert
		Assert.NotNull(found);
		Assert.Equal(2, found.Position);
		Assert.Equal(catalog.Entries[found.Position].Line, found.Line);
		Assert.Equal(catalog.Entries[found.Position].CommandPattern, found.CommandPattern);
		Assert.Equal(["ab_show_ip_route"], found.TemplateNames.ToArray());
		Assert.Equal(4, found.Line);
	}

	/// <summary>An entry with several templates lists them in the order written.</summary>
	[Fact]
	public void Entry_SeveralTemplates_AreListedInTheOrderWritten()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);

		// Act
		CatalogEntry? found = catalog.Find("cisco_ios", "show something");

		// Assert
		Assert.NotNull(found);
		Assert.Equal(1, found.Position);
		Assert.Equal(["cisco_ios_show_general", "cisco_ios_show_extra"], found.TemplateNames.ToArray());
	}

	/// <summary>Many threads that read the same text get catalogs with the same entries.</summary>
	[Fact]
	public void Parse_ManyThreadsOnTheSameText_GiveTheSameEntries()
	{
		// Arrange
		TemplateCatalog reference = ParseValid(CATALOG);

		// Act & Assert
		Run(
			16,
			_ =>
			{
				for (int round = 0; round < 20; round++)
				{
					CatalogParseResult result = Parse(CATALOG);
					Assert.True(result.Succeeded, Describe(result.Diagnostics));
					Assert.Equal(reference.Entries.Count, result.Catalog!.Entries.Count);
					for (int i = 0; i < reference.Entries.Count; i++)
					{
						Assert.Equal(reference.Entries[i].PlatformPattern, result.Catalog.Entries[i].PlatformPattern);
						Assert.Equal(reference.Entries[i].Line, result.Catalog.Entries[i].Line);
					}
				}
			});
	}

	/// <summary>Many threads that ask one catalog get the answers of a single thread.</summary>
	[Fact]
	public void Find_ManyThreadsOnOneCatalog_AllGetTheSameEntries()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);
		(string Platform, string Command, int Position)[] questions =
		[
			("cisco_ios", "show version", 0),
			("cisco_ios", "sh ver", 0),
			("cisco_ios", "show vlan", 1),
			("cisco_ios_xe", "show version", -1),
			("a_os", "show ip route", 2),
			("b_os", "show ip route", 2),
			("a_os", "show ip route vrf x", -1),
		];

		// Act & Assert
		Run(
			16,
			thread =>
			{
				for (int round = 0; round < 200; round++)
				{
					(string platform, string command, int position) = questions[(round + thread) % questions.Length];
					CatalogEntry? found = catalog.Find(platform, command);
					Assert.Equal(position, found?.Position ?? -1);
				}
			});
	}

	/// <summary>The catalog keeps no state between calls: asking again gives the same answer, found or not.</summary>
	[Fact]
	public void Find_AskedAgain_GivesTheSameAnswer()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(CATALOG);

		// Act & Assert
		for (int i = 0; i < 3; i++)
		{
			Assert.Equal(0, catalog.Find("cisco_ios", "show version")?.Position);
			Assert.Null(catalog.Find("cisco_ios_xe", "show version"));
		}
	}
}
