// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The ways in which <see cref="FaultyLeaseCoordinator"/> breaks the lease coordinator contract.
/// </summary>
internal enum LeaseFault
{
	/// <summary>The coordinator behaves like the in-process coordinator.</summary>
	None = 0,

	/// <summary>The coordinator grants more slots than the capacity of the request allows.</summary>
	GrantsBeyondCapacity,

	/// <summary>The coordinator compares keys with their case, so one device can be reached twice by spelling.</summary>
	CaseSensitiveKeys,

	/// <summary>The coordinator counts every device as one.</summary>
	OneKeyForAllDevices,

	/// <summary>The coordinator gives every grant the same fencing token.</summary>
	ConstantFenceToken,

	/// <summary>The coordinator ends a wait that ran out with another exception than <see cref="DeviceBusyException"/>.</summary>
	ThrowsInsteadOfBusy,

	/// <summary>The coordinator stops waiting when the caller cancels but lets the abandoned request take a slot that nobody releases.</summary>
	LeaksOnCancellation,

	/// <summary>The coordinator does not look at a token that was cancelled before the call.</summary>
	IgnoresACancelledTokenOnEntry,

	/// <summary>The coordinator ends a lease when its time-to-live runs out, and cancels its lost token, although it says it does neither.</summary>
	ExpiresAfterTheTtl,

	/// <summary>The coordinator answers a null request with a lease.</summary>
	AcceptsANullRequest,

	/// <summary>The coordinator answers a request that is not valid with a lease.</summary>
	AcceptsAnInvalidRequest,

	/// <summary>The coordinator reports every device busy.</summary>
	AlwaysBusy,

	/// <summary>The coordinator refuses a request that carries a time-to-live other than the default.</summary>
	RejectsANonDefaultTtl,

	/// <summary>The coordinator treats the failure policy as a part of the key, so the policy changes which slots a request competes for.</summary>
	FailurePolicyChangesTheKey,

	/// <summary>The coordinator grants a lease for the number of slots the request asks for without taking them from the capacity.</summary>
	GrantsSlotsWithoutTakingThem,

	/// <summary>The coordinator keeps the capacity of the first request for a key for good, so the capacity of a later request does not count after every lease of the key was released.</summary>
	RemembersTheFirstCapacity,

	/// <summary>The coordinator turns an infinite wait limit into no wait at all, so a request that has to wait is refused as busy at once.</summary>
	GivesUpAtOnceOnAnInfiniteWait,

	/// <summary>The coordinator takes the slots of a request for several slots one at a time and gives the ones it holds back when the rest does not come soon, so of two such requests neither gets its slots while the other holds half of them.</summary>
	TakesTheSlotsOfAPairOneAtATime,
}

/// <summary>
/// The in-process coordinator with one fault added, to show that the contract suite fails for a coordinator that breaks a clause, and that it names the scenario.
/// </summary>
/// <param name="fault">The fault.</param>
/// <param name="timeProvider">The clock of the in-process coordinator underneath.</param>
internal sealed class FaultyLeaseCoordinator(LeaseFault fault, TimeProvider timeProvider) : IDeviceLeaseCoordinator
{
	private readonly InProcessDeviceLeaseCoordinator _inner = new(timeProvider);

	// How long, in real time, a request that holds some of its slots waits for the others before it gives them back (TakesTheSlotsOfAPairOneAtATime).
	private static readonly TimeSpan _patience = TimeSpan.FromMilliseconds(250);

	private readonly ConcurrentDictionary<string, int> _capacities = new(StringComparer.OrdinalIgnoreCase);

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the lease and disposes it.")]
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		if (fault == LeaseFault.AlwaysBusy)
		{
			throw new DeviceBusyException("Every device is busy.");
		}

		if (request is null)
		{
			return fault == LeaseFault.AcceptsANullRequest ? Unchecked() : throw new ArgumentNullException(nameof(request));
		}

		if (fault == LeaseFault.AcceptsAnInvalidRequest && request.Validate().Count > 0)
		{
			return Unchecked();
		}

		if (fault == LeaseFault.RejectsANonDefaultTtl && request.Ttl != DeviceLeaseRequest.DefaultTtl)
		{
			throw new ArgumentException("The time-to-live is not accepted.", nameof(request));
		}

		if (fault == LeaseFault.TakesTheSlotsOfAPairOneAtATime && request.Slots > 1)
		{
			return await AcquireOneAtATimeAsync(request, cancellationToken).ConfigureAwait(false);
		}

		DeviceLeaseRequest mapped = fault switch
		{
			LeaseFault.GrantsBeyondCapacity => request with { Capacity = 1_000 },
			LeaseFault.CaseSensitiveKeys => request with { Key = request.Key + "#" + CaseShape(request.Key) },
			LeaseFault.OneKeyForAllDevices => request with { Key = "one-device" },
			LeaseFault.FailurePolicyChangesTheKey => request with { Key = request.Key + "#" + request.FailurePolicy },
			LeaseFault.GrantsSlotsWithoutTakingThem => request with { Slots = 1 },
			LeaseFault.RemembersTheFirstCapacity => request with { Capacity = _capacities.GetOrAdd(request.Key, request.Capacity) },
			LeaseFault.GivesUpAtOnceOnAnInfiniteWait when request.WaitTimeout == Timeout.InfiniteTimeSpan => request with { WaitTimeout = TimeSpan.Zero },
			_ => request,
		};

		if (fault == LeaseFault.LeaksOnCancellation)
		{
			// The caller's token only ends the wait of the caller; the request itself goes on and takes the slot.
			return await _inner.AcquireAsync(mapped, CancellationToken.None).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		DeviceLease lease;
		try
		{
			lease = await _inner.AcquireAsync(mapped, fault == LeaseFault.IgnoresACancelledTokenOnEntry && cancellationToken.IsCancellationRequested ? CancellationToken.None : cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceBusyException busy) when (fault == LeaseFault.ThrowsInsteadOfBusy)
		{
			throw new InvalidOperationException("The device did not become free.", busy);
		}

		if (fault == LeaseFault.GrantsSlotsWithoutTakingThem)
		{
			return new DeviceLease(lease.Key, request.Slots, lease.FenceToken, lease.DisposeAsync, lease.LostToken);
		}

		return fault switch
		{
			LeaseFault.ConstantFenceToken => new DeviceLease(lease.Key, lease.Slots, 7, lease.DisposeAsync, lease.LostToken),
			LeaseFault.ExpiresAfterTheTtl => Expiring(lease, request.Ttl),
			_ => lease,
		};
	}

	// Takes one slot with a request for one slot, then the next ones with a short patience: the coordinator that holds half of a pair does not wait for ever for the other half, it gives back what it holds and reports the
	// device busy, as a request that cannot be granted. A cancellation by the caller is still a cancellation.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases that are taken are disposed when the request fails, and by the lease that is returned.")]
	private async ValueTask<DeviceLease> AcquireOneAtATimeAsync(DeviceLeaseRequest request, CancellationToken cancellationToken)
	{
		DeviceLeaseRequest single = request with { Slots = 1 };
		List<DeviceLease> held = [];
		try
		{
			for (int slot = 0; slot < request.Slots; slot++)
			{
				using CancellationTokenSource giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				if (slot > 0)
				{
					giveUp.CancelAfter(_patience);
				}

				try
				{
					held.Add(await _inner.AcquireAsync(single, giveUp.Token).ConfigureAwait(false));
				}
				catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
				{
					throw new DeviceBusyException("The rest of the slots did not come.");
				}
			}
		}
		catch
		{
			await ReleaseAsync(held).ConfigureAwait(false);
			throw;
		}

		return new DeviceLease(held[0].Key, held.Count, held[0].FenceToken, () => ReleaseAsync(held), held[0].LostToken);
	}

	private static async ValueTask ReleaseAsync(List<DeviceLease> leases)
	{
		foreach (DeviceLease lease in leases)
		{
			await lease.DisposeAsync().ConfigureAwait(false);
		}
	}

	private static DeviceLease Unchecked() => new("unchecked", 1, 1, static () => ValueTask.CompletedTask);

	// Spells the case of the letters of a key, so that two spellings of one key give two different keys.
	private static string CaseShape(string key) => string.Concat(key.Select(static letter => char.IsUpper(letter) ? 'U' : 'l'));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease owns the source and the timer and disposes them when it is released.")]
	[SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "The release of the in-process lease is synchronous, so the task is complete when the call returns, and a timer callback cannot await it.")]
	private DeviceLease Expiring(DeviceLease lease, TimeSpan ttl)
	{
		CancellationTokenSource lost = new();
		ITimer timer = timeProvider.CreateTimer(
			_ =>
			{
				lost.Cancel();
				_ = lease.DisposeAsync();
			},
			null,
			ttl,
			Timeout.InfiniteTimeSpan);
		return new DeviceLease(
			lease.Key,
			lease.Slots,
			lease.FenceToken,
			async () =>
			{
				await timer.DisposeAsync().ConfigureAwait(false);
				await lease.DisposeAsync().ConfigureAwait(false);
				lost.Dispose();
			},
			lost.Token);
	}
}
