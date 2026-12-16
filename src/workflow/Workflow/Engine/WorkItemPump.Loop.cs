// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkItemPump<T>
{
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
