// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.3, 6.4, 6.7, 6.8 and 6.9; draft-ietf-secsh-filexfer-13
// sections 8.1, 8.2 and 9.
internal sealed partial class SshSftpServerSession
{
	// What one DATA holds at most, so that the reply fits the packets a client takes. A client asks again for the rest.
	private const int LONGEST_READ = 255 * 1024;

	// Where a NAME reply stops taking entries. One entry is always taken.
	private const int MOST_NAMES = 128;
	private const int NAMES_LENGTH = 32 * 1024;

	private const SshSftpOpenOptions PRIVILEGED = SshSftpOpenOptions.Backup | SshSftpOpenOptions.BackupStream
		| SshSftpOpenOptions.OverrideOwner | SshSftpOpenOptions.AccessAuditAlarmInfo;

	// Requests are answered one at a time, and a reply is written out before the next one is read into this.
	private byte[] _data = [];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session keeps the handle and closes it.")]
	private async ValueTask<SshSftpMessage> OpenAsync(SshSftpOpenMessage message, CancellationToken cancellationToken)
	{
		SshSftpOpenRequest open = message.Request;

		if ((open.Options & PRIVILEGED & ~limits.AllowedPrivilegedOpenOptions) != 0)
		{
			throw SshSftpServerAccess.Denied();
		}

		// Line ends are not converted yet, and text must not be taken as if they were.
		if ((open.Options & SshSftpOpenOptions.Text) != 0)
		{
			throw Invalid(SshSftpStatusCode.OperationUnsupported);
		}

		DemandRoomForAHandle();
		// A file that must not exist yet is not made through a link either.
		bool noFollow = (open.Options & SshSftpOpenOptions.NoFollow) != 0 || open.Disposition == SshSftpOpenDisposition.CreateNew;
		string path = await files.ResolvePathAsync(access.Absolute(message.Path), !noFollow, cancellationToken).ConfigureAwait(false);
		bool creates = open.Disposition is SshSftpOpenDisposition.CreateNew or SshSftpOpenDisposition.CreateOrTruncate or SshSftpOpenDisposition.OpenOrCreate;
		bool truncates = open.Disposition is SshSftpOpenDisposition.CreateOrTruncate or SshSftpOpenDisposition.TruncateExisting;

		List<SshPathOperation> uses = [];

		if ((open.Access & SshSftpAccessModes.Read) != 0)
		{
			uses.Add(SshPathOperation.Read);
		}

		if ((open.Access & SshSftpAccessModes.Write) != 0 || truncates || (open.Options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend)) != 0)
		{
			uses.Add(SshPathOperation.Write);
		}

		if (creates)
		{
			uses.Add(SshPathOperation.Create);
		}

		if ((open.Options & SshSftpOpenOptions.DeleteOnClose) != 0)
		{
			uses.Add(SshPathOperation.Delete);
		}

		if (uses.Count == 0)
		{
			uses.Add(SshPathOperation.ReadAttributes);
		}

		foreach (SshPathOperation use in uses)
		{
			await access.DemandAsync(path, use, cancellationToken).ConfigureAwait(false);
		}

		// Attributes of an open are those of a new file; they must not change one that is there.
		ISshSftpFile file = await files.OpenFileAsync(path, creates ? open : open with { Attributes = new SshSftpAttributes() }, cancellationToken).ConfigureAwait(false);

		return Keep(message.RequestId, new SshSftpServerFileHandle(path, file, open.Access));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session keeps the handle and closes it.")]
	private async ValueTask<SshSftpMessage> OpenFolderAsync(SshSftpPathMessage message, CancellationToken cancellationToken)
	{
		DemandRoomForAHandle();
		string path = await ResolveForAsync(message.Path, followFinalLink: true, SshPathOperation.List, cancellationToken).ConfigureAwait(false);
		ISshSftpDirectory folder = await files.OpenDirectoryAsync(path, cancellationToken).ConfigureAwait(false);

		return Keep(message.RequestId, new SshSftpServerFolderHandle(path, folder));
	}

	// The handle is gone whether or not what it stood for closes without a failure.
	private async ValueTask<SshSftpMessage> CloseAsync(SshSftpHandleMessage message)
	{
		SshSftpServerHandle handle = Held(message.Handle);
		_ = _handles.Remove(BinaryPrimitives.ReadUInt128BigEndian(message.Handle.Span));
		await handle.DisposeAsync().ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	// A handle of a folder used as one of a file, or the other way round, is a request that makes no sense.
	private SshSftpServerFileHandle FileFor(ReadOnlyMemory<byte> handle, SshSftpAccessModes needed)
	{
		SshSftpServerFileHandle file = Held(handle) as SshSftpServerFileHandle ?? throw Invalid(SshSftpStatusCode.BadMessage);

		return (file.Access & needed) == needed ? file : throw SshSftpServerAccess.Denied();
	}

	private async ValueTask<SshSftpMessage> ReadAsync(SshSftpReadMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerFileHandle handle = FileFor(message.Handle, SshSftpAccessModes.Read);

		if (message.Offset > long.MaxValue)
		{
			return Status(message.RequestId, SshSftpStatusCode.Eof);
		}

		int length = (int)Math.Min(message.Length, LONGEST_READ);

		if (length == 0)
		{
			return new SshSftpDataMessage(message.RequestId, ReadOnlyMemory<byte>.Empty, EndOfFile: false);
		}

		if (_data.Length < length)
		{
			_data = new byte[length];
		}

		int read = await handle.File.ReadAsync((long)message.Offset, _data.AsMemory(0, length), cancellationToken).ConfigureAwait(false);

		return read == 0
			? Status(message.RequestId, SshSftpStatusCode.Eof)
			: new SshSftpDataMessage(message.RequestId, _data.AsMemory(0, length)[..read], EndOfFile: read < length);
	}

	private async ValueTask<SshSftpMessage> WriteAsync(SshSftpWriteMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerFileHandle handle = FileFor(message.Handle, SshSftpAccessModes.Write);

		if (message.Offset > (ulong)(long.MaxValue - message.Data.Length))
		{
			throw Invalid(SshSftpStatusCode.InvalidParameter);
		}

		await handle.File.WriteAsync((long)message.Offset, message.Data, cancellationToken).ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask<SshSftpMessage> DescribeAsync(SshSftpHandleMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerHandle handle = Held(message.Handle);
		await access.DemandAsync(handle.Path, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);
		SshSftpAttributes attributes = handle is SshSftpServerFileHandle file
			? await file.File.GetAttributesAsync(cancellationToken).ConfigureAwait(false)
			: await files.GetAttributesAsync(handle.Path, cancellationToken).ConfigureAwait(false);

		return new SshSftpAttributesMessage(message.RequestId, attributes);
	}

	private async ValueTask<SshSftpMessage> ChangeAsync(SshSftpHandleAttributesMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerHandle handle = Held(message.Handle);

		// A new size changes the content, which a handle does only when it was opened to write.
		if (message.Attributes.Size is not null && handle is SshSftpServerFileHandle { Access: var allowed } && (allowed & SshSftpAccessModes.Write) == 0)
		{
			throw SshSftpServerAccess.Denied();
		}

		await DemandChangeAsync(handle.Path, message.Attributes, cancellationToken).ConfigureAwait(false);

		if (handle is SshSftpServerFileHandle file)
		{
			await file.File.SetAttributesAsync(message.Attributes, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await files.SetAttributesAsync(handle.Path, message.Attributes, cancellationToken).ConfigureAwait(false);
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask<SshSftpMessage> ListAsync(SshSftpHandleMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerFolderHandle folder = Held(message.Handle) as SshSftpServerFolderHandle ?? throw Invalid(SshSftpStatusCode.BadMessage);

		if (folder.Failed)
		{
			throw Invalid(SshSftpStatusCode.Failure);
		}

		List<SshSftpEntry> entries = [];

		try
		{
			for (int length = 0; !folder.Ended && entries.Count < MOST_NAMES && length < NAMES_LENGTH;)
			{
				IAsyncEnumerator<SshSftpEntry> listing = folder.Entries(cancellationToken);

				if (await listing.MoveNextAsync().ConfigureAwait(false))
				{
					entries.Add(listing.Current);
					length += LengthOf(listing.Current);
				}
				else
				{
					folder.Ended = true;
				}
			}
		}
		catch
		{
			folder.Failed = true;

			throw;
		}

		return entries.Count == 0
			? Status(message.RequestId, SshSftpStatusCode.Eof)
			: new SshSftpNameMessage(message.RequestId, entries, EndOfList: false);
	}

	// Roughly what an entry takes in a reply: the name, which version 3 sends twice, the fields and what has no fixed size.
	private static int LengthOf(SshSftpEntry entry)
	{
		SshSftpAttributes attributes = entry.Attributes;

		return (2 * Encoding.UTF8.GetByteCount(entry.Name)) + 128
			+ (attributes.Owner?.Length ?? 0) + (attributes.Group?.Length ?? 0) + (attributes.MimeType?.Length ?? 0)
			+ attributes.ExtendedAttributes.Sum(static extended => extended.Name.Length + extended.Value.Length)
			+ (attributes.AccessControlList?.Entries.Sum(static control => 16 + control.Who.Length) ?? 0);
	}
}
