// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The ways in which <see cref="FaultyLeaseStore"/> breaks the lease store contract.
/// </summary>
internal enum LeaseStoreFault
{
	/// <summary>The store behaves like the simple store.</summary>
	None = 0,

	/// <summary>The store answers every claim busy.</summary>
	AlwaysBusy,

	/// <summary>The store grants more slots than the capacity of the claim allows.</summary>
	GrantsBeyondCapacity,

	/// <summary>The store answers a claim for more slots than the capacity busy, instead of granting the capacity.</summary>
	RefusesMoreSlotsThanCapacity,

	/// <summary>The store grants the one slot that is free when a claim for several slots does not fit, instead of answering busy.</summary>
	GrantsPartOfAPair,

	/// <summary>The store keeps the capacity of the first claim for a key for good, so the capacity of a later claim does not count after every grant of the key was released.</summary>
	RemembersTheFirstCapacity,

	/// <summary>The store counts every device as one.</summary>
	OneKeyForAllDevices,

	/// <summary>The store gives every grant the same fencing token.</summary>
	ConstantFence,

	/// <summary>The store never lets a grant lapse, although it says it does.</summary>
	IgnoresTheTtl,

	/// <summary>The store does not look at a token that was cancelled before the call.</summary>
	IgnoresACancelledToken,

	/// <summary>The store answers a null claim.</summary>
	AcceptsANullClaim,

	/// <summary>The store answers a claim that is not valid.</summary>
	AcceptsAnInvalidClaim,

	/// <summary>The store answers every renewal with true, without extending anything.</summary>
	RenewsAlwaysTrue,

	/// <summary>The store ignores a release, so the slots stay taken until the grant lapses.</summary>
	ReleaseDoesNothing,

	/// <summary>The store frees every grant of the key when one of them is released.</summary>
	ReleaseFreesTheKey,

	/// <summary>The store accepts a null grant in a renewal and in a release.</summary>
	AcceptsANullGrant,

	/// <summary>The store looks at the room and takes it in two steps, so claims that arrive at the same time all find room and are all granted.</summary>
	OverGrantsUnderContention,

	/// <summary>The store gives the fencing token 0 to its first grant, which is the token of a lease that no store gave.</summary>
	FenceStartsAtZero,

	IgnoresTheKeySuffix,

	RefusesLongKeys,

	CutsKeys,
}

/// <summary>
/// The simple store with one fault added to it, to show that the contract suite fails for a store that breaks a clause, and that it names the scenario.
/// </summary>
/// <param name="fault">The fault.</param>
/// <param name="timeProvider">The clock of the simple store underneath.</param>
internal sealed class FaultyLeaseStore(LeaseStoreFault fault, TimeProvider timeProvider) : IDeviceLeaseStore
{
	private const string ONE_DEVICE = "ONE-DEVICE";

	private static readonly TimeSpan _raceWindow = TimeSpan.FromMilliseconds(20);

	private readonly SimpleLeaseStore _inner = new(timeProvider);

	private readonly ConcurrentDictionary<string, int> _capacities = new(StringComparer.Ordinal);

	private readonly ConcurrentDictionary<string, ConcurrentBag<DeviceLeaseGrant>> _issued = new(StringComparer.Ordinal);

	// What the store really granted, for each grant that the caller was given in another shape.
	private readonly ConditionalWeakTable<DeviceLeaseGrant, DeviceLeaseGrant> _real = [];

	private int _inFlight;

	private int _sideKeys;

	/// <inheritdoc/>
	public async ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default)
	{
		if (fault == LeaseStoreFault.AlwaysBusy)
		{
			return Busy();
		}

		if (claim is null)
		{
			return fault == LeaseStoreFault.AcceptsANullClaim ? Busy() : throw new ArgumentNullException(nameof(claim));
		}

		if (fault == LeaseStoreFault.AcceptsAnInvalidClaim && claim.Validate().Count > 0)
		{
			return Busy();
		}

		if (fault == LeaseStoreFault.RefusesMoreSlotsThanCapacity && claim.Slots > claim.Capacity)
		{
			return Busy();
		}

		if (fault == LeaseStoreFault.RefusesLongKeys && claim.Key.Length > 440)
		{
			return Busy();
		}

		bool contended = fault == LeaseStoreFault.OverGrantsUnderContention && await OverlapsAnotherClaimAsync(cancellationToken).ConfigureAwait(false);

		DeviceLeaseClaim mapped = fault switch
		{
			LeaseStoreFault.OverGrantsUnderContention when contended => claim with { Key = $"{claim.Key}#{Interlocked.Increment(ref _sideKeys)}" },
			LeaseStoreFault.GrantsBeyondCapacity => claim with { Capacity = 1_000 },
			LeaseStoreFault.RemembersTheFirstCapacity => claim with { Capacity = _capacities.GetOrAdd(claim.Key, claim.Capacity) },
			LeaseStoreFault.OneKeyForAllDevices => claim with { Key = ONE_DEVICE },
			LeaseStoreFault.IgnoresTheKeySuffix => claim with { Key = claim.Key.Split('#')[0] },
			LeaseStoreFault.CutsKeys => claim with { Key = claim.Key[..Math.Min(claim.Key.Length, 255)] },
			LeaseStoreFault.IgnoresTheTtl => claim with { Ttl = TimeSpan.FromDays(10_000) },
			_ => claim,
		};
		CancellationToken token = fault == LeaseStoreFault.IgnoresACancelledToken ? CancellationToken.None : cancellationToken;

		DeviceLeaseAcquisition answer = await _inner.TryAcquireAsync(mapped, token).ConfigureAwait(false);
		if (fault == LeaseStoreFault.GrantsPartOfAPair && answer.Status == DeviceLeaseAcquisitionStatus.Busy && claim.Slots > 1)
		{
			answer = await _inner.TryAcquireAsync(mapped with { Slots = 1 }, token).ConfigureAwait(false);
		}

		if (answer.Grant is not { } real)
		{
			return answer;
		}

		DeviceLeaseGrant given = fault switch
		{
			LeaseStoreFault.ConstantFence => real with { FenceToken = 7 },
			LeaseStoreFault.FenceStartsAtZero => real with { FenceToken = real.FenceToken - 1 },
			LeaseStoreFault.OverGrantsUnderContention when contended => real with { Key = claim.Key },
			LeaseStoreFault.OneKeyForAllDevices or LeaseStoreFault.IgnoresTheKeySuffix or LeaseStoreFault.CutsKeys => real with { Key = claim.Key },
			LeaseStoreFault.IgnoresTheTtl => real with { Ttl = claim.Ttl },
			_ => real,
		};
		_real.Add(given, real);
		_issued.GetOrAdd(claim.Key, static _ => []).Add(real);
		return answer with { Grant = given };
	}

	/// <inheritdoc/>
	public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		if (grant is null)
		{
			return fault == LeaseStoreFault.AcceptsANullGrant ? ValueTask.FromResult(true) : throw new ArgumentNullException(nameof(grant));
		}

		return fault == LeaseStoreFault.RenewsAlwaysTrue ? ValueTask.FromResult(true) : _inner.RenewAsync(RealOf(grant), cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		if (grant is null)
		{
			if (fault == LeaseStoreFault.AcceptsANullGrant)
			{
				return;
			}

			throw new ArgumentNullException(nameof(grant));
		}

		if (fault == LeaseStoreFault.ReleaseDoesNothing)
		{
			return;
		}

		if (fault == LeaseStoreFault.ReleaseFreesTheKey)
		{
			foreach (DeviceLeaseGrant issued in _issued.GetOrAdd(grant.Key, static _ => []))
			{
				await _inner.ReleaseAsync(issued, cancellationToken).ConfigureAwait(false);
			}

			return;
		}

		await _inner.ReleaseAsync(RealOf(grant), cancellationToken).ConfigureAwait(false);
	}

	private static DeviceLeaseAcquisition Busy() => new() { Status = DeviceLeaseAcquisitionStatus.Busy };

	// The gap between looking at the room and taking it: a claim that is still in the gap when another claim arrives sees the room as it was before that claim, so it takes room that is not there. A claim that is alone finds
	// the room as the simple store decides it. The gap is a real-time delay on purpose: it is the window of a store that is broken, and a window cannot be driven by the fake clock of the harness. The delay only makes the
	// overlap of claims that are started together certain enough for the test; a store that is not broken does not depend on it.
	private async Task<bool> OverlapsAnotherClaimAsync(CancellationToken cancellationToken)
	{
		_ = Interlocked.Increment(ref _inFlight);
		try
		{
			await Task.Delay(_raceWindow, cancellationToken).ConfigureAwait(false);
			return Volatile.Read(ref _inFlight) > 1;
		}
		finally
		{
			_ = Interlocked.Decrement(ref _inFlight);
		}
	}

	private DeviceLeaseGrant RealOf(DeviceLeaseGrant grant) => _real.TryGetValue(grant, out DeviceLeaseGrant? real) ? real : grant;
}
