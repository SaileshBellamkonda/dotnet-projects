// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>
/// Turns SFTP messages into the packets of one protocol version and back.
/// </summary>
/// <remarks>
/// <para>
/// A packet here is its type and fields, without the length, which <see cref="SshSftpPacketTransport"/> handles. The layouts
/// of versions 3 to 6 differ, so every call names the version. <c>INIT</c> and <c>VERSION</c> read the same in all of
/// them.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 4.
/// </para>
/// </remarks>
public static class SshSftpCodec
{
	/// <summary>Writes a message as a packet.</summary>
	/// <param name="message">The message.</param>
	/// <param name="version">The version in use, from 3 to 6.</param>
	/// <returns>The type and fields of the packet.</returns>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.OperationUnsupported"/> when the version has no way to say it.
	/// </exception>
	public static ReadOnlyMemory<byte> Encode(SshSftpMessage message, int version) => throw new NotImplementedException();

	/// <summary>Reads a packet. Data after the last field of a known packet is ignored from version 6.</summary>
	/// <param name="packet">The type and fields of the packet.</param>
	/// <param name="version">The version in use, from 3 to 6.</param>
	/// <returns>The message, whose memory can be that of <paramref name="packet"/>.</returns>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.BadMessage"/> when the packet is not well formed, a name is not UTF-8 or a
	/// flag is not one of the version, and with <see cref="SshSftpStatusCode.OperationUnsupported"/> for an unknown packet
	/// type or attribute extension.
	/// </exception>
	public static SshSftpMessage Decode(ReadOnlyMemory<byte> packet, int version) => throw new NotImplementedException();
}
