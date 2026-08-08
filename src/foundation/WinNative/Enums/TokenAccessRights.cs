// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.WinNative.Enums;

/// <summary>
/// Specifies access rights for Windows security tokens.
/// </summary>
/// <remarks>
/// <para>
/// Defines access rights for Windows security tokens used in authentication and authorization.
/// </para>
/// <para>
/// Always request the minimal set of rights required to reduce attack surface. Improper use can result in privilege escalation vulnerabilities.
/// </para>
/// </remarks>
/// <seealso href="https://docs.microsoft.com/en-us/windows/win32/api/winnt/ne-winnt-token_access_mask">Microsoft Docs: TOKEN_ACCESS_MASK</seealso>
[Flags]
[SuppressMessage("Design", "CA1028:Enum Storage should be Int32", Justification = "Enum must match Windows API signature for interop; storage type is intentional for P/Invoke compatibility.")]
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Windows token access rights do not define a zero value; this matches native API.")]
[SuppressMessage("Usage", "CA2217:Do not mark enums with FlagsAttribute", Justification = "FlagsAttribute is required for bitwise operations on access rights; matches Windows API usage.")]
[SuppressMessage("Roslynator", "RCS1135:Declare enum member with zero value (when enum has FlagsAttribute)", Justification = "No zero value is defined in the Windows API for token access rights; this is intentional for interop.")]
public enum TokenAccessRights : uint
{
	/// <summary>Right to assign the token as a primary token to a process.</summary>
	AssignPrimary       = 0x00000001,

	/// <summary>Right to duplicate the token.</summary>
	Duplicate           = 1 << 1,

	/// <summary>Right to impersonate using the token.</summary>
	Impersonate         = 1 << 2,

	/// <summary>Right to query information about the token.</summary>
	Query               = 1 << 3,

	/// <summary>Right to query the source of the token.</summary>
	QuerySource         = 1 << 4,

	/// <summary>Right to adjust privileges in the token.</summary>
	AdjustPrivileges    = 1 << 5,

	/// <summary>Right to adjust groups in the token.</summary>
	AdjustGroups        = 1 << 6,

	/// <summary>Right to adjust default security attributes in the token.</summary>
	AdjustDefault       = 1 << 7,

	/// <summary>Right to adjust the session ID in the token.</summary>
	AdjustSessionId     = 1 << 8,

	/// <summary>Execute access to the token.</summary>
	Execute             = 1 << 17,

	/// <summary>Read access to the token (combines Query and Execute).</summary>
	Read                = Query | Execute,

	/// <summary>Write access to the token (allows adjustment of privileges, groups, and defaults).</summary>
	Write               = AdjustPrivileges | AdjustGroups | AdjustDefault | Execute,

#pragma warning disable RCS1157 // Composite enum value contains undefined flag
	/// <summary>Full access rights to the token (use with caution).</summary>
	AllAccess           = 0x000f01ff,
#pragma warning restore RCS1157 // Composite enum value contains undefined flag
}
