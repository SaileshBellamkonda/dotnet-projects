// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
/// Specification: draft-ietf-secsh-filexfer-02 section 3.
/// </para>
/// </remarks>
public sealed class SshSftpPacketTransport
{
	/// <summary>The longest packet that is accepted unless another limit is set.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const int DEFAULT_MAXIMUM_PACKET_LENGTH = 256 * 1024;

	/// <summary>Initializes a new instance of the <see cref="SshSftpPacketTransport"/> class.</summary>
	/// <param name="stream">The stream of the channel, which stays the caller's.</param>
	/// <param name="maximumPacketLength">The longest length a packet that is read may state.</param>
	public SshSftpPacketTransport(Stream stream, int maximumPacketLength = DEFAULT_MAXIMUM_PACKET_LENGTH) => throw new NotImplementedException();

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
	public ValueTask<ReadOnlyMemory<byte>?> ReadAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Writes one packet with its length.</summary>
	/// <param name="packet">The type and fields.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public ValueTask WriteAsync(ReadOnlyMemory<byte> packet, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
