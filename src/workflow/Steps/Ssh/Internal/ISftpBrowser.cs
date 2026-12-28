// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh.Internal;

/// <summary>What the steps that only read ask of a connected SFTP server, so that a test can stand in for one.</summary>
/// <remarks>Everything a server returns through it is untrusted.</remarks>
internal interface ISftpBrowser : IDisposable
{
	/// <summary>Reads what a path leads to, following links.</summary>
	/// <param name="path">The remote path.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entry, or <see langword="null"/> when nothing is there.</returns>
	Task<SftpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken);

	/// <summary>Reads the entries of a folder as the server sends them.</summary>
	/// <param name="path">The remote folder.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>The entries, read from the server only as far as they are enumerated.</returns>
	IAsyncEnumerable<SftpRemoteEntry> ListAsync(string path, CancellationToken cancellationToken);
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
	DateTime LastWriteTimeUtc);
