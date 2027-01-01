// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of AES privacy.</summary>
public sealed class UsmAesCfbTests
{
	private const string KEY = "2b7e151628aed2a6abf7158809cf4f3c";

	private const string IV = "000102030405060708090a0b0c0d0e0f";

	private const string PLAIN =
		"6bc1bee22e409f96e93d7e117393172aae2d8a571e03ac9c9eb76fac45af8e5130c81c46a35ce411e5fbc1191a0a52eff69f2445df4f9b17ad2b417be66c3710";

	private const string CIPHER =
		"3b3fd92eb72dad20333449f8e83cfb4ac8a64537a0b3a93fcde3cdad9f1ce58b26751f67a3cbb140b1808cf187a4f4dfc04b05357c5d1c0eeac4c66f9ff7f2e6";

	// NIST SP 800-38A appendix F.3.13 and F.3.14.
	[Theory]
	[InlineData(PLAIN, CIPHER, true)]
	[InlineData(CIPHER, PLAIN, false)]
	public void Cfb128_MatchesTheNistVector(string input, string expected, bool encrypt) =>
		Assert.Equal(UsmVectors.Hex(expected), UsmAesPrivacy.Cfb128(UsmVectors.Hex(KEY), UsmVectors.Hex(IV), UsmVectors.Hex(input), encrypt));

	// RFC 3826 section 3.1: the IV is boots, time and salt, and the key the first 16 octets of the localized key.
	[Fact]
	public void Encrypt_TheScopedPdu_GivesTheVector_AndDecryptsBack()
	{
		UsmAesPrivacy privacy = new(0);

		byte[] cipher = privacy.Encrypt(UsmVectors.Hex(UsmVectors.SHA_NEW), 1, 2, UsmVectors.Hex("0000000000000001"), UsmVectors.Hex(UsmVectors.SCOPED));

		Assert.Equal(UsmVectors.Hex(UsmVectors.AES_CIPHER), cipher);
		Assert.Equal(UsmVectors.Hex(UsmVectors.SCOPED), privacy.Decrypt(UsmVectors.Hex(UsmVectors.SHA_NEW), 1, 2, UsmVectors.Hex("0000000000000001"), cipher));
	}

	// RFC 3826 section 3.1.3: no padding. The expectation is the CFB of the base class library over the data extended with zeros.
	[Theory]
	[InlineData(1)]
	[InlineData(15)]
	[InlineData(16)]
	[InlineData(17)]
	[InlineData(1472)]
	public void Encrypt_AnyLength_KeepsIt_AndRoundTrips(int length)
	{
		byte[] key = UsmVectors.Hex(UsmVectors.SHA_NEW);
		byte[] salt = UsmVectors.Hex("0102030405060708");
		byte[] plain = [.. Enumerable.Range(0, length).Select(static i => (byte)i)];
		byte[] extended = new byte[(length + 15) / 16 * 16];
		plain.CopyTo(extended, 0);
		using Aes aes = Aes.Create();
		aes.Key = key[..16];
		byte[] expected = aes.EncryptCfb(extended, UsmVectors.Hex("00000001000000020102030405060708"), PaddingMode.None, feedbackSizeInBits: 128)[..length];
		UsmAesPrivacy privacy = new(0);

		byte[] cipher = privacy.Encrypt(key, 1, 2, salt, plain);

		Assert.Equal(expected, cipher);
		Assert.Equal(plain, privacy.Decrypt(key, 1, 2, salt, cipher));
	}

	// RFC 3826 section 3.1.2.1: the salt changes with every message, also when messages are built at once.
	[Fact]
	public void NextSalt_NeverRepeats()
	{
		UsmAesPrivacy privacy = new(ulong.MaxValue - 10);
		ConcurrentDictionary<ulong, bool> seen = new();

		_ = Parallel.For(0, 1000, new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken }, _ =>
		{
			Span<byte> salt = stackalloc byte[8];
			privacy.NextSalt(1, salt);
			Assert.True(seen.TryAdd(BinaryPrimitives.ReadUInt64BigEndian(salt), true));
		});

		Assert.Equal(1000, seen.Count);
	}

	private static readonly SnmpLimits _limits = new();

	private static SnmpV3Message Received(byte[] cipher, string salt) => new()
	{
		Security = new UsmSecurityParameters { EngineBoots = 1, EngineTime = 2, PrivacyParameters = UsmVectors.Hex(salt) },
		EncryptedPdu = cipher,
	};

	[Fact]
	public void AScopedPdu_IsEncrypted_AndComesBack()
	{
		SnmpScopedPdu scoped = SnmpScopedPdu.Decode(UsmVectors.Hex(UsmVectors.SCOPED), _limits);
		UsmAesPrivacy privacy = new(0);
		byte[] key = UsmVectors.Hex(UsmVectors.SHA_NEW);

		byte[] cipher = scoped.Encrypt(privacy, key, 1, 2, UsmVectors.Hex("0000000000000001"), _limits);
		SnmpScopedPdu back = SnmpScopedPdu.Decrypt(privacy, key, Received(cipher, "0000000000000001"), _limits);

		Assert.Equal(UsmVectors.Hex(UsmVectors.AES_CIPHER), cipher);
		Assert.Equal(UsmVectors.Hex(UsmVectors.SCOPED), back.Encode(_limits));
	}

	// A wrong key and a salt of another length are told apart by nothing.
	[Theory]
	[InlineData(UsmVectors.SHA_MAPLE, "0000000000000001")]
	[InlineData(UsmVectors.SHA_NEW, "00000000000001")]
	public void Decrypt_Failing_GivesOneMessage(string key, string salt)
	{
		SnmpDecodeException failure = Assert.Throws<SnmpDecodeException>(
			() => SnmpScopedPdu.Decrypt(new UsmAesPrivacy(0), UsmVectors.Hex(key), Received(UsmVectors.Hex(UsmVectors.AES_CIPHER), salt), _limits));

		Assert.Equal("The data does not decrypt to a scoped PDU.", failure.Message);
	}
}
