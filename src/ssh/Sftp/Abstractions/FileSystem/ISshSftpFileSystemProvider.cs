// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.FileSystem;

/// <summary>
/// Gives the file system a session of a server works on.
/// </summary>
/// <remarks>
/// <para>
/// Without one a server offers no file transfer. It is registered under the seam
/// <c>SshSftpFeatureSeams.FILE_SYSTEM</c>. An instance serves all connections at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSftpFileSystemProvider
{
	/// <summary>Opens the file system of one session.</summary>
	/// <param name="connection">The connection, whose user name is the authenticated one.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the file system, which the server disposes when the session ends.
	/// </returns>
	ValueTask<ISshSftpFileSystem> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default);
}
