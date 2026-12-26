// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-extensions-00 sections 3 (check-file), 6 (copy-file) and 7 (copy-data). Files
// are opened and handles are used as the requests of the protocol do it.
internal sealed partial class SshSftpServerSession
{
	// What is read at a time for hashing and copying.
	private const int CHUNK = 64 * 1024;

	// The smallest block that is hashed on its own, when blocks are asked for.
	private const uint SMALLEST_BLOCK = 256;

	private async ValueTask<SshSftpMessage> CheckHandleAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		(byte[] handle, HashOrder order) = ReadHandleCheck(message.Data);
		SshSftpServerFileHandle file = OpenedFile(handle, SshSftpAccessModes.Read);

		return await HashAsync(message.RequestId, file.File, order, cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<SshSftpMessage> CheckNameAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		(string path, HashOrder order) = ReadNameCheck(message.Data);
		(ISshSftpFile file, _) = await OpenContentAsync(path, cancellationToken).ConfigureAwait(false);

		await using (file.ConfigureAwait(false))
		{
			return await HashAsync(message.RequestId, file, order, cancellationToken).ConfigureAwait(false);
		}
	}

	private static (byte[] Handle, HashOrder Order) ReadHandleCheck(ReadOnlyMemory<byte> data)
	{
		SshDataReader reader = new(data.Span);

		return (reader.ReadString().ToArray(), ReadOrder(ref reader));
	}

	private static (string Path, HashOrder Order) ReadNameCheck(ReadOnlyMemory<byte> data)
	{
		SshDataReader reader = new(data.Span);

		return (reader.ReadText(), ReadOrder(ref reader));
	}

	private static HashOrder ReadOrder(ref SshDataReader reader) =>
		new(reader.ReadText(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadUInt32());

	// Opens a file named by a path to read all of it. What it is, is asked first: a pipe can keep its opener waiting.
	private async ValueTask<(ISshSftpFile File, SshSftpAttributes Found)> OpenContentAsync(string asked, CancellationToken cancellationToken)
	{
		string path = await ResolveForAsync(asked, followFinalLink: true, SshPathOperation.Read, cancellationToken).ConfigureAwait(false);
		SshSftpAttributes found = (await DescribeAtAsync(path, followFinalLink: true, cancellationToken).ConfigureAwait(false)).Attributes;
		DemandContent(found.Type);
		SshSftpOpenRequest reading = new() { Disposition = SshSftpOpenDisposition.OpenExisting, Access = SshSftpAccessModes.Read };
		(_, ISshSftpFile file) = await OpenCheckedAsync(path, reading, cancellationToken).ConfigureAwait(false);

		return (file, found);
	}

	// A folder has no content, and what is not a regular file may never end. A file system may not know the type.
	private static void DemandContent(SshSftpFileType? type)
	{
		if (type == SshSftpFileType.Directory)
		{
			throw Invalid(SshSftpStatusCode.FileIsADirectory);
		}

		if (type is not (null or SshSftpFileType.Regular or SshSftpFileType.Unknown))
		{
			throw Invalid(SshSftpStatusCode.Failure);
		}
	}

	// A handle of an open file, as a request that names handles in its data takes it.
	private SshSftpServerFileHandle OpenedFile(ReadOnlyMemory<byte> handle, SshSftpAccessModes needed)
	{
		SshSftpServerFileHandle file = Held(handle) as SshSftpServerFileHandle ?? throw Invalid(SshSftpStatusCode.InvalidHandle);

		return (file.Access & needed) == needed ? file : throw SshSftpServerAccess.Denied();
	}

	// Only SHA-2 is offered; MD5, SHA-1 and CRC32 are for an extension of a consumer. The first name of the client's list
	// that is one of these is used. The hashes of all blocks go in one reply, so their number is bounded.
	private async ValueTask<SshSftpMessage> HashAsync(uint id, ISshSftpFile file, HashOrder order, CancellationToken cancellationToken)
	{
		// Gap SFT-G10.
		string name = order.Algorithms.Split(',').FirstOrDefault(static wanted => wanted is "sha256" or "sha384" or "sha512")
			?? throw Invalid(SshSftpStatusCode.Failure);

		if (order.Block is > 0 and < SMALLEST_BLOCK)
		{
			throw Invalid(SshSftpStatusCode.Failure);
		}

		using IncrementalHash hash = IncrementalHash.CreateHash(new HashAlgorithmName(name.ToUpperInvariant()));
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(Encoding.ASCII.GetBytes(name));
		byte[] chunk = new byte[CHUNK];
		long offset = (long)Math.Min(order.Start, long.MaxValue);
		ulong left = order.Length == 0 ? ulong.MaxValue : order.Length;
		long inBlock = 0;

		void Emit()
		{
			if (data.WrittenCount + hash.HashLengthInBytes > LONGEST_READ)
			{
				throw Invalid(SshSftpStatusCode.Failure);
			}

			data.Write(hash.GetHashAndReset());
		}

		while (left > 0 && offset < long.MaxValue)
		{
			cancellationToken.ThrowIfCancellationRequested();
			int wanted = (int)Math.Min(Math.Min(left, CHUNK), (ulong)(long.MaxValue - offset));

			if (order.Block > 0)
			{
				wanted = (int)Math.Min(wanted, order.Block - inBlock);
			}

			int read = await file.ReadAsync(offset, chunk.AsMemory(0, wanted), cancellationToken).ConfigureAwait(false);

			if (read == 0)
			{
				break;
			}

			await bandwidth.WaitAsync(read, cancellationToken).ConfigureAwait(false);
			hash.AppendData(chunk, 0, read);
			offset += read;
			left -= (ulong)read;
			inBlock += read;

			if (order.Block > 0 && inBlock == order.Block)
			{
				Emit();
				inBlock = 0;
			}
		}

		if (order.Block == 0 || inBlock > 0)
		{
			Emit();
		}

		return new SshSftpExtendedReplyMessage(id, data.WrittenMemory);
	}

	// The source is opened as for reading and the target as for writing, so both need what a client would need for that.
	// The target is cut to size at the end rather than at the start: a source that is the same file by another name is
	// then copied onto itself and loses nothing. A copy that fails part way, as on a full disk or an input or output
	// failure, leaves the target partly written.
	private async ValueTask<SshSftpMessage> CopyFileAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		(string from, string to, bool overwrite) = ReadCopyFile(message.Data);
		(ISshSftpFile source, SshSftpAttributes found) = await OpenContentAsync(from, cancellationToken).ConfigureAwait(false);

		await using (source.ConfigureAwait(false))
		{
			// A new file is no more open to others than the one it is a copy of.
			SshSftpOpenRequest writing = new()
			{
				Disposition = overwrite ? SshSftpOpenDisposition.OpenOrCreate : SshSftpOpenDisposition.CreateNew,
				Access = SshSftpAccessModes.Write,
				Attributes = new SshSftpAttributes { Permissions = found.Permissions },
			};
			(_, ISshSftpFile target) = await OpenCheckedAsync(to, writing, cancellationToken).ConfigureAwait(false);

			await using (target.ConfigureAwait(false))
			{
				// Refused before the first byte, so that a target that was there keeps what it had.
				if (files is SshSftpQuotaFileSystem counted && found.Size is ulong wanted)
				{
					await counted.DemandRoomAsync(target, (long)Math.Min(wanted, long.MaxValue), cancellationToken).ConfigureAwait(false);
				}
				else if (Forwarding is { } monitor && found.Size is ulong size)
				{
					await monitor.DemandRoomAsync(target, (long)Math.Min(size, long.MaxValue), cancellationToken).ConfigureAwait(false);
				}

				byte[] chunk = new byte[CHUNK];
				long end = (long)Math.Min(found.Size ?? long.MaxValue, long.MaxValue);
				long copied = 0;

				while (copied < end)
				{
					int read = await source.ReadAsync(copied, chunk.AsMemory(0, (int)Math.Min(CHUNK, end - copied)), cancellationToken).ConfigureAwait(false);

					if (read == 0)
					{
						break;
					}

					// Once for what is read and once for what is written, as a copy with reads and writes counts.
					await bandwidth.WaitAsync(read, cancellationToken).ConfigureAwait(false);
					await bandwidth.WaitAsync(read, cancellationToken).ConfigureAwait(false);
					await target.WriteAsync(copied, chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
					copied += read;
				}

				if (overwrite && (await target.GetAttributesAsync(cancellationToken).ConfigureAwait(false)).Size != (ulong)copied)
				{
					await target.SetAttributesAsync(new SshSftpAttributes { Size = (ulong)copied }, cancellationToken).ConfigureAwait(false);
				}
			}
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	private static (string From, string To, bool Overwrite) ReadCopyFile(ReadOnlyMemory<byte> data)
	{
		SshDataReader reader = new(data.Span);

		return (reader.ReadText(), reader.ReadText(), reader.ReadBoolean());
	}

	// As a series of reads and writes on the two handles. No more is read than the source held at the start, so that a
	// copy within one file ends.
	private async ValueTask<SshSftpMessage> CopyDataAsync(SshSftpExtendedMessage message, CancellationToken cancellationToken)
	{
		(byte[] from, ulong offset, ulong length, byte[] to, ulong target) = ReadCopyData(message.Data);
		SshSftpServerFileHandle source = OpenedFile(from, SshSftpAccessModes.Read);
		SshSftpServerFileHandle destination = OpenedFile(to, SshSftpAccessModes.Write);
		ulong readAt = source.Text ? (ulong)source.Position : offset;
		ulong writeAt = destination.Text ? (ulong)destination.Position : target;
		ulong? size = (await source.File.GetAttributesAsync(cancellationToken).ConfigureAwait(false)).Size;
		ulong count = length == 0 ? ulong.MaxValue : length;

		if (size is ulong end)
		{
			count = Math.Min(count, end > readAt ? end - readAt : 0);
		}

		bool overlaps = !destination.Appends && readAt < (UInt128)writeAt + count && writeAt < (UInt128)readAt + count;
		bool endless = size is null && (length == 0 || destination.Appends);

		if (readAt > long.MaxValue || writeAt > long.MaxValue
			|| (count > 0 && (overlaps || endless) && await IsSameFileAsync(source, destination, cancellationToken).ConfigureAwait(false)))
		{
			throw Invalid(SshSftpStatusCode.InvalidParameter);
		}

		byte[] chunk = new byte[CHUNK];

		for (ulong copied = 0; copied < count;)
		{
			int wanted = (int)Math.Min(CHUNK, count - copied);

			if (readAt + copied > (ulong)(long.MaxValue - wanted) || writeAt + copied > (ulong)(long.MaxValue - wanted))
			{
				throw Invalid(SshSftpStatusCode.InvalidParameter);
			}

			int read = await ReadFromAsync(source, (long)(readAt + copied), chunk.AsMemory(0, wanted), cancellationToken).ConfigureAwait(false);

			if (read == 0)
			{
				break;
			}

			// Once for what is read and once for what is written.
			await bandwidth.WaitAsync(read, cancellationToken).ConfigureAwait(false);
			await bandwidth.WaitAsync(read, cancellationToken).ConfigureAwait(false);
			await WriteToAsync(destination, (long)(writeAt + copied), chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
			copied += (ulong)read;
		}

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}

	// Where the paths are forwarded, a handle keeps its path as asked, so the monitor, which resolves both, is asked.
	private async ValueTask<bool> IsSameFileAsync(SshSftpServerFileHandle first, SshSftpServerFileHandle second, CancellationToken cancellationToken) =>
		first.Path == second.Path
			|| (Forwarding is { } monitor && await monitor.IsSameFileAsync(first.File, second.File, cancellationToken).ConfigureAwait(false));

	private static (byte[] From, ulong Offset, ulong Length, byte[] To, ulong Target) ReadCopyData(ReadOnlyMemory<byte> data)
	{
		SshDataReader reader = new(data.Span);

		return (reader.ReadString().ToArray(), reader.ReadUInt64(), reader.ReadUInt64(), reader.ReadString().ToArray(), reader.ReadUInt64());
	}

	private sealed record HashOrder(string Algorithms, ulong Start, ulong Length, uint Block);
}
