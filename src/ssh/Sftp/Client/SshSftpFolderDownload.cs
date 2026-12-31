// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>Copies a folder of the server into a local one.</summary>
/// <remarks>
/// <para>
/// The server is not trusted. Every name of a listing is checked before anything of that folder is made, and one that
/// cannot be a part of a local path fails the transfer. A link of the server is skipped unless links are followed, and
/// one that leads to a folder that is being copied, or holds it, is skipped then too. Depth and number of entries are
/// limited, so that a tree a server makes up has an end.
/// </para>
/// <para>
/// A file is written under the name <see cref="SshSftpLocalPaths.PartialName"/> gives and renamed when it is whole.
/// Names that end in <see cref="SshSftpLocalPaths.PARTIAL_SUFFIX"/> are passed over.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6.7, 6.8, 6.10 and 6.11.
/// </para>
/// </remarks>
internal sealed class SshSftpFolderDownload
{
	private readonly SshSftpClient _client;
	private readonly SshSftpFileTransfer _files;
	private readonly SshSftpTransferOptions _options;
	private readonly IProgress<SshSftpProgress>? _progress;

	// The folders between the one given and the one being copied, by the paths the server resolves them to.
	private readonly HashSet<string> _above = new(StringComparer.Ordinal);

	private int _entries;

	public SshSftpFolderDownload(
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

	public Task RunAsync(string remotePath, string localPath, CancellationToken cancellationToken) => SshSftpFileBatch.RunAsync(
		_options.MaximumParallelFiles,
		async batch =>
		{
			string real = _options.FollowLinks ? await _client.GetRealPathAsync(remotePath, batch.Token).ConfigureAwait(false) : remotePath;
			_ = _above.Add(real);
			await CopyAsync(batch, remotePath, real, Path.GetFullPath(localPath), depth: 0).ConfigureAwait(false);
		},
		cancellationToken);

	private static string Join(string folder, string name) => folder.EndsWith('/') ? folder + name : $"{folder}/{name}";

	// The path without its "." and ".." parts.
	private static string Plain(string path)
	{
		List<string> parts = [];

		foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			if (part == "..")
			{
				if (parts.Count > 0)
				{
					parts.RemoveAt(parts.Count - 1);
				}
			}
			else if (part != ".")
			{
				parts.Add(part);
			}
		}

		return (path.StartsWith('/') ? "/" : string.Empty) + string.Join('/', parts);
	}

	private static SshSftpTransferException Failed(string message, string remotePath, Exception? cause = null) =>
		new(message, cause) { RemotePath = remotePath };

	private async Task CopyAsync(SshSftpFileBatch batch, string remote, string real, string local, int depth)
	{
		List<(string Name, SshSftpFileType? Type)> entries = await ListAsync(remote, batch.Token).ConfigureAwait(false);

		// The folder that was given may be a link: that is the caller's choice. None below it may.
		if (depth > 0)
		{
			SshSftpLocalPaths.RefuseLink(local, remote);
		}

		_ = Directory.CreateDirectory(local);

		foreach ((string name, SshSftpFileType? listed) in entries)
		{
			if (SshSftpLocalPaths.IsPartial(name))
			{
				continue;
			}

			string source = Join(remote, name);
			string target = Path.Combine(local, name);
			SshSftpFileType? type = listed;
			string? leads = null;

			if (type is null or SshSftpFileType.Unknown)
			{
				type = (await AttributesAsync(source, followLink: false, batch.Token).ConfigureAwait(false))?.Type;
			}

			if (type == SshSftpFileType.SymbolicLink)
			{
				if (!_options.FollowLinks)
				{
					continue;
				}

				// A link to nothing has nothing to copy.
				type = (await AttributesAsync(source, followLink: true, batch.Token).ConfigureAwait(false))?.Type;

				if (type == SshSftpFileType.Directory)
				{
					leads = await LeadsToAsync(source, real, batch.Token).ConfigureAwait(false);

					if (_above.Any(folder => folder == leads || folder.StartsWith(Join(leads, string.Empty), StringComparison.Ordinal)))
					{
						continue;
					}
				}
			}

			if (type == SshSftpFileType.Directory)
			{
				if (depth >= _options.MaximumDepth)
				{
					throw Failed("The folder is deeper than a transfer goes.", source);
				}

				string within = leads ?? Join(real, name);
				bool added = _above.Add(within);
				await CopyAsync(batch, source, within, target, depth + 1).ConfigureAwait(false);

				if (added)
				{
					_ = _above.Remove(within);
				}
			}
			else if (type == SshSftpFileType.Regular)
			{
				await batch.AddAsync(token => CopyFileAsync(source, target, token)).ConfigureAwait(false);
			}
		}
	}

	// Every name is looked at before any of the folder is used.
	private async Task<List<(string Name, SshSftpFileType? Type)>> ListAsync(string remote, CancellationToken cancellationToken)
	{
		List<(string, SshSftpFileType?)> entries = [];
		HashSet<string> names = new(SshSftpLocalPaths.Names);

		try
		{
			await foreach (SshSftpEntry entry in _client.ReadDirectoryAsync(remote, cancellationToken).ConfigureAwait(false))
			{
				// "." and ".." once each are passed over; a repeated name, those too, fails below.
				bool repeated = !names.Add(entry.Name);

				if (!repeated && entry.Name is "." or "..")
				{
					continue;
				}

				if (++_entries > _options.MaximumEntries)
				{
					throw Failed("The folder has more entries than a transfer takes on.", remote);
				}

				// A name the server could not translate is not the file's.
				if (repeated
					|| entry.Attributes.UntranslatedName is not null
					|| entry.Attributes.AttributeBits?.HasFlag(SshSftpAttributeBits.TranslationError) == true
					|| !SshSftpLocalPaths.IsSafeName(entry.Name))
				{
					throw Failed("The server listed a name that cannot be used here.", Join(remote, entry.Name));
				}

				entries.Add((entry.Name, entry.Attributes.Type));
			}
		}
		catch (SshSftpException failure)
		{
			throw Failed("A folder could not be listed.", remote, failure);
		}

		return entries;
	}

	private async Task<SshSftpAttributes?> AttributesAsync(string path, bool followLink, CancellationToken cancellationToken)
	{
		try
		{
			return await _client.GetAttributesAsync(path, followLink, cancellationToken).ConfigureAwait(false);
		}
		catch (SshSftpException failure) when (failure.Status is SshSftpStatusCode.NoSuchFile or SshSftpStatusCode.NoSuchPath or SshSftpStatusCode.LinkLoop)
		{
			return null;
		}
		catch (SshSftpException failure)
		{
			throw Failed("An entry could not be described.", path, failure);
		}
	}

	// Where a link leads, as far as the server says: its target from the folder it is in, then resolved.
	private async Task<string> LeadsToAsync(string link, string folder, CancellationToken cancellationToken)
	{
		try
		{
			string target = await _client.ReadLinkAsync(link, cancellationToken).ConfigureAwait(false);

			return await _client.GetRealPathAsync(Plain(target.StartsWith('/') ? target : Join(folder, target)), cancellationToken).ConfigureAwait(false);
		}
		catch (SshSftpException failure)
		{
			throw Failed("A link could not be read.", link, failure);
		}
	}

	// Asked about once, before anything of the file is read from the server or written here.
	private async Task CopyFileAsync(string source, string target, CancellationToken cancellationToken) =>
		_ = await _client.TransferAsync(
			SshSftpClientOperation.OpenForReading,
			source,
			async token =>
			{
				await CopyContentAsync(source, target, token).ConfigureAwait(false);

				return true;
			},
			cancellationToken).ConfigureAwait(false);

	private async Task CopyContentAsync(string source, string target, CancellationToken cancellationToken = default)
	{
		string partial = Path.Combine(Path.GetDirectoryName(target)!, SshSftpLocalPaths.PartialName(Path.GetFileName(target)));
		SshSftpLocalPaths.RefuseLink(target, source);
		SshSftpLocalPaths.RefuseLink(partial, source);

		// What has no length is not opened: opening a named pipe waits for its other end, and it has none.
		if (_options.Resume && HasContent(target) && await IsThereAsync(source, target, cancellationToken).ConfigureAwait(false))
		{
			return;
		}

		// The comparison took requests, in which time another program could have changed the folder.
		SshSftpLocalPaths.RefuseLink(partial, source);
		bool continued = _options.Resume && HasContent(partial);

		// A new file is made as one that was not there, which nothing that appears in the meantime can stand in for.
		if (!continued)
		{
			File.Delete(partial);
		}

		FileStream destination = new(partial, continued ? FileMode.Open : FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize: 1, useAsync: true);

		await using (destination.ConfigureAwait(false))
		{
			// Looked at again now that it is open, before anything is written.
			SshSftpLocalPaths.RefuseLink(partial, source);
			_ = await _files.DownloadAsync(source, destination, _options.Resume, _options.MaximumDownloadSize, _progress, cancellationToken).ConfigureAwait(false);
		}

		// The rename replaces what is there, a link too, and follows none.
		SshSftpLocalPaths.RefuseLink(target, source);
		File.Move(partial, target, overwrite: true);
	}

	private static bool HasContent(string path) => File.Exists(path) && new FileInfo(path).Length > 0;

	private async Task<bool> IsThereAsync(string source, string target, CancellationToken cancellationToken)
	{
		FileStream local = new(target, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, useAsync: true);

		await using (local.ConfigureAwait(false))
		{
			return await _files.HoldsAsync(source, local, _progress, cancellationToken).ConfigureAwait(false);
		}
	}
}
