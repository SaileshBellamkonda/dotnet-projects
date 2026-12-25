// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The settings of agent forwarding.
/// </summary>
/// <remarks>
/// <para>
/// A client and a server of one name each have their own, set in the delegate of their own verb. Settings bound under
/// the name of the builder alone reach neither.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 7 and 10.
/// </para>
/// </remarks>
public sealed class SshAgentForwardingOptions
{
	/// <summary>Gets or sets the directory in which a server makes the endpoints of forwarded agents.</summary>
	/// <value><see langword="null"/>, the default, for the temporary directory. A server on Windows does not use it.</value>
	public string? Directory { get; set; }

	/// <summary>
	/// Gets or sets a value that indicates whether a client passes every request of the server to its agent.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default: only listing, signing, <c>query</c> and removing reach the agent, and every
	/// other request is answered with failure.
	/// </value>
	public bool PassAllRequests { get; set; }

	/// <summary>Gets or sets how many agent channels are served at once.</summary>
	/// <value>
	/// 32 by default: for each forwarding session on a server, and for each connection on a client.
	/// </value>
	public int MaximumChannels { get; set; } = 32;
}
