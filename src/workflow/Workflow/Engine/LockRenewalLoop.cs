// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The shared "renew a claimed work item's lease on a timer, until told to stop" loop used by every dispatcher
/// with a lease-aware provider hook.
/// </summary>
/// <remarks>
/// Extracted out of <see cref="WorkflowDispatcher"/> so
/// <c>StepDispatcher</c> can reuse the identical algorithm rather than a second, potentially-drifting
/// copy. The raw target is "time remaining on the lock, minus a safety margin,"
/// clamped to <c>[MinInterval, MaxInterval]</c> on the raw value directly, including when it is already negative
/// (a lock already inside its safety margin, or already expired) — a defensive
/// <c>Math.Max(TimeSpan.Zero, ...)</c> applied before the clamp would turn the floor into a busy-loop the moment a
/// lock is running late, deliberately not done here.
///
/// A fresh instance is constructed per dispatched batch (from whatever <see cref="TimeProvider"/>/interval
/// properties the owning dispatcher currently has, which may have been set via an object initializer that runs
/// after that dispatcher's constructor) rather than cached as a dispatcher-level field, specifically so
/// <c>ComputeDelay</c> — proven directly as a pure function by both dispatchers' unit tests, mirroring the
/// existing <c>WorkItemPumpTests</c> documented fake-clock-race-avoidance rationale — always reflects the
/// dispatcher's current configuration rather than a stale snapshot taken too early.
/// </remarks>
internal sealed class LockRenewalLoop
{
	private readonly string _dispatcherName;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger _logger;

	/// <summary>Initializes a new instance of the <see cref="LockRenewalLoop"/> class.</summary>
	/// <param name="dispatcherName">The owning dispatcher's name, included in log messages.</param>
	/// <param name="timeProvider">The time provider driving every delay and delay computation.</param>
	/// <param name="logger">The logger this loop reports non-fatal renewal failures and configuration warnings to.</param>
	public LockRenewalLoop(string dispatcherName, TimeProvider timeProvider, ILogger logger)
	{
		this._dispatcherName = dispatcherName;
		this._timeProvider = timeProvider;
		this._logger = logger;
	}

	/// <summary>Gets the minimum delay between successive renewal attempts.</summary>
	public TimeSpan MinInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the maximum delay between successive renewal attempts.</summary>
	public TimeSpan MaxInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how far ahead of a lock's expiry a renewal is attempted.</summary>
	public TimeSpan SafetyMargin { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the instrument set this loop records renewal outcomes on.</summary>
	/// <remarks>
	/// Supplied by the owning dispatcher rather than resolved here. This loop is rebuilt per dispatched batch (see
	/// the remarks above), so resolving a meter on construction would put a lookup on a per-batch path — and the
	/// dispatcher has already paid for it once.
	/// </remarks>
	public EngineMetrics Metrics { get; init; } = EngineMetrics.For(WorkflowEngineMeter.Instance);

	/// <summary>Computes the delay before the next renewal attempt, clamped to <c>[MinInterval, MaxInterval]</c>.</summary>
	/// <param name="lockedUntilUtc">The lock's current UTC expiry.</param>
	/// <returns>The computed delay.</returns>
	public TimeSpan ComputeDelay(DateTime lockedUntilUtc)
	{
		TimeSpan delay = lockedUntilUtc - _timeProvider.GetUtcNow().UtcDateTime - SafetyMargin;
		if (delay < MinInterval)
		{
			return MinInterval;
		}

		return delay > MaxInterval ? MaxInterval : delay;
	}

	/// <summary>Starts the renewal loop in the background, if this work item's lock has a finite expiry and a renewal hook was given.</summary>
	/// <param name="lockedUntilUtcAccessor">Reads the work item's current lock expiry, re-evaluated on every iteration since a successful renewal advances it.</param>
	/// <param name="itemId">The work item's identifier, included in log messages.</param>
	/// <param name="renew">Renews the work item's lock, or <see langword="null"/> if the owning dispatcher's provider has no lease to renew.</param>
	/// <param name="cancellationToken">Stops the loop when cancelled.</param>
	/// <param name="onLeaseLost">
	/// Invoked once, at most, if the lease is concluded lost — see <see cref="RunUntilCancelledAsync"/>'s remarks
	/// for what counts as lost. <see langword="null"/> if the caller has nothing that needs to react (the loop
	/// still stops either way; only the notification is optional).
	/// </param>
	/// <returns>The running loop task, or <see langword="null"/> if no renewal loop was started.</returns>
	[SuppressMessage("Roslynator", "RCS1210:Return Task.CompletedTask instead of returning default value", Justification = "Null here specifically means \"no renewal loop was started\" — distinct from an already-completed one — and callers' null-checks depend on that distinction.")]
	public Task? StartIfNeeded(Func<DateTime> lockedUntilUtcAccessor, string itemId, Func<CancellationToken, Task>? renew, CancellationToken cancellationToken, Action? onLeaseLost = null)
	{
		if (lockedUntilUtcAccessor() >= DateTime.MaxValue)
		{
			return null;
		}

		if (renew is null)
		{
			EngineLog.RenewalHookMissing(_logger, _dispatcherName, itemId);
			return null;
		}

		return Task.Run(() => RunUntilCancelledAsync(lockedUntilUtcAccessor, itemId, renew, onLeaseLost, cancellationToken), CancellationToken.None);
	}

	/// <summary>Renews a work item's lock on a timer until cancelled, the renewal hook keeps failing past the lock's own expiry, or a renewal declares the lease lost outright.</summary>
	/// <remarks>
	/// Two things conclude a lease is lost, not merely momentarily unrenewable: a declared
	/// <see cref="LeaseLostException"/> from <paramref name="renew"/> itself, or a renewal that keeps failing for
	/// any other reason once the lock's own expiry (<paramref name="lockedUntilUtcAccessor"/>) has already
	/// passed — at that point another worker may already hold the claim, so retrying is indistinguishable from
	/// racing it. Either way the loop records <see cref="EngineMetrics.RENEWAL_LOST"/>, invokes
	/// <paramref name="onLeaseLost"/>, and stops — unlike an ordinary <see cref="EngineMetrics.RENEWAL_FAILED"/>,
	/// which keeps retrying on the next interval.
	/// </remarks>
	private async Task RunUntilCancelledAsync(Func<DateTime> lockedUntilUtcAccessor, string itemId, Func<CancellationToken, Task> renew, Action? onLeaseLost, CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested)
		{
			TimeSpan delay = ComputeDelay(lockedUntilUtcAccessor());

			try
			{
				await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}

			if (cancellationToken.IsCancellationRequested)
			{
				return;
			}

			try
			{
				await renew(cancellationToken).ConfigureAwait(false);
				Metrics.RecordLockRenewal(_dispatcherName, EngineMetrics.RENEWAL_RENEWED);
			}
			catch (OperationCanceledException)
			{
				// Not counted either way: the loop was stopped, not the lease.
				return;
			}
			catch (LeaseLostException exception)
			{
				Metrics.RecordLockRenewal(_dispatcherName, EngineMetrics.RENEWAL_LOST);
				EngineLog.RenewalLost(_logger, _dispatcherName, itemId, exception);
				onLeaseLost?.Invoke();
				return;
			}
			catch (Exception exception) when (!exception.IsFatal())
			{
				if (_timeProvider.GetUtcNow().UtcDateTime >= lockedUntilUtcAccessor())
				{
					Metrics.RecordLockRenewal(_dispatcherName, EngineMetrics.RENEWAL_LOST);
					EngineLog.RenewalLost(_logger, _dispatcherName, itemId, exception);
					onLeaseLost?.Invoke();
					return;
				}

				Metrics.RecordLockRenewal(_dispatcherName, EngineMetrics.RENEWAL_FAILED);
				EngineLog.RenewalFailed(_logger, _dispatcherName, itemId, exception);
			}
		}
	}
}
