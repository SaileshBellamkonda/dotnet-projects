// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Sends the notifications of a store after the writes that raised them have committed, with one send in flight and
/// everything raised meanwhile combined into the next.
/// </summary>
/// <remarks>
/// <para>
/// <strong>No delay of its own.</strong> The first signal starts a send at once; signals raised while it runs wait for it
/// and leave together, so the cost of a notifying commit is paid once for a whole batch and not once per write.
/// </para>
/// <para>
/// <strong>Equal pairs once, in the order raised.</strong> A pair of channel and payload that is already waiting is not
/// kept again, and keeps the place of its first appearance, because a watcher can depend on which signal arrives first.
/// </para>
/// <para>
/// <strong>Nothing is lost silently.</strong> The set that waits is bounded. A signal that does not fit is dropped, and a
/// send that fails loses its batch; either way the next send ends with a payload on the change channel that the change feed
/// cannot read, which it answers with <see cref="WorkflowChangeKind.ResyncRequired"/>, so that watchers read again. After a
/// failed send that payload is sent by itself, after a delay, until a send succeeds. A lost work-available signal costs
/// nothing but latency, because a worker that waits also polls.
/// </para>
/// <para>
/// A signal raised and not yet sent is lost when the process ends first; <see cref="FlushAsync"/> and
/// <see cref="DisposeAsync"/> send what waits, within a bounded time.
/// </para>
/// </remarks>
/// <param name="transport">Sends a batch.</param>
/// <param name="changeChannel">The change channel of the store's hub, on which the unreadable payload is sent.</param>
/// <param name="onSendFailed">Told of each failed send and of a flush that ran out of time; it must not throw.</param>
/// <param name="capacity">How many different signals may wait for a send.</param>
/// <param name="retryDelay">How long to wait after a failed send before the next one, or one second.</param>
/// <param name="flushTimeout">How long <see cref="DisposeAsync"/> waits for the sends, or five seconds.</param>
internal sealed class SignalSender(
	ISignalTransport transport,
	string changeChannel,
	Action<Exception> onSendFailed,
	int capacity = SignalSender.DEFAULT_CAPACITY,
	TimeSpan? retryDelay = null,
	TimeSpan? flushTimeout = null) : IAsyncDisposable
{
	/// <summary>How many different signals wait for a send when the store does not say.</summary>
	internal const int DEFAULT_CAPACITY = 1024;

	/// <summary>The payload sent on the change channel when signals may have been lost: not JSON, so the feed cannot read it.</summary>
	internal const string RESYNC_PAYLOAD = "resync";

	private static readonly TimeSpan _defaultRetryDelay = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _defaultFlushTimeout = TimeSpan.FromSeconds(5);

	private readonly Lock _gate = new();

	private readonly List<(string Channel, string Payload)> _pending = [];

	private readonly HashSet<(string Channel, string Payload)> _pendingSet = [];

	private readonly CancellationTokenSource _closing = new();

	private readonly CancellationTokenSource _abandoned = new();

	private Task _pump = Task.CompletedTask;

	private bool _isPumping;

	private bool _isLost;

	private bool _isDisposed;

	/// <summary>Queues signals to be sent after the write that raised them has committed. Never blocks and never throws.</summary>
	/// <param name="signals">The channel and payload of each signal, in the order they were raised.</param>
	internal void Enqueue(params ReadOnlySpan<(string Channel, string Payload)> signals)
	{
		if (signals.IsEmpty)
		{
			return;
		}

		lock (_gate)
		{
			if (_isDisposed)
			{
				return;
			}

			foreach ((string Channel, string Payload) signal in signals)
			{
				if (_pendingSet.Contains(signal))
				{
					continue;
				}

				if (_pending.Count >= capacity)
				{
					_isLost = true;
					continue;
				}

				_ = _pendingSet.Add(signal);
				_pending.Add(signal);
			}

			StartPumpIfNeeded();
		}
	}

	/// <summary>
	/// Says that signals may have been lost, because a write whose outcome is unknown may have committed: the next send ends
	/// with the payload the change feed cannot read, so that watchers read again. Never blocks and never throws.
	/// </summary>
	internal void MarkLost()
	{
		lock (_gate)
		{
			if (_isDisposed)
			{
				return;
			}

			_isLost = true;
			StartPumpIfNeeded();
		}
	}

	/// <summary>Starts the pump when something waits and none runs. The caller holds <see cref="_gate"/>.</summary>
	private void StartPumpIfNeeded()
	{
		if (!_isPumping && (_pending.Count > 0 || _isLost))
		{
			_isPumping = true;
			_pump = Task.Run(PumpAsync, CancellationToken.None);
		}
	}

	/// <summary>Waits until what was queued before the call has been sent, or the flush timeout has passed.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the signals are sent, or when the time is up: a timeout is reported to the failure callback, not thrown.</returns>
	internal async Task FlushAsync(CancellationToken cancellationToken = default)
	{
		Task pump;
		lock (_gate)
		{
			pump = _pump;
		}

		try
		{
			await pump.WaitAsync(flushTimeout ?? _defaultFlushTimeout, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException ex)
		{
			Report(ex);
		}
	}

	/// <inheritdoc />
	/// <remarks>
	/// Sends what waits, with one more try after a failed send and no delay, and gives up on a send that is still running
	/// when the flush timeout has passed. Later signals are dropped.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		Task pump;
		lock (_gate)
		{
			if (_isDisposed)
			{
				return;
			}

			_isDisposed = true;
			pump = _pump;
		}

		await _closing.CancelAsync().ConfigureAwait(false);
		try
		{
			await pump.WaitAsync(flushTimeout ?? _defaultFlushTimeout).ConfigureAwait(false);
		}
		catch (TimeoutException ex)
		{
			Report(ex);
			await _abandoned.CancelAsync().ConfigureAwait(false);
		}

		// A send that ignores its token may still be running and holds them.
		if (pump.IsCompleted)
		{
			_closing.Dispose();
			_abandoned.Dispose();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Nothing may end the pump with its flag set: whatever stops it is reported, the watchers are told to read again, and the next signal starts a new one.")]
	private async Task PumpAsync()
	{
		try
		{
			await RunAsync().ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			lock (_gate)
			{
				_isPumping = false;
				_isLost = true;
			}

			Report(ex);
		}
	}

	/// <summary>Sends until nothing waits. Clears <see cref="_isPumping"/>, under the lock that found nothing, when it returns.</summary>
	private async Task RunAsync()
	{
		bool afterFailure = false;
		while (true)
		{
			List<(string Channel, string Payload)> batch;
			bool isClosing = _closing.IsCancellationRequested;
			lock (_gate)
			{
				if (_pending.Count == 0 && !_isLost)
				{
					_isPumping = false;
					return;
				}

				batch = [.. _pending];
				if (_isLost)
				{
					batch.Add((changeChannel, RESYNC_PAYLOAD));
				}

				_pending.Clear();
				_pendingSet.Clear();
				_isLost = false;
			}

			if (await TrySendAsync(batch).ConfigureAwait(false))
			{
				afterFailure = false;
				continue;
			}

			lock (_gate)
			{
				_isLost = true;
				if (isClosing && afterFailure)
				{
					// Disposal allows one more try after a failed send, and this was it.
					_isPumping = false;
					return;
				}
			}

			afterFailure = true;
			if (isClosing)
			{
				continue;
			}

			try
			{
				await Task.Delay(retryDelay ?? _defaultRetryDelay, _closing.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				// Disposal: one more try, without the wait.
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The failure callback is the store's logger and meter; whatever it throws must not stop the sending.")]
	private void Report(Exception exception)
	{
		try
		{
			onSendFailed(exception);
		}
		catch (Exception)
		{
			// Nothing more can be done with a callback that fails.
			return;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Whatever stops a send, the write it follows has committed: the failure is reported, and the watchers are told to read again.")]
	private async Task<bool> TrySendAsync(IReadOnlyList<(string Channel, string Payload)> batch)
	{
		try
		{
			await transport.SendAsync(batch, _abandoned.Token).ConfigureAwait(false);
			return true;
		}
		catch (Exception ex)
		{
			Report(ex);
			return false;
		}
	}
}
