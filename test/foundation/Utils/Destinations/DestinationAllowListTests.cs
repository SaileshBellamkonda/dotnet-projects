// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Destinations;

/// <summary>
/// Tests <see cref="DestinationAllowList"/>. The expectations are the rules of the type: ordinal exact match, ordinal prefix
/// match for an entry that ends in <c>*</c>, no other wildcard, and nothing allowed by an empty list.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DestinationAllowListTests
{
	/// <summary>Verifies which destinations a single entry without a trailing wildcard allows.</summary>
	/// <param name="destination">The destination.</param>
	/// <param name="expected">Whether it is allowed.</param>
	[Theory]
	[InlineData("orders", true)]
	[InlineData("order", false)]
	[InlineData("orders-eu", false)]
	[InlineData("eu-orders", false)]
	[InlineData("orders ", false)]
	[InlineData("", false)]
	public void IsAllowed_ExactEntry_AllowsOnlyThatName(string destination, bool expected)
		=> Assert.Equal(expected, new DestinationAllowList(["orders"]).IsAllowed(destination));

	/// <summary>Verifies which destinations an entry that ends in a wildcard allows.</summary>
	/// <param name="destination">The destination.</param>
	/// <param name="expected">Whether it is allowed.</param>
	[Theory]
	[InlineData("orders-", true)]
	[InlineData("orders-eu", true)]
	[InlineData("orders-eu/2026", true)]
	[InlineData("orders", false)]
	[InlineData("eu-orders-", false)]
	public void IsAllowed_PrefixEntry_AllowsNamesThatStartWithThePrefix(string destination, bool expected)
		=> Assert.Equal(expected, new DestinationAllowList(["orders-*"]).IsAllowed(destination));

	/// <summary>Verifies that the wildcard alone is the empty prefix, which every name starts with.</summary>
	[Fact]
	public void IsAllowed_WildcardAlone_AllowsEveryName()
		=> Assert.True(new DestinationAllowList(["*"]).IsAllowed("anything"));

	/// <summary>Verifies that a wildcard anywhere but at the end, and a question mark, are ordinary characters.</summary>
	/// <param name="entry">The entry.</param>
	/// <param name="destination">The destination.</param>
	/// <param name="expected">Whether it is allowed.</param>
	[Theory]
	[InlineData("a*c", "a*c", true)]
	[InlineData("a*c", "abc", false)]
	[InlineData("*-eu", "orders-eu", false)]
	[InlineData("*-eu", "*-eu", true)]
	[InlineData("orders-?", "orders-1", false)]
	[InlineData("a**", "a*b", true)]
	[InlineData("a**", "ab", false)]
	[InlineData("*a*", "*ab", true)]
	[InlineData("*a*", "xab", false)]
	public void IsAllowed_OtherWildcards_AreOrdinaryCharacters(string entry, string destination, bool expected)
		=> Assert.Equal(expected, new DestinationAllowList([entry]).IsAllowed(destination));

	/// <summary>
	/// Verifies that case and Unicode form matter, for exact and prefix entries. An ordinal comparison also keeps a soft
	/// hyphen, which a culture comparison ignores.
	/// </summary>
	/// <param name="entry">The entry.</param>
	/// <param name="destination">The destination.</param>
	[Theory]
	[InlineData("orders", "Orders")]
	[InlineData("Orders", "orders")]
	[InlineData("orders-*", "ORDERS-eu")]
	[InlineData("\u00e9", "e\u0301")]
	[InlineData("orders", "or\u00adders")]
	[InlineData("orders*", "or\u00adders")]
	public void IsAllowed_DifferentCharacters_IsNotAllowed(string entry, string destination)
		=> Assert.False(new DestinationAllowList([entry]).IsAllowed(destination));

	/// <summary>Verifies that any one of several entries is enough.</summary>
	/// <param name="destination">The destination.</param>
	/// <param name="expected">Whether it is allowed.</param>
	[Theory]
	[InlineData("invoices", true)]
	[InlineData("orders-eu", true)]
	[InlineData("payments", false)]
	public void IsAllowed_SeveralEntries_AllowsWhatAnyOfThemAllows(string destination, bool expected)
		=> Assert.Equal(expected, new DestinationAllowList(["invoices", "orders-*"]).IsAllowed(destination));

	/// <summary>Verifies that an empty list allows nothing, not even the empty name.</summary>
	/// <param name="destination">The destination.</param>
	[Theory]
	[InlineData("orders")]
	[InlineData("*")]
	[InlineData("")]
	public void IsAllowed_EmptyList_AllowsNothing(string destination)
		=> Assert.False(new DestinationAllowList([]).IsAllowed(destination));

	/// <summary>Verifies that a later change to the source collection does not widen the list.</summary>
	[Fact]
	public void IsAllowed_SourceChangedAfterwards_KeepsTheOriginalEntries()
	{
		List<string> entries = ["orders"];
		DestinationAllowList list = new(entries);

		entries.Add("*");

		Assert.False(list.IsAllowed("payments"));
	}

	/// <summary>Verifies that a missing destination is refused, also when every name is allowed.</summary>
	[Fact]
	public void IsAllowed_NullDestination_Throws()
	{
		DestinationAllowList list = new(["*"]);

		Assert.Throws<ArgumentNullException>(() => list.IsAllowed(null!));
	}

	/// <summary>Verifies that a missing list of entries is refused.</summary>
	[Fact]
	public void Constructor_NullEntries_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new DestinationAllowList(null!));

	/// <summary>Verifies that a missing entry is refused when the list is created, not on a later check.</summary>
	[Fact]
	public void Constructor_NullEntry_Throws()
		=> Assert.Throws<ArgumentException>(() => new DestinationAllowList(["orders", null!]));
}
