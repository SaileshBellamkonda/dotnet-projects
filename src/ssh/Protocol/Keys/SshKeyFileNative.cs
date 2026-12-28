// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Opens key files on Linux without following a link and without waiting for what is not a regular file.</summary>
/// <remarks>
/// Specification: none (GoldBull design). What the calls of Linux, their flags and their errors mean is in the manual
/// pages open(2), statx(2), inode(7), flock(2) and errno(3). Their numbers are not chosen here: they are those of the
/// headers asm-generic/fcntl.h (open flags, the lock operations), linux/fcntl.h (the AT_ values), linux/stat.h (struct
/// statx, its masks and the file types), asm-generic/errno-base.h and asm-generic/errno.h. The flag against following a
/// link differs on Arm64: that value is the one of the Linux header arch/arm64/include/uapi/asm/fcntl.h (O_NOFOLLOW, 1
/// shifted by 15).
/// </remarks>
internal static partial class SshKeyFileNative
{
	private const int CURRENT_FOLDER = -100;
	private const int SYMLINK_NOFOLLOW = 0x100;
	private const int EMPTY_PATH = 0x1000;
	private const uint STATX_TYPE = 0x1;
	private const int STATX_LENGTH = 256;
	private const int TYPE = 0xF000;
	private const int REGULAR = 0x8000;

	private const int READ_ONLY = 0;
	private const int READ_WRITE = 2;
	private const int CREATE = 0x40;
	private const int NO_CONTROLLING_TERMINAL = 0x100;
	private const int NON_BLOCKING = 0x800;
	private const int CLOSE_ON_EXEC = 0x80000;
	private const int X64_NO_FOLLOW = 0x20000;
	private const int ARM64_NO_FOLLOW = 0x8000;
	private const uint OWNER_READ_WRITE = 0x180;

	private const int LOCK_EXCLUSIVE = 2;
	private const int LOCK_NO_WAIT = 4;

	private const int ENOENT = 2;
	private const int ENOTDIR = 20;
	private const int ELOOP = 40;

	/// <summary>Gets a value indicating whether the numbers above are those of this system.</summary>
	[SupportedOSPlatformGuard("linux")]
	public static bool IsSupported =>
		OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64;

	private static int Flags => CLOSE_ON_EXEC | NON_BLOCKING | NO_CONTROLLING_TERMINAL
		| (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? ARM64_NO_FOLLOW : X64_NO_FOLLOW);

	/// <summary>Opens a regular file for reading, or gets <see langword="null"/> when there is nothing at the path.</summary>
	/// <exception cref="SshKeyException">Thrown for a link and for what is not a regular file.</exception>
	/// <exception cref="IOException">Thrown when the file cannot be opened.</exception>
	[SupportedOSPlatform("linux")]
	public static SafeFileHandle? OpenRead(string path)
	{
		SafeFileHandle handle = Open(path, READ_ONLY | Flags, 0);

		if (handle.IsInvalid)
		{
			int error = Marshal.GetLastPInvokeError();
			handle.Dispose();

			return error is ENOENT or ENOTDIR ? null : throw Failed(path, error);
		}

		return Regular(handle, path);
	}

	/// <summary>Opens a lock file, which it creates for the owner only, and locks it.</summary>
	/// <returns>The handle that holds the lock until it is closed.</returns>
	/// <exception cref="SshKeyException">Thrown for a link and for what is not a regular file.</exception>
	/// <exception cref="IOException">Thrown when the file cannot be opened or another holds the lock.</exception>
	[SupportedOSPlatform("linux")]
	public static SafeFileHandle Lock(string path)
	{
		SafeFileHandle handle = Open(path, READ_WRITE | CREATE | Flags, OWNER_READ_WRITE);

		if (handle.IsInvalid)
		{
			int error = Marshal.GetLastPInvokeError();
			handle.Dispose();

			throw Failed(path, error);
		}

		_ = Regular(handle, path);

		if (Flock(handle, LOCK_EXCLUSIVE | LOCK_NO_WAIT) != 0)
		{
			int error = Marshal.GetLastPInvokeError();
			handle.Dispose();

			// The number of the error says whether to wait for the holder.
			throw new IOException($"'{path}' is locked.", error);
		}

		return handle;
	}

	/// <summary>Refuses to have a new file take the place of a link or of what is not a regular file.</summary>
	/// <exception cref="SshKeyException">Thrown for a link and for what is not a regular file.</exception>
	/// <exception cref="IOException">Thrown when the path cannot be examined.</exception>
	[SupportedOSPlatform("linux")]
	public static void DemandReplaceable(string path)
	{
		byte[] status = new byte[STATX_LENGTH];

		if (Statx(CURRENT_FOLDER, path, SYMLINK_NOFOLLOW, STATX_TYPE, status) != 0)
		{
			int error = Marshal.GetLastPInvokeError();

			if (error != ENOENT)
			{
				throw Failed(path, error);
			}
		}
		else if (!IsRegular(status))
		{
			throw NotRegular(path);
		}
	}

	private static SafeFileHandle Regular(SafeFileHandle handle, string path)
	{
		byte[] status = new byte[STATX_LENGTH];

		if (Statx(handle, string.Empty, EMPTY_PATH, STATX_TYPE, status) == 0 && IsRegular(status))
		{
			return handle;
		}

		handle.Dispose();

		throw NotRegular(path);
	}

	// struct statx: the mask at 0 and the mode at 28, in the byte order of the processor.
	private static bool IsRegular(ReadOnlySpan<byte> status) =>
		(MemoryMarshal.Read<uint>(status) & STATX_TYPE) != 0 && (MemoryMarshal.Read<ushort>(status[28..]) & TYPE) == REGULAR;

	private static Exception Failed(string path, int error) => error == ELOOP
		? NotRegular(path)
		: new IOException($"'{path}' cannot be opened: {Marshal.GetPInvokeErrorMessage(error)}", error);

	private static SshKeyException NotRegular(string path) =>
		new($"'{path}' is a symbolic link or not a regular file.") { Failure = SshKeyFailure.UnsafePermissions };

	// open(2) returns an int; a handle built from it has defined upper bits, unlike one marshalled as the return value.
	private static SafeFileHandle Open(string path, int flags, uint mode)
	{
		int descriptor = OpenDescriptor(path, flags, mode);
		int error = Marshal.GetLastPInvokeError();
		SafeFileHandle handle = new(descriptor, ownsHandle: true);
		Marshal.SetLastPInvokeError(error);
		return handle;
	}

	[LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int OpenDescriptor(string path, int flags, uint mode);

	[LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Statx(int folder, string path, int flags, uint mask, byte[] status);

	[LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Statx(SafeFileHandle file, string path, int flags, uint mask, byte[] status);

	[LibraryImport("libc", EntryPoint = "flock", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Flock(SafeFileHandle file, int operation);
}
