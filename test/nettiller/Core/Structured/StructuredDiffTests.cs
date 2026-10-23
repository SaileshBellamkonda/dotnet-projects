// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Unit tests for <see cref="StructuredDiff"/>: objects, scalars and numbers, lists in every mode, keyed rows, exclusions, bounds, option validation and redaction.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredDiffTests
{
	private static JsonNode? Parse(string json) => JsonNode.Parse(json);

	private static StructuredDiffResult Compare(string oldJson, string newJson, StructuredDiffOptions? options = null) =>
		StructuredDiff.Compare(Parse(oldJson), Parse(newJson), options);

	private static StructuredDiffOptions Keyed(string listGlob, params IReadOnlyList<string> keyPointers) =>
		new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [listGlob] = keyPointers } };

	#region Objects and scalars

	/// <summary>
	/// Verifies that identical documents are equal, whatever the order of their object members.
	/// </summary>
	[Theory]
	[InlineData("{}", "{}")]
	[InlineData("{\"a\":1,\"b\":[1,2]}", "{\"b\":[1,2],\"a\":1}")]
	[InlineData("[]", "[]")]
	[InlineData("\"x\"", "\"x\"")]
	[InlineData("null", "null")]
	[InlineData("{\"a\":{\"x\":true,\"y\":null},\"b\":\"s\"}", "{\"b\":\"s\",\"a\":{\"y\":null,\"x\":true}}")]
	public void Compare_WithEqualDocuments_ReturnsEqual(string oldJson, string newJson)
	{
		// Arrange & Act
		StructuredDiffResult result = Compare(oldJson, newJson);

		// Assert
		Assert.True(result.AreEqual);
		Assert.False(result.IsTruncated);
		Assert.Empty(result.Changes);
		Assert.Equal(0, result.AddedCount + result.RemovedCount + result.ChangedCount);
	}

	/// <summary>
	/// Verifies that two <see langword="null"/> documents are equal and that a <see langword="null"/> document is the JSON null, so it changes to an object as one change at the root.
	/// </summary>
	[Fact]
	public void Compare_WithNullDocuments_TreatsNullAsTheJsonNull()
	{
		// Arrange & Act
		StructuredDiffResult equal = StructuredDiff.Compare(null, null);
		StructuredDiffResult changed = StructuredDiff.Compare(null, Parse("{}"));

		// Assert
		Assert.True(equal.AreEqual);
		StructuredChange change = Assert.Single(changed.Changes);
		Assert.Equal(StructuredChangeKind.Changed, change.Kind);
		Assert.Equal(string.Empty, change.OldPath);
		Assert.Equal(string.Empty, change.NewPath);
		Assert.Null(change.OldValue);
		Assert.NotNull(change.NewValue);
	}

	/// <summary>
	/// Verifies a changed scalar: one change with the pointer in both documents and a clone of each value.
	/// </summary>
	[Fact]
	public void Compare_WithChangedScalar_ReturnsOneChangedWithPointersAndValues()
	{
		// Arrange & Act
		StructuredDiffResult result = Compare("{\"a\":{\"mtu\":1500}}", "{\"a\":{\"mtu\":9000}}");

		// Assert
		Assert.False(result.AreEqual);
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal(StructuredChangeKind.Changed, change.Kind);
		Assert.Equal("/a/mtu", change.OldPath);
		Assert.Equal("/a/mtu", change.NewPath);
		Assert.Equal(1500, change.OldValue!.GetValue<int>());
		Assert.Equal(9000, change.NewValue!.GetValue<int>());
		Assert.Null(change.RowKey);
		Assert.Equal((0, 0, 1), (result.AddedCount, result.RemovedCount, result.ChangedCount));
	}

	/// <summary>
	/// Verifies that an added member has only a new pointer and value, and a removed member only an old one.
	/// </summary>
	[Fact]
	public void Compare_WithAddedAndRemovedMembers_ReturnsAddedThenRemoved()
	{
		// Arrange & Act
		StructuredDiffResult result = Compare("{\"keep\":1,\"gone\":\"x\"}", "{\"keep\":1,\"new\":[1]}");

		// Assert
		Assert.Equal(2, result.Changes.Count);
		StructuredChange added = result.Changes[0];
		Assert.Equal(StructuredChangeKind.Added, added.Kind);
		Assert.Null(added.OldPath);
		Assert.Equal("/new", added.NewPath);
		Assert.Null(added.OldValue);
		Assert.Equal("[1]", added.NewValue!.ToJsonString());
		StructuredChange removed = result.Changes[1];
		Assert.Equal(StructuredChangeKind.Removed, removed.Kind);
		Assert.Equal("/gone", removed.OldPath);
		Assert.Null(removed.NewPath);
		Assert.Equal("x", removed.OldValue!.GetValue<string>());
		Assert.Null(removed.NewValue);
		Assert.Equal((1, 1, 0), (result.AddedCount, result.RemovedCount, result.ChangedCount));
	}

	/// <summary>
	/// Verifies that a member holding the JSON null is present, so it is never equal to an absent member in either direction.
	/// </summary>
	[Fact]
	public void Compare_WithNullMemberVersusAbsentMember_ReturnsRemovedOrAdded()
	{
		// Arrange & Act
		StructuredDiffResult removed = Compare("{\"a\":null}", "{}");
		StructuredDiffResult added = Compare("{}", "{\"a\":null}");

		// Assert
		StructuredChange removal = Assert.Single(removed.Changes);
		Assert.Equal(StructuredChangeKind.Removed, removal.Kind);
		Assert.Equal("/a", removal.OldPath);
		StructuredChange addition = Assert.Single(added.Changes);
		Assert.Equal(StructuredChangeKind.Added, addition.Kind);
		Assert.Equal("/a", addition.NewPath);
		Assert.Null(addition.NewValue);
	}

	/// <summary>
	/// Verifies that a change of JSON type is one change, with both subtrees as values, and that the strings "true" and "1500" are not the Boolean and the number.
	/// </summary>
	[Theory]
	[InlineData("{\"v\":\"1500\"}", "{\"v\":1500}")]
	[InlineData("{\"v\":\"true\"}", "{\"v\":true}")]
	[InlineData("{\"v\":null}", "{\"v\":0}")]
	[InlineData("{\"v\":{}}", "{\"v\":[]}")]
	[InlineData("{\"v\":[1]}", "{\"v\":{\"0\":1}}")]
	[InlineData("{\"v\":true}", "{\"v\":false}")]
	public void Compare_WithTypeChange_ReturnsOneChanged(string oldJson, string newJson)
	{
		// Arrange & Act
		StructuredDiffResult result = Compare(oldJson, newJson);

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal(StructuredChangeKind.Changed, change.Kind);
		Assert.Equal("/v", change.OldPath);
	}

	/// <summary>
	/// Verifies that object member names compare ordinal, also for a case-insensitive object, which must not match "A" to "a".
	/// </summary>
	[Fact]
	public void Compare_WithMemberNamesDifferingInCase_ReturnsRemovedAndAdded()
	{
		// Arrange
		JsonNode? caseInsensitive = JsonNode.Parse("{\"A\":1}", new JsonNodeOptions { PropertyNameCaseInsensitive = true });

		// Act
		StructuredDiffResult plain = Compare("{\"A\":1}", "{\"a\":1}");
		StructuredDiffResult insensitive = StructuredDiff.Compare(caseInsensitive, Parse("{\"a\":1}"));

		// Assert
		Assert.Equal((1, 1, 0), (plain.AddedCount, plain.RemovedCount, plain.ChangedCount));
		Assert.Equal((1, 1, 0), (insensitive.AddedCount, insensitive.RemovedCount, insensitive.ChangedCount));
	}

	/// <summary>
	/// Verifies that pointers escape the tilde and the slash of member names (RFC 6901) and that the empty name has a pointer of its own.
	/// </summary>
	[Fact]
	public void Compare_WithAwkwardMemberNames_ReturnsEscapedPointers()
	{
		// Arrange & Act
		StructuredDiffResult result = Compare("{\"a/b\":1,\"~\":1,\"\":1}", "{\"a/b\":2,\"~\":2,\"\":2}");

		// Assert
		Assert.Equal(["/", "/a~1b", "/~0"], result.Changes.Select(static change => change.OldPath).Order(StringComparer.Ordinal));
	}

	#endregion

	#region Numbers

	/// <summary>
	/// Verifies that numbers compare by exact numeric value whatever the literal: trailing zeros, exponents, a negative zero.
	/// </summary>
	[Theory]
	[InlineData("1", "1.0")]
	[InlineData("1", "1e0")]
	[InlineData("1", "10e-1")]
	[InlineData("100", "1E2")]
	[InlineData("0.5", "5e-1")]
	[InlineData("0", "-0")]
	[InlineData("0", "0.000")]
	[InlineData("1500", "1.5e3")]
	[InlineData("12345678901234567891", "1.2345678901234567891e19")]
	[InlineData("1e1000000000", "10e999999999")]
	public void Compare_WithNumbersOfEqualValue_ReturnsEqual(string oldLiteral, string newLiteral)
	{
		// Arrange & Act
		StructuredDiffResult result = Compare($"[{oldLiteral}]", $"[{newLiteral}]");

		// Assert
		Assert.True(result.AreEqual);
	}

	/// <summary>
	/// Verifies that numbers of different value differ, including two integers that a double cannot tell apart and a huge exponent.
	/// </summary>
	[Theory]
	[InlineData("9007199254740993", "9007199254740992")]
	[InlineData("18446744073709551615", "18446744073709551614")]
	[InlineData("1", "-1")]
	[InlineData("0.1", "0.10000000000000001")]
	[InlineData("1e1000000000", "2e1000000000")]
	[InlineData("1e1000000000", "1e-1000000000")]
	public void Compare_WithNumbersOfDifferentValue_ReturnsChanged(string oldLiteral, string newLiteral)
	{
		// Arrange & Act
		StructuredDiffResult result = Compare($"[{oldLiteral}]", $"[{newLiteral}]");

		// Assert
		Assert.Equal(1, result.ChangedCount);
	}

	/// <summary>
	/// Verifies that an exponent too long to be a sensible number is refused instead of spending time on it.
	/// </summary>
	[Fact]
	public void Compare_WithAnAbsurdExponent_ThrowsArgumentException()
	{
		// Arrange
		string huge = "1e" + new string('9', 100);

		// Act & Assert
		Assert.Throws<ArgumentException>(() => Compare($"[{huge}]", "[2]"));
	}

	#endregion

	#region Positional lists

	/// <summary>
	/// Verifies that positional lists pair by index, so a changed element is a change at its index.
	/// </summary>
	[Fact]
	public void Compare_WithPositionalLists_PairsByIndex()
	{
		// Arrange & Act
		StructuredDiffResult result = Compare("{\"l\":[1,2,3]}", "{\"l\":[1,9,3]}");

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal(StructuredChangeKind.Changed, change.Kind);
		Assert.Equal("/l/1", change.OldPath);
		Assert.Equal("/l/1", change.NewPath);
	}

	/// <summary>
	/// Verifies that a surplus in the new list is added and a surplus in the old list is removed, each at its own index.
	/// </summary>
	[Fact]
	public void Compare_WithPositionalListsOfDifferentLength_ReturnsAddedOrRemoved()
	{
		// Arrange & Act
		StructuredDiffResult longer = Compare("[1]", "[1,2,3]");
		StructuredDiffResult shorter = Compare("[1,2,3]", "[1]");

		// Assert
		Assert.Equal(["/1", "/2"], longer.Changes.Select(static change => change.NewPath));
		Assert.All(longer.Changes, static change => Assert.Equal(StructuredChangeKind.Added, change.Kind));
		Assert.Equal(["/1", "/2"], shorter.Changes.Select(static change => change.OldPath));
		Assert.All(shorter.Changes, static change => Assert.Equal(StructuredChangeKind.Removed, change.Kind));
	}

	/// <summary>
	/// Verifies that the result lists the changes of the new document in document order and puts what only the old document has after them.
	/// </summary>
	[Fact]
	public void Compare_WithSeveralChanges_ReturnsDocumentOrderOfTheNewDocument()
	{
		// Arrange & Act
		StructuredDiffResult result = Compare(
			"{\"z\":1,\"a\":1,\"gone\":1,\"m\":[1,2]}",
			"{\"a\":2,\"z\":2,\"m\":[1,5],\"new\":1}");

		// Assert
		Assert.Equal(["/a", "/z", "/m/1", "/new", "/gone"], result.Changes.Select(static change => change.NewPath ?? change.OldPath));
	}

	#endregion

	#region Unordered lists

	/// <summary>
	/// Verifies that an unordered list compares as a multiset of equal elements: reordering is no change, and a duplicate counts.
	/// </summary>
	[Fact]
	public void Compare_WithUnorderedLists_IgnoresOrderButCountsDuplicates()
	{
		// Arrange
		StructuredDiffOptions options = new() { ListMode = StructuredListMode.Unordered };

		// Act
		StructuredDiffResult reordered = Compare("[1,2,{\"a\":1,\"b\":2},2]", "[2,{\"b\":2,\"a\":1},2,1]", options);
		StructuredDiffResult fewerDuplicates = Compare("[2,2,1]", "[1,2]", options);

		// Assert
		Assert.True(reordered.AreEqual);
		StructuredChange removed = Assert.Single(fewerDuplicates.Changes);
		Assert.Equal(StructuredChangeKind.Removed, removed.Kind);
		Assert.Equal("/1", removed.OldPath);
	}

	/// <summary>
	/// Verifies that the leftovers of an unordered list are removed and added, never changed, and that nested lists are unordered too.
	/// </summary>
	[Fact]
	public void Compare_WithUnorderedListsAndLeftovers_ReturnsRemovedAndAddedNeverChanged()
	{
		// Arrange
		StructuredDiffOptions options = new() { ListMode = StructuredListMode.Unordered };

		// Act
		StructuredDiffResult result = Compare("[{\"v\":[1,2]},{\"v\":[3]}]", "[{\"v\":[3]},{\"v\":[2,9]}]", options);

		// Assert
		Assert.Equal((1, 1, 0), (result.AddedCount, result.RemovedCount, result.ChangedCount));
		Assert.Equal("/1", result.Changes.Single(static change => change.Kind == StructuredChangeKind.Added).NewPath);
		Assert.Equal("/0", result.Changes.Single(static change => change.Kind == StructuredChangeKind.Removed).OldPath);
	}

	#endregion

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

	#region Exclusions

	/// <summary>
	/// Verifies that an excluded key is ignored at any depth on both sides and that key names compare ordinal.
	/// </summary>
	[Fact]
	public void Compare_WithExcludeKeys_IgnoresThoseMembersAtAnyDepth()
	{
		// Arrange
		StructuredDiffOptions options = new() { ExcludeKeys = ["uptime", "counters"] };

		// Act
		StructuredDiffResult ignored = Compare(
			"{\"uptime\":1,\"a\":{\"counters\":[1],\"x\":1},\"l\":[{\"uptime\":5,\"x\":1}]}",
			"{\"uptime\":2,\"a\":{\"x\":1},\"l\":[{\"x\":1,\"uptime\":9}]}",
			options);
		StructuredDiffResult caseSensitive = Compare("{\"Uptime\":1}", "{\"Uptime\":2}", options);

		// Assert
		Assert.True(ignored.AreEqual);
		Assert.Equal(1, caseSensitive.ChangedCount);
	}

	/// <summary>
	/// Verifies the glob grammar of ExcludePaths: a whole token <c>*</c> is exactly one token, <c>**</c> is zero or more tokens, anything else is literal.
	/// </summary>
	[Theory]
	[InlineData("/a/b", true)]
	[InlineData("/a/*", true)]
	[InlineData("/*/b", true)]
	[InlineData("/*/*", true)]
	[InlineData("/a/**", true)]
	[InlineData("/**/b", true)]
	[InlineData("/**", true)]
	[InlineData("/a/**/b", true)]
	[InlineData("/a", true)]
	[InlineData("/*", true)]
	[InlineData("/a/b/c", false)]
	[InlineData("/a/c", false)]
	[InlineData("/b", false)]
	[InlineData("/a*/b", false)]
	[InlineData("/l/*/x", false)]
	public void Compare_WithExcludePaths_FollowsTheGlobGrammar(string glob, bool excludesTheMember)
	{
		// Arrange: the member /a/b differs; the member /a/other is equal so the document is not trivially empty.
		StructuredDiffOptions options = new() { ExcludePaths = [glob] };

		// Act
		StructuredDiffResult result = Compare("{\"a\":{\"b\":1,\"other\":1}}", "{\"a\":{\"b\":2,\"other\":1}}", options);

		// Assert
		Assert.Equal(excludesTheMember, result.AreEqual);
	}

	/// <summary>
	/// Verifies that <c>**</c> matches zero tokens (so <c>/a/**</c> excludes <c>a</c> itself) and many, and that the wildcard reaches through list elements.
	/// </summary>
	[Fact]
	public void Compare_WithDoubleStarGlob_MatchesZeroOrMoreTokens()
	{
		// Arrange
		StructuredDiffOptions deep = new() { ExcludePaths = ["/**/volatile"] };
		StructuredDiffOptions self = new() { ExcludePaths = ["/a/**"] };

		// Act
		StructuredDiffResult deepResult = Compare(
			"{\"volatile\":1,\"x\":{\"y\":[{\"volatile\":1},{\"k\":1}]}}",
			"{\"volatile\":2,\"x\":{\"y\":[{\"volatile\":2},{\"k\":1}]}}",
			deep);
		StructuredDiffResult selfResult = Compare("{\"a\":{\"deep\":[1]},\"b\":1}", "{\"a\":7,\"b\":1}", self);

		// Assert
		Assert.True(deepResult.AreEqual);
		Assert.True(selfResult.AreEqual);
	}

	/// <summary>
	/// Verifies that a glob token is unescaped as in RFC 6901 (<c>~1</c> is a slash, <c>~0</c> a tilde) and that a member literally named <c>*</c> cannot be addressed.
	/// </summary>
	[Fact]
	public void Compare_WithEscapedGlobTokens_MatchesLiteralNames()
	{
		// Arrange
		StructuredDiffOptions slash = new() { ExcludePaths = ["/a~1b"] };
		StructuredDiffOptions tilde = new() { ExcludePaths = ["/~0"] };
		StructuredDiffOptions star = new() { ExcludePaths = ["/*"] };

		// Act
		StructuredDiffResult slashResult = Compare("{\"a/b\":1}", "{\"a/b\":2}", slash);
		StructuredDiffResult tildeResult = Compare("{\"~\":1}", "{\"~\":2}", tilde);
		StructuredDiffResult starResult = Compare("{\"*\":1,\"keep\":1}", "{\"*\":1,\"keep\":2}", star);

		// Assert
		Assert.True(slashResult.AreEqual);
		Assert.True(tildeResult.AreEqual);
		Assert.True(starResult.AreEqual);
	}

	/// <summary>
	/// Verifies that exclusions apply to object members only: a glob that matches a list element or the root has no effect.
	/// </summary>
	[Fact]
	public void Compare_WithAGlobThatMatchesAListElementOrTheRoot_HasNoEffect()
	{
		// Arrange
		StructuredDiffOptions element = new() { ExcludePaths = ["/l/0"] };
		StructuredDiffOptions root = new() { ExcludePaths = [string.Empty] };

		// Act
		StructuredDiffResult elementResult = Compare("{\"l\":[1,2]}", "{\"l\":[5,2]}", element);
		StructuredDiffResult rootResult = Compare("{\"a\":1}", "{\"a\":2}", root);

		// Assert
		Assert.Equal(1, elementResult.ChangedCount);
		Assert.Equal(1, rootResult.ChangedCount);
	}

	/// <summary>
	/// Verifies that excluded members are also absent from the values of a change, so a volatile or secret member never reaches the result.
	/// </summary>
	[Fact]
	public void Compare_WithExclusions_PrunesTheValuesOfTheResult()
	{
		// Arrange
		StructuredDiffOptions options = new() { ExcludeKeys = ["secret"], ExcludePaths = ["/**/clock"] };

		// Act
		StructuredDiffResult result = Compare(
			"{\"v\":{\"secret\":\"s1\",\"clock\":1,\"keep\":1}}",
			"{\"v\":[{\"secret\":\"s2\",\"clock\":2}]}",
			options);

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal("{\"keep\":1}", change.OldValue!.ToJsonString());
		Assert.Equal("[{}]", change.NewValue!.ToJsonString());
	}

	#endregion

	#region Bounds

	/// <summary>
	/// Verifies that the result stops at <see cref="StructuredDiffOptions.MaxChanges"/>: it is flagged truncated, holds exactly that many changes and is not equal.
	/// </summary>
	[Fact]
	public void Compare_WithMoreChangesThanMaxChanges_ReturnsATruncatedResult()
	{
		// Arrange
		StructuredDiffOptions options = new() { MaxChanges = 3 };

		// Act
		StructuredDiffResult result = Compare("[1,2,3,4,5,6]", "[0,0,0,0,0,0]", options);

		// Assert
		Assert.True(result.IsTruncated);
		Assert.False(result.AreEqual);
		Assert.Equal(3, result.Changes.Count);
		Assert.Equal(3, result.ChangedCount);
	}

	/// <summary>
	/// Verifies that exactly <see cref="StructuredDiffOptions.MaxChanges"/> changes are not truncated.
	/// </summary>
	[Fact]
	public void Compare_WithExactlyMaxChanges_IsNotTruncated()
	{
		// Arrange
		StructuredDiffOptions options = new() { MaxChanges = 3 };

		// Act
		StructuredDiffResult result = Compare("[1,2,3]", "[0,0,0]", options);

		// Assert
		Assert.False(result.IsTruncated);
		Assert.Equal(3, result.Changes.Count);
	}

	/// <summary>
	/// Verifies that a container nested at <see cref="StructuredDiffOptions.MaxDepth"/> is compared as one unit: a difference deep inside is one change at the node, an equal subtree is no change.
	/// </summary>
	[Fact]
	public void Compare_WithSubtreesBeyondMaxDepth_ComparesThemAsOneUnit()
	{
		// Arrange
		StructuredDiffOptions options = new() { MaxDepth = 2 };

		// Act
		StructuredDiffResult changed = Compare("{\"a\":{\"b\":{\"c\":1,\"d\":2}}}", "{\"a\":{\"b\":{\"c\":1,\"d\":3}}}", options);
		StructuredDiffResult equal = Compare("{\"a\":{\"b\":{\"c\":1,\"d\":[1,2]}}}", "{\"a\":{\"b\":{\"d\":[1,2],\"c\":1.0}}}", options);

		// Assert
		StructuredChange change = Assert.Single(changed.Changes);
		Assert.Equal("/a/b", change.OldPath);
		Assert.Equal("{\"c\":1,\"d\":2}", change.OldValue!.ToJsonString());
		Assert.True(equal.AreEqual);
	}

	#endregion

	#region Options

	/// <summary>
	/// Verifies that an option out of range or malformed is refused with an <see cref="ArgumentException"/> naming the parameter.
	/// </summary>
	[Fact]
	public void Compare_WithInvalidOptions_ThrowsArgumentException()
	{
		// Arrange
		StructuredDiffOptions[] invalid =
		[
			new() { MaxDepth = 0 },
			new() { MaxChanges = 0 },
			new() { MaxChanges = -1 },
			new() { ListMode = (StructuredListMode)7 },
			new() { ExcludeKeys = ["ok", null!] },
			new() { ExcludePaths = ["no-leading-slash"] },
			new() { ExcludePaths = ["/bad~2escape"] },
			new() { ExcludePaths = ["/ends~"] },
			new() { ExcludePaths = [null!] },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["bad glob"] = ["/id"] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = [] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = null! } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["id"] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["/a~9"] } },
			new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = [null!] } },
		];

		foreach (StructuredDiffOptions options in invalid)
		{
			// Act
			ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => StructuredDiff.Compare(Parse("{}"), Parse("{}"), options));

			// Assert
			Assert.Equal("options", exception.ParamName);
		}
	}

	/// <summary>
	/// Verifies the defaults of the options.
	/// </summary>
	[Fact]
	public void Options_WithoutValues_HaveTheDocumentedDefaults()
	{
		// Arrange & Act
		StructuredDiffOptions options = new();

		// Assert
		Assert.Equal(64, StructuredDiffOptions.DEFAULT_MAX_DEPTH);
		Assert.Equal(10_000, StructuredDiffOptions.DEFAULT_MAX_CHANGES);
		Assert.Equal(StructuredDiffOptions.DEFAULT_MAX_DEPTH, options.MaxDepth);
		Assert.Equal(StructuredDiffOptions.DEFAULT_MAX_CHANGES, options.MaxChanges);
		Assert.Equal(StructuredListMode.Positional, options.ListMode);
		Assert.Null(options.ExcludeKeys);
		Assert.Null(options.ExcludePaths);
		Assert.Null(options.KeyPaths);
	}

	#endregion

	#region Independence and redaction

	/// <summary>
	/// Verifies that the values of the result are clones: changing the inputs afterwards does not change the result, the inputs are not changed by the call, and a value can be added to another tree.
	/// </summary>
	[Fact]
	public void Compare_ReturnsClonesAndLeavesTheInputsAlone()
	{
		// Arrange
		JsonNode oldDocument = Parse("{\"a\":{\"x\":1},\"b\":[1]}")!;
		JsonNode newDocument = Parse("{\"a\":{\"x\":2},\"b\":[1,{\"n\":1}]}")!;
		string oldText = oldDocument.ToJsonString();
		string newText = newDocument.ToJsonString();

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(oldDocument, newDocument);
		string[] before = [.. result.Changes.Select(static change => $"{change.OldValue?.ToJsonString()}|{change.NewValue?.ToJsonString()}")];
		oldDocument["a"]!["x"] = 100;
		newDocument["b"]!.AsArray()[1]!["n"] = 100;
		string[] after = [.. result.Changes.Select(static change => $"{change.OldValue?.ToJsonString()}|{change.NewValue?.ToJsonString()}")];
		JsonArray holder = [result.Changes[0].NewValue];

		// Assert
		Assert.Equal(before, after);
		Assert.Equal("{\"a\":{\"x\":2},\"b\":[1,{\"n\":1}]}", newText);
		Assert.Equal("{\"a\":{\"x\":1},\"b\":[1]}", oldText);
		Assert.Single(holder);
	}

	/// <summary>
	/// Verifies that the text of a change and of a result carries the kind and the pointers but never a value or a row key, so a logged result leaks no secret.
	/// </summary>
	[Fact]
	public void ToString_WithSecretsInValuesAndKeys_PrintsNoValues()
	{
		// Arrange
		StructuredDiffOptions options = Keyed("/users", "/name");
		StructuredDiffResult result = Compare(
			"{\"users\":[{\"name\":\"key-secret-alice\",\"password\":\"old-secret-pw\"}],\"token\":\"old-secret-token\"}",
			"{\"users\":[{\"name\":\"key-secret-alice\",\"password\":\"new-secret-pw\"},{\"name\":\"key-secret-bob\"}],\"token\":\"new-secret-token\"}",
			options);

		// Act
		string text = result.ToString();
		string changes = string.Join('\n', result.Changes.Select(static change => change.ToString()));

		// Assert
		Assert.Equal(3, result.Changes.Count);
		Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", changes, StringComparison.Ordinal);
		Assert.Contains("/users/0/password", changes, StringComparison.Ordinal);
		Assert.Contains("Changed", changes, StringComparison.Ordinal);
		Assert.Contains("AddedCount = 1", text, StringComparison.Ordinal);
	}

	#endregion
}
