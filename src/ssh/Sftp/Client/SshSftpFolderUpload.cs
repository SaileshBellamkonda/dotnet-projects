// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Sftp.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>Copies a local folder to the server.</summary>
/// <remarks>
/// <para>
/// A local link is skipped unless links are followed, and one that leads to a folder that is being copied, or holds it,
/// is skipped then too. A file is written under the name <see cref="SshSftpLocalPaths.PartialName"/> gives and renamed
/// when it is whole; local names that end in <see cref="SshSftpLocalPaths.PARTIAL_SUFFIX"/> are passed over. Versions 3 and 4 do not rename onto a name that is
/// there, so what is there is removed first.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.5, 6.6 and 6.8; draft-ietf-secsh-filexfer-13 section 8.3.
/// </para>
/// </remarks>
internal sealed class SshSftpFolderUpload
{
	private readonly SshSftpClient _client;
	private readonly SshSftpFileTransfer _files;
	private readonly SshSftpTransferOptions _options;
	private readonly IProgress<SshSftpProgress>? _progress;

	// The folders between the one given and the one being copied, by where they really are.
	private readonly HashSet<string> _above = new(SshSftpLocalPaths.Names);

	private int _entries;

	public SshSftpFolderUpload(
		SshSftpClient client,
		SshSftpFileTransfer files,
		SshSftpTransferOptions options,
		IProgress<SshSftpProgress>? progress)
	{
		_client = client;
		_files = files;
		_options = options;
		_progress = progress;
	}

	public Task RunAsync(string localPath, string remotePath, CancellationToken cancellationToken)
	{
		DirectoryInfo given = new(Path.GetFullPath(localPath));

		if (!given.Exists)
		{
			throw new DirectoryNotFoundException($"There is no folder at {given.FullName}.");
		}

		DirectoryInfo real = given.LinkTarget is null ? given : (DirectoryInfo)given.ResolveLinkTarget(returnFinalTarget: true)!;
		_ = _above.Add(real.FullName);

		return SshSftpFileBatch.RunAsync(_options.MaximumParallelFiles, batch => CopyAsync(batch, real, remotePath, depth: 0), cancellationToken);
	}

	private static string Join(string folder, string name) => folder.EndsWith('/') ? folder + name : $"{folder}/{name}";

	private static SshSftpTransferException Failed(string message, string remotePath, Exception? cause = null, long confirmed = 0) =>
		new(message, cause) { RemotePath = remotePath, ConfirmedLength = confirmed };

	private async Task CopyAsync(SshSftpFileBatch batch, DirectoryInfo local, string remote, int depth)
	{
		await EnsureFolderAsync(remote, batch.Token).ConfigureAwait(false);

		// Another program can have put a link where the folder was since it was listed.
		if (depth > 0)
		{
			SshSftpLocalPaths.RefuseLink(local.FullName, remote);
		}

		foreach (FileSystemInfo entry in local.EnumerateFileSystemInfos())
		{
			if (SshSftpLocalPaths.IsPartial(entry.Name))
			{
				continue;
			}

			if (++_entries > _options.MaximumEntries)
			{
				throw Failed("The folder has more entries than a transfer takes on.", remote);
			}

			string path = entry.FullName;

			if (entry.LinkTarget is not null)
			{
				if (!_options.FollowLinks || Followed(entry) is not string leads)
				{
					continue;
				}

				path = leads;
			}

			string target = Join(remote, entry.Name);

			if (Directory.Exists(path))
			{
				string within = path;

				if (_above.Any(folder => SshSftpLocalPaths.Names.Equals(folder, within)
					|| folder.StartsWith(Path.TrimEndingDirectorySeparator(within) + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
				{
					continue;
				}

				if (depth >= _options.MaximumDepth)
				{
					throw Failed("The folder is deeper than a transfer goes.", target);
				}

				_ = _above.Add(within);
				await CopyAsync(batch, new DirectoryInfo(within), target, depth + 1).ConfigureAwait(false);
				_ = _above.Remove(within);
			}
			else
			{
				// What cannot be opened, as a file whose name is not text, fails the transfer: nothing is left out unsaid.
				string partial = Join(remote, SshSftpLocalPaths.PartialName(entry.Name));
				await batch.AddAsync(token => CopyFileAsync(path, partial, target, token)).ConfigureAwait(false);
			}
		}
	}

	// Where a link leads, or null when it leads to nothing or in a circle.
	private static string? Followed(FileSystemInfo link)
	{
		try
		{
			string? leads = link.ResolveLinkTarget(returnFinalTarget: true)?.FullName;

			return Directory.Exists(leads) || File.Exists(leads) ? leads : null;
		}
		catch (IOException)
		{
			return null;
		}
	}

	// A folder that is there serves as well as a new one.
	private async Task EnsureFolderAsync(string remote, CancellationToken cancellationToken)
	{
		try
		{
			await _client.CreateDirectoryAsync(remote, new SshSftpAttributes(), cancellationToken).ConfigureAwait(false);
		}
		catch (SshSftpException failure)
		{
			SshSftpAttributes? there = await AttributesAsync(remote, followLink: true, cancellationToken).ConfigureAwait(false);

			if (there?.Type != SshSftpFileType.Directory)
			{
				throw Failed("A folder could not be made on the server.", remote, failure);
			}
		}
	}

	private async Task<SshSftpAttributes?> AttributesAsync(string path, bool followLink, CancellationToken cancellationToken)
	{
		try
		{
			return await _client.GetAttributesAsync(path, followLink, cancellationToken).ConfigureAwait(false);
		}
		catch (SshSftpException)
		{
			return null;
		}
	}

	// Opening a named pipe waits for somebody to write to it, and pipes, sockets and devices have no length: what has
	// none is sent as an empty file without being opened.
	private static Stream Open(string file) => new FileInfo(file).Length == 0
		? Stream.Null
		: new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, useAsync: true);

	// Asked about once, by the name the file gets, before anything of it is compared or sent.
	private async Task CopyFileAsync(string file, string partial, string target, CancellationToken cancellationToken) =>
		_ = await _client.TransferAsync(
			SshSftpClientOperation.OpenForWriting,
			target,
			async token =>
			{
				await CopyContentAsync(file, partial, target, token).ConfigureAwait(false);

				return true;
			},
			cancellationToken).ConfigureAwait(false);

	private async Task CopyContentAsync(string file, string partial, string target, CancellationToken cancellationToken = default)
	{
		// Another program can have put a link where the file was since it was listed. Looked at again once it is open.
		SshSftpLocalPaths.RefuseLink(file, target);
		Stream source = Open(file);

		await using (source.ConfigureAwait(false))
		{
			SshSftpLocalPaths.RefuseLink(file, target);

			if (_options.Resume && await IsThereAsync(target, source, cancellationToken).ConfigureAwait(false))
			{
				return;
			}

			long length = await _files.UploadAsync(source, partial, target, _options.Resume, _progress, cancellationToken).ConfigureAwait(false);

			try
			{
				await ReplaceAsync(partial, target, cancellationToken).ConfigureAwait(false);
			}
			catch (SshSftpException failure)
			{
				throw Failed($"The file was written to {partial} but could not be given its name.", target, failure, length);
			}
		}
	}

	private async Task<bool> IsThereAsync(string target, Stream source, CancellationToken cancellationToken)
	{
		SshSftpAttributes? there = await AttributesAsync(target, followLink: true, cancellationToken).ConfigureAwait(false);

		return there?.Type == SshSftpFileType.Regular && there.Size == (ulong)source.Length
			&& await _files.HoldsAsync(target, source, _progress, cancellationToken).ConfigureAwait(false);
	}

	private async Task ReplaceAsync(string partial, string target, CancellationToken cancellationToken)
	{
		if (_client.Version >= 5)
		{
			await _client.RenameAsync(partial, target, SshSftpRenameOptions.Overwrite, cancellationToken).ConfigureAwait(false);

			return;
		}

		try
		{
			await _client.RenameAsync(partial, target, cancellationToken: cancellationToken).ConfigureAwait(false);
		}
		// A rename a middleware refused must not turn into a removal of what is there.
		catch (SshSftpException failure) when (failure.InnerException is not SshClientMiddlewareRefusedException)
		{
			SshSftpAttributes? there = await AttributesAsync(target, followLink: false, cancellationToken).ConfigureAwait(false);

			if (there is null || there.Type == SshSftpFileType.Directory)
			{
				throw;
			}

			await _client.ReplaceByRemovingAsync(partial, target, cancellationToken).ConfigureAwait(false);
		}
	}
}
