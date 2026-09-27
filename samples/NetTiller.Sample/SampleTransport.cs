// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The sample channel to a device: an <see cref="IDeviceTransport"/> over a <see cref="LoopbackConnection"/>, with the same bounded <see cref="TransportInbox"/> the SSH and Telnet transports use, built on the
/// public surface of the core alone.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read model.</b> One receive loop takes the chunks the device sent and pushes each into the inbox. The inbox is bounded by <see cref="DeviceTransportRequest.MaxBufferedOutputLength"/>: a device that floods
/// a session nobody reads makes the transport let go of the connection, and the next read fails with a <see cref="DeviceOutputLimitExceededException"/>. The inbox decodes with one stateful decoder, so a
/// character that the device sends in two chunks is reassembled.
/// </para>
/// <para>
/// <b>Writes.</b> One gate serializes the writers, so two writes are never interleaved. A write waits while the device holds its whole window unread; the wait ends with the device taking the write, with the token
/// of the caller (the transport stays usable, because nothing was written), or with the connection being released (a <see cref="DeviceConnectionException"/>).
/// </para>
/// <para>
/// <b>Close.</b> The connection is released by a <see cref="DisposalSequence"/> that a <see cref="BoundedCloser"/> runs on the thread pool and waits for at most the close limit of the request, so a release that
/// never returned would not keep the caller, and the device slot it holds, for ever. In memory the release cannot block, so the sequence holds one resource; a transport over a library lists everything the library
/// holds, in the order it must be released, and <see cref="DisposalSequence.ForceCloseRemaining"/> frees what a blocked release never reached. <see cref="Abort"/> starts that release and returns;
/// <see cref="DisposeAsync"/> waits for it, then for the receive loop, each for at most the close limit.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The connection is released by the disposal sequence, which both Abort and DisposeAsync start; the write gate allocates no wait handle, and disposing it while a write holds it would only turn the release of that write into a fault.")]
internal sealed class SampleTransport : IDeviceTransport, IAbortableTransport
{
	private const string CLOSED_MESSAGE = "The device closed the connection.";

	private const string CLOSED_WHILE_WRITING_MESSAGE = "Writing to the device failed because the connection was closed.";

	private readonly LoopbackConnection _connection;

	private readonly Encoding _encoding;

	private readonly TransportInbox _inbox;

	private readonly BoundedCloser _closer;

	private readonly DisposalSequence _sequence;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly TimeProvider _timeProvider;

	private readonly TimeSpan _closeTimeout;

	private readonly Lazy<Task> _release;

	private Task _receiveLoop = Task.CompletedTask;

	private Task? _disposeTask;

	private int _closed;

	private int _disposed;

	// The request has been validated by the factory, so nothing here can throw.
	private SampleTransport(LoopbackConnection connection, DeviceTransportRequest request)
	{
		_connection = connection;
		_encoding = request.Encoding;
		_timeProvider = request.TimeProvider;
		_closeTimeout = request.SessionCloseTimeout;
		_inbox = new TransportInbox(request.Encoding, request.TimeProvider, request.MaxBufferedOutputLength);
		_closer = new BoundedCloser(request.SessionCloseTimeout, request.TimeProvider, request.Logger, request.Host, request.Port, request.DeviceType, request.OnSessionCloseAbandoned);
		_sequence = new DisposalSequence([connection]);
		_release = new Lazy<Task>(ReleaseAsync, LazyThreadSafetyMode.ExecutionAndPublication);
	}

	/// <inheritdoc/>
	public bool IsAlive => Volatile.Read(ref _closed) == 0 && Volatile.Read(ref _disposed) == 0;

	/// <summary>Connects to a device and starts receiving.</summary>
	/// <param name="device">The device.</param>
	/// <param name="request">The validated request that asks for the connection.</param>
	/// <returns>The transport, already receiving.</returns>
	internal static SampleTransport Start(LoopbackDevice device, DeviceTransportRequest request)
	{
		SampleTransport transport = new(device.Connect(request.Encoding), request);
		transport._receiveLoop = Task.Run(transport.ReceiveLoopAsync, CancellationToken.None);
		return transport;
	}

	/// <inheritdoc/>
	/// <remarks>The write waits while the device has not taken the writes before it. Cancelling the token ends that wait without closing the transport, because nothing was written.</remarks>
	/// <exception cref="DeviceConnectionException">The connection is closed, or was closed while the write waited.</exception>
	public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();

		if (!IsAlive)
		{
			throw new DeviceConnectionException(CLOSED_MESSAGE);
		}

		if (data.Length == 0)
		{
			return;
		}

		byte[] encoded = _encoding.GetBytes(data);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _connection.Closed);
		try
		{
			// The wait for the gate and the wait for the device both end when the connection is released, so no writer outlives the transport.
			await _writeGate.WaitAsync(linked.Token).ConfigureAwait(false);
			try
			{
				await _connection.WriteAsync(encoded, linked.Token).ConfigureAwait(false);
			}
			finally
			{
				_ = _writeGate.Release();
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex) when (ex is OperationCanceledException or ChannelClosedException)
		{
			throw new DeviceConnectionException(CLOSED_WHILE_WRITING_MESSAGE, ex);
		}
	}

	/// <inheritdoc/>
	public string ReadAvailable() => _inbox.ReadAvailable();

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
		_inbox.WaitForDataAsync(timeout, cancellationToken);

	/// <inheritdoc/>
	/// <remarks>Marks the transport closed and starts the release of the connection on the thread pool. Never blocks.</remarks>
	public void Abort()
	{
		MarkClosed();
		_ = StartRelease();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Idempotent and never throws. Releases the connection, bounded by the close limit of the request, then waits for the receive loop for at most the same time; a loop that has not ended by then is left behind.
	/// Every call returns the same task, which completes when that close has finished, also a call that arrives while the first one is still closing.
	/// </remarks>
	public ValueTask DisposeAsync()
	{
		Task? existing = Volatile.Read(ref _disposeTask);
		if (existing is not null)
		{
			return new ValueTask(existing);
		}

		// The task is published before anything is closed, so a caller that arrives during the close gets the task of that close and not a completed one.
		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		existing = Interlocked.CompareExchange(ref _disposeTask, completion.Task, null);
		if (existing is not null)
		{
			return new ValueTask(existing);
		}

		Volatile.Write(ref _disposed, 1);
		_ = CloseAsync(completion);
		return new ValueTask(completion.Task);
	}

	private async Task CloseAsync(TaskCompletionSource completion)
	{
		try
		{
			MarkClosed();
			await StartRelease().ConfigureAwait(false);
			await WaitForReceiveLoopAsync().ConfigureAwait(false);
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	private async Task WaitForReceiveLoopAsync()
	{
		try
		{
			await _receiveLoop.WaitAsync(_closeTimeout, _timeProvider).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			// The loop is left behind: the connection is released, so it ends on its own.
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Any failure of the receive loop means the channel is unusable, so it is recorded as a close; an exception that escaped would be unobserved.")]
	private async Task ReceiveLoopAsync()
	{
		try
		{
			await foreach (byte[] chunk in _connection.Incoming.ReadAllAsync(_connection.Closed).ConfigureAwait(false))
			{
				_inbox.Push(chunk);
				if (_inbox.IsOverflowed)
				{
					// Every later byte would be discarded: stop receiving and let go of the connection.
					break;
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// A reset, or the release of this transport: both end the loop.
			_ = ex;
		}
		finally
		{
			MarkClosed();
			_ = StartRelease();
		}
	}

	// Starts the release once, whoever asks first (Abort, DisposeAsync or the end of the receive loop), and hands every caller the task of that release.
	private Task StartRelease() => _release.Value;

	// Releases the connection through the disposal sequence, on the thread pool, waiting for it at most the close limit. A release that is abandoned leaves the resources it never reached to ForceCloseRemaining.
	// This is the composition the SSH transport uses for its own sequence: the public RunAsync of the closer, then ForceCloseRemaining when the wait was abandoned.
	private async Task ReleaseAsync()
	{
		bool finished = await _closer.RunAsync(_sequence.DisposeInOrder).ConfigureAwait(false);
		if (!finished)
		{
			_ = _sequence.ForceCloseRemaining(_closer);
		}
	}

	private void MarkClosed()
	{
		_ = Interlocked.Exchange(ref _closed, 1);
		_inbox.Complete();
	}
}
