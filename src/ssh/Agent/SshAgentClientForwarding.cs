// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Which sessions of a client's connection asked for the agent, and which agent they were given.
/// </summary>
/// <remarks>
/// <para>
/// A server's agent channel belongs to a connection and not to one of its sessions, so whatever one session forwards is
/// reachable from all of them. A connection therefore forwards one agent at a time.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 7.2 and 7.3.
/// </para>
/// </remarks>
internal sealed class SshAgentClientForwarding
{
	// The key is the task that completes when the connection closes: the connection a caller holds and the one a handler
	// is given can be two objects, and both have that task.
	private static readonly ConditionalWeakTable<Task, SshAgentClientForwarding> Connections = [];

	private readonly Lock _gate = new();
	private readonly List<Asked> _asked = [];
	private int _channels;

	public static SshAgentClientForwarding Of(ISshConnection connection) =>
		Connections.GetValue(connection.Closed, static _ => new SshAgentClientForwarding());

	public static SshAgentClientForwarding? Find(ISshConnection connection) =>
		Connections.TryGetValue(connection.Closed, out SshAgentClientForwarding? forwarding) ? forwarding : null;

	/// <summary>Records a session that asks for the agent.</summary>
	/// <exception cref="InvalidOperationException">Thrown when another open session forwards another agent.</exception>
	public Asked Add(ISshChannel session, string channelType, ISshAgentConnector agent)
	{
		lock (_gate)
		{
			_ = _asked.RemoveAll(static item => item.Session.Closed.IsCompleted);

			if (_asked.Exists(item => !item.Agent.Equals(agent)))
			{
				throw new InvalidOperationException("Another session of this connection forwards another agent.");
			}

			Asked asked = new(session, channelType, agent);
			_asked.Add(asked);

			return asked;
		}
	}

	public void Remove(Asked asked)
	{
		lock (_gate)
		{
			_ = _asked.Remove(asked);
		}
	}

	/// <summary>Gets the agent for a channel of this type, or <see langword="null"/> when no open session asked.</summary>
	public ISshAgentConnector? AgentFor(string channelType)
	{
		lock (_gate)
		{
			return _asked.Find(item => item.ChannelType == channelType && !item.Session.Closed.IsCompleted)?.Agent;
		}
	}

	public bool TryEnter(int maximum)
	{
		lock (_gate)
		{
			if (_channels >= maximum)
			{
				return false;
			}

			_channels++;

			return true;
		}
	}

	public void Exit()
	{
		lock (_gate)
		{
			_channels--;
		}
	}

	internal sealed class Asked(ISshChannel session, string channelType, ISshAgentConnector agent)
	{
		public ISshChannel Session => session;

		public string ChannelType => channelType;

		public ISshAgentConnector Agent => agent;
	}
}
