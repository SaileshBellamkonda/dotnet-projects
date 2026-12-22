// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication;

/// <summary>
/// What the transport of a connection protects.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 sections 4.1, 9.3.4 and 9.4.1; RFC 4252 section 8.
/// </para>
/// </remarks>
[Flags]
public enum SshTransportProtections
{
	/// <summary>Nothing.</summary>
	None = 0,

	/// <summary>The data is encrypted.</summary>
	Confidentiality = 1,

	/// <summary>A change to the data is detected.</summary>
	Integrity = 2,

	/// <summary>
	/// The server proved that it holds a host key the client accepted: the host key verifier trusted the key, or the
	/// caller's policy for unknown keys accepted it. Only the client's side of a connection has it.
	/// </summary>
	ServerAuthentication = 4,
}
