// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Enumeration;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 5, 6.3 and 6.7; draft-ietf-secsh-filexfer-13 sections 7 and
// 8.1.1. Windows has no mode bits: the owner write bit is the read-only attribute, and the others are not kept.
internal sealed partial class SshSftpWindowsDisk
{
	private const uint OWNER_WRITE = 0x80;

	public SafeFileHandle Open(string[] path, SshSftpOpenRequest request)
	{
		// Before anything is made.
		DemandSupported(request.Attributes);

		using Held held = Hold(path, path.Length - 1);
		string full = Full(path);

		using (SafeFileHandle? there = TryOpenEntry(full))
		{
			if (there is not null)
			{
				DemandFile(SshSftpWindows.Information(there).Attributes);
			}
		}

		uint disposition = request.Disposition switch
		{
			SshSftpOpenDisposition.CreateNew => SshSftpWindows.CREATE_NEW,
			SshSftpOpenDisposition.CreateOrTruncate or SshSftpOpenDisposition.OpenOrCreate => SshSftpWindows.OPEN_ALWAYS,
			_ => SshSftpWindows.OPEN_EXISTING,
		};
		bool truncates = request.Disposition is SshSftpOpenDisposition.CreateOrTruncate or SshSftpOpenDisposition.TruncateExisting;
		bool created = false;

		// Emptied through a handle of its own: one that appends may not set the length.
		if (truncates)
		{
			using SafeFileHandle writer = OpenFile(full, SshSftpWindows.GENERIC_WRITE, disposition, 0, out created);
			RandomAccess.SetLength(writer, 0);
			disposition = SshSftpWindows.OPEN_EXISTING;
		}

		bool deletes = (request.Options & SshSftpOpenOptions.DeleteOnClose) != 0;
		uint access = Access(request) | (deletes ? SshSftpWindows.DELETE : 0);
		SafeFileHandle file = OpenFile(full, access, disposition, 0, out bool made);

		// Asked for only once what was opened is known to be a file, or a link put there just now would be deleted with
		// the handle. The reopening is of that same file, whatever its name stands for by then.
		if (deletes)
		{
			using SafeFileHandle checkedFile = file;
			file = SshSftpWindows.Require(SshSftpWindows.ReOpenFile(
				checkedFile, access, SshSftpWindows.SHARE_ALL, SshSftpWindows.DELETE_ON_CLOSE));
		}

		if (created || made)
		{
			try
			{
				Change(path, request.Attributes with { Size = null });
			}
			catch
			{
				file.Dispose();

				throw;
			}
		}

		return file;
	}

	// The system removes a file that was opened to be deleted on close.
	public void Close(string[] path, SafeFileHandle file, SshSftpOpenRequest request) => file.Dispose();

	public SafeFileHandle OpenFolder(string[] path)
	{
		using Held held = Hold(path, path.Length - 1);

		return HoldFolder(Full(path));
	}

	public IEnumerable<SshSftpEntry> List(SafeFileHandle folder, string[] path)
	{
		// The names are read by path, so every folder of it is held while they are, and the path must still lead to the
		// folder that was opened: one above it can have been renamed and another, or a link, put in its place.
		using Held held = Hold(path, path.Length);

		if (Identify(held.Last) != Identify(folder))
		{
			throw SshSftpDiskFailure.Denied();
		}

		EnumerationOptions options = new() { AttributesToSkip = 0, IgnoreInaccessible = false };
		FileSystemEnumerable<SshSftpEntry> entries = new(Full(path), Entry, options);
		using IEnumerator<SshSftpEntry> listing = entries.GetEnumerator();

		while (true)
		{
			SshSftpEntry entry;

			try
			{
				if (!listing.MoveNext())
				{
					yield break;
				}

				entry = listing.Current;
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
			}

			yield return entry;
		}
	}

	public SshSftpAttributes Describe(SafeFileHandle file) => Attributes(SshSftpWindows.Information(file));

	public (ulong Volume, ulong File) Identify(SafeFileHandle file)
	{
		SshSftpWindows.HandleInformation information = SshSftpWindows.Information(file);

		return (information.Volume, ((ulong)information.IndexHigh << 32) | information.IndexLow);
	}

	// Size, permissions, the three times a file has here and parts of a second.
	public uint SettableAttributes => 0x13D;

	public void Change(SafeFileHandle file, SshSftpAttributes attributes)
	{
		DemandSupported(attributes);

		if (attributes.Size is ulong size)
		{
			SetLength(file, size);
		}

		if (attributes.Permissions is null && attributes.AccessTime is null && attributes.ModifyTime is null && attributes.CreateTime is null)
		{
			return;
		}

		// The file that is open, with leave to change what is said about it.
		using SafeFileHandle described = SshSftpWindows.Require(SshSftpWindows.ReOpenFile(
			file, SshSftpWindows.READ_ATTRIBUTES | SshSftpWindows.WRITE_ATTRIBUTES, SshSftpWindows.SHARE_ALL, SshSftpWindows.BACKUP_SEMANTICS));
		Describe(described, attributes);
	}

	public void Change(string[] path, SshSftpAttributes attributes)
	{
		DemandSupported(attributes);

		using Held held = Hold(path, path.Length - 1);
		string full = Full(path);
		uint there = DemandEntry(full);

		// The server resolves a link before it sets attributes, so one here came after.
		if ((there & SshSftpWindows.REPARSE_POINT) != 0)
		{
			throw SshSftpDiskFailure.Denied();
		}

		if (attributes.Size is ulong size)
		{
			DemandFile(there);
			using SafeFileHandle writer = OpenFile(full, SshSftpWindows.GENERIC_WRITE, SshSftpWindows.OPEN_EXISTING, 0, out _);
			SetLength(writer, size);
		}

		using SafeFileHandle described = SshSftpWindows.Require(SshSftpWindows.CreateFile(
			full,
			SshSftpWindows.READ_ATTRIBUTES | SshSftpWindows.WRITE_ATTRIBUTES,
			SshSftpWindows.SHARE_ALL,
			0,
			SshSftpWindows.OPEN_EXISTING,
			SshSftpWindows.BACKUP_SEMANTICS | SshSftpWindows.OPEN_REPARSE_POINT,
			0));
		Describe(described, attributes);
	}

	private static uint Access(SshSftpOpenRequest request)
	{
		uint access = (request.Access & SshSftpAccessModes.Read) != 0 ? SshSftpWindows.GENERIC_READ : SshSftpWindows.READ_ATTRIBUTES;
		bool appends = (request.Options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend)) != 0;

		// With leave to append and none to write elsewhere, every write goes to the end.
		if (appends)
		{
			access |= SshSftpWindows.APPEND_DATA | SshSftpWindows.WRITE_EXTENDED | SshSftpWindows.WRITE_ATTRIBUTES
				| SshSftpWindows.READ_CONTROL | SshSftpWindows.SYNCHRONIZE;
		}
		else if ((request.Access & SshSftpAccessModes.Write) != 0)
		{
			access |= SshSftpWindows.GENERIC_WRITE;
		}

		return access;
	}

	// Opens a file, never what a link points to, and says whether the open made it.
	private static SafeFileHandle OpenFile(string full, uint access, uint disposition, uint flags, out bool made)
	{
		SafeFileHandle file = SshSftpWindows.CreateFile(
			full, access, SshSftpWindows.SHARE_ALL, 0, disposition, SshSftpWindows.NORMAL | SshSftpWindows.OPEN_REPARSE_POINT | flags, 0);
		int error = Marshal.GetLastPInvokeError();

		if (file.IsInvalid)
		{
			file.Dispose();

			throw SshSftpWindows.Failure(error);
		}

		made = disposition == SshSftpWindows.CREATE_NEW
			|| (disposition == SshSftpWindows.OPEN_ALWAYS && error != SshSftpWindows.ERROR_ALREADY_EXISTS);

		try
		{
			DemandFile(SshSftpWindows.Information(file).Attributes);
		}
		catch
		{
			file.Dispose();

			throw;
		}

		return file;
	}

	private static void DemandFile(uint attributes)
	{
		if ((attributes & SshSftpWindows.REPARSE_POINT) != 0)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.LinkLoop);
		}

		if ((attributes & SshSftpWindows.FOLDER) != 0)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.FileIsADirectory);
		}
	}

	// What Windows cannot keep is refused before anything is changed. Extended attributes are passed over; version 6,
	// which has them refused, never gets them here.
	private static void DemandSupported(SshSftpAttributes attributes)
	{
		if (attributes.UserId is not null || attributes.GroupId is not null
			|| attributes.AccessControlList is not null || attributes.Owner is not null || attributes.Group is not null
			|| attributes.ChangeTime is not null || attributes.AllocationSize is not null || attributes.AttributeBits is not null
			|| attributes.ValidAttributeBits is not null || attributes.TextHint is not null || attributes.MimeType is not null
			|| attributes.LinkCount is not null || attributes.UntranslatedName is not null)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
		}

		if (attributes.Size > long.MaxValue)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidParameter);
		}
	}

	private static void SetLength(SafeFileHandle file, ulong size)
	{
		try
		{
			RandomAccess.SetLength(file, (long)size);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}
	}

	private static void Describe(SafeFileHandle file, SshSftpAttributes attributes)
	{
		try
		{
			// The attribute means something else on a folder.
			if (attributes.Permissions is uint permissions && !File.GetAttributes(file).HasFlag(FileAttributes.Directory))
			{
				FileAttributes current = File.GetAttributes(file);
				File.SetAttributes(file, (permissions & OWNER_WRITE) == 0 ? current | FileAttributes.ReadOnly : current & ~FileAttributes.ReadOnly);
			}

			if (attributes.CreateTime is DateTimeOffset created)
			{
				File.SetCreationTimeUtc(file, created.UtcDateTime);
			}

			if (attributes.AccessTime is DateTimeOffset accessed)
			{
				File.SetLastAccessTimeUtc(file, accessed.UtcDateTime);
			}

			if (attributes.ModifyTime is DateTimeOffset modified)
			{
				File.SetLastWriteTimeUtc(file, modified.UtcDateTime);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
		}
	}

	private static SshSftpEntry Entry(ref FileSystemEntry entry)
	{
		bool link = (entry.Attributes & FileAttributes.ReparsePoint) != 0;
		SshSftpFileType type = link ? SshSftpFileType.SymbolicLink : entry.IsDirectory ? SshSftpFileType.Directory : SshSftpFileType.Regular;

		return new SshSftpEntry(entry.FileName.ToString(), new SshSftpAttributes
		{
			Type = type,
			Size = (ulong)entry.Length,
			Permissions = Permissions(entry.IsDirectory, (entry.Attributes & FileAttributes.ReadOnly) != 0),
			CreateTime = entry.CreationTimeUtc,
			AccessTime = entry.LastAccessTimeUtc,
			ModifyTime = entry.LastWriteTimeUtc,
		});
	}

	private static SshSftpAttributes Attributes(SshSftpWindows.HandleInformation information)
	{
		bool folder = (information.Attributes & SshSftpWindows.FOLDER) != 0;
		bool link = (information.Attributes & SshSftpWindows.REPARSE_POINT) != 0;

		return new SshSftpAttributes
		{
			Type = link ? SshSftpFileType.SymbolicLink : folder ? SshSftpFileType.Directory : SshSftpFileType.Regular,
			Size = ((ulong)information.SizeHigh << 32) | information.SizeLow,
			Permissions = Permissions(folder, (information.Attributes & SshSftpWindows.READ_ONLY) != 0),
			LinkCount = information.Links,
			CreateTime = Time(information.CreationHigh, information.CreationLow),
			AccessTime = Time(information.AccessHigh, information.AccessLow),
			ModifyTime = Time(information.WriteHigh, information.WriteLow),
		};
	}

	// 0755 for a folder, 0644 for a file and 0444 for a read-only one.
	private static uint Permissions(bool folder, bool readOnly) => folder ? 0x1EDU : readOnly ? 0x124U : 0x1A4U;

	private static DateTimeOffset? Time(uint high, uint low)
	{
		long ticks = ((long)high << 32) | low;

		return ticks > 0 && ticks <= DateTime.MaxValue.ToFileTimeUtc() ? new DateTimeOffset(DateTime.FromFileTimeUtc(ticks)) : null;
	}
}
