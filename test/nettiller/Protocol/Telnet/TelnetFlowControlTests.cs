// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The hold of the writes after an XOFF, on its own and on a clock that a test moves: when it starts, when it ends (XON, the limit, the close), and which of several waiting writes ends it.
/// </summary>
public sealed class TelnetFlowControlTests
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(5);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The lock of the flow control, so that a test can make two of its calls one step; the product exposes none.
	[UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_gate")]
	private static extern ref Lock GateOf(TelnetFlowControl flow);

	private static async Task WaitForTimersAsync(TelnetManualClock clock, int count) =>
		Assert.True(await TelnetHarness.PollAsync(() => clock.TimerCount == count, TimeSpan.FromSeconds(10), Ct), $"Expected {count} armed timer(s), found {clock.TimerCount}.");

	[Fact]
	public void New_FlowControl_HoldsNothing()
	{
		TelnetFlowControl flow = new(new TelnetManualClock(), _limit);

		Assert.False(flow.IsHeld);
	}

	[Fact]
	public void Hold_HoldsTheOutput_UntilTheLimitPasses()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);

		flow.Hold();
		bool atOnce = flow.IsHeld;
		clock.Advance(_limit - TimeSpan.FromMilliseconds(1));
		bool justBefore = flow.IsHeld;
		clock.Advance(TimeSpan.FromMilliseconds(1));
		bool atTheLimit = flow.IsHeld;

		Assert.True(atOnce);
		Assert.True(justBefore);
		Assert.False(atTheLimit);
	}

	[Fact]
	public void Release_EndsTheHold()
	{
		TelnetFlowControl flow = new(new TelnetManualClock(), _limit);
		flow.Hold();

		flow.Release();

		Assert.False(flow.IsHeld);
	}

	[Fact]
	public void Release_WithoutAHold_ChangesNothing()
	{
		TelnetFlowControl flow = new(new TelnetManualClock(), _limit);

		flow.Release();

		Assert.False(flow.IsHeld);
	}

	[Fact]
	public void Hold_WhileHeldAndNotExpired_ChangesNothing_AndDoesNotExtendTheLimit()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		clock.Advance(TimeSpan.FromSeconds(3));

		flow.Hold();
		clock.Advance(TimeSpan.FromSeconds(2));

		Assert.False(flow.IsHeld);
	}

	[Fact]
	public void Hold_AfterClose_DoesNothing()
	{
		TelnetFlowControl flow = new(new TelnetManualClock(), _limit);
		flow.Close();

		flow.Hold();

		Assert.False(flow.IsHeld);
	}

	[Fact]
	public void Hold_ReplacesAnExpiredHold_WithAFreshLimit()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		clock.Advance(_limit + TimeSpan.FromSeconds(1));
		bool expired = !flow.IsHeld;

		flow.Hold();
		bool heldAgain = flow.IsHeld;
		clock.Advance(_limit - TimeSpan.FromSeconds(1));
		bool stillHeld = flow.IsHeld;
		clock.Advance(TimeSpan.FromSeconds(1));

		Assert.True(expired);
		Assert.True(heldAgain);
		Assert.True(stillHeld);
		Assert.False(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_WithNothingHeld_ReturnsFalseAtOnce()
	{
		TelnetFlowControl flow = new(new TelnetManualClock(), _limit);

		bool expired = await flow.WaitWhileHeldAsync(Ct);

		Assert.False(expired);
	}

	[Fact]
	public async Task WaitWhileHeld_EndsWithFalse_WhenTheDeviceSendsXon()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		Task<bool> wait = flow.WaitWhileHeldAsync(Ct).AsTask();
		await WaitForTimersAsync(clock, 1);

		flow.Release();
		bool expired = await wait.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.False(expired);
	}

	[Fact]
	public async Task WaitWhileHeld_EndsWithTrue_WhenTheLimitPassesWhileItWaits()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		Task<bool> wait = flow.WaitWhileHeldAsync(Ct).AsTask();
		await WaitForTimersAsync(clock, 1);

		clock.Advance(_limit);
		bool expired = await wait.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.True(expired);
		Assert.False(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_WhenTheLimitPassedBeforeItStarted_EndsTheHoldAtOnce_AndOnlyOnce()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		clock.Advance(_limit + TimeSpan.FromSeconds(1));

		bool first = await flow.WaitWhileHeldAsync(Ct);
		bool second = await flow.WaitWhileHeldAsync(Ct);

		Assert.True(first);
		Assert.False(second);
	}

	[Fact]
	public async Task WaitWhileHeld_OfTwoWrites_WhenTheLimitPasses_EndsTheHoldInExactlyOne()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		Task<bool> first = flow.WaitWhileHeldAsync(Ct).AsTask();
		Task<bool> second = flow.WaitWhileHeldAsync(Ct).AsTask();
		await WaitForTimersAsync(clock, 2);

		clock.Advance(_limit);
		bool[] results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.Equal(1, results.Count(static expired => expired));
		Assert.False(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_IsEndedByItsToken_WithoutEndingTheHold()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		using CancellationTokenSource cancel = new();
		Task<bool> wait = flow.WaitWhileHeldAsync(cancel.Token).AsTask();
		await WaitForTimersAsync(clock, 1);

		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await wait.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		Assert.True(flow.IsHeld);
	}

	[Fact]
	public async Task Close_WakesTheWaitingWrites_WithFalse()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		Task<bool> wait = flow.WaitWhileHeldAsync(Ct).AsTask();
		await WaitForTimersAsync(clock, 1);

		flow.Close();
		bool expired = await wait.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.False(expired);
		Assert.False(flow.IsHeld);
	}

	[Fact]
	public async Task WaitWhileHeld_WhenXonAndANewXoffFollowWhileItWaits_WaitsForTheNewHold()
	{
		TelnetManualClock clock = new();
		TelnetFlowControl flow = new(clock, _limit);
		flow.Hold();
		Task<bool> wait = flow.WaitWhileHeldAsync(Ct).AsTask();
		await WaitForTimersAsync(clock, 1);

		int timersBefore = clock.TimersCreated;

		// The gate makes the XON and the XOFF one step: the waiter, woken by the XON, cannot look at the hold before the XOFF has set the new one.
		lock (GateOf(flow))
		{
			flow.Release();
			flow.Hold();
		}

		// The waiter looks again and arms a second timer for the new hold; had it returned with the first hold it would be completed and arm none.
		_ = await TelnetHarness.PollAsync(() => clock.TimersCreated > timersBefore || wait.IsCompleted, TimeSpan.FromSeconds(10), Ct);
		bool endedWithTheFirstHold = wait.IsCompleted;
		flow.Release();
		bool expired = await wait.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		Assert.False(endedWithTheFirstHold);
		Assert.False(expired);
	}
}
