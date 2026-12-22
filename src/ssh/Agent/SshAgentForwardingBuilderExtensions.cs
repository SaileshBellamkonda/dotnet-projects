// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Adds agent forwarding to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 7 and 10.
/// </para>
/// </remarks>
public static class SshAgentForwardingBuilderExtensions
{
	/// <summary>
	/// Adds agent forwarding: a server announces it, answers the requests for it and makes an endpoint for the programs
	/// of the session, and a client serves the agent channels of the sessions that asked for it.
	/// </summary>
	/// <remarks>
	/// Nothing is forwarded by this alone. A server refuses every request unless a forwarding policy allows it to listen
	/// for the protocol <see cref="SshAgentListenerFactory.PROTOCOL_NAME"/>, and a client asks only when the caller does
	/// so for a session.
	/// </remarks>
	/// <param name="scope">The forwarding scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	public static ISshForwardingBuilder AddAgentForwarding(this ISshForwardingBuilder scope, string owner, Action<SshAgentForwardingOptions>? configure = null) => throw new NotImplementedException();
}
