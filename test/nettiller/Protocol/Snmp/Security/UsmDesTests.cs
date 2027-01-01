// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of DES privacy. They are skipped where the platform offers no DES.</summary>
[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "The protocol of RFC 3414 section 8 is DES.")]
public sealed class UsmDesTests
{
	// OpenSSL 3 without its legacy provider, and a FIPS policy, refuse DES.
	private static bool DesIsOffered()
	{
		try
		{
			using DES des = DES.Create();
			_ = des.EncryptCbc(new byte[8], new byte[8], PaddingMode.None);
			return true;
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			return false;
		}
	}

	// RFC 3414 section 8.1.1: key, pre-IV and salt; the padding stays after decryption.
	[Fact]
	public void Encrypt_TheScopedPdu_GivesTheVector_AndDecryptsBack()
	{
		Assert.SkipUnless(DesIsOffered(), "The platform offers no DES.");
		UsmDesPrivacy privacy = new(0);
		byte[] key = UsmVectors.Hex(UsmVectors.SHA_NEW);
		byte[] salt = UsmVectors.Hex("0000000100000002");

		byte[] cipher = privacy.Encrypt(key, 1, 2, salt, UsmVectors.Hex(UsmVectors.SCOPED));

		Assert.Equal(UsmVectors.Hex(UsmVectors.DES_CIPHER), cipher);
		byte[] plain = privacy.Decrypt(key, 1, 2, salt, cipher);
		Assert.Equal(48, plain.Length);
		Assert.Equal(UsmVectors.Hex(UsmVectors.SCOPED), plain[..45]);
	}

	// RFC 3414 section 8.1.1.1: the salt is the sender's boots and a local integer.
	[Fact]
	public void NextSalt_StartsWithTheBoots_AndChanges()
	{
		Assert.SkipUnless(DesIsOffered(), "The platform offers no DES.");
		UsmDesPrivacy privacy = new(7);
		byte[] first = new byte[8];
		byte[] second = new byte[8];

		privacy.NextSalt(5, first);
		privacy.NextSalt(5, second);

		Assert.Equal(UsmVectors.Hex("00000005"), first[..4]);
		Assert.Equal(UsmVectors.Hex("00000005"), second[..4]);
		Assert.NotEqual(first, second);
	}

	// RFC 3414 section 8.3.2: a ciphertext is a multiple of eight octets.
	[Fact]
	public void Decrypt_ACutCiphertext_IsRefused()
	{
		Assert.SkipUnless(DesIsOffered(), "The platform offers no DES.");
		UsmDesPrivacy privacy = new(0);

		_ = Assert.Throws<SnmpDecodeException>(() => privacy.Decrypt(UsmVectors.Hex(UsmVectors.SHA_NEW), 1, 2, new byte[8], new byte[7]));
	}

	// Every octet 01: the first half of the key is a weak DES key. No DES is needed to see it.
	[Fact]
	public void AWeakKey_IsRefused()
	{
		byte[] key = [.. Enumerable.Repeat((byte)0x01, 16)];

		DeviceUnsupportedException refusal = Assert.Throws<DeviceUnsupportedException>(() => new UsmDesPrivacy(0).Encrypt(key, 1, 2, new byte[8], new byte[8]));

		Assert.Equal("The SNMPv3 privacy password gives a weak DES key for this engine.", refusal.Message);
	}
}
