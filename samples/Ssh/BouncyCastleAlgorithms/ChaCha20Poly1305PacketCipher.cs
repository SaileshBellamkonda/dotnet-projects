// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Macs;
using Org.BouncyCastle.Crypto.Parameters;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// One direction of <c>chacha20-poly1305</c>: draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7.
/// </para>
/// </remarks>
internal sealed class ChaCha20Poly1305PacketCipher : ISshPacketEncryptor, ISshPacketDecryptor
{
	private const int LengthFieldSize = 4;
	private const int ChaChaKeySize = 32;
	private const int ChaChaBlockSize = 64;
	private const int TagSize = 16;

	private readonly byte[] _payloadKey;
	private readonly byte[] _lengthKey;

	/// <summary>Initializes a new instance of the <see cref="ChaCha20Poly1305PacketCipher"/> class.</summary>
	/// <param name="key">The 64 bytes of key material: K_1, which protects the payload, then K_2, the length.</param>
	public ChaCha20Poly1305PacketCipher(ReadOnlySpan<byte> key)
	{
		_payloadKey = key[..ChaChaKeySize].ToArray();
		_lengthKey = key[ChaChaKeySize..].ToArray();
	}

	/// <inheritdoc/>
	public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
	{
		ChaChaEngine length = CreateStream(_lengthKey, sequenceNumber);
		length.ProcessBytes(packet[..LengthFieldSize], packet[..LengthFieldSize]);

		ChaChaEngine payload = CreatePayloadStream(sequenceNumber, out byte[] macKey);
		payload.ProcessBytes(packet[LengthFieldSize..], packet[LengthFieldSize..]);
		ComputeTag(macKey, packet, tag);
	}

	/// <inheritdoc/>
	public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix)
	{
		Span<byte> length = stackalloc byte[LengthFieldSize];
		CreateStream(_lengthKey, sequenceNumber).ProcessBytes(prefix[..LengthFieldSize], length);
		return BinaryPrimitives.ReadUInt32BigEndian(length);
	}

	/// <inheritdoc/>
	public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
	{
		ChaChaEngine payload = CreatePayloadStream(sequenceNumber, out byte[] macKey);

		// The tag is over the ciphertext and is checked before anything is decrypted.
		Span<byte> expected = stackalloc byte[TagSize];
		ComputeTag(macKey, packet, expected);
		if (!CryptographicOperations.FixedTimeEquals(expected, tag))
		{
			return false;
		}

		CreateStream(_lengthKey, sequenceNumber).ProcessBytes(packet[..LengthFieldSize], packet[..LengthFieldSize]);
		payload.ProcessBytes(packet[LengthFieldSize..], packet[LengthFieldSize..]);
		return true;
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		CryptographicOperations.ZeroMemory(_payloadKey);
		CryptographicOperations.ZeroMemory(_lengthKey);
	}

	// The nonce is the sequence number as a 64-bit big-endian integer; the block counter starts at 0.
	private static ChaChaEngine CreateStream(byte[] key, uint sequenceNumber)
	{
		byte[] nonce = new byte[sizeof(ulong)];
		BinaryPrimitives.WriteUInt64BigEndian(nonce, sequenceNumber);
		ChaChaEngine engine = new();
		engine.Init(forEncryption: true, new ParametersWithIV(new KeyParameter(key), nonce));
		return engine;
	}

	private static void ComputeTag(byte[] macKey, ReadOnlySpan<byte> data, Span<byte> tag)
	{
		Poly1305 mac = new();
		mac.Init(new KeyParameter(macKey));
		mac.BlockUpdate(data);
		mac.DoFinal(tag);
		CryptographicOperations.ZeroMemory(macKey);
	}

	// Block 0 of the K_1 stream gives the Poly1305 key; using up the whole block leaves the stream at block 1.
	private ChaChaEngine CreatePayloadStream(uint sequenceNumber, out byte[] macKey)
	{
		ChaChaEngine engine = CreateStream(_payloadKey, sequenceNumber);
		Span<byte> block = stackalloc byte[ChaChaBlockSize];
		block.Clear();
		engine.ProcessBytes(block, block);
		macKey = block[..ChaChaKeySize].ToArray();
		CryptographicOperations.ZeroMemory(block);
		return engine;
	}
}
