// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.WinNative.Enums;

namespace GoldBull.WinNative;

/// <summary>
/// Provides P/Invoke declarations for Windows Native API functions from NTDLL.DLL.
/// This partial class contains low-level kernel functions that bypass the Win32 API layer for direct system access.
/// </summary>
/// <remarks>
/// <para>
/// NTDLL.DLL contains the Windows Native API, which provides direct access to the Windows NT kernel.
/// These functions are lower-level than Win32 APIs and offer more direct control over system operations:
/// <list type="bullet">
///   <item>System information queries and modifications</item>
///   <item>Memory management operations</item>
///   <item>Process and thread manipulation</item>
///   <item>File system operations</item>
///   <item>Registry access</item>
/// </list>
/// </para>
/// <para>
/// <strong>WARNING:</strong> These APIs are largely undocumented by Microsoft and are subject to change
/// between Windows versions. They should only be used when Win32 APIs are insufficient and extreme
/// caution must be exercised. Incorrect usage can cause system instability or crashes.
/// </para>
/// <para>
/// All functions return <see cref="NtStatus"/> values rather than Win32 error codes, providing
/// more detailed status information about the operation results.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Query system basic information
/// var status = NtQuerySystemInformation(
///     SystemInformationClass.SystemBasicInformation,
///     buffer,
///     bufferSize,
///     out var returnLength);
///
/// if (status == NtStatus.Success)
/// {
///     // Process the retrieved information
/// }
/// </code>
/// </example>
/// <seealso cref="NtStatus"/>
/// <seealso cref="SystemInformationClass"/>
/// <seealso href="https://docs.microsoft.com/en-us/windows-hardware/drivers/kernel/">Windows Kernel-Mode Driver Architecture</seealso>
/// <seealso href="https://www.geoffchappell.com/studies/windows/km/ntoskrnl/api/">Native API Documentation</seealso>
public static partial class NativeMethods
{
	// Constants
	private const string NTDLL = "ntdll.dll";

	/// <summary>
	/// The NtSetSystemInformation function sets system information or changes system-wide parameters.
	/// This is an undocumented Windows Native API. Use with caution.
	/// </summary>
	/// <param name="systemInformationClass">The type of system information to set.</param>
	/// <param name="systemInformation">The buffer that contains the information to set. An <see cref="int"/> array converts implicitly.</param>
	/// <param name="systemInformationLength">
	/// The length of <paramref name="systemInformation"/> in bytes, not in elements. It must not exceed the size of the buffer, which is passed to the function as it is.
	/// </param>
	/// <returns>An NtStatus value indicating the result of the operation.</returns>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(NTDLL, EntryPoint = "NtSetSystemInformation")]
	public static partial NtStatus NtSetSystemInformation(
		SystemInformationClass systemInformationClass,
		ReadOnlySpan<int> systemInformation,
		uint systemInformationLength
	);
}
