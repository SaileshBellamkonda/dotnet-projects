// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.CircuitBreakerFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The bound on the table of the circuit breaker: which devices take a place, that the table never holds more than its limit however many devices fail, and the rule for a full table (a new device may replace only an entry that is not active and has been
/// idle for at least one cooldown, the one that changed longest ago; when none qualifies the new device is not tracked and is allowed), driven directly over a fake clock with a cooldown of thirty seconds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerGuardTableTests
{
	private static readonly TimeSpan _cooldown = TimeSpan.FromSeconds(30);

	private static void Step(ManualTimeProvider time) => time.Advance(TimeSpan.FromSeconds(1));

	/// <summary>
	/// Verifies that a device that connects, however many there are, takes no place in the table.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfConnections_TakesNoPlaceInTheTable()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), capacity: 4);

		// Act
		for (int device = 0; device < 1000; device++)
		{
			ConnectionAttempt attempt = Attempt($"device-{device}:22");
			_ = await AskAsync(guard, attempt);
			await guard.ObserveAsync(attempt, Connected());
		}

		// Assert
		Assert.Equal(0, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the table never holds more than its limit, however many devices fail to connect: ten failing devices with a limit of three leave three.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfMoreFailingDevicesThanTheLimit_KeepsTheLimit()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 3, capacity: 3);

		// Act
		for (int device = 0; device < 10; device++)
		{
			await FailAsync(guard, $"device-{device}:22", 1);
			Step(time);
		}

		// Assert
		Assert.Equal(3, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that more failing devices than the table holds do not keep one another from opening a circuit: four devices fail round-robin within one cooldown with a limit of three and a threshold of two, and the three that have a place each reach their threshold and
	/// open, while the fourth is not tracked and is allowed. A table that replaced its oldest entry for every newcomer would drop each device just before its next failure, and no circuit would ever open.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfOneMoreFailingDeviceThanTheLimit_StillOpensTheCircuitsThatHaveAPlace()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 2, capacity: 3);
		string[] devices = ["device-a:22", "device-b:22", "device-c:22", "device-d:22"];

		// Act
		for (int round = 0; round < 3; round++)
		{
			foreach (string device in devices)
			{
				await FailAsync(guard, device, 1);
				Step(time);
			}
		}

		ConnectionGuardDecision untracked = await AskAsync(guard, Attempt("device-d:22"));

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("device-a:22"));
		Assert.Equal(BreakerState.Open, guard.StateOf("device-b:22"));
		Assert.Equal(BreakerState.Open, guard.StateOf("device-c:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-d:22"));
		Assert.True(untracked.Allowed);
		Assert.Equal(3, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that a new device does not replace an entry that has been idle for less than one cooldown, by one tick: the new device is not tracked and the entry keeps its count, so its next failure opens the circuit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_KeepsAnEntryThatHasBeenIdleForOneTickLessThanTheCooldown()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 2, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(_cooldown - TimeSpan.FromTicks(1));

		// Act
		await FailAsync(guard, "device-b:22", 1);
		await FailAsync(guard, "device-a:22", 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("device-a:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-b:22"));
		Assert.Equal(1, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that a new device replaces an entry that has been idle for exactly one cooldown: the new device is tracked and counts from its first failure, and the replaced device starts again from no failures.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_ReplacesAnEntryThatHasBeenIdleForExactlyTheCooldown()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 2, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(_cooldown);

		// Act
		await FailAsync(guard, "device-b:22", 1);
		await FailAsync(guard, "device-b:22", 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("device-b:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-a:22"));
		Assert.Equal(1, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that an open circuit whose cooldown is still running is never replaced: a new device that fails 29 seconds after the circuit opened is not tracked and is allowed, and the circuit still refuses.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_NeverReplacesAnOpenCircuitWhoseCooldownIsRunning()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 1, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(TimeSpan.FromSeconds(29));

		// Act
		await FailAsync(guard, "device-b:22", 1);
		ConnectionGuardDecision a = await AskAsync(guard, Attempt("device-a:22"));
		ConnectionGuardDecision b = await AskAsync(guard, Attempt("device-b:22"));

		// Assert
		Assert.False(a.Allowed);
		Assert.True(b.Allowed);
		Assert.Equal(BreakerState.Open, guard.StateOf("device-a:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-b:22"));
		Assert.Equal(1, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that an open circuit whose cooldown has passed may be replaced: it would let a probe through now, so it is no longer protecting the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_ReplacesAnOpenCircuitOnceItsCooldownHasPassed()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 1, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(_cooldown);

		// Act
		await FailAsync(guard, "device-b:22", 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("device-b:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-a:22"));
		Assert.Equal(1, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that a circuit with a probe in flight is never replaced, however long it has been idle: the probe is how the circuit learns, and the new device is not tracked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_NeverReplacesACircuitWithAProbeInFlight()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 1, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(_cooldown);
		_ = await AskAsync(guard, Attempt("device-a:22"));
		time.Advance(TimeSpan.FromHours(1));

		// Act
		await FailAsync(guard, "device-b:22", 1);

		// Assert
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf("device-a:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-b:22"));
		Assert.True((await AskAsync(guard, Attempt("device-b:22"))).Allowed);
		Assert.Equal(1, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the idle time of a half-open circuit whose probe was given back counts from the moment the probe was let through, not from the failure that opened the circuit: 29 seconds after the probe the circuit is kept, at 30 seconds it is replaced.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_CountsTheIdleTimeOfAHalfOpenCircuitFromItsProbe()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 1, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(_cooldown);
		ConnectionAttempt probe = Attempt("device-a:22");
		_ = await AskAsync(guard, probe);
		await guard.ObserveAsync(probe, Cancelled());
		time.Advance(TimeSpan.FromSeconds(29));

		// Act
		await FailAsync(guard, "device-b:22", 1);
		BreakerState kept = guard.StateOf("device-a:22");
		time.Advance(TimeSpan.FromSeconds(1));
		await FailAsync(guard, "device-b:22", 1);

		// Assert
		Assert.Equal(BreakerState.HalfOpen, kept);
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-a:22"));
		Assert.Equal(BreakerState.Open, guard.StateOf("device-b:22"));
	}

	/// <summary>
	/// Verifies that the idle time of a half-open circuit counts from its latest probe: a probe that was given back and let through again 10 seconds later is idle for 29 seconds 29 seconds after the second probe, and is kept, and replaced at 30.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_CountsTheIdleTimeOfAHalfOpenCircuitFromItsLatestProbe()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 1, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(_cooldown);
		ConnectionAttempt first = Attempt("device-a:22");
		_ = await AskAsync(guard, first);
		await guard.ObserveAsync(first, Cancelled());
		time.Advance(TimeSpan.FromSeconds(10));
		ConnectionAttempt second = Attempt("device-a:22");
		_ = await AskAsync(guard, second);
		await guard.ObserveAsync(second, Cancelled());
		time.Advance(TimeSpan.FromSeconds(29));

		// Act
		await FailAsync(guard, "device-b:22", 1);
		BreakerState kept = guard.StateOf("device-a:22");
		time.Advance(TimeSpan.FromSeconds(1));
		await FailAsync(guard, "device-b:22", 1);

		// Assert
		Assert.Equal(BreakerState.HalfOpen, kept);
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-a:22"));
		Assert.Equal(BreakerState.Open, guard.StateOf("device-b:22"));
	}

	/// <summary>
	/// Verifies that among the entries that may be replaced the one that has been idle the longest is replaced: with two entries idle for more than a cooldown, the newer one keeps its count, so its next failure opens the circuit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_ReplacesTheEntryThatHasBeenIdleTheLongest()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 2, capacity: 2);
		await FailAsync(guard, "device-a:22", 1);
		Step(time);
		await FailAsync(guard, "device-b:22", 1);
		time.Advance(TimeSpan.FromSeconds(40));

		// Act
		await FailAsync(guard, "device-c:22", 1);
		await FailAsync(guard, "device-b:22", 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("device-b:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-a:22"));
		Assert.Equal(2, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the age of an entry is the time of its last failure: with a threshold of three and a limit of two, the device that failed first and failed again later is not the one replaced, and its third failure opens the circuit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_CountsTheAgeOfAnEntryFromItsLastFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 3, capacity: 2);
		await FailAsync(guard, "device-a:22", 1);
		Step(time);
		await FailAsync(guard, "device-b:22", 1);
		Step(time);
		await FailAsync(guard, "device-a:22", 1);
		time.Advance(TimeSpan.FromSeconds(40));

		// Act
		await FailAsync(guard, "device-c:22", 1);
		await FailAsync(guard, "device-a:22", 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("device-a:22"));
		Assert.Equal(2, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that a new entry is as old as its first failure and no older: when a replaced device leaves a place that the next new device takes, that entry is not idle and is not replaced in its turn, whatever the place it holds; the device that has been idle
	/// the longest is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAFullTable_DoesNotReplaceAnEntryThatIsNew()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 2, capacity: 2);
		await FailAsync(guard, "device-p:22", 1);
		Step(time);
		await FailAsync(guard, "device-q:22", 1);
		time.Advance(TimeSpan.FromSeconds(40));
		await FailAsync(guard, "device-r:22", 1);

		// Act
		await FailAsync(guard, "device-s:22", 1);
		await FailAsync(guard, "device-r:22", 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("device-r:22"));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-q:22"));
		Assert.Equal(2, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies what happens to a device that finds no place: when no entry can be replaced the device is not tracked, however often it fails, and it is allowed. This is the guard failing open for that device, while the entries it holds go on counting.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_WhenNothingCanBeReplaced_DoesNotTrackTheNewDeviceAndAllowsIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 2, capacity: 1);
		await FailAsync(guard, "device-a:22", 1);

		// Act
		await FailAsync(guard, "device-b:22", 5);
		ConnectionGuardDecision b = await AskAsync(guard, Attempt("device-b:22"));
		await FailAsync(guard, "device-a:22", 1);

		// Assert
		Assert.True(b.Allowed);
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-b:22"));
		Assert.Equal(BreakerState.Open, guard.StateOf("device-a:22"));
		Assert.Equal(1, guard.TrackedDevices);
	}
}
