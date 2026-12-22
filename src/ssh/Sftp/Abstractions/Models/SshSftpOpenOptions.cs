// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// Further terms of an open. The values are those of the flags field of version 6.
/// </summary>
/// <remarks>
/// <para>
/// A backend that cannot keep a term it is given, a lock above all, fails the open as unsupported.
/// </para>
/// <para>
/// <see cref="Backup"/>, <see cref="BackupStream"/>, <see cref="OverrideOwner"/> and
/// <see cref="AccessAuditAlarmInfo"/> ask a file system to go around its access control lists. A server refuses them
/// unless its <c>AllowedPrivilegedOpenOptions</c> setting names them.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 8.1.1.3.
/// </para>
/// </remarks>
[Flags]
public enum SshSftpOpenOptions
{
	/// <summary>None.</summary>
	None = 0,

	/// <summary>Every write goes to the end.</summary>
	Append = 0x8,

	/// <summary>Appends of several writers do not mix.</summary>
	AtomicAppend = 0x10,

	/// <summary>Line ends are converted.</summary>
	Text = 0x20,

	/// <summary>Others may not read.</summary>
	BlockRead = 0x40,

	/// <summary>Others may not write.</summary>
	BlockWrite = 0x80,

	/// <summary>Others may not delete.</summary>
	BlockDelete = 0x100,

	/// <summary>The blocks are advisory.</summary>
	BlockAdvisory = 0x200,

	/// <summary>Fail when the last part of the path is a link.</summary>
	NoFollow = 0x400,

	/// <summary>Delete the file when it is closed.</summary>
	DeleteOnClose = 0x800,

	/// <summary>Also open what is needed to change audit and alarm entries.</summary>
	AccessAuditAlarmInfo = 0x1000,

	/// <summary>Open for backup.</summary>
	Backup = 0x2000,

	/// <summary>Read or write a backup stream.</summary>
	BackupStream = 0x4000,

	/// <summary>Take ownership when opening.</summary>
	OverrideOwner = 0x8000,
}
