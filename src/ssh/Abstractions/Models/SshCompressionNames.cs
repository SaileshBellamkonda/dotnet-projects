// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// Names of the compression methods the libraries offer by default.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 6.2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshCompressionNames
{
	/// <summary>No compression.</summary>
	public const string NONE = "none";
}
