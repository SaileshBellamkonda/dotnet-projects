// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// Encrypts the packets one side sends under one set of keys.
/// </summary>
/// <remarks>
/// <para>
/// An instance belongs to one direction of one connection and is used by one thread at a time. It is called once per
/// packet, in the order the packets are sent, and can carry an IV or a counter from one to the next. New keys get a
/// new instance.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.3; RFC 5647 section 7.
/// </para>
/// </remarks>
public interface ISshPacketEncryptor : IDisposable
{
	/// <summary>Encrypts a packet in place.</summary>
	/// <param name="sequenceNumber">The sequence number of the packet.</param>
	/// <param name="packet">
	/// The bytes to protect: the length field, the padding length, the payload and the padding. With a MAC that
	/// encrypts first then authenticates, the region starts after the length field. A cipher with
	/// <see cref="SshPacketLengthEncoding.Clear"/> authenticates the length field and leaves it unchanged. The buffer
	/// is not used after the call returns.
	/// </param>
	/// <param name="tag">
	/// Receives the authentication tag, <see cref="ISshCipherAlgorithm.TagLength"/> bytes; empty for a cipher that does
	/// not authenticate.
	/// </param>
	void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag);
}
