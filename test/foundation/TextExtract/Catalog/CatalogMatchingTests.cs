// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Catalog;

/// <summary>
/// Tests of how a catalog matches (section 8.7 of the TextExtract specification, the matching rules): the entries are tried in file order and the first wins; the
/// platform pattern must match the whole platform and the command pattern from the start of the command; matching is case-sensitive
/// and does not trim; the patterns are ordinary backtracking regular expressions built with the catalog timeout, whose timeout
/// propagates; and the section 4.6 promise that no culture is consulted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogMatchingTests
{
	private static int PositionOf(TemplateCatalog catalog, string platform, string command)
	{
		CatalogEntry? entry = catalog.Find(platform, command);
		return entry?.Position ?? -1;
	}

	/// <summary>The platform pattern matches the whole platform: an alternation is grouped, so neither alternative may match part of the platform.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="position">The expected position of the entry found, or -1 for none.</param>
	[Theory]
	[InlineData("a", 0)]
	[InlineData("b", 0)]
	[InlineData("ab", -1)]
	[InlineData("ba", -1)]
	[InlineData("", -1)]
	[InlineData("a ", -1)]
	[InlineData(" a", -1)]
	[InlineData("xa", -1)]
	public void Find_PlatformPattern_MatchesTheWholePlatform(string platform, int position)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `a|b` `x` uses t");

		// Act & Assert
		Assert.Equal(position, PositionOf(catalog, platform, "x"));
	}

	/// <summary>The command pattern matches from the start of the command; an alternation is grouped, so no alternative may match in the middle.</summary>
	/// <param name="command">The command.</param>
	/// <param name="position">The expected position of the entry found, or -1 for none.</param>
	[Theory]
	[InlineData("show", 0)]
	[InlineData("show version", 0)]
	[InlineData("sh", 0)]
	[InlineData("shxyz", 0)]
	[InlineData("xshow", -1)]
	[InlineData("xxsh", -1)]
	[InlineData(" sh", -1)]
	[InlineData("", -1)]
	public void Find_CommandPattern_MatchesFromTheStartOnly(string command, int position)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(command);
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `p` `show|sh` uses t");

		// Act & Assert
		Assert.Equal(position, PositionOf(catalog, "p", command));
	}

	/// <summary>A command pattern that ends in a dollar sign must match to the end of the command.</summary>
	[Fact]
	public void Find_CommandPatternEndingInDollar_MatchesToTheEnd()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `p` `show$` uses t");

		// Act & Assert
		Assert.Equal(0, PositionOf(catalog, "p", "show"));
		Assert.Equal(-1, PositionOf(catalog, "p", "show "));
		Assert.Equal(-1, PositionOf(catalog, "p", "show version"));
	}

	/// <summary>The first entry that matches wins, whichever later entries match too.</summary>
	[Fact]
	public void Find_SeveralEntriesMatch_TheFirstInFileOrderWins()
	{
		// Arrange
		TemplateCatalog general = ParseValid("catalog 1\nentry `.*` `.*` uses general\nentry `cisco` `show` uses specific");
		TemplateCatalog specific = ParseValid("catalog 1\nentry `cisco` `show` uses specific\nentry `.*` `.*` uses general");

		// Act & Assert
		Assert.Equal(0, PositionOf(general, "cisco", "show version"));
		Assert.Equal(["general"], general.Find("cisco", "show version")!.TemplateNames.ToArray());
		Assert.Equal(0, PositionOf(specific, "cisco", "show version"));
		Assert.Equal(1, PositionOf(specific, "other", "show version"));
	}

	/// <summary>An entry that matches the platform but not the command, or the command but not the platform, is not found, and the search goes on.</summary>
	[Fact]
	public void Find_EntryMatchingOnlyOneSide_IsSkipped()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(
			"""
			catalog 1
			entry `cisco` `show` uses a
			entry `juniper` `show` uses b
			entry `juniper` `get` uses c
			""");

		// Act & Assert
		Assert.Equal(-1, PositionOf(catalog, "cisco", "get"));
		Assert.Equal(1, PositionOf(catalog, "juniper", "show"));
		Assert.Equal(2, PositionOf(catalog, "juniper", "get"));
		Assert.Equal(-1, PositionOf(catalog, "arista", "show"));
	}

	/// <summary>A catalog without entries finds nothing.</summary>
	[Fact]
	public void Find_NoEntries_ReturnsNull()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid("catalog 1");

		// Act & Assert
		Assert.Null(catalog.Find("p", "c"));
		Assert.Null(catalog.Find(string.Empty, string.Empty));
	}

	/// <summary>Matching is case-sensitive on both sides and does not trim.</summary>
	[Fact]
	public void Find_CaseAndWhiteSpace_AreSignificant()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `cisco_ios` `show version` uses t");

		// Act & Assert
		Assert.Equal(0, PositionOf(catalog, "cisco_ios", "show version"));
		Assert.Equal(-1, PositionOf(catalog, "Cisco_ios", "show version"));
		Assert.Equal(-1, PositionOf(catalog, "cisco_ios", "Show version"));
		Assert.Equal(-1, PositionOf(catalog, "cisco_ios ", "show version"));
		Assert.Equal(-1, PositionOf(catalog, " cisco_ios", "show version"));
		Assert.Equal(-1, PositionOf(catalog, "cisco_ios", " show version"));
		Assert.Equal(0, PositionOf(catalog, "cisco_ios", "show version "));
	}

	/// <summary>Empty strings are valid arguments: a pattern that accepts the empty text finds an entry.</summary>
	[Fact]
	public void Find_EmptyStrings_AreValidArguments()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `.*` `.*` uses t");

		// Act & Assert
		Assert.Equal(0, PositionOf(catalog, string.Empty, string.Empty));
		Assert.Equal(0, PositionOf(catalog, string.Empty, "anything"));
	}

	/// <summary>The patterns are ordinary regular expressions: look-ahead, atomic groups and named back-references work, which the non-backtracking engine could not do.</summary>
	[Fact]
	public void Find_BacktrackingConstructs_Work()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(
			@"catalog 1
entry `p` `show(?= ip)` uses lookahead
entry `p` `(?<q>a)\k<q>b` uses backreference
entry `p` `(?>c+)d` uses atomic");

		// Act & Assert
		Assert.Equal(0, PositionOf(catalog, "p", "show ip route"));
		Assert.Equal(-1, PositionOf(catalog, "p", "show vlan"));
		Assert.Equal(1, PositionOf(catalog, "p", "aab"));
		Assert.Equal(-1, PositionOf(catalog, "p", "abb"));
		Assert.Equal(2, PositionOf(catalog, "p", "cccd"));
		Assert.Equal(-1, PositionOf(catalog, "p", "ccce"));
	}

	/// <summary><c>IsMatch</c> of an entry answers for that entry alone, whatever the entries before it say.</summary>
	[Fact]
	public void IsMatch_Entry_AnswersForItsOwnPatternsAlone()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `.*` `.*` uses general\nentry `cisco` `show` uses specific");

		// Act & Assert
		Assert.True(catalog.Entries[0].IsMatch("cisco", "show version"));
		Assert.True(catalog.Entries[1].IsMatch("cisco", "show version"));
		Assert.False(catalog.Entries[1].IsMatch("juniper", "show version"));
		Assert.False(catalog.Entries[1].IsMatch("cisco", "get version"));
		Assert.False(catalog.Entries[1].IsMatch("cisco_ios", "show version"));
		Assert.True(catalog.Entries[0].IsMatch(string.Empty, string.Empty));
	}

	/// <summary><c>Find</c> returns an entry of the catalog, the one whose <c>IsMatch</c> is the first to be true.</summary>
	[Fact]
	public void Find_ReturnsTheFirstEntryWhoseIsMatchIsTrue()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(
			"""
			catalog 1
			entry `a` `x` uses t0
			entry `a|b` `x` uses t1
			entry `b` `x` uses t2
			""");

		// Act & Assert
		foreach (string platform in (string[])["a", "b", "c"])
		{
			CatalogEntry? first = catalog.Entries.FirstOrDefault(entry => entry.IsMatch(platform, "x"));
			CatalogEntry? found = catalog.Find(platform, "x");
			Assert.Equal(first?.Position, found?.Position);
		}
	}

	/// <summary>A null platform or command is an <see cref="ArgumentNullException"/> naming it, for <c>Find</c> and for <c>IsMatch</c>.</summary>
	[Fact]
	public void FindAndIsMatch_NullArguments_ThrowArgumentNullException()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `p` `c` uses t");
		CatalogEntry entry = catalog.Entries[0];

		// Act
		ArgumentNullException findPlatform = Assert.Throws<ArgumentNullException>(() => catalog.Find(null!, "c"));
		ArgumentNullException findCommand = Assert.Throws<ArgumentNullException>(() => catalog.Find("p", null!));
		ArgumentNullException matchPlatform = Assert.Throws<ArgumentNullException>(() => entry.IsMatch(null!, "c"));
		ArgumentNullException matchCommand = Assert.Throws<ArgumentNullException>(() => entry.IsMatch("p", null!));

		// Assert
		Assert.Equal("platform", findPlatform.ParamName);
		Assert.Equal("command", findCommand.ParamName);
		Assert.Equal("platform", matchPlatform.ParamName);
		Assert.Equal("command", matchCommand.ParamName);
	}

	/// <summary>A pattern that runs past the timeout of the catalog throws <see cref="RegexMatchTimeoutException"/> from <c>Find</c> and ends the search at that entry.</summary>
	[Fact]
	public void Find_TimeoutAtAnEntry_PropagatesAndEndsTheSearch()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(
			"catalog 1\nentry `(a|aa)+b` `x` uses slow\nentry `.*` `.*` uses fast",
			CatalogOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(20) });
		string catastrophic = new string('a', 60) + "c";

		// Act & Assert
		Assert.Throws<RegexMatchTimeoutException>(() => catalog.Find(catastrophic, "x"));
		Assert.Equal(1, PositionOf(catalog, "short", "x"));
	}

	/// <summary>An entry before the slow one that matches ends the search first: the slow pattern is never run.</summary>
	[Fact]
	public void Find_MatchBeforeTheSlowEntry_ReturnsWithoutTheTimeout()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(
			"catalog 1\nentry `.*` `.*` uses fast\nentry `(a|aa)+b` `x` uses slow",
			CatalogOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(20) });

		// Act
		CatalogEntry? found = catalog.Find(new string('a', 60) + "c", "x");

		// Assert
		Assert.NotNull(found);
		Assert.Equal(0, found.Position);
	}

	/// <summary><c>IsMatch</c> of the slow entry throws the same exception.</summary>
	[Fact]
	public void IsMatch_TimeoutAtTheEntry_PropagatesTheException()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(
			"catalog 1\nentry `(a|aa)+b` `x` uses slow",
			CatalogOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(20) });

		// Act & Assert
		Assert.Throws<RegexMatchTimeoutException>(() => catalog.Entries[0].IsMatch(new string('a', 60) + "c", "x"));
	}

	/// <summary>The command pattern is under the timeout as well.</summary>
	[Fact]
	public void IsMatch_TimeoutInTheCommandPattern_PropagatesTheException()
	{
		// Arrange
		TemplateCatalog catalog = ParseValid(
			"catalog 1\nentry `p` `(a|aa)+b` uses slow",
			CatalogOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(20) });

		// Act & Assert
		Assert.Throws<RegexMatchTimeoutException>(() => catalog.Entries[0].IsMatch("p", new string('a', 60) + "c"));
	}

	/// <summary>The case-insensitive inline option follows the invariant culture, whatever the culture of the thread: no culture is consulted (section 4.6).</summary>
	[Fact]
	public void Find_UnderATurkishCulture_UsesTheInvariantCulture()
	{
		// Arrange
		CultureInfo turkish = CultureOrInvariant("tr-TR");
		if (ReferenceEquals(turkish, CultureInfo.InvariantCulture))
		{
			Assert.Skip("The culture tr-TR is not available on this platform.");
		}

		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = turkish;
			TemplateCatalog catalog = ParseValid("catalog 1\nentry `(?i)title` `(?i)info` uses t");

			// Act & Assert
			Assert.Equal(0, PositionOf(catalog, "TITLE", "INFO"));
			Assert.Equal(0, PositionOf(catalog, "title", "info"));
			Assert.Equal(-1, PositionOf(catalog, "TİTLE", "info"));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>The search is linear in the number of entries and stops at the first match: a thousand entries are no problem.</summary>
	[Fact]
	public void Find_ThousandEntries_FindsTheLastAndTheFirst()
	{
		// Arrange
		StringBuilder builder = new("catalog 1\n");
		for (int i = 0; i < 1000; i++)
		{
			builder.Append("entry `p").Append(Inv(i)).Append("` `c` uses t").Append(Inv(i)).Append('\n');
		}

		TemplateCatalog catalog = ParseValid(builder.ToString());

		// Act & Assert
		Assert.Equal(0, PositionOf(catalog, "p0", "c"));
		Assert.Equal(999, PositionOf(catalog, "p999", "c"));
		Assert.Equal(-1, PositionOf(catalog, "p1000", "c"));
	}
}
