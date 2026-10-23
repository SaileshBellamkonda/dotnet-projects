// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Edge-case tests for <see cref="StructuredDiff"/> and <see cref="StructuredSnapshot"/>: values the JSON text model does not produce, numbers and keys at their limits, truncation in every list mode and the number parser.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredDiffEdgeTests
{
	private static JsonNode? Parse(string json) => JsonNode.Parse(json);

	private static StructuredDiffOptions Keyed(string listGlob, params IReadOnlyList<string> keyPointers) =>
		new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [listGlob] = keyPointers } };

	#region Values built in code

	/// <summary>
	/// Verifies that a number that JSON cannot write (not a number) is refused with an <see cref="ArgumentException"/> instead of being compared by some other rule.
	/// </summary>
	[Fact]
	public void Compare_WithANumberThatJsonCannotWrite_ThrowsArgumentException()
	{
		// Arrange
		JsonNode? nan = JsonValue.Create(double.NaN);

		// Act & Assert
		Assert.ThrowsAny<ArgumentException>(() => StructuredDiff.Compare(nan, JsonValue.Create(1)));
		Assert.ThrowsAny<ArgumentException>(() => StructuredSnapshot.Create(nan));
	}

	/// <summary>
	/// Verifies that a string value that is not held as a string (a <see cref="Guid"/>) compares and hashes as the string it writes.
	/// </summary>
	[Fact]
	public void Compare_WithAStringHeldAsAnotherType_ComparesTheWrittenString()
	{
		// Arrange
		Guid id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

		// Act
		StructuredDiffResult equal = StructuredDiff.Compare(JsonValue.Create(id), JsonValue.Create(id.ToString()));
		StructuredDiffResult different = StructuredDiff.Compare(JsonValue.Create(id), JsonValue.Create("other"));

		// Assert
		Assert.True(equal.AreEqual);
		Assert.Equal(1, different.ChangedCount);
		Assert.Equal("\"0f8fad5b-d9cb-469f-a165-70867728950e\"", StructuredSnapshot.Create(JsonValue.Create(id)).CanonicalJson);
	}

	/// <summary>
	/// Verifies that a number held as a CLR type compares by value with the same number parsed from text.
	/// </summary>
	[Fact]
	public void Compare_WithNumbersHeldAsClrTypes_ComparesByValue()
	{
		// Arrange
		JsonArray values = [JsonValue.Create(1.5), JsonValue.Create(10L), JsonValue.Create(2.50m), JsonValue.Create(ulong.MaxValue)];

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(values, Parse("[1.50,1e1,2.5,18446744073709551615]"));

		// Assert
		Assert.True(result.AreEqual);
	}

	/// <summary>
	/// Verifies that a document nested deeper than the canonical form can hold is refused with an <see cref="InvalidOperationException"/> (by the snapshot, and by a comparison of a subtree beyond the depth bound).
	/// </summary>
	[Fact]
	public void Compare_WithADocumentNestedBeyondTheCanonicalDepth_ThrowsInvalidOperationException()
	{
		// Arrange
		JsonNode? deepOld = JsonValue.Create(1);
		JsonNode? deepNew = JsonValue.Create(1);
		for (int level = 0; level < 1100; level++)
		{
			deepOld = new JsonArray { deepOld };
			deepNew = new JsonArray { deepNew };
		}

		// Act & Assert
		Assert.Throws<InvalidOperationException>(() => StructuredSnapshot.Create(deepOld));
		Assert.Throws<InvalidOperationException>(() => StructuredDiff.Compare(deepOld, deepNew));
	}

	#endregion

	#region Numbers

	/// <summary>
	/// Verifies that numbers with a signed exponent or an exponent too long for a machine integer still compare by value.
	/// </summary>
	[Theory]
	[InlineData("1E+2", "100", true)]
	[InlineData("1e-0", "1", true)]
	[InlineData("1e00002", "100", true)]
	[InlineData("1e1234567890123456789", "10e1234567890123456788", true)]
	[InlineData("1e1234567890123456789", "1e1234567890123456788", false)]
	[InlineData("1e-1234567890123456789", "1e-1234567890123456788", false)]
	public void Compare_WithLongOrSignedExponents_ComparesByValue(string oldLiteral, string newLiteral, bool equal)
	{
		// Arrange & Act
		StructuredDiffResult result = StructuredDiff.Compare(Parse($"[{oldLiteral}]"), Parse($"[{newLiteral}]"));

		// Assert
		Assert.Equal(equal, result.AreEqual);
	}

	/// <summary>
	/// Verifies that text that is not a JSON number is refused by the number parser.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("abc")]
	[InlineData("1.")]
	[InlineData(".5")]
	[InlineData("1e")]
	[InlineData("1e+")]
	[InlineData("-")]
	[InlineData("1x2")]
	[InlineData("1e2.5")]
	public void Normalize_WithTextThatIsNotANumber_ThrowsArgumentException(string literal)
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentException>(() => NumberCanonicalizer.Normalize(literal));
	}

	/// <summary>
	/// Verifies the parts of a normalized number: sign, significant digits and power of ten, with zero as no digits.
	/// </summary>
	[Fact]
	public void Normalize_WithNumbers_ReturnsSignDigitsAndExponent()
	{
		// Arrange & Act
		NumberKey negative = NumberCanonicalizer.Normalize("-120.50e-3");
		NumberKey zero = NumberCanonicalizer.Normalize("-0.00e9");

		// Assert
		Assert.True(negative.IsNegative);
		Assert.Equal("1205", negative.Digits);
		Assert.Equal(-4, (int)negative.Exponent);
		Assert.False(zero.IsNegative);
		Assert.Equal(string.Empty, zero.Digits);
		Assert.Equal("0", NumberCanonicalizer.ToCanonicalText(zero));
	}

	#endregion

	#region Keys

	/// <summary>
	/// Verifies that a key pointer can address an element of a row that is a list, by a canonical index, and that an index with a leading zero or out of range is no key.
	/// </summary>
	[Fact]
	public void Compare_WithRowsThatAreListsAndAnIndexKey_PairsByTheElement()
	{
		// Arrange
		StructuredDiffOptions byFirst = Keyed(string.Empty, "/0");
		StructuredDiffOptions leadingZero = Keyed(string.Empty, "/00");
		StructuredDiffOptions outOfRange = Keyed(string.Empty, "/7");

		// Act
		StructuredDiffResult paired = StructuredDiff.Compare(Parse("[[\"a\",1],[\"b\",2]]"), Parse("[[\"b\",2],[\"a\",5]]"), byFirst);
		StructuredDiffResult noLeadingZero = StructuredDiff.Compare(Parse("[[\"a\",1],[\"b\",2]]"), Parse("[[\"b\",2],[\"a\",5]]"), leadingZero);
		StructuredDiffResult noElement = StructuredDiff.Compare(Parse("[[\"a\",1]]"), Parse("[[\"a\",2]]"), outOfRange);

		// Assert
		StructuredChange change = Assert.Single(paired.Changes);
		Assert.Equal("/0/1", change.OldPath);
		Assert.Equal("/1/1", change.NewPath);
		Assert.Equal("/0=\"a\"", change.RowKey);
		Assert.Equal(4, noLeadingZero.ChangedCount);
		Assert.Equal(1, noElement.ChangedCount);
		Assert.All(noElement.Changes, static change => Assert.Null(change.RowKey));
	}

	/// <summary>
	/// Verifies that a key pointer reaches through nested objects, that the member is looked up ordinal (also in a case-insensitive object), and that an object that is a scalar's parent in the way ends the search.
	/// </summary>
	[Fact]
	public void Compare_WithNestedAndCaseInsensitiveKeys_LooksMembersUpOrdinal()
	{
		// Arrange
		StructuredDiffOptions nested = Keyed(string.Empty, "/addr/ip");
		JsonNodeOptions insensitive = new() { PropertyNameCaseInsensitive = true };

		// Act
		StructuredDiffResult byNested = StructuredDiff.Compare(Parse("[{\"addr\":{\"ip\":\"10.0.0.1\"},\"v\":1}]"), Parse("[{\"v\":2,\"addr\":{\"ip\":\"10.0.0.1\"}}]"), nested);
		StructuredDiffResult caseDiffers = StructuredDiff.Compare(
			JsonNode.Parse("[{\"ID\":1,\"v\":1}]", insensitive),
			JsonNode.Parse("[{\"ID\":1,\"v\":2}]", insensitive),
			Keyed(string.Empty, "/id"));
		StructuredDiffResult blocked = StructuredDiff.Compare(Parse("[{\"addr\":5,\"v\":1}]"), Parse("[{\"addr\":5,\"v\":2}]"), nested);

		// Assert
		Assert.Equal("/addr/ip=\"10.0.0.1\"", Assert.Single(byNested.Changes).RowKey);
		Assert.Null(Assert.Single(caseDiffers.Changes).RowKey);
		Assert.Null(Assert.Single(blocked.Changes).RowKey);
	}

	/// <summary>
	/// Verifies that the row key shows a string key with its quote, backslash and control characters escaped, and a Boolean or number key as its canonical text.
	/// </summary>
	[Fact]
	public void Compare_WithAwkwardKeyValues_EscapesThemInTheRowKey()
	{
		// Arrange
		string awkward = "a\"b\\c" + (char)1;
		JsonArray oldRows = [new JsonObject { ["id"] = awkward, ["v"] = 1 }, new JsonObject { ["id"] = true, ["v"] = 1 }, new JsonObject { ["id"] = 2.50, ["v"] = 1 }];
		JsonArray newRows = [new JsonObject { ["id"] = awkward, ["v"] = 2 }, new JsonObject { ["id"] = true, ["v"] = 2 }, new JsonObject { ["id"] = 2.5, ["v"] = 2 }];

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(oldRows, newRows, Keyed(string.Empty, "/id"));

		// Assert
		Assert.Equal(["/id=\"a\\\"b\\\\c\\u0001\"", "/id=true", "/id=2.5"], result.Changes.Select(static change => change.RowKey));
	}

	/// <summary>
	/// Verifies that a removed row without a usable key, inside a table of keyed rows, is reported without a row key of its own.
	/// </summary>
	[Fact]
	public void Compare_WithARemovedUnkeyedRow_HasNoRowKey()
	{
		// Arrange & Act
		StructuredDiffResult result = StructuredDiff.Compare(Parse("[{\"id\":1},{\"x\":1},{\"y\":2}]"), Parse("[{\"id\":1},{\"x\":1}]"), Keyed(string.Empty, "/id"));

		// Assert
		StructuredChange change = Assert.Single(result.Changes);
		Assert.Equal(StructuredChangeKind.Removed, change.Kind);
		Assert.Equal("/2", change.OldPath);
		Assert.Null(change.RowKey);
	}

	/// <summary>
	/// Verifies that the row key of an enclosing keyed row is kept for the changes of a nested unkeyed list, and that the innermost keyed row wins.
	/// </summary>
	[Fact]
	public void Compare_WithNestedKeyedLists_NamesTheInnermostKeyedRow()
	{
		// Arrange
		StructuredDiffOptions options = new()
		{
			KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/name"], ["/*/ports"] = ["/n"] },
		};

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(
			Parse("[{\"name\":\"r1\",\"ports\":[{\"n\":1,\"up\":true}],\"tags\":[1]}]"),
			Parse("[{\"name\":\"r1\",\"ports\":[{\"n\":1,\"up\":false}],\"tags\":[2]}]"),
			options);

		// Assert
		Assert.Equal(["/n=1", "/name=\"r1\""], result.Changes.Select(static change => change.RowKey));
	}

	#endregion

	#region Truncation

	/// <summary>
	/// Verifies that the change limit stops the walk in every kind of list and in objects, with the flag set and exactly that many changes.
	/// </summary>
	[Theory]
	[InlineData("positional", "[1,2,3,4]", "[5,6,7,8]")]
	[InlineData("positional", "[1,2,3,4]", "[1]")]
	[InlineData("positional", "[1,2,3,4,5]", "[1]")]
	[InlineData("positional", "[1]", "[1,2,3,4,5]")]
	[InlineData("positional", "{\"a\":1,\"b\":2,\"c\":3,\"d\":4}", "{\"a\":5,\"b\":6,\"c\":7,\"d\":8}")]
	[InlineData("positional", "{\"a\":1,\"b\":2,\"c\":3,\"d\":4}", "{}")]
	[InlineData("unordered", "[1,2,3]", "[4,5,6]")]
	[InlineData("unordered", "[1,2,3,4,5]", "[]")]
	[InlineData("keyed", "[{\"id\":1},{\"id\":2},{\"id\":3}]", "[{\"id\":5},{\"id\":6},{\"id\":7}]")]
	[InlineData("keyed", "[{\"id\":1,\"v\":1},{\"id\":2,\"v\":1},{\"id\":3,\"v\":1},{\"id\":4,\"v\":1}]", "[{\"id\":1,\"v\":2},{\"id\":2,\"v\":2},{\"id\":3,\"v\":2},{\"id\":4,\"v\":2}]")]
	[InlineData("positional", "[1]", "[1,2,3,4]")]
	[InlineData("unordered", "[1,2,3,4]", "[5,6,7,8]")]
	[InlineData("keyed", "[{\"id\":1},{\"id\":2},{\"id\":3},{\"id\":4}]", "[{\"id\":5},{\"id\":6},{\"id\":7},{\"id\":8}]")]
	[InlineData("keyed", "[{\"id\":1,\"v\":1},{\"id\":2,\"v\":1},{\"id\":3,\"v\":1}]", "[{\"id\":1,\"v\":2},{\"id\":2,\"v\":2},{\"id\":3,\"v\":2}]")]
	[InlineData("keyed", "[{\"x\":1},{\"x\":2},{\"x\":3}]", "[{\"x\":4},{\"x\":5},{\"x\":6}]")]
	[InlineData("keyed", "[{\"id\":1},{\"id\":2},{\"id\":3}]", "[]")]
	[InlineData("positional", "{\"a\":1,\"b\":2,\"c\":3}", "{\"a\":4,\"b\":5,\"c\":6}")]
	[InlineData("positional", "{\"a\":1,\"b\":2,\"c\":3}", "{}")]
	[InlineData("positional", "{\"a\":1,\"b\":2,\"c\":3}", "{\"d\":1,\"e\":2,\"f\":3}")]
	public void Compare_WithMoreChangesThanTheLimit_StopsInEveryMode(string mode, string oldJson, string newJson)
	{
		// Arrange
		StructuredDiffOptions options = mode switch
		{
			"unordered" => new StructuredDiffOptions { ListMode = StructuredListMode.Unordered, MaxChanges = 2 },
			"keyed" => new StructuredDiffOptions { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] }, MaxChanges = 2 },
			_ => new StructuredDiffOptions { MaxChanges = 2 },
		};

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(Parse(oldJson), Parse(newJson), options);

		// Assert
		Assert.True(result.IsTruncated);
		Assert.False(result.AreEqual);
		Assert.Equal(2, result.Changes.Count);
		Assert.Equal(2, result.AddedCount + result.RemovedCount + result.ChangedCount);
	}

	#endregion

	#region Pointers and globs

	/// <summary>
	/// Verifies that a glob with an escaped slash or tilde in the middle of a longer path matches, and that a trailing double star after a literal matches the member and everything below it.
	/// </summary>
	[Fact]
	public void Compare_WithGlobsOverSeveralLevels_MatchesTheWholePointer()
	{
		// Arrange
		StructuredDiffOptions options = new() { ExcludePaths = ["/x~1y/*/z~0", "/m/**"] };

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(
			Parse("{\"x/y\":{\"k\":{\"z~\":1,\"keep\":1}},\"m\":{\"a\":{\"b\":1}},\"n\":1}"),
			Parse("{\"x/y\":{\"k\":{\"z~\":2,\"keep\":1}},\"m\":7,\"n\":1}"),
			options);

		// Assert
		Assert.True(result.AreEqual);
	}

	/// <summary>
	/// Verifies the pointer helper: escaping, unescaping and parsing, including the refusals.
	/// </summary>
	[Fact]
	public void JsonPointers_WithTokens_EscapeUnescapeAndParse()
	{
		// Arrange & Act
		string escaped = JsonPointers.Escape("a~b/c");
		bool unescaped = JsonPointers.TryUnescape("a~0b~1c", out string value);
		bool parsed = JsonPointers.TryParse("/a~1b/0/", out string[] tokens);

		// Assert
		Assert.Equal("a~0b~1c", escaped);
		Assert.True(unescaped);
		Assert.Equal("a~b/c", value);
		Assert.True(parsed);
		Assert.Equal(["a/b", "0", string.Empty], tokens);
		Assert.False(JsonPointers.TryParse("no-slash", out _));
		Assert.False(JsonPointers.TryParse("/bad~", out _));
		Assert.False(JsonPointers.TryUnescape("~2", out _));
		Assert.True(JsonPointers.TryParse(string.Empty, out string[] none));
		Assert.Empty(none);
	}

	#endregion

	/// <summary>
	/// Verifies that a number that JSON cannot write is refused even when it is compared with itself: the shortcut for two numbers written with the same literal does not apply to a number that has no literal.
	/// </summary>
	[Fact]
	public void Compare_WithTheSameNumberThatJsonCannotWrite_ThrowsArgumentException()
	{
		// Arrange
		JsonNode? nan = JsonValue.Create(double.NaN);
		JsonNode? infinity = JsonValue.Create(double.PositiveInfinity);

		// Act & Assert
		Assert.ThrowsAny<ArgumentException>(() => StructuredDiff.Compare(nan, nan));
		Assert.ThrowsAny<ArgumentException>(() => StructuredDiff.Compare(infinity, JsonValue.Create(double.PositiveInfinity)));
	}
}
