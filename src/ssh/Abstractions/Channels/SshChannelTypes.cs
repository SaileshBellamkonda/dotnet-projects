// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// Channel type names that both sides of a connection use.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshChannelTypes
{
	/// <summary>A session, in which a shell, a command or a subsystem runs.</summary>
	public const string SESSION = "session";
}
