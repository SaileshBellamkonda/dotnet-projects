// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Registry;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>
/// The connection protocol of one side, client or server, over an authenticated transport: channels, flow control,
/// channel requests and global requests.
/// </summary>
/// <remarks>
/// <para>
/// The connection receives from the transport on its own, so no caller has to pump it. A violation by the peer
/// disconnects with the matching reason; the pending and later calls then throw <see cref="SshDisconnectedException"/>.
/// </para>
/// <para>
/// The windows granted to the peer come out of <see cref="SshLimits.MaximumBufferedBytes"/>. A channel the peer has
/// closed keeps its place among <see cref="SshLimits.MaximumChannels"/> until its unread data is read or the channel is
/// disposed.
/// </para>
/// <para>
/// The connection does not authenticate. <c>Ssh.Client</c> and <c>Ssh.Server</c> do that on the transport, then start
/// the connection with the authenticated user in <see cref="SshConnectionOptions.UserName"/>.
/// </para>
/// <para>
/// A client refuses the <c>session</c> channels a server opens. On a session channel at most one of <c>shell</c>,
/// <c>exec</c> and <c>subsystem</c> succeeds.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 4 to 6; RFC 8308 sections 3.3 and 3.4.
/// </para>
/// </remarks>
public sealed partial class SshConnection : ISshDroppableConnection
{
	private readonly SshTransport _transport;
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly CancellationTokenSource _lifetime = new();
	private readonly CancellationToken _closing;
	private readonly Dictionary<uint, SshChannel> _channels = [];
	private readonly Queue<TaskCompletionSource<SshRequestReply>> _globalReplies = new();
	private readonly FrozenDictionary<string, ISshChannelHandler> _handlers;
	private readonly FrozenDictionary<(string Type, string Name), ISshChannelRequestHandler> _requestHandlers;
	private readonly FrozenDictionary<string, ISshGlobalRequestHandler> _globalHandlers;
	private readonly FrozenDictionary<string, ISshSubsystem> _subsystems;
	private readonly int _maximumPendingGlobalRequests;
	private readonly int _maximumRequestBytes;
	private readonly int _maximumQueuedReplies;
	private readonly int _maximumChannels;
	private readonly int _maximumPendingOpens;
	private readonly int _maximumForwarding;
	private readonly long _maximumTasks;
	private readonly long _bufferBudget;
	private readonly uint _defaultWindowSize;
	private readonly uint _defaultPacketSize;
	private SshDisconnectedException? _end;
	private Task _receiving = Task.CompletedTask;
	private Task _writing = Task.CompletedTask;
	private bool? _flowControlDisabled;
	private int _disposed;

	private SshConnection(SshTransport transport, SshConnectionOptions options)
	{
		SshLimits limits = options.Limits ?? throw new ArgumentException("The limits are required.", nameof(options));
		bool usable = limits.MaximumChannels > 0
			&& limits.MaximumPendingChannelOpens > 0
			&& limits.MaximumPendingGlobalRequests > 0
			&& limits.MaximumPendingChannelRequests > 0
			&& limits.MaximumPendingRequestBytes > 0
			&& limits.MaximumQueuedReplies > 0
			&& limits.MaximumChannelEnvironmentVariables > 0
			&& limits.MaximumBufferedBytes > 0
			&& limits.DefaultWindowSize > 0
			&& limits.DefaultMaximumChannelPacketSize > 0
			&& !(limits.ConnectionIdleTimeout <= TimeSpan.Zero)
			&& !(limits.ChannelIdleTimeout <= TimeSpan.Zero)
			&& limits.MaximumForwardingChannels > 0
			&& !(limits.ForwardingIdleTimeout <= TimeSpan.Zero);

		if (!usable
			|| options.ChannelHandlers is null
			|| options.ChannelRequestHandlers is null
			|| options.GlobalRequestHandlers is null
			|| options.Subsystems is null)
		{
			throw new ArgumentException("The handler lists are required and the channel limits are positive.", nameof(options));
		}

		_transport = transport;
		_closing = _lifetime.Token;

		// One handler for a name: the plain dictionary refuses a second, which the frozen one would take.
		_handlers = options.ChannelHandlers
			.ToDictionary(static handler => handler.ChannelType, StringComparer.Ordinal)
			.ToFrozenDictionary(StringComparer.Ordinal);
		_requestHandlers = options.ChannelRequestHandlers
			.ToDictionary(static handler => (handler.ChannelType, handler.RequestName))
			.ToFrozenDictionary();
		_globalHandlers = options.GlobalRequestHandlers
			.ToDictionary(static handler => handler.RequestName, StringComparer.Ordinal)
			.ToFrozenDictionary(StringComparer.Ordinal);
		_subsystems = options.Subsystems
			.ToDictionary(static subsystem => subsystem.Name, StringComparer.Ordinal)
			.ToFrozenDictionary(StringComparer.Ordinal);
		_maximumPendingGlobalRequests = limits.MaximumPendingGlobalRequests;
		_maximumRequestBytes = limits.MaximumPendingRequestBytes;
		_maximumQueuedReplies = limits.MaximumQueuedReplies;
		MaximumPendingChannelRequests = limits.MaximumPendingChannelRequests;
		MaximumEnvironmentVariables = limits.MaximumChannelEnvironmentVariables;
		_maximumChannels = limits.MaximumChannels;
		_maximumPendingOpens = limits.MaximumPendingChannelOpens;
		_maximumForwarding = limits.MaximumForwardingChannels;

		// A channel can have its handler, a subsystem and a request being served, and each may still be finishing when
		// the channel is already free for the next one.
		_maximumTasks = (4L * limits.MaximumChannels) + limits.MaximumPendingChannelOpens;
		_bufferBudget = limits.MaximumBufferedBytes;
		_defaultWindowSize = limits.DefaultWindowSize;
		_defaultPacketSize = limits.DefaultMaximumChannelPacketSize;
		_time = options.TimeProvider ?? throw new ArgumentException("The clock is required.", nameof(options));
		_connectionIdle = limits.ConnectionIdleTimeout;
		_channelIdle = limits.ChannelIdleTimeout;
		_forwardingIdle = limits.ForwardingIdleTimeout is TimeSpan forwarded
			? Earlier(forwarded, _channelIdle ?? forwarded)
			: _channelIdle;
		IsServer = transport.IsServer;
		UserName = options.UserName;
	}

	/// <inheritdoc/>
	public bool IsServer { get; }

	/// <inheritdoc/>
	public string? UserName { get; }

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> SessionId => _transport.SessionId;

	/// <inheritdoc/>
	public SshNegotiatedAlgorithms Algorithms => _transport.Algorithms!;

	/// <inheritdoc/>
	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => _transport.PeerExtensions;

	/// <inheritdoc/>
	public Task Closed => _closed.Task;

	/// <summary>Gets why the connection ended.</summary>
	/// <value><see langword="null"/> while it is open, and where the end had no SSH reason.</value>
	public SshDisconnect? Disconnection => Volatile.Read(ref _end)?.Disconnect;

	/// <inheritdoc/>
	public bool IsEnded => Volatile.Read(ref _end) is not null;

	/// <inheritdoc/>
	bool ISshDroppableConnection.IsFlowControlled => !_transport.IsFlowControlDisabled;

	/// <summary>Gets the token that is cancelled when the connection ends.</summary>
	internal CancellationToken Closing => _closing;

	/// <summary>Gets the lock of the connection and of its channels.</summary>
	internal Lock Gate { get; } = new();

	/// <summary>Gets a value indicating whether windows bound what is sent. The caller holds the lock.</summary>
	internal bool IsFlowControlled => _flowControlDisabled != true;

	/// <summary>Starts the connection protocol on a transport whose user authentication has ended.</summary>
	/// <param name="transport">The authenticated transport; the connection owns it from here on.</param>
	/// <param name="options">What to do with the channels and requests of the peer.</param>
	/// <returns>The running connection.</returns>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	public static SshConnection Start(SshTransport transport, SshConnectionOptions options)
	{
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentNullException.ThrowIfNull(options);
		SshConnection connection = new(transport, options);
		connection.WatchIdle();
		connection._receiving = Task.Run(connection.ReceiveAsync);
		connection._writing = Task.Run(connection.WriteAsync);
		transport.ExchangeStarted = connection.WakeForKeyExchange;

		if (connection.IsServer && options.ElevationPerformed is bool performed)
		{
			_ = connection.ReportElevationAsync(performed);
		}

		return connection;
	}

	/// <inheritdoc/>
	public async ValueTask<ISshChannel> OpenChannelAsync(string channelType, SshChannelOptions? options = null, CancellationToken cancellationToken = default)
	{
		if (!SshNames.IsValid(channelType))
		{
			throw new ArgumentException("The channel type is not a valid name.", nameof(channelType));
		}

		options ??= new SshChannelOptions();
		uint maximumReceived = PacketSize(options);
		cancellationToken.ThrowIfCancellationRequested();
		SshChannel channel;

		lock (Gate)
		{
			ThrowIfEnded();

			ThrowIfForwardingFull(options);

			if (!HasRoom())
			{
				throw new SshChannelOpenException($"The connection has no room for another channel. Limit reached: {ChannelBound()}.")
				{
					FailureReason = SshChannelOpenFailureReason.ResourceShortage,
				};
			}

			_slots++;
			channel = CreateChannel(channelType, options, maximumReceived);
			Post(
				SshMessageNumbers.CHANNEL_OPEN,
				SshConnectionMessages.Open(channelType, channel.Number, channel.WindowSize, maximumReceived, options.Data.Span));
		}

		try
		{
			await channel.Opened.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			channel.Abandon();

			throw;
		}

		return channel;
	}

	/// <inheritdoc/>
	public async ValueTask<SshRequestReply> SendGlobalRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		if (!SshNames.IsValid(request.Name))
		{
			throw new ArgumentException("The request name is not a valid name.", nameof(request));
		}

		CheckDataSize(request.Data.Length, nameof(request));
		cancellationToken.ThrowIfCancellationRequested();
		TaskCompletionSource<SshRequestReply>? reply = request.WantReply ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
		Task? sent = null;

		lock (Gate)
		{
			ThrowIfEnded();
			byte[] body = SshConnectionMessages.GlobalRequest(request);

			if (reply is null)
			{
				sent = Send(SshMessageNumbers.GLOBAL_REQUEST, body);
			}
			else
			{
				// Section 4: replies come in the order of the requests, so both queues are filled under one lock.
				_globalReplies.Enqueue(reply);
				Post(SshMessageNumbers.GLOBAL_REQUEST, body);
				Wake();
			}
		}

		if (sent is not null)
		{
			await sent.WaitAsync(cancellationToken).ConfigureAwait(false);

			return new SshRequestReply(true, default);
		}

		return await reply!.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public ValueTask RequestKeyExchangeAsync(CancellationToken cancellationToken = default) => _transport.RequestKeyExchangeAsync(cancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisconnectAsync(SshDisconnectReason reason = SshDisconnectReason.ByApplication, string? description = null, CancellationToken cancellationToken = default)
	{
		// Refuses a reserved reason before anything changes.
		_ = SshTransportMessages.Disconnect(reason, description ?? string.Empty);
		bool first = End(new SshDisconnectedException("The connection was closed by this side.")
		{
			DisconnectReason = reason,
			Disconnect = new SshDisconnect { Reason = reason, Description = description ?? string.Empty, SentByPeer = false },
		});

		// This can overtake a failure that has ended the connection and not yet told the peer: the peer gets that reason.
		if (!first && _end is { DisconnectReason: SshDisconnectReason earlier, Disconnect: not { SentByPeer: true } } end)
		{
			reason = earlier;
			description = end.Disconnect?.Description;
		}

		await _transport.DisconnectAsync(reason, description, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DropAsync()
	{
		End(
			new SshDisconnectedException("The connection was dropped by this side.")
			{
				DisconnectReason = SshDisconnectReason.ConnectionLost,
				Disconnect = new SshDisconnect { Reason = SshDisconnectReason.ConnectionLost, SentByPeer = false },
			},
			drop: true);
		await _transport.DropAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await DisconnectAsync().ConfigureAwait(false);
		await _transport.DisposeAsync().ConfigureAwait(false);
		await _receiving.ConfigureAwait(false);
		await _writing.ConfigureAwait(false);
		_lifetime.Dispose();
	}

	/// <summary>Tells whether anything can handle a request of the peer.</summary>
	internal bool CanHandle(string channelType, string name, IReadOnlyList<ISshChannelRequestHandler> ofChannel) =>
		_requestHandlers.ContainsKey((channelType, name))
		|| (name == SshSessionRequestNames.SUBSYSTEM && _subsystems.Count > 0)
		|| ofChannel.Any(handler => handler.RequestName == name);

	internal ISshChannelRequestHandler? FindHandler(string channelType, string name) => _requestHandlers.GetValueOrDefault((channelType, name));

	internal ISshSubsystem? FindSubsystem(string name) => _subsystems.GetValueOrDefault(name);

	/// <summary>Creates the failure of a call on an ended connection, one for each caller.</summary>
	internal static SshDisconnectedException Ended(SshDisconnectedException end) => new(end.Message, end)
	{
		DisconnectReason = end.DisconnectReason,
		Disconnect = end.Disconnect,
	};

	private void ThrowIfEnded()
	{
		if (_end is not null)
		{
			throw Ended(_end);
		}
	}

	// RFC 8308 section 3.3: settled once a channel message of the peer shows that its extensions have arrived.
	private void LatchFlowControl() => _flowControlDisabled ??= _transport.IsFlowControlDisabled;

	// Ends the connection for a violation or a failure; the first reason is the one every caller gets.
	private async ValueTask FailAsync(Exception exception)
	{
		SshDisconnectedException error = exception as SshDisconnectedException
			?? new SshDisconnectedException("The connection failed.", exception)
			{
				DisconnectReason = (exception as SshException)?.DisconnectReason ?? SshDisconnectReason.ByApplication,
			};

		// Only what this side wrote itself goes to the peer: the name of a limit, or nothing.
		string? description = error.Disconnect is { SentByPeer: false } own ? own.Description : null;

		// Before the end, so that whoever sees the connection closed finds the reason logged.
		if (description is not null && Volatile.Read(ref _end) is null)
		{
			SshConnectionLog.LimitExceeded(_transport.Logger, description);
		}

		if (End(error) && !_transport.Closed.IsCompleted)
		{
			await _transport.DisconnectAsync(error.DisconnectReason ?? SshDisconnectReason.ProtocolError, description).ConfigureAwait(false);
		}
	}

	private bool End(SshDisconnectedException end, bool drop = false)
	{
		TaskCompletionSource<SshRequestReply>[] replies;
		SshDisconnectedException? dropped;

		lock (Gate)
		{
			if (_end is not null)
			{
				return false;
			}

			_end = end;

			// Before any part of the connection learns of its end: one that answers it with a disconnect says nothing.
			dropped = drop ? _transport.ClaimDrop() : null;
			_idle?.Dispose();

			foreach (SshChannel channel in _channels.Values)
			{
				channel.End(end);
			}

			_channels.Clear();
			replies = [.. _globalReplies];
			_globalReplies.Clear();
			_outbound.Writer.TryComplete();
			// The receiving may be waiting for a reader that will not come.
			_room.TrySetResult();
		}

		foreach (TaskCompletionSource<SshRequestReply> reply in replies)
		{
			reply.TrySetException(Ended(end));
		}

		// Started before the handlers run, so that one that waits for the transport to close does not wait for itself.
		if (dropped is not null)
		{
			_ = _transport.CloseClaimedAsync(dropped).AsTask();
		}

		// Outside the lock: what a handler registered on the token runs here.
		_lifetime.Cancel();
		_closed.TrySetResult();

		return true;
	}
}
