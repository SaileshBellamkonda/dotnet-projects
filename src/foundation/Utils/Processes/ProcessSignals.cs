// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Utils.Processes;

/// <summary>The signals the .NET process type cannot send.</summary>
internal static partial class ProcessSignals
{
	private const int SIGINT = 2;
	private const int SIGKILL = 9;
	private const uint CTRL_BREAK_EVENT = 1;

	// The value of the handler of an ignored signal.
	private const nint SIG_IGN = 1;

	/// <summary>Asks a process to stop: <c>SIGINT</c> on Unix, Ctrl+Break to its process group on Windows.</summary>
	/// <param name="processId">The process, which on Windows leads its own process group.</param>
	/// <returns><see langword="true"/> when the request was sent; otherwise, <see langword="false"/>.</returns>
	public static bool TryInterrupt(int processId)
		=> OperatingSystem.IsWindows()
			? GenerateConsoleCtrlEvent(CTRL_BREAK_EVENT, (uint)processId)
			: SendSignal(processId, SIGINT) == 0;

	/// <summary>
	/// Where this process ignores <c>SIGINT</c>, gives the signal a handler that does nothing, so that a program it starts
	/// gets the default.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A process started in the background of a script ignores <c>SIGINT</c>. Its programs inherit that, and a shell cannot
	/// trap a signal that was ignored when it started, so no gentle stop would reach them. Starting a program resets a handled
	/// signal to its default, while this process goes on doing nothing on it. The handler stays for the life of the process.
	/// </para>
	/// <para>
	/// .NET leaves an ignored signal ignored, also with a <see cref="PosixSignalRegistration"/>, so it is set directly.
	/// </para>
	/// </remarks>
	[UnsupportedOSPlatform("windows")]
	public static void StopIgnoringInterrupt()
	{
		// struct sigaction starts with the handler on Linux and macOS, and is far smaller than this.
		nint[] action = new nint[64];
		if (ReadSignalAction(SIGINT, 0, action) == 0 && action[0] == SIG_IGN)
		{
			// The handler has to be native code that is safe to run at any moment: getpid is, and it takes no notice of the
			// argument. Managed code must not run inside a signal handler.
			_ = SetSignalHandler(SIGINT, NativeLibrary.GetExport(NativeLibrary.GetMainProgramHandle(), "getpid"));
		}
	}

	/// <summary>Kills one process on Unix.</summary>
	/// <param name="processId">The process.</param>
	[UnsupportedOSPlatform("windows")]
	public static void Kill(int processId) => _ = SendSignal(processId, SIGKILL);

	[LibraryImport("libc", EntryPoint = "kill")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int SendSignal(int processId, int signal);

	[LibraryImport("libc", EntryPoint = "signal")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial nint SetSignalHandler(int signal, nint handler);

	[LibraryImport("libc", EntryPoint = "sigaction")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int ReadSignalAction(int signal, nint newAction, [Out] nint[] oldAction);

	[LibraryImport("kernel32.dll")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroupId);
}
