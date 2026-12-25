// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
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
/// Under a cipher whose length is encrypted apart and left out of the alignment, a <c>packet_length</c> of 8 is accepted,
/// 4 bytes under the smallest packet of RFC 4253 section 6; <see cref="SshPacketWriter"/> never sends one.
/// </para>
/// <para>
/// Under a cipher that exposes its next IV, as CBC does, a failure is thrown only after as many bytes as the longest
/// packet has were taken or the input ended, so that the number taken does not show what an encrypted length came to.
/// Every read after it fails the same way.
/// </para>
/// <para>
/// Specification: RFC 4251 section 9.3.1; RFC 4253 sections 6, 6.1 and 6.4; RFC 5647 section 7.2.
/// </para>
/// </remarks>
public sealed class SshPacketReader
{
	private const int HEADER_LENGTH = 5;
	private const int MINIMUM_PADDING = 4;
	private const int MINIMUM_PACKET = 16;
	private const int MINIMUM_ALIGNMENT = 8;
	// Gaps TRN-G5, TRN-G29.
	private const int REQUIRED_PACKET_SIZE = 35000;

	private readonly PipeReader _input;
	private readonly SshLimits _limits;
	private ISshCipherAlgorithm? _cipher;
	private ISshPacketDecryptor? _decryptor;
	private ISshMacAlgorithm? _macAlgorithm;
	private ISshMac? _mac;
	private uint? _pendingLength;

	// A failure that is held back under CBC, the bytes of the failed packet, and what is left to take before saying so.
	private SshException? _refusal;
	private int _taken;
	private long _unread;

	/// <summary>Initializes a new instance of the <see cref="SshPacketReader"/> class.</summary>
	/// <param name="input">The bytes of the direction.</param>
	/// <param name="limits">The bounds, of which the packet length applies here.</param>
	/// <param name="firstSequenceNumber">The sequence number of the first packet read.</param>
	/// <exception cref="ArgumentNullException">Thrown when a reference is <see langword="null"/>.</exception>
	public SshPacketReader(PipeReader input, SshLimits limits, uint firstSequenceNumber = 0)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(limits);
		_input = input;
		_limits = limits;
		SequenceNumber = firstSequenceNumber;
	}

	/// <summary>Gets the sequence number of the next packet.</summary>
	/// <value>It counts every packet and wraps after 2^32 - 1.</value>
	public uint SequenceNumber { get; private set; }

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
	public void Protect(ISshCipherAlgorithm cipher, ISshPacketDecryptor decryptor, ISshMacAlgorithm? macAlgorithm = null, ISshMac? mac = null)
	{
		ArgumentNullException.ThrowIfNull(cipher);
		ArgumentNullException.ThrowIfNull(decryptor);
		Release();
		_cipher = cipher;
		_decryptor = decryptor;
		_macAlgorithm = mac is null ? null : macAlgorithm;
		_mac = macAlgorithm is null ? null : mac;
	}

	/// <summary>Reads the next packet.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the packet.</returns>
	/// <exception cref="SshException">Thrown when the packet cannot be accepted.</exception>
	/// <exception cref="SshDisconnectedException">
	/// Thrown with <see cref="SshDisconnectReason.ConnectionLost"/> when the input ends.
	/// </exception>
	public async ValueTask<SshPacket> ReadAsync(CancellationToken cancellationToken = default)
	{
		if (_refusal is null)
		{
			try
			{
				return await ReadPacketAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (SshException failure) when (HidesLength && failure.DisconnectReason == SshDisconnectReason.MacError)
			{
				_refusal = failure;
				_unread = Math.Max(REQUIRED_PACKET_SIZE, _limits.MaximumPacketLength) - _taken;
			}
		}

		await DiscardAsync(cancellationToken).ConfigureAwait(false);

		throw _refusal;
	}

	private bool HidesLength =>
		_cipher is { ExposesNextIv: true, LengthEncoding: SshPacketLengthEncoding.EncryptedWithPacket } && _macAlgorithm?.EncryptThenMac != true;

	// Drops what is left of the longest packet, or what comes before the input ends.
	private async ValueTask DiscardAsync(CancellationToken cancellationToken)
	{
		while (_unread > 0)
		{
			ReadResult result;

			try
			{
				result = await _input.ReadAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (IOException)
			{
				return;
			}

			long taken = Math.Min(result.Buffer.Length, _unread);
			_input.AdvanceTo(result.Buffer.GetPosition(taken));
			_unread -= taken;

			if (result.IsCompleted)
			{
				return;
			}
		}
	}

	private async ValueTask<SshPacket> ReadPacketAsync(CancellationToken cancellationToken)
	{
		_taken = 0;

		if (RefuseSequenceWrap && SequenceNumber == uint.MaxValue)
		{
			throw Refused(SshDisconnectReason.ProtocolError);
		}

		int block = Math.Max(MINIMUM_ALIGNMENT, _cipher?.BlockSize ?? MINIMUM_ALIGNMENT);
		int tagLength = _mac is not null ? _macAlgorithm!.TagLength : _cipher?.TagLength ?? 0;

		if (_pendingLength is null)
		{
			_pendingLength = await ReadLengthAsync(block, tagLength, cancellationToken).ConfigureAwait(false);
		}

		// The length passed the limit, so this is all the memory the peer can ask for.
		int total = checked(sizeof(uint) + (int)_pendingLength.Value + tagLength);
		ReadOnlySequence<byte> buffer = await ReadAtLeastAsync(total, cancellationToken).ConfigureAwait(false);
		byte[] packet = new byte[total];
		buffer.Slice(0, total).CopyTo(packet);
		_input.AdvanceTo(buffer.GetPosition(total));
		_pendingLength = null;
		_taken = total;

		LastPacketLength = total;

		return Open(packet, total - tagLength);
	}

	/// <summary>Expects the next packet to be number zero, as strict key exchange does after NEWKEYS.</summary>
	internal void RestartSequence() => SequenceNumber = 0;

	/// <summary>Gets the length of the latest packet on the wire, which the use of a key is counted in.</summary>
	internal int LastPacketLength { get; private set; }

	/// <summary>Disposes the keys in use. The reader is not used afterwards.</summary>
	internal void Release()
	{
		_decryptor?.Dispose();
		_mac?.Dispose();
		_decryptor = null;
		_mac = null;
	}

	private uint DecryptLength(ReadOnlySpan<byte> prefix)
	{
		try
		{
			return _decryptor!.ReadPacketLength(SequenceNumber, prefix);
		}
		catch (Exception exception) when (exception is not SshException)
		{
			throw new SshException("A packet length could not be read.", exception) { DisconnectReason = SshDisconnectReason.MacError };
		}
	}

	private bool Authenticate(Span<byte> body, ReadOnlySpan<byte> tag)
	{
		if (_mac is null)
		{
			return _decryptor!.TryDecrypt(SequenceNumber, body, tag);
		}

		if (_macAlgorithm!.EncryptThenMac)
		{
			// Nothing is decrypted that has not been shown to be authentic.
			return _mac.Verify(SequenceNumber, body, tag) && _decryptor!.TryDecrypt(SequenceNumber, body[sizeof(uint)..], []);
		}

		// Both run whatever the first says: stopping there would tell by the time taken which of them failed.
		bool decrypted = _decryptor!.TryDecrypt(SequenceNumber, body, []);

		return _mac.Verify(SequenceNumber, body, tag) & decrypted;
	}

	private static SshException Refused(SshDisconnectReason reason) => new("A packet could not be accepted.") { DisconnectReason = reason };

	private static SshDisconnectedException Lost(Exception? cause) =>
		new("The connection was lost.", cause) { DisconnectReason = SshDisconnectReason.ConnectionLost };

	/// <summary>Reads the length field, which the peer chose and nothing has authenticated yet, and checks it.</summary>
	private async ValueTask<uint> ReadLengthAsync(int block, int tagLength, CancellationToken cancellationToken)
	{
		bool encryptThenMac = _mac is not null && _macAlgorithm!.EncryptThenMac;
		bool inClear = _cipher is null || encryptThenMac || _cipher.LengthEncoding == SshPacketLengthEncoding.Clear;
		int prefixLength = inClear || _cipher!.LengthEncoding == SshPacketLengthEncoding.EncryptedSeparately ? sizeof(uint) : block;
		ReadOnlySequence<byte> buffer = await ReadAtLeastAsync(prefixLength, cancellationToken).ConfigureAwait(false);
		byte[] prefix = new byte[prefixLength];
		buffer.Slice(0, prefixLength).CopyTo(prefix);
		_input.AdvanceTo(buffer.Start);

		uint length = inClear ? BinaryPrimitives.ReadUInt32BigEndian(prefix) : DecryptLength(prefix);
		long size = sizeof(uint) + (long)length;
		int unaligned = encryptThenMac || !(_cipher?.AlignsLengthField ?? true) ? sizeof(uint) : 0;

		// Where the length is encrypted apart and not aligned, one block after it is a whole packet to some senders, though
		// under the minimum the writer keeps: we take it rather than end a connection over an authenticated packet.
		bool lengthApart = !inClear && _cipher is { LengthEncoding: SshPacketLengthEncoding.EncryptedSeparately, AlignsLengthField: false };
		int smallest = Math.Max(MINIMUM_PACKET, block) - (lengthApart ? sizeof(uint) : 0);

		bool acceptable = size + tagLength <= Math.Max(REQUIRED_PACKET_SIZE, _limits.MaximumPacketLength)
			&& size >= smallest
			&& (size - unaligned) % block == 0;

		// Gaps TRN-G6, TRN-G29, TRN-G46.
		return acceptable ? length : throw Refused(inClear ? SshDisconnectReason.ProtocolError : SshDisconnectReason.MacError);
	}

	private async ValueTask<ReadOnlySequence<byte>> ReadAtLeastAsync(int count, CancellationToken cancellationToken)
	{
		ReadResult result;

		try
		{
			result = await _input.ReadAtLeastAsync(count, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}

		if (result.Buffer.Length < count)
		{
			_input.AdvanceTo(result.Buffer.Start, result.Buffer.End);

			throw Lost(cause: null);
		}

		return result.Buffer;
	}

	/// <summary>Authenticates and decrypts a whole packet and takes its payload out.</summary>
	private SshPacket Open(byte[] packet, int length)
	{
		Span<byte> body = packet.AsSpan(0, length);
		Span<byte> tag = packet.AsSpan(length);
		bool authentic = true;

		if (_decryptor is not null)
		{
			try
			{
				authentic = Authenticate(body, tag);
			}
			catch (Exception exception) when (exception is not SshException)
			{
				// A cipher or a MAC is a plug-in: whatever it throws, the packet has not been shown to be authentic.
				throw new SshException("A packet could not be checked.", exception) { DisconnectReason = SshDisconnectReason.MacError };
			}
		}

		// One answer for every failure found after decrypting, so that the peer does not learn which check it was.
		SshDisconnectReason reason = _cipher is null ? SshDisconnectReason.ProtocolError : SshDisconnectReason.MacError;

		// Gap TRN-G9.
		if (!authentic)
		{
			throw Refused(SshDisconnectReason.MacError);
		}

		int padding = body[sizeof(uint)];
		int payloadLength = length - HEADER_LENGTH - padding;

		// Gap TRN-G7.
		if (padding < MINIMUM_PADDING || payloadLength < 1)
		{
			throw Refused(reason);
		}

		SshPacket result = new(SequenceNumber, packet.AsMemory(HEADER_LENGTH, payloadLength));
		SequenceNumber = unchecked(SequenceNumber + 1);

		return result;
	}
}
