// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: none (GoldBull design). The calls of the C library that work relative to an open folder, which .NET
// does not give. What they, their flags and their errors mean is in the Linux manual pages open(2), statx(2),
// readlink(2), mkdir(2), unlink(2), rename(2), symlink(2), link(2), truncate(2), chmod(2), chown(2), utimensat(2) and
// errno(3). The numbers are those of the headers asm-generic/fcntl.h (open flags), linux/fcntl.h (the AT_ values),
// linux/stat.h (the statx masks), linux/fs.h (RENAME_NOREPLACE), asm-generic/errno-base.h and asm-generic/errno.h. The
// two flags that differ on Arm64 have the values of arch/arm64/include/uapi/asm/fcntl.h (O_DIRECTORY, 1 shifted by 14;
// O_NOFOLLOW, 1 shifted by 15); both are checked at start.
[SupportedOSPlatform("linux")]
internal static partial class SshSftpLinux
{
	public const int CURRENT_FOLDER = -100;

	public const int READ_ONLY = 0;
	public const int WRITE_ONLY = 1;
	public const int READ_WRITE = 2;
	public const int CREATE = 0x40;
	public const int EXCLUSIVE = 0x80;
	public const int NO_TERMINAL = 0x100;
	public const int TRUNCATE = 0x200;
	public const int APPEND = 0x400;
	public const int NON_BLOCKING = 0x800;
	public const int CLOSE_ON_EXEC = 0x80000;
	public const int PATH_ONLY = 0x200000;

	public const int SYMLINK_NOFOLLOW = 0x100;
	public const int REMOVE_FOLDER = 0x200;
	public const int EMPTY_PATH = 0x1000;
	public const uint STATX_FIELDS = 0xFFF;
	public const uint NO_REPLACE = 1;

	public const int ENOENT = 2;
	public const int EEXIST = 17;
	public const int ENOTDIR = 20;
	public const int EINVAL = 22;
	public const int ENOSYS = 38;
	public const int ELOOP = 40;

	private const int X64_DIRECTORY = 0x10000;
	private const int X64_NO_FOLLOW = 0x20000;
	private const int ARM64_DIRECTORY = 0x4000;
	private const int ARM64_NO_FOLLOW = 0x8000;

	public static int Directory => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? ARM64_DIRECTORY : X64_DIRECTORY;

	public static int NoFollow => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? ARM64_NO_FOLLOW : X64_NO_FOLLOW;

	/// <summary>Refuses a system on which the flags that keep links from being followed are not what is assumed.</summary>
	/// <exception cref="PlatformNotSupportedException">Thrown on another processor, or when a flag does not hold.</exception>
	public static void DemandSupport()
	{
		// A link every process has, to a file.
		const string LINK = "/proc/self/exe";

		if (RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64
			&& FailsWith(LINK, READ_ONLY | NoFollow | CLOSE_ON_EXEC, ELOOP)
			&& FailsWith(LINK, READ_ONLY | Directory | CLOSE_ON_EXEC, ENOTDIR))
		{
			return;
		}

		throw new PlatformNotSupportedException("The built-in SFTP file system needs Linux on x64 or Arm64 with /proc.");
	}

	/// <summary>The status of the error the last call left.</summary>
	public static SshSftpException LastFailure() => Failure(Marshal.GetLastPInvokeError());

	public static SshSftpException Failure(int error) => SshSftpDiskFailure.Of(error switch
	{
		ENOENT => SshSftpStatusCode.NoSuchFile,
		// EPERM and EACCES.
		1 or 13 => SshSftpStatusCode.PermissionDenied,
		EEXIST => SshSftpStatusCode.FileAlreadyExists,
		ENOTDIR => SshSftpStatusCode.NotADirectory,
		// EISDIR.
		21 => SshSftpStatusCode.FileIsADirectory,
		// ENOTEMPTY.
		39 => SshSftpStatusCode.DirectoryNotEmpty,
		ELOOP => SshSftpStatusCode.LinkLoop,
		// ENAMETOOLONG.
		36 => SshSftpStatusCode.InvalidFilename,
		// ENOSPC.
		28 => SshSftpStatusCode.NoSpaceOnFilesystem,
		// EDQUOT.
		122 => SshSftpStatusCode.QuotaExceeded,
		// EROFS.
		30 => SshSftpStatusCode.WriteProtect,
		// EXDEV and EOPNOTSUPP.
		18 or 95 => SshSftpStatusCode.OperationUnsupported,
		EINVAL => SshSftpStatusCode.InvalidParameter,
		_ => SshSftpStatusCode.Failure,
	});

	/// <summary>Gives the open handle, or throws what the call failed with.</summary>
	public static SafeFileHandle Require(SafeFileHandle handle)
	{
		if (!handle.IsInvalid)
		{
			return handle;
		}

		int error = Marshal.GetLastPInvokeError();
		handle.Dispose();

		throw Failure(error);
	}

	/// <summary>Throws unless the call succeeded.</summary>
	public static void Require(int result)
	{
		if (result != 0)
		{
			throw LastFailure();
		}
	}

	[LibraryImport("libc", EntryPoint = "openat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial SafeFileHandle OpenAt(SafeFileHandle folder, string name, int flags, uint mode);

	[LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial SafeFileHandle Open(string path, int flags, uint mode);

	[LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Statx(SafeFileHandle folder, string name, int flags, uint mask, [Out] byte[] result);

	[LibraryImport("libc", EntryPoint = "readlinkat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial nint ReadLinkAt(SafeFileHandle folder, string name, [Out] byte[] target, nint length);

	[LibraryImport("libc", EntryPoint = "readlink", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial nint ReadLink(string path, [Out] byte[] target, nint length);

	[LibraryImport("libc", EntryPoint = "mkdirat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int MakeFolderAt(SafeFileHandle folder, string name, uint mode);

	[LibraryImport("libc", EntryPoint = "unlinkat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int UnlinkAt(SafeFileHandle folder, string name, int flags);

	[LibraryImport("libc", EntryPoint = "renameat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int RenameAt(SafeFileHandle folder, string name, SafeFileHandle newFolder, string newName);

	[LibraryImport("libc", EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int RenameAt2(SafeFileHandle folder, string name, SafeFileHandle newFolder, string newName, uint flags);

	[LibraryImport("libc", EntryPoint = "symlinkat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int SymbolicLinkAt(string target, SafeFileHandle folder, string name);

	[LibraryImport("libc", EntryPoint = "linkat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int LinkAt(SafeFileHandle folder, string name, SafeFileHandle newFolder, string newName, int flags);

	[LibraryImport("libc", EntryPoint = "truncate", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Truncate(string path, long length);

	[LibraryImport("libc", EntryPoint = "chmod", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int ChangeMode(string path, uint mode);

	[LibraryImport("libc", EntryPoint = "chown", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int ChangeOwner(string path, uint user, uint group);

	// Two times of seconds and nanoseconds: the last access and the last change of the content.
	[LibraryImport("libc", EntryPoint = "utimensat", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int ChangeTimes(int folder, string path, [In] long[] times, int flags);

	private static bool FailsWith(string path, int flags, int error)
	{
		using SafeFileHandle handle = Open(path, flags, 0);

		return handle.IsInvalid && Marshal.GetLastPInvokeError() == error;
	}
}
