// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>
/// What a client of the broker asks a connection to. It holds no secret.
/// </summary>
/// <remarks>
/// <para>
/// Connections are shared only between targets that are equal in every member.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshBrokerTarget
{
	/// <summary>Gets the host name.</summary>
	/// <value>As the known hosts name it.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port.</summary>
	/// <value>22 by default.</value>
	public int Port { get; init; } = 22;

	/// <summary>Gets the user name.</summary>
	/// <value>The account on the server.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the name of the credentials to authenticate with.</summary>
	/// <value>What the resolver knows them as; empty for its default.</value>
	public string CredentialProfile { get; init; } = string.Empty;

	/// <summary>Gets the name of the host key policy.</summary>
	/// <value>What the resolver knows it as; empty for its default.</value>
	public string HostKeyPolicy { get; init; } = string.Empty;

	/// <summary>Gets whether the connection will carry agent, X11 or remote forwarding.</summary>
	/// <value><see langword="true"/> gives the target a connection of the client's own.</value>
	public bool Forwarding { get; init; }
}
