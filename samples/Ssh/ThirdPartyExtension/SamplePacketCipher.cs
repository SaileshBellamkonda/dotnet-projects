// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// One direction of the sample cipher.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SamplePacketCipher : ISshPacketEncryptor, ISshPacketDecryptor
{
	private const int LengthFieldSize = 4;
	private const int NonceSize = 12;

	private readonly AesGcm _aes;
	private readonly byte[] _iv;

	/// <summary>Initializes a new instance of the <see cref="SamplePacketCipher"/> class.</summary>
	/// <param name="key">The key.</param>
	/// <param name="iv">The initial IV.</param>
	public SamplePacketCipher(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		_aes = new AesGcm(key, 16);
		_iv = iv.ToArray();
	}

	/// <inheritdoc/>
	public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
	{
		Span<byte> nonce = stackalloc byte[NonceSize];
		WriteNonce(sequenceNumber, nonce);

		Span<byte> body = packet[LengthFieldSize..];
		_aes.Encrypt(nonce, body, body, tag, packet[..LengthFieldSize]);
	}

	/// <inheritdoc/>
	public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) => BinaryPrimitives.ReadUInt32BigEndian(prefix);

	/// <inheritdoc/>
	public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
	{
		Span<byte> nonce = stackalloc byte[NonceSize];
		WriteNonce(sequenceNumber, nonce);

		Span<byte> body = packet[LengthFieldSize..];
		try
		{
			_aes.Decrypt(nonce, body, tag, body, packet[..LengthFieldSize]);
			return true;
		}
		catch (AuthenticationTagMismatchException)
		{
			return false;
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		CryptographicOperations.ZeroMemory(_iv);
		_aes.Dispose();
	}

	private void WriteNonce(uint sequenceNumber, Span<byte> nonce)
	{
		_iv.CopyTo(nonce);
		Span<byte> tail = nonce[^sizeof(uint)..];
		BinaryPrimitives.WriteUInt32BigEndian(tail, BinaryPrimitives.ReadUInt32BigEndian(tail) ^ sequenceNumber);
	}
}
