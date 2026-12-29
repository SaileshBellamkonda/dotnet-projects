// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// What a peer asks a forwarding policy to permit.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 7.
/// </para>
/// </remarks>
public enum SshForwardingOperation
{
	/// <summary>Connecting to a target.</summary>
	Connect,

	/// <summary>Listening on a place.</summary>
	Listen,
}
