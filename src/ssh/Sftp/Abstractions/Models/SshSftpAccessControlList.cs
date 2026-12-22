// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// An access control list, from version 4.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-05 section 5.7; draft-ietf-secsh-filexfer-13 section 7.8.
/// </para>
/// </remarks>
public sealed class SshSftpAccessControlList
{
	/// <summary>Gets the flags of the whole list, version 6.</summary>
	/// <value>As the protocol encodes them.</value>
	public uint Flags { get; init; }

	/// <summary>Gets the entries.</summary>
	/// <value>In their order, which matters.</value>
	public IReadOnlyList<SshSftpAccessControlEntry> Entries { get; init; } = [];
}
