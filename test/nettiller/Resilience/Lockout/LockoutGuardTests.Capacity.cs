// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.Lockout.LockoutGuardFixtures;

namespace GoldBull.NetTiller.Resilience.Lockout;

public sealed partial class LockoutGuardTests
{
	/// <summary>
	/// Verifies that a fleet that has more failing pairs than the table holds, failing round-robin within one cooldown, still lets the pairs that are in the table reach the limit: with room for two pairs and three pairs that fail in turn, the first two are
	/// locked, and the third is never counted and so is never refused. A table that replaced the pair that was counted least recently, or the one with the lowest count, would push every pair out before its next refusal and lock none.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfMoreFailingPairsThanTheTable_WithinOneCooldown_LetsTheFirstPairsReachTheLimit()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 2);
		string[] devices = ["device-x:22", "device-y:22", "device-z:22"];

		// Act: three rounds in which each of the three pairs fails once, a second apart
		for (int round = 0; round < 3; round++)
		{
			foreach (string device in devices)
			{
				await RefuseAsync(guard, Attempt(device), 1);
				clock.Advance(TimeSpan.FromSeconds(1));
			}
		}

		// Assert
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("device-y:22"), Ct)).Allowed);
		Assert.True((await AskAsync(guard, Attempt("device-z:22"), Ct)).Allowed);
		Assert.Equal(0, guard.RefusalsOf("device-z:22", FINGERPRINT));
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies the edge of the idle time on the side that keeps the pair: a pair that was counted one tick less than a cooldown ago is not replaced, the new pair is not counted, and the table is unchanged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_DoesNotReplaceAPairThatWasCountedOneTickLessThanACooldownAgo()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 1);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromTicks(1));

		// Act
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(1, guard.TrackedEntries);
		Assert.Equal(1, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies the edge of the idle time on the side that replaces the pair: a pair that was counted exactly one cooldown ago is replaced by the new pair.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_ReplacesAPairThatWasCountedExactlyOneCooldownAgo()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 1);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(_cooldown);

		// Act
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(1, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that among the pairs that have been idle for a cooldown the one that was counted longest ago is replaced, and that a pair that has not been idle that long stays: with room for three pairs, the pairs counted at 0 seconds and 1 second are idle
	/// for a cooldown, the pair counted at ten minutes is not, and the new pair takes the place of the first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_ReplacesTheIdlePairThatWasCountedLongestAgo()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 3);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-y:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(599));
		await RefuseAsync(guard, Attempt("device-w:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(301));

		// Act
		await RefuseAsync(guard, Attempt("device-z:22"), 1);

		// Assert
		Assert.Equal(3, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-w:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that the pair that was counted longest ago is the one that is replaced, whatever the order in which the pairs entered the table: with room for two pairs, the pair that entered first was counted again after the other, so the other is the
	/// one that has been idle longest and is replaced.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_ReplacesThePairCountedLongestAgo_NotThePairThatEnteredFirst()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-y:22"), 1);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(_cooldown);

		// Act
		await RefuseAsync(guard, Attempt("device-z:22"), 1);

		// Assert
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that the idle time is measured from the last refusal that was counted and not from the first: a pair that was counted at 0 and again ten minutes later has been idle for five minutes when fifteen minutes have passed, and the new pair does
	/// not replace it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_DoesNotReplaceAPairThatWasCountedAgainWithinTheLastCooldown()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 3, cooldown: _cooldown, capacity: 1);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(10));
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(5));

		// Act
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(1, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(0, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that a pair that is close to its lock survives a long stream of new pairs within one cooldown, the way a fleet that is larger than the table presents itself, and that its next refusal then locks it: with room for two pairs, a pair that was
	/// counted twice is still there, with its count, after five newcomers, and the third refusal refuses the next attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAStreamOfNewPairs_DoesNotPushOutAPairThatIsCloseToItsLock_AndItsNextRefusalLocksIt()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 2);

		// Act
		for (int newcomer = 0; newcomer < 5; newcomer++)
		{
			await RefuseAsync(guard, Attempt($"newcomer-{newcomer}:22"), 1);
		}

		// Assert
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.True((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that a pair that is in a cooldown is never replaced, even when it is the pair that was counted first: with room for two pairs, one of them locked, the new pair is not counted while the other pair has not been idle for a cooldown, the
	/// locked pair stays locked, and when its cooldown has ended, so that it has been idle for a cooldown, it is replaced, while the other pair, which has not been idle that long, stays.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfANewPair_NeverReplacesAPairThatIsInACooldown_EvenWhenItWasCountedFirst()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 2, cooldown: _cooldown, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 2);
		clock.Advance(TimeSpan.FromSeconds(1));
		await RefuseAsync(guard, Attempt("device-y:22"), 1);
		clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(1));

		// Act and Assert: the locked pair is still in its cooldown and the other pair is not idle, so the new pair is not counted
		await RefuseAsync(guard, Attempt("device-z:22"), 1);
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-z:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);

		// the cooldown has ended one tick later: the pair that was locked has been idle for a cooldown and is replaced
		clock.Advance(TimeSpan.FromTicks(1));
		await RefuseAsync(guard, Attempt("device-z:22"), 1);
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies what happens when no pair can be replaced because every pair is in a cooldown: the new pair is not counted and no cooldown is given up. Once the cooldowns have ended, the pair that was counted longest ago is replaced.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_WhenEveryPairIsInACooldown_DoesNotCountTheNewPair_UntilACooldownEnds()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeviceLockoutGuard guard = Guard(clock, maxRefusals: 2, cooldown: _cooldown, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 2);
		await RefuseAsync(guard, Attempt("device-y:22"), 2);

		// Act
		await RefuseAsync(guard, Attempt("device-z:22"), 1);

		// Assert: not counted, both cooldowns kept
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-z:22", FINGERPRINT));
		Assert.False((await AskAsync(guard, Attempt("device-x:22"), Ct)).Allowed);
		Assert.False((await AskAsync(guard, Attempt("device-y:22"), Ct)).Allowed);

		// the cooldowns have ended: the pair that was counted longest ago is replaced
		clock.Advance(_cooldown);
		await RefuseAsync(guard, Attempt("device-z:22"), 1);
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(0, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(2, guard.RefusalsOf("device-y:22", FINGERPRINT));
		Assert.Equal(1, guard.RefusalsOf("device-z:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that a count that was already tracked is still counted when the table is full: only a new pair needs room.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfATrackedPairAtTheCapacity_NeedsNoRoom()
	{
		// Arrange
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3, capacity: 2);
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Act
		await RefuseAsync(guard, Attempt("device-x:22"), 1);
		await RefuseAsync(guard, Attempt("device-y:22"), 1);

		// Assert
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(2, guard.RefusalsOf("device-x:22", FINGERPRINT));
		Assert.Equal(2, guard.RefusalsOf("device-y:22", FINGERPRINT));
	}

	/// <summary>
	/// Verifies that refusals of one pair that arrive together from many threads leave the count at the limit, make exactly one entry and lock the pair: the count never runs past the limit and the table never holds a second entry for the pair.
	/// The threads are released together by a gate, and the test waits for all of them without a sleep.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	public async Task ObserveAsync_OfManyConcurrentRefusalsOfOnePair_LeavesTheCountAtTheLimit()
	{
		// Arrange
		const int callers = 64;
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 5);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task[] tasks = [.. Enumerable.Range(0, callers).Select(caller => Task.Run(async () =>
		{
			await gate.Task;
			await guard.ObserveAsync(Attempt(), Refused());
			_ = await guard.EvaluateAsync(Attempt(), Ct);
		}, Ct))];

		// Act
		gate.SetResult();
		await Task.WhenAll(tasks).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(5, guard.RefusalsOf(DEVICE, FINGERPRINT));
		Assert.Equal(1, guard.TrackedEntries);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that once the refusals that reach the limit have all completed, no attempt that starts afterwards is allowed, however many ask at once: in many rounds, the callers that refuse are released together by a gate, and then the callers that ask are
	/// released together by another gate, and every answer is a refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 120_000)]
	public async Task ObserveAsync_OfConcurrentRefusalsThatReachTheLimit_LocksBeforeAnyLaterAttemptIsAllowed()
	{
		// Arrange
		const int rounds = 25;
		const int limit = 8;
		const int askers = 16;

		for (int round = 0; round < rounds; round++)
		{
			DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: limit);
			TaskCompletionSource refuseGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Task[] refusals = [.. Enumerable.Range(0, limit).Select(caller => Task.Run(async () =>
			{
				await refuseGate.Task;
				await guard.ObserveAsync(Attempt(), Refused());
			}, Ct))];

			// Act
			refuseGate.SetResult();
			await Task.WhenAll(refusals).WaitAsync(TestContext.Current.CancellationToken);
			TaskCompletionSource askGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Task<bool>[] questions = [.. Enumerable.Range(0, askers).Select(caller => Task.Run(async () =>
			{
				await askGate.Task;
				return (await guard.EvaluateAsync(Attempt(), Ct)).Allowed;
			}, Ct))];
			askGate.SetResult();
			bool[] allowed = await Task.WhenAll(questions).WaitAsync(TestContext.Current.CancellationToken);

			// Assert
			Assert.DoesNotContain(true, allowed);
			Assert.Equal(limit, guard.RefusalsOf(DEVICE, FINGERPRINT));
		}
	}

	/// <summary>
	/// Verifies that refusals of many different devices that arrive together from many threads never make the table larger than its capacity.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	public async Task ObserveAsync_OfManyConcurrentDevicesBeyondTheCapacity_KeepsTheTableAtTheCapacity()
	{
		// Arrange
		const int devices = 200;
		DeviceLockoutGuard guard = Guard(new ManualTimeProvider(), maxRefusals: 3, capacity: 50);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task[] tasks = [.. Enumerable.Range(0, devices).Select(index => Task.Run(async () =>
		{
			await gate.Task;
			await guard.ObserveAsync(Attempt($"device-{index}:22"), Refused());
		}, Ct))];

		// Act
		gate.SetResult();
		await Task.WhenAll(tasks).WaitAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(50, guard.TrackedEntries);
	}
}
