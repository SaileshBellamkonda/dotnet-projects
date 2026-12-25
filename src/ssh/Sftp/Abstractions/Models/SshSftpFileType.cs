// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// What a name stands for.
/// </summary>
/// <remarks>
/// <para>
/// Version 3 has no type field; it is read from the permission bits. Versions before 5 have the first five only.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-05 section 5.2; draft-ietf-secsh-filexfer-13 section 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Zero is not a type code, so a member for it could be sent by mistake.")]
public enum SshSftpFileType
{
	/// <summary>A regular file.</summary>
	Regular = 1,

	/// <summary>A folder.</summary>
	Directory = 2,

	/// <summary>A symbolic link.</summary>
	SymbolicLink = 3,

	/// <summary>A special file.</summary>
	Special = 4,

	/// <summary>Not known.</summary>
	Unknown = 5,

	/// <summary>A socket.</summary>
	Socket = 6,

	/// <summary>A character device.</summary>
	CharacterDevice = 7,

	/// <summary>A block device.</summary>
	BlockDevice = 8,

	/// <summary>A named pipe.</summary>
	Fifo = 9,
}
