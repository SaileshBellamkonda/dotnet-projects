// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Unit tests for the RFC 6902 form of a <see cref="StructuredDiffResult"/>: the operations, their order, the paths, and the documented limits for moved rows.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredDiffPatchTests
{
	private static JsonNode? Parse(string json) => JsonNode.Parse(json);

	private static JsonArray Patch(string oldJson, string newJson, StructuredDiffOptions? options = null) =>
		StructuredDiff.Compare(Parse(oldJson), Parse(newJson), options).ToJsonPatch();

	#region Operations

	/// <summary>
	/// Verifies that an equal pair gives an empty patch.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithEqualDocuments_ReturnsAnEmptyArray()
	{
		// Arrange & Act
		JsonArray patch = Patch("{\"a\":[1]}", "{\"a\":[1]}");

		// Assert
		Assert.Empty(patch);
	}

	/// <summary>
	/// Verifies the three operations on object members, with the value only where RFC 6902 has one.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithAddedRemovedAndChangedMembers_ReturnsAddRemoveAndReplace()
	{
		// Arrange & Act
		JsonArray patch = Patch("{\"keep\":1,\"gone\":\"x\",\"v\":{\"n\":1}}", "{\"keep\":1,\"v\":{\"n\":2},\"new\":[true,null]}");

		// Assert
		Assert.Equal(
			"[{\"op\":\"replace\",\"path\":\"/v/n\",\"value\":2},{\"op\":\"add\",\"path\":\"/new\",\"value\":[true,null]},{\"op\":\"remove\",\"path\":\"/gone\"}]",
			patch.ToJsonString());
	}

	/// <summary>
	/// Verifies that a change of the whole document replaces the root, with the empty pointer, and that the JSON null is a value.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithAChangedRootOrANullValue_ReturnsReplaceWithTheValue()
	{
		// Arrange & Act
		JsonArray root = Patch("[1]", "{\"a\":1}");
		JsonArray nulled = Patch("{\"a\":1}", "{\"a\":null}");

		// Assert
		Assert.Equal("[{\"op\":\"replace\",\"path\":\"\",\"value\":{\"a\":1}}]", root.ToJsonString());
		Assert.Equal("[{\"op\":\"replace\",\"path\":\"/a\",\"value\":null}]", nulled.ToJsonString());
	}

	/// <summary>
	/// Verifies that the paths escape the tilde and the slash of member names.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithAwkwardMemberNames_EscapesThePaths()
	{
		// Arrange & Act
		JsonArray patch = Patch("{\"a/b\":{\"~\":1}}", "{\"a/b\":{\"~\":2}}");

		// Assert
		Assert.Equal("[{\"op\":\"replace\",\"path\":\"/a~1b/~0\",\"value\":2}]", patch.ToJsonString());
	}

	/// <summary>
	/// Verifies that the removals of a list come last in descending order and its additions after them in ascending order, so every path stays valid while the patch is applied.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithPositionalListSurplus_RemovesFromTheEndAndAddsInOrder()
	{
		// Arrange & Act
		JsonArray removing = Patch("[1,2,3,4]", "[9,2]");
		JsonArray adding = Patch("[1]", "[1,2,3]");

		// Assert
		Assert.Equal(
			"[{\"op\":\"replace\",\"path\":\"/0\",\"value\":9},{\"op\":\"remove\",\"path\":\"/3\"},{\"op\":\"remove\",\"path\":\"/2\"}]",
			removing.ToJsonString());
		Assert.Equal(
			"[{\"op\":\"add\",\"path\":\"/1\",\"value\":2},{\"op\":\"add\",\"path\":\"/2\",\"value\":3}]",
			adding.ToJsonString());
	}

	/// <summary>
	/// Verifies that the changes inside the elements of a list come before the additions and removals of that list, at the indexes of the old list.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithChangesInsideListElements_PutsThemBeforeTheListOperations()
	{
		// Arrange
		StructuredDiffOptions options = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };

		// Act
		JsonArray patch = Patch("[{\"id\":1,\"v\":1},{\"id\":2,\"v\":1},{\"id\":3,\"v\":1}]", "[{\"id\":4},{\"id\":3,\"v\":2},{\"id\":1,\"v\":1}]", options);

		// Assert
		Assert.Equal(
			"[{\"op\":\"replace\",\"path\":\"/2/v\",\"value\":2},{\"op\":\"remove\",\"path\":\"/1\"},{\"op\":\"add\",\"path\":\"/-\",\"value\":{\"id\":4}}]",
			patch.ToJsonString());
	}

	/// <summary>
	/// Verifies that every call returns a new array of new nodes, so a caller can use or change one without touching the result or another call.
	/// </summary>
	[Fact]
	public void ToJsonPatch_CalledTwice_ReturnsIndependentNodes()
	{
		// Arrange
		StructuredDiffResult result = StructuredDiff.Compare(Parse("{}"), Parse("{\"a\":{\"n\":1}}"));

		// Act
		JsonArray first = result.ToJsonPatch();
		first[0]!["value"]!["n"] = 99;
		JsonArray second = result.ToJsonPatch();

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal("[{\"op\":\"add\",\"path\":\"/a\",\"value\":{\"n\":1}}]", second.ToJsonString());
		Assert.Equal(1, result.Changes[0].NewValue!["n"]!.GetValue<int>());
	}

	/// <summary>
	/// Verifies that a truncated result refuses to produce a patch, since an incomplete patch applied silently would be a trap.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithATruncatedResult_ThrowsInvalidOperationException()
	{
		// Arrange
		StructuredDiffResult result = StructuredDiff.Compare(Parse("[1,2,3]"), Parse("[0,0,0]"), new StructuredDiffOptions { MaxChanges = 2 });

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => result.ToJsonPatch());

		// Assert
		Assert.True(result.IsTruncated);
		Assert.Contains("truncated", exception.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Round trips and limits

	/// <summary>
	/// Verifies that applying the patch to the old document gives the new one for positional lists, nested documents and type changes.
	/// </summary>
	[Theory]
	[InlineData("{\"a\":[1,2,3],\"b\":{\"c\":[{\"d\":1},{\"d\":2}]}}", "{\"a\":[1],\"b\":{\"c\":[{\"d\":1},{\"d\":3},{\"e\":[]}]}}")]
	[InlineData("[[1,2],[3]]", "[[1],[3,4,5],[6]]")]
	[InlineData("{\"x\":[1,2]}", "{\"x\":{\"y\":1}}")]
	[InlineData("{\"x\":null}", "{}")]
	[InlineData("5", "[5]")]
	public void ToJsonPatch_AppliedToTheOldDocument_GivesTheNewDocument(string oldJson, string newJson)
	{
		// Arrange
		JsonArray patch = Patch(oldJson, newJson);

		// Act
		JsonNode? applied = StructuredTestTrees.ApplyPatch(Parse(oldJson), patch);

		// Assert
		Assert.True(StructuredTestTrees.TreeEquals(Parse(newJson), applied), $"{applied?.ToJsonString()} != {newJson}");
	}

	/// <summary>
	/// Verifies that a patch applies to the old document after the exclusions, which is the document the comparison saw.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithExclusions_AppliesToTheOldDocumentAfterTheExclusions()
	{
		// Arrange
		StructuredDiffOptions options = new() { ExcludeKeys = ["uptime"] };
		JsonNode? oldDocument = Parse("{\"uptime\":1,\"a\":[1,2],\"b\":{\"uptime\":5,\"c\":1}}");
		JsonNode? newDocument = Parse("{\"uptime\":9,\"a\":[1],\"b\":{\"c\":2,\"uptime\":7}}");
		JsonArray patch = StructuredDiff.Compare(oldDocument, newDocument, options).ToJsonPatch();

		// Act
		JsonNode? applied = StructuredTestTrees.ApplyPatch(StructuredTestTrees.Prune(oldDocument, ["uptime"], []), patch);

		// Assert
		Assert.True(StructuredTestTrees.TreeEquals(StructuredTestTrees.Prune(newDocument, ["uptime"], []), applied), applied?.ToJsonString());
	}

	/// <summary>
	/// Verifies that the rows of a keyed list are added at their index in the new list and removed, when the rows that matched keep their order, so that the patched list is the new list, row for row.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithKeyedRows_AddsRowsAtTheirIndexAndRemovesRows()
	{
		// Arrange
		StructuredDiffOptions options = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };
		JsonNode? oldDocument = Parse("[{\"id\":1},{\"id\":2,\"v\":1},{\"id\":3}]");
		JsonNode? newDocument = Parse("[{\"id\":0},{\"id\":2,\"v\":2},{\"id\":3},{\"id\":4}]");
		StructuredDiffResult result = StructuredDiff.Compare(oldDocument, newDocument, options);

		// Act
		JsonNode? applied = StructuredTestTrees.ApplyPatch(oldDocument, result.ToJsonPatch());

		// Assert
		Assert.True(StructuredDiff.Compare(applied, newDocument, options).AreEqual, applied?.ToJsonString());
		Assert.Equal("[{\"id\":0},{\"id\":2,\"v\":2},{\"id\":3},{\"id\":4}]", applied!.ToJsonString());
	}

	/// <summary>
	/// Verifies that a row or element that is inserted between others, while none of the others moves, is added at its index in the new list.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithARowInsertedBetweenKeyedRows_AddsItAtItsIndex()
	{
		// Arrange
		StructuredDiffOptions keyed = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };
		StructuredDiffOptions unordered = new() { ListMode = StructuredListMode.Unordered };

		// Act
		JsonArray rows = Patch("[{\"id\":\"A\"},{\"id\":\"C\"}]", "[{\"id\":\"A\"},{\"id\":\"B\"},{\"id\":\"C\"}]", keyed);
		JsonArray elements = Patch("[1,3]", "[1,2,3]", unordered);

		// Assert
		Assert.Equal("[{\"op\":\"add\",\"path\":\"/1\",\"value\":{\"id\":\"B\"}}]", rows.ToJsonString());
		Assert.Equal("[{\"op\":\"add\",\"path\":\"/1\",\"value\":2}]", elements.ToJsonString());
	}

	/// <summary>
	/// Verifies that, while the rows or elements that matched keep their order, the patch gives the new list row for row and element for element: inserts, removals, changes inside rows, unkeyed rows, duplicates.
	/// </summary>
	/// <param name="oldJson">The old document.</param>
	/// <param name="newJson">The new document.</param>
	/// <param name="mode">0 for a list keyed by <c>/id</c>, 1 for an unordered list.</param>
	[Theory]
	[InlineData("[{\"id\":1,\"v\":1},{\"id\":2},{\"id\":3}]", "[{\"id\":0},{\"id\":1,\"v\":2},{\"id\":3},{\"id\":4}]", 0)]
	[InlineData("[{\"id\":1},{\"x\":1}]", "[{\"id\":1},{\"x\":2},{\"id\":2}]", 0)]
	[InlineData("[{\"id\":1},{\"id\":1,\"v\":1}]", "[{\"id\":9},{\"id\":1},{\"id\":1,\"v\":2},{\"id\":1,\"v\":3}]", 0)]
	[InlineData("{\"l\":[{\"id\":\"A\"},{\"id\":\"C\"}],\"m\":[1]}", "{\"l\":[{\"id\":\"B\"},{\"id\":\"A\"},{\"id\":\"C\"},{\"id\":\"D\"}],\"m\":[1]}", 0)]
	[InlineData("[1,3,5]", "[0,1,2,3,4,5,6]", 1)]
	[InlineData("[2,2]", "[2,2,2]", 1)]
	[InlineData("[\"a\",\"b\",\"c\"]", "[\"a\",\"z\",\"c\"]", 1)]
	[InlineData("[[1],[2]]", "[[0],[1],[2]]", 1)]
	public void ToJsonPatch_WithKeptOrderOfMatchedRows_GivesTheNewListRowForRow(string oldJson, string newJson, int mode)
	{
		// Arrange
		StructuredDiffOptions options = mode == 0
			? new StructuredDiffOptions { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/**"] = ["/id"] } }
			: new StructuredDiffOptions { ListMode = StructuredListMode.Unordered };
		JsonNode? oldDocument = Parse(oldJson);
		JsonNode? newDocument = Parse(newJson);
		JsonArray patch = StructuredDiff.Compare(oldDocument, newDocument, options).ToJsonPatch();

		// Act
		JsonNode? applied = StructuredTestTrees.ApplyPatch(oldDocument, patch);

		// Assert
		Assert.True(StructuredTestTrees.TreeEquals(newDocument, applied), $"{applied?.ToJsonString()} != {newJson}");
	}

	/// <summary>
	/// Verifies the documented limit for moved rows: when the rows that matched changed their relative order, the additions are appended, so the patched list holds the new rows and is equal under the options but not in order.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithMovedKeyedRowsAndAnAddition_AppendsTheAddition()
	{
		// Arrange
		StructuredDiffOptions options = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };
		JsonNode? oldDocument = Parse("[{\"id\":\"A\"},{\"id\":\"B\"}]");
		JsonNode? newDocument = Parse("[{\"id\":\"B\"},{\"id\":\"C\"},{\"id\":\"A\"}]");
		StructuredDiffResult result = StructuredDiff.Compare(oldDocument, newDocument, options);

		// Act
		JsonArray patch = result.ToJsonPatch();
		JsonNode? applied = StructuredTestTrees.ApplyPatch(oldDocument, patch);

		// Assert
		Assert.Equal("[{\"op\":\"add\",\"path\":\"/-\",\"value\":{\"id\":\"C\"}}]", patch.ToJsonString());
		Assert.Equal("[{\"id\":\"A\"},{\"id\":\"B\"},{\"id\":\"C\"}]", applied!.ToJsonString());
		Assert.True(StructuredDiff.Compare(applied, newDocument, options).AreEqual);
	}

	/// <summary>
	/// Verifies the documented limit: the patch has no move operation, so rows that only changed their order give an empty patch, and a patched list keeps the old order of the rows that matched.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithOnlyMovedRows_IsEmptyAndKeepsTheOldOrder()
	{
		// Arrange
		StructuredDiffOptions options = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };
		JsonNode? oldDocument = Parse("[{\"id\":1},{\"id\":2}]");
		JsonNode? newDocument = Parse("[{\"id\":2},{\"id\":1}]");
		StructuredDiffResult result = StructuredDiff.Compare(oldDocument, newDocument, options);

		// Act
		JsonNode? applied = StructuredTestTrees.ApplyPatch(oldDocument, result.ToJsonPatch());

		// Assert
		Assert.True(result.AreEqual);
		Assert.Empty(result.ToJsonPatch());
		Assert.Equal("[{\"id\":1},{\"id\":2}]", applied!.ToJsonString());
		Assert.True(StructuredDiff.Compare(applied, newDocument, options).AreEqual);
	}

	/// <summary>
	/// Verifies that the leftovers of an unordered list are removed and added so that the patched list is equal to the new one under the same options.
	/// </summary>
	[Fact]
	public void ToJsonPatch_WithUnorderedLists_GivesAListEqualUnderTheSameOptions()
	{
		// Arrange
		StructuredDiffOptions options = new() { ListMode = StructuredListMode.Unordered };
		JsonNode? oldDocument = Parse("{\"l\":[3,1,2,2,\"x\"]}");
		JsonNode? newDocument = Parse("{\"l\":[2,\"y\",1,2,5]}");
		StructuredDiffResult result = StructuredDiff.Compare(oldDocument, newDocument, options);

		// Act
		JsonNode? applied = StructuredTestTrees.ApplyPatch(oldDocument, result.ToJsonPatch());

		// Assert
		Assert.True(StructuredDiff.Compare(applied, newDocument, options).AreEqual, applied?.ToJsonString());
	}

	#endregion
}
