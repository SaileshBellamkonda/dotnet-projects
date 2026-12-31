// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client;

// Specification: draft-ietf-secsh-filexfer-02 section 6. The whole files and folders.
internal sealed partial class SshSftpClient
{
	/// <inheritdoc/>
	public async ValueTask<long> DownloadAsync(string remotePath, Stream destination, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(remotePath);
		ArgumentNullException.ThrowIfNull(destination);
		bool resume = options?.Resume == true;
		long? limit = options?.MaximumDownloadSize;
		ArgumentOutOfRangeException.ThrowIfNegative(limit ?? 0, nameof(options));

		if (!destination.CanWrite || (resume && !(destination.CanRead && destination.CanSeek)))
		{
			throw new ArgumentException("The destination is written, and to resume it is also read and sought.", nameof(destination));
		}

		return await TransferAsync(
			SshSftpClientOperation.OpenForReading,
			remotePath,
			async token => await Files().DownloadAsync(remotePath, destination, resume, limit, progress, token).ConfigureAwait(false),
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask<long> UploadAsync(Stream source, string remotePath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentException.ThrowIfNullOrEmpty(remotePath);
		bool resume = options?.Resume == true;

		if (!source.CanRead || (resume && !source.CanSeek))
		{
			throw new ArgumentException("The source is read, and to resume it is also sought.", nameof(source));
		}

		return await TransferAsync(
			SshSftpClientOperation.OpenForWriting,
			remotePath,
			async token => await Files().UploadAsync(source, remotePath, remotePath, resume, progress, token).ConfigureAwait(false),
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DownloadDirectoryAsync(string remotePath, string localPath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(remotePath);
		ArgumentException.ThrowIfNullOrEmpty(localPath);
		SshSftpFolderDownload folder = new(this, Files(), Checked(options), progress);
		await folder.RunAsync(remotePath, localPath, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask UploadDirectoryAsync(string localPath, string remotePath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(localPath);
		ArgumentException.ThrowIfNullOrEmpty(remotePath);
		SshSftpFolderUpload folder = new(this, Files(), Checked(options), progress);
		await folder.RunAsync(localPath, remotePath, cancellationToken).ConfigureAwait(false);
	}

	private static SshSftpTransferOptions Checked(SshSftpTransferOptions? options)
	{
		options ??= new SshSftpTransferOptions();
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaximumParallelFiles, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaximumDepth, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaximumEntries, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegative(options.MaximumDownloadSize ?? 0, nameof(options));

		return options;
	}

	private SshSftpFileTransfer Files() => new(this, _session, _features, _settings);
}
