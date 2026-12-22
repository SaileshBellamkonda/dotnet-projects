// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// What one side of a connection does with the channels and requests of its peer.
/// </summary>
/// <remarks>
/// <para>
/// The connection reads the settings when it starts. A registered handler or subsystem is shared and can be called for
/// many channels at once.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 4 to 6; RFC 8308 section 3.4.
/// </para>
/// </remarks>
public sealed class SshConnectionOptions
{
	/// <summary>Gets or sets the bounds on what the peer can use up.</summary>
	/// <value>The channel, request and buffer limits apply here; the defaults of <see cref="SshLimits"/> by default.</value>
	public SshLimits Limits { get; set; } = new();

	/// <summary>Gets or sets the clock of the time limits.</summary>
	/// <value>
	/// <see cref="TimeProvider.System"/> by default. It measures <see cref="SshLimits.ConnectionIdleTimeout"/>,
	/// <see cref="SshLimits.ChannelIdleTimeout"/> and <see cref="SshLimits.ForwardingConnectTimeout"/>. The key exchange
	/// limits run on the transport's clock.
	/// </value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets or sets the name of the user the transport was authenticated for.</summary>
	/// <value>
	/// Set by whoever ran authentication: a server to the user it accepted, a client to the user it logged in as.
	/// <see langword="null"/>, the default, when none is given.
	/// </value>
	public string? UserName { get; set; }

	/// <summary>Gets or sets the handlers of the channels the peer opens.</summary>
	/// <value>One per channel type; an open of any other type is refused. Empty by default.</value>
	public IReadOnlyList<ISshChannelHandler> ChannelHandlers { get; set; } = [];

	/// <summary>Gets or sets the handlers of the channel requests of the peer.</summary>
	/// <value>One per channel type and request name; any other request fails. Empty by default.</value>
	public IReadOnlyList<ISshChannelRequestHandler> ChannelRequestHandlers { get; set; } = [];

	/// <summary>Gets or sets the handlers of the global requests of the peer.</summary>
	/// <value>One per request name; any other request fails. Empty by default.</value>
	public IReadOnlyList<ISshGlobalRequestHandler> GlobalRequestHandlers { get; set; } = [];

	/// <summary>Gets or sets the subsystems a peer can start on a session channel.</summary>
	/// <value>One per name; a request for any other name fails. Empty by default.</value>
	public IReadOnlyList<ISshSubsystem> Subsystems { get; set; } = [];

	/// <summary>Gets or sets the elevation a server reports after authentication to a client that asked for it.</summary>
	/// <value>
	/// Whether elevation was performed; <see langword="null"/>, the default, for a server that does not support
	/// elevation, which then sends no report.
	/// </value>
	public bool? ElevationPerformed { get; set; }
}
