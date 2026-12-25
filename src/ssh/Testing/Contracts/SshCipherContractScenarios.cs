// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using static GoldBull.Ssh.Testing.Contracts.SshContractViolationException;

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>The scenarios every <see cref="ISshCipherAlgorithm"/> passes.</summary>
/// <remarks>
/// <para>
/// Packets are laid out and passed as the libraries do it. The scenarios cannot tell whether a cipher computes what
/// its specification says: check that with the specification's test vectors.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.
/// </para>
/// </remarks>
public static class SshCipherContractScenarios
{
	private const uint FIRST_SEQUENCE = 7;

	// Payload lengths, from the empty packet to one of many blocks.
	private static ReadOnlySpan<int> Payloads => [0, 1, 15, 16, 17, 255, 4096];

	/// <summary>Gets the scenarios.</summary>
	/// <value>The declaration, the round trip, secrecy, the copy of the key and the refusal of changed packets.</value>
	public static IReadOnlyList<SshContractScenario<ISshCipherAlgorithm>> All { get; } =
	[
		new("Declaration_IsConsistent", "A cipher declares a name, a key length and a block size, and a tag length exactly when it authenticates.", Declaration),
		new("Packets_InOrder_ComeBack", "A decryptor gives back the packets of an encryptor of the same key and IV, in order, with their lengths.", RoundTrip),
		new("Encrypted_Packets_AreNotInClear", "The bytes after the length are not sent as they were, and the same packet is not sent twice in the same form.", NotInClear),
		new("KeyAndIv_ZeroedAfterCreation_ChangeNothing", "An encryptor and a decryptor copy the key and the IV, which the caller then zeroes.", CopiesKey),
		new("ChangedPacket_IsRefused", "A cipher that authenticates refuses a packet in which a bit changed, on the way or in the tag.", Tampering),
	];

	private static Task Declaration(ISshCipherAlgorithm cipher, CancellationToken cancellationToken)
	{
		Require(IsName(cipher.Name), "The name is not 1 to 64 printable US-ASCII characters without space or comma.");
		Require(cipher.KeyLength > 0, "The key length is not positive.");
		Require(cipher.IvLength >= 0, "The IV length is negative.");
		Require(cipher.BlockSize > 0, "The block size is not positive.");
		Require(
			cipher.MacMode == SshCipherMacMode.Separate ? cipher.TagLength == 0 : cipher.TagLength > 0,
			"A cipher has a tag exactly when it authenticates.");

		return Task.CompletedTask;
	}

	private static Task RoundTrip(ISshCipherAlgorithm cipher, CancellationToken cancellationToken)
	{
		(byte[] key, byte[] iv) = Secrets(cipher);
		using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, iv);
		using ISshPacketDecryptor decryptor = cipher.CreateDecryptor(key, iv);
		Exchange(cipher, encryptor, decryptor);

		return Task.CompletedTask;
	}

	private static Task NotInClear(ISshCipherAlgorithm cipher, CancellationToken cancellationToken)
	{
		(byte[] key, byte[] iv) = Secrets(cipher);
		using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, iv);
		byte[] plain = Packet(cipher, 256);
		byte[] first = [.. plain];
		byte[] second = [.. plain];
		byte[] tag = new byte[cipher.TagLength];

		encryptor.Encrypt(FIRST_SEQUENCE, first, tag);
		encryptor.Encrypt(FIRST_SEQUENCE + 1, second, tag);

		Require(!first.AsSpan(sizeof(uint)).SequenceEqual(plain.AsSpan(sizeof(uint))), "The packet is unchanged by encryption.");
		Require(!first.AsSpan(sizeof(uint)).SequenceEqual(second.AsSpan(sizeof(uint))), "Two equal packets are encrypted alike.");

		return Task.CompletedTask;
	}

	private static Task CopiesKey(ISshCipherAlgorithm cipher, CancellationToken cancellationToken)
	{
		(byte[] key, byte[] iv) = Secrets(cipher);
		byte[] otherKey = [.. key];
		byte[] otherIv = [.. iv];
		using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, iv);
		using ISshPacketDecryptor decryptor = cipher.CreateDecryptor(otherKey, otherIv);
		CryptographicOperations.ZeroMemory(key);
		CryptographicOperations.ZeroMemory(iv);
		RandomNumberGenerator.Fill(otherKey);
		RandomNumberGenerator.Fill(otherIv);
		Exchange(cipher, encryptor, decryptor);

		return Task.CompletedTask;
	}

	private static Task Tampering(ISshCipherAlgorithm cipher, CancellationToken cancellationToken)
	{
		if (cipher.MacMode == SshCipherMacMode.Separate)
		{
			return Task.CompletedTask;
		}

		byte[] plain = Packet(cipher, 64);
		List<(string What, int Offset, bool InTag)> changes =
		[
			("the first byte after the length", sizeof(uint), false),
			("the last byte of the packet", plain.Length - 1, false),
			("the first byte of the tag", 0, true),
			("the last byte of the tag", cipher.TagLength - 1, true),
		];

		if (cipher.LengthEncoding == SshPacketLengthEncoding.Clear)
		{
			// The lowest bit of the length, which is authenticated though not encrypted.
			changes.Add(("the length field", sizeof(uint) - 1, false));
		}

		foreach ((string what, int offset, bool inTag) in changes)
		{
			(byte[] key, byte[] iv) = Secrets(cipher);
			using ISshPacketEncryptor encryptor = cipher.CreateEncryptor(key, iv);
			using ISshPacketDecryptor decryptor = cipher.CreateDecryptor(key, iv);
			byte[] packet = [.. plain];
			byte[] tag = new byte[cipher.TagLength];
			encryptor.Encrypt(FIRST_SEQUENCE, packet, tag);
			(inTag ? tag : packet)[offset] ^= 1;

			if (cipher.LengthEncoding != SshPacketLengthEncoding.Clear)
			{
				_ = decryptor.ReadPacketLength(FIRST_SEQUENCE, packet.AsSpan(0, PrefixLength(cipher)));
			}

			Require(!decryptor.TryDecrypt(FIRST_SEQUENCE, packet, tag), $"A packet with a changed bit in {what} is accepted.");
		}

		return Task.CompletedTask;
	}

	private static void Exchange(ISshCipherAlgorithm cipher, ISshPacketEncryptor encryptor, ISshPacketDecryptor decryptor)
	{
		uint sequence = FIRST_SEQUENCE;

		foreach (int payload in Payloads)
		{
			byte[] plain = Packet(cipher, payload);
			byte[] packet = [.. plain];
			byte[] tag = new byte[cipher.TagLength];
			encryptor.Encrypt(sequence, packet, tag);

			if (cipher.LengthEncoding == SshPacketLengthEncoding.Clear)
			{
				Require(packet.AsSpan(0, sizeof(uint)).SequenceEqual(plain.AsSpan(0, sizeof(uint))), "A length that travels in clear is changed.");
			}
			else
			{
				uint length = decryptor.ReadPacketLength(sequence, packet.AsSpan(0, PrefixLength(cipher)));
				Require(length == plain.Length - sizeof(uint), $"The length of a packet with {payload} bytes of payload is read as {length}.");
			}

			Require(decryptor.TryDecrypt(sequence, packet, tag), $"A packet with {payload} bytes of payload is refused.");
			Require(packet.AsSpan().SequenceEqual(plain), $"A packet with {payload} bytes of payload does not come back as it was sent.");
			sequence++;
		}
	}

	private static int Block(ISshCipherAlgorithm cipher) => Math.Max(cipher.BlockSize, 8);

	private static int PrefixLength(ISshCipherAlgorithm cipher) =>
		cipher.LengthEncoding == SshPacketLengthEncoding.EncryptedSeparately ? sizeof(uint) : Block(cipher);

	// Length, padding length, payload and at least four bytes of padding, aligned as the cipher declares.
	private static byte[] Packet(ISshCipherAlgorithm cipher, int payload)
	{
		int block = Block(cipher);
		int counted = (cipher.AlignsLengthField ? sizeof(uint) : 0) + 1 + payload;
		int padding = block - (counted % block);

		while (padding < 4 || sizeof(uint) + 1 + payload + padding < Math.Max(16, block))
		{
			padding += block;
		}

		byte[] packet = new byte[sizeof(uint) + 1 + payload + padding];
		BinaryPrimitives.WriteUInt32BigEndian(packet, (uint)(packet.Length - sizeof(uint)));
		packet[sizeof(uint)] = checked((byte)padding);
		RandomNumberGenerator.Fill(packet.AsSpan(sizeof(uint) + 1));

		return packet;
	}

	private static (byte[] Key, byte[] Iv) Secrets(ISshCipherAlgorithm cipher) =>
		(RandomNumberGenerator.GetBytes(cipher.KeyLength), RandomNumberGenerator.GetBytes(cipher.IvLength));

	internal static bool IsName(string? name) =>
		name is { Length: > 0 and <= 64 } && name.All(static character => character is > ' ' and <= '~' and not ',');
}
