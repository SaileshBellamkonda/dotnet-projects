// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// One AES-GCM direction as the peer computes it with <see cref="AesGcm"/> of the .NET class library (RFC 5647 sections
/// 5.2, 7.1 and 7.3): the length is clear and authenticated, the invocation counter counts from the IV.
/// </summary>
internal sealed class GcmPeer(byte[] key, byte[] iv) : IDisposable
{
	private const int TAG = 16;
	private const int BLOCK = 16;

	private readonly AesGcm _gcm = new(key, TAG);
	private readonly byte[] _nonce = [.. iv];

	/// <summary>Protects a payload as the next packet.</summary>
	public byte[] Seal(ReadOnlySpan<byte> payload)
	{
		int padding = BLOCK - ((1 + payload.Length) % BLOCK);
		padding += padding < 4 ? BLOCK : 0;
		byte[] plain = new byte[1 + payload.Length + padding];
		plain[0] = (byte)padding;
		payload.CopyTo(plain.AsSpan(1));
		byte[] wire = new byte[sizeof(uint) + plain.Length + TAG];
		BinaryPrimitives.WriteUInt32BigEndian(wire, (uint)plain.Length);
		_gcm.Encrypt(_nonce, plain, wire.AsSpan(sizeof(uint), plain.Length), wire.AsSpan(wire.Length - TAG), wire.AsSpan(0, sizeof(uint)));
		Advance();

		return wire;
	}

	/// <summary>Takes the next packet, length and tag included, and returns its payload.</summary>
	public byte[] Open(ReadOnlySpan<byte> wire)
	{
		byte[] plain = new byte[wire.Length - sizeof(uint) - TAG];
		_gcm.Decrypt(_nonce, wire.Slice(sizeof(uint), plain.Length), wire[^TAG..], plain, wire[..sizeof(uint)]);
		Advance();

		return plain[1..^plain[0]];
	}

	public async Task<byte[]> ReadAsync(PeerSession session)
	{
		byte[] length = await session.Peer.ReadBytesAsync(sizeof(uint), session.Token);
		byte[] rest = await session.Peer.ReadBytesAsync((int)BinaryPrimitives.ReadUInt32BigEndian(length) + TAG, session.Token);

		return Open((byte[])[.. length, .. rest]);
	}

	public ValueTask SendAsync(PeerSession session, ReadOnlySpan<byte> payload) => session.Peer.SendBytesAsync(Seal(payload), session.Token);

	public void Dispose() => _gcm.Dispose();

	// The last eight bytes of the nonce are the invocation counter.
	private void Advance() =>
		BinaryPrimitives.WriteUInt64BigEndian(_nonce.AsSpan(4), unchecked(BinaryPrimitives.ReadUInt64BigEndian(_nonce.AsSpan(4)) + 1));
}
