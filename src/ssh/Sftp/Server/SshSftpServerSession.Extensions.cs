// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Policy;

using static GoldBull.Ssh.Sftp.Server.SshSftpExtensionNames;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-extensions-00 sections 2, 4, 5, 8 and 9. The requests on file contents are in
// the part of this class for copying.
internal sealed partial class SshSftpServerSession
{
	// The owner alone may do anything in a temporary folder.
	private const uint OWNER_ONLY = 0x1C0;

	// How long the end of a session waits for temporary folders to go.
	private static readonly TimeSpan _removalTime = TimeSpan.FromSeconds(30);

	// How many temporary folders one session can have at once.
	private const int MOST_TEMPORARY_FOLDERS = 128;

	// Those the session made and has not removed.
	private readonly HashSet<string> _temporary = new(StringComparer.Ordinal);

	// A request whose fields are cut short or are not text is a bad message.
	private async ValueTask<SshSftpMessage> ExtendedAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		try
		{
			return message.Name switch
			{
				VERSION_SELECT => SelectVersion(message),
				VENDOR_ID when Serves(VENDOR_ID) => AcceptVendor(message),
				CHECK_FILE_HANDLE when Serves(CHECK_FILE) => await CheckHandleAsync(message, cancellationToken).ConfigureAwait(false),
				CHECK_FILE_NAME when Serves(CHECK_FILE) => await CheckNameAsync(message, cancellationToken).ConfigureAwait(false),
				SPACE_AVAILABLE when Serves(SPACE_AVAILABLE) => await SpaceAsync(message, cancellationToken).ConfigureAwait(false),
				HOME_DIRECTORY when Serves(HOME_DIRECTORY) => await HomeAsync(message, cancellationToken).ConfigureAwait(false),
				COPY_FILE when Serves(COPY_FILE) => await CopyFileAsync(message, cancellationToken).ConfigureAwait(false),
				COPY_DATA when Serves(COPY_DATA) => await CopyDataAsync(message, cancellationToken).ConfigureAwait(false),
				MAKE_TEMPORARY_FOLDER when Serves(MAKE_TEMPORARY_FOLDER) => await MakeTemporaryFolderAsync(message, cancellationToken).ConfigureAwait(false),
				_ => Status(message.RequestId, SshSftpStatusCode.OperationUnsupported),
			};
		}
		catch (SshException exception) when (exception is not SshSftpException)
		{
			throw new SshSftpException("An extended request is not well formed.", exception) { Status = SshSftpStatusCode.BadMessage };
		}
	}

	// What the client says it is has no bearing on anything here.
	private static SshSftpStatusMessage AcceptVendor(SshSftpExtendedMessage message)
	{
		SshDataReader reader = new(message.Data.Span);
		_ = reader.ReadText();
		_ = reader.ReadText();
		_ = reader.ReadText();
		_ = reader.ReadUInt64();

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private static string FirstText(SshSftpExtendedMessage message)
	{
		SshDataReader reader = new(message.Data.Span);

		return reader.ReadText();
	}

	private async ValueTask<SshSftpMessage> SpaceAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(FirstText(message), followFinalLink: true, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);
		SshSftpSpace space = await files.GetSpaceAsync(path, cancellationToken).ConfigureAwait(false);
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);

		// 0 stands for what is not known.
		writer.WriteUInt64(space.BytesOnDevice ?? 0);
		writer.WriteUInt64(space.UnusedBytesOnDevice ?? 0);
		writer.WriteUInt64(space.BytesAvailableToUser ?? 0);
		writer.WriteUInt64(space.UnusedBytesAvailableToUser ?? 0);
		writer.WriteUInt32(space.BytesPerAllocationUnit ?? 0);

		return new SshSftpExtendedReplyMessage(message.RequestId, data.WrittenMemory);
	}

	// Only the user's own home is told. Nothing can grant another one, and asking about a name that does not exist is
	// refused alike, so that no name is confirmed.
	private async ValueTask<SshSftpMessage> HomeAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		string user = FirstText(message);

		if (user.Length != 0 && user != access.UserName)
		{
			throw SshSftpServerAccess.Denied();
		}

		await access.DemandAsync(files.HomeDirectory, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);

		// Where the rules are elsewhere, they are asked and record it by resolving the folder.
		if (Forwarding is { } other)
		{
			_ = await other.ResolvePathAsync(files.HomeDirectory, followFinalLink: true, cancellationToken).ConfigureAwait(false);
		}

		return Name(message.RequestId, files.HomeDirectory);
	}

	private async ValueTask<SshSftpMessage> MakeTemporaryFolderAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		if (_temporary.Count >= MOST_TEMPORARY_FOLDERS)
		{
			throw Invalid(SshSftpStatusCode.Failure);
		}

		string wanted = $"{files.TemporaryDirectory.TrimEnd('/')}/sftp-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}";
		string folder = await ResolveForAsync(wanted, followFinalLink: false, SshPathOperation.Create, cancellationToken).ConfigureAwait(false);
		SshSftpAttributes attributes = new() { Type = SshSftpFileType.Directory, Permissions = OWNER_ONLY };
		await access.RecordAsync("make-directory", folder, cancellationToken).ConfigureAwait(false);
		await files.CreateDirectoryAsync(folder, attributes, cancellationToken).ConfigureAwait(false);
		_ = _temporary.Add(folder);

		return Name(message.RequestId, folder);
	}

	private static SshSftpNameMessage Name(uint id, string path) => new(id, [new SshSftpEntry(path, new SshSftpAttributes())], EndOfList: false);

	private async ValueTask RemoveTemporaryFoldersAsync()
	{
		if (!limits.RemoveTemporaryDirectoriesOnClose || _temporary.Count == 0)
		{
			return;
		}

		using CancellationTokenSource bounded = new(_removalTime);

		foreach (string folder in _temporary)
		{
			await RemoveTreeAsync(folder, bounded.Token).ConfigureAwait(false);
		}

		_temporary.Clear();
	}

	// Each entry is removed under the policies, as if the client had asked: what they keep stays, and with it the folders
	// it is in. Links are removed and never followed.
	private async ValueTask RemoveTreeAsync(string root, CancellationToken cancellationToken)
	{
		List<string> folders = [root];

		for (int next = 0; next < folders.Count; next++)
		{
			await KeepingAsync(() => EmptyAsync(folders, folders[next], cancellationToken)).ConfigureAwait(false);
		}

		// A folder was listed after the one it is in.
		for (int last = folders.Count - 1; last >= 0; last--)
		{
			string folder = folders[last];
			await KeepingAsync(async () =>
			{
				await access.DemandAsync(folder, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);
				await files.RemoveDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);
			}).ConfigureAwait(false);
		}
	}

	private async ValueTask EmptyAsync(List<string> folders, string folder, CancellationToken cancellationToken)
	{
		await access.DemandAsync(folder, SshPathOperation.List, cancellationToken).ConfigureAwait(false);
		List<SshSftpEntry> entries = [];
		ISshSftpDirectory listing = await Unfollowing.OpenDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);

		await using (listing.ConfigureAwait(false))
		{
			await foreach (SshSftpEntry entry in listing.ReadEntriesAsync(cancellationToken).ConfigureAwait(false))
			{
				if (entry.Name is not ("." or "..") && !entry.Name.Contains('/', StringComparison.Ordinal))
				{
					entries.Add(entry);
				}
			}
		}

		foreach (SshSftpEntry entry in entries)
		{
			await KeepingAsync(async () =>
			{
				string path = $"{folder}/{entry.Name}";
				SshSftpFileType? type = entry.Attributes.Type is not (null or SshSftpFileType.Unknown)
					? entry.Attributes.Type
					: (await files.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false)).Type;

				if (type == SshSftpFileType.Directory)
				{
					folders.Add(path);
				}
				else
				{
					await access.DemandAsync(path, SshPathOperation.Delete, cancellationToken).ConfigureAwait(false);
					await files.RemoveFileAsync(path, cancellationToken).ConfigureAwait(false);
				}
			}).ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What does not go must not keep the rest.")]
	private async ValueTask KeepingAsync(Func<ValueTask> removal)
	{
		try
		{
			await removal().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshSftpServerLog.TemporaryFolderKept(logger, exception.GetType().Name);
		}
	}
}
