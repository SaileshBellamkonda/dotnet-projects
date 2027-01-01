// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Sftp.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>The client of one channel.</summary>
/// <remarks>
/// <para>
/// No local path is made from anything the server sends by the operations here.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 6; draft-ietf-secsh-filexfer-13 section 8.9.
/// </para>
/// </remarks>
internal sealed partial class SshSftpClient : ISshSftpClient
{
	// The control byte of a REALPATH of version 6 that describes what is there, if anything is.
	private const byte STAT_IF = 2;

	private readonly SshSftpSession _session;
	private readonly SshSftpClientOptions _settings;
	private readonly SshSftpServerFeatures _features;
	private readonly ISshClientMiddlewareSlot? _middleware;

	public SshSftpClient(
		SshSftpSession session,
		SshSftpClientOptions settings,
		SshSftpServerFeatures features,
		IReadOnlyList<SshSftpExtension> serverExtensions,
		ISshClientMiddlewareSlot? middleware = null)
	{
		_middleware = middleware;
		_session = session;
		_settings = settings;
		_features = features;
		ServerExtensions = serverExtensions;
	}

	/// <summary>Gets the number of further requests that can be outstanding now.</summary>
	public int FreeRequests => _session.FreeRequests;

	/// <inheritdoc/>
	public int Version => _session.Version;

	/// <inheritdoc/>
	public IReadOnlyList<SshSftpExtension> ServerExtensions { get; }

	/// <inheritdoc/>
	public ValueTask<string> GetRealPathAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		// Version 6 takes a request without a control byte as one that resolves no link. STAT_IF resolves what is there
		// and does not fail for what is not (draft-ietf-secsh-filexfer-13 section 8.9).
		SshSftpPathMessage request = new(0, SshSftpPacketTypes.REALPATH, path)
		{
			RealPathControl = _session.Version >= 6 ? STAT_IF : (byte)0,
		};

		return AskAsync(SshSftpClientOperation.ResolvePath, path, token => NameAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask<SshSftpAttributes> GetAttributesAsync(string path, bool followFinalLink, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		SshSftpPathMessage request = new(0, followFinalLink ? SshSftpPacketTypes.STAT : SshSftpPacketTypes.LSTAT, path);

		return await AskAsync(
			SshSftpClientOperation.ReadAttributes,
			path,
			async token =>
			{
				SshSftpPendingRequest pending = await PostAsync(request, token).ConfigureAwait(false);

				return (await SshSftpReplies.ValueAsync<SshSftpAttributesMessage>(pending).ConfigureAwait(false)).Attributes;
			},
			cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public ValueTask SetAttributesAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(attributes);

		SshSftpPathAttributesMessage request = new(0, SshSftpPacketTypes.SETSTAT, path, attributes);

		return TellAsync(SshSftpClientOperation.SetAttributes, path, token => ConfirmedAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask<ISshSftpFile> OpenFileAsync(string path, SshSftpOpenRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(request);
		_features.CheckOpen(request);
		SshSftpOpenMessage open = new(0, path, request);
		ReadOnlyMemory<byte> handle = await AskAsync(
			Changes(request) ? SshSftpClientOperation.OpenForWriting : SshSftpClientOperation.OpenForReading,
			path,
			token => OpenHandleAsync(open, token),
			cancellationToken: cancellationToken).ConfigureAwait(false);
		SshSftpClientFile file = new(_session, handle, _settings, _features, this, path);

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
	public ValueTask RemoveFileAsync(string path, CancellationToken cancellationToken = default)
	{
		SshSftpPathMessage request = PathRequest(SshSftpPacketTypes.REMOVE, path);

		return TellAsync(SshSftpClientOperation.Remove, path, token => ConfirmedAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask CreateDirectoryAsync(string path, SshSftpAttributes attributes, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(attributes);

		SshSftpPathAttributesMessage request = new(0, SshSftpPacketTypes.MKDIR, path, attributes);

		return TellAsync(SshSftpClientOperation.CreateDirectory, path, token => ConfirmedAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask RemoveDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		SshSftpPathMessage request = PathRequest(SshSftpPacketTypes.RMDIR, path);

		return TellAsync(SshSftpClientOperation.RemoveDirectory, path, token => ConfirmedAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask RenameAsync(string oldPath, string newPath, SshSftpRenameOptions options = SshSftpRenameOptions.None, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(oldPath);
		ArgumentException.ThrowIfNullOrEmpty(newPath);

		SshSftpRenameMessage request = new(0, oldPath, newPath, options);

		return TellAsync(SshSftpClientOperation.Rename, oldPath, token => ConfirmedAsync(request, token), newPath, cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<string> ReadLinkAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);

		SshSftpPathMessage request = new(0, SshSftpPacketTypes.READLINK, path);

		return AskAsync(SshSftpClientOperation.ReadLink, path, token => NameAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask CreateSymbolicLinkAsync(string linkPath, string targetPath, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(linkPath);
		ArgumentException.ThrowIfNullOrEmpty(targetPath);

		// SFT-G6: some servers read SYMLINK the other way round. LINK, of version 6, is not in doubt.
		(string first, string second) = _settings.SwapSymbolicLinkPaths && _session.Version < 6
			? (targetPath, linkPath)
			: (linkPath, targetPath);

		SshSftpLinkMessage request = new(0, first, second, Symbolic: true);

		return TellAsync(SshSftpClientOperation.CreateSymbolicLink, linkPath, token => ConfirmedAsync(request, token), targetPath, cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask CreateHardLinkAsync(string newPath, string existingPath, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(newPath);
		ArgumentException.ThrowIfNullOrEmpty(existingPath);

		// Version 6 has it; an earlier version fails it before anything is sent.
		SshSftpLinkMessage request = new(0, newPath, existingPath, Symbolic: false);

		return TellAsync(SshSftpClientOperation.CreateHardLink, newPath, token => ConfirmedAsync(request, token), existingPath, cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _session.DisposeAsync();

	// Whether an open can change the file or what is at its path.
	private static bool Changes(SshSftpOpenRequest request) =>
		(request.Access & SshSftpAccessModes.Write) != 0
		|| request.Disposition != SshSftpOpenDisposition.OpenExisting
		|| (request.Options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend | SshSftpOpenOptions.DeleteOnClose)) != 0;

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

	private async ValueTask<string> NameAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken)
	{
		SshSftpPendingRequest pending = await PostAsync(request, cancellationToken).ConfigureAwait(false);
		SshSftpEntry entry = (await SshSftpReplies.ValueAsync<SshSftpNameMessage>(pending).ConfigureAwait(false)).Entries[0];

		// A changed name would lead a caller to another file.
		bool changed = entry.Attributes.UntranslatedName is not null
			|| entry.Attributes.AttributeBits?.HasFlag(SshSftpAttributeBits.TranslationError) == true;

		return !changed
			? entry.Name
			: throw new SshSftpException("The server answered with a path that is not UTF-8.") { Status = SshSftpStatusCode.InvalidFilename };
	}

	internal async ValueTask<ReadOnlyMemory<byte>> OpenHandleAsync(SshSftpIdentifiedMessage request, CancellationToken cancellationToken)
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
		SshSftpPathMessage open = new(0, SshSftpPacketTypes.OPENDIR, path);
		ReadOnlyMemory<byte> handle = await AskAsync(
			SshSftpClientOperation.ReadDirectory,
			path,
			token => OpenHandleAsync(open, token),
			cancellationToken: cancellationToken).ConfigureAwait(false);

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
