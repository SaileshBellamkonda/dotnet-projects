// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Extensions;

/// <summary>
/// The reply of an extension.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 8.
/// </para>
/// </remarks>
public sealed class SshSftpExtensionReply
{
	/// <summary>Gets the packet type of the reply.</summary>
	/// <value>201, an extended reply, by default; or a standard response or one of the handler's own types.</value>
	public byte PacketType { get; init; } = 201;

	/// <summary>Gets the data after the request id.</summary>
	/// <value>Empty by default. It is not changed after the reply is returned.</value>
	public ReadOnlyMemory<byte> Data { get; init; }
}
