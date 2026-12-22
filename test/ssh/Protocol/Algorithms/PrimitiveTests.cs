// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The random source and the SHA-2 hashes the libraries use by default.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PrimitiveTests
{
	// The source is the one of the operating system, so only what any source of random bytes must do is checked.
	[Fact]
	[Trait("Case", "TC-FEAT-047")]
	public void DefaultRandomSource_FillsExactlyTheDestination()
	{
		SshSystemRandom random = new();
		byte[] first = new byte[64];
		byte[] second = new byte[64];

		random.Fill(first.AsSpan(8, 48));
		random.Fill(second.AsSpan(8, 48));
		random.Fill([]);

		Assert.Equal(new byte[8], first[..8]);
		Assert.Equal(new byte[8], first[56..]);
		Assert.NotEqual(new byte[48], first[8..56]);
		Assert.NotEqual(first, second);
	}

	// RFC 5656 section 6.2.1 names the hash of each curve size; the expected digests come from the .NET classes.
	[Theory]
	[InlineData(256)]
	[InlineData(384)]
	[InlineData(512)]
	[Trait("Case", "TC-KEX-004")]
	public void Sha2Hash_GivesTheDigestInOneCallAndInPieces(int size)
	{
		SshSha2Hash hash = size switch
		{
			256 => SshSha2Hash.Sha256,
			384 => SshSha2Hash.Sha384,
			_ => SshSha2Hash.Sha512,
		};
		byte[] data = [.. Enumerable.Range(0, 200).Select(static value => (byte)value)];
		byte[] expected = size switch
		{
			256 => SHA256.HashData(data),
			384 => SHA384.HashData(data),
			_ => SHA512.HashData(data),
		};
		byte[] whole = new byte[hash.HashLength];
		byte[] pieces = new byte[hash.HashLength];
		byte[] again = new byte[hash.HashLength];

		hash.ComputeHash(data, whole);

		using (ISshIncrementalHash incremental = hash.CreateIncremental())
		{
			incremental.Append(data.AsSpan(0, 1));
			incremental.Append([]);
			incremental.Append(data.AsSpan(1));
			incremental.GetHashAndReset(pieces);
			incremental.Append(data);
			incremental.GetHashAndReset(again);
		}

		Assert.Equal(size / 8, hash.HashLength);
		Assert.Equal(expected, whole);
		Assert.Equal(expected, pieces);
		Assert.Equal(expected, again);
	}

	// RFC 4253 section 6.4 puts the sequence number before the packet; the expected tags come from the .NET classes.
	[Theory]
	[InlineData(256)]
	[InlineData(512)]
	[Trait("Case", "TC-MAC-015")]
	public void HmacSha2_AcceptsItsTagAndNoneThatDiffers(int size)
	{
		SshHmacSha2 algorithm = size == 256 ? SshHmacSha2.Sha256 : SshHmacSha2.Sha512;
		byte[] key = [.. Enumerable.Range(1, size / 8).Select(static value => (byte)value)];
		byte[] packet = [1, 2, 3, 4, 5];
		byte[] data = [0x01, 0x02, 0x03, 0x04, .. packet];
		byte[] expected = size == 256 ? HMACSHA256.HashData(key, data) : HMACSHA512.HashData(key, data);
		byte[] tag = new byte[algorithm.TagLength];

		using ISshMac mac = algorithm.Create(key);
		mac.Compute(0x01020304, packet, tag);

		Assert.Equal((size / 8, size / 8, false), (algorithm.KeyLength, algorithm.TagLength, algorithm.EncryptThenMac));
		Assert.Equal($"hmac-sha2-{size}", algorithm.Name);
		Assert.Equal(expected, tag);
		Assert.True(mac.Verify(0x01020304, packet, expected));
		Assert.False(mac.Verify(0x01020305, packet, expected));
		Assert.False(mac.Verify(0x01020304, packet, expected.AsSpan(0, expected.Length - 1)));
		Assert.False(mac.Verify(0x01020304, packet, [(byte)(expected[0] ^ 1), .. expected[1..]]));
		Assert.False(mac.Verify(0x01020304, packet, [.. expected[..^1], (byte)(expected[^1] ^ 1)]));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(31)]
	[InlineData(33)]
	[Trait("Case", "TC-MAC-004")]
	public void HmacSha2_RefusesAKeyOfAnotherLength(int length) =>
		Assert.Throws<ArgumentException>(() => SshHmacSha2.Sha256.Create(new byte[length]));
}
