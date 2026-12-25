// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The state of one connection of a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshServerConnectionInfo
{
	/// <summary>Gets the identifier of the connection.</summary>
	/// <value>The one of the logs and audit events of the connection. It is not used again.</value>
	public required string ConnectionId { get; init; }

	/// <summary>Gets when the carrier was accepted.</summary>
	/// <value>The time of the server.</value>
	public required DateTimeOffset Started { get; init; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	public EndPoint? RemoteEndPoint { get; init; }

	/// <summary>Gets the user of the connection.</summary>
	/// <value><see langword="null"/> until authentication is complete.</value>
	public SshAuthenticatedUser? User { get; init; }

	/// <summary>Gets the types of the open channels.</summary>
	/// <value>One entry for each channel.</value>
	public IReadOnlyList<string> Channels { get; init; } = [];

	/// <summary>Gets whether the connection is gone and its sessions are held for a resume.</summary>
	/// <value>Disconnecting a held entry ends its programs.</value>
	public bool Held { get; init; }
}
