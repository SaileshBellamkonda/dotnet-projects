// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// A concurrency-gated fetch/dispatch loop: repeatedly fetches work items and processes each one, up to
/// <see cref="MaxConcurrentWorkItems"/> concurrently, across <see cref="DispatcherCount"/> independent fetch loops.
/// </summary>
/// <remarks>
/// The concurrency-gate mechanics are deliberately boring (boring correctness wins). <typeparamref name="T"/> is
/// constrained to <see langword="class"/> so a missing work item is representable as <see langword="null"/> rather than an <c>EqualityComparer</c> check
/// against <c>default(T)</c>; backoff/drain delays are driven by an injectable <see cref="System.TimeProvider"/>
/// rather than a bare <see cref="Task.Delay(TimeSpan)"/>; and every extensibility hook (<see cref="ReleaseWorkItem"/>,
/// <see cref="AbandonWorkItem"/>, the two backoff-second providers) is an <see langword="init"/>-only property
/// rather than a mutable field.
/// </remarks>
/// <remarks>
/// The one correctness rule the pump must preserve exactly: the concurrency slot acquired before a
/// fetch is released on <em>every</em> path that does not hand the fetched work item to
/// <see cref="ProcessWorkItemAsync"/> — an idle (<see langword="null"/>) fetch, a throwing fetch, and a fetch that
/// races a concurrent <see cref="StopAsync"/> and returns a real item after shutdown all release the slot
/// themselves; only a successful hand-off to processing defers the release to that work item's own completion.
/// Getting this wrong silently starves the pump after <see cref="MaxConcurrentWorkItems"/> idle polls, with no
/// error anywhere — see <c>WorkItemPumpTests</c>' <c>IdleFetches_DoNotStarveConcurrency</c> and
/// <c>ThrowingFetch_DoesNotStarveConcurrency</c>.
/// </remarks>
/// <remarks>
/// A second correctness rule, specific to a stop/restart cycle: every dispatch loop and every in-flight work item
/// closes over the exact <see cref="SemaphoreSlim"/> and shutdown/abort <see cref="CancellationToken"/>s that were
/// current at the moment it was launched — never the mutable <see cref="_concurrencyGate"/>/<see cref="_shutdownSource"/>/
/// <see cref="_abortSource"/> fields, which <see cref="StartAsync"/> replaces on every (re)start. Reading those
/// fields at release time instead of threading the captured instances through as parameters would let a straggler
/// from a previous generation release a permit against a semaphore it never acquired one from (disposed, or worse,
/// the new generation's) — silently over-permitting concurrency past <see cref="MaxConcurrentWorkItems"/>. The
/// loop's own exit condition is symmetric: it checks its captured <c>shutdownToken</c>, not the shared,
/// freely-mutable <c>isStarted</c> flag, so a straggling loop from a stopped generation can never be
/// un-cancelled by a later restart and spin forever. The abort token follows the identical rule for the same
/// reason, one level down: an in-flight <c>process</c> call from a stopped generation must never observe a later
/// generation's abort (or lack of one).
/// </remarks>
/// <remarks>
/// A third rule, about the end of a generation: a graceful <see cref="StopAsync"/> does not return before every
/// dispatch loop has exited and every in-flight work item has finished, its release and abandon hooks included, so
/// disposing the pump right after it is safe, but a forced stop (or a graceful one that outran
/// <see cref="GracefulStopTimeout"/>) does not wait for a loop or work item that is still unwinding, and
/// <see cref="StartAsync"/> and <see cref="Dispose"/> dispose the generation's semaphore and token sources
/// regardless. A loop or work item that outlives them therefore tolerates the disposed semaphore it acquired a slot
/// from — there is nothing left to release the slot into — instead of faulting, which would skip its release and
/// abandon hooks and log a critical failure for what is an ordinary shutdown.
/// </remarks>
/// <remarks>
/// Observability arrives through <see langword="init"/>-only properties rather than constructor parameters, which
/// is what let it be added without changing the constructor: <see cref="Logger"/> and
/// <see cref="Meter"/> both default to a no-op, so a caller that configures neither pays nothing. Tracing
/// lands on the same seam.
/// </remarks>
/// <typeparam name="T">The work item type this pump fetches and processes.</typeparam>
public sealed class WorkItemPump<T> : IDisposable
	where T : class
{
	private const int DEFAULT_MAX_CONCURRENT_WORK_ITEMS = 20;
	private const int DEFAULT_DISPATCHER_COUNT = 1;
	private const int CONCURRENCY_WAIT_SECONDS = 5;
	private const int DRAIN_POLL_MILLISECONDS = 50;

	private readonly string _name;
	private readonly Func<T, string> _identify;
	private readonly Func<TimeSpan, CancellationToken, Task<T?>> _fetch;
	private readonly Func<T, CancellationToken, Task> _process;
	private readonly SemaphoreSlim _lifecycleLock = new(1, 1);

	private SemaphoreSlim? _concurrencyGate;
	private CancellationTokenSource? _shutdownSource;
	private CancellationTokenSource? _abortSource;
	private Task[] _loopTasks = [];
	private volatile int _activeWorkItems;
	private volatile bool _isStarted;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="WorkItemPump{T}"/> class.</summary>
	/// <param name="name">A name identifying this pump for logging and diagnostics.</param>
	/// <param name="identify">Derives a short, loggable identifier from a fetched work item.</param>
	/// <param name="fetch">Fetches the next work item, waiting up to the given timeout; returns <see langword="null"/> if none is available.</param>
	/// <param name="process">Processes one fetched work item to completion.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="identify"/>, <paramref name="fetch"/>, or <paramref name="process"/> is <see langword="null"/>.</exception>
	/// <remarks>Equivalent to the other constructor with a <c>process</c> delegate that ignores the abort token it passes — for a caller with nothing that needs to observe it.</remarks>
	public WorkItemPump(
		string name,
		Func<T, string> identify,
		Func<TimeSpan, CancellationToken, Task<T?>> fetch,
		Func<T, Task> process)
		: this(name, identify, fetch, WrapLegacyProcess(process))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkItemPump{T}"/> class, whose <paramref name="process"/> delegate observes an abort token.</summary>
	/// <param name="name">A name identifying this pump for logging and diagnostics.</param>
	/// <param name="identify">Derives a short, loggable identifier from a fetched work item.</param>
	/// <param name="fetch">Fetches the next work item, waiting up to the given timeout; returns <see langword="null"/> if none is available.</param>
	/// <param name="process">
	/// Processes one fetched work item to completion, observing a token cancelled on a forced <see cref="StopAsync"/>,
	/// a graceful one that outran <see cref="GracefulStopTimeout"/> or its own caller's token, or a lease-loss
	/// callback a caller wires up externally (e.g. a dispatcher's <c>LockRenewalLoop.onLeaseLost</c>).
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="identify"/>, <paramref name="fetch"/>, or <paramref name="process"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An <see cref="OperationCanceledException"/> this token itself caused is treated as "told to stop," not a
	/// failure: <see cref="ProcessWorkItemAsync"/> releases the work item instead of abandoning it, and applies no
	/// backoff penalty — see that method's own remarks.
	/// </remarks>
	public WorkItemPump(
		string name,
		Func<T, string> identify,
		Func<TimeSpan, CancellationToken, Task<T?>> fetch,
		Func<T, CancellationToken, Task> process)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(identify);
		ArgumentNullException.ThrowIfNull(fetch);
		ArgumentNullException.ThrowIfNull(process);

		this._name = name;
		this._identify = identify;
		this._fetch = fetch;
		this._process = process;
	}

	private static Func<T, CancellationToken, Task> WrapLegacyProcess(Func<T, Task> process)
	{
		ArgumentNullException.ThrowIfNull(process);
		return (item, _) => process(item);
	}

	/// <summary>Gets the maximum number of work items this pump processes concurrently, across all dispatch loops.</summary>
	public int MaxConcurrentWorkItems { get; init; } = DEFAULT_MAX_CONCURRENT_WORK_ITEMS;

	/// <summary>Gets the number of independent fetch/dispatch loops this pump runs.</summary>
	public int DispatcherCount { get; init; } = DEFAULT_DISPATCHER_COUNT;

	/// <summary>Gets the hook invoked to hand a fetched work item back to its source without processing it — a graceful-shutdown race, or an abandoned work item after processing.</summary>
	public Func<T, Task>? ReleaseWorkItem { get; init; }

	/// <summary>Gets the hook invoked when a work item's processing fails, before <see cref="ReleaseWorkItem"/>.</summary>
	public Func<T, Task>? AbandonWorkItem { get; init; }

	/// <summary>Gets the function computing how many seconds to back off after a fetch failure. Defaults to always returning zero.</summary>
	public Func<Exception, int> GetFetchBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the function computing how many seconds to back off after a processing failure. Defaults to always returning zero.</summary>
	public Func<Exception, int> GetProcessBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the longest a single dispatch loop's own backoff delay is allowed to grow to. Defaults to one minute.</summary>
	/// <remarks>
	/// Scoped per loop, not pump-wide — see <see cref="LoopBackoff"/>. Each loop's delay doubles on a further
	/// backoff-worthy failure, up to this ceiling, and resets to zero on a success.
	/// </remarks>
	public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets the timeout passed to <c>fetch</c> on every call.</summary>
	public TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time <see cref="StopAsync"/> waits for in-flight work to finish when <c>forced</c> is <see langword="false"/>.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the time provider driving every backoff and drain-poll delay. Defaults to <see cref="System.TimeProvider.System"/>.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger this pump reports fetch/process failures and fatal loop termination to. Defaults to a no-op logger.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets the meter this pump publishes its fetch, in-flight and abandon metrics to. Defaults to the shared core meter.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets the instrument set for <see cref="Meter"/>, materialized on first use.</summary>
	/// <remarks>
	/// Never in the constructor: <see cref="Meter"/> is <see langword="init"/>-only and is therefore set
	/// <em>after</em> the constructor runs, so building eagerly would silently capture the default. The race between
	/// two first readers is benign — <see cref="EngineMetrics.For"/> returns the same cached instance either way.
	/// </remarks>
	private EngineMetrics Metrics => field ??= EngineMetrics.For(Meter);

	/// <summary>Gets a value indicating whether this pump's dispatch loops are currently running.</summary>
	/// <remarks>
	/// A point-in-time observation, not a synchronization primitive: it can go stale the instant it is read, so it
	/// is for diagnostics and assertions, never for deciding whether to call <see cref="StartAsync"/>.
	/// </remarks>
	internal bool IsRunning => _isStarted;

	/// <summary>Starts <see cref="DispatcherCount"/> independent fetch/dispatch loops.</summary>
	/// <param name="cancellationToken">A token to observe while acquiring the internal start lock.</param>
	/// <returns>A task that completes once every loop has been launched.</returns>
	/// <exception cref="InvalidOperationException">Two callers raced to start this pump concurrently.</exception>
	/// <remarks>
	/// Cancellation is only honored while waiting for the internal start lock — once a loop has launched, only
	/// <see cref="StopAsync"/> stops it. A call made strictly after a prior call has already fully completed is a
	/// silent no-op, not a throw — the exception guards only the narrow window where two callers both observe this
	/// pump as not-yet-started before either acquires the internal lock.
	/// </remarks>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (_isStarted)
		{
			return;
		}

		await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (_isStarted)
			{
				throw new InvalidOperationException($"WorkItemPump '{_name}' has already been started.");
			}

			_concurrencyGate?.Dispose();
			SemaphoreSlim gate = new(MaxConcurrentWorkItems);
			_concurrencyGate = gate;

			_shutdownSource?.Dispose();
			CancellationTokenSource shutdown = new();
			_shutdownSource = shutdown;

			_abortSource?.Dispose();
			CancellationTokenSource abort = new();
			_abortSource = abort;

			_isStarted = true;

			// Kept, per generation, so a graceful stop can wait for the loops to exit. Replaced on every restart, like
			// the gate and the token sources: a loop of an earlier generation is no one's to wait for any more.
			Task[] loopTasks = new Task[DispatcherCount];
			for (int i = 0; i < loopTasks.Length; i++)
			{
				Task loopTask = Task.Run(() => RunDispatchLoopAsync(gate, shutdown.Token, abort.Token), CancellationToken.None);
				_ = loopTask.ContinueWith(
					FaultedDispatchLoopContinuation,
					this,
					CancellationToken.None,
					TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
					TaskScheduler.Default);
				loopTasks[i] = loopTask;
			}

			_loopTasks = loopTasks;
		}
		finally
		{
			_lifecycleLock.Release();
		}
	}

	/// <summary>Stops every running fetch/dispatch loop.</summary>
	/// <param name="forced"><see langword="true"/> to abort in-flight work items immediately rather than waiting for them to finish processing; <see langword="false"/> to wait until they finish or <see cref="GracefulStopTimeout"/> elapses, then abort whatever is still running.</param>
	/// <param name="cancellationToken">A token to observe while acquiring the internal stop lock and while waiting for a graceful drain — firing it early escalates to an abort exactly like <see cref="GracefulStopTimeout"/> elapsing does.</param>
	/// <returns>A task that completes once every loop has been told to stop fetching new work and, when <paramref name="forced"/> is <see langword="false"/>, every loop has exited and in-flight work has drained, been aborted after <see cref="GracefulStopTimeout"/>, or been aborted because <paramref name="cancellationToken"/> fired first.</returns>
	/// <remarks>
	/// A no-op if this pump was never started, or if it has already been stopped. Holds the internal stop lock for
	/// the whole graceful drain, so a concurrent <see cref="StartAsync"/> call blocks (rather than throwing or
	/// returning early) until this call finishes — a deliberate trade-off, not a missed cancellation path.
	/// <para>
	/// A graceful stop returns only once the dispatch loops have exited and each in-flight work item has finished
	/// with its release and abandon hooks, which makes <see cref="Dispose"/> right after it safe: nothing is left
	/// unwinding against the pump's disposed semaphore and token sources. The wait for the loops runs alongside the
	/// drain and shares its <see cref="GracefulStopTimeout"/> and its token, so a stop never lasts longer than
	/// <see cref="GracefulStopTimeout"/>: a loop whose fetch ignores the shutdown token, or a hook that hangs, is given
	/// up on when they run out, not waited for — but it can hold an otherwise idle stop for all of that time. A forced
	/// stop, whose point is to return without waiting, makes no such promise — a loop (or work item) may still be
	/// unwinding when it returns, which is why they tolerate a disposed pump.
	/// </para>
	/// <para>
	/// Aborting cancels the token every in-flight <c>process</c> call observes (see the abort-token constructor);
	/// a <c>process</c> that ignores it simply keeps running to completion regardless — abort is cooperative, not
	/// a hard kill.
	/// </para>
	/// </remarks>
	public async Task StopAsync(bool forced, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (!_isStarted)
		{
			return;
		}

		await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (!_isStarted)
			{
				return;
			}

			_isStarted = false;
			await _shutdownSource!.CancelAsync().ConfigureAwait(false);

			if (forced)
			{
				await _abortSource!.CancelAsync().ConfigureAwait(false);
			}
			else
			{
				// Started together, so both draw on the one GracefulStopTimeout: a stop lasts no longer than that, and
				// waiting for the loops does not eat into the time in-flight work is given.
				Task<bool> drain = DrainAsync(cancellationToken);
				await WaitForDispatchLoopsAsync(cancellationToken).ConfigureAwait(false);

				if (!await drain.ConfigureAwait(false))
				{
					// The graceful drain gave up — GracefulStopTimeout elapsed, or the caller's own token fired —
					// with work still in flight. Escalate to abort rather than silently leaving it running past a
					// stop the caller believes has already completed.
					await _abortSource!.CancelAsync().ConfigureAwait(false);
				}
			}
		}
		finally
		{
			_lifecycleLock.Release();
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Does not wait for anything: it cancels, then disposes what the current generation's loops and work items
	/// closed over. Call a graceful <see cref="StopAsync"/> first to have the loops exited by then; a pump disposed
	/// without it still shuts down cleanly, because whatever is left unwinding tolerates the disposal.
	/// </remarks>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		_shutdownSource?.Cancel();
		_abortSource?.Cancel();
		_lifecycleLock.Dispose();
		_concurrencyGate?.Dispose();
		_shutdownSource?.Dispose();
		_abortSource?.Dispose();

		GC.SuppressFinalize(this);
	}

	private static void FaultedDispatchLoopContinuation(Task task, object? state)
	{
		WorkItemPump<T> pump = (WorkItemPump<T>)state!;
		EngineLog.PumpLoopTerminated(pump.Logger, pump._name, task.Exception);
	}

	private static void FaultedProcessContinuation(Task task, object? state)
	{
		WorkItemPump<T> pump = (WorkItemPump<T>)state!;
		EngineLog.PumpProcessFailedOutsideHandling(pump.Logger, pump._name, task.Exception);
	}

	/// <summary>Polls <see cref="_activeWorkItems"/> down to zero — a work item counting until its last hook has run — in short steps bounded by <see cref="GracefulStopTimeout"/>.</summary>
	/// <returns><see langword="true"/> if every in-flight work item finished on its own; <see langword="false"/> if <see cref="GracefulStopTimeout"/> elapsed or <paramref name="cancellationToken"/> fired first, with work still in flight.</returns>
	/// <remarks>
	/// A short poll, not an event-driven wait: <see cref="_activeWorkItems"/> can cross zero many times across one
	/// pump's lifetime as load comes and goes, so a one-shot completion signal armed once per <see cref="StartAsync"/>
	/// would go stale after its first zero-crossing and report a false "drained" the next time this is called while
	/// a later item is genuinely still in flight. Polling sidesteps that without a lock-free multi-reset signal.
	/// </remarks>
	private async Task<bool> DrainAsync(CancellationToken cancellationToken)
	{
		TimeSpan remaining = GracefulStopTimeout;
		while (_activeWorkItems > 0 && remaining > TimeSpan.Zero)
		{
			TimeSpan step = TimeSpan.FromMilliseconds(Math.Min(DRAIN_POLL_MILLISECONDS, remaining.TotalMilliseconds));
			try
			{
				await Task.Delay(step, TimeProvider, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return _activeWorkItems == 0;
			}

			remaining -= step;
		}

		return _activeWorkItems == 0;
	}

	/// <summary>Waits, for at most <see cref="GracefulStopTimeout"/>, for every dispatch loop of the current generation to exit.</summary>
	/// <remarks>
	/// Gives up quietly — on the timeout, on <paramref name="cancellationToken"/>, or on a loop that faulted (it has
	/// exited all the same, and <see cref="FaultedDispatchLoopContinuation"/> has already reported it): a loop only
	/// outlasts a stop when its fetch ignores the shutdown token, and that is not something stopping can fix.
	/// Called with the lifecycle lock held, once the shutdown token has been cancelled.
	/// </remarks>
	private async Task WaitForDispatchLoopsAsync(CancellationToken cancellationToken)
	{
		try
		{
			await Task.WhenAll(_loopTasks).WaitAsync(GracefulStopTimeout, TimeProvider, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			// Timed out, cancelled or faulted: see the remarks.
		}
	}

	private async Task RunDispatchLoopAsync(SemaphoreSlim gate, CancellationToken shutdownToken, CancellationToken abortToken)
	{
		// One backoff per loop, not one per pump: see LoopBackoff's own remarks for why sharing this pump-wide
		// let one struggling loop throttle every other, healthy loop's fetch rate too.
		LoopBackoff backoff = new(MaxBackoff);

		while (!shutdownToken.IsCancellationRequested)
		{
			bool concurrencySlotHeld = false;
			bool handedOffToProcessing = false;

			try
			{
				if (!await gate.WaitAsync(TimeSpan.FromSeconds(CONCURRENCY_WAIT_SECONDS), shutdownToken).ConfigureAwait(false))
				{
					// Every slot is busy; loop back around rather than blocking indefinitely, so shutdown stays responsive even at full concurrency.
					continue;
				}

				concurrencySlotHeld = true;

				T? workItem = null;

				// Timed from here, after the concurrency slot is held: the gate wait above blocks for up to
				// ConcurrencyWaitSeconds and folding that in would make every observation report the pump's own
				// saturation as store latency.
				long fetchStartedAt = TimeProvider.GetTimestamp();
				string? fetchOutcome = null;
				try
				{
					workItem = await _fetch(FetchTimeout, shutdownToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
				{
					// Shutdown requested mid-fetch — harmless; the loop condition ends the loop on the next check.
					// Recorded as its own outcome rather than as an idle poll: shutdown is not evidence of an idle
					// store, and folding it into `empty` inflates the idle-poll rate on every restart.
					fetchOutcome = EngineMetrics.FETCH_CANCELED;
				}
				catch (Exception exception) when (!exception.IsFatal())
				{
					// Not gated on `isStarted` the way the log below is: a failed fetch is a fact worth counting
					// whether or not it lands during shutdown, and the shutdown path has its own outcome above.
					fetchOutcome = EngineMetrics.FETCH_FAILED;
					if (_isStarted)
					{
						EngineLog.PumpFetchFailed(Logger, _name, exception);
						backoff.RecordFailure(GetFetchBackoffSeconds(exception));
					}
				}
				finally
				{
					// A work item that arrives after shutdown and is handed straight back below still counts as
					// claimed — the fetch did its job; the release is a separate fact.
					fetchOutcome ??= workItem is not null ? EngineMetrics.FETCH_CLAIMED : EngineMetrics.FETCH_EMPTY;
					Metrics.RecordFetch(_name, fetchOutcome, TimeProvider.GetElapsedTime(fetchStartedAt));
				}

				// A genuine fetch success — found work or not — is this loop's own evidence the store is healthy,
				// and clears its backoff outright. A cancellation proves nothing either way and is left untouched,
				// matching the failure branch above, which only touches the backoff while still started.
				if (fetchOutcome == EngineMetrics.FETCH_CLAIMED || fetchOutcome == EngineMetrics.FETCH_EMPTY)
				{
					backoff.RecordSuccess();
				}

				if (workItem is not null)
				{
					if (!_isStarted)
					{
						// Shutdown raced a successful fetch — hand the work item back instead of starting it.
						await SafeInvokeHookAsync(ReleaseWorkItem, workItem, SafeIdentify(workItem)).ConfigureAwait(false);
					}
					else
					{
						Interlocked.Increment(ref _activeWorkItems);
						Metrics.WorkItemStarted(_name);
						handedOffToProcessing = true;

						Task processTask = Task.Run(() => RunWorkItemAsync(workItem, gate, backoff, abortToken), CancellationToken.None);
						_ = processTask.ContinueWith(
							FaultedProcessContinuation,
							this,
							CancellationToken.None,
							TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
							TaskScheduler.Default);
					}
				}

				TimeSpan delay = backoff.CurrentDelay;
				if (delay > TimeSpan.Zero)
				{
					await Task.Delay(delay, TimeProvider, shutdownToken).ConfigureAwait(false);
				}
			}
			catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
			{
				// Shutdown requested while waiting for a concurrency slot or during a backoff delay.
			}
			catch (ObjectDisposedException) when (shutdownToken.IsCancellationRequested)
			{
				// The pump was disposed, or restarted, a moment after shutdown was requested — which both do first —
				// and this loop only now reached the gate. Same as the shutdown above: not a failure.
			}
			catch (Exception exception) when (!exception.IsFatal())
			{
				EngineLog.PumpLoopIterationFailed(Logger, _name, exception);

				try
				{
					await Task.Delay(TimeSpan.FromSeconds(CONCURRENCY_WAIT_SECONDS), TimeProvider, shutdownToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					// Shutdown requested during the backoff — exit promptly on the next loop check.
				}
			}
			finally
			{
				if (concurrencySlotHeld && !handedOffToProcessing)
				{
					ReleaseSlot(gate);
				}
			}
		}
	}

	/// <summary>Runs one fetched work item from its hand-off to its last hook, counting it as in flight for exactly that long.</summary>
	/// <remarks>
	/// The count, and the in-flight gauge that mirrors it, falls only after <see cref="ProcessWorkItemAsync"/> has
	/// released the concurrency slot and run the abandon and release hooks — not when processing itself ends. A graceful
	/// stop waits on this count, and one that returned while the item was still giving back its slot or its claim would
	/// let the caller dispose the pump under it.
	/// </remarks>
	private async Task RunWorkItemAsync(T workItem, SemaphoreSlim gate, LoopBackoff backoff, CancellationToken abortToken)
	{
		try
		{
			await ProcessWorkItemAsync(workItem, gate, backoff, abortToken).ConfigureAwait(false);
		}
		finally
		{
			Interlocked.Decrement(ref _activeWorkItems);
			Metrics.WorkItemFinished(_name);
		}
	}

	/// <summary>Processes one fetched work item, releasing its concurrency slot when done and handling any resulting abandon/release.</summary>
	/// <remarks>
	/// An <see cref="OperationCanceledException"/> the given <paramref name="abortToken"/> itself caused is neither
	/// a success nor a failure: the work item is neither abandoned (which would apply a backoff penalty for a
	/// failure that never happened) nor recorded as failed — it falls straight through to the same unconditional
	/// <see cref="ReleaseWorkItem"/> call the success path also reaches, so it becomes immediately reclaimable.
	/// </remarks>
	private async Task ProcessWorkItemAsync(T workItem, SemaphoreSlim gate, LoopBackoff backoff, CancellationToken abortToken)
	{
		// Identified once here rather than at each log site below. Identifying runs a caller-supplied delegate of
		// unknown cost, and evaluating it as a log argument would run it whether or not the message is emitted.
		string workItemId = SafeIdentify(workItem);

		bool shouldAbandon = true;
		try
		{
			await _process(workItem, abortToken).ConfigureAwait(false);
			backoff.RecordSuccess();
			shouldAbandon = false;
		}
		catch (OperationCanceledException) when (abortToken.IsCancellationRequested)
		{
			shouldAbandon = false;
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			EngineLog.PumpProcessFailed(Logger, _name, workItemId, exception);
			backoff.RecordFailure(GetProcessBackoffSeconds(exception));
		}
		finally
		{
			try
			{
				ReleaseSlot(gate);
			}
			catch (SemaphoreFullException exception)
			{
				// An accounting bug in the pump itself, not a caller error — never expected in practice, but if it
				// happens, the hooks below must still run so the work item isn't stranded until its lease expires.
				EngineLog.PumpConcurrencyOverReleased(Logger, _name, workItemId, exception);
			}
		}

		if (shouldAbandon)
		{
			Metrics.WorkItemAbandoned(_name);
			await SafeInvokeHookAsync(AbandonWorkItem, workItem, workItemId).ConfigureAwait(false);
		}

		await SafeInvokeHookAsync(ReleaseWorkItem, workItem, workItemId).ConfigureAwait(false);
	}

	/// <summary>Gives a concurrency slot back to the gate it was acquired from, unless that gate has been disposed since.</summary>
	/// <param name="gate">The gate captured when the loop that acquired the slot was launched.</param>
	/// <remarks>
	/// A disposed gate means the pump was disposed, or restarted, while the loop or work item holding the slot was
	/// still unwinding (see the third rule in the class remarks). The slot has nowhere to go and nothing is waiting
	/// for it, so dropping it is the whole of the release; letting the exception out instead would fault the loop, or
	/// skip the release and abandon hooks of a work item that has already finished.
	/// </remarks>
	/// <exception cref="SemaphoreFullException"><paramref name="gate"/> was released more often than it was acquired.</exception>
	private static void ReleaseSlot(SemaphoreSlim gate)
	{
		try
		{
			gate.Release();
		}
		catch (ObjectDisposedException)
		{
			// Disposed along with its generation: see the remarks.
		}
	}

	private string SafeIdentify(T workItem)
	{
		try
		{
			return _identify(workItem);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			EngineLog.PumpIdentifyFailed(Logger, _name, exception);
			return "<unidentifiable>";
		}
	}

	private async Task SafeInvokeHookAsync(Func<T, Task>? hook, T workItem, string workItemId)
	{
		if (hook is null)
		{
			return;
		}

		try
		{
			await hook(workItem).ConfigureAwait(false);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			EngineLog.PumpReleaseHookFailed(Logger, _name, workItemId, exception);
		}
	}

}
