// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="IdleSessionRegistry"/>: what a claim of device slots closes, and what it tells the pools while it is under way.
/// </summary>
/// <remarks>
/// <para>
/// The coordinator is the in-process one on a manual clock, and every wait ends because a test releases a slot or completes a close, never because time passes.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IdleSessionRegistryTests
{
	private const string KEY = "r1.example.com:22";

	private readonly IdleSessionRegistry _registry = new();

	private readonly RecordingLeaseCoordinator _leases = new(new InProcessDeviceLeaseCoordinator(new ManualTimeProvider()));

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseRequest Request(int capacity = 1, int slots = 1) => new() { Key = KEY, Capacity = capacity, Slots = slots, WaitTimeout = Timeout.InfiniteTimeSpan };

	private async Task<FakeHolder> IdleHolderAsync(int capacity = 1)
	{
		FakeHolder holder = new(await _leases.AcquireAsync(Request(capacity), Ct));
		_registry.Add(holder);
		return holder;
	}

	/// <summary>Verifies that a claim for which the slots are free closes no idle connection.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ClaimAsync_WithAFreeSlot_ClosesNothing()
	{
		// Arrange
		FakeHolder holder = await IdleHolderAsync(capacity: 2);

		// Act
		await using DeviceLease lease = await _registry.ClaimAsync(_leases, Request(capacity: 2), Ct);

		// Assert
		Assert.Equal(0, holder.Closes);
		Assert.True(_leases.Requests[^1].IsProbe);
	}

	/// <summary>Verifies that a claim without idle connections for its key asks the coordinator once, with the wait of the request.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ClaimAsync_WithoutIdleConnections_AsksOnce()
	{
		// Arrange
		DeviceLeaseRequest request = Request();

		// Act
		await using DeviceLease lease = await _registry.ClaimAsync(_leases, request, Ct);

		// Assert
		Assert.Equal(request, Assert.Single(_leases.Requests));
	}

	/// <summary>Verifies that a claim on a full device closes the idle connections of every pool, and that a removed pool is not asked.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ClaimAsync_OnAFullDevice_ClosesTheIdleConnectionsOfEveryPool()
	{
		// Arrange
		FakeHolder first = await IdleHolderAsync(capacity: 2);
		FakeHolder second = await IdleHolderAsync(capacity: 2);
		FakeHolder gone = new(slot: null);
		_registry.Add(gone);
		_registry.Remove(gone);

		// Act
		await using DeviceLease lease = await _registry.ClaimAsync(_leases, Request(capacity: 2, slots: 2), Ct);

		// Assert
		Assert.Equal(1, first.Closes);
		Assert.Equal(1, second.Closes);
		Assert.Equal(0, gone.Closes);
		Assert.Equal(2, lease.Slots);
	}

	/// <summary>
	/// Verifies that two claims that close the idle connections of each other's pools at the same time both end: a claim holds no slot and no lock while it waits for a close.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ClaimAsync_FromTwoSidesWhileTheClosesAreSlow_EndsForBoth()
	{
		// Arrange
		FakeHolder first = await IdleHolderAsync(capacity: 2);
		FakeHolder second = await IdleHolderAsync(capacity: 2);
		first.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		second.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<DeviceLease> one = _registry.ClaimAsync(_leases, Request(capacity: 2), Ct).AsTask();
		Task<DeviceLease> other = _registry.ClaimAsync(_leases, Request(capacity: 2), Ct).AsTask();
		bool claimed = _registry.IsClaimed(KEY.ToUpperInvariant());

		// Act
		second.Gate.SetResult();
		first.Gate.SetResult();
		DeviceLease[] leases = await Task.WhenAll(one, other).WaitAsync(Ct);

		// Assert
		Assert.True(claimed);
		Assert.Equal(2, leases.Length);
		Assert.False(_registry.IsClaimed(KEY));
		await leases[0].DisposeAsync();
		await leases[1].DisposeAsync();
	}

	/// <summary>Verifies that a claim that is cancelled while a close is under way ends at once and is no longer announced.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ClaimAsync_CancelledWhileACloseIsUnderWay_EndsAndIsWithdrawn()
	{
		// Arrange
		FakeHolder holder = await IdleHolderAsync();
		holder.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<DeviceLease> claim = _registry.ClaimAsync(_leases, Request(), cancel.Token).AsTask();

		// Act
		await cancel.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => claim);
		Assert.False(_registry.IsClaimed(KEY));
		holder.Gate.SetResult();
	}

	/// <summary>Verifies that a session that a call gives back while a claim of its device waits is closed and not pooled, so the claim gets its slot.</summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ReleaseAsync_OfASessionWhileAClaimWaits_ClosesItForTheClaim()
	{
		// Arrange
		await using SessionPoolRig rig = new();
		PooledSession pooled = await rig.AcquireAsync(Ct);
		DeviceLeaseRequest request = new() { Key = pooled.Lease.Key, Capacity = 1, WaitTimeout = Timeout.InfiniteTimeSpan };
		Task<DeviceLease> claim = rig.Registry.ClaimAsync(rig.Leases, request, Ct).AsTask();

		// Act
		await rig.Pool.ReleaseAsync(pooled, succeeded: true);
		await using DeviceLease lease = await claim.WaitAsync(Ct);

		// Assert
		Assert.Equal(0, rig.Pool.IdleCount);
		Assert.Same(pooled, Assert.Single(rig.Closed));
	}

	/// <summary>One idle connection of a pool that holds a slot until it is closed.</summary>
	private sealed class FakeHolder(DeviceLease? slot) : IIdleSessionHolder
	{
		private DeviceLease? _slot = slot;

		internal int Closes { get; private set; }

		internal TaskCompletionSource? Gate { get; set; }

		public bool HasIdleOf(string leaseKey) => _slot is not null;

		public async ValueTask CloseIdleOfAsync(string leaseKey)
		{
			DeviceLease? held = Interlocked.Exchange(ref _slot, null);
			if (held is null)
			{
				return;
			}

			Closes++;
			if (Gate is { } gate)
			{
				await gate.Task;
			}

			await held.DisposeAsync();
		}
	}
}
