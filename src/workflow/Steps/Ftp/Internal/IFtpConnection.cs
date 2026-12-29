// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>What the steps ask of a signed-in FTP server, so that a test can stand in for one.</summary>
/// <remarks>
/// Everything a server returns through it is untrusted. A session has a current folder, as FTP has: entries are listed, described, renamed
/// and removed by their name in it, so that a folder swapped for a link after <see cref="EnterAsync"/> is not acted in. A relative path is
/// read from the folder the session began in, whatever the current folder is.
/// </remarks>
internal interface IFtpConnection : IAsyncDisposable
{
	/// <summary>Gets whether <see cref="StatAsync"/> can be used, which needs a server with MLSD and MLST.</summary>
	bool Describes { get; }

	/// <summary>Reads what a path leads to, links followed.</summary>
	/// <param name="path">The remote path.</param>
	/// <param name="maxSearched">The most entries of a folder that are read where only its listing can tell.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entry, or <see langword="null"/> when the path leads nowhere.</returns>
	/// <exception cref="StepFailureException">The folder that has to be read holds more than <paramref name="maxSearched"/> entries.</exception>
	Task<FtpRemoteEntry?> FindAsync(string path, int maxSearched, CancellationToken cancellationToken);

	/// <summary>Makes a folder the current one.</summary>
	/// <param name="folder">The folder, links followed.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the name the server gives the folder, without a slash at the end, or <see langword="null"/>
	/// when the path leads to no folder.
	/// </returns>
	Task<string?> EnterAsync(string folder, CancellationToken cancellationToken);

	/// <summary>Reads the entries of the current folder as the server sends them, one at a time.</summary>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>The entries, without <c>.</c> and <c>..</c>. A caller may stop early and then asks nothing else of the session.</returns>
	IAsyncEnumerable<FtpRemoteEntry> ListAsync(CancellationToken cancellationToken);

	/// <summary>Describes one entry of the current folder, a link as a link.</summary>
	/// <param name="name">The name.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entry, or <see langword="null"/> when the folder has none of that name.</returns>
	Task<FtpRemoteEntry?> StatAsync(string name, CancellationToken cancellationToken);

	/// <summary>Writes the content of a remote file to a stream.</summary>
	/// <param name="path">The remote file.</param>
	/// <param name="destination">Receives the content; it refuses to grow past the limit of the step.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the whole file is written.</returns>
	Task DownloadAsync(string path, Stream destination, CancellationToken cancellationToken);

	/// <summary>Writes a stream to a remote file, replacing one that is there.</summary>
	/// <param name="source">The content.</param>
	/// <param name="path">The remote file.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the server has the whole content.</returns>
	Task UploadAsync(Stream source, string path, CancellationToken cancellationToken);

	/// <summary>Asks how many bytes the server holds of a file, in the binary mode of the transfers.</summary>
	/// <param name="path">The remote file.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the size, or <see langword="null"/> when the server does not say.</returns>
	Task<long?> SizeAsync(string path, CancellationToken cancellationToken);

	/// <summary>Removes a file or a link itself, or an empty folder, from the current folder.</summary>
	/// <param name="listed">The entry, as <see cref="ListAsync"/> or <see cref="StatAsync"/> returned it.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the server has removed it.</returns>
	Task DeleteAsync(FtpRemoteEntry listed, CancellationToken cancellationToken);

	/// <summary>Renames an entry of the current folder, a link as a link.</summary>
	/// <param name="name">The name in the current folder.</param>
	/// <param name="destination">The new path: <c>./</c> and a name for the current folder, otherwise a full path.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the server has renamed it.</returns>
	Task RenameAsync(string name, string destination, CancellationToken cancellationToken);

	/// <summary>Creates one folder.</summary>
	/// <param name="path">The folder, whose parent exists.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the folder exists.</returns>
	Task CreateDirectoryAsync(string path, CancellationToken cancellationToken);
}
