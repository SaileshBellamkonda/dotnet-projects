// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>What the steps ask of a signed-in FTP server, so that a test can stand in for one.</summary>
/// <remarks>Everything a server returns through it is untrusted.</remarks>
internal interface IFtpConnection : IAsyncDisposable
{
	/// <summary>Reads what a path leads to.</summary>
	/// <param name="path">The remote path.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entry, or <see langword="null"/> when nothing is there.</returns>
	Task<FtpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken);

	/// <summary>Reads the entries of a folder as the server sends them.</summary>
	/// <param name="path">The remote folder.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>The entries of the folder, without <c>.</c> and <c>..</c>.</returns>
	IAsyncEnumerable<FtpRemoteEntry> ListAsync(string path, CancellationToken cancellationToken);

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

	/// <summary>Removes a file or a link itself, or an empty folder.</summary>
	/// <param name="listed">The entry, as <see cref="FindAsync"/> or <see cref="ListAsync"/> returned it.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the server has removed it.</returns>
	Task DeleteAsync(FtpRemoteEntry listed, CancellationToken cancellationToken);

	/// <summary>Renames an entry.</summary>
	/// <param name="listed">The entry.</param>
	/// <param name="destination">The new path.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the server has renamed it.</returns>
	Task RenameAsync(FtpRemoteEntry listed, string destination, CancellationToken cancellationToken);

	/// <summary>Creates one folder.</summary>
	/// <param name="path">The folder, whose parent exists.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task"/> that completes when the folder exists.</returns>
	Task CreateDirectoryAsync(string path, CancellationToken cancellationToken);
}
