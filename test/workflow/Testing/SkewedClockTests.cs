// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Testing.Internal;

namespace GoldBull.Workflow.Testing;

/// <summary>
/// Tests the clock of the test environment: it may start anywhere and only moves forward, while its timers and
/// timestamps stay those of the system so that the engine keeps polling.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SkewedClockTests
{
	private static readonly DateTimeOffset _past = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

	// Far longer than a test takes, so a clock that reads within it has moved by the offset only.
	private static readonly TimeSpan _slack = TimeSpan.FromMinutes(5);

	[Fact]
	public void GetUtcNow_WithoutAStartTime_IsTheSystemTime()
	{
		SkewedClock clock = new();

		AssertNear(TimeProvider.System.GetUtcNow(), clock.GetUtcNow());
	}

	[Fact]
	public void GetUtcNow_WithAStartTimeInThePast_RunsOnFromIt()
	{
		SkewedClock clock = new(_past);

		AssertNear(_past, clock.GetUtcNow());
	}

	[Fact]
	public void AdvanceTo_ALaterTime_ShowsAtLeastThatTime()
	{
		SkewedClock clock = new(_past);

		clock.AdvanceTo(_past.AddDays(7));

		AssertNear(_past.AddDays(7), clock.GetUtcNow());
	}

	[Fact]
	public void AdvanceTo_AnEarlierTime_LeavesTheClock()
	{
		SkewedClock clock = new(_past);
		clock.AdvanceTo(_past.AddDays(7));

		clock.AdvanceTo(_past.AddDays(1));

		AssertNear(_past.AddDays(7), clock.GetUtcNow());
	}

	[Fact]
	public async Task CreateTimer_AfterAnAdvance_IsStillARealTimer()
	{
		SkewedClock clock = new(_past);
		long started = clock.GetTimestamp();

		clock.AdvanceTo(_past.AddYears(1));
		await Task.Delay(TimeSpan.FromMilliseconds(10), clock, TestContext.Current.CancellationToken).WaitAsync(_slack, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.InRange(clock.GetElapsedTime(started), TimeSpan.Zero, _slack);
	}

	private static void AssertNear(DateTimeOffset expected, DateTimeOffset actual)
		=> Assert.InRange(actual, expected, expected + _slack);
}
