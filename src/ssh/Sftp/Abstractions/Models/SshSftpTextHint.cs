// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// Whether a file holds text, from version 6.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 7.10.
/// </para>
/// </remarks>
public enum SshSftpTextHint
{
	/// <summary>Known to be text.</summary>
	KnownText = 0,

	/// <summary>Guessed to be text.</summary>
	GuessedText = 1,

	/// <summary>Known to be binary.</summary>
	KnownBinary = 2,

	/// <summary>Guessed to be binary.</summary>
	GuessedBinary = 3,
}
