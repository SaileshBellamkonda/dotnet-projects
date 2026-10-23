// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the per-device limit of the <see cref="NetTillerClient"/>: one lease per session, the identity that decides which calls share a device, the wait and its limit, and that a lease is released
/// on every path.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientLeaseTests
{
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	/// <summary>An operation that signals that it holds the session and then waits until the test lets it go.</summary>
	private sealed class HeldOperation
	{
		private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Entered => _entered.Task;

		public async Task<int> RunAsync(DeviceSession session, CancellationToken cancellationToken)
		{
			_ = _entered.TrySetResult();
			await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			return 1;
		}

		public void Release() => _release.TrySetResult();
	}

	private static Task<int> Quick(NetTillerClient client, DeviceTarget target, CancellationToken cancellationToken = default) =>
		client.ExecuteAsync(target, static (_, _) => Task.FromResult(2), cancellationToken);

	private static void WaitForAWaiter(ClientRig rig, int timersBefore) =>
		Assert.True(SpinWait.SpinUntil(() => rig.Time.LiveTimerCount > timersBefore, _patience), "The second call did not start to wait.");

	/// <summary>
	/// Verifies that while one call holds the only slot of a device, a second call for it fails at once with <see cref="DeviceBusyException"/> when the domain does not wait, opens no connection, and takes nothing from the
	/// first; and that the slot is free again when the first call ends.
	/// </summary>
	[Fact]
	public async Task WhenTheDeviceIsBusy_ASecondCallFailsAndOpensNothing()
	{
		// Arrange
		using ClientRig rig = new();
		HeldOperation held = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, held.RunAsync, Ct);
		await held.Entered.WaitAsync(_patience, Ct);

		// Act
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(() => Quick(rig.Client, Target, Ct));
		held.Release();
		int firstResult = await first;
		int third = await Quick(rig.Client, Target, Ct);

		// Assert
		Assert.Contains("all 1 session slot(s) are in use", busy.Message, StringComparison.Ordinal);
		Assert.Equal(1, firstResult);
		Assert.Equal(2, third);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the calls of different devices do not limit each other.
	/// </summary>
	[Fact]
	public async Task ADifferentDevice_IsNotLimitedByTheFirst()
	{
		// Arrange
		using ClientRig rig = new();
		HeldOperation held = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, held.RunAsync, Ct);
		await held.Entered.WaitAsync(_patience, Ct);

		// Act
		int other = await Quick(rig.Client, new DeviceTarget("other.example.com"), Ct);
		int otherPort = await Quick(rig.Client, new DeviceTarget(ClientRig.HOST, Port: 2200), Ct);
		held.Release();
		_ = await first;

		// Assert
		Assert.Equal(2, other);
		Assert.Equal(2, otherPort);
	}

	/// <summary>
	/// Verifies that two targets with one device key are one device even when their addresses differ, and that the device key is compared ignoring case.
	/// </summary>
	[Fact]
	public async Task TwoAddressesWithOneDeviceKey_AreOneDevice()
	{
		// Arrange
		using ClientRig rig = new();
		HeldOperation held = new();
		Task<int> first = rig.Client.ExecuteAsync(new DeviceTarget("10.0.0.1", DeviceKey: "CMDB-17"), held.RunAsync, Ct);
		await held.Entered.WaitAsync(_patience, Ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => Quick(rig.Client, new DeviceTarget("10.0.0.2", DeviceKey: "cmdb-17"), Ct));
		int sameAddressOtherKey = await Quick(rig.Client, new DeviceTarget("10.0.0.1", DeviceKey: "cmdb-18"), Ct);
		held.Release();
		_ = await first;

		// Assert
		Assert.Equal(2, sameAddressOtherKey);
	}

	/// <summary>
	/// Verifies that the capacity of the domain is the number of sessions to one device that can be open at the same time.
	/// </summary>
	[Fact]
	public async Task TheCapacityOfTheDomain_IsTheNumberOfConcurrentSessions()
	{
		// Arrange
		using ClientRig rig = new(static o => o.MaxConcurrentSessionsPerDevice = 2);
		HeldOperation firstHeld = new();
		HeldOperation secondHeld = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, firstHeld.RunAsync, Ct);
		await firstHeld.Entered.WaitAsync(_patience, Ct);
		Task<int> second = rig.Client.ExecuteAsync(Target, secondHeld.RunAsync, Ct);
		await secondHeld.Entered.WaitAsync(_patience, Ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => Quick(rig.Client, Target, Ct));
		firstHeld.Release();
		_ = await first;
		int third = await Quick(rig.Client, Target, Ct);
		secondHeld.Release();
		_ = await second;

		// Assert
		Assert.Equal(2, third);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a call waits for a busy device when the domain allows it, and proceeds as soon as the slot is free.
	/// </summary>
	[Fact]
	public async Task WhenTheDomainWaits_ASecondCallProceedsAsSoonAsTheSlotIsFree()
	{
		// Arrange
		using ClientRig rig = new(static o => o.SessionAcquireTimeout = TimeSpan.FromSeconds(30));
		HeldOperation held = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, held.RunAsync, Ct);
		await held.Entered.WaitAsync(_patience, Ct);
		int timersBefore = rig.Time.LiveTimerCount;
		Task<int> second = Quick(rig.Client, Target, Ct);
		WaitForAWaiter(rig, timersBefore);

		// Act
		Assert.False(second.IsCompleted);
		held.Release();
		_ = await first;
		int result = await second;

		// Assert
		Assert.Equal(2, result);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the wait ends after the limit of the domain (on the fake clock) with <see cref="DeviceBusyException"/>, that the message tells how long it waited, and that no connection was opened for the call that gave up.
	/// </summary>
	[Fact]
	public async Task WhenTheWaitLimitPasses_TheCallFailsWithoutConnecting()
	{
		// Arrange
		using ClientRig rig = new(static o => o.SessionAcquireTimeout = TimeSpan.FromSeconds(5));
		HeldOperation held = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, held.RunAsync, Ct);
		await held.Entered.WaitAsync(_patience, Ct);
		int timersBefore = rig.Time.LiveTimerCount;
		Task<int> second = Quick(rig.Client, Target, Ct);
		WaitForAWaiter(rig, timersBefore);

		// Act
		rig.Time.Advance(TimeSpan.FromSeconds(5));
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(() => second);
		held.Release();
		_ = await first;

		// Assert
		Assert.Contains("Gave up waiting after 5 seconds", busy.Message, StringComparison.Ordinal);
		Assert.Single(rig.Transports.Requests);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a call cancelled while it waits for a slot holds nothing: the call that holds the slot is not disturbed, and the next call gets the slot.
	/// </summary>
	[Fact]
	public async Task ACallCancelledWhileWaiting_HoldsNothing()
	{
		// Arrange
		using ClientRig rig = new(static o => o.SessionAcquireTimeout = TimeSpan.FromSeconds(30));
		HeldOperation held = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, held.RunAsync, Ct);
		await held.Entered.WaitAsync(_patience, Ct);
		int timersBefore = rig.Time.LiveTimerCount;
		using CancellationTokenSource cancel = new();
		Task<int> second = Quick(rig.Client, Target, cancel.Token);
		WaitForAWaiter(rig, timersBefore);

		// Act
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
		Assert.False(first.IsCompleted);
		held.Release();
		_ = await first;
		int third = await Quick(rig.Client, Target, Ct);

		// Assert
		Assert.Equal(2, third);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a call cancelled while its operation runs closes the session, releases the lease and lets the next call proceed.
	/// </summary>
	[Fact]
	public async Task ACallCancelledDuringTheOperation_ReleasesTheLease()
	{
		// Arrange
		using ClientRig rig = new();
		HeldOperation held = new();
		using CancellationTokenSource cancel = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, held.RunAsync, cancel.Token);
		await held.Entered.WaitAsync(_patience, Ct);

		// Act
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		int next = await Quick(rig.Client, Target, Ct);

		// Assert
		Assert.Equal(2, next);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.True(rig.Transports.Transports[0].Disposed);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a probe takes a lease like any other call: it fails as data when the device is busy, and releases its lease when it succeeds.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_TakesALeaseLikeAnyOtherCall()
	{
		// Arrange
		using ClientRig rig = new();
		HeldOperation held = new();
		Task<int> first = rig.Client.ExecuteAsync(Target, held.RunAsync, Ct);
		await held.Entered.WaitAsync(_patience, Ct);

		// Act
		DeviceProbeResult busy = await rig.Client.TestConnectionAsync(Target, Ct);
		held.Release();
		_ = await first;
		DeviceProbeResult free = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.False(busy.Connected);
		Assert.Equal(nameof(DeviceBusyException), busy.ErrorKind);
		Assert.True(free.Connected);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a coordinator of the host replaces the default one: the client asks it, and the failure it reports reaches the caller.
	/// </summary>
	[Fact]
	public async Task AReplacementCoordinator_IsAskedAndItsFailureReachesTheCaller()
	{
		// Arrange
		DeviceBusyException refusal = new("another worker holds the device");
		using ClientRig rig = new(leases: new RefusingCoordinator(refusal));

		// Act
		DeviceBusyException thrown = await Assert.ThrowsAsync<DeviceBusyException>(() => Quick(rig.Client, Target, Ct));

		// Assert
		Assert.Same(refusal, thrown);
		Assert.Null(rig.InProcess);
		Assert.Single(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	private sealed class RefusingCoordinator(Exception refusal) : IDeviceLeaseCoordinator
	{
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) => throw refusal;
	}
}
