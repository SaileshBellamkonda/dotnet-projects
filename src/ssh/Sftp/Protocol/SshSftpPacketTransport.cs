// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>
/// Reads and writes SFTP packets on the stream of a subsystem channel.
/// </summary>
/// <remarks>
/// <para>
/// A packet is its length and then its type and fields. The length is checked before anything of the packet is read, so
/// that a peer cannot make the reader hold more than the limit.
/// </para>
/// <para>
/// One read and one write can run at the same time, but not two of either. After a read or a write that failed or was
/// cancelled, the stream can stand inside a packet, so the transport is not to be used further.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 3.
/// </para>
/// </remarks>
public sealed class SshSftpPacketTransport
{
	/// <summary>The longest packet that is accepted unless another limit is set.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	// Gap SFT-G3.
	public const int DEFAULT_MAXIMUM_PACKET_LENGTH = 256 * 1024;

	private readonly Stream _stream;
	private readonly int _maximumPacketLength;

	/// <summary>Initializes a new instance of the <see cref="SshSftpPacketTransport"/> class.</summary>
	/// <param name="stream">The stream of the channel, which stays the caller's.</param>
	/// <param name="maximumPacketLength">The longest length a packet that is read may state.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maximumPacketLength"/> is not positive.</exception>
	public SshSftpPacketTransport(Stream stream, int maximumPacketLength = DEFAULT_MAXIMUM_PACKET_LENGTH)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumPacketLength);
		_stream = stream;
		_maximumPacketLength = maximumPacketLength;
	}

	/// <summary>Reads the next packet.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the type and fields of the packet, or <see langword="null"/> when
	/// the stream ends between packets.
	/// </returns>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.BadMessage"/> when the length is 0 or above the limit, or the stream ends
	/// inside a packet.
	/// </exception>
	public async ValueTask<ReadOnlyMemory<byte>?> ReadAsync(CancellationToken cancellationToken = default)
	{
		byte[] header = new byte[sizeof(uint)];
		int read = await _stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		if (read == 0)
		{
			return null;
		}

		if (read < header.Length)
		{
			throw Bad("The stream ends inside the length of a packet.");
		}

		uint length = BinaryPrimitives.ReadUInt32BigEndian(header);

		if (length == 0 || length > (uint)_maximumPacketLength)
		{
			// Gap SFT-G15.
			throw Bad("A packet states a length that is not accepted.");
		}

		byte[] packet = new byte[length];
		read = await _stream.ReadAtLeastAsync(packet, packet.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		return read == packet.Length ? packet.AsMemory() : throw Bad("The stream ends inside a packet.");
	}

	/// <summary>Writes one packet with its length.</summary>
	/// <param name="packet">The type and fields.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="packet"/> is empty.</exception>
	public async ValueTask WriteAsync(ReadOnlyMemory<byte> packet, CancellationToken cancellationToken = default)
	{
		if (packet.IsEmpty)
		{
			throw new ArgumentException("A packet has at least its type.", nameof(packet));
		}

		int length = sizeof(uint) + packet.Length;
		byte[] framed = ArrayPool<byte>.Shared.Rent(length);

		try
		{
			BinaryPrimitives.WriteUInt32BigEndian(framed, (uint)packet.Length);
			packet.Span.CopyTo(framed.AsSpan(sizeof(uint)));

			// One write, so that the length does not travel on its own.
			await _stream.WriteAsync(framed.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
			await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// What a packet held is content of a file.
			ArrayPool<byte>.Shared.Return(framed, clearArray: true);
		}
	}

	private static SshSftpException Bad(string message) => new(message) { Status = SshSftpStatusCode.BadMessage };
}
