// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>A file system that can tell which folders a path goes through before it backs out of them.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal interface ISshSftpPassedFolders
{
	/// <summary>
	/// Resolves a path as <see cref="ISshSftpFileSystem.ResolvePathAsync"/> does and, when the path or a link it follows
	/// holds <c>..</c>, adds every folder and name it goes through.
	/// </summary>
	/// <param name="path">The absolute path.</param>
	/// <param name="followFinalLink">Whether a last link is followed.</param>
	/// <param name="passed">Takes the resolved paths, also when the path cannot be resolved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the resolved path.</returns>
	ValueTask<string> ResolvePathAsync(string path, bool followFinalLink, ISet<string> passed, CancellationToken cancellationToken);
}
