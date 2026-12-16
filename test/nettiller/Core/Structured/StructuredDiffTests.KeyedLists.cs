// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

public sealed partial class StructuredDiffTests
{
	#region Keyed lists

	/// <summary>
	/// Verifies that keyed rows pair by key, so a reordered table is equal, and that a changed cell carries its pointer in each document and the row key.
	/// </summary>
	[Fact]
	public void Compare_WithKeyedRows_PairsByKeyAndReportsTheRowKey()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("/rows", "/name");

		// Act
		StructuredDiffResult reordered = Compare(
			"{\"rows\":[{\"name\":\"Gi0/1\",\"mtu\":1500},{\"name\":\"Gi0/2\",\"mtu\":1500}]}",
			"{\"rows\":[{\"mtu\":1500,\"name\":\"Gi0/2\"},{\"name\":\"Gi0/1\",\"mtu\":1500}]}",
			options);
		StructuredDiffResult changed = Compare(
			"{\"rows\":[{\"name\":\"Gi0/1\",\"mtu\":1500},{\"name\":\"Gi0/2\",\"mtu\":1500}]}",
			"{\"rows\":[{\"name\":\"Gi0/2\",\"mtu\":9000},{\"name\":\"Gi0/1\",\"mtu\":1500}]}",
			options);

		// Assert
		Assert.True(reordered.AreEqual);
		StructuredChange change = Assert.Single(changed.Changes);
		Assert.Equal("/rows/1/mtu", change.OldPath);
		Assert.Equal("/rows/0/mtu", change.NewPath);
		Assert.Equal("/name=\"Gi0/2\"", change.RowKey);
	}

	/// <summary>
	/// Verifies that a row only the new list has is added and a row only the old list has is removed, each with its row key.
	/// </summary>
	[Fact]
	public void Compare_WithKeyedRowsAddedAndRemoved_ReturnsRowsWithTheirKey()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("/rows", "/id");

		// Act
		StructuredDiffResult result = Compare("{\"rows\":[{\"id\":1},{\"id\":2}]}", "{\"rows\":[{\"id\":2},{\"id\":3}]}", options);

		// Assert
		StructuredChange added = result.Changes.Single(static change => change.Kind == StructuredChangeKind.Added);
		Assert.Equal("/rows/1", added.NewPath);
		Assert.Equal("/id=3", added.RowKey);
		StructuredChange removed = result.Changes.Single(static change => change.Kind == StructuredChangeKind.Removed);
		Assert.Equal("/rows/0", removed.OldPath);
		Assert.Equal("/id=1", removed.RowKey);
	}

	/// <summary>
	/// Verifies a composite key: the rows pair only when every component is equal, and the row key lists them all.
	/// </summary>
	[Fact]
	public void Compare_WithACompositeKey_PairsOnEveryComponent()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("", "/vrf", "/prefix");

		// Act
		StructuredDiffResult result = Compare(
			"[{\"vrf\":\"a\",\"prefix\":\"10/8\",\"hops\":1},{\"vrf\":\"b\",\"prefix\":\"10/8\",\"hops\":1}]",
			"[{\"vrf\":\"b\",\"prefix\":\"10/8\",\"hops\":2},{\"vrf\":\"a\",\"prefix\":\"10/8\",\"hops\":1}]",
			options);

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal("/1/hops", change.OldPath);
		Assert.Equal("/0/hops", change.NewPath);
		Assert.Equal("/vrf=\"b\", /prefix=\"10/8\"", change.RowKey);
	}

	/// <summary>
	/// Verifies that the type of a key value is part of the key (the string "1" and the number 1 are two keys), and that an empty string is a key.
	/// </summary>
	[Fact]
	public void Compare_WithKeysOfDifferentType_DoesNotPairThem()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("", "/id");

		// Act
		StructuredDiffResult typed = Compare("[{\"id\":\"1\"}]", "[{\"id\":1}]", options);
		StructuredDiffResult empty = Compare("[{\"id\":\"\",\"v\":1}]", "[{\"id\":\"\",\"v\":2}]", options);

		// Assert
		Assert.Equal((1, 1, 0), (typed.AddedCount, typed.RemovedCount, typed.ChangedCount));
		StructuredChange change = Assert.Single(empty.Changes);
		Assert.Equal("/id=\"\"", change.RowKey);
	}

	/// <summary>
	/// Verifies that a row whose key is missing, null or not a scalar never throws: it is unkeyed and pairs by position with the other side's unkeyed rows.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData(",\"id\":null")]
	[InlineData(",\"id\":[1]")]
	[InlineData(",\"id\":{\"x\":1}")]
	public void Compare_WithARowWithoutAUsableKey_PairsItByPosition(string keyMember)
	{
		// Arrange
		StructuredDiffOptions options = Keyed("", "/id");

		// Act
		StructuredDiffResult result = Compare($"[{{\"v\":1{keyMember}}}]", $"[{{\"v\":2{keyMember}}}]", options);

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal(StructuredChangeKind.Changed, change.Kind);
		Assert.Equal("/0/v", change.OldPath);
		Assert.Null(change.RowKey);
	}

	/// <summary>
	/// Verifies that unkeyed rows pair among themselves by position while keyed rows pair by key, in the same list.
	/// </summary>
	[Fact]
	public void Compare_WithKeyedAndUnkeyedRows_PairsUnkeyedRowsAmongThemselves()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("", "/id");

		// Act
		StructuredDiffResult result = Compare(
			"[{\"v\":1},{\"id\":7,\"v\":1},{\"id\":null,\"v\":2}]",
			"[{\"id\":null,\"v\":2},{\"id\":7,\"v\":1},{\"v\":1}]",
			options);

		// Assert
		Assert.Equal(["/0/id", "/0/v", "/2/v", "/2/id"], result.Changes.Select(static change => change.NewPath ?? change.OldPath));
		Assert.Equal([StructuredChangeKind.Added, StructuredChangeKind.Changed, StructuredChangeKind.Changed, StructuredChangeKind.Removed], result.Changes.Select(static change => change.Kind));
		Assert.All(result.Changes, static change => Assert.Null(change.RowKey));
	}

	/// <summary>
	/// Verifies that surplus unkeyed rows are added or removed without a row key.
	/// </summary>
	[Fact]
	public void Compare_WithMoreUnkeyedRowsOnOneSide_ReturnsAddedOrRemovedWithoutRowKey()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("", "/id");

		// Act
		StructuredDiffResult result = Compare("[{\"v\":1}]", "[{\"v\":1},{\"v\":2}]", options);

		// Assert
		StructuredChange added = Assert.Single(result.Changes);
		Assert.Equal(StructuredChangeKind.Added, added.Kind);
		Assert.Equal("/1", added.NewPath);
		Assert.Null(added.RowKey);
	}

	/// <summary>
	/// Verifies that rows with a duplicate key pair in the order they occur, and that the surplus duplicate is added or removed.
	/// </summary>
	[Fact]
	public void Compare_WithDuplicateKeys_PairsInOccurrenceOrder()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("", "/id");

		// Act
		StructuredDiffResult result = Compare("[{\"id\":1,\"v\":\"a\"},{\"id\":1,\"v\":\"b\"}]", "[{\"id\":1,\"v\":\"b\"}]", options);

		// Assert
		Assert.Equal((0, 1, 1), (result.AddedCount, result.RemovedCount, result.ChangedCount));
		Assert.Equal("/0/v", result.Changes.Single(static change => change.Kind == StructuredChangeKind.Changed).OldPath);
		Assert.Equal("/1", result.Changes.Single(static change => change.Kind == StructuredChangeKind.Removed).OldPath);
	}

	/// <summary>
	/// Verifies that a key entry selects keyed pairing whatever the list mode says, and that the key pointer may be empty for a list of scalars.
	/// </summary>
	[Fact]
	public void Compare_WithAKeyEntryAndUnorderedMode_StillPairsByKey()
	{
		// Arrange
		StructuredDiffOptions options = new()
		{
			ListMode = StructuredListMode.Unordered,
			KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["/id"], ["/tags"] = [string.Empty] },
		};
		string oldJson = "{\"rows\":[{\"id\":1,\"v\":1}],\"tags\":[\"a\",\"b\"],\"other\":[3,1,2]}";
		string newJson = "{\"rows\":[{\"id\":1,\"v\":2}],\"tags\":[\"b\",\"a\"],\"other\":[2,3,1]}";

		// Act
		StructuredDiffResult result = Compare(oldJson, newJson, options);
		StructuredSnapshot first = StructuredSnapshot.Create(Parse(oldJson), options);
		StructuredSnapshot second = StructuredSnapshot.Create(Parse("{\"rows\":[{\"id\":1,\"v\":1}],\"tags\":[\"b\",\"a\"],\"other\":[2,3,1]}"), options);

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal(StructuredChangeKind.Changed, change.Kind);
		Assert.Equal("/rows/0/v", change.OldPath);
		Assert.Equal(first.Sha256, second.Sha256);
	}

	/// <summary>
	/// Verifies that a list glob with a wildcard selects the lists at every matching location.
	/// </summary>
	[Fact]
	public void Compare_WithAWildcardListGlob_KeysTheListsItMatches()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("/devices/*/rows", "/id");

		// Act
		StructuredDiffResult result = Compare(
			"{\"devices\":[{\"rows\":[{\"id\":1,\"v\":1},{\"id\":2,\"v\":1}]},{\"rows\":[{\"id\":1,\"v\":1}]}]}",
			"{\"devices\":[{\"rows\":[{\"id\":2,\"v\":1},{\"id\":1,\"v\":1}]},{\"rows\":[{\"id\":1,\"v\":5}]}]}",
			options);

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal("/devices/1/rows/0/v", change.NewPath);
	}

	/// <summary>
	/// Verifies that when several key entries match one list the one with the most literal tokens wins, and that equal specificity falls to the glob that sorts first, whatever the order of the entries.
	/// </summary>
	[Fact]
	public void Compare_WithSeveralMatchingKeyEntries_PicksTheMostSpecificThenTheOrdinallyFirst()
	{
		// Arrange
		string oldJson = "{\"rows\":[{\"a\":1,\"b\":1,\"v\":1}]}";
		string newJson = "{\"rows\":[{\"a\":2,\"b\":1,\"v\":1}]}";
		StructuredDiffOptions specificFirst = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["/b"], ["/**"] = ["/a"] } };
		StructuredDiffOptions specificLast = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/**"] = ["/a"], ["/rows"] = ["/b"] } };
		StructuredDiffOptions tieOne = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/*"] = ["/b"], ["/**"] = ["/a"] } };
		StructuredDiffOptions tieTwo = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/**"] = ["/a"], ["/*"] = ["/b"] } };

		// Act
		StructuredDiffResult first = Compare(oldJson, newJson, specificFirst);
		StructuredDiffResult last = Compare(oldJson, newJson, specificLast);
		StructuredDiffResult tieA = Compare(oldJson, newJson, tieOne);
		StructuredDiffResult tieB = Compare(oldJson, newJson, tieTwo);

		// Assert
		Assert.Equal("/b=1", Assert.Single(first.Changes).RowKey);
		Assert.Equal("/b=1", Assert.Single(last.Changes).RowKey);
		Assert.Equal("/b=1", Assert.Single(tieA.Changes).RowKey);
		Assert.Equal("/b=1", Assert.Single(tieB.Changes).RowKey);
	}

	/// <summary>
	/// Verifies that a key entry applies to a list when its glob matches the pointer of either document, so the decision is the same in both directions even when the parent rows moved.
	/// </summary>
	[Fact]
	public void Compare_WithAKeyGlobThatMatchesOnlyOneSide_DecidesTheSameInBothDirections()
	{
		// Arrange: the inner list is at /outer/0/rows in the old document and at /outer/1/rows in the new one; the glob names the first.
		StructuredDiffOptions options = new()
		{
			KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/outer"] = ["/n"], ["/outer/0/rows"] = ["/id"] },
		};
		string oldJson = "{\"outer\":[{\"n\":\"A\",\"rows\":[{\"id\":1},{\"id\":2}]},{\"n\":\"B\",\"rows\":[]}]}";
		string newJson = "{\"outer\":[{\"n\":\"B\",\"rows\":[]},{\"n\":\"A\",\"rows\":[{\"id\":2},{\"id\":1}]}]}";

		// Act
		StructuredDiffResult forward = Compare(oldJson, newJson, options);
		StructuredDiffResult backward = Compare(newJson, oldJson, options);

		// Assert
		Assert.True(forward.AreEqual);
		Assert.True(backward.AreEqual);
	}

	#endregion
}
