// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The calls of the C library that start, watch and prepare a network process on Linux.</summary>
/// <remarks>
/// <para>
/// The calls are those of the manual pages socketpair(2), fcntl(2), close(2), posix_spawn(3), sigsetops(3), kill(2),
/// waitpid(2), prctl(2) and getppid(2). The constants are those of the Linux interface, the same on x86-64 and Arm64:
/// the headers bits/socket.h, asm-generic/fcntl.h, linux/fcntl.h, asm-generic/errno-base.h, asm-generic/signal.h,
/// linux/prctl.h, linux/wait.h and spawn.h.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static partial class SshSeparationNative
{
	public const int AF_UNIX = 1;
	public const int SOCK_STREAM = 1;
	public const int SOCK_CLOEXEC = 0x80000;
	public const int O_RDONLY = 0;
	public const int O_WRONLY = 1;
	public const int F_SETFD = 2;
	public const int FD_CLOEXEC = 1;
	public const int F_DUPFD_CLOEXEC = 1030;
	public const int EINTR = 4;
	public const int SIGKILL = 9;
	public const int WNOHANG = 1;
	public const int PR_SET_PDEATHSIG = 1;
	public const int PR_SET_NO_NEW_PRIVS = 38;
	public const short POSIX_SPAWN_SETSIGDEF = 0x04;
	public const short POSIX_SPAWN_SETSIGMASK = 0x08;
	public const short POSIX_SPAWN_SETSID = 0x80;

	// waitid(2): one process by its identifier, ended, and left to be reaped.
	public const int P_PID = 1;
	public const int WEXITED = 4;
	public const int WNOWAIT = 0x01000000;

	[LibraryImport("libc", EntryPoint = "socketpair", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int SocketPair(int domain, int type, int protocol, Span<int> ends);

	[LibraryImport("libc", EntryPoint = "fcntl", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Control(SafeHandle descriptor, int command, int argument);

	[LibraryImport("libc", EntryPoint = "fcntl", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Control(int descriptor, int command, int argument);

	[LibraryImport("libc", EntryPoint = "chown", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int ChangeOwner(string path, uint owner, uint group);

	/// <summary>Says whether the peer of a stream socket closed it or ended its writing (poll(2)).</summary>
	/// <param name="socket">The socket.</param>
	/// <returns><see langword="true"/> when it did.</returns>
	public static bool PeerHasClosed(SafeHandle socket)
	{
		const short POLLERR = 0x008;
		const short POLLHUP = 0x010;
		const short POLLRDHUP = 0x2000;
		bool held = false;

		try
		{
			socket.DangerousAddRef(ref held);
			PollDescriptor one = new() { Descriptor = (int)socket.DangerousGetHandle(), Events = POLLRDHUP };

			return Poll(ref one, 1, 0) == 1 && (one.Returned & (POLLERR | POLLHUP | POLLRDHUP)) != 0;
		}
		finally
		{
			if (held)
			{
				socket.DangerousRelease();
			}
		}
	}

	[LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int Poll(ref PollDescriptor descriptors, nuint count, int timeout);

	// struct pollfd of poll(2).
	[StructLayout(LayoutKind.Sequential)]
	private struct PollDescriptor
	{
		public int Descriptor;
		public short Events;
		public short Returned;
	}

	[LibraryImport("libc", EntryPoint = "close")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Close(int descriptor);

	[LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Kill(int process, int signal);

	/// <summary>waitid(2), whose siginfo_t is 128 bytes and starts with the signal number.</summary>
	[LibraryImport("libc", EntryPoint = "waitid", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int WaitIdentified(int kind, int id, Span<int> information, int options);

	[LibraryImport("libc", EntryPoint = "waitpid", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int WaitProcess(int process, out int status, int options);

	// prctl(2) is variadic; on Linux x86-64 and Arm64 its arguments are passed like fixed ones.
	[LibraryImport("libc", EntryPoint = "prctl", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int ProcessControl(int option, nuint argument2, nuint argument3, nuint argument4, nuint argument5);

	/// <summary>Gets the effective user id of this process (geteuid(2)).</summary>
	[LibraryImport("libc", EntryPoint = "geteuid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial uint EffectiveUser();

	[LibraryImport("libc", EntryPoint = "getppid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int ParentProcess();

	[LibraryImport("libc", EntryPoint = "sigemptyset")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int EmptySignalSet(nint set);

	[LibraryImport("libc", EntryPoint = "sigfillset")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int FullSignalSet(nint set);

	[LibraryImport("libc", EntryPoint = "posix_spawnattr_init")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int InitializeAttributes(nint attributes);

	[LibraryImport("libc", EntryPoint = "posix_spawnattr_destroy")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int DestroyAttributes(nint attributes);

	[LibraryImport("libc", EntryPoint = "posix_spawnattr_setflags")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int SetFlags(nint attributes, short flags);

	[LibraryImport("libc", EntryPoint = "posix_spawnattr_setsigdefault")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int SetDefaultSignals(nint attributes, nint set);

	[LibraryImport("libc", EntryPoint = "posix_spawnattr_setsigmask")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int SetSignalMask(nint attributes, nint set);

	[LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_init")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int InitializeActions(nint actions);

	[LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_destroy")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int DestroyActions(nint actions);

	[LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_addopen", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int AddOpen(nint actions, int descriptor, string path, int flags, uint mode);

	[LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_adddup2")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int AddDuplicate(nint actions, int descriptor, int target);

	[LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_addclosefrom_np")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int AddCloseFrom(nint actions, int lowest);

	[LibraryImport("libc", EntryPoint = "posix_spawn_file_actions_addchdir_np", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int AddChangeDirectory(nint actions, string path);

	[LibraryImport("libc", EntryPoint = "posix_spawn", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Spawn(out int process, string path, nint actions, nint attributes, ReadOnlySpan<nint> arguments, ReadOnlySpan<nint> environment);
}
