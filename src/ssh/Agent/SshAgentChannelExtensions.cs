// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Agent forwarding of a session channel.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 7.1, 7.2 and 7.3.
/// </para>
/// </remarks>
public static class SshAgentChannelExtensions
{
	/// <summary>
	/// Asks the server to forward the agent to the programs of this session, before the shell or command of the session
	/// is started.
	/// </summary>
	/// <remarks>
	/// The standard names are used when the server announced them, and the names with <c>@openssh.com</c> otherwise. The
	/// client accepts agent channels, several at a time, while a session that asked is open.
	/// </remarks>
	/// <param name="session">A session channel of a client that has agent forwarding added.</param>
	/// <param name="agent">What reaches the agent that is forwarded.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the server refuses.</returns>
	public static ValueTask<bool> RequestAgentForwardingAsync(this ISshChannel session, ISshAgentConnector agent, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Gets where programs of a session reach the forwarded agent, on a server.</summary>
	/// <param name="session">A session channel of a server that has agent forwarding added.</param>
	/// <returns>
	/// The address to give a program as <c>SSH_AUTH_SOCK</c>, or <see langword="null"/> when the session has no forwarded
	/// agent.
	/// </returns>
	public static string? GetAgentAddress(this ISshChannel session) => throw new NotImplementedException();
}
