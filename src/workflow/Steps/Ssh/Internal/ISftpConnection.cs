// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>What the file steps ask of a connected SFTP server, so that a test can stand in for one.</summary>
/// <remarks>Everything a server returns through it is untrusted.</remarks>
internal interface ISftpConnection : IDisposable
{
	/// <summary>Reads what a path leads to, following links, under its canonical name.</summary>
	/// <param name="path">The remote path.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entry, or <see langword="null"/> when nothing is there.</returns>
	Task<SftpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken);

	/// <summary>Reads the entries of a folder as the server sends them.</summary>
	/// <param name="path">The remote folder.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>The entries, read from the server only as far as they are enumerated.</returns>
	IAsyncEnumerable<SftpRemoteEntry> ListAsync(string path, CancellationToken cancellationToken);

	/// <summary>Removes an entry that <see cref="ListAsync"/> returned: a file or a link itself, or an empty folder. No link in its name is followed.</summary>
	/// <param name="listed">The entry.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the server has removed it.</returns>
	Task DeleteAsync(SftpRemoteEntry listed, CancellationToken cancellationToken);

	/// <summary>Renames an entry that <see cref="ListAsync"/> returned. Neither name is resolved, and an existing destination is refused.</summary>
	/// <param name="listed">The entry.</param>
	/// <param name="destination">The canonical folder of the destination joined with the new name.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the server has renamed it.</returns>
	Task RenameAsync(SftpRemoteEntry listed, string destination, CancellationToken cancellationToken);

	/// <summary>Creates one folder. A link in the path is followed, also as its last part.</summary>
	/// <param name="path">The canonical folder above joined with the new name.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the folder exists.</returns>
	Task CreateDirectoryAsync(string path, CancellationToken cancellationToken);
}

/// <summary>One entry as a server described it.</summary>
/// <param name="Name">The last part of <paramref name="FullName"/>.</param>
/// <param name="FullName">The canonical folder of the server joined with the name it sent.</param>
/// <param name="IsDirectory">Whether it is a folder.</param>
/// <param name="IsLink">Whether it is a symbolic link.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="LastWriteTimeUtc">When it was last written, in UTC.</param>
internal sealed record SftpRemoteEntry(
	string Name,
	string FullName,
	bool IsDirectory,
	bool IsLink,
	long Size,
	DateTime LastWriteTimeUtc)
{
	/// <summary>Gets what the library listed, which removing and renaming need.</summary>
	/// <value>The library's entry, or <see langword="null"/> for one that was not listed or that a test made.</value>
	public ISftpFile? Listed { get; init; }
}
