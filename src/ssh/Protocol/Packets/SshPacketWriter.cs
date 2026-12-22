// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipelines;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>
/// Writes the binary packets of one direction.
/// </summary>
/// <remarks>
/// <para>
/// Until <see cref="Protect"/> is called the packets are cleartext. Each packet gets random padding of 4 to 255 bytes
/// that aligns it to eight bytes or the cipher block size, whichever is larger. An instance is used by one caller at a
/// time.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6 and 6.4; RFC 4251 section 9.3.9 for the padding against traffic analysis.
/// </para>
/// </remarks>
public sealed class SshPacketWriter
{
	/// <summary>Initializes a new instance of the <see cref="SshPacketWriter"/> class.</summary>
	/// <param name="output">Where the packets go.</param>
	/// <param name="random">The source of the padding, or <see langword="null"/> for the library's.</param>
	/// <param name="firstSequenceNumber">The sequence number of the first packet written.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is <see langword="null"/>.</exception>
	public SshPacketWriter(PipeWriter output, ISshRandom? random = null, uint firstSequenceNumber = 0) => throw new NotImplementedException();

	/// <summary>Gets the sequence number of the next packet.</summary>
	/// <value>It counts every packet and wraps after 2^32 - 1.</value>
	public uint SequenceNumber { get; }

	/// <summary>Gets or sets a value indicating whether packets get more padding than they need, in varying amounts.</summary>
	/// <value><see langword="false"/> by default: the least padding.</value>
	public bool TrafficPadding { get; set; }

	/// <summary>Gets or sets a value indicating whether a sequence number that would wrap ends the connection.</summary>
	/// <value>
	/// <see langword="true"/> while the first exchange under strict key exchange runs. A write that would take the number
	/// back to zero then throws with <see cref="SshDisconnectReason.ProtocolError"/>.
	/// </value>
	public bool RefuseSequenceWrap { get; set; }

	/// <summary>Takes new keys into use, from the next packet on.</summary>
	/// <param name="cipher">The negotiated cipher, which describes the framing.</param>
	/// <param name="encryptor">The encryptor made with the new keys; the writer disposes it.</param>
	/// <param name="macAlgorithm">The negotiated MAC, or <see langword="null"/> for a cipher that authenticates.</param>
	/// <param name="mac">The MAC made with the new key, or <see langword="null"/>; the writer disposes it.</param>
	/// <exception cref="ArgumentNullException">Thrown when the cipher or encryptor is <see langword="null"/>.</exception>
	public void Protect(ISshCipherAlgorithm cipher, ISshPacketEncryptor encryptor, ISshMacAlgorithm? macAlgorithm = null, ISshMac? mac = null) => throw new NotImplementedException();

	/// <summary>Writes one payload as a packet and flushes it.</summary>
	/// <param name="payload">The message number and its fields.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the packet is flushed.</returns>
	/// <exception cref="SshException">Thrown when the sequence number would wrap and that is refused.</exception>
	public ValueTask WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
