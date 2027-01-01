// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The events of one long-lived operation, in a bounded buffer that one consumer reads.
/// </summary>
/// <typeparam name="TEvent">The type of an event.</typeparam>
/// <remarks>
/// <para><see cref="IDeviceOperationRunner"/> opens a stream. The events arrive whether or not they are read: the buffer holds at most <see cref="DeviceStreamOptions.Capacity"/> of them, and <see cref="DeviceStreamOptions.OverflowPolicy"/> says what happens to one more. Disposing the stream stops the events; those already in the buffer can still be read.</para>
/// </remarks>
[Experimental("GBNP0004", Message = "Operation streams are experimental and may change in a minor release.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "A stream of events, as an asynchronous stream of the language is; it is no System.IO.Stream.")]
public sealed class DeviceEventStream<TEvent> : IAsyncDisposable
{
	private readonly Channel<TEvent> _buffer;

	private readonly bool _failsWhenFull;

	// Owned: its token is the one the events were asked for with, so canceling it stops the source.
	private readonly CancellationTokenSource _cancellation;

	private readonly Func<Exception?, ValueTask<Exception?>> _ended;

	private readonly Action? _delivered;

	private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly Lock _gate = new();

	private Task _canceling = Task.CompletedTask;

	private Task _pump = Task.CompletedTask;

	private bool _released;

	// Whoever ends the stream first decides how it ended.
	private int _end = (int)StreamEnd.Open;

	private int _read;

	private long _eventCount;

	private long _droppedCount;

	private DeviceEventStream(DeviceStreamOptions options, CancellationTokenSource cancellation, Func<Exception?, ValueTask<Exception?>> ended, Action? delivered)
	{
		_delivered = delivered;
		_failsWhenFull = options.OverflowPolicy == DeviceStreamOverflowPolicy.Fail;
		_buffer = Channel.CreateBounded<TEvent>(
			new BoundedChannelOptions(options.Capacity) { FullMode = _failsWhenFull ? BoundedChannelFullMode.Wait : BoundedChannelFullMode.DropOldest },
			dropped => _ = Interlocked.Increment(ref _droppedCount));
		_cancellation = cancellation;
		_ended = ended;

		// A stream that nothing reads would otherwise report its failure as unobserved.
		_ = _buffer.Reader.Completion.ContinueWith(
			static completed => _ = completed.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	private enum StreamEnd
	{
		Open,
		Source,
		Disposed,
		Overflow,
		Idle,
	}

	/// <summary>Gets a task that ends when the stream has ended.</summary>
	/// <value>A task that completes when the device or the consumer ended the stream, that is canceled when the token the stream was opened with was canceled, and that fails with the classified failure otherwise.</value>
	public Task Completion => _completion.Task;

	/// <summary>Gets the number of events the stream has given to its consumer.</summary>
	/// <value>Zero for a stream that nothing was read from.</value>
	public long EventCount => Interlocked.Read(ref _eventCount);

	/// <summary>Gets the number of events that were dropped because the buffer was full.</summary>
	/// <value>Zero unless the policy of the stream is <see cref="DeviceStreamOverflowPolicy.DropOldest"/>.</value>
	public long DroppedCount => Interlocked.Read(ref _droppedCount);

	/// <summary>Reads the events in the order they arrived, until the stream ends.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The events. A stream that failed throws its failure after the events that arrived before it.</returns>
	/// <exception cref="InvalidOperationException">Thrown by the enumeration when the events of the stream were already read: a stream has one consumer.</exception>
	/// <remarks>Canceling the token ends the read and leaves the stream open.</remarks>
	public async IAsyncEnumerable<TEvent> ReadAllAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
	{
		if (Interlocked.Exchange(ref _read, 1) != 0)
		{
			throw new InvalidOperationException("The events of a stream are read once.");
		}

		await foreach (TEvent item in _buffer.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
		{
			_ = Interlocked.Increment(ref _eventCount);
			_delivered?.Invoke();
			yield return item;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (TryEnd(StreamEnd.Disposed))
		{
			Cancel();
		}

		await _pump.ConfigureAwait(false);
	}

	/// <summary>Starts a stream of events that were asked for with the token of <paramref name="cancellation"/>.</summary>
	/// <param name="events">The events of the source. The source has to stop when its token is canceled: the disposal of the stream waits for it.</param>
	/// <param name="options">The buffer and the idle limit.</param>
	/// <param name="cancellation">Cancels the source. The stream disposes it when it has ended.</param>
	/// <param name="timeProvider">The clock of the idle limit.</param>
	/// <param name="ended">Runs once when the source has stopped, before <see cref="Completion"/> ends, with the failure of the stream or <see langword="null"/>. Answers the failure the stream reports. It must not dispose the stream.</param>
	/// <param name="delivered">Runs for each event the consumer gets, before it gets it, or <see langword="null"/>.</param>
	/// <returns>The stream, whose events are being read from the source.</returns>
	internal static DeviceEventStream<TEvent> Start(
		IAsyncEnumerable<TEvent> events,
		DeviceStreamOptions options,
		CancellationTokenSource cancellation,
		TimeProvider timeProvider,
		Func<Exception?, ValueTask<Exception?>> ended,
		Action? delivered = null)
	{
		DeviceEventStream<TEvent> stream = new(options, cancellation, ended, delivered);
		stream._pump = Task.Run(() => stream.PumpAsync(events, options.IdleTimeout, timeProvider), CancellationToken.None);
		return stream;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every failure of the source and of the end callback is the failure of the stream; none may be left on the pump task.")]
	private async Task PumpAsync(IAsyncEnumerable<TEvent> events, TimeSpan? idleTimeout, TimeProvider timeProvider)
	{
		Exception? failure = null;
		try
		{
			await ReadSourceAsync(events, idleTimeout, timeProvider, _cancellation.Token).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			failure = exception;
		}

		_ = TryEnd(StreamEnd.Source);
		failure = (StreamEnd)Volatile.Read(ref _end) switch
		{
			StreamEnd.Disposed => null,
			StreamEnd.Overflow => new DeviceOutputLimitExceededException("The buffer of the stream is full: its events arrive faster than they are read."),
			StreamEnd.Idle => new DeviceReadTimeoutException("No event arrived within the idle timeout of the stream."),

			// A source may end normally, or fail with an exception of its own, when it is canceled.
			_ when _cancellation.IsCancellationRequested => new OperationCanceledException(_cancellation.Token),
			_ => failure,
		};

		await ReleaseAsync().ConfigureAwait(false);

		try
		{
			failure = await _ended(failure).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			failure = exception;
		}

		_ = _buffer.Writer.TryComplete(failure);
		switch (failure)
		{
			case null:
				_completion.SetResult();
				break;
			case OperationCanceledException canceled:
				_completion.SetCanceled(canceled.CancellationToken);
				break;
			default:
				_completion.SetException(failure);
				_ = _completion.Task.Exception;
				break;
		}
	}

	private async Task ReadSourceAsync(IAsyncEnumerable<TEvent> events, TimeSpan? idleTimeout, TimeProvider timeProvider, CancellationToken cancellationToken)
	{
		using CancellationTokenSource? idle = idleTimeout is null ? null : new CancellationTokenSource(Timeout.InfiniteTimeSpan, timeProvider);
		using CancellationTokenRegistration onIdle = idle?.Token.Register(OnIdle) ?? default;
		idle?.CancelAfter(idleTimeout.GetValueOrDefault());

		await foreach (TEvent item in events.WithCancellation(cancellationToken).ConfigureAwait(false))
		{
			idle?.CancelAfter(idleTimeout.GetValueOrDefault());
			if (Volatile.Read(ref _end) != (int)StreamEnd.Open)
			{
				break;
			}

			// With DropOldest the write always succeeds.
			if (!_buffer.Writer.TryWrite(item) && _failsWhenFull)
			{
				if (TryEnd(StreamEnd.Overflow))
				{
					Cancel();
				}

				break;
			}
		}
	}

	private void OnIdle()
	{
		if (TryEnd(StreamEnd.Idle))
		{
			Cancel();
		}
	}

	private bool TryEnd(StreamEnd end) => Interlocked.CompareExchange(ref _end, (int)end, (int)StreamEnd.Open) == (int)StreamEnd.Open;

	private void Cancel()
	{
		// CancelAsync runs the callbacks of the source on the pool, so nothing of the source runs under the gate.
		lock (_gate)
		{
			if (!_released)
			{
				_canceling = _cancellation.CancelAsync();
			}
		}
	}

	private async Task ReleaseAsync()
	{
		Task canceling;
		lock (_gate)
		{
			_released = true;
			canceling = _canceling;
		}

		// A cancellation callback of the source that fails does not change how the stream ended.
		await canceling.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		_cancellation.Dispose();
	}
}
