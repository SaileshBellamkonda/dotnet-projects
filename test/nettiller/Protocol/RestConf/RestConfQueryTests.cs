// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the query text. Which method and resource take a parameter comes from the table of RFC 8040 section 4.8 and the sections of the parameters; the encoding from RFC 3986 section 3.4.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfQueryTests
{
	private const string CANARY = "canary";

	private static void Refused(RestConfQuery query, HttpMethod method, bool datastore = false)
	{
		ArgumentException refusal = Assert.ThrowsAny<ArgumentException>(() => query.ToQueryString(method, datastore));
		Assert.DoesNotContain(CANARY, refusal.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an empty query gives no text for any method.
	/// </summary>
	[Fact]
	public void AnEmptyQuery_GivesNoText() => Assert.All(
		new[] { HttpMethod.Get, HttpMethod.Post, HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete },
		static method => Assert.Empty(new RestConfQuery().ToQueryString(method, datastore: false)));

	/// <summary>
	/// Verifies the text of the parameters of a read, in a fixed order.
	/// </summary>
	[Fact]
	public void ARead_TakesContentDepthFieldsAndWithDefaults()
	{
		// Arrange
		RestConfQuery query = new() { Content = RestConfContent.NonConfig, Depth = 65535, Fields = "admin(label;catalogue-number)", WithDefaults = RestConfDefaultsMode.ReportAllTagged };

		// Act
		string text = query.ToQueryString(HttpMethod.Get, datastore: false);

		// Assert
		Assert.Equal("?content=nonconfig&depth=65535&fields=admin(label;catalogue-number)&with-defaults=report-all-tagged", text);
	}

	/// <summary>
	/// Verifies each value of the two enumerated parameters of a read.
	/// </summary>
	[Fact]
	public void TheEnumeratedValues_HaveTheTextOfTheRfc()
	{
		Assert.Equal(
			["?content=config", "?content=nonconfig", "?content=all"],
			Enum.GetValues<RestConfContent>().Select(static value => new RestConfQuery { Content = value }.ToQueryString(HttpMethod.Get, datastore: true)));
		Assert.Equal(
			["?with-defaults=report-all", "?with-defaults=trim", "?with-defaults=explicit", "?with-defaults=report-all-tagged"],
			Enum.GetValues<RestConfDefaultsMode>().Select(static value => new RestConfQuery { WithDefaults = value }.ToQueryString(HttpMethod.Get, datastore: false)));
	}

	/// <summary>
	/// Verifies the fields expressions of RFC 8040 section 4.8.3 and the grammar around them.
	/// </summary>
	/// <param name="fields">The expression.</param>
	[Theory]
	[InlineData("genre;year")]
	[InlineData("admin(label;catalogue-number)")]
	[InlineData("admin/label")]
	[InlineData("ietf-yang-library:modules-state/module(name;revision)")]
	[InlineData("a;b/c(d;e(f))")]
	public void Fields_OfTheGrammar_AreSentAsTheyAre(string fields) =>
		Assert.Equal($"?fields={fields}", new RestConfQuery { Fields = fields }.ToQueryString(HttpMethod.Get, datastore: true));

	/// <summary>
	/// Verifies that a fields expression outside the grammar is refused without repeating it.
	/// </summary>
	/// <param name="fields">The expression.</param>
	[Theory]
	[InlineData("")]
	[InlineData("canary;")]
	[InlineData(";canary")]
	[InlineData("canary()")]
	[InlineData("canary(a")]
	[InlineData("canary)")]
	[InlineData("canary(a);b")]
	[InlineData("canary//a")]
	[InlineData("canary&depth=1")]
	[InlineData("canary#")]
	[InlineData("canary%28")]
	[InlineData("canary a")]
	public void Fields_OutsideTheGrammar_AreRefused(string fields) => Refused(new() { Fields = fields }, HttpMethod.Get);

	/// <summary>
	/// Verifies the bound of a fields expression.
	/// </summary>
	[Fact]
	public void Fields_AreBounded() => Refused(new() { Fields = string.Join(';', Enumerable.Repeat(CANARY, 200)) }, HttpMethod.Get);

	/// <summary>
	/// Verifies the depth bounds, and that a value outside an enumeration is refused.
	/// </summary>
	[Fact]
	public void ValuesOutOfRange_AreRefused()
	{
		Assert.Equal("?depth=1", new RestConfQuery { Depth = 1 }.ToQueryString(HttpMethod.Get, datastore: false));
		Refused(new() { Depth = 0 }, HttpMethod.Get);
		Refused(new() { Depth = 65536 }, HttpMethod.Get);
		Refused(new() { Content = (RestConfContent)9 }, HttpMethod.Get);
		Refused(new() { WithDefaults = (RestConfDefaultsMode)9 }, HttpMethod.Get);
		Refused(new() { Insert = (RestConfInsertPosition)9 }, HttpMethod.Post);
	}

	/// <summary>
	/// Verifies that the parameters of a read are refused on a write, and those of a write on a read.
	/// </summary>
	/// <param name="method">The method.</param>
	[Theory]
	[InlineData("POST")]
	[InlineData("PUT")]
	[InlineData("PATCH")]
	[InlineData("DELETE")]
	public void AReadParameter_OnAWrite_IsRefused(string method)
	{
		Refused(new() { Content = RestConfContent.All }, new(method));
		Refused(new() { Depth = 1 }, new(method));
		Refused(new() { Fields = CANARY }, new(method));
		Refused(new() { WithDefaults = RestConfDefaultsMode.Trim }, new(method));
	}

	/// <summary>
	/// Verifies that <c>insert</c> and <c>point</c> go only on <c>POST</c> and <c>PUT</c>.
	/// </summary>
	/// <param name="method">The method.</param>
	[Theory]
	[InlineData("GET")]
	[InlineData("PATCH")]
	[InlineData("DELETE")]
	public void Insert_OnAnotherMethod_IsRefused(string method) => Refused(new() { Insert = RestConfInsertPosition.First }, new(method));

	/// <summary>
	/// Verifies that <c>with-defaults</c> is refused for the datastore: RFC 8040 section 4.8.9 has it for data resources.
	/// </summary>
	[Fact]
	public void WithDefaults_OnTheDatastore_IsRefused() => Refused(new() { WithDefaults = RestConfDefaultsMode.Trim }, HttpMethod.Get, datastore: true);

	/// <summary>
	/// Verifies that <c>before</c> and <c>after</c> carry the point, a path that is encoded once more as a whole (RFC 8040 sections 4.8.5 and 4.8.6, example B.3.5), with or without its leading slash.
	/// </summary>
	/// <param name="point">The path of the entry.</param>
	[Theory]
	[InlineData("/example-jukebox:jukebox/playlist=Foo-One/song=1")]
	[InlineData("example-jukebox:jukebox/playlist=Foo-One/song=1")]
	public void Point_IsEncodedAsAQueryValue(string point)
	{
		// Act
		string text = new RestConfQuery { Insert = RestConfInsertPosition.After, Point = point }.ToQueryString(HttpMethod.Post, datastore: false);

		// Assert
		Assert.Equal("?insert=after&point=%2Fexample-jukebox%3Ajukebox%2Fplaylist%3DFoo-One%2Fsong%3D1", text);
	}

	/// <summary>
	/// Verifies that an escape inside a key of the point is encoded once more, the one intended double encoding.
	/// </summary>
	[Fact]
	public void Point_WithAnEncodedKey_IsEncodedOnTop()
	{
		// Arrange
		string path = RestConfResourcePath.Root.Child("m:list").Entry("song", "a b").Value;

		// Act
		string text = new RestConfQuery { Insert = RestConfInsertPosition.Before, Point = path }.ToQueryString(HttpMethod.Put, datastore: false);

		// Assert
		Assert.Equal("?insert=before&point=%2Fm%3Alist%2Fsong%3Da%2520b", text);
	}

	/// <summary>
	/// Verifies that <c>point</c> and <c>before</c> or <c>after</c> need each other, and that a hostile point is refused without repeating it.
	/// </summary>
	[Fact]
	public void Insert_AndPoint_NeedEachOther_AndThePointIsAPath()
	{
		Assert.Equal("?insert=first", new RestConfQuery { Insert = RestConfInsertPosition.First }.ToQueryString(HttpMethod.Post, datastore: true));
		Refused(new() { Insert = RestConfInsertPosition.Before }, HttpMethod.Post);
		Refused(new() { Insert = RestConfInsertPosition.After }, HttpMethod.Post);
		Refused(new() { Point = "/m:canary" }, HttpMethod.Post);
		Refused(new() { Insert = RestConfInsertPosition.Last, Point = "/m:canary" }, HttpMethod.Post);
		foreach (string point in new[] { "", "/", "//m:canary", "/canary", "/m:canary?x", "/m:canary/..", "/m:canary&depth=1" })
		{
			Refused(new() { Insert = RestConfInsertPosition.Before, Point = point }, HttpMethod.Post);
		}
	}
}
