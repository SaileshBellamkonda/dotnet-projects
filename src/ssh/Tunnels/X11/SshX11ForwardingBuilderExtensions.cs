// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// Adds X11 forwarding to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
public static class SshX11ForwardingBuilderExtensions
{
	/// <summary>
	/// Adds X11 forwarding: a server answers <c>x11-req</c> and listens for X programs, and a client serves the
	/// <c>x11</c> channels of the sessions that asked for it.
	/// </summary>
	/// <remarks>
	/// Nothing is forwarded by this alone. A server refuses every request unless a forwarding policy allows it to
	/// listen for the protocol <see cref="SshX11ListenerFactory.PROTOCOL_NAME"/>, and a client asks for a display only
	/// when the caller enables it on a session.
	/// </remarks>
	/// <param name="scope">The forwarding scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	public static ISshForwardingBuilder AddX11Forwarding(this ISshForwardingBuilder scope, string owner, Action<SshX11ForwardingOptions>? configure = null) => throw new NotImplementedException();
}
