// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// What a byte range lock keeps others from, from version 6.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 sections 8.1.1.3 and 8.8.
/// </para>
/// </remarks>
[Flags]
public enum SshSftpLockModes
{
	/// <summary>Nothing.</summary>
	None = 0,

	/// <summary>Reading.</summary>
	Read = 0x40,

	/// <summary>Writing.</summary>
	Write = 0x80,

	/// <summary>Deleting.</summary>
	Delete = 0x100,

	/// <summary>The lock is advisory.</summary>
	Advisory = 0x200,
}
