// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>How large the messages of a service of operating system accounts may be.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
public static class SshAccountServiceLimits
{
	/// <summary>The most bytes of one request.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const int MAXIMUM_REQUEST = 384 * 1024;

	/// <summary>The most bytes of one reply.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
	public const int MAXIMUM_REPLY = 1280 * 1024;
}
