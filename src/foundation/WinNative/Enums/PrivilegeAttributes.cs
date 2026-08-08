// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative.Enums;

/// <summary>
/// Specifies attributes that define the state and behavior of Windows security privileges.
/// </summary>
/// <remarks>
/// <para>
/// This enumeration provides flags for privilege management in Windows security contexts, enabling control over privilege activation, auditing, and removal.
/// Used with Windows API functions such as AdjustTokenPrivileges. Flags can be combined using bitwise operations.
/// </para>
/// <para>
/// Stored as <see langword="uint"/> for compatibility with native Windows structures, matching the <see href="https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-luid_and_attributes">LUID_AND_ATTRIBUTES</see> structure.
/// </para>
/// </remarks>
[Flags]
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Enum is a direct mapping of Win32 API flags, zero value is not required or meaningful.")]
[SuppressMessage("Design", "CA1028:Enum Storage should be Int32", Justification = "Underlying type must match Win32 API definition for correct interop.")]
public enum PrivilegeAttributes : uint
{
	/// <summary>The privilege is disabled and not available for use.</summary>
	Disabled = 0x00000000,

	/// <summary>The privilege is enabled by default for the security context.</summary>
	EnabledByDefault = 0x00000001,

	/// <summary>The privilege is currently enabled and available for use.</summary>
	Enabled = 1 << 1,

	/// <summary>The privilege has been removed from the security context.</summary>
	Removed = 1 << 2,

	/// <summary>The privilege was used for access in the current operation.</summary>
	UsedForAccess = ((uint)1) << 31
}
