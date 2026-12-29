// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// How a file is to be opened, for every protocol version.
/// </summary>
/// <remarks>
/// <para>
/// The open flags of version 3 map to it: CREAT with EXCL is <see cref="SshSftpOpenDisposition.CreateNew"/>, with TRUNC
/// or without; CREAT with TRUNC is <see cref="SshSftpOpenDisposition.CreateOrTruncate"/>, CREAT alone
/// <see cref="SshSftpOpenDisposition.OpenOrCreate"/> and neither <see cref="SshSftpOpenDisposition.OpenExisting"/>.
/// APPEND adds <see cref="SshSftpOpenOptions.Append"/>. TRUNC or EXCL without CREAT is not a request: a server answers it
/// as a bad message and the file system never sees it.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6.3; draft-ietf-secsh-filexfer-13 section 8.1.1.
/// </para>
/// </remarks>
public sealed record SshSftpOpenRequest
{
	/// <summary>Gets what the file is opened for.</summary>
	/// <value>Reading, writing or both.</value>
	public required SshSftpAccessModes Access { get; init; }

	/// <summary>Gets what happens to an existing or missing file.</summary>
	/// <value>The disposition.</value>
	public required SshSftpOpenDisposition Disposition { get; init; }

	/// <summary>Gets the further terms.</summary>
	/// <value>None by default.</value>
	public SshSftpOpenOptions Options { get; init; }

	/// <summary>Gets the attributes of a file that is made.</summary>
	/// <value>Nothing given by default.</value>
	public SshSftpAttributes Attributes { get; init; } = new();
}
