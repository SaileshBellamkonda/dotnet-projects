// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The side of a connection a builder sets up, which decides who takes a handler or a subsystem registered on it.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshBuilderRole
{
	/// <summary>Both the client and the server of the name, as <c>AddSsh</c> sets up.</summary>
	Shared = 0,

	/// <summary>The client of the name only.</summary>
	Client = 1,

	/// <summary>The server of the name only.</summary>
	Server = 2,
}
