// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// What an open file is used for.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6.3; draft-ietf-secsh-filexfer-13 sections 8.1.1 and 8.1.1.2.
/// </para>
/// </remarks>
[Flags]
public enum SshSftpAccessModes
{
	/// <summary>Neither.</summary>
	None = 0,

	/// <summary>Reading.</summary>
	Read = 1,

	/// <summary>Writing.</summary>
	Write = 2,
}
