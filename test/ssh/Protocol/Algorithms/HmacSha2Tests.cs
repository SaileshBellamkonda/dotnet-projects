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
/// The HMAC-SHA-2 MACs over packets (RFC 4253 section 6.4; RFC 6668 section 2). Expected tags come from the .NET HMAC
/// classes, and encrypted packets use the counter mode of the tests, which these MAC cases do not judge.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HmacSha2Tests
{
	private static readonly byte[] _key = [.. Enumerable.Range(1, 64).Select(static value => (byte)value)];
	private static readonly byte[] _other = [.. Enumerable.Range(101, 64).Select(static value => (byte)value)];

	[Fact]
	[Trait("Case", "TC-MAC-002")]
	public async Task Tag_CoversTheSequenceNumberAndThePacket()
	{
		byte[] wire = await PacketWire.WriteAsync(Clear, 0, Payload(1), Payload(2), Payload(3));
		int offset = 0;

		for (uint sequenceNumber = 0; sequenceNumber < 3; sequenceNumber++)
		{
			int packet = 4 + (int)BinaryPrimitives.ReadUInt32BigEndian(wire.AsSpan(offset));

			Assert.Equal(Expected(sequenceNumber, wire.AsSpan(offset, packet)), wire.AsSpan(offset + packet, 32).ToArray());
			offset += packet + 32;
		}

		Assert.Equal(wire.Length, offset);
	}

	[Fact]
	[Trait("Case", "TC-MAC-003")]
	public async Task Tag_GoesUnencryptedAfterTheCiphertext()
	{
		byte[] wire = await PacketWire.WriteAsync(static writer => Encrypted(writer, SshHmacSha2.Sha512, _key), 0, Payload(20));
		byte[] packet = wire[..^64];
		using ISshPacketDecryptor independent = new AesCtrCipher().CreateDecryptor(_key.AsSpan(0, 16), _key.AsSpan(16, 16));

		Assert.NotEqual((uint)(packet.Length - 4), BinaryPrimitives.ReadUInt32BigEndian(packet));
		Assert.True(independent.TryDecrypt(0, packet, []));

		Assert.Equal(HMACSHA512.HashData(_key, (byte[])[0, 0, 0, 0, .. packet]), wire[^64..]);
	}

	[Theory]
	[InlineData(256)]
	[InlineData(512)]
	[Trait("Case", "TC-MAC-004")]
	public async Task EachDigest_VerifiesInBothDirections(int size)
	{
		SshHmacSha2 mac = size == 256 ? SshHmacSha2.Sha256 : SshHmacSha2.Sha512;

		foreach (byte[] key in (byte[][])[_key, _other])
		{
			byte[] wire = await PacketWire.WriteAsync(writer => Encrypted(writer, mac, key), 0, Payload(10), Payload(300));
			SshPacketReader reader = PacketWire.Reader(wire, target => Decrypted(target, mac, key));

			Assert.Equal(Payload(10), await PacketWire.ReadAsync(reader));
			Assert.Equal(Payload(300), await PacketWire.ReadAsync(reader));
		}
	}

	[Fact]
	[Trait("Case", "TC-MAC-005")]
	public async Task PacketReflectedToTheOtherDirection_Fails()
	{
		byte[] wire = await PacketWire.WriteAsync(Clear, 0, Payload(8));
		SshPacketReader reader = PacketWire.Reader(wire, target => ClearRead(target, _other));

		await PacketWire.RefusedAsync(reader, SshDisconnectReason.MacError);
	}

	[Theory]
	[InlineData(3, 0x20)]
	[InlineData(4, 0x01)]
	[InlineData(6, 0x01)]
	[InlineData(31, 0x01)]
	[Trait("Case", "TC-MAC-007")]
	public async Task AlteredPacket_IsAMacError(int index, int bit)
	{
		// The first packet is 32 bytes: the length, the padding length, 20 bytes of payload and the padding.
		byte[] wire = await PacketWire.WriteAsync(static writer => Encrypted(writer, SshHmacSha2.Sha256, _key), 0, Payload(20), Payload(20));
		wire[index] ^= (byte)bit;

		await PacketWire.RefusedAsync(
			PacketWire.Reader(wire, static reader => Decrypted(reader, SshHmacSha2.Sha256, _key)),
			SshDisconnectReason.MacError);
	}

	[Theory]
	[InlineData(new[] { 0, 0 }, 1)]
	[InlineData(new[] { 0, 2 }, 1)]
	[InlineData(new[] { 1, 0 }, 0)]
	[Trait("Case", "TC-MAC-008")]
	public async Task ReplayedDroppedOrSwappedPacket_IsAMacError(int[] order, int accepted)
	{
		ArgumentNullException.ThrowIfNull(order);
		byte[] wire = await PacketWire.WriteAsync(Clear, 0, Payload(8), Payload(8), Payload(8));
		byte[][] packets = Split(wire);
		byte[] received = [.. order.SelectMany(index => packets[index])];
		SshPacketReader reader = PacketWire.Reader(received, target => ClearRead(target, _key));

		for (int index = 0; index < accepted; index++)
		{
			await PacketWire.ReadAsync(reader);
		}

		await PacketWire.RefusedAsync(reader, SshDisconnectReason.MacError);
	}

	[Fact]
	[Trait("Case", "TC-MAC-009")]
	public async Task SequenceNumber_WrapsInTheTag()
	{
		uint[] numbers = [0xfffffffe, 0xffffffff, 0];
		byte[] wire = await PacketWire.WriteAsync(Clear, numbers[0], Payload(8), Payload(8), Payload(8));
		byte[][] packets = Split(wire);
		SshPacketReader reader = PacketWire.Reader(wire, target => ClearRead(target, _key), numbers[0]);

		for (int index = 0; index < 3; index++)
		{
			Assert.Equal(Expected(numbers[index], packets[index].AsSpan(0, packets[index].Length - 32)), packets[index][^32..]);
			Assert.Equal(Payload(8), await PacketWire.ReadAsync(reader));
		}
	}

	[Fact]
	[Trait("Case", "TC-MAC-010")]
	public async Task TruncatedTag_IsALostConnection()
	{
		byte[] wire = await PacketWire.WriteAsync(Clear, 0, Payload(8));
		SshPacketReader reader = PacketWire.Reader(wire[..^1], target => ClearRead(target, _key));

		await PacketWire.RefusedAsync(reader, SshDisconnectReason.ConnectionLost);
	}

	[Fact]
	[Trait("Case", "TC-MAC-015")]
	public async Task WrongFirstOrLastByte_IsRejectedTheSameWay()
	{
		List<string> messages = [];

		foreach (int fromEnd in (int[])[32, 1])
		{
			byte[] wire = await PacketWire.WriteAsync(Clear, 0, Payload(8));
			wire[^fromEnd] ^= 1;
			SshPacketReader reader = PacketWire.Reader(wire, target => ClearRead(target, _key));

			messages.Add((await PacketWire.RefusedAsync(reader, SshDisconnectReason.MacError)).Message);
		}

		Assert.Equal(messages[0], messages[1]);
	}

	/// <summary>Cuts clear packets with a tag of 32 bytes apart by their length fields.</summary>
	private static byte[][] Split(byte[] wire)
	{
		List<byte[]> packets = [];

		for (int offset = 0; offset < wire.Length; offset += packets[^1].Length)
		{
			packets.Add(wire.AsSpan(offset, 4 + (int)BinaryPrimitives.ReadUInt32BigEndian(wire.AsSpan(offset)) + 32).ToArray());
		}

		return [.. packets];
	}

	private static byte[] Payload(int length) => [SshMessageNumbers.IGNORE, .. new byte[length - 1]];

	private static byte[] Expected(uint sequenceNumber, ReadOnlySpan<byte> packet)
	{
		byte[] data = new byte[sizeof(uint) + packet.Length];
		BinaryPrimitives.WriteUInt32BigEndian(data, sequenceNumber);
		packet.CopyTo(data.AsSpan(sizeof(uint)));

		return HMACSHA256.HashData(_key.AsSpan(0, 32), data);
	}

	/// <summary>A cipher that changes nothing, with HMAC-SHA-256 under the first key.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The writer owns and disposes the encryptor and the MAC.")]
	private static void Clear(SshPacketWriter writer)
	{
		PlainCipher cipher = new(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate };
		SshHmacSha2 mac = SshHmacSha2.Sha256;
		writer.Protect(cipher, cipher.CreateEncryptor(_key.AsSpan(0, 16), _key.AsSpan(0, 8)), mac, mac.Create(_key.AsSpan(0, 32)));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor and the MAC.")]
	private static void ClearRead(SshPacketReader reader, byte[] key)
	{
		PlainCipher cipher = new(TestRegistry.CIPHER) { MacMode = SshCipherMacMode.Separate };
		SshHmacSha2 mac = SshHmacSha2.Sha256;
		reader.Protect(cipher, cipher.CreateDecryptor(key.AsSpan(0, 16), key.AsSpan(0, 8)), mac, mac.Create(key.AsSpan(0, 32)));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The writer owns and disposes the encryptor and the MAC.")]
	private static void Encrypted(SshPacketWriter writer, SshHmacSha2 mac, byte[] key)
	{
		AesCtrCipher cipher = new();
		writer.Protect(cipher, cipher.CreateEncryptor(key.AsSpan(0, 16), key.AsSpan(16, 16)), mac, mac.Create(key.AsSpan(0, mac.KeyLength)));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader owns and disposes the decryptor and the MAC.")]
	private static void Decrypted(SshPacketReader reader, SshHmacSha2 mac, byte[] key)
	{
		AesCtrCipher cipher = new();
		reader.Protect(cipher, cipher.CreateDecryptor(key.AsSpan(0, 16), key.AsSpan(16, 16)), mac, mac.Create(key.AsSpan(0, mac.KeyLength)));
	}
}
