// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Pins the MAC an API key is stored and checked by, and the shape a presented key must have before it is hashed.
/// </summary>
/// <remarks>Nothing here needs a database.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApiKeyMacTests
{
	private const string HUB = "hub-a";

	/// <summary>The HMAC-SHA3-256 of the vector below, as OpenSSL computes it.</summary>
	private const string VECTOR_MAC = "181d8652f897393ba05827d2af2a0b283d1cd0d344a288ea407f592bd23d38ff";

	private static readonly string Key = "wfk_abcdefgh1234_" + new string('A', 43);

	private static readonly byte[] Pepper = Encoding.ASCII.GetBytes("0123456789abcdef0123456789abcdef");

	[Fact]
	public void ApiKeyMac_MatchesTheOpenSslVector()
	{
		Assert.SkipUnless(HMACSHA3_256.IsSupported, ApiKeyStoreTestPlatform.SKIP_REASON);
		byte[] mac = new byte[ApiKeyMac.MAC_LENGTH];

		Assert.True(ApiKeyMac.TryCompute(Pepper, HUB, Key, mac));

		Assert.Equal(VECTOR_MAC, Convert.ToHexStringLower(mac));
		Assert.Equal(Pepper, Convert.FromBase64String(ApiKeyStoreTestPlatform.TEST_PEPPER));

		// The hub really is part of the input: the MAC of the key alone is another value.
		string keyOnly = Convert.ToHexStringLower(HMACSHA3_256.HashData(Pepper, Encoding.ASCII.GetBytes(Key)));
		Assert.StartsWith("2547705b", keyOnly, StringComparison.Ordinal);
		Assert.EndsWith("d616e665", keyOnly, StringComparison.Ordinal);
		Assert.NotEqual(keyOnly, Convert.ToHexStringLower(mac));
	}

	[Fact]
	public void ApiKeyMac_TheLongestHubNameTheTableTakes_IsHashedAsUtf8()
	{
		Assert.SkipUnless(HMACSHA3_256.IsSupported, ApiKeyStoreTestPlatform.SKIP_REASON);

		// 255 code points of four UTF-8 bytes each, the most the column's check lets a hub name be.
		string hub = string.Concat(Enumerable.Repeat("\U0001F600", 255));
		byte[] mac = new byte[ApiKeyMac.MAC_LENGTH];

		Assert.True(ApiKeyMac.TryCompute(Pepper, hub, Key, mac));

		byte[] input = [.. Encoding.UTF8.GetBytes(hub), 0, .. Encoding.ASCII.GetBytes(Key)];
		Assert.Equal(HMACSHA3_256.HashData(Pepper, input), mac);
	}

	[Fact]
	public void ApiKeyMac_AHubNameNoRowCanHold_HasNoMac()
	{
		byte[] mac = new byte[ApiKeyMac.MAC_LENGTH];

		Assert.False(ApiKeyMac.TryCompute(Pepper, new string('h', ApiKeyMac.MAX_HUB_NAME_BYTES + 1), Key, mac));
		Assert.False(ApiKeyMac.TryCompute(Pepper, "hub-\uD800", Key, mac));
		Assert.False(ApiKeyMac.TryCompute(Pepper, new string('h', 256), Key, mac));
		Assert.Equal(new byte[ApiKeyMac.MAC_LENGTH], mac);
	}

	[Fact]
	public void ApiKeyMac_AKeyThatIsNotSixtyAsciiCharacters_HasNoMac()
	{
		byte[] mac = new byte[ApiKeyMac.MAC_LENGTH];

		// A longer key would not fit the input, and a character outside ASCII would be hashed as a question mark.
		Assert.False(ApiKeyMac.TryCompute(Pepper, HUB, Key[..^1], mac));
		Assert.False(ApiKeyMac.TryCompute(Pepper, HUB, Key + "A", mac));
		Assert.False(ApiKeyMac.TryCompute(Pepper, HUB, Key[..^1] + "é", mac));
		Assert.Equal(new byte[ApiKeyMac.MAC_LENGTH], mac);
	}

	[Fact]
	public void ApiKeyFormat_AcceptsOnlyTheShapeTheStoreIssues()
	{
		Assert.True(ApiKeyFormat.IsWellFormed(Key));
		Assert.True(ApiKeyFormat.IsWellFormed("wfk_0123456789az_" + new string('-', 21) + new string('_', 22)));
		Assert.Equal(ApiKeyFormat.LENGTH, Key.Length);

		string[] malformed =
		[
			string.Empty,
			Key[..^1],
			Key + "A",
			Key + "\n",
			"\n" + Key,
			Key[..^1] + "\n",
			"wfk_ABCDEFGH1234_" + new string('A', 43),
			"abc_abcdefgh1234_" + new string('A', 43),
			"wfk_abcdefgh1234-" + new string('A', 43),
			Key[..^1] + "=",
			Key[..^1] + "+",
			Key[..^1] + "/",
			Key[..^1] + "é",
			Key[..^1] + "K",
		];

		Assert.All(malformed, static candidate => Assert.False(ApiKeyFormat.IsWellFormed(candidate)));
	}
}
