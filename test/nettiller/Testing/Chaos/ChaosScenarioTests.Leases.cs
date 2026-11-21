// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing.Chaos;

/// <content>The scenarios in which calls compete for the session slots of a device.</content>
public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Provokes a request that can never succeed at the moment the only session slot of the device is taken. Documented (section 17.1, one pre-flight, before anything is opened): "A request that can never succeed is refused before the credentials are looked up, a slot is taken
	/// or a connection is opened". The slot is held by a session that stays open. A command that is not one line is refused at once, whether the engine throws at the call or returns a failed task: no time passes, nothing waits for the slot, nothing is rejected as busy, and no
	/// second connection is opened. A possible request waits for the slot on the manual clock: the timer that limits its wait is still pending one tick before the seven seconds it is allowed, fires at them, and the request ends busy.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Preflight_WhileTheOnlySlotIsHeld_RefusesAtOnceAndNeverWaitsForTheSlot_WhereAPossibleRequestWaitsAndEndsBusy()
	{
		// Arrange
		(ServiceProvider provider, _) = Host(configure: static options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(7));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		INetTillerDeviceClient devices = provider.GetRequiredService<INetTillerDeviceClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		await using DeviceSessionLease holder = await devices.OpenAsync(ChaosHost.Target(), cancellationToken: TestContext.Current.CancellationToken);
		TimeSpan start = _clock.Elapsed;

		// Act
		Task<CommandResult>? refused = null;
		Exception? refusal = null;
		try
		{
			refused = client.SendCommandAsync(ChaosHost.Target(), "show version\nreload", cancellationToken: TestContext.Current.CancellationToken);
		}
		catch (ArgumentException ex)
		{
			refusal = ex;
		}

		if (refusal is null)
		{
			await UntilAsync(() => refused!.IsCompleted, "The impossible request was not refused at once: it waits for the slot.");
			refusal = await Record.ExceptionAsync(() => refused!);
		}

		TimeSpan afterTheRefusal = _clock.Elapsed;
		NetTillerLeaseCounts afterTheRefusalCounts = Leases(provider);
		Task<CommandResult> possible = client.SendCommandAsync(ChaosHost.Target(), "show version", cancellationToken: TestContext.Current.CancellationToken);
		await UntilAsync(() => Leases(provider).Waiters == 1, "The possible request never began to wait for the slot.");

		// The limit of the wait is a timer of the manual clock that is gone from the count of live timers the moment it fires, which is inside the Advance: the wake-up of the waiter that follows is scheduled on the pool, so yields prove nothing about it, the timer does.
		int timersWhileWaiting = _clock.LiveTimerCount;
		_clock.Advance(TimeSpan.FromSeconds(7) - TimeSpan.FromTicks(1));
		(bool endedEarly, long waitersJustBefore, int timersJustBefore) = (possible.IsCompleted, Leases(provider).Waiters, _clock.LiveTimerCount);
		_clock.Advance(TimeSpan.FromTicks(1));
		int timersAtTheLimit = _clock.LiveTimerCount;
		await UntilAsync(() => possible.IsCompleted, "The possible request never ended busy.");
		Exception? busy = await Record.ExceptionAsync(() => possible);

		// Assert
		Assert.IsType<ArgumentException>(refusal);
		Assert.Equal(start, afterTheRefusal);
		Assert.Equal((0L, 0L, 1L), (afterTheRefusalCounts.Waiters, afterTheRefusalCounts.BusyRejections, afterTheRefusalCounts.HeldSlots));
		Assert.False(endedEarly);
		Assert.Equal((1L, timersWhileWaiting), (waitersJustBefore, timersJustBefore));
		Assert.True(timersAtTheLimit < timersWhileWaiting);
		Assert.IsType<DeviceBusyException>(busy);
		Assert.Equal(1L, Leases(provider).BusyRejections);
		Assert.Single(device.Ports);
	}

	/// <summary>
	/// Provokes two calls to one host on different ports and then two calls to one endpoint. Documented (section 17.1, a device is counted by its identity): "The sessions to a device are counted under its identity: DeviceTarget.DeviceKey when the target carries one, otherwise the
	/// resolved host:port. A bare host would serialize a whole lab whose nodes all answer on 127.0.0.1 on different ports." The second port is admitted at once while the first is held; a second call to the port that is held waits, and is admitted at the instant the holder lets go, three seconds into its wait on the manual clock: from the release the clock moves only by what the close of the holder and the open of the
	/// admitted call cost on the device, not by the rest of the thirty seconds it was allowed.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Identity_OfTwoPortsOnOneHost_IsTwoDevices_WhileTheSecondCallToOnePortWaitsAndIsAdmittedWhenTheHolderLetsGo()
	{
		// Arrange
		(ServiceProvider provider, _) = Host(configure: static options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(30));
		INetTillerDeviceClient devices = provider.GetRequiredService<INetTillerDeviceClient>();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		DeviceSessionLease first = await devices.OpenAsync(ChaosHost.Target(2201), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		Task<DeviceSessionLease> otherPort = devices.OpenAsync(ChaosHost.Target(2202), cancellationToken: TestContext.Current.CancellationToken);
		await UntilAsync(() => otherPort.IsCompleted, "The call to a second port of the host waited for the first port, as if they were one device.");
		DeviceSessionLease second = await otherPort;
		Task<DeviceSessionLease> samePort = devices.OpenAsync(ChaosHost.Target(2201), cancellationToken: TestContext.Current.CancellationToken);
		await UntilAsync(() => Leases(provider).Waiters == 1, "The call to the port that is held never began to wait.");
		NetTillerLeaseCounts whileWaiting = Leases(provider);
		_clock.Advance(TimeSpan.FromSeconds(3));
		bool admittedEarly = samePort.IsCompleted;
		TimeSpan beforeTheRelease = _clock.Elapsed;
		await first.DisposeAsync();
		await UntilAsync(() => samePort.IsCompleted, "The waiting call was not admitted when the holder let go.");
		DeviceSessionLease third = await samePort;
		TimeSpan afterTheAdmission = _clock.Elapsed - beforeTheRelease;
		NetTillerLeaseCounts afterwards = Leases(provider);

		// Assert
		Assert.Equal((2L, 1L), (whileWaiting.HeldSlots, whileWaiting.Waiters));
		Assert.False(admittedEarly);
		Assert.Equal(_closeCost + _openCost, afterTheAdmission);
		Assert.Equal([2201, 2202, 2201], device.Ports);
		Assert.Equal((2L, 0L), (afterwards.HeldSlots, afterwards.Waiters));
		await second.DisposeAsync();
		await third.DisposeAsync();
		Assert.Equal(0L, Leases(provider).HeldSlots);
	}

	/// <summary>
	/// Provokes calls to two hosts that carry one device key, and a call to a third host with another key. Documented (section 17.1, a device is counted by its identity): "DeviceTarget.DeviceKey when the target carries one", and the key compares ignoring case, so "two addresses of one
	/// device that share a key are one device". The call with another key is admitted at once while the first is held; the call to the second address waits (three seconds on the manual clock without being admitted) and is admitted when the holder lets go.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Identity_OfTwoHostsWithOneDeviceKey_IsOneDevice_WhileAnotherKeyIsNotLimitedByTheFirst()
	{
		// Arrange
		(ServiceProvider provider, _) = Host(configure: static options => options.SessionAcquireTimeout = TimeSpan.FromSeconds(30));
		INetTillerDeviceClient devices = provider.GetRequiredService<INetTillerDeviceClient>();
		DeviceSessionLease first = await devices.OpenAsync(ChaosHost.Target(deviceKey: "core-1", host: "lab1.example.test"), cancellationToken: TestContext.Current.CancellationToken);

		// Act
		Task<DeviceSessionLease> otherDevice = devices.OpenAsync(ChaosHost.Target(deviceKey: "edge-7", host: "lab3.example.test"), cancellationToken: TestContext.Current.CancellationToken);
		await UntilAsync(() => otherDevice.IsCompleted, "The call to a device with another key waited for the first device.");
		DeviceSessionLease other = await otherDevice;
		Task<DeviceSessionLease> sameDevice = devices.OpenAsync(ChaosHost.Target(deviceKey: "CORE-1", host: "lab2.example.test"), cancellationToken: TestContext.Current.CancellationToken);
		await UntilAsync(() => Leases(provider).Waiters == 1, "The call to the second address of the device never began to wait: the key was ignored.");
		_clock.Advance(TimeSpan.FromSeconds(3));
		bool admittedEarly = sameDevice.IsCompleted;
		await first.DisposeAsync();
		await UntilAsync(() => sameDevice.IsCompleted, "The waiting call was not admitted when the holder let go.");
		DeviceSessionLease same = await sameDevice;

		// Assert
		Assert.False(admittedEarly);
		Assert.Equal((2L, 0L), (Leases(provider).HeldSlots, Leases(provider).Waiters));
		await other.DisposeAsync();
		await same.DisposeAsync();
		Assert.Equal(0L, Leases(provider).HeldSlots);
	}

	/// <summary>
	/// Provokes two requests for both slots of a device that queue behind a holder of both. Documented (section 17.1, a device is counted by its identity, and the contract of the lease coordinator): the slots of one request are "granted together or not at all", so two requests
	/// that each need both slots can never hold one slot each and wait for the other's. When the holder lets go of both slots one request is granted both, the other is still waiting and holds nothing; it is granted both when the first lets go.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task TwoSlots_RequestedByTwoCallsBehindAHolderOfBoth_AreGrantedOneAfterTheOther_NeverOneSlotEach()
	{
		// Arrange
		(ServiceProvider provider, _) = Host();
		IDeviceLeaseCoordinator coordinator = provider.GetRequiredService<IDeviceLeaseCoordinator>();
		DeviceLeaseRequest request = new() { Key = "chaos-two-slots", Slots = 2, Capacity = 2, WaitTimeout = TimeSpan.FromSeconds(30) };
		DeviceLease holder = await coordinator.AcquireAsync(request, TestContext.Current.CancellationToken);
		Task<DeviceLease> second = coordinator.AcquireAsync(request, TestContext.Current.CancellationToken).AsTask();
		Task<DeviceLease> third = coordinator.AcquireAsync(request, TestContext.Current.CancellationToken).AsTask();

		// Act: both requests queued on the call that made them (the waiter of a coordinator is registered before the call returns), so the holder lets go with both waiting.
		bool waitingBeforeTheRelease = !second.IsCompleted && !third.IsCompleted;
		await holder.DisposeAsync();
		await UntilAsync(() => second.IsCompleted || third.IsCompleted, "Neither request was granted both slots: each took one and waits for the other's.");
		bool bothGranted = second.IsCompleted && third.IsCompleted;
		Task<DeviceLease> granted = second.IsCompleted ? second : third;
		Task<DeviceLease> other = second.IsCompleted ? third : second;
		DeviceLease grantedLease = await granted;
		await LetPendingWorkRunAsync();
		bool otherStillWaiting = !other.IsCompleted;
		await grantedLease.DisposeAsync();
		await UntilAsync(() => other.IsCompleted, "The second request was not granted both slots when the first let go.");
		DeviceLease otherLease = await other;

		// Assert
		Assert.True(waitingBeforeTheRelease);
		Assert.False(bothGranted);
		Assert.True(otherStillWaiting);
		Assert.Equal(2, grantedLease.Slots);
		Assert.Equal(2, otherLease.Slots);
		await otherLease.DisposeAsync();
	}
}
