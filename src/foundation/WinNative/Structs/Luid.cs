// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative.Structs;

/// <summary>
/// Represents a Locally Unique Identifier (LUID) used by Windows for privilege identification.
/// </summary>
/// <remarks>
/// LUIDs are 64-bit values unique only on the local system. Not globally unique across systems.
/// </remarks>
/// <seealso cref="LuidAndAttributes"/>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-luid">LUID structure (winnt.h)</seealso>
[StructLayout(LayoutKind.Sequential)]
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "Struct is used for interop and equality is not required.")]
public struct Luid
{
	/// <summary>Gets or sets the low-order 32 bits of the LUID.</summary>
	/// <value>The lower 32 bits of the 64-bit identifier.</value>
	public uint LowPart;

	/// <summary>Gets or sets the high-order 32 bits of the LUID.</summary>
	/// <value>The upper 32 bits of the 64-bit identifier.</value>
	public int HighPart;
}
