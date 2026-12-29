// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>The calls of the C library that the Linux handler makes.</summary>
/// <remarks>
/// <para>
/// Nothing here forks managed code: a program is started with <c>posix_spawn</c>. The constants and structures are those
/// of the Linux interface, the same on x86-64 and Arm64, not chosen here. The calls are those of the manual pages
/// open(2), fcntl(2), pipe(2), eventfd(2), poll(2), ptsname(3), grantpt(3), unlockpt(3), termios(3), ioctl_tty(2),
/// kill(2), waitid(2), waitpid(2), sigsetops(3) and posix_spawn(3).
/// </para>
/// <para>
/// The values are those of the headers asm-generic/fcntl.h (open flags, F_SETFL), linux/fcntl.h (F_DUPFD_CLOEXEC),
/// asm-generic/errno-base.h (errno), asm-generic/poll.h, asm-generic/signal.h, asm-generic/ioctls.h (TIOCSWINSZ),
/// asm-generic/termios.h (the window size), linux/wait.h (P_PID, WEXITED, WNOWAIT) and spawn.h (the spawn flags).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static partial class SshLinuxNative
{
	public const int O_RDONLY = 0;
	public const int O_RDWR = 0x2;
	public const int O_NOCTTY = 0x100;
	public const int O_NONBLOCK = 0x800;
	public const int O_CLOEXEC = 0x80000;
	public const int F_SETFL = 4;
	public const int F_DUPFD_CLOEXEC = 1030;
	public const int EINTR = 4;
	public const int EAGAIN = 11;
	public const short POLLIN = 0x1;
	public const short POLLOUT = 0x4;
	public const int SIGHUP = 1;
	public const int SIGINT = 2;
	public const int SIGKILL = 9;
	public const int SIGCONT = 18;
	public const nuint TIOCSWINSZ = 0x5414;
	public const int P_PID = 1;
	public const int WEXITED = 4;
	public const int WNOWAIT = 0x01000000;
	public const short POSIX_SPAWN_SETSIGDEF = 0x04;
	public const short POSIX_SPAWN_SETSIGMASK = 0x08;
	public const short POSIX_SPAWN_SETSID = 0x80;

	[StructLayout(LayoutKind.Sequential)]
	public struct PollDescriptor
	{
		public int Descriptor;
		public short Events;
		public short Returned;
	}

	[StructLayout(LayoutKind.Sequential)]
	public struct WindowSize
	{
		public ushort Rows;
		public ushort Columns;
		public ushort PixelWidth;
		public ushort PixelHeight;
	}

	// geteuid(2).
	[LibraryImport("libc", EntryPoint = "geteuid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial uint EffectiveUser();

	[LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Open(string path, int flags);

	[LibraryImport("libc", EntryPoint = "close")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Close(int descriptor);

	[LibraryImport("libc", EntryPoint = "fcntl", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Control(int descriptor, int command, int argument);

	[LibraryImport("libc", EntryPoint = "pipe2", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Pipe(Span<int> ends, int flags);

	[LibraryImport("libc", EntryPoint = "eventfd", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int EventDescriptor(uint initial, int flags);

	[LibraryImport("libc", EntryPoint = "poll", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Poll(Span<PollDescriptor> descriptors, nuint count, int milliseconds);

	[LibraryImport("libc", EntryPoint = "read", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial nint Read(SafeFileHandle descriptor, Span<byte> buffer, nint count);

	[LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial nint Write(SafeFileHandle descriptor, ReadOnlySpan<byte> buffer, nint count);

	[LibraryImport("libc", EntryPoint = "grantpt", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int GrantTerminal(int master);

	[LibraryImport("libc", EntryPoint = "unlockpt", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int UnlockTerminal(int master);

	[LibraryImport("libc", EntryPoint = "ptsname_r")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int TerminalName(int master, Span<byte> name, nint length);

	[LibraryImport("libc", EntryPoint = "tcgetattr", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int GetAttributes(SafeFileHandle descriptor, Span<byte> attributes);

	[LibraryImport("libc", EntryPoint = "tcsetattr", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int SetAttributes(SafeFileHandle descriptor, int when, ReadOnlySpan<byte> attributes);

	[LibraryImport("libc", EntryPoint = "tcgetpgrp", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int ForegroundGroup(SafeFileHandle descriptor);

	[LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int SetWindowSize(SafeFileHandle descriptor, nuint request, in WindowSize size);

	[LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int Kill(int process, int signal);

	[LibraryImport("libc", EntryPoint = "waitid", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int WaitId(int kind, int id, Span<byte> information, int options);

	[LibraryImport("libc", EntryPoint = "waitpid", SetLastError = true)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	public static partial int WaitProcess(int process, out int status, int options);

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
