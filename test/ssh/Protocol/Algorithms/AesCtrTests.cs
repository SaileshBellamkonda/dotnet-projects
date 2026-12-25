// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>
/// AES in counter mode (RFC 4344 section 4). The vectors are the CTR examples of NIST SP 800-38A appendix F.5.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AesCtrTests
{
	private const string COUNTER = "f0f1f2f3f4f5f6f7f8f9fafbfcfdfeff";

	private const string PLAINTEXT =
		"6bc1bee22e409f96e93d7e117393172aae2d8a571e03ac9c9eb76fac45af8e5130c81c46a35ce411e5fbc1191a0a52eff69f2445df4f9b17ad2b417be66c3710";

	private static readonly byte[] _key = [.. Enumerable.Range(1, 32).Select(static value => (byte)value)];

	[Theory]
	[InlineData(
		"2b7e151628aed2a6abf7158809cf4f3c",
		"874d6191b620e3261bef6864990db6ce9806f66b7970fdff8617187bb9fffdff5ae4df3edbd5d35e5b4f09020db03eab1e031dda2fbe03d1792170a0f3009cee")]
	[InlineData(
		"8e73b0f7da0e6452c810f32b809079e562f8ead2522c6b7b",
		"1abc932417521ca24f2b0459fe7e6e0b090339ec0aa6faefd5ccc2c6f4ce8e941e36b26bd1ebc670d1bd1d665620abf74f78a7f6d29809585a97daec58c6b050")]
	[InlineData(
		"603deb1015ca71be2b73aef0857d77811f352c073b6108d72d9810a30914dff4",
		"601ec313775789a5b7a7f504bbf3d228f443e3ca4d62b59aca84e990cacaf5c52b0930daa23de94ce87017ba2d84988ddfc9c58db67aada613c2dd08457941a6")]
	[Trait("Case", "TC-CIPHER-005")]
	public void PublishedVectors_Match(string key, string ciphertext)
	{
		ArgumentNullException.ThrowIfNull(key);
		SshAesCtrCipher cipher = (key.Length / 2) switch
		{
			16 => SshAesCtrCipher.Aes128,
			24 => SshAesCtrCipher.Aes192,
			_ => SshAesCtrCipher.Aes256,
		};
		byte[] data = Convert.FromHexString(PLAINTEXT);
		using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(Convert.FromHexString(key), Convert.FromHexString(COUNTER));

		encryptor.Encrypt(0, data, []);

		Assert.Equal(Convert.FromHexString(ciphertext), data);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-006")]
	public void Counter_WrapsToZero()
	{
		byte[] data = new byte[32];
		byte[] iv = [.. Enumerable.Repeat((byte)0xff, 16)];
		using ISshPacketEncryptor encryptor = SshAesCtrCipher.Aes128.CreateEncryptor(_key.AsSpan(0, 16), iv);
		encryptor.Encrypt(0, data, []);

		using Aes aes = Aes.Create();
		aes.Key = _key[..16];
		byte[] expected = aes.EncryptEcb(new byte[16], PaddingMode.None);

		Assert.Equal(expected, data[16..]);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-007")]
	public void Counter_CarriesOverAcrossPackets()
	{
		byte[] pieces = [.. Enumerable.Range(0, 96).Select(static value => (byte)value)];
		byte[] whole = [.. pieces];
		using ISshPacketEncryptor first = SshAesCtrCipher.Aes128.CreateEncryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16));
		using ISshPacketEncryptor second = SshAesCtrCipher.Aes128.CreateEncryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16));

		first.Encrypt(0, pieces.AsSpan(0, 16), []);
		first.Encrypt(1, pieces.AsSpan(16, 48), []);
		first.Encrypt(2, pieces.AsSpan(64, 32), []);
		second.Encrypt(0, whole, []);

		Assert.Equal(whole, pieces);
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-011")]
	public async Task Packets_AreAlignedToTheBlock()
	{
		for (int length = 1; length <= 64; length++)
		{
			byte[] wire = await PacketWire.WriteAsync(Protect, 0, Payload(length));
			int packet = wire.Length - 32;

			Assert.Equal(0, packet % 16);
			Assert.True(packet >= 16);
		}
	}

	[Fact]
	[Trait("Case", "TC-CIPHER-013")]
	public async Task WholePacket_IsEncrypted_AndOnlyTheMacFollows()
	{
		byte[] payload = "\u0002a payload that is easy to recognise"u8.ToArray();

		byte[] wire = await PacketWire.WriteAsync(Protect, 0, payload);

		byte[] packet = wire[..^32];
		Assert.Equal(-1, wire.AsSpan().IndexOf(payload.AsSpan(1, 8)));
		Assert.NotEqual((uint)(packet.Length - 4), BinaryPrimitives.ReadUInt32BigEndian(packet));
		using ISshPacketDecryptor independent = new AesCtrCipher().CreateDecryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16));
		Assert.True(independent.TryDecrypt(0, packet, []));
		Assert.Equal((uint)(packet.Length - 4), BinaryPrimitives.ReadUInt32BigEndian(packet));
		Assert.Equal(payload, packet.AsSpan(5, payload.Length).ToArray());
	}

	// The library takes several counter blocks in one call into AES; the other implementation takes one at a time.
	[Fact]
	[Trait("Case", "TC-CIPHER-007")]
	public void LongRegions_MatchAnImplementationOfOneBlockAtATime()
	{
		byte[] data = [.. Enumerable.Range(0, 5008).Select(static value => (byte)value)];
		byte[] expected = [.. data];
		using ISshPacketEncryptor encryptor = SshAesCtrCipher.Aes128.CreateEncryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16));
		using ISshPacketEncryptor independent = new AesCtrCipher().CreateEncryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16));

		encryptor.Encrypt(0, data.AsSpan(0, 2000), []);
		encryptor.Encrypt(1, data.AsSpan(2000), []);
		independent.Encrypt(0, expected, []);

		Assert.Equal(expected, data);
	}

	// The reader takes the length before it decrypts the packet, which has to leave the counter where it was.
	[Fact]
	[Trait("Case", "TC-CIPHER-013")]
	public async Task Packets_ComeBackAsTheyWereSent()
	{
		byte[][] payloads = [Payload(1), Payload(1019), Payload(5000), Payload(17)];
		byte[] wire = await PacketWire.WriteAsync(Protect, 0, payloads);
		SshPacketReader reader = PacketWire.Reader(wire, Unprotect);

		foreach (byte[] payload in payloads)
		{
			Assert.Equal(payload, await PacketWire.ReadAsync(reader));
		}
	}

	private static byte[] Payload(int length) =>
		[SshMessageNumbers.IGNORE, .. Enumerable.Range(1, length - 1).Select(static value => (byte)value)];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor and the MAC.")]
	private static void Unprotect(SshPacketReader reader)
	{
		SshAesCtrCipher cipher = SshAesCtrCipher.Aes128;
		SshHmacSha2 mac = SshHmacSha2.Sha256;
		reader.Protect(cipher, cipher.CreateDecryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16)), mac, mac.Create(_key));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The writer owns and disposes the encryptor and the MAC.")]
	private static void Protect(SshPacketWriter writer)
	{
		SshAesCtrCipher cipher = SshAesCtrCipher.Aes128;
		SshHmacSha2 mac = SshHmacSha2.Sha256;
		writer.Protect(cipher, cipher.CreateEncryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16)), mac, mac.Create(_key));
	}
}
