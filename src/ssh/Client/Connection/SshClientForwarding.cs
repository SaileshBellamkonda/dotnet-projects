// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// What one connection of a client does with forwarding: it asks the server to listen, takes the channels opened for
/// what it asked and nothing else, and refuses to connect anywhere for the server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
internal sealed class SshClientForwarding(
	IReadOnlyList<ISshForwardingProtocol> protocols,
	IReadOnlyList<ISshForwardingConnector> connectors,
	SshLimits limits,
	TimeProvider time)
{
	// RFC 4254 section 7.1. A server listens for it whether or not this client has a protocol for it.
	private const string TCP_LISTEN = "tcpip-forward";
	private const string TCP_CONNECT = "direct-tcpip";

	// How long the server may stay silent after the target has sent all it has, as on a server.
	private static readonly TimeSpan Linger = TimeSpan.FromSeconds(5);

	private readonly Lock _gate = new();
	private readonly List<Expected> _expected = [];

	/// <summary>Adds the channel types of the forwarding protocols that no other handler takes.</summary>
	public IReadOnlyList<ISshChannelHandler> Handlers(IEnumerable<ISshChannelHandler> others)
	{
		List<ISshChannelHandler> handlers = [.. others];

		foreach (ISshForwardingProtocol protocol in protocols)
		{
			Add(new Refusing(protocol.DirectChannelType));

			if (ConnectorOf(protocol.Name) is { } connector)
			{
				Add(new Forwarded(this, protocol, connector));
			}
		}

		return handlers;

		void Add(ISshChannelHandler handler)
		{
			if (!handlers.Exists(other => other.ChannelType == handler.ChannelType))
			{
				handlers.Add(handler);
			}
		}
	}

	public async ValueTask<ISshRemoteForwarding> ForwardAsync(
		ISshConnection connection,
		string protocolName,
		SshForwardingEndpoint binding,
		SshForwardingEndpoint target,
		CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(protocolName);
		ArgumentNullException.ThrowIfNull(binding.Address, nameof(binding));
		ArgumentException.ThrowIfNullOrWhiteSpace(target.Address, nameof(target));

		ISshForwardingProtocol protocol = protocols.FirstOrDefault(item => item.Name == protocolName) is { } found && ConnectorOf(protocolName) is not null
			? found
			: throw new InvalidOperationException($"The client has no forwarding protocol and connector named '{protocolName}'.");
		SshRequest request = new(protocol.ListenRequestName, protocol.EncodeBinding(binding), WantReply: true);
		Expected expected = new(protocolName, binding.Address, target);

		lock (_gate)
		{
			_expected.Add(expected);
		}

		// The server can open a channel as soon as it listens, so what is asked for is noted before it is asked.
		Task<SshForwardingEndpoint> asked = AskAsync(connection, protocol, request, binding, expected);

		try
		{
			SshForwardingEndpoint bound = await asked.WaitAsync(cancellationToken).ConfigureAwait(false);

			return new Forwarding(this, connection, protocol, bound, expected);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			_ = GiveUpAsync(connection, protocol, asked, expected);

			throw;
		}
	}

	/// <summary>Says whether a global request asks the server to listen, and where.</summary>
	/// <param name="request">The request.</param>
	/// <param name="kind">What it forwards.</param>
	/// <param name="binding">
	/// The place; <see langword="null"/> where the request is no listen request, or its fields cannot be read.
	/// </param>
	/// <returns>Whether it is a listen request: of a registered protocol, or one for TCP.</returns>
	public bool TryDescribeListen(SshRequest request, out SshForwardingKind kind, out SshForwardingEndpoint? binding)
	{
		binding = null;
		ISshForwardingProtocol? protocol = protocols.FirstOrDefault(item => item.ListenRequestName == request.Name);
		kind = Kind(protocol?.DirectChannelType, request.Name);

		if (protocol is null && request.Name != TCP_LISTEN)
		{
			return false;
		}

		try
		{
			binding = protocol?.DecodeBinding(request.Data.Span) ?? TcpEndpoint(request.Data.Span);
		}
		catch (SshException)
		{
			// What cannot be read is still asked of the server, so it is judged and recorded without a place.
		}

		return true;
	}

	/// <summary>Says whether a channel asks the server to connect somewhere, and where.</summary>
	/// <param name="channelType">The type the channel is opened with.</param>
	/// <param name="data">The type-specific data of the request to open it.</param>
	/// <param name="kind">What it forwards.</param>
	/// <param name="target">The place; <see langword="null"/> where the data cannot be read.</param>
	/// <returns>Whether it is a channel of a registered protocol, or one for TCP.</returns>
	public bool TryDescribeConnect(
		string channelType,
		ReadOnlyMemory<byte> data,
		out SshForwardingKind kind,
		out SshForwardingEndpoint? target)
	{
		target = null;
		ISshForwardingProtocol? protocol = protocols.FirstOrDefault(item => item.DirectChannelType == channelType);
		kind = Kind(channelType, listenRequestName: null);

		if (protocol is null && kind == SshForwardingKind.Other)
		{
			return false;
		}

		try
		{
			target = protocol?.DecodeChannelOpen(data.Span).Target ?? TcpEndpoint(data.Span);
		}
		catch (SshException)
		{
			// The server is still asked, so it is judged without a place.
		}

		return true;
	}

	/// <summary>Gets what the forwarding protocol of a name forwards.</summary>
	public SshForwardingKind KindOf(string protocolName)
	{
		ISshForwardingProtocol? protocol = protocols.FirstOrDefault(item => item.Name == protocolName);

		return Kind(protocol?.DirectChannelType, protocol?.ListenRequestName);
	}

	// By the names of the wire, which say it whatever a registration is called.
	private static SshForwardingKind Kind(string? directChannelType, string? listenRequestName) =>
		directChannelType == TCP_CONNECT || listenRequestName == TCP_LISTEN ? SshForwardingKind.Tcp : SshForwardingKind.Other;

	// An address and a port, as a request to listen or to connect starts (RFC 4254 sections 7.1 and 7.2).
	private static SshForwardingEndpoint TcpEndpoint(ReadOnlySpan<byte> data)
	{
		SshDataReader reader = new(data);
		string address = Encoding.UTF8.GetString(reader.ReadString());

		return new SshForwardingEndpoint(address, (int)reader.ReadUInt32());
	}

	private ISshForwardingConnector? ConnectorOf(string protocolName) => connectors.LastOrDefault(item => item.ProtocolName == protocolName);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever ends the wait for the reply also ends what was noted.")]
	private async Task<SshForwardingEndpoint> AskAsync(
		ISshConnection connection,
		ISshForwardingProtocol protocol,
		SshRequest request,
		SshForwardingEndpoint binding,
		Expected expected)
	{
		try
		{
			SshRequestReply reply = await connection.SendGlobalRequestAsync(request, CancellationToken.None).ConfigureAwait(false);

			if (!reply.Succeeded)
			{
				throw new SshException("The server refused the forwarding.");
			}

			SshForwardingEndpoint bound = protocol.DecodeListenReply(binding, reply.Data.Span);
			expected.Port.TrySetResult(bound.Port);

			return bound;
		}
		catch (Exception)
		{
			Forget(expected);

			throw;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nobody waits for what was given up.")]
	private async Task GiveUpAsync(ISshConnection connection, ISshForwardingProtocol protocol, Task<SshForwardingEndpoint> asked, Expected expected)
	{
		Forget(expected);
		await ((Task)asked).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (asked.IsCompletedSuccessfully)
		{
			await CancelAsync(connection, protocol, await asked.ConfigureAwait(false)).ConfigureAwait(false);
		}
	}

	private static async Task CancelAsync(ISshConnection connection, ISshForwardingProtocol protocol, SshForwardingEndpoint bound)
	{
		SshRequest request = new(protocol.CancelRequestName, protocol.EncodeBinding(bound), WantReply: true);

		// Whatever the answer, or without one on a connection that ended, this side takes no more channels for it.
		await ((Task)connection.SendGlobalRequestAsync(request, CancellationToken.None).AsTask()).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	private void Forget(Expected expected)
	{
		lock (_gate)
		{
			_ = _expected.Remove(expected);
		}

		expected.Port.TrySetCanceled();
	}

	// The forwarding a channel was opened for: the address as it was asked for, and the port asked for or taken.
	private async Task<Expected?> MatchAsync(string protocolName, SshForwardingEndpoint connected, CancellationToken cancellationToken)
	{
		Expected[] candidates;

		lock (_gate)
		{
			candidates = [.. _expected.Where(item => item.Protocol == protocolName && item.Address == connected.Address)];
		}

		// Those the server has answered first: one that waits for its answer holds up no other.
		foreach (Expected candidate in candidates.OrderByDescending(static item => item.Port.Task.IsCompleted))
		{
			await ((Task)candidate.Port.Task.WaitAsync(cancellationToken)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			cancellationToken.ThrowIfCancellationRequested();

			if (candidate.Port.Task.IsCompletedSuccessfully && await candidate.Port.Task.ConfigureAwait(false) == connected.Port)
			{
				return candidate;
			}
		}

		return null;
	}

	private static SshChannelOpenException Prohibited() => new("The channel was not asked for.")
	{
		FailureReason = SshChannelOpenFailureReason.AdministrativelyProhibited,
	};

	private sealed class Expected(string protocol, string address, SshForwardingEndpoint target)
	{
		public string Protocol => protocol;

		public string Address => address;

		public SshForwardingEndpoint Target => target;

		/// <summary>Gets the port the server listens on, once it has said so.</summary>
		public TaskCompletionSource<int> Port { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}

	// A server is not to have this side connect or listen for it.
	private sealed class Refusing(string channelType) : ISshChannelHandler
	{
		public string ChannelType => channelType;

		public ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromException(Prohibited());
	}

	private sealed class Forwarded(SshClientForwarding owner, ISshForwardingProtocol protocol, ISshForwardingConnector connector)
		: ISshChannelHandler
	{
		public string ChannelType => protocol.ForwardedChannelType;

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "What cannot be read or connected is refused.")]
		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			SshForwardingOpen open;

			try
			{
				open = protocol.DecodeChannelOpen(request.Data.Span);
			}
			catch (Exception)
			{
				throw Prohibited();
			}

			Expected expected = await owner.MatchAsync(protocol.Name, open.Target, cancellationToken).ConfigureAwait(false)
				?? throw Prohibited();
			ISshForwardedConnection connected = await ConnectAsync(expected.Target, cancellationToken).ConfigureAwait(false);

			await using (connected.ConfigureAwait(false))
			{
				ISshChannel channel = await request.AcceptAsync(new SshChannelOptions { IsForwarding = true }, cancellationToken).ConfigureAwait(false);
				await SshDuplexRelay.RelayAsync(channel, connected, Linger, owner.Clock, cancellationToken).ConfigureAwait(false);
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the connect refuses the channel.")]
		private async Task<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken)
		{
			try
			{
				return await connector.ConnectWithinAsync(target, owner.ConnectTime, owner.Clock, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception) when (!cancellationToken.IsCancellationRequested)
			{
				throw new SshChannelOpenException("The target could not be connected.")
				{
					FailureReason = SshChannelOpenFailureReason.ConnectFailed,
				};
			}
		}
	}

	private TimeProvider Clock => time;

	private TimeSpan ConnectTime => limits.ForwardingConnectTimeout;

	private sealed class Forwarding : ISshRemoteForwarding
	{
		private readonly SshClientForwarding _owner;
		private readonly ISshConnection _connection;
		private readonly ISshForwardingProtocol _protocol;
		private readonly Expected _expected;
		private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _disposed;

		public Forwarding(
			SshClientForwarding owner,
			ISshConnection connection,
			ISshForwardingProtocol protocol,
			SshForwardingEndpoint binding,
			Expected expected)
		{
			_owner = owner;
			_connection = connection;
			_protocol = protocol;
			_expected = expected;
			Binding = binding;
			Closed = Task.WhenAny(_cancelled.Task, connection.Closed);
		}

		public SshForwardingEndpoint Binding { get; }

		public Task Closed { get; }

		public async ValueTask DisposeAsync()
		{
			if (Interlocked.Exchange(ref _disposed, 1) == 0)
			{
				if (!_connection.Closed.IsCompleted)
				{
					await CancelAsync(_connection, _protocol, Binding).ConfigureAwait(false);
				}

				_owner.Forget(_expected);
				_cancelled.TrySetResult();
			}

			await Closed.ConfigureAwait(false);
		}
	}
}
