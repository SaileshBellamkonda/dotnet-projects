// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="LoopBackoff"/>'s exponential-growth, cap, reset and per-instance-isolation behavior directly,
/// without racing a real <see cref="Task.Delay(TimeSpan, TimeProvider, CancellationToken)"/> timer the way
/// <c>WorkItemPumpTests</c> deliberately avoids doing (see that class's own remarks).
/// </summary>
public sealed class LoopBackoffTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CurrentDelay_Initially_IsZero()
		=> Assert.Equal(TimeSpan.Zero, new LoopBackoff(TimeSpan.FromMinutes(1)).CurrentDelay);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RecordFailure_FirstFailure_ReturnsTheRequestedDelay()
	{
		LoopBackoff backoff = new(TimeSpan.FromMinutes(1));

		Assert.Equal(TimeSpan.FromSeconds(5), backoff.RecordFailure(5));
		Assert.Equal(TimeSpan.FromSeconds(5), backoff.CurrentDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RecordFailure_RepeatedFailures_DoublesEachTime()
	{
		LoopBackoff backoff = new(TimeSpan.FromMinutes(1));

		backoff.RecordFailure(5);
		Assert.Equal(TimeSpan.FromSeconds(10), backoff.RecordFailure(5));
		Assert.Equal(TimeSpan.FromSeconds(20), backoff.RecordFailure(5));
		Assert.Equal(TimeSpan.FromSeconds(40), backoff.RecordFailure(5));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RecordFailure_GrowthPastTheMaximum_IsClamped()
	{
		LoopBackoff backoff = new(TimeSpan.FromSeconds(30));

		backoff.RecordFailure(20); // 20
		Assert.Equal(TimeSpan.FromSeconds(30), backoff.RecordFailure(20)); // would double to 40, clamped to 30
		Assert.Equal(TimeSpan.FromSeconds(30), backoff.RecordFailure(20)); // stays at the cap
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RecordFailure_ZeroOrNegativeRequest_ResetsLikeASuccess(int requestedSeconds)
	{
		LoopBackoff backoff = new(TimeSpan.FromMinutes(1));
		backoff.RecordFailure(5);

		TimeSpan result = backoff.RecordFailure(requestedSeconds);

		Assert.Equal(TimeSpan.Zero, result);
		Assert.Equal(TimeSpan.Zero, backoff.CurrentDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RecordSuccess_AfterFailures_ResetsToZero()
	{
		LoopBackoff backoff = new(TimeSpan.FromMinutes(1));
		backoff.RecordFailure(5);
		backoff.RecordFailure(5);

		backoff.RecordSuccess();

		Assert.Equal(TimeSpan.Zero, backoff.CurrentDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RecordFailure_AfterAReset_StartsOverAtTheRequestedDelay()
	{
		LoopBackoff backoff = new(TimeSpan.FromMinutes(1));
		backoff.RecordFailure(5);
		backoff.RecordFailure(5);
		backoff.RecordSuccess();

		Assert.Equal(TimeSpan.FromSeconds(5), backoff.RecordFailure(5));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TwoInstances_AreIndependent()
	{
		// The whole reason this is one instance per dispatch loop rather than one shared pump-wide: a failure on
		// one loop must never widen the delay another, healthy loop reads before its own next fetch.
		LoopBackoff strugglingLoop = new(TimeSpan.FromMinutes(1));
		LoopBackoff healthyLoop = new(TimeSpan.FromMinutes(1));

		strugglingLoop.RecordFailure(5);
		strugglingLoop.RecordFailure(5);
		strugglingLoop.RecordFailure(5);

		Assert.Equal(TimeSpan.Zero, healthyLoop.CurrentDelay);
	}
}
