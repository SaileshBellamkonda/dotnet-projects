// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Transport;

/// <summary>The exchange over a UDP socket of its own, connected to the agent.</summary>
/// <remarks>
/// <para>
/// One loop receives for all the operations that run on the socket and hands each datagram to the one whose matcher takes it. A datagram from another address or port, or one that no operation takes, is counted
/// and dropped without a copy, so a flood of them costs time and no memory. The socket's own source filter is not relied on alone: the sender is checked too (RFC 1157 section 4.1 for version 1; required of all
/// versions here, although RFC 1901 lets a version 2c agent answer from another address).
/// </para>
/// <para>
/// A connected UDP socket reports that nothing listens at the agent as a socket error, on Linux as a refused and on Windows as a reset connection. It ends an operation that has sent once; for a later
/// transmission it counts as a lost datagram, as the agent has been reached for before.
/// </para>
/// </remarks>
internal sealed class UdpSnmpExchange : ISnmpExchange
{
	private readonly Lock _state = new();

	private readonly List<Operation> _operations = [];

	private readonly Socket _socket;

	private readonly SocketAddress _agent;

	private readonly TimeSpan _requestTimeout;

	private readonly SnmpLimits _limits;

	private readonly TimeProvider _time;

	private readonly CancellationToken _leaseLost;

	private readonly CancellationTokenSource _stop = new();

	private readonly Task _receiving;

	private int _requestId = RandomNumberGenerator.GetInt32(int.MaxValue);

	private long _dropped;

	// Set when the socket can receive no more.
	private SocketException? _broken;

	private bool _disposed;

	/// <summary>Initializes an exchange with the agent.</summary>
	/// <param name="agent">The address and port of the agent.</param>
	/// <param name="requestTimeout">How long one transmission waits for its answer.</param>
	/// <param name="limits">The bounds, of which the receive limit applies here.</param>
	/// <param name="timeProvider">The clock of the timeouts.</param>
	/// <param name="leaseLost">Cancelled when the lease of the exchange is lost.</param>
	/// <exception cref="ArgumentNullException">An argument that is a reference is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="requestTimeout"/> is not positive.</exception>
	/// <exception cref="DeviceConnectionException">No socket can be connected to the agent's address.</exception>
	public UdpSnmpExchange(IPEndPoint agent, TimeSpan requestTimeout, SnmpLimits limits, TimeProvider timeProvider, CancellationToken leaseLost = default)
	{
		ArgumentNullException.ThrowIfNull(agent);
		ArgumentNullException.ThrowIfNull(limits);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(requestTimeout, TimeSpan.Zero);

		_requestTimeout = requestTimeout;
		_limits = limits;
		_time = timeProvider;
		_leaseLost = leaseLost;
		_agent = agent.Serialize();
		_socket = Connect(agent);
		LocalEndPoint = (IPEndPoint)_socket.LocalEndPoint!; // a connected socket has one
		_receiving = Task.Run(ReceiveAsync, CancellationToken.None);
	}

	/// <summary>Gets the local address of the socket.</summary>
	public IPEndPoint LocalEndPoint { get; }

	/// <summary>Gets the number of datagrams that were received and dropped.</summary>
	public long DatagramsDropped => Interlocked.Read(ref _dropped);

	/// <inheritdoc/>
	public async Task<ReadOnlyMemory<byte>> ExchangeAsync(
		Func<int, ReadOnlyMemory<byte>> request, Func<ReadOnlyMemory<byte>, IReadOnlyList<int>, bool> matcher, int retries, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(matcher);
		ArgumentOutOfRangeException.ThrowIfNegative(retries);

		using CancellationTokenSource life = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _leaseLost);
		Operation operation = new(matcher);
		lock (_state)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			if (_broken is not null)
			{
				throw new DeviceConnectionException("The socket of the agent has failed.", _broken);
			}

			_operations.Add(operation);
		}

		try
		{
			for (int transmission = 0; transmission <= retries; transmission++)
			{
				life.Token.ThrowIfCancellationRequested();

				// The timeout runs before the datagram leaves, and each transmission has an identifier of its own (RFC 3414 section 11.1).
				using CancellationTokenSource timeout = new(_requestTimeout, _time);
				using CancellationTokenSource wait = CancellationTokenSource.CreateLinkedTokenSource(life.Token, timeout.Token);
				int requestId = Interlocked.Increment(ref _requestId) & int.MaxValue;
				lock (_state)
				{
					operation.RequestIds.Add(requestId);
				}

				await SendAsync(request(requestId), life.Token).ConfigureAwait(false);
				try
				{
					return await operation.Reply.Task.WaitAsync(wait.Token).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (!life.IsCancellationRequested)
				{
					// This transmission ran out of time.
				}

				// An answer that arrived as the time ran out still counts.
				if (operation.Reply.Task.IsCompleted)
				{
					return await operation.Reply.Task.ConfigureAwait(false);
				}
			}

			throw new DeviceReadTimeoutException("The agent did not answer in time.");
		}
		finally
		{
			lock (_state)
			{
				_ = _operations.Remove(operation);
			}

			// A failure that arrived after the operation gave up is observed here.
			_ = operation.Reply.Task.Exception;
		}
	}

	/// <summary>Closes the socket and fails the operations that still run. Calling it again does nothing.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the receive loop has ended.</returns>
	public async ValueTask DisposeAsync()
	{
		lock (_state)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
		}

		await _stop.CancelAsync().ConfigureAwait(false);
		_socket.Dispose();
		await _receiving.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		Fail(static _ => true, static () => new ObjectDisposedException(nameof(UdpSnmpExchange)));
		_stop.Dispose();
	}

	private static Socket Connect(IPEndPoint agent)
	{
		Socket socket = new(agent.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
		try
		{
			socket.Connect(agent);
			return socket;
		}
		catch (SocketException exception)
		{
			socket.Dispose();
			throw new DeviceConnectionException("No socket can be connected to the agent.", exception);
		}
	}

	private static bool IsUnreachable(SocketException exception) => exception.SocketErrorCode is SocketError.ConnectionRefused or SocketError.ConnectionReset;

	private async Task SendAsync(ReadOnlyMemory<byte> datagram, CancellationToken cancellationToken)
	{
		// The error of an earlier datagram can be reported by a send, which then has sent nothing: the second attempt sends.
		for (int attempt = 0; attempt < 2; attempt++)
		{
			try
			{
				_ = await _socket.SendAsync(datagram, SocketFlags.None, cancellationToken).ConfigureAwait(false);
				return;
			}
			catch (SocketException exception) when (IsUnreachable(exception))
			{
				// Reported once and cleared. Should the second attempt meet it too, the datagram counts as lost.
			}
			catch (SocketException exception)
			{
				throw new DeviceConnectionException("The request could not be sent to the agent.", exception);
			}
		}
	}

	private async Task ReceiveAsync()
	{
		// One octet more than the limit, so that a datagram over it shows.
		byte[] buffer = new byte[_limits.MaxReceiveSize + 1];
		SocketAddress sender = new(_agent.Family);
		while (!_stop.IsCancellationRequested)
		{
			try
			{
				int length = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, sender, _stop.Token).ConfigureAwait(false);
				if (!sender.Equals(_agent))
				{
					_ = Interlocked.Increment(ref _dropped);
				}
				else if (length > _limits.MaxReceiveSize)
				{
					FailOversize();
				}
				else
				{
					Deliver(buffer.AsMemory(0, length));
				}
			}
			catch (OperationCanceledException) when (_stop.IsCancellationRequested)
			{
				return;
			}
			catch (ObjectDisposedException) when (_stop.IsCancellationRequested)
			{
				return;
			}
			catch (SocketException exception) when (exception.SocketErrorCode == SocketError.MessageSize)
			{
				// Windows reports a datagram that does not fit the buffer as an error.
				FailOversize();
			}
			catch (SocketException exception) when (IsUnreachable(exception))
			{
				Fail(static operation => operation.RequestIds.Count == 1, () => new DeviceConnectionException("Nothing listens at the agent's address.", exception));
			}
			catch (SocketException exception)
			{
				// Receiving again would fail the same way at once.
				lock (_state)
				{
					_broken = exception;
				}

				if (!_stop.IsCancellationRequested)
				{
					Fail(static _ => true, () => new DeviceConnectionException("The socket of the agent has failed.", exception));
				}

				return;
			}
		}
	}

	private void Deliver(ReadOnlyMemory<byte> datagram)
	{
		lock (_state)
		{
			foreach (Operation operation in _operations)
			{
				// One that has its answer takes no second one, so that a duplicate is counted.
				if (operation.Reply.Task.IsCompleted)
				{
					continue;
				}

				try
				{
					if (operation.Matcher(datagram, operation.RequestIds))
					{
						_ = operation.Reply.TrySetResult(datagram.ToArray());
						return;
					}
				}
				catch (SnmpDecodeException)
				{
					// Not a message: no answer to this operation.
				}
			}
		}

		_ = Interlocked.Increment(ref _dropped);
	}

	private void FailOversize() => Fail(static _ => true, static () => new SnmpDecodeException("A datagram from the agent is longer than the receive limit."));

	private void Fail(Func<Operation, bool> which, Func<Exception> failure)
	{
		lock (_state)
		{
			foreach (Operation operation in _operations)
			{
				if (which(operation))
				{
					_ = operation.Reply.TrySetException(failure());
				}
			}
		}
	}

	private sealed class Operation(Func<ReadOnlyMemory<byte>, IReadOnlyList<int>, bool> matcher)
	{
		public Func<ReadOnlyMemory<byte>, IReadOnlyList<int>, bool> Matcher { get; } = matcher;

		public List<int> RequestIds { get; } = [];

		public TaskCompletionSource<ReadOnlyMemory<byte>> Reply { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
