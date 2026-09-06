// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Runs the blocking teardown of a connection (channel, client, forwarded port, jump host) on the thread pool and waits for it
/// for a bounded time, so that a close that never returns cannot keep the caller, and the per-device slot it holds, forever.
/// </summary>
/// <remarks>
/// <para>
/// A library that closes a connection with blocking calls can deadlock when the server closes the channel at the same moment the client
/// disposes it: both threads wait for each other and neither ever returns. The helper guards every blocking teardown of a transport, because a
/// teardown that hangs on a blocked listener is not specific to one type. It is a minimal primitive for any transport whose close can block: the SSH package uses it through the same
/// public members as a transport written by a third party (the Telnet package, whose close waits for its receive loop only, bounds that wait itself).
/// </para>
/// <para>
/// A synchronous teardown (<see cref="RunAsync(Action)"/>) runs on its own thread-pool task. An asynchronous one
/// (<see cref="RunAsync(Func{Task})"/>) is started on the caller's thread, so it must not block before its first <see langword="await"/>
/// (a transport's own <c>DisposeAsync</c> moves the blocking release to the thread pool itself); one that finishes at once costs no timer, no
/// thread switch and no wait. The caller waits for the task on the <see cref="TimeProvider"/> of the
/// connection (so tests advance a fake clock instead of sleeping). When the time elapses the task is abandoned: the caller gets
/// <see langword="false"/> and one warning is logged (device host, port, and device type; nothing else). The abandoned task keeps running
/// (a blocked library call cannot be interrupted); whatever it throws later is swallowed inside the task itself, so it can never surface as an
/// unobserved task exception. Once a teardown has started, nothing here throws: a teardown that fails is treated as finished, because the failure carries no
/// information the caller can act on.
/// </para>
/// <para>
/// An abandoned teardown leaks the blocked thread-pool thread and the library's listener thread until the process ends. The connection itself
/// does not have to stay open with it: a <see cref="DisposalSequence"/> disposes the resources the blocked
/// teardown never reached (client, forwarded port, jump host client) from other threads, each on its own task, and a library normally closes
/// the TCP socket before its blocking wait. That is the price of not blocking the caller forever: a few leaked threads, not a leaked device slot or
/// device connection.
/// </para>
/// <para>
/// One closer serves one connection and is safe to use from any thread; several teardowns may run at once. It owns no resource and implements no disposal of its own.
/// </para>
/// </remarks>
public sealed class BoundedCloser
{
	private static readonly TimeSpan _maxLimit = TimeSpan.FromMilliseconds(int.MaxValue);

	private readonly TimeProvider _timeProvider;

	private readonly ILogger _logger;

	private readonly string _host;

	private readonly int _port;

	private readonly string _deviceType;

	private readonly Action<string>? _onAbandoned;

	private int _running;

	/// <summary>Initializes a new instance of the <see cref="BoundedCloser"/> class for the connection described by resolved options.</summary>
	/// <param name="options">The resolved connection options: the close limit, the clock, the logger, and the endpoint and device type named in the warning.</param>
	internal BoundedCloser(DeviceConnectionOptions options)
		: this(
			(options ?? throw new ArgumentNullException(nameof(options))).SessionCloseTimeout,
			options.TimeProvider,
			options.Logger,
			options.Host,
			options.Port,
			options.DeviceType,
			options.OnSessionCloseAbandoned)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="BoundedCloser"/> class.</summary>
	/// <param name="limit">The longest wait; a value that is not positive, or longer than <c>int.MaxValue</c> milliseconds, is replaced by the default close limit of 10 seconds.</param>
	/// <param name="timeProvider">The clock that measures the wait, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <param name="logger">The logger of the abandonment warning, or <see langword="null"/> for none.</param>
	/// <param name="host">The device host named in the warning.</param>
	/// <param name="port">The device port named in the warning.</param>
	/// <param name="deviceType">The device type named in the warning.</param>
	/// <param name="onAbandoned">The optional callback invoked with <paramref name="deviceType"/> when a teardown is abandoned (a transport passes <see cref="DeviceTransportRequest.OnSessionCloseAbandoned"/> so that the client counts it); a failure of the callback is ignored.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="host"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	public BoundedCloser(TimeSpan limit, TimeProvider? timeProvider, ILogger? logger, string host, int port, string deviceType, Action<string>? onAbandoned = null)
	{
		ArgumentNullException.ThrowIfNull(host);
		ArgumentNullException.ThrowIfNull(deviceType);

		Limit = limit > TimeSpan.Zero && limit <= _maxLimit ? limit : NetTillerOptions.DefaultSessionCloseTimeout;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = logger ?? NullLogger.Instance;
		_host = host;
		_port = port;
		_deviceType = deviceType;
		_onAbandoned = onAbandoned;
	}

	/// <summary>Gets the longest time a teardown is waited for.</summary>
	/// <value>A positive time span.</value>
	internal TimeSpan Limit { get; }

	/// <summary>Gets the number of teardowns started by this closer that have not finished yet (an abandoned one counts until it finally returns or fails).</summary>
	/// <value>Zero when nothing is running.</value>
	internal int RunningCount => Volatile.Read(ref _running);

	/// <summary>Runs a blocking teardown on the thread pool and waits for it at most the close limit.</summary>
	/// <param name="teardown">The teardown; it may block.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the teardown finished (or failed) in time, <see langword="false"/> when it was abandoned.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="teardown"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>This method is asynchronous; it takes no <see cref="CancellationToken"/> because a close is bounded by the close limit instead, and a close is never canceled.</para>
	/// <para>A failure of the teardown is swallowed: it counts as finished.</para>
	/// </remarks>
	public ValueTask<bool> RunAsync(Action teardown)
	{
		ArgumentNullException.ThrowIfNull(teardown);

		return WaitForAsync(Task.Run(
			() => RunGuardedAsync(() =>
			{
				teardown();
				return Task.CompletedTask;
			}),
			CancellationToken.None));
	}

	/// <summary>Starts an asynchronous teardown on the caller's thread and waits for it at most the close limit.</summary>
	/// <param name="teardown">The teardown; it must not block before its first <see langword="await"/> (use <see cref="RunAsync(Action)"/> for a blocking teardown).</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the teardown finished (or failed) in time, <see langword="false"/> when it was abandoned.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="teardown"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>This method is asynchronous; it takes no <see cref="CancellationToken"/> because a close is bounded by the close limit instead, and a close is never canceled.</para>
	/// <para>A teardown that finishes before its first wait completes the returned task synchronously, without a timer. A failure of the teardown is swallowed: it counts as finished.</para>
	/// </remarks>
	public ValueTask<bool> RunAsync(Func<Task> teardown)
	{
		ArgumentNullException.ThrowIfNull(teardown);

		return WaitForAsync(RunGuardedAsync(teardown));
	}

	private async ValueTask<bool> WaitForAsync(Task work)
	{
		if (work.IsCompleted)
		{
			// Finished before the first wait (the normal case): no timer is created on the clock of the connection.
			return true;
		}

		try
		{
			await work.WaitAsync(Limit, _timeProvider).ConfigureAwait(false);
			return true;
		}
		catch (TimeoutException)
		{
			// The task may have finished in the instant between the timer firing and this handler running: that is not an abandonment.
			if (work.IsCompleted)
			{
				return true;
			}

			ReportAbandoned();
			return false;
		}
	}

	/// <summary>Disposes resources in order on one thread-pool task, waiting for the whole sequence at most <see cref="Limit"/>.</summary>
	/// <param name="resources">The resources to dispose, in disposal order; <see langword="null"/> entries are skipped. A resource that throws does not stop the ones after it.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when every disposal finished in time, <see langword="false"/> when the sequence was abandoned.</returns>
	/// <remarks>When the sequence is abandoned, the resources after the one that blocked are disposed from other threads (see <see cref="DisposalSequence"/>), so they are not left open.</remarks>
	internal ValueTask<bool> DisposeAllAsync(params IEnumerable<IDisposable?> resources)
	{
		ArgumentNullException.ThrowIfNull(resources);

		return DisposeSequenceAsync(new DisposalSequence(resources));
	}

	private async ValueTask<bool> DisposeSequenceAsync(DisposalSequence sequence)
	{
		bool finished = await RunAsync(sequence.DisposeInOrder).ConfigureAwait(false);
		if (!finished)
		{
			_ = sequence.ForceCloseRemaining(this);
		}

		return finished;
	}

	/// <summary>Starts a blocking teardown on the thread pool and returns at once, without waiting and without a bound.</summary>
	/// <param name="teardown">The teardown; it may block.</param>
	/// <remarks>For a callback that must never block (a cancellation callback): the teardown's failures are swallowed inside its task.</remarks>
	internal void RunDetached(Action teardown)
	{
		ArgumentNullException.ThrowIfNull(teardown);

		_ = Task.Run(
			() => RunGuardedAsync(() =>
			{
				teardown();
				return Task.CompletedTask;
			}),
			CancellationToken.None);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Reporting is best effort: a failing callback must not turn an abandoned close into an exception.")]
	private void ReportAbandoned()
	{
		NetTillerLog.SessionCloseAbandoned(_logger, _host, _port, _deviceType, Limit.TotalSeconds);
		try
		{
			_onAbandoned?.Invoke(_deviceType);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A close must never throw, whether it is waited for or abandoned: an exception that escaped an abandoned task would become an unobserved task exception, and the failure carries no information the caller can act on.")]
	private async Task RunGuardedAsync(Func<Task> teardown)
	{
		_ = Interlocked.Increment(ref _running);
		try
		{
			await teardown().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
		finally
		{
			_ = Interlocked.Decrement(ref _running);
		}
	}

}
