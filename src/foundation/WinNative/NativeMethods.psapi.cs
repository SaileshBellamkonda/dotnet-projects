// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative;

/// <summary>
/// Provides P/Invoke declarations for Windows Process Status API (PSAPI.DLL) functions.
/// This partial class contains functions for querying and managing process and system information.
/// </summary>
/// <remarks>
/// <para>
/// PSAPI.DLL provides the Process Status API, which includes functions for:
/// <list type="bullet">
///   <item>Enumerating processes and modules</item>
///   <item>Retrieving process memory information</item>
///   <item>Managing working sets</item>
///   <item>Querying performance counters</item>
///   <item>Obtaining device driver information</item>
/// </list>
/// </para>
/// <para>
/// These APIs are useful for system monitoring, performance analysis, and memory management
/// applications. Many of these functions require appropriate process access rights to succeed.
/// </para>
/// <para>
/// Starting with Windows Vista, many PSAPI functions were moved to KERNEL32.DLL but are still
/// available through PSAPI.DLL for compatibility.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Empty working set of current process
/// IntPtr currentProcess = Process.GetCurrentProcess().Handle;
/// bool success = EmptyWorkingSet(currentProcess);
/// if (success)
/// {
///     Console.WriteLine(&quot;Working set emptied successfully&quot;);
/// }
/// </code>
/// </example>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/api/psapi/">Process Status API</seealso>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/psapi/process-status-helper">Process Status Helper</seealso>
public static partial class NativeMethods
{
	// Constants
	private const string PSAPI = "psapi.dll";

	/// <summary>
	/// Removes as many pages as possible from the working set of the specified process.
	/// </summary>
	/// <param name="hProcess">A handle to the process whose working set is to be emptied. The handle must have PROCESS_QUERY_INFORMATION access.</param>
	/// <returns>Returns TRUE if successful; otherwise FALSE. Call GetLastError for extended error information.</returns>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(PSAPI, SetLastError = true, EntryPoint = "EmptyWorkingSet")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool EmptyWorkingSet(nint hProcess);

}
