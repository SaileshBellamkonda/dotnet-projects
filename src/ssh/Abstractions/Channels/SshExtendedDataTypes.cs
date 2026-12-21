// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// Data type codes of extended channel data.
/// </summary>
/// <remarks>
/// <para>
/// Codes from 0xFE000000 up are for private use.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshExtendedDataTypes
{
	/// <summary>Standard error.</summary>
	public const uint STANDARD_ERROR = 1;
}
