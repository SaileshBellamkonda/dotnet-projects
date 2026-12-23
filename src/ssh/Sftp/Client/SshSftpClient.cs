// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>The client of one channel.</summary>
/// <remarks>
/// <para>
/// No local path is made from anything the server sends by the operations here.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6.
/// </para>
/// </remarks>
internal sealed class SshSftpClient : ISshSftpClient
{
	private readonly SshSftpSession _session;
	private readonly SshSftpClientOptions _settings;
	private readonly SshSftpServerFeatures _features;

	public SshSftpClient(
		SshSftpSession session,
		SshSftpClientOptions settings,
		SshSftpServerFeatures features,
		IReadOnlyList<SshSftpExtension> serverExtensions)
	{
		_session = session;
		_settings = settings;
		_features = features;
		ServerExtensions = serverExtensions;
	}

	/// <inheritdoc/>
	public int Version => _session.Version;

	/// <inheritdoc/>
	public IReadOnlyList<SshSftpExtension> ServerExtensions { get; }

	/// <inheritdoc/>
	public ValueTask<string> GetRealPathAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		return NameAsync(SshSftpPacketTypes.REALPATH, path, cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask<SshSftpAttributes> GetAttributesAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		SshSftpPathMessage request = new(0, followFinalLink ? SshSftpPacketTypes.STAT : SshSftpPacketTypes.LSTAT, path);
		SshSftpPendingRequest pending = await PostAsync(request, cancellationToken).ConfigureAwait(false);

		return (await SshSftpReplies.ValueAsync<SshSftpAttributesMessage>(pending).ConfigureAwait(false)).Attributes;
	}

	/// <inheritdoc/>
	public ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(attributes);

		return ConfirmedAsync(new SshSftpPathAttributesMessage(0, SshSftpPacketTypes.SETSTAT, path, attributes), cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(request);
		_features.CheckOpen(request);
		ReadOnlyMemory<byte> handle = await OpenHandleAsync(new SshSftpOpenMessage(0, path, request), cancellationToken).ConfigureAwait(false);
		SshSftpClientFile file = new(_session, handle, _settings, _features);

		return (request.Options & SshSftpOpenOptions.Text) != 0
			? new SshSftpTextFile(file, _session, _features.Newline, _settings.EmptyReplyLimit)
			: file;
	}

	/// <inheritdoc/>
	public IAsyncEnumerable<SshSftpEntry> ReadDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		return ListAsync(path, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default) =>
		ConfirmedAsync(PathRequest(SshSftpPacketTypes.REMOVE, path), cancellationToken);

	/// <inheritdoc/>
	public ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(attributes);

		return ConfirmedAsync(new SshSftpPathAttributesMessage(0, SshSftpPacketTypes.MKDIR, path, attributes), cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		ConfirmedAsync(PathRequest(SshSftpPacketTypes.RMDIR, path), cancellationToken);

	/// <inheritdoc/>
	public ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options = SshSftpRenameOptions.None, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(oldPath);
		ArgumentException.ThrowIfNullOrEmpty(newPath);

		return ConfirmedAsync(new SshSftpRenameMessage(0, oldPath, newPath, options), cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		return NameAsync(SshSftpPacketTypes.READLINK, path, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(linkPath);
		ArgumentException.ThrowIfNullOrEmpty(targetPath);

		return ConfirmedAsync(new SshSftpLinkMessage(0, linkPath, targetPath, Symbolic: true), cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<string> GetHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<string> CreateTemporaryDirectoryAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(newPath);
		ArgumentException.ThrowIfNullOrEmpty(existingPath);

		// Version 6 has it; an earlier version fails it before anything is sent.
		return ConfirmedAsync(new SshSftpLinkMessage(0, newPath, existingPath, Symbolic: false), cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask CopyFileAsync(string sourcePath, string targetPath, bool overwrite = false, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<SshSftpExtensionReply> SendExtensionRequestAsync(string name, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<long> DownloadAsync(string remotePath, Stream destination, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<long> UploadAsync(Stream source, string remotePath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DownloadDirectoryAsync(string remotePath, string localPath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask UploadDirectoryAsync(string localPath, string remotePath, SshSftpTransferOptions? options = null, IProgress<SshSftpProgress>? progress = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _session.DisposeAsync();

	private static SshSftpPathMessage PathRequest(byte type, string path)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		return new SshSftpPathMessage(0, type, path);
	}

	private ValueTask<SshSftpPendingRequest> PostAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken) =>
		_session.PostAsync(request, abandoned: null, admit: null, cancellationToken);

	private async ValueTask ConfirmedAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken)
	{
		SshSftpPendingRequest pending = await PostAsync(request, cancellationToken).ConfigureAwait(false);
		await SshSftpReplies.ConfirmAsync(pending).ConfigureAwait(false);
	}

	private async ValueTask<string> NameAsync(byte type, string path, CancellationToken cancellationToken)
	{
		SshSftpPendingRequest pending = await PostAsync(new SshSftpPathMessage(0, type, path), cancellationToken).ConfigureAwait(false);
		SshSftpEntry entry = (await SshSftpReplies.ValueAsync<SshSftpNameMessage>(pending).ConfigureAwait(false)).Entries[0];

		// A changed name would lead a caller to another file.
		bool changed = entry.Attributes.UntranslatedName is not null
			|| entry.Attributes.AttributeBits?.HasFlag(SshSftpAttributeBits.TranslationError) == true;

		return !changed
			? entry.Name
			: throw new SshSftpException("The server answered with a path that is not UTF-8.") { Status = SshSftpStatusCode.InvalidFilename };
	}

	private async ValueTask<ReadOnlyMemory<byte>> OpenHandleAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken)
	{
		// The server can open it after the caller gave up; what it then hands out is closed at once.
		SshSftpPendingRequest pending = await _session.PostAsync(
			request,
			reply =>
			{
				if (reply is SshSftpHandleReplyMessage late)
				{
					_ = _session.PostClose(late.Handle);
				}
			},
			admit: null,
			cancellationToken).ConfigureAwait(false);

		return (await SshSftpReplies.ValueAsync<SshSftpHandleReplyMessage>(pending).ConfigureAwait(false)).Handle;
	}

	private async IAsyncEnumerable<SshSftpEntry> ListAsync(string path, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> handle = await OpenHandleAsync(new SshSftpPathMessage(0, SshSftpPacketTypes.OPENDIR, path), cancellationToken).ConfigureAwait(false);

		try
		{
			int empty = 0;

			while (true)
			{
				SshSftpPendingRequest pending = await PostAsync(new SshSftpHandleMessage(0, SshSftpPacketTypes.READDIR, handle), cancellationToken).ConfigureAwait(false);
				SshSftpIdentifiedMessage reply = await pending.Reply.ConfigureAwait(false);

				if (reply is SshSftpStatusMessage status)
				{
					if (status.Code == SshSftpStatusCode.Eof)
					{
						break;
					}

					throw SshSftpReplies.Failed(status);
				}

				SshSftpNameMessage names = (SshSftpNameMessage)reply;
				IReadOnlyList<SshSftpEntry> entries = names.Entries;
				empty = entries.Count == 0 && !names.EndOfList ? empty + 1 : 0;

				if (empty >= _settings.EmptyReplyLimit)
				{
					throw new SshSftpException("The server keeps answering a listing with no names and no end.");
				}

				foreach (SshSftpEntry entry in entries)
				{
					yield return entry;
				}

				if (names.EndOfList)
				{
					break;
				}
			}
		}
		finally
		{
			SshSftpPendingRequest? close = _session.PostClose(handle);

			// A cancelled caller is not kept waiting for the reply.
			if (!cancellationToken.IsCancellationRequested)
			{
				_ = await _session.CloseReplyAsync(close).ConfigureAwait(false);
			}
		}
	}
}
