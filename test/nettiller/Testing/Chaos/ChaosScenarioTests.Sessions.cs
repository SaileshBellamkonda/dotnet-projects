// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Chaos;

/// <content>The scenarios in which a session is used or closed while one of its operations is still running.</content>
public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Provokes a second operation on a session whose first operation is blocked in the transport. Documented (section 17.1, a session knows whether it can vouch for its shell): "a second operation while one runs is refused", with an InvalidOperationException. The refusal
	/// ends at once with the fixed text of the engine, writes nothing to the device and poisons nothing: when the first operation is let go it completes with the answer of its own command, and the engine still vouches for the shell.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task SecondOperation_WhileTheFirstIsBlockedInTheTransport_IsRefusedAndWritesNothing_AndTheFirstCompletesWithTheShellStillVouchedFor()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host();
		await using DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(ChaosHost.Target(), cancellationToken: TestContext.Current.CancellationToken);
		DeviceSession session = lease.Session;
		gates.Arm("show version");
		Task<CommandResult> first = session.SendCommandAsync("show version", cancellationToken: TestContext.Current.CancellationToken);
		await EnteredAsync(gates);
		int writesBefore = gates.Transports[0].Writes.Count;

		// Act: the second call starts while the first is held; the first is let go before any failure of this scenario can leave it blocked.
		Task<CommandResult> second = session.SendCommandAsync("show clock", cancellationToken: TestContext.Current.CancellationToken);
		InvalidOperationException? refusal = null;
		bool vouchedForWhileBlocked = false;
		int writesAfterTheRefusal = 0;
		try
		{
			await UntilAsync(() => second.IsCompleted, "The second operation did not end: the session let it run beside the first.");
			refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => second);
			vouchedForWhileBlocked = session.IsShellStateKnown;
			writesAfterTheRefusal = gates.Transports[0].Writes.Count;
		}
		finally
		{
			gates.Release();
		}

		CommandResult result = await first;

		// Assert
		Assert.Equal("A session runs one operation at a time: wait for the running operation to finish.", refusal?.Message);
		Assert.True(vouchedForWhileBlocked);
		Assert.Equal(writesBefore, writesAfterTheRefusal);
		Assert.Equal("show version", gates.Transports[0].Writes[^1]);
		Assert.False(result.Failed);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Provokes a close that starts while an operation is blocked in a carrier that ignores its cancellation token, as a wire library that reads with a blocking call does. Documented (class remarks of the session, and section 17.1): a close "refuses every new operation at once ...
	/// and lets the running one finish, for up to half of SessionCloseTimeout", then "cancels it itself ... marks the shell as not known, and gives it a tenth of the timeout to let go of the connection", and an operation that still does not let go has the transport aborted, which frees
	/// the blocked call. With a close timeout of twenty seconds: one tick before ten seconds nothing has happened and the shell is vouched for; at ten seconds the shell is no longer vouched for, nothing is aborted yet and the slot is still held; one tick before twelve nothing is
	/// aborted either; at twelve the transport is aborted once, the blocked operation ends in the cancellation of the session, the close returns, no logout was written to the device, and the slot is released.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Close_WhileAnOperationIsBlockedInACarrierThatIgnoresItsToken_CancelsAtHalfTheTimeout_AndAbortsTheTransportATenthLater()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(configure: static options => options.SessionCloseTimeout = TimeSpan.FromSeconds(20));
		DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(ChaosHost.Target(), cancellationToken: TestContext.Current.CancellationToken);
		DeviceSession session = lease.Session;
		gates.Arm("show version");
		Task<CommandResult> blocked = session.SendCommandAsync("show version", cancellationToken: TestContext.Current.CancellationToken);
		await EnteredAsync(gates);
		GatedTransport transport = gates.Transports[0];
		int timersBefore = _clock.LiveTimerCount;
		int writesBefore = transport.Writes.Count;

		// Act
		Task closing = lease.DisposeAsync().AsTask();
		await UntilAsync(() => _clock.LiveTimerCount > timersBefore, "The close never began to wait for the running operation.");
		_clock.Advance(TimeSpan.FromSeconds(10) - TimeSpan.FromTicks(1));
		await LetPendingWorkRunAsync();
		(bool knownBeforeTheHalf, bool closedBeforeTheHalf, int abortsBeforeTheHalf) = (session.IsShellStateKnown, closing.IsCompleted, transport.Aborts);
		_clock.Advance(TimeSpan.FromTicks(1));
		await UntilAsync(() => !session.IsShellStateKnown, "The close never gave up on the running operation at half the timeout.");
		await UntilAsync(() => _clock.LiveTimerCount == timersBefore + 1, "The close never gave the cancelled operation its grace.");
		// The close cancels the operation on the thread pool without waiting. Advance the clock only after the cancellation has reached the call. Otherwise the read timeout, which has passed too, can end the call first.
		await UntilAsync(() => transport.HeldToken.IsCancellationRequested, "The close never cancelled the running operation.");
		(bool closedAtTheHalf, int abortsAtTheHalf, bool blockedAtTheHalf, long slotsHeldWhileClosing) = (closing.IsCompleted, transport.Aborts, blocked.IsCompleted, Leases(provider).HeldSlots);
		_clock.Advance(TimeSpan.FromSeconds(2) - TimeSpan.FromTicks(1));
		await LetPendingWorkRunAsync();
		(bool closedBeforeTheAbort, int abortsBeforeTheAbort) = (closing.IsCompleted, transport.Aborts);
		_clock.Advance(TimeSpan.FromTicks(1));
		await UntilAsync(() => closing.IsCompleted, "The close never returned after the abort.");
		await UntilAsync(() => blocked.IsCompleted, "The blocked operation was never freed: the close left the transport in place.");
		await closing;
		Exception? failure = await Record.ExceptionAsync(() => blocked);

		// Assert
		Assert.Equal((true, false, 0), (knownBeforeTheHalf, closedBeforeTheHalf, abortsBeforeTheHalf));
		Assert.Equal((false, 0, false, 1L), (closedAtTheHalf, abortsAtTheHalf, blockedAtTheHalf, slotsHeldWhileClosing));
		Assert.Equal((false, 0), (closedBeforeTheAbort, abortsBeforeTheAbort));
		Assert.Equal(1, transport.Aborts);
		Assert.IsAssignableFrom<OperationCanceledException>(failure);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Equal(0L, Leases(provider).HeldSlots);
	}

	/// <summary>
	/// Provokes a call that waits for the slot of a session that is still closing. Documented (section 17.1, a device is counted by its identity, and the close of the session): the slot of a session is released when the session is closed and not before, so a call that waits for
	/// the device is not given the slot while the close of the holder still runs. The holder is blocked in the transport and its close waits for it (ten seconds of a twenty-second timeout, then two more); the waiting call is still waiting one tick before the close ends its wait,
	/// when the shell is no longer vouched for, and one tick before the abort, with the slot held all that time; it is admitted once the close has returned.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Slot_OfASessionThatIsStillClosing_IsNotGivenToAWaitingCall_UntilTheCloseHasReturned()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(configure: static options =>
		{
			options.SessionCloseTimeout = TimeSpan.FromSeconds(20);
			options.SessionAcquireTimeout = TimeSpan.FromMinutes(5);
		});
		INetTillerDeviceClient devices = provider.GetRequiredService<INetTillerDeviceClient>();
		DeviceSessionLease holder = await devices.OpenAsync(ChaosHost.Target(), cancellationToken: TestContext.Current.CancellationToken);
		DeviceSession session = holder.Session;
		gates.Arm("show version");
		Task<CommandResult> blocked = session.SendCommandAsync("show version", cancellationToken: TestContext.Current.CancellationToken);
		await EnteredAsync(gates);
		int timersBefore = _clock.LiveTimerCount;
		Task closing = holder.DisposeAsync().AsTask();
		await UntilAsync(() => _clock.LiveTimerCount > timersBefore, "The close never began to wait for the running operation.");
		Task<DeviceSessionLease> waiting = devices.OpenAsync(ChaosHost.Target(), cancellationToken: TestContext.Current.CancellationToken);
		await UntilAsync(() => Leases(provider).Waiters == 1, "The call never began to wait for the slot of the closing session.");
		int timersWithTheWaiter = _clock.LiveTimerCount;

		// Act
		_clock.Advance(TimeSpan.FromSeconds(10) - TimeSpan.FromTicks(1));
		await LetPendingWorkRunAsync();
		(bool admittedDuringTheDrain, long slotsDuringTheDrain) = (waiting.IsCompleted, Leases(provider).HeldSlots);
		_clock.Advance(TimeSpan.FromTicks(1));
		await UntilAsync(() => !session.IsShellStateKnown, "The close never gave up on the running operation at half the timeout.");
		await UntilAsync(() => _clock.LiveTimerCount == timersWithTheWaiter, "The close never gave the cancelled operation its grace.");
		await UntilAsync(() => gates.Transports[0].HeldToken.IsCancellationRequested, "The close never cancelled the running operation.");
		_clock.Advance(TimeSpan.FromSeconds(2) - TimeSpan.FromTicks(1));
		await LetPendingWorkRunAsync();
		(bool admittedBeforeTheAbort, bool closedBeforeTheAbort, long slotsBeforeTheAbort) = (waiting.IsCompleted, closing.IsCompleted, Leases(provider).HeldSlots);
		_clock.Advance(TimeSpan.FromTicks(1));
		await UntilAsync(() => closing.IsCompleted, "The close never returned after the abort.");
		await UntilAsync(() => waiting.IsCompleted, "The waiting call was not admitted when the close of the holder returned.");
		DeviceSessionLease admitted = await waiting;
		Exception? failure = await Record.ExceptionAsync(() => blocked);

		// Assert
		Assert.Equal((false, 1L), (admittedDuringTheDrain, slotsDuringTheDrain));
		Assert.Equal((false, false, 1L), (admittedBeforeTheAbort, closedBeforeTheAbort, slotsBeforeTheAbort));
		Assert.IsAssignableFrom<OperationCanceledException>(failure);
		Assert.Equal(1L, Leases(provider).HeldSlots);
		await admitted.DisposeAsync();
		Assert.Equal(0L, Leases(provider).HeldSlots);
	}
}
