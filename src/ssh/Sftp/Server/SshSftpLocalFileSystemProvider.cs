// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// The built-in file system of a server: a folder of the local disk that no path and no link leads out of.
/// </summary>
/// <remarks>
/// <para>
/// The folder is <c>/</c> to the client and the home folder of every user. Files are made and read as the account of the
/// server process. On Windows a part of a path that is a reserved device name, holds <c>:</c> or <c>\</c> or ends in a
/// dot or a space is refused; the owner write permission sets or clears the read-only attribute, the other permission
/// bits are ignored and a change of owner or group is not supported.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.2 and 9.
/// </para>
/// </remarks>
public sealed class SshSftpLocalFileSystemProvider : ISshSftpFileSystemProvider
{
	/// <summary>Initializes a new instance of the <see cref="SshSftpLocalFileSystemProvider"/> class.</summary>
	/// <param name="rootDirectory">The folder, which has to exist.</param>
	/// <exception cref="ArgumentException">Thrown when the folder is not a full path to an existing folder.</exception>
	public SshSftpLocalFileSystemProvider(string rootDirectory) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshSftpFileSystem> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
