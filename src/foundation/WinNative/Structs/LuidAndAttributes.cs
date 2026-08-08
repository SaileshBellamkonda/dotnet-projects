// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.WinNative.Enums;

namespace GoldBull.WinNative.Structs;

/// <summary>
/// Represents a Windows privilege with its LUID and associated attributes.
/// </summary>
/// <remarks>
/// Combines a <see cref="Structs.Luid"/> for privilege identification with <see cref="PrivilegeAttributes"/> to define the privilege state.
/// </remarks>
/// <seealso cref="Structs.Luid"/>
/// <seealso cref="PrivilegeAttributes"/>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-luid_and_attributes">LUID_AND_ATTRIBUTES structure (winnt.h)</seealso>
[StructLayout(LayoutKind.Sequential)]
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "Struct is used for interop and equality is not required.")]
public struct LuidAndAttributes
{
	/// <summary>Gets or sets the privilege identifier.</summary>
	/// <value>A <see cref="Structs.Luid"/> representing the privilege.</value>
	/// <seealso cref="Structs.Luid"/>
	public Luid Luid;

	/// <summary>Gets or sets the privilege attributes (enabled, disabled, removed, etc.).</summary>
	/// <value>A <see cref="PrivilegeAttributes"/> value representing the privilege state.</value>
	/// <seealso cref="PrivilegeAttributes"/>
	public PrivilegeAttributes Attributes;
}
