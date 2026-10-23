// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the turn that an acquisition of several slots of <see cref="InProcessDeviceLeaseCoordinator"/> takes: a second such acquisition that cannot get its turn in time is refused as busy, and does not hold anything while it waits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InProcessDeviceLeaseCoordinatorTransferTurnTests
{
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseRequest Request(TimeSpan wait, int slots = 1) =>
		new() { Key = "sw01:22", Capacity = 2, WaitTimeout = wait, Slots = slots };

	/// <summary>
	/// Verifies that an acquisition of two slots that does not wait is refused at once while another acquisition of two slots holds the turn and waits for its pair: the message says that two of the two slots are needed, and does not speak of waiting.
	/// The acquisition that waits is not disturbed and gets its pair when the plain holder is done, and nothing is left in the table afterwards.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WithTwoSlotsWithoutWaitWhileAnotherTransferHoldsTheTurn_ThrowsBusyAtOnce()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = new(_time);
		DeviceLease plain = await coordinator.AcquireAsync(Request(Timeout.InfiniteTimeSpan), Ct);
		Task<DeviceLease> waitingTransfer = coordinator.AcquireAsync(Request(Timeout.InfiniteTimeSpan, slots: 2), Ct).AsTask();
		Assert.False(waitingTransfer.IsCompleted);

		// Act
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(Request(TimeSpan.Zero, slots: 2), Ct));
		await plain.DisposeAsync();
		DeviceLease pair = await waitingTransfer.WaitAsync(_patience, Ct);
		await pair.DisposeAsync();

		// Assert
		Assert.Contains("2 of its 2 session slot(s)", busy.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Gave up waiting", busy.Message, StringComparison.Ordinal);
		Assert.Equal(2, pair.Slots);
		Assert.Equal(0, coordinator.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that an acquisition of two slots that waits for its turn gives up when the wait limit passes on the clock of the coordinator, names the limit in the busy error, and leaves the turn to the acquisition that holds it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AcquireAsync_WithTwoSlotsWhenTheTurnDoesNotFreeUpInTime_ThrowsBusyAtTheLimit()
	{
		// Arrange
		InProcessDeviceLeaseCoordinator coordinator = new(_time);
		DeviceLease plain = await coordinator.AcquireAsync(Request(Timeout.InfiniteTimeSpan), Ct);
		Task<DeviceLease> waitingTransfer = coordinator.AcquireAsync(Request(Timeout.InfiniteTimeSpan, slots: 2), Ct).AsTask();
		Task<DeviceLease> secondTransfer = coordinator.AcquireAsync(Request(TimeSpan.FromSeconds(5), slots: 2), Ct).AsTask();
		Assert.False(secondTransfer.IsCompleted);

		// Act
		_time.Advance(TimeSpan.FromSeconds(5));
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(() => secondTransfer.WaitAsync(_patience, Ct));
		await plain.DisposeAsync();
		await using DeviceLease pair = await waitingTransfer.WaitAsync(_patience, Ct);

		// Assert
		Assert.Contains("2 of its 2 session slot(s)", busy.Message, StringComparison.Ordinal);
		Assert.Contains("Gave up waiting after 5 seconds", busy.Message, StringComparison.Ordinal);
		Assert.Equal(2, pair.Slots);
	}
}
