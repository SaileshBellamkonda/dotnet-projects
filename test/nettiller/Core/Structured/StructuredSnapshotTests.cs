// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Unit tests for <see cref="StructuredSnapshot"/>: the canonical form (pinned by golden vectors that were hashed with an independent tool), the version, the keyed hash and what the text reveals.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredSnapshotTests
{
	private const string GOLDEN_INPUT = "{\"b\":[3,1.50,\"é<&>\"],\"a\":{\"z\":true,\"y\":null,\"x\":-0.0},\"id\":12345678901234567890,\"\":\"empty\"}";

	// Canonical form version 1 of GOLDEN_INPUT, written by hand from the rules of the form. The default JSON encoder writes every non-ASCII and HTML-sensitive character as an upper-case \uXXXX escape.
	private const string GOLDEN_CANONICAL = "{\"\":\"empty\",\"a\":{\"x\":0,\"y\":null,\"z\":true},\"b\":[3,1.5,\"\\u00E9\\u003C\\u0026\\u003E\"],\"id\":12345678901234567890}";

	// SHA-256 of the 107 ASCII bytes of GOLDEN_CANONICAL, computed with Python hashlib (not with the code under test).
	private const string GOLDEN_SHA256 = "5AD4F789EBB3E4AF3C3A9B138172C3E94BD40534EEFEAB31036CF8729E28E6E3";

	// HMAC-SHA256 of the same bytes under the key of _key, computed with Python hmac.
	private const string GOLDEN_HMAC = "3674C0ED6A54CD49070CA73E0868770267365CEA0423182DC6E2CE6C5C4FFDF8";

	private static readonly byte[] _key = Encoding.ASCII.GetBytes("0123456789abcdef0123456789abcdef");

	private static JsonNode? Parse(string json) => JsonNode.Parse(json);

	#region Canonical form

	/// <summary>
	/// Verifies that the version of the canonical form is 1, is the current version and is stored beside the hash.
	/// </summary>
	[Fact]
	public void Create_Always_RecordsVersionOne()
	{
		// Arrange & Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(Parse("{}"));

		// Assert
		Assert.Equal(1, StructuredSnapshot.CURRENT_VERSION);
		Assert.Equal(1, snapshot.Version);
		Assert.False(snapshot.IsKeyedHash);
	}

	/// <summary>
	/// Verifies the golden snapshot: the canonical text (members sorted, no whitespace, numbers from their value, escapes of the default encoder) and its SHA-256, which were computed outside the code under test.
	/// </summary>
	[Fact]
	public void Create_WithTheGoldenDocument_ReturnsThePinnedCanonicalFormAndHash()
	{
		// Arrange & Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(Parse(GOLDEN_INPUT));

		// Assert
		Assert.Equal(GOLDEN_CANONICAL, snapshot.CanonicalJson);
		Assert.Equal(GOLDEN_SHA256, snapshot.Sha256);
		Assert.Equal(StructuredSnapshot.CURRENT_VERSION, snapshot.Version);
	}

	/// <summary>
	/// Verifies the golden escapes of strings: quote, backslash, control characters, the characters the default encoder escapes, and a character outside the basic plane as a surrogate pair; the slash is not escaped.
	/// </summary>
	[Fact]
	public void Create_WithStringsThatNeedEscapes_ReturnsThePinnedEscapes()
	{
		// Arrange
		string text = "'+`\"\\\n\t" + (char)1 + char.ConvertFromUtf32(0x1F600) + "/";
		JsonNode document = JsonValue.Create(text);

		// Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(document);

		// Assert
		Assert.Equal("\"\\u0027\\u002B\\u0060\\u0022\\\\\\n\\t\\u0001\\uD83D\\uDE00/\"", snapshot.CanonicalJson);
		Assert.Equal("A92D2E26901869581A63935C5E353824208122F03DAE6098F3E573934C949D76", snapshot.Sha256);
	}

	/// <summary>
	/// Verifies that the JSON null document has the canonical text <c>null</c> and the SHA-256 of those four bytes.
	/// </summary>
	[Fact]
	public void Create_WithANullDocument_ReturnsNull()
	{
		// Arrange & Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(null);

		// Assert
		Assert.Equal("null", snapshot.CanonicalJson);
		Assert.Equal("74234E98AFE7498FB5DAF1F36AC2D78ACC339464F950703B8C019892F982B90B", snapshot.Sha256);
		Assert.Null(snapshot.ToNode());
	}

	/// <summary>
	/// Verifies that equal trees give equal canonical text and equal hashes whatever the order of their object members, at every depth.
	/// </summary>
	[Fact]
	public void Create_WithEqualTreesInAnotherPropertyOrder_ReturnsEqualHashes()
	{
		// Arrange
		JsonNode? first = Parse("{\"a\":{\"x\":1,\"y\":[{\"p\":1,\"q\":2},{\"q\":2,\"p\":1}]},\"b\":\"s\",\"c\":null}");
		JsonNode? second = Parse("{\"c\":null,\"b\":\"s\",\"a\":{\"y\":[{\"q\":2,\"p\":1},{\"p\":1,\"q\":2}],\"x\":1}}");

		// Act
		StructuredSnapshot left = StructuredSnapshot.Create(first);
		StructuredSnapshot right = StructuredSnapshot.Create(second);

		// Assert
		Assert.Equal(left.CanonicalJson, right.CanonicalJson);
		Assert.Equal(left.Sha256, right.Sha256);
		Assert.Equal(left, right);
	}

	/// <summary>
	/// Verifies that trees that differ in a value, a type, a list order or a null member hash differently.
	/// </summary>
	[Theory]
	[InlineData("{\"a\":1}", "{\"a\":2}")]
	[InlineData("{\"a\":1}", "{\"a\":\"1\"}")]
	[InlineData("{\"a\":true}", "{\"a\":\"true\"}")]
	[InlineData("{\"a\":[1,2]}", "{\"a\":[2,1]}")]
	[InlineData("{\"a\":null}", "{}")]
	[InlineData("[]", "{}")]
	[InlineData("{\"a\":{\"b\":1}}", "{\"a.b\":1}")]
	public void Create_WithTreesThatDiffer_ReturnsDifferentHashes(string firstJson, string secondJson)
	{
		// Arrange & Act
		StructuredSnapshot first = StructuredSnapshot.Create(Parse(firstJson));
		StructuredSnapshot second = StructuredSnapshot.Create(Parse(secondJson));

		// Assert
		Assert.NotEqual(first.Sha256, second.Sha256);
		Assert.NotEqual(first.CanonicalJson, second.CanonicalJson);
	}

	/// <summary>
	/// Verifies that a number is written from its value alone, never through a double, and in a form that stays a valid JSON number whatever the exponent.
	/// </summary>
	[Theory]
	[InlineData("0", "0")]
	[InlineData("-0", "0")]
	[InlineData("0.000", "0")]
	[InlineData("1", "1")]
	[InlineData("1.0", "1")]
	[InlineData("1e0", "1")]
	[InlineData("10e-1", "1")]
	[InlineData("0.1e1", "1")]
	[InlineData("-1.50", "-1.5")]
	[InlineData("1E2", "100")]
	[InlineData("1.5e3", "1500")]
	[InlineData("12e-1", "1.2")]
	[InlineData("1234.5678", "1234.5678")]
	[InlineData("0.5", "0.5")]
	[InlineData("5e-1", "0.5")]
	[InlineData("0.00123", "0.00123")]
	[InlineData("0.000001", "0.000001")]
	[InlineData("0.0000001", "1e-7")]
	[InlineData("1.5e-9", "1.5e-9")]
	[InlineData("1e20", "100000000000000000000")]
	[InlineData("1e21", "1e21")]
	[InlineData("15e30", "1.5e31")]
	[InlineData("123456789012345678901234567890", "123456789012345678901234567890")]
	[InlineData("9007199254740993", "9007199254740993")]
	[InlineData("18446744073709551615", "18446744073709551615")]
	[InlineData("1e1000000000", "1e1000000000")]
	[InlineData("-2.5e-1000000000", "-2.5e-1000000000")]
	public void Create_WithANumber_WritesTheCanonicalNumber(string literal, string expected)
	{
		// Arrange & Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(Parse($"[{literal}]"));

		// Assert
		Assert.Equal($"[{expected}]", snapshot.CanonicalJson);
	}

	/// <summary>
	/// Verifies the list handling of the canonical form: positional lists keep their order, unordered lists are sorted by the text of their elements.
	/// </summary>
	[Fact]
	public void Create_WithListModes_OrdersTheElementsAccordingToTheMode()
	{
		// Arrange
		JsonNode? document = Parse("{\"l\":[3,\"b\",{\"z\":1,\"a\":2},1,\"a\"]}");

		// Act
		StructuredSnapshot positional = StructuredSnapshot.Create(document);
		StructuredSnapshot unordered = StructuredSnapshot.Create(document, new StructuredDiffOptions { ListMode = StructuredListMode.Unordered });

		// Assert
		Assert.Equal("{\"l\":[3,\"b\",{\"a\":2,\"z\":1},1,\"a\"]}", positional.CanonicalJson);
		Assert.Equal("{\"l\":[\"a\",\"b\",1,3,{\"a\":2,\"z\":1}]}", unordered.CanonicalJson);
	}

	/// <summary>
	/// Verifies the golden snapshot of a keyed list: the rows with a key come first, sorted by key, and the rows without one follow in document order.
	/// </summary>
	[Fact]
	public void Create_WithKeyedRows_ReturnsThePinnedKeyedForm()
	{
		// Arrange
		StructuredDiffOptions options = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };

		// Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(Parse("[{\"v\":\"unkeyed\"},{\"v\":\"b\",\"id\":2},{\"id\":1,\"v\":\"a\"}]"), options);

		// Assert
		Assert.Equal("[{\"id\":1,\"v\":\"a\"},{\"id\":2,\"v\":\"b\"},{\"v\":\"unkeyed\"}]", snapshot.CanonicalJson);
		Assert.Equal("CBED114193E1311F2C55226D23B8264B2AED122260AE30B742B9C833C9E8156D", snapshot.Sha256);
	}

	/// <summary>
	/// Verifies that rows with the same key keep their document order, so the snapshot of two tables is equal only when their duplicate rows are in the same order.
	/// </summary>
	[Fact]
	public void Create_WithDuplicateKeys_KeepsTheirDocumentOrder()
	{
		// Arrange
		StructuredDiffOptions options = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };

		// Act
		StructuredSnapshot first = StructuredSnapshot.Create(Parse("[{\"id\":1,\"v\":\"a\"},{\"id\":1,\"v\":\"b\"}]"), options);
		StructuredSnapshot second = StructuredSnapshot.Create(Parse("[{\"id\":1,\"v\":\"b\"},{\"id\":1,\"v\":\"a\"}]"), options);

		// Assert
		Assert.Equal("[{\"id\":1,\"v\":\"a\"},{\"id\":1,\"v\":\"b\"}]", first.CanonicalJson);
		Assert.NotEqual(first.Sha256, second.Sha256);
	}

	/// <summary>
	/// Verifies that the exclusions are applied before the form is written, so an excluded member changes nothing, and that the depth and change bounds play no part.
	/// </summary>
	[Fact]
	public void Create_WithExclusions_HashesTheDocumentWithoutTheExcludedMembers()
	{
		// Arrange
		StructuredDiffOptions options = new() { ExcludeKeys = ["uptime"], ExcludePaths = ["/**/clock"], MaxDepth = 1, MaxChanges = 1 };

		// Act
		StructuredSnapshot first = StructuredSnapshot.Create(Parse("{\"uptime\":1,\"a\":{\"clock\":5,\"deep\":{\"x\":[1]}}}"), options);
		StructuredSnapshot second = StructuredSnapshot.Create(Parse("{\"a\":{\"deep\":{\"x\":[1]},\"clock\":9},\"uptime\":2}"), options);

		// Assert
		Assert.Equal(first.Sha256, second.Sha256);
		Assert.Equal("{\"a\":{\"deep\":{\"x\":[1]}}}", first.CanonicalJson);
	}

	/// <summary>
	/// Verifies that the hash is the SHA-256 of the canonical text, by the same function the configuration hash uses.
	/// </summary>
	[Fact]
	public void Create_Always_HashesTheCanonicalTextWithTheConfigurationHash()
	{
		// Arrange & Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(Parse(GOLDEN_INPUT));

		// Assert
		Assert.Equal(ConfigHash.Compute(snapshot.CanonicalJson), snapshot.Sha256);
		Assert.Equal(ConfigHash.HEX_LENGTH, snapshot.Sha256.Length);
	}

	/// <summary>
	/// Verifies that a document nested deeper than the default parse depth still has a snapshot that can be read back.
	/// </summary>
	[Fact]
	public void ToNode_WithADeeplyNestedDocument_ReadsTheCanonicalFormBack()
	{
		// Arrange
		JsonNode? document = JsonValue.Create(1);
		for (int level = 0; level < 200; level++)
		{
			document = new JsonArray { document };
		}

		// Act
		StructuredSnapshot snapshot = StructuredSnapshot.Create(document);
		JsonNode? restored = snapshot.ToNode();

		// Assert
		Assert.True(StructuredDiff.Compare(document, restored).AreEqual);
		Assert.Equal(snapshot.Sha256, StructuredSnapshot.Create(restored).Sha256);
	}

	#endregion

	#region Keyed hash

	/// <summary>
	/// Verifies the golden keyed snapshot: the same canonical text and the HMAC-SHA256 under the key, computed with an independent implementation, flagged as keyed and different from the plain digest.
	/// </summary>
	[Fact]
	public void CreateKeyed_WithTheGoldenDocument_ReturnsThePinnedHmac()
	{
		// Arrange & Act
		StructuredSnapshot keyed = StructuredSnapshot.CreateKeyed(Parse(GOLDEN_INPUT), _key);

		// Assert
		Assert.True(keyed.IsKeyedHash);
		Assert.Equal(GOLDEN_CANONICAL, keyed.CanonicalJson);
		Assert.Equal(GOLDEN_HMAC, keyed.Sha256);
		Assert.NotEqual(GOLDEN_SHA256, keyed.Sha256);
		Assert.Equal(StructuredSnapshot.CURRENT_VERSION, keyed.Version);
		Assert.Equal(ConfigHash.ComputeKeyed(keyed.CanonicalJson, _key), keyed.Sha256);
	}

	/// <summary>
	/// Verifies that a different key gives a different hash, that the same key gives the same one, and that the exclusions apply to a keyed snapshot too.
	/// </summary>
	[Fact]
	public void CreateKeyed_WithAnotherKey_ReturnsAnotherHash()
	{
		// Arrange
		byte[] other = Encoding.ASCII.GetBytes("fedcba9876543210fedcba9876543210");
		StructuredDiffOptions options = new() { ExcludeKeys = ["volatile"] };

		// Act
		StructuredSnapshot first = StructuredSnapshot.CreateKeyed(Parse("{\"a\":1,\"volatile\":1}"), _key, options);
		StructuredSnapshot again = StructuredSnapshot.CreateKeyed(Parse("{\"volatile\":2,\"a\":1}"), _key, options);
		StructuredSnapshot differentKey = StructuredSnapshot.CreateKeyed(Parse("{\"a\":1}"), other, options);

		// Assert
		Assert.Equal(first.Sha256, again.Sha256);
		Assert.NotEqual(first.Sha256, differentKey.Sha256);
		Assert.Equal("{\"a\":1}", first.CanonicalJson);
	}

	/// <summary>
	/// Verifies that a key shorter than <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> is refused with a fixed message that names the parameter and never the key.
	/// </summary>
	[Fact]
	public void CreateKeyed_WithAShortKey_ThrowsArgumentExceptionWithoutTheKey()
	{
		// Arrange
		byte[] shortKey = Encoding.ASCII.GetBytes("topsecret");
		byte[] empty = [];

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => StructuredSnapshot.CreateKeyed(Parse("{}"), shortKey));
		ArgumentException emptyException = Assert.Throws<ArgumentException>(() => StructuredSnapshot.CreateKeyed(Parse("{}"), empty));

		// Assert
		Assert.Equal("key", exception.ParamName);
		Assert.Equal("key", emptyException.ParamName);
		Assert.DoesNotContain("topsecret", exception.Message, StringComparison.Ordinal);
		Assert.Equal(16, ConfigHash.MINIMUM_KEY_LENGTH);
		StructuredSnapshot accepted = StructuredSnapshot.CreateKeyed(Parse("{}"), new byte[ConfigHash.MINIMUM_KEY_LENGTH]);
		Assert.True(accepted.IsKeyedHash);
	}

	#endregion

	#region Round trip, redaction and options

	/// <summary>
	/// Verifies that <see cref="StructuredSnapshot.ToNode"/> returns the document the snapshot stands for, as a new tree on every call, so a stored snapshot can be compared with a fresh document.
	/// </summary>
	[Fact]
	public void ToNode_Always_ReturnsAnIndependentEqualDocument()
	{
		// Arrange
		JsonNode? document = Parse("{\"rows\":[{\"id\":1,\"n\":1.50},{\"id\":2}],\"name\":\"x\"}");
		StructuredSnapshot snapshot = StructuredSnapshot.Create(document);

		// Act
		JsonNode? first = snapshot.ToNode();
		first!["name"] = "changed";
		JsonNode? second = snapshot.ToNode();

		// Assert
		Assert.True(StructuredDiff.Compare(document, second).AreEqual);
		Assert.Equal(1, StructuredDiff.Compare(document, first).ChangedCount);
		Assert.NotSame(first, second);
	}

	/// <summary>
	/// Verifies that the text of a snapshot shows the version, the length and the hash but never the document, so a snapshot logged by accident leaks nothing.
	/// </summary>
	[Fact]
	public void ToString_WithSecretsInTheDocument_PrintsNoContent()
	{
		// Arrange
		StructuredSnapshot snapshot = StructuredSnapshot.Create(Parse("{\"password\":\"hunter2-secret\",\"user\":\"alice-secret\"}"));

		// Act
		string text = snapshot.ToString();

		// Assert
		Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
		Assert.DoesNotContain("password", text, StringComparison.Ordinal);
		Assert.Contains(snapshot.Sha256, text, StringComparison.Ordinal);
		Assert.Contains("Version = 1", text, StringComparison.Ordinal);
		Assert.Contains($"Length = {snapshot.CanonicalJson.Length}", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that invalid options are refused with an <see cref="ArgumentException"/>, as by the comparison.
	/// </summary>
	[Fact]
	public void Create_WithInvalidOptions_ThrowsArgumentException()
	{
		// Arrange
		StructuredDiffOptions[] invalid = [new() { MaxDepth = 0 }, new() { ExcludePaths = ["nope"] }, new() { ListMode = (StructuredListMode)9 }];

		foreach (StructuredDiffOptions options in invalid)
		{
			// Act
			ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => StructuredSnapshot.Create(Parse("{}"), options));
			ArgumentException keyedException = Assert.ThrowsAny<ArgumentException>(() => StructuredSnapshot.CreateKeyed(Parse("{}"), _key, options));

			// Assert
			Assert.Equal("options", exception.ParamName);
			Assert.Equal("options", keyedException.ParamName);
		}
	}

	#endregion
}
