// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// The terms of a rename, from version 5. Without them a rename fails when the target exists.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-05 section 6.5.
/// </para>
/// </remarks>
[Flags]
public enum SshSftpRenameOptions
{
	/// <summary>None.</summary>
	None = 0,

	/// <summary>Replace an existing target.</summary>
	Overwrite = 0x1,

	/// <summary>Replace it in one step, or fail as unsupported.</summary>
	Atomic = 0x2,

	/// <summary>Behave as the server's own system does.</summary>
	Native = 0x4,
}
