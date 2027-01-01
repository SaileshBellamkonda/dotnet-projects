// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Middleware;

using static GoldBull.Ssh.Sftp.Client.SshSftpKnownExtensions;

namespace GoldBull.Ssh.Sftp.Client;

// Specification: draft-ietf-secsh-filexfer-extensions-00 sections 4 to 6 and 8; draft-ietf-secsh-filexfer-02 section 8.
// Nothing is sent for an extension the server does not offer, and no other operation stands in for one.
internal sealed partial class SshSftpClient
{
	/// <inheritdoc/>
	public ValueTask<string> GetHomeDirectoryAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);

		SshSftpExtendedMessage request = Extended(HOME_DIRECTORY, Fields(userName));

		return AskAsync(SshSftpClientOperation.ReadHomeDirectory, path: null, token => NameAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask<string> CreateTemporaryDirectoryAsync(CancellationToken cancellationToken = default)
	{
		SshSftpExtendedMessage request = Extended(MAKE_TEMPORARY_FOLDER, ReadOnlyMemory<byte>.Empty);

		return AskAsync(SshSftpClientOperation.CreateTemporaryDirectory, path: null, token => NameAsync(request, token), cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask<SshSftpSpace> GetSpaceAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		SshSftpExtendedMessage request = Extended(SPACE_AVAILABLE, Fields(path));

		return await AskAsync(
			SshSftpClientOperation.ReadSpace,
			path,
			async token =>
			{
				SshSftpPendingRequest pending = await PostAsync(request, token).ConfigureAwait(false);
				SshSftpExtendedReplyMessage reply = await SshSftpReplies.ValueAsync<SshSftpExtendedReplyMessage>(pending).ConfigureAwait(false);

				return ReadSpace(reply.Data, Version);
			},
			cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public ValueTask CopyFileAsync(string sourcePath, string targetPath, bool overwrite = false, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(sourcePath);
		ArgumentException.ThrowIfNullOrEmpty(targetPath);

		SshSftpExtendedMessage request = Extended(COPY_FILE, CopyFields(sourcePath, targetPath, overwrite));

		return TellAsync(SshSftpClientOperation.CopyFile, sourcePath, token => ConfirmedAsync(request, token), targetPath, cancellationToken: cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask<SshSftpExtensionReply> SendExtensionRequestAsync(string name, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		// A name without a domain is the IETF's: one could change what the session does behind the back of the client.
		if (!IsConsumers(name))
		{
			throw new ArgumentException("An extension of your own is named name@domain.", nameof(name));
		}

		SshSftpExtendedMessage request = Extended(name, data);

		return await AskAsync(
			SshSftpClientOperation.Extension,
			path: null,
			async token =>
			{
				SshSftpPendingRequest pending = await PostAsync(request, token).ConfigureAwait(false);
				SshSftpIdentifiedMessage reply = await pending.Reply.ConfigureAwait(false);

				if (reply is SshSftpStatusMessage status && status.Code != SshSftpStatusCode.Ok)
				{
					throw SshSftpReplies.Failed(status);
				}

				// The packet as it came: the type, the identifier and what belongs to the extension.
				return new SshSftpExtensionReply
				{
					PacketType = pending.ReplyPacket.Span[0],
					Data = pending.ReplyPacket[(sizeof(byte) + sizeof(uint))..],
				};
			},
			extension: name,
			cancellationToken: cancellationToken).ConfigureAwait(false);
	}

	private SshSftpExtendedMessage Extended(string name, ReadOnlyMemory<byte> data)
	{
		_features.Require(name);

		return new SshSftpExtendedMessage(0, name, data);
	}
}
