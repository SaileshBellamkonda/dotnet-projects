// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// What an open does with a file that exists or does not.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 8.1.1.3.
/// </para>
/// </remarks>
public enum SshSftpOpenDisposition
{
	/// <summary>Make a new file; fail when it exists.</summary>
	CreateNew = 0,

	/// <summary>Make a new file, or empty the one that exists.</summary>
	CreateOrTruncate = 1,

	/// <summary>Open the file; fail when it does not exist.</summary>
	OpenExisting = 2,

	/// <summary>Open the file, or make it.</summary>
	OpenOrCreate = 3,

	/// <summary>Empty the file that exists; fail when it does not.</summary>
	TruncateExisting = 4,
}
