// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Tests of <see cref="NetTillerLeaseCounters"/>: the table of the held slots and their capacity, the waiters, the progress of the gate, and the windows of the busy rejections and the lost leases.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerLeaseCountersTests
{
	private static readonly TimeSpan _window = TimeSpan.FromMinutes(5);

	private readonly ManualTimeProvider _time = new();

	private NetTillerLeaseCounters NewCounters() => new(_time);

	/// <summary>
	/// Verifies that counters that saw nothing read as zero.
	/// </summary>
	[Fact]
	public void Read_OfFreshCounters_IsAllZero()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();

		// Act
		NetTillerLeaseCounts counts = counters.Read(_window);

		// Assert
		Assert.Equal(new NetTillerLeaseCounts(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, TimeSpan.Zero), counts);
	}

	/// <summary>
	/// Verifies the held slots, the capacity of the devices that hold them and the devices at capacity, for two devices.
	/// </summary>
	[Fact]
	public void Granted_CountsTheSlotsAndTheCapacityOfEachDevice()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();

		// Act
		counters.Granted("device-a", capacity: 2, slots: 1);
		counters.Granted("device-b", capacity: 1, slots: 1);
		NetTillerLeaseCounts counts = counters.Read(_window);

		// Assert
		Assert.Equal(2, counts.Devices);
		Assert.Equal(1, counts.DevicesAtCapacity);
		Assert.Equal(2, counts.HeldSlots);
		Assert.Equal(3, counts.CapacitySlots);
		Assert.Equal(2, counts.Granted);
	}

	/// <summary>
	/// Verifies that a second lease of the same device adds to its slots, and that the capacity stays the one the first holder saw.
	/// </summary>
	[Fact]
	public void Granted_ForADeviceThatHoldsSlots_AddsTheSlotsAndKeepsTheFirstCapacity()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();
		counters.Granted("device-a", capacity: 2, slots: 1);

		// Act
		counters.Granted("device-a", capacity: 8, slots: 1);
		NetTillerLeaseCounts counts = counters.Read(_window);

		// Assert
		Assert.Equal(1, counts.Devices);
		Assert.Equal(1, counts.DevicesAtCapacity);
		Assert.Equal(2, counts.HeldSlots);
		Assert.Equal(2, counts.CapacitySlots);
	}

	/// <summary>
	/// Verifies that the device key is compared ignoring case, as the coordinator compares it.
	/// </summary>
	[Fact]
	public void Granted_WithTheKeyInAnotherCase_IsTheSameDevice()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();

		// Act
		counters.Granted("Device-A:22", capacity: 4, slots: 1);
		counters.Granted("device-a:22", capacity: 4, slots: 1);

		// Assert
		Assert.Equal(1, counters.Read(_window).Devices);
	}

	/// <summary>
	/// Verifies that a device leaves the table of held slots when its last slot is released, so the table is as large as the devices in use, and that a slot released from a device that still holds others stays counted.
	/// </summary>
	[Fact]
	public void Released_RemovesTheDeviceWhenItsLastSlotGoes()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();
		counters.Granted("device-a", capacity: 2, slots: 2);

		// Act
		counters.Released("device-a", 1);
		NetTillerLeaseCounts partly = counters.Read(_window);
		counters.Released("device-a", 1);
		NetTillerLeaseCounts fully = counters.Read(_window);

		// Assert
		Assert.Equal(1, partly.Devices);
		Assert.Equal(1, partly.HeldSlots);
		Assert.Equal(0, partly.DevicesAtCapacity);
		Assert.Equal(0, fully.Devices);
		Assert.Equal(0, fully.HeldSlots);
		Assert.Equal(0, fully.CapacitySlots);
	}

	/// <summary>
	/// Verifies that releasing a device the table of held slots does not know changes nothing and does not fail.
	/// </summary>
	[Fact]
	public void Released_OfAnUnknownDevice_ChangesNothing()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();
		counters.Granted("device-a", capacity: 1, slots: 1);

		// Act
		counters.Released("device-z", 1);

		// Assert
		Assert.Equal(1, counters.Read(_window).HeldSlots);
	}

	/// <summary>
	/// Verifies that the waiters are counted while they wait.
	/// </summary>
	[Fact]
	public void WaitStarted_AndWaitEnded_CountTheWaiters()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();

		// Act
		counters.WaitStarted();
		counters.WaitStarted();
		long waiting = counters.Read(_window).Waiters;
		counters.WaitEnded();
		counters.WaitEnded();
		long after = counters.Read(_window).Waiters;

		// Assert
		Assert.Equal(2, waiting);
		Assert.Equal(0, after);
	}

	/// <summary>
	/// Verifies what moves the progress of the gate: a grant, a release and the first caller that begins to wait. A second caller who joins a queue that is not moving does not.
	/// </summary>
	[Fact]
	public void SinceProgress_RestartsOnAGrantAReleaseAndTheFirstWaiter_ButNotOnASecondWaiter()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();
		TimeSpan minute = TimeSpan.FromMinutes(1);

		// Act and Assert
		_time.Advance(minute);
		Assert.Equal(minute, counters.Read(_window).SinceProgress);

		counters.Granted("device-a", 1, 1);
		_time.Advance(minute);
		Assert.Equal(minute, counters.Read(_window).SinceProgress);

		counters.Released("device-a", 1);
		_time.Advance(minute);
		Assert.Equal(minute, counters.Read(_window).SinceProgress);

		counters.WaitStarted();
		_time.Advance(minute);
		Assert.Equal(minute, counters.Read(_window).SinceProgress);

		counters.WaitStarted();
		_time.Advance(minute);
		Assert.Equal(2 * minute, counters.Read(_window).SinceProgress);
	}

	/// <summary>
	/// Verifies that the busy rejections and the lost leases are counted in total and in the window, and that the window forgets them.
	/// </summary>
	[Fact]
	public void BusyAndLost_AreCountedInTotalAndInTheWindow()
	{
		// Arrange
		NetTillerLeaseCounters counters = NewCounters();
		counters.Busy();
		counters.Busy();
		counters.Lost();
		_time.Advance(TimeSpan.FromMinutes(10));
		counters.Busy();

		// Act
		NetTillerLeaseCounts counts = counters.Read(_window);

		// Assert
		Assert.Equal(3, counts.BusyRejections);
		Assert.Equal(1, counts.BusyInWindow);
		Assert.Equal(1, counts.LostLeases);
		Assert.Equal(0, counts.LostInWindow);
	}
}
