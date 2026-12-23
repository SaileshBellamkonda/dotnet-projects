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
	/// client accepts agent channels, several at a time, while a session that asked is open. An agent channel belongs to
	/// the connection, not to a session, so every session of a connection that forwards an agent at the same time has to
	/// hand in the same <paramref name="agent"/>.
	/// </remarks>
	/// <param name="session">A session channel of a client that has agent forwarding added.</param>
	/// <param name="agent">What reaches the agent that is forwarded.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the server refuses.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> or <paramref name="agent"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when another open session of the connection forwards another agent.</exception>
	public static async ValueTask<bool> RequestAgentForwardingAsync(this ISshChannel session, ISshAgentConnector agent, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(agent);

		bool standard = session.Connection.PeerExtensions.TryGetValue(SshAgentForwardingNames.EXTENSION, out ReadOnlyMemory<byte> version)
			&& version.Span.SequenceEqual(SshAgentForwardingNames.Version);
		SshAgentClientForwarding forwarding = SshAgentClientForwarding.Of(session.Connection);

		// Recorded before the request goes out: the server may open a channel as soon as it has said yes.
		SshAgentClientForwarding.Asked asked = forwarding.Add(
			session,
			standard ? SshAgentForwardingNames.CHANNEL : SshAgentForwardingNames.VENDOR_CHANNEL,
			agent);
		bool accepted = false;

		try
		{
			SshRequest request = new(standard ? SshAgentForwardingNames.REQUEST : SshAgentForwardingNames.VENDOR_REQUEST, default, WantReply: true);
			accepted = await session.SendRequestAsync(request, cancellationToken).ConfigureAwait(false);

			return accepted;
		}
		finally
		{
			if (!accepted)
			{
				forwarding.Remove(asked);
			}
		}
	}

	/// <summary>Gets where programs of a session reach the forwarded agent, on a server.</summary>
	/// <param name="session">A session channel of a server that has agent forwarding added.</param>
	/// <returns>
	/// The path of the socket or the name of the pipe, which the server already gives the programs of the session as
	/// <c>SSH_AUTH_SOCK</c>, or <see langword="null"/> when the session has no forwarded agent.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="session"/> is <see langword="null"/>.</exception>
	public static string? GetAgentAddress(this ISshChannel session)
	{
		ArgumentNullException.ThrowIfNull(session);

		return SshAgentServerSession.AddressOf(session);
	}
}
