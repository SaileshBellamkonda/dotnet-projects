// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.IO.Pipelines;

using GoldBull.Ssh.Protocol.Algorithms;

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
	private const int HEADER_LENGTH = 5;
	private const int MINIMUM_PADDING = 4;
	private const int MINIMUM_PACKET = 16;
	private const int MINIMUM_ALIGNMENT = 8;

	private readonly PipeWriter _output;
	private readonly ISshRandom _random;
	private ISshCipherAlgorithm? _cipher;
	private ISshPacketEncryptor? _encryptor;
	private ISshMacAlgorithm? _macAlgorithm;
	private ISshMac? _mac;

	/// <summary>Initializes a new instance of the <see cref="SshPacketWriter"/> class.</summary>
	/// <param name="output">Where the packets go.</param>
	/// <param name="random">The source of the padding, or <see langword="null"/> for the library's.</param>
	/// <param name="firstSequenceNumber">The sequence number of the first packet written.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is <see langword="null"/>.</exception>
	public SshPacketWriter(PipeWriter output, ISshRandom? random = null, uint firstSequenceNumber = 0)
	{
		ArgumentNullException.ThrowIfNull(output);
		_output = output;
		_random = random ?? new SshSystemRandom();
		SequenceNumber = firstSequenceNumber;
	}

	/// <summary>Gets the sequence number of the next packet.</summary>
	/// <value>It counts every packet and wraps after 2^32 - 1.</value>
	public uint SequenceNumber { get; private set; }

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
	public void Protect(ISshCipherAlgorithm cipher, ISshPacketEncryptor encryptor, ISshMacAlgorithm? macAlgorithm = null, ISshMac? mac = null)
	{
		ArgumentNullException.ThrowIfNull(cipher);
		ArgumentNullException.ThrowIfNull(encryptor);
		Release();
		_cipher = cipher;
		_encryptor = encryptor;
		_macAlgorithm = mac is null ? null : macAlgorithm;
		_mac = macAlgorithm is null ? null : mac;
	}

	/// <summary>Writes one payload as a packet and flushes it.</summary>
	/// <param name="payload">The message number and its fields.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the packet is flushed.</returns>
	/// <exception cref="SshException">Thrown when the sequence number would wrap and that is refused.</exception>
	public async ValueTask WriteAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (RefuseSequenceWrap && SequenceNumber == uint.MaxValue)
		{
			throw new SshException("The sequence number would wrap in the first key exchange.") { DisconnectReason = SshDisconnectReason.ProtocolError };
		}

		Frame(payload.Span);
		SequenceNumber = unchecked(SequenceNumber + 1);
		await _output.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Numbers the next packet zero, as strict key exchange does after NEWKEYS.</summary>
	internal void RestartSequence() => SequenceNumber = 0;

	/// <summary>Gets the length of the latest packet on the wire, which the use of a key is counted in.</summary>
	internal int LastPacketLength { get; private set; }

	/// <summary>Disposes the keys in use. The writer is not used afterwards.</summary>
	internal void Release()
	{
		_encryptor?.Dispose();
		_mac?.Dispose();
		_encryptor = null;
		_mac = null;
	}

	/// <summary>Builds one packet, protected, in the buffer of the output.</summary>
	private void Frame(ReadOnlySpan<byte> payload)
	{
		int block = Math.Max(MINIMUM_ALIGNMENT, _cipher?.BlockSize ?? MINIMUM_ALIGNMENT);
		bool encryptThenMac = _mac is not null && _macAlgorithm!.EncryptThenMac;
		bool lengthIsAligned = !encryptThenMac && (_cipher?.AlignsLengthField ?? true);
		int unaligned = lengthIsAligned ? 0 : sizeof(uint);
		int unpadded = HEADER_LENGTH + payload.Length;
		int padding = block - ((unpadded - unaligned) % block);

		if (padding < MINIMUM_PADDING)
		{
			padding += block;
		}

		while (unpadded + padding < Math.Max(MINIMUM_PACKET, block))
		{
			padding += block;
		}

		if (TrafficPadding && padding <= byte.MaxValue)
		{
			Span<byte> choice = stackalloc byte[1];
			_random.Fill(choice);
			padding += block * (choice[0] % (((byte.MaxValue - padding) / block) + 1));
		}

		if (padding > byte.MaxValue)
		{
			throw new InvalidOperationException("The block size of the cipher does not allow the padding of a packet.");
		}

		int packetLength = unpadded + padding;
		int tagLength = _mac is not null ? _macAlgorithm!.TagLength : _cipher?.TagLength ?? 0;
		Span<byte> wire = _output.GetSpan(packetLength + tagLength)[..(packetLength + tagLength)];
		Span<byte> packet = wire[..packetLength];
		Span<byte> tag = wire[packetLength..];

		BinaryPrimitives.WriteUInt32BigEndian(packet, (uint)(packetLength - sizeof(uint)));
		packet[sizeof(uint)] = (byte)padding;
		payload.CopyTo(packet[HEADER_LENGTH..]);
		_random.Fill(packet[unpadded..]);

		if (_encryptor is not null)
		{
			try
			{
				if (_mac is null)
				{
					_encryptor.Encrypt(SequenceNumber, packet, tag);
				}
				else if (encryptThenMac)
				{
					_encryptor.Encrypt(SequenceNumber, packet[sizeof(uint)..], []);
					_mac.Compute(SequenceNumber, packet, tag);
				}
				else
				{
					// The MAC covers the packet as it is before encryption.
					_mac.Compute(SequenceNumber, packet, tag);
					_encryptor.Encrypt(SequenceNumber, packet, []);
				}
			}
			catch (Exception exception) when (exception is not SshException)
			{
				// A cipher or a MAC is a plug-in: whatever it throws, the packet has no protection that can be relied on.
				throw new SshException("A packet could not be protected.", exception) { DisconnectReason = SshDisconnectReason.MacError };
			}
		}

		_output.Advance(wire.Length);
		LastPacketLength = wire.Length;
	}
}
