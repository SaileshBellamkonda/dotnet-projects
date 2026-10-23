// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Unit tests for the keyed hash of <see cref="ConfigHash"/>: HMAC-SHA256 in the same upper-case form as the plain hash, and a key that is never kept or named.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigHashKeyedTests
{
	private static readonly byte[] _key = Encoding.ASCII.GetBytes("0123456789abcdef0123456789abcdef");

	#region KeyedHash

	/// <summary>
	/// Verifies the test vector 1 of RFC 4231 (a 20-byte key), so the hash is the standard HMAC-SHA256 and nothing home-made.
	/// </summary>
	[Fact]
	public void KeyedHash_WithTheRfc4231Vector_ReturnsTheStandardHmac()
	{
		// Arrange
		byte[] key = [.. Enumerable.Repeat((byte)0x0b, 20)];

		// Act
		string hash = ConfigHash.ComputeKeyed("Hi There", key);

		// Assert
		Assert.Equal("B0344C61D8DB38535CA8AFCEAF0BF12B881DC200C9833DA726E9376C2E32CFF7", hash);
	}

	/// <summary>
	/// Verifies golden vectors (computed independently with a second implementation) in the form of the plain hash: 64 upper-case hexadecimal characters.
	/// </summary>
	[Theory]
	[InlineData("hostname r1\n!\nend", "92EA0FD2039135C578EC34235C7DFAFE4D0836830ADDE40BC5E3CFAA6C661355")]
	[InlineData("", "796CD3078AF14636753D26B3B5555422FF55A3E261CF847B48E95371B9BD0AA2")]
	[InlineData("café 中文\nline2", "C5C4D469AA4AE2027AAD351589023C814DBD924E65478B9C6F7A19A049ECE9F2")]
	public void KeyedHash_WithGoldenVector_ReturnsTheExpectedUpperCaseHmac(string text, string expected)
	{
		// Arrange & Act
		string hash = ConfigHash.ComputeKeyed(text, _key);

		// Assert
		Assert.Equal(expected, hash);
		Assert.Equal(ConfigHash.HEX_LENGTH, hash.Length);
		Assert.Equal(hash.ToUpperInvariant(), hash);
	}

	/// <summary>
	/// Verifies that the key is what makes the hash: the same text under another key hashes differently, and under no key at all it is a different value from the plain hash.
	/// </summary>
	[Fact]
	public void KeyedHash_WithAnotherKey_ReturnsAnotherHashThanTheSameTextUnderTheFirstAndThePlainHash()
	{
		// Arrange
		const string text = "hostname r1\n!\nend";
		byte[] other = [.. _key];
		other[0] ^= 0x01;

		// Act
		string first = ConfigHash.ComputeKeyed(text, _key);
		string second = ConfigHash.ComputeKeyed(text, other);
		string again = ConfigHash.ComputeKeyed(text, _key);

		// Assert
		Assert.NotEqual(first, second);
		Assert.NotEqual(ConfigHash.Compute(text), first);
		Assert.Equal(first, again);
	}

	/// <summary>
	/// Verifies that a key shorter than <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> is refused, with a message that does not carry any part of the key.
	/// </summary>
	/// <param name="length">The length of the key.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(15)]
	public void KeyedHash_WithAShortKey_ThrowsAFixedMessageThatNamesNoKeyByte(int length)
	{
		// Arrange
		byte[] key = [.. Enumerable.Repeat((byte)'k', length)];

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => ConfigHash.ComputeKeyed("text", key));
		ArgumentException normalized = Assert.Throws<ArgumentException>(() => ConfigHash.ComputeKeyedNormalized("text", key, null, HostNormalizer.Instance));

		// Assert
		Assert.Equal("key", failure.ParamName);
		Assert.Equal(failure.Message, normalized.Message);
		Assert.DoesNotContain("kkkk", failure.Message, StringComparison.Ordinal);
		Assert.Contains($"ConfigHash.{nameof(ConfigHash.MINIMUM_KEY_LENGTH)}", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a key of exactly the minimum length is accepted.
	/// </summary>
	[Fact]
	public void ComputeKeyed_WithAKeyOfTheMinimumLength_ReturnsAHash()
	{
		// Arrange
		byte[] key = new byte[ConfigHash.MINIMUM_KEY_LENGTH];
		key.AsSpan().Fill(0x5a);

		// Act
		string hash = ConfigHash.ComputeKeyed("text", key);

		// Assert
		Assert.Equal(Convert.ToHexString(HMACSHA256.HashData(key, "text"u8)), hash);
	}

	/// <summary>
	/// Verifies that the call only reads the key: the bytes the caller holds are not changed, so the caller can clear them when it chooses.
	/// </summary>
	[Fact]
	public void ComputeKeyed_ByDefault_LeavesTheKeyUntouched()
	{
		// Arrange
		byte[] key = [.. _key];

		// Act
		_ = ConfigHash.ComputeKeyed("text", key);

		// Assert
		Assert.Equal(_key, key);
	}

	#endregion

	#region Text

	/// <summary>
	/// Verifies that large text (beyond the stack buffer) hashes to the same value as the framework's HMAC of its UTF-8 bytes, through both overloads.
	/// </summary>
	[Fact]
	public void ComputeKeyed_WithLargeText_MatchesTheFrameworkHmac()
	{
		// Arrange
		string text = string.Concat(Enumerable.Repeat("interface GigabitEthernet0/1 é\n description uplink\n", 5000));
		string expected = Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(text)));

		// Act
		string hash = ConfigHash.ComputeKeyed(text, _key);
		string spanHash = ConfigHash.ComputeKeyed(text.AsSpan(), _key);

		// Assert
		Assert.Equal(expected, hash);
		Assert.Equal(expected, spanHash);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> text is refused.
	/// </summary>
	[Fact]
	public void ComputeKeyed_WithNullText_Throws() =>
		// Arrange / Act / Assert
		Assert.Throws<ArgumentNullException>(() => ConfigHash.ComputeKeyed(null!, _key));

	/// <summary>
	/// Verifies that the normalizing overload hashes the normalized text, so volatile lines do not change the hash and a changed line does.
	/// </summary>
	[Fact]
	public void ComputeKeyedNormalized_WithVolatileLines_IgnoresThemAndKeepsTheChangesOfRealLines()
	{
		// Arrange
		const string first = "! Last configuration change at 10:00:00 UTC Mon Jan 1 2024\nhostname r1\nend";
		const string second = "! Last configuration change at 11:30:00 UTC Tue Jan 2 2024\nhostname r1\nend";
		const string changed = "! Last configuration change at 11:30:00 UTC Tue Jan 2 2024\nhostname r2\nend";

		// Act
		string hash = ConfigHash.ComputeKeyedNormalized(first, _key, "cisco_ios", HostNormalizer.Instance);
		string sameConfig = ConfigHash.ComputeKeyedNormalized(second, _key, "cisco_ios", HostNormalizer.Instance);
		string otherConfig = ConfigHash.ComputeKeyedNormalized(changed, _key, "cisco_ios", HostNormalizer.Instance);

		// Assert
		Assert.Equal(hash, sameConfig);
		Assert.NotEqual(hash, otherConfig);
		Assert.Equal(ConfigHash.ComputeKeyed(HostNormalizer.Instance.Normalize(first, "cisco_ios"), _key), hash);
	}

	#endregion
}
