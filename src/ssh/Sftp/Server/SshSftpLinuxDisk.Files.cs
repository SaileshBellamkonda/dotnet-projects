// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-02 sections 5 and 6.3; draft-ietf-secsh-filexfer-13 sections 7 and 8.1.1.
// Only regular files are opened: opening a pipe or a device can wait for ever or act on hardware. Attributes are read
// with statx, whose layout is the same on every processor. The layout and masks are those of linux/stat.h (struct statx,
// S_IF*), UTIME_OMIT that of bits/stat.h; see statx(2), inode(7) and utimensat(2).
internal sealed partial class SshSftpLinuxDisk
{
	// 06000, 07000 and 01777.
	private const uint SET_ID_BITS = 0xC00;
	// Gap SFT-G7.
	private const uint ALL_BITS = 0xFFF;
	private const uint CREATION_BITS = 0x3FF;
	private const uint UNCHANGED = uint.MaxValue;
	private const long OMIT_TIME = 0x3FFF_FFFE;
	private const int STAT_LENGTH = 256;
	private const uint BIRTH_TIME = 0x800;
	private const int ATTEMPTS = 3;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the handle it is given.")]
	public SafeFileHandle Open(string[] path, SshSftpOpenRequest request)
	{
		// Before anything is made.
		DemandSupported(request.Attributes, folder: false);

		using SafeFileHandle folder = Parent(path);
		bool creates = request.Disposition is SshSftpOpenDisposition.CreateNew or SshSftpOpenDisposition.CreateOrTruncate
			or SshSftpOpenDisposition.OpenOrCreate;

		// Another session can make or remove the file between two calls.
		for (int attempt = 0; attempt < ATTEMPTS; attempt++)
		{
			if (creates && TryCreate(folder, path[^1], request) is { } made)
			{
				return made;
			}

			if (TryOpenExisting(folder, path[^1], request, creates) is { } opened)
			{
				return opened;
			}
		}

		throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
	}

	public void Close(string[] path, SafeFileHandle file, SshSftpOpenRequest request)
	{
		using (file)
		{
			if ((request.Options & SshSftpOpenOptions.DeleteOnClose) == 0)
			{
				return;
			}

			using SafeFileHandle folder = Parent(path);

			// Only what was opened: the name can stand for something else by now.
			if (TryStat(folder, path[^1]) is { } named && Identity(named) == Identity(Stat(file)))
			{
				SshSftpLinux.Require(SshSftpLinux.UnlinkAt(folder, path[^1], 0));
			}
		}
	}

	public SshSftpAttributes Describe(SafeFileHandle file) => Attributes(Stat(file));

	public (ulong Volume, ulong File) Identify(SafeFileHandle file) => Identity(Stat(file));

	// Size, permissions, the times of access and of change to the content, and parts of a second.
	public uint SettableAttributes => 0x12D;

	public void Change(SafeFileHandle file, SshSftpAttributes attributes)
	{
		SshSftpFileType kind = Kind(Stat(file));
		DemandSupported(attributes, kind == SshSftpFileType.Directory);
		string held = Held(file);

		if (attributes.Size is ulong size)
		{
			if (kind != SshSftpFileType.Regular)
			{
				throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);
			}

			SshSftpLinux.Require(SshSftpLinux.Truncate(held, (long)size));
		}

		if (attributes.UserId is not null || attributes.GroupId is not null)
		{
			SshSftpLinux.Require(SshSftpLinux.ChangeOwner(held, attributes.UserId ?? UNCHANGED, attributes.GroupId ?? UNCHANGED));
		}

		if (attributes.Permissions is uint permissions)
		{
			SshSftpLinux.Require(SshSftpLinux.ChangeMode(held, permissions & ALL_BITS));
		}

		if (attributes.AccessTime is not null || attributes.ModifyTime is not null)
		{
			long[] times = [.. TimeSpecification(attributes.AccessTime), .. TimeSpecification(attributes.ModifyTime)];
			SshSftpLinux.Require(SshSftpLinux.ChangeTimes(SshSftpLinux.CURRENT_FOLDER, held, times, 0));
		}
	}

	public void Change(string[] path, SshSftpAttributes attributes)
	{
		using SafeFileHandle held = OpenEntry(path);

		// The server resolves a link before it sets attributes, so one here came after.
		if (Kind(Stat(held)) == SshSftpFileType.SymbolicLink)
		{
			throw SshSftpDiskFailure.Denied();
		}

		Change(held, attributes);
	}

	private static bool SetsMore(SshSftpAttributes attributes) => attributes.UserId is not null || attributes.GroupId is not null
		|| attributes.AccessTime is not null || attributes.ModifyTime is not null;

	// What a disk of this kind cannot keep is refused before anything is changed. Extended attributes are passed over;
	// version 6, which has them refused, never gets them here.
	private static void DemandSupported(SshSftpAttributes attributes, bool folder)
	{
		if (attributes.AccessControlList is not null || attributes.Owner is not null
			|| attributes.Group is not null || attributes.CreateTime is not null || attributes.ChangeTime is not null
			|| attributes.AllocationSize is not null || attributes.AttributeBits is not null || attributes.ValidAttributeBits is not null
			|| attributes.TextHint is not null || attributes.MimeType is not null || attributes.LinkCount is not null
			|| attributes.UntranslatedName is not null)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
		}

		// A file with such a bit runs as the account of the server, or as its group.
		if (!folder && (attributes.Permissions & SET_ID_BITS) > 0)
		{
			throw SshSftpDiskFailure.Denied();
		}

		if (attributes.Size > long.MaxValue)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.InvalidParameter);
		}
	}

	private static long[] TimeSpecification(DateTimeOffset? time) => time is DateTimeOffset at
		? [at.ToUnixTimeSeconds(), at.UtcTicks % TimeSpan.TicksPerSecond * TimeSpan.NanosecondsPerTick]
		: [0, OMIT_TIME];

	private static int AccessFlags(SshSftpOpenRequest request)
	{
		bool truncates = request.Disposition is SshSftpOpenDisposition.CreateOrTruncate or SshSftpOpenDisposition.TruncateExisting;
		int access = request.Access switch
		{
			SshSftpAccessModes.Read | SshSftpAccessModes.Write => SshSftpLinux.READ_WRITE,
			SshSftpAccessModes.Write => SshSftpLinux.WRITE_ONLY,
			SshSftpAccessModes.Read => truncates ? SshSftpLinux.READ_WRITE : SshSftpLinux.READ_ONLY,
			_ => truncates ? SshSftpLinux.WRITE_ONLY : SshSftpLinux.READ_ONLY,
		};

		if ((request.Options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend)) != 0)
		{
			access |= SshSftpLinux.APPEND;
		}

		return access | SshSftpLinux.NoFollow | SshSftpLinux.CLOSE_ON_EXEC | SshSftpLinux.NON_BLOCKING | SshSftpLinux.NO_TERMINAL;
	}

	// Null when the file exists and may.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Returned to the caller, or disposed on failure.")]
	private SafeFileHandle? TryCreate(SafeFileHandle folder, string name, SshSftpOpenRequest request)
	{
		uint mode = request.Attributes.Permissions & CREATION_BITS ?? FILE_MODE;
		SafeFileHandle made = SshSftpLinux.OpenAt(folder, name, AccessFlags(request) | SshSftpLinux.CREATE | SshSftpLinux.EXCLUSIVE, mode);

		if (made.IsInvalid)
		{
			int error = Marshal.GetLastPInvokeError();
			made.Dispose();

			return error == SshSftpLinux.EEXIST && request.Disposition != SshSftpOpenDisposition.CreateNew
				? null
				: throw SshSftpLinux.Failure(error);
		}

		// The mode is the one asked for, less what the process keeps from new files.
		SshSftpAttributes rest = request.Attributes with { Size = null, Permissions = null };

		if (SetsMore(rest))
		{
			try
			{
				Change(made, rest);
			}
			catch
			{
				made.Dispose();

				throw;
			}
		}

		return made;
	}

	// Null when the file went away and may be made.
	private static SafeFileHandle? TryOpenExisting(SafeFileHandle folder, string name, SshSftpOpenRequest request, bool creates)
	{
		if (TryStat(folder, name) is not { } stat)
		{
			return creates ? null : throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoSuchFile);
		}

		DemandFile(Kind(stat));

		bool truncates = request.Disposition is SshSftpOpenDisposition.CreateOrTruncate or SshSftpOpenDisposition.TruncateExisting;
		// Without access to the content, a handle that only names the file.
		int flags = request.Access == SshSftpAccessModes.None && !truncates
			? Entry
			: AccessFlags(request) | (truncates ? SshSftpLinux.TRUNCATE : 0);
		SafeFileHandle opened = SshSftpLinux.OpenAt(folder, name, flags, 0);

		if (opened.IsInvalid)
		{
			int error = Marshal.GetLastPInvokeError();
			opened.Dispose();

			return error == SshSftpLinux.ENOENT && creates ? null : throw SshSftpLinux.Failure(error);
		}

		try
		{
			// What was opened must still be a file, whatever was put there meanwhile.
			DemandFile(Kind(Stat(opened)));
		}
		catch
		{
			opened.Dispose();

			throw;
		}

		return opened;
	}

	private static void DemandFile(SshSftpFileType kind)
	{
		if (kind != SshSftpFileType.Regular)
		{
			throw SshSftpDiskFailure.Of(kind switch
			{
				SshSftpFileType.SymbolicLink => SshSftpStatusCode.LinkLoop,
				SshSftpFileType.Directory => SshSftpStatusCode.FileIsADirectory,
				_ => SshSftpStatusCode.Failure,
			});
		}
	}

	// Of what a name in a folder stands for, a link itself; null when there is nothing of that name.
	private static byte[]? TryStat(SafeFileHandle folder, string name) => TryStat(folder, name, SshSftpLinux.SYMLINK_NOFOLLOW);

	private static byte[] Stat(SafeFileHandle handle) =>
		TryStat(handle, string.Empty, SshSftpLinux.EMPTY_PATH) ?? throw SshSftpDiskFailure.Of(SshSftpStatusCode.NoSuchFile);

	private static byte[]? TryStat(SafeFileHandle folder, string name, int flags)
	{
		byte[] result = new byte[STAT_LENGTH];

		if (SshSftpLinux.Statx(folder, name, flags, SshSftpLinux.STATX_FIELDS, result) == 0)
		{
			return result;
		}

		int error = Marshal.GetLastPInvokeError();

		return error == SshSftpLinux.ENOENT ? null : throw SshSftpLinux.Failure(error);
	}

	// struct statx: stx_mode at 28, stx_ino at 32, stx_dev_major and stx_dev_minor at 136.
	private static (ulong Device, ulong Node) Identity(ReadOnlySpan<byte> stat) =>
		(BinaryPrimitives.ReadUInt64LittleEndian(stat[136..]), BinaryPrimitives.ReadUInt64LittleEndian(stat[32..]));

	private static uint Mode(ReadOnlySpan<byte> stat) => BinaryPrimitives.ReadUInt16LittleEndian(stat[28..]);

	private static SshSftpFileType Kind(ReadOnlySpan<byte> stat) => (Mode(stat) & 0xF000) switch
	{
		0x8000 => SshSftpFileType.Regular,
		0x4000 => SshSftpFileType.Directory,
		0xA000 => SshSftpFileType.SymbolicLink,
		0xC000 => SshSftpFileType.Socket,
		0x2000 => SshSftpFileType.CharacterDevice,
		0x6000 => SshSftpFileType.BlockDevice,
		0x1000 => SshSftpFileType.Fifo,
		_ => SshSftpFileType.Unknown,
	};

	// stx_mask at 0, stx_nlink at 16, stx_uid at 20, stx_gid at 24, stx_size at 40, stx_blocks at 48, then the times of
	// access, birth, status change and content change at 64, 80, 96 and 112, 16 bytes each.
	private static SshSftpAttributes Attributes(ReadOnlySpan<byte> stat) => new()
	{
		Type = Kind(stat),
		Size = BinaryPrimitives.ReadUInt64LittleEndian(stat[40..]),
		AllocationSize = BinaryPrimitives.ReadUInt64LittleEndian(stat[48..]) * 512,
		UserId = BinaryPrimitives.ReadUInt32LittleEndian(stat[20..]),
		GroupId = BinaryPrimitives.ReadUInt32LittleEndian(stat[24..]),
		Permissions = Mode(stat) & ALL_BITS,
		LinkCount = BinaryPrimitives.ReadUInt32LittleEndian(stat[16..]),
		AccessTime = Time(stat[64..]),
		CreateTime = (BinaryPrimitives.ReadUInt32LittleEndian(stat) & BIRTH_TIME) != 0 ? Time(stat[80..]) : null,
		ChangeTime = Time(stat[96..]),
		ModifyTime = Time(stat[112..]),
	};

	private static DateTimeOffset? Time(ReadOnlySpan<byte> time)
	{
		long seconds = BinaryPrimitives.ReadInt64LittleEndian(time);
		uint nanoseconds = BinaryPrimitives.ReadUInt32LittleEndian(time[8..]);

		// A time a file system made up, outside what a date holds, is left out.
		return seconds > DateTimeOffset.MinValue.ToUnixTimeSeconds() && seconds < DateTimeOffset.MaxValue.ToUnixTimeSeconds()
			? DateTimeOffset.FromUnixTimeSeconds(seconds).AddTicks(nanoseconds / TimeSpan.NanosecondsPerTick)
			: null;
	}
}
