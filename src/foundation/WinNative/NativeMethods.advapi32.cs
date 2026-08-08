// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.WinNative.Structs;

namespace GoldBull.WinNative;

/// <summary>
/// Provides P/Invoke declarations for Windows ADVAPI32.DLL functions related to security, privileges, and access control.
/// This partial class contains security-related Windows API functions for token management and privilege operations.
/// </summary>
/// <remarks>
/// <para>
/// ADVAPI32.DLL contains advanced Windows API functions primarily focused on:
/// <list type="bullet">
///   <item>Security and access control</item>
///   <item>User account management</item>
///   <item>Registry operations</item>
///   <item>Service control</item>
///   <item>Event logging</item>
/// </list>
/// </para>
/// <para>
/// All methods in this class use <see cref="LibraryImportAttribute"/> for modern P/Invoke declarations
/// with improved performance and source generation support. The <see cref="DefaultDllImportSearchPathsAttribute"/>
/// restricts the library search to the system directory.
/// </para>
/// <para>
/// Functions declared here require appropriate privileges and may fail with access denied errors
/// if the calling process lacks sufficient permissions.
/// </para>
/// </remarks>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/api/winbase/">Windows Base API</seealso>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/secauthz/access-control">Access Control</seealso>
public static partial class NativeMethods
{
	// Constants
	private const string ADVAPI32 = "advapi32.dll";

	/// <summary>
	/// The AdjustTokenPrivileges function enables or disables privileges in the specified access token.
	/// </summary>
	/// <param name="tokenHandle">A handle to the access token that contains the privileges to be modified.</param>
	/// <param name="disableAllPrivileges">Specifies whether all privileges are to be disabled.</param>
	/// <param name="newState">Pointer to a TOKEN_PRIVILEGES structure that specifies an array of privileges and their attributes.</param>
	/// <param name="bufferLength">Specifies the size, in bytes, of the buffer pointed to by PreviousState.</param>
	/// <param name="previousState">Pointer to a buffer that receives a TOKEN_PRIVILEGES structure containing the previous state of the token privileges.</param>
	/// <param name="returnLength">Pointer to a variable that receives the required size, in bytes, of the PreviousState buffer.</param>
	/// <returns>Returns TRUE if successful; otherwise FALSE. Call GetLastError for extended error information.</returns>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(ADVAPI32, SetLastError = true, EntryPoint = "AdjustTokenPrivileges")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool AdjustTokenPrivileges(
		nint tokenHandle,
		[MarshalAs(UnmanagedType.Bool)] bool disableAllPrivileges,
		nint newState,
		uint bufferLength,
		nint previousState,
		out uint returnLength
	);

	/// <summary>
	/// The LookupPrivilegeValueW function retrieves the locally unique identifier (LUID) used on a specified system to locally represent the specified privilege name.
	/// </summary>
	/// <param name="lpSystemName">Specifies the name of the system on which the privilege name is to be looked up. If null, the local system is used.</param>
	/// <param name="lpName">Specifies the name of the privilege, as a null-terminated Unicode string.</param>
	/// <param name="lpLuid">Receives the LUID representing the privilege.</param>
	/// <returns>Returns TRUE if successful; otherwise FALSE. Call GetLastError for extended error information.</returns>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(ADVAPI32, SetLastError = true, EntryPoint = "LookupPrivilegeValueW")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LookupPrivilegeValueW(
		[Optional, MarshalAs(UnmanagedType.LPWStr)] string? lpSystemName,
		[MarshalAs(UnmanagedType.LPWStr)] string lpName,
		out Luid lpLuid);

	/// <summary>
	/// The LookupPrivilegeNameW function retrieves the name that corresponds to the privilege represented on a system by a specified locally unique identifier (LUID).
	/// </summary>
	/// <param name="lpSystemName">Specifies the name of the system on which the privilege name is to be retrieved. If null, the local system is used.</param>
	/// <param name="lpLuid">Pointer to the LUID by which the privilege is known on the target system.</param>
	/// <param name="lpName">The buffer, supplied by the caller, that receives the privilege name as a null-terminated string. Pass an empty buffer to ask for the size.</param>
	/// <param name="cchName">
	/// On input, the size, in characters, of <paramref name="lpName"/>; it must not exceed the length of the buffer, because the function writes that many characters. On
	/// output, the length of the name without the terminating null character after success, or the size that is needed, including the terminating null character, when the
	/// buffer is too small.
	/// </param>
	/// <returns>Returns TRUE if successful; otherwise FALSE. Call GetLastError for extended error information.</returns>
	/// <remarks>
	/// <para>
	/// Call the function twice. The first call, with an empty buffer and a size of zero, fails with <c>ERROR_INSUFFICIENT_BUFFER</c> and returns the needed size in
	/// <paramref name="cchName"/>. The second call passes a buffer of that size.
	/// </para>
	/// </remarks>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(ADVAPI32, SetLastError = true, EntryPoint = "LookupPrivilegeNameW", StringMarshalling = StringMarshalling.Utf16)]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool LookupPrivilegeNameW(
		[Optional, MarshalAs(UnmanagedType.LPWStr)] string? lpSystemName,
		in Luid lpLuid,
		Span<char> lpName,
		ref uint cchName
	);

	/// <summary>
	/// Opens the access token associated with a process.
	/// </summary>
	/// <param name="processHandle">Handle to the process whose access token is opened.</param>
	/// <param name="desiredAccess">Specifies the requested access rights for the token.</param>
	/// <param name="tokenHandle">Receives the handle to the process's access token.</param>
	/// <returns>Returns TRUE if successful; otherwise FALSE. Call GetLastError for extended error information.</returns>
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	[LibraryImport(ADVAPI32, SetLastError = true, EntryPoint = "OpenProcessToken")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool OpenProcessToken(
		nint processHandle,
		uint desiredAccess,
		out nint tokenHandle
	);
}
