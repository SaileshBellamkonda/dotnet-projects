// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The two edges of the end of a hold by its limit, in a fixed order on a clock that a test moves: a write that starts waiting when the limit has already passed, and a write whose limit timer fired but whose
/// hold was ended or replaced (by an XON, the close, another write or a new XOFF) before the write came to end it.
/// </summary>
public sealed class TelnetFlowControlExpiryWindowTests
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(5);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// A failsafe only: every wait of these tests is over by the time it is awaited, so a regression fails the test instead of hanging it.
	private static Task<bool> SettleAsync(ValueTask<bool> wait) => wait.AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2500)]
	public async Task WaitWhileHeld_WhenTheHoldIsAtOrPastItsLimitAsTheWaitStarts_EndsTheHoldAtOnce(int millisecondsPastTheLimit)
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		clock.Advance(_limit + TimeSpan.FromMilliseconds(millisecondsPastTheLimit));

		bool expired = await SettleAsync(flow.WaitWhileHeldAsync(Ct));

		Assert.True(expired);
		Assert.False(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_WhenXonComesAfterTheLimitTimerFired_ReturnsFalse_AndLeavesTheFlowControlUsable()
	{
		TelnetManualClock clock = new();
		TelnetExpiryWindowClock window = new(clock);
		TelnetFlowControl flow = new(window, _limit);
		flow.Hold();
		window.TimerCreated = fire =>
		{
			fire();
			flow.Release();
		};

		bool expired = await SettleAsync(flow.WaitWhileHeldAsync(Ct));
		bool heldAfterTheXon = flow.IsHeld;
		flow.Hold();

		Assert.False(expired);
		Assert.False(heldAfterTheXon);
		Assert.True(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_WhenTheConnectionClosesAfterTheLimitTimerFired_ReturnsFalse_AndHoldsNothingAfterwards()
	{
		TelnetManualClock clock = new();
		TelnetExpiryWindowClock window = new(clock);
		TelnetFlowControl flow = new(window, _limit);
		flow.Hold();
		window.TimerCreated = fire =>
		{
			fire();
			flow.Close();
		};

		bool expired = await SettleAsync(flow.WaitWhileHeldAsync(Ct));
		flow.Hold();

		Assert.False(expired);
		Assert.False(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_OfTwoWrites_WhenTheSecondEndsTheHoldAfterTheLimitTimerOfTheFirstFired_OnlyTheSecondReportsTheLimit()
	{
		TelnetManualClock clock = new();
		TelnetExpiryWindowClock window = new(clock);
		TelnetFlowControl flow = new(window, _limit);
		flow.Hold();
		Task<bool>? second = null;
		bool secondStarted = false;
		window.TimerCreated = fire =>
		{
			fire();

			// The first write has not looked at its timer yet. The second write starts now, arms its own timer (which this handler fires at once) and ends the hold before the first one can.
			if (!secondStarted)
			{
				secondStarted = true;
				second = flow.WaitWhileHeldAsync(Ct).AsTask();
			}
		};

		bool first = await SettleAsync(flow.WaitWhileHeldAsync(Ct));

		Assert.NotNull(second);
		Assert.True(second.IsCompleted);
		Assert.False(first);
		Assert.True(await second);
		Assert.False(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_WhenANewXoffReplacesTheExpiredHoldAfterTheLimitTimerFired_WaitsForTheNewHold_AndEndsItAtItsOwnLimit()
	{
		TelnetManualClock clock = new();
		TelnetExpiryWindowClock window = new(clock);
		TelnetFlowControl flow = new(window, _limit);
		flow.Hold();
		List<Action> timers = [];
		window.TimerCreated = fire =>
		{
			timers.Add(fire);
			if (timers.Count == 1)
			{
				// The limit passes, the timer fires, and the device sends a new XOFF before the write ends the old hold: the new XOFF replaces the old hold, which ran out.
				clock.Advance(_limit);
				fire();
				flow.Hold();
			}
		};

		Task<bool> wait = flow.WaitWhileHeldAsync(Ct).AsTask();
		bool endedWithTheOldHold = wait.IsCompleted;
		bool newHoldIsHeld = flow.IsHeld;
		int timersOfTheWrite = timers.Count;
		clock.Advance(_limit);
		timers[1]();
		bool expired = await wait.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.False(endedWithTheOldHold);
		Assert.True(newHoldIsHeld);
		Assert.Equal(2, timersOfTheWrite);
		Assert.True(expired);
		Assert.False(flow.IsHeld);
	}
}
