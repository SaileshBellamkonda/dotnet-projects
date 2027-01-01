// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tests of the time window of the manager (RFC 3414 sections 2.3 and 3.2 step 7b), on a manual clock.</summary>
[Trait("Category", "Pending")]
public sealed class UsmTimeWindowTests
{
	private readonly ManualTimeProvider _time = new();

	private UsmEngineState Synchronized(int boots, int time)
	{
		UsmEngineState state = new(_time);
		state.Learn(UsmVectors.Hex(UsmVectors.ENGINE_ID));
		Assert.True(state.TryAccept(boots, time));
		return state;
	}

	[Fact]
	public void ANewEngine_StartsAtZero_AndTakesTheFirstVerifiedTime()
	{
		UsmEngineState state = new(_time);
		state.Learn(UsmVectors.Hex(UsmVectors.ENGINE_ID));
		Assert.Equal((0, 0), (state.Boots, state.Time));

		Assert.True(state.TryAccept(3, 1000));

		Assert.Equal((3, 1000), (state.Boots, state.Time));
	}

	[Fact]
	public void Time_AdvancesWithTheClock()
	{
		UsmEngineState state = Synchronized(1, 100);

		_time.Advance(TimeSpan.FromSeconds(30));

		Assert.Equal(130, state.Time);
	}

	// Step 7b.2: 150 seconds behind is the edge; ahead is never refused.
	[Theory]
	[InlineData(1, 1000 - 150, true)]
	[InlineData(1, 1000 - 151, false)]
	[InlineData(1, 5000, true)]
	[InlineData(2, 0, true)]
	[InlineData(0, 1000, false)]
	[InlineData(int.MaxValue, 1000, false)]
	public void TryAccept_KeepsTheWindow(int boots, int time, bool expected) => Assert.Equal(expected, Synchronized(1, 1000).TryAccept(boots, time));

	// Step 7b.1: an older time inside the window does not move the notion back.
	[Fact]
	public void AnOlderTime_DoesNotMoveTheClockBack()
	{
		UsmEngineState state = Synchronized(1, 1000);

		Assert.True(state.TryAccept(1, 900));

		Assert.Equal(1000, state.Time);
	}

	// Section 2.3: another engine identifier starts over.
	[Fact]
	public void Learn_AnotherEngine_ForgetsTheTime()
	{
		UsmEngineState state = Synchronized(4, 400);

		state.Learn(UsmVectors.Hex("800000000102030405"));

		Assert.Equal((0, 0), (state.Boots, state.Time));
	}
}
