// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the resource identifiers. The grammar and the key encoding are those of RFC 8040 section 3.5.3 and RFC 3986 section 2; the datastore prefix is that of RFC 8527 section 3.1.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfResourcePathTests
{
	private const string CANARY = "canary";

	private static void Refused(Action action)
	{
		ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(action);
		Assert.DoesNotContain(CANARY, refusal.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the examples of RFC 8040 section 3.5.3: lists with several keys, a leaf below them and a leaf-list entry.
	/// </summary>
	[Fact]
	public void TheBuilder_ReproducesTheExamplesOfTheRfc()
	{
		// Act
		RestConfResourcePath top = RestConfResourcePath.Root.Child("example-top:top");
		string leaf = top.Entry("list1", "key1", "key2", "key3").Entry("list2", "key4", "key5").Child("X").Value;
		string entry = top.Entry("Y", "instance-value").Value;

		// Assert
		Assert.Equal("example-top:top/list1=key1,key2,key3/list2=key4,key5/X", leaf);
		Assert.Equal("example-top:top/Y=instance-value", entry);
		Assert.Empty(RestConfResourcePath.Root.Value);
	}

	/// <summary>
	/// Verifies that every byte outside the unreserved set is escaped with upper-case digits, once: the reserved example of RFC 8040 (whose raw quote RFC 3986 does not allow), an empty key, an escape given as a value, a
	/// slash, a question mark, a dot segment and text outside ASCII.
	/// </summary>
	/// <param name="value">The key value.</param>
	/// <param name="encoded">The expected segment.</param>
	[Theory]
	[InlineData(",'\":\" /", "%2C%27%22%3A%22%20%2F")]
	[InlineData("", "")]
	[InlineData("%2F", "%252F")]
	[InlineData("ge-0/0?1#2", "ge-0%2F0%3F1%232")]
	[InlineData("..", "..")]
	[InlineData("a=b;c", "a%3Db%3Bc")]
	[InlineData("é€𝄞", "%C3%A9%E2%82%AC%F0%9D%84%9E")]
	[InlineData("-._~", "-._~")]
	public void AKeyValue_IsEncodedOnce(string value, string encoded)
	{
		// Act
		string path = RestConfResourcePath.Root.Child("m:top").Entry("list", value, "foo").Value;

		// Assert
		Assert.Equal($"m:top/list={encoded},foo", path);
		RestConfResourcePath.Require(path, CANARY);
	}

	/// <summary>
	/// Verifies that the module is written for the first node and where it differs from the parent's (RFC 8040 section 3.5.3).
	/// </summary>
	[Fact]
	public void TheModule_IsWrittenOnlyWhereItChanges()
	{
		// Act
		string path = RestConfResourcePath.Root.Child("a:one").Child("a:two").Child("b:three").Child("four").Child("a:five").Value;

		// Assert
		Assert.Equal("a:one/two/b:three/four/a:five", path);
	}

	/// <summary>
	/// Verifies that the builder refuses a name that is no identifier, a first node without a module, an entry without a key and a key with a control character or a lone surrogate, without repeating them.
	/// </summary>
	[Fact]
	public void TheBuilder_RefusesHostileInput()
	{
		// Arrange
		RestConfResourcePath top = RestConfResourcePath.Root.Child("m:top");

		// Act and Assert
		Refused(static () => RestConfResourcePath.Root.Child(CANARY));
		foreach (string name in new[] { "", "..", ".", $"{CANARY}/x", $"{CANARY}?x", $"{CANARY}#x", $"m:{CANARY}:x", $"1{CANARY}", $"{CANARY}=1", $"{CANARY}\n", $":{CANARY}" })
		{
			Refused(() => top.Child(name));
			Refused(() => top.Entry(name, "1"));
		}

		Refused(() => top.Entry("list"));
		Refused(() => top.Entry("list", $"{CANARY}\0"));
		Refused(() => top.Entry("list", $"{CANARY}\u0085"));
		Refused(() => top.Entry("list", CANARY + '\ud800'));
		_ = Assert.Throws<ArgumentNullException>(() => top.Child(null!));
		_ = Assert.Throws<ArgumentNullException>(() => top.Entry("list", (string[])null!));
		_ = Assert.Throws<ArgumentException>(() => top.Entry("list", [null!]));
	}

	/// <summary>
	/// Verifies the limits: 256 characters for a segment and 2,048 for a path.
	/// </summary>
	[Fact]
	public void TheBuilder_BoundsSegmentsAndPaths()
	{
		// Arrange
		RestConfResourcePath top = RestConfResourcePath.Root.Child("m:top");
		RestConfResourcePath deep = top;

		// Act and Assert
		Assert.Equal("m:top/l=".Length + 254, top.Entry("l", new string('a', 254)).Value.Length);
		Refused(() => top.Entry("l", new string('a', 255)));
		Refused(() => top.Entry("l", new string('a', 10_000)));
		Refused(() =>
		{
			for (int segment = 0; segment < 500; segment++)
			{
				deep = deep.Child("node1234");
			}
		});
		Assert.True(deep.Value.Length <= 2048);
	}

	/// <summary>
	/// Verifies that a path text is accepted in its encoded form, key values of two dots and empty keys included.
	/// </summary>
	/// <param name="path">The path.</param>
	[Theory]
	[InlineData("")]
	[InlineData("m:top")]
	[InlineData("m:top/list=..,,%2e%2E/n:leaf")]
	[InlineData("m:top/list=")]
	public void Require_AcceptsAnEncodedPath(string path) => RestConfResourcePath.Require(path, CANARY);

	/// <summary>
	/// Verifies that a path text is refused when it is not the encoded form of a data resource.
	/// </summary>
	/// <param name="path">The path.</param>
	[Theory]
	[InlineData("/m:canary")]
	[InlineData("m:canary/")]
	[InlineData("m:canary//x")]
	[InlineData("canary")]
	[InlineData("m:canary/..")]
	[InlineData("m:canary/./x")]
	[InlineData("m:canary/%2E%2E")]
	[InlineData("m:canary?depth=1")]
	[InlineData("m:canary#x")]
	[InlineData("m:canary/x y")]
	[InlineData("m:canary/list=a b")]
	[InlineData("m:canary/list=a:b")]
	[InlineData("m:canary/list=a=b")]
	[InlineData("m:canary/list=%")]
	[InlineData("m:canary/list=%zz")]
	[InlineData("m:canary/list=%00")]
	[InlineData("m:canary/list=%0D%0A")]
	[InlineData("m:canary/x\u0001")]
	public void Require_RefusesAnythingElse(string path) => Refused(() => RestConfResourcePath.Require(path, "path"));

	/// <summary>
	/// Verifies the limits on a path text.
	/// </summary>
	[Fact]
	public void Require_BoundsSegmentsAndPaths()
	{
		// Arrange
		string segments = string.Join('/', Enumerable.Repeat("canary", 500));

		// Act and Assert
		Refused(() => RestConfResourcePath.Require($"m:{new string('a', 255)}", "path"));
		Refused(() => RestConfResourcePath.Require($"m:{segments}", "path"));
	}

	/// <summary>
	/// Verifies the resource below the root: the datastore itself for an empty path, the <c>ds</c> prefix of RFC 8527 for a datastore, and no doubled slash for a root that ends in one.
	/// </summary>
	/// <param name="root">The root path.</param>
	/// <param name="datastore">The datastore.</param>
	/// <param name="path">The path.</param>
	/// <param name="expected">The expected resource.</param>
	[Theory]
	[InlineData("/restconf", null, "", "/restconf/data")]
	[InlineData("/restconf/", null, "m:top", "/restconf/data/m:top")]
	[InlineData("/", null, "", "/data")]
	[InlineData("/", null, "m:top", "/data/m:top")]
	[InlineData("/restconf", "ietf-datastores:operational", "", "/restconf/ds/ietf-datastores:operational")]
	[InlineData("/restconf", "ietf-datastores:running", "m:top", "/restconf/ds/ietf-datastores:running/m:top")]
	public void Under_JoinsTheRootTheDatastoreAndThePath(string root, string? datastore, string path, string expected) =>
		Assert.Equal(expected, RestConfResourcePath.Under(root, datastore, path));

	/// <summary>
	/// Verifies that a datastore that is no qualified identity is refused.
	/// </summary>
	/// <param name="datastore">The datastore.</param>
	[Theory]
	[InlineData("")]
	[InlineData("canary")]
	[InlineData("m:canary/x")]
	[InlineData("m:canary?x")]
	public void Under_RefusesAHostileDatastore(string datastore) => Refused(() => RestConfResourcePath.Under("/restconf", datastore, ""));

	/// <summary>
	/// Verifies the public methods of the builder.
	/// </summary>
	[Fact]
	public void TheBuilder_HasExactlyThePinnedMethods()
	{
		// Act
		string[] methods =
		[
			.. typeof(RestConfResourcePath).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
				.Select(static method => $"{method.Name}({string.Join(", ", method.GetParameters().Select(static parameter => parameter.ParameterType.Name))})")
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(["Child(String)", "Entry(String, String[])", "get_Root()", "get_Value()"], methods);
	}
}
