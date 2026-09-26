// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.MemoryCleaner;

/// <summary>
/// Command-line utility for freeing system memory by clearing memory pools on Windows systems.
/// </summary>
/// <remarks>
/// Performs low-level memory operations including emptying working sets, flushing modified pages, and purging standby lists. Requires administrator privileges for best results.
/// </remarks>
/// <seealso cref="WinNativeMethods"/>
/// <seealso cref="SystemMemoryListCommand"/>
internal static class MemoryCleaner
{
	/// <summary>
	/// The main entry point for the memory cleaner application.
	/// Performs a series of memory cleanup operations to free system RAM using Windows native APIs.
	/// </summary>
	/// <param name="_">Command line arguments (not used).</param>
	/// <returns>
	/// 0 when each of the three system calls reports <see cref="NtStatus.Success"/>, otherwise 1. Status messages are written to the
	/// console.
	/// </returns>
	/// <remarks>
	/// <para>
	/// <b>Sequence of operations:</b>
	/// <list type="number">
	///   <item>Empties working sets for all <see cref="Process"/> instances.</item>
	///   <item>Clears system working set memory using <see cref="WinNativeMethods.NtSetSystemInformation"/>.</item>
	///   <item>Flushes modified page list to disk.</item>
	///   <item>Purges standby list to reclaim cached pages.</item>
	/// </list>
	/// </para>
	/// <para>
	/// <b>Notes:</b> Some system processes may not allow working set operations due to security restrictions. Run as administrator for best results.
	/// No failure is thrown: a process that refuses is skipped and does not change the exit code. The status of each system call is
	/// printed, and a call that does not succeed makes the exit code 1; the calls that follow it still run.
	/// </para>
	/// </remarks>
	/// <example>
	/// <code>
	/// // Example usage:
	/// MemoryCleaner.exe
	/// </code>
	/// </example>
	/// <seealso cref="Process.GetProcesses()"/>
	/// <seealso cref="WinNativeMethods.EmptyWorkingSet(IntPtr)"/>
	/// <seealso cref="WinNativeMethods.NtSetSystemInformation"/>
	[SuppressMessage("Globalization", "CA1303:Do not pass literals as localized parameters",
		Justification = "A console tool for one operator: its messages are English and are not localized.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A process that refuses to have its working set emptied is skipped, whatever the reason; the tool goes on with the next one.")]
	private static int Main(string[] _)
	{
		Console.WriteLine("Freeing RAM...");

		// Empty Working Sets for all processes - this forces pages from physical memory back to disk
		foreach (Process proc in Process.GetProcesses())
		{
			using (proc)
			{
				try
				{
					WinNativeMethods.EmptyWorkingSet(proc.Handle);
				}
				catch { /* Some system processes may not allow this operation due to security restrictions */ }
			}
		}
		Console.WriteLine("All process working sets emptied.");

		// Empty System Working Set - clears system-level working set memory
		int[] cmds = [(int)SystemMemoryListCommand.MemoryEmptyWorkingSets];
		NtStatus status = WinNativeMethods.NtSetSystemInformation(SystemInformationClass.SystemMemoryListInformation, cmds, (uint)(cmds.Length * sizeof(int)));
		Console.WriteLine("System working set emptied. Status: " + status);
		bool succeeded = status == NtStatus.Success;

		// Empty Modified Page List - flushes dirty pages that are waiting to be written to disk
		cmds = [(int)SystemMemoryListCommand.MemoryFlushModifiedList];
		status = WinNativeMethods.NtSetSystemInformation(SystemInformationClass.SystemMemoryListInformation, cmds, (uint)(cmds.Length * sizeof(int)));
		Console.WriteLine("Modified page list emptied. Status: " + status);
		succeeded &= status == NtStatus.Success;

		// Empty Standby List - clears cached pages that can be reclaimed immediately
		cmds = [(int)SystemMemoryListCommand.MemoryPurgeStandbyList];
		status = WinNativeMethods.NtSetSystemInformation(SystemInformationClass.SystemMemoryListInformation, cmds, (uint)(cmds.Length * sizeof(int)));
		Console.WriteLine("Standby list emptied. Status: " + status);
		succeeded &= status == NtStatus.Success;

		Console.WriteLine("Done.");
		return succeeded ? 0 : 1;
	}
}
