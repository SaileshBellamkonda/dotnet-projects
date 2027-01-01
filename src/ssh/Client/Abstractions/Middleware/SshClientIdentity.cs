// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>
/// Which server a client goes to, and as whom. It holds no credential.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshClientIdentity
{
	/// <summary>Gets the name or address of the server.</summary>
	/// <value>The name the host key is checked for.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port of the server.</summary>
	/// <value>The port.</value>
	public required int Port { get; init; }

	/// <summary>Gets the user that authenticates.</summary>
	/// <value>The user name.</value>
	public required string UserName { get; init; }
}
