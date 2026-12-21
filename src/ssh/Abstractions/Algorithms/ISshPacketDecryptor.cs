// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// Decrypts the packets one side receives under one set of keys.
/// </summary>
/// <remarks>
/// <para>
/// An instance belongs to one direction of one connection and is used by one thread at a time. For each packet, in the
/// order they arrive, it gets at most one call of <see cref="ReadPacketLength"/> and then one call of
/// <see cref="TryDecrypt"/>. New keys get a new instance.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.3; RFC 5647 section 7; draft-ietf-sshm-chacha20-poly1305-04 section 7.
/// </para>
/// </remarks>
public interface ISshPacketDecryptor : IDisposable
{
	/// <summary>Reads the length of a packet before the rest of it has arrived.</summary>
	/// <param name="sequenceNumber">The sequence number of the packet.</param>
	/// <param name="prefix">
	/// The first bytes of the packet as received: one block when the length is encrypted with the packet, four bytes
	/// when it is encrypted separately. They are passed to <see cref="TryDecrypt"/> again unchanged.
	/// </param>
	/// <returns>The value of the length field. It is not authenticated yet; the caller checks it against its limit.</returns>
	/// <remarks>
	/// Not called when the length travels in clear.
	/// </remarks>
	uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix);

	/// <summary>Authenticates, where the cipher does, and decrypts a packet in place.</summary>
	/// <param name="sequenceNumber">The sequence number of the packet.</param>
	/// <param name="packet">
	/// The same region <see cref="ISshPacketEncryptor.Encrypt"/> produced, without the tag. The buffer is not used after
	/// the call returns.
	/// </param>
	/// <param name="tag">The received tag; empty for a cipher that does not authenticate.</param>
	/// <returns>
	/// <see langword="true"/> with the whole region in clear. <see langword="false"/> when authentication fails; no
	/// plaintext is then released, the caller discards the buffer and the connection ends.
	/// </returns>
	/// <remarks>
	/// Specification: RFC 5647 section 4.2.
	/// </remarks>
	bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag);
}
