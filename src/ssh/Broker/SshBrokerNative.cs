// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Broker;

/// <summary>What the system says about one file, without following a link.</summary>
/// <param name="Mode">The type and the permission bits.</param>
/// <param name="User">The owner.</param>
internal readonly record struct SshBrokerFileStatus(int Mode, uint User)
{
	private const int TYPE = 0xF000;

	public bool IsFolder => (Mode & TYPE) == 0x4000;

	public bool IsFile => (Mode & TYPE) == 0x8000;

	public bool IsLink => (Mode & TYPE) == 0xA000;

	public bool IsSocket => (Mode & TYPE) == 0xC000;

	/// <summary>Gets the rights of the owner, the group and the others.</summary>
	public UnixFileMode Rights => (UnixFileMode)(Mode & 0x1FF);
}

/// <summary>The calls of the system that .NET does not give.</summary>
/// <remarks>
/// Specification: none (GoldBull design). What the calls of Linux, their flags and their errors mean is in the manual
/// pages open(2), statx(2), inode(7), flock(2), geteuid(2) and errno(3). Their numbers are not chosen here: they are
/// those of the headers asm-generic/fcntl.h (open flags, the lock operations), linux/fcntl.h (the AT_ values),
/// linux/stat.h (struct statx, its masks and the file types), asm-generic/errno-base.h and asm-generic/errno.h. The flag
/// against following a link differs on Arm64: that value is the one of the Linux header
/// arch/arm64/include/uapi/asm/fcntl.h (O_NOFOLLOW, 1 shifted by 15), and the flag is checked at start. The call of
/// Windows is GetNamedPipeClientProcessId of the Win32 API.
/// </remarks>
internal static partial class SshBrokerNative
{
	private const int CURRENT_FOLDER = -100;
	private const int SYMLINK_NOFOLLOW = 0x100;
	private const int EMPTY_PATH = 0x1000;
	private const uint STATX_FIELDS = 0x7FF;

	// The type, the mode and the owner.
	private const uint STATX_NEEDED = 0x1 | 0x2 | 0x8;
	private const int STATX_LENGTH = 256;

	private const int READ_ONLY = 0;
	private const int READ_WRITE = 2;
	private const int CREATE = 0x40;
	private const int CLOSE_ON_EXEC = 0x80000;
	private const int X64_NO_FOLLOW = 0x20000;
	private const int ARM64_NO_FOLLOW = 0x8000;
	private const uint OWNER_READ_WRITE = 0x180;

	private const int LOCK_EXCLUSIVE = 2;
	private const int LOCK_NO_WAIT = 4;

	private const int ENOENT = 2;
	private const int ELOOP = 40;

	/// <summary>Gets the flag against following a link on this processor.</summary>
	public static int NoFollow => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? ARM64_NO_FOLLOW : X64_NO_FOLLOW;

	/// <summary>Refuses a processor whose numbers are not the ones above, and a system on which a link is followed.</summary>
	[SupportedOSPlatform("linux")]
	public static void DemandSupport()
	{
		if (RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64))
		{
			throw new SshBrokerException("The broker runs on x64 and Arm64 only.");
		}

		DemandNoFollow(NoFollow);
	}

	/// <summary>Refuses a flag with which the system still opens a link.</summary>
	/// <exception cref="SshBrokerException">Thrown when the flag does not hold.</exception>
	[SupportedOSPlatform("linux")]
	public static void DemandNoFollow(int flag)
	{
		// A link every process has, to a file.
		using SafeFileHandle handle = Open("/proc/self/exe", READ_ONLY | CLOSE_ON_EXEC | flag, 0);

		if (!handle.IsInvalid || Marshal.GetLastPInvokeError() != ELOOP)
		{
			throw new SshBrokerException("The system does not keep a link from being followed, or has no /proc.");
		}
	}

	/// <summary>Gets the status of a path, or <see langword="null"/> when there is nothing there.</summary>
	[SupportedOSPlatform("linux")]
	public static SshBrokerFileStatus? Status(string path)
	{
		byte[] status = new byte[STATX_LENGTH];

		if (Statx(CURRENT_FOLDER, path, SYMLINK_NOFOLLOW, STATX_FIELDS, status) == 0)
		{
			return Parse(status);
		}

		return Marshal.GetLastPInvokeError() == ENOENT ? null : throw new SshBrokerException("A file of the endpoint cannot be examined.");
	}

	/// <summary>Opens the lock file, creating it for the owner only and never through a link, and locks it.</summary>
	/// <returns>The handle that holds the lock until it is closed.</returns>
	[SupportedOSPlatform("linux")]
	public static SafeFileHandle Lock(string path)
	{
		SafeFileHandle handle = Open(path, READ_WRITE | CREATE | CLOSE_ON_EXEC | NoFollow, OWNER_READ_WRITE);

		try
		{
			byte[] status = new byte[STATX_LENGTH];

			if (handle.IsInvalid || Statx(handle, string.Empty, EMPTY_PATH, STATX_FIELDS, status) != 0)
			{
				throw new SshBrokerException("The lock of the endpoint cannot be opened.");
			}

			SshBrokerFileStatus file = Parse(status);

			if (!file.IsFile || file.User != EffectiveUser() || file.Rights != (UnixFileMode.UserRead | UnixFileMode.UserWrite))
			{
				throw new SshBrokerException("The lock of the endpoint is not a file of the current user alone.");
			}

			return Flock(handle, LOCK_EXCLUSIVE | LOCK_NO_WAIT) == 0 ? handle : throw new SshBrokerException("Another broker holds the endpoint.");
		}
		catch
		{
			handle.Dispose();

			throw;
		}
	}

	[LibraryImport("libc", EntryPoint = "geteuid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial uint EffectiveUser();

	[LibraryImport("kernel32.dll", EntryPoint = "GetNamedPipeClientProcessId", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetPipeClientProcess(SafePipeHandle pipe, out uint processId);

	// struct statx: the mask at 0, the owner at 20, the mode at 28, in the byte order of the processor.
	private static SshBrokerFileStatus Parse(ReadOnlySpan<byte> status) =>
		(MemoryMarshal.Read<uint>(status) & STATX_NEEDED) == STATX_NEEDED
			? new SshBrokerFileStatus(MemoryMarshal.Read<ushort>(status[28..]), MemoryMarshal.Read<uint>(status[20..]))
			: throw new SshBrokerException("The system does not say what a file of the endpoint is.");

	[LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Statx(int folder, string path, int flags, uint mask, byte[] status);

	[LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Statx(SafeFileHandle file, string path, int flags, uint mask, byte[] status);

	[LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial SafeFileHandle Open(string path, int flags, uint mode);

	[LibraryImport("libc", EntryPoint = "flock", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Flock(SafeFileHandle file, int operation);
}
