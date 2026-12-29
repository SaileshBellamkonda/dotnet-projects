// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// Properties of a file beyond its permissions, from version 5.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-05 section 5.8; draft-ietf-secsh-filexfer-13 section 7.9.
/// </para>
/// </remarks>
[Flags]
public enum SshSftpAttributeBits
{
	/// <summary>None.</summary>
	None = 0,

	/// <summary>Read only.</summary>
	ReadOnly = 0x1,

	/// <summary>A system file.</summary>
	System = 0x2,

	/// <summary>Hidden.</summary>
	Hidden = 0x4,

	/// <summary>Its name is compared without case.</summary>
	CaseInsensitive = 0x8,

	/// <summary>To be archived.</summary>
	Archive = 0x10,

	/// <summary>Encrypted on the medium.</summary>
	Encrypted = 0x20,

	/// <summary>Compressed on the medium.</summary>
	Compressed = 0x40,

	/// <summary>Sparse.</summary>
	Sparse = 0x80,

	/// <summary>Data can only be appended.</summary>
	AppendOnly = 0x100,

	/// <summary>Cannot be changed.</summary>
	Immutable = 0x200,

	/// <summary>Writes go to the medium at once.</summary>
	Synchronous = 0x400,

	/// <summary>The name could not be translated to UTF-8.</summary>
	TranslationError = 0x800,
}
