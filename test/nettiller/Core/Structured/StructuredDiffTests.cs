// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Unit tests for <see cref="StructuredDiff"/>: objects, scalars and numbers, lists in every mode, keyed rows, exclusions, bounds, option validation and redaction.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class StructuredDiffTests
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
