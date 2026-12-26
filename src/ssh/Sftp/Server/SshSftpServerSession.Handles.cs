// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.3, 6.4, 6.7, 6.8 and 6.9; draft-ietf-secsh-filexfer-04
// section 6.3 (text); draft-ietf-secsh-filexfer-13 sections 8.1, 8.2, 8.8 (locks) and 9.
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
		DemandRoomForAHandle();
		(string path, ISshSftpFile file) = await OpenCheckedAsync(message.Path, open, cancellationToken).ConfigureAwait(false);

		return Keep(message.RequestId, new SshSftpServerFileHandle(path, file, open.Access, open.Options));
	}

	// Every file is opened through this, whoever asks: the path is resolved and every use of it is put to the policies.
	private async ValueTask<(string Path, ISshSftpFile File)> OpenCheckedAsync(string asked, SshSftpOpenRequest open, CancellationToken cancellationToken)
	{
		if ((open.Options & PRIVILEGED & ~limits.AllowedPrivilegedOpenOptions) != 0)
		{
			throw SshSftpServerAccess.Denied();
		}

		// A file that must not exist yet is not made through a link either.
		bool noFollow = (open.Options & SshSftpOpenOptions.NoFollow) != 0 || open.Disposition == SshSftpOpenDisposition.CreateNew;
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

		string path = await AllowedAsync(access.Absolute(asked), !noFollow, uses, cancellationToken).ConfigureAwait(false);

		// Attributes of an open are those of a new file; they must not change one that is there. Text is the server's to
		// keep: line ends pass as they are, in the convention "newline" announced, and only the offsets are not used.
		SshSftpOpenRequest passed = open with
		{
			Options = open.Options & ~SshSftpOpenOptions.Text,
			Attributes = creates ? open.Attributes : new SshSftpAttributes(),
		};

		string action = uses.Contains(SshPathOperation.Write) ? "open-write" : "open-read";
		await access.RecordAsync(action, path, cancellationToken).ConfigureAwait(false);

		return (path, await files.OpenFileAsync(path, passed, cancellationToken).ConfigureAwait(false));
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
		SshSftpServerTransfer? transfer = (handle as SshSftpServerFileHandle)?.Transfer;

		try
		{
			await handle.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception failure)
		{
			transfer?.Failed(TypeOf(failure));

			throw;
		}
		finally
		{
			transfer?.End();
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	// A handle of a folder used as one of a file, or the other way round, is a request that makes no sense; version 6
	// calls it an invalid handle (draft 13 section 8.2).
	// Gaps SFT-G11, SFT-G12.
	private SshSftpException WrongKind() => Invalid(_version >= 6 ? SshSftpStatusCode.InvalidHandle : SshSftpStatusCode.BadMessage);

	private SshSftpServerFileHandle FileFor(ReadOnlyMemory<byte> handle, SshSftpAccessModes needed)
	{
		SshSftpServerFileHandle file = Held(handle) as SshSftpServerFileHandle ?? throw WrongKind();

		return (file.Access & needed) == needed ? file : throw SshSftpServerAccess.Denied();
	}

	// Draft 13 section 8.8. A range that reaches past what any file can hold reaches to there.
	private async ValueTask<SshSftpMessage> LockAsync(SshSftpLockMessage message, CancellationToken cancellationToken)
	{
		// A folder holds no bytes to lock, which a server may answer as unsupported.
		SshSftpServerFileHandle handle = Held(message.Handle) as SshSftpServerFileHandle ?? throw Invalid(SshSftpStatusCode.OperationUnsupported);

		if (message.Offset > long.MaxValue)
		{
			throw Invalid(SshSftpStatusCode.InvalidParameter);
		}

		long offset = (long)message.Offset;
		long length = (long)Math.Min(message.Length, (ulong)(long.MaxValue - offset));

		if (message.Modes == SshSftpLockModes.None)
		{
			await handle.File.UnlockAsync(offset, length, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			// Whoever locks against writing or removal has to be able to write.
			SshSftpAccessModes needed = (message.Modes & (SshSftpLockModes.Write | SshSftpLockModes.Delete)) != 0
				? SshSftpAccessModes.Write
				: SshSftpAccessModes.Read;

			if ((handle.Access & needed) != needed)
			{
				throw SshSftpServerAccess.Denied();
			}

			await handle.File.LockAsync(offset, length, message.Modes, cancellationToken).ConfigureAwait(false);
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private async ValueTask<SshSftpMessage> ReadAsync(SshSftpReadMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerFileHandle handle = FileFor(message.Handle, SshSftpAccessModes.Read);

		if (!handle.Text && message.Offset > long.MaxValue)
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

		long offset = handle.Text ? 0 : (long)message.Offset;
		int read = await ReadFromAsync(handle, offset, _data.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
		await bandwidth.WaitAsync(read, cancellationToken).ConfigureAwait(false);

		return read == 0
			? Status(message.RequestId, SshSftpStatusCode.Eof)
			: new SshSftpDataMessage(message.RequestId, _data.AsMemory(0, length)[..read], EndOfFile: read < length);
	}

	private async ValueTask<SshSftpMessage> WriteAsync(SshSftpWriteMessage message, CancellationToken cancellationToken)
	{
		// The bytes have crossed the connection whether or not they are written.
		await bandwidth.WaitAsync(message.Data.Length, cancellationToken).ConfigureAwait(false);
		SshSftpServerFileHandle handle = FileFor(message.Handle, SshSftpAccessModes.Write);

		ulong offset = handle.Text ? (ulong)handle.Position : message.Offset;

		if (offset > (ulong)(long.MaxValue - message.Data.Length))
		{
			throw Invalid(SshSftpStatusCode.InvalidParameter);
		}

		await WriteToAsync(handle, (long)offset, message.Data, cancellationToken).ConfigureAwait(false);

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	// A handle opened for text has a position of its own, and the offset a request names is not used.
	private static async ValueTask<int> ReadFromAsync(SshSftpServerFileHandle handle, long offset, Memory<byte> buffer, CancellationToken cancellationToken)
	{
		int read = await handle.File.ReadAsync(handle.Text ? handle.Position : offset, buffer, cancellationToken).ConfigureAwait(false);

		if (handle.Text)
		{
			handle.Position += read;
		}

		return read;
	}

	private static async ValueTask WriteToAsync(SshSftpServerFileHandle handle, long offset, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		await handle.File.WriteAsync(handle.Text ? handle.Position : offset, data, cancellationToken).ConfigureAwait(false);

		// What is appended goes to the end, and leaves the place where text is read.
		if (handle.Text && !handle.Appends)
		{
			handle.Position += data.Length;
		}
	}

	private async ValueTask<SshSftpMessage> DescribeAsync(SshSftpHandleMessage message, CancellationToken cancellationToken)
	{
		SshSftpServerHandle handle = Held(message.Handle);
		await access.DemandAsync(handle.Path, SshPathOperation.ReadAttributes, cancellationToken).ConfigureAwait(false);
		SshSftpAttributes attributes = handle is SshSftpServerFileHandle file
			? await file.File.GetAttributesAsync(cancellationToken).ConfigureAwait(false)
			: (await DescribeAtAsync(handle.Path, followFinalLink: true, cancellationToken).ConfigureAwait(false)).Attributes;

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

		await DemandAllAsync(handle.Path, ChangeUses(message.Attributes), cancellationToken).ConfigureAwait(false);
		await access.RecordAsync("set-attributes", handle.Path, cancellationToken).ConfigureAwait(false);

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
		SshSftpServerFolderHandle folder = Held(message.Handle) as SshSftpServerFolderHandle ?? throw WrongKind();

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
