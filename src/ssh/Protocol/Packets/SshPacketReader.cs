// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>
/// Reads the binary packets of one direction.
/// </summary>
/// <remarks>
/// <para>
/// Until <see cref="Protect"/> is called the packets are cleartext. A packet that cannot be accepted throws
/// <see cref="SshException"/> with the reason to disconnect with: <see cref="SshDisconnectReason.ProtocolError"/> for a
/// packet whose length travels in clear and is wrong, <see cref="SshDisconnectReason.MacError"/> for one that fails
/// authentication or whose encrypted length or padding is wrong. The length is checked against the limit as soon as it
/// is known and before the rest of the packet is waited for. An instance is used by one caller at a time.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6, 6.1 and 6.4; RFC 5647 section 7.2.
/// </para>
/// </remarks>
public sealed class SshPacketReader
{
	/// <summary>Initializes a new instance of the <see cref="SshPacketReader"/> class.</summary>
	/// <param name="input">The bytes of the direction.</param>
	/// <param name="limits">The bounds, of which the packet length applies here.</param>
	/// <param name="firstSequenceNumber">The sequence number of the first packet read.</param>
	/// <exception cref="ArgumentNullException">Thrown when a reference is <see langword="null"/>.</exception>
	public SshPacketReader(PipeReader input, SshLimits limits, uint firstSequenceNumber = 0) => throw new NotImplementedException();

	/// <summary>Gets the sequence number of the next packet.</summary>
	/// <value>It counts every packet and wraps after 2^32 - 1.</value>
	public uint SequenceNumber { get; }

	/// <summary>Gets or sets a value indicating whether a sequence number that would wrap ends the connection.</summary>
	/// <value>
	/// <see langword="true"/> while the first exchange under strict key exchange runs. A read that would take the number
	/// back to zero then throws with <see cref="SshDisconnectReason.ProtocolError"/>.
	/// </value>
	public bool RefuseSequenceWrap { get; set; }

	/// <summary>Takes new keys into use, from the next packet on.</summary>
	/// <param name="cipher">The negotiated cipher, which describes the framing.</param>
	/// <param name="decryptor">The decryptor made with the new keys; the reader disposes it.</param>
	/// <param name="macAlgorithm">The negotiated MAC, or <see langword="null"/> for a cipher that authenticates.</param>
	/// <param name="mac">The MAC made with the new key, or <see langword="null"/>; the reader disposes it.</param>
	/// <exception cref="ArgumentNullException">Thrown when the cipher or decryptor is <see langword="null"/>.</exception>
	public void Protect(ISshCipherAlgorithm cipher, ISshPacketDecryptor decryptor, ISshMacAlgorithm? macAlgorithm = null, ISshMac? mac = null) => throw new NotImplementedException();

	/// <summary>Reads the next packet.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the packet.</returns>
	/// <exception cref="SshException">Thrown when the packet cannot be accepted.</exception>
	/// <exception cref="SshDisconnectedException">
	/// Thrown with <see cref="SshDisconnectReason.ConnectionLost"/> when the input ends.
	/// </exception>
	public ValueTask<SshPacket> ReadAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
