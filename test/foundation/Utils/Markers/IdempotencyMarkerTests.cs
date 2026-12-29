// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Markers;

/// <summary>
/// Tests <see cref="IdempotencyMarker"/>. The expected value is the SHA-256 example for <c>abc</c> of FIPS 180-2, cut to
/// 32 characters. The limits on the characters come from the places a marker is stored: an HTML comment must not hold two
/// hyphens in a row, a GitHub label name holds at most 50 characters, a Jira label holds no space and an Azure DevOps tag
/// holds no semicolon or comma.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IdempotencyMarkerTests
{
	/// <summary>Verifies the value for a published hash example, so a marker stored earlier is still found.</summary>
	[Fact]
	public void For_PublishedHashExample_GivesTheStableMarker()
		=> Assert.Equal("gb-idem-ba7816bf8f01cfea414140de5dae2223", IdempotencyMarker.For("abc"));

	/// <summary>Verifies that keys which differ only slightly give different markers.</summary>
	/// <param name="first">The first key.</param>
	/// <param name="second">The second key.</param>
	[Theory]
	[InlineData("order-1", "order-2")]
	[InlineData("order-1", "Order-1")]
	[InlineData("order-1", "order-1 ")]
	[InlineData("\u00e9", "e\u0301")]
	public void For_DistinctKeys_GivesDistinctMarkers(string first, string second)
		=> Assert.NotEqual(IdempotencyMarker.For(first), IdempotencyMarker.For(second));

	/// <summary>Verifies that no key can put a character into the marker that a comment, a tag or a label refuses.</summary>
	/// <param name="key">The key.</param>
	[Theory]
	[InlineData("plain")]
	[InlineData("--> <script> <!--")]
	[InlineData("a;b,c d\r\n\t\"'`|*_[]()")]
	[InlineData("\u00fc\u4e2d\ud83d\ude00\0")]
	public void For_AnyKey_UsesOnlySafeCharacters(string key)
		=> Assert.Matches("^gb-idem-[0-9a-f]{32}$", IdempotencyMarker.For(key));

	/// <summary>Verifies that a very long key gives a marker of the same short length.</summary>
	[Fact]
	public void For_VeryLongKey_GivesAShortMarker()
		=> Assert.Equal(40, IdempotencyMarker.For(new string('k', 1_000_000)).Length);

	/// <summary>Verifies that a missing key is refused.</summary>
	[Fact]
	public void For_NullKey_Throws()
		=> Assert.Throws<ArgumentNullException>(() => IdempotencyMarker.For(null!));

	/// <summary>Verifies that a blank key is refused, because every blank key would mark the same item.</summary>
	/// <param name="key">The key.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void For_BlankKey_Throws(string key)
		=> Assert.Throws<ArgumentException>(() => IdempotencyMarker.For(key));

	/// <summary>
	/// Verifies that a key with half a surrogate pair is refused. A lenient UTF-8 encoder writes U+FFFD for it, which would
	/// give two different keys one marker.
	/// </summary>
	[Fact]
	public void For_UnpairedSurrogate_Throws()
		=> Assert.ThrowsAny<ArgumentException>(() => IdempotencyMarker.For("order-\ud800"));
}
