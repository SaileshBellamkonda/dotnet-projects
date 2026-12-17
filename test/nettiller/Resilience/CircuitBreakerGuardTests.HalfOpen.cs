// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.CircuitBreakerFixtures;

namespace GoldBull.NetTiller.Resilience;

public sealed partial class CircuitBreakerGuardTests
{
	/// <summary>
	/// Verifies that an open circuit refuses until the cooldown has passed and not a tick longer: one tick before the cooldown it refuses, at the cooldown the attempt is let through as the probe and the circuit is half-open.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_OnAnOpenCircuit_RefusesUntilTheCooldownHasPassed()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, cooldownSeconds: 30);
		await OpenAsync(guard, DEVICE);

		// Act
		time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
		ConnectionGuardDecision early = await AskAsync(guard, Attempt());
		BreakerState stateEarly = guard.StateOf(DEVICE);
		time.Advance(TimeSpan.FromTicks(1));
		ConnectionGuardDecision probe = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(early.Allowed);
		Assert.Equal(BreakerState.Open, stateEarly);
		Assert.True(probe.Allowed);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that while the probe is in flight every other attempt is refused with the same reason code, however often it is asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_WhileTheProbeIsInFlight_RefusesEveryOtherAttempt()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		_ = await AskAsync(guard, probe);

		// Act
		ConnectionGuardDecision second = await AskAsync(guard, Attempt());
		time.Advance(TimeSpan.FromHours(1));
		ConnectionGuardDecision third = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(second.Allowed);
		Assert.Equal("circuit-breaker.open", second.ReasonCode);
		Assert.False(third.Allowed);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that a probe that connects closes the circuit: every attempt is allowed again, the device has no entry, and the count starts again from nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAProbeThatConnected_ClosesTheCircuit()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, threshold: 3);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		_ = await AskAsync(guard, probe);

		// Act
		await guard.ObserveAsync(probe, Connected());
		ConnectionGuardDecision first = await AskAsync(guard, Attempt());
		ConnectionGuardDecision second = await AskAsync(guard, Attempt());
		await FailAsync(guard, DEVICE, 2);
		ConnectionGuardDecision afterTwoFailures = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(first.Allowed);
		Assert.True(second.Allowed);
		Assert.True(afterTwoFailures.Allowed);
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that a probe that fails to connect opens the circuit again for a whole cooldown counted from that failure: with the probe let through after 30 seconds and failing after 35, the circuit refuses until 64 seconds and allows the next probe at 65.
	/// </summary>
	/// <param name="kind">The failure kind of the probe.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(NetTillerFailureKind.ConnectFailed)]
	[InlineData(NetTillerFailureKind.ConnectTimeout)]
	public async Task ObserveAsync_OfAProbeThatFailedToConnect_OpensTheCircuitForAnotherCooldown(NetTillerFailureKind kind)
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, cooldownSeconds: 30);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		_ = await AskAsync(guard, probe);
		time.Advance(TimeSpan.FromSeconds(5));

		// Act
		await guard.ObserveAsync(probe, Failed(kind));
		BreakerState reopened = guard.StateOf(DEVICE);
		time.Advance(TimeSpan.FromSeconds(29));
		ConnectionGuardDecision early = await AskAsync(guard, Attempt());
		time.Advance(TimeSpan.FromSeconds(1));
		ConnectionGuardDecision next = await AskAsync(guard, Attempt());

		// Assert
		Assert.Equal(BreakerState.Open, reopened);
		Assert.False(early.Allowed);
		Assert.True(next.Allowed);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that a probe that ended without saying whether the device is up gives the probe back: the circuit stays half-open, the next attempt becomes the probe at once, and only one is let through. A probe whose login failed for a local reason (the outcome does
	/// not say the device refused the credentials) is one of them, and so is an outcome that is not a failure but carries the kind of one.
	/// </summary>
	/// <param name="result">The result of the outcome.</param>
	/// <param name="kind">The failure kind of the outcome, or <see langword="null"/>.</param>
	/// <param name="deviceRefusal">Whether the outcome says the device refused the credentials; it makes no difference to any kind but a failed login.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ConnectionAttemptResult.Cancelled, null, false)]
	[InlineData(ConnectionAttemptResult.NotAttempted, null, false)]
	[InlineData(ConnectionAttemptResult.Failed, NetTillerFailureKind.ReadTimeout, false)]
	[InlineData(ConnectionAttemptResult.Failed, NetTillerFailureKind.DeviceBusy, false)]
	[InlineData(ConnectionAttemptResult.Failed, NetTillerFailureKind.DeviceBusy, true)]
	[InlineData(ConnectionAttemptResult.Failed, NetTillerFailureKind.AuthenticationFailed, false)]
	[InlineData(ConnectionAttemptResult.Failed, null, false)]
	[InlineData(ConnectionAttemptResult.Cancelled, NetTillerFailureKind.HostKeyRejected, true)]
	[InlineData(ConnectionAttemptResult.NotAttempted, NetTillerFailureKind.AuthenticationFailed, true)]
	public async Task ObserveAsync_OfAProbeThatSaidNothingAboutTheDevice_GivesTheProbeBack(ConnectionAttemptResult result, NetTillerFailureKind? kind, bool deviceRefusal)
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		_ = await AskAsync(guard, probe);

		// Act
		await guard.ObserveAsync(probe, new ConnectionAttemptOutcome { Result = result, FailureKind = kind, IsDeviceRefusal = deviceRefusal });
		BreakerState stateAfter = guard.StateOf(DEVICE);
		ConnectionGuardDecision next = await AskAsync(guard, Attempt());
		ConnectionGuardDecision another = await AskAsync(guard, Attempt());

		// Assert
		Assert.Equal(BreakerState.HalfOpen, stateAfter);
		Assert.True(next.Allowed);
		Assert.False(another.Allowed);
	}

	/// <summary>
	/// Verifies that a probe whose connect reached the device and was refused at the login by the device, or by the host key, closes the circuit: the device answered, so it is not down. The circuit has no entry afterwards, and every attempt is allowed.
	/// </summary>
	/// <param name="kind">The failure kind that shows the device answered.</param>
	/// <param name="deviceRefusal">Whether the outcome says the device refused the credentials.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(NetTillerFailureKind.AuthenticationFailed, true)]
	[InlineData(NetTillerFailureKind.HostKeyRejected, false)]
	public async Task ObserveAsync_OfAProbeThatShowsTheDeviceAnswered_ClosesTheCircuit(NetTillerFailureKind kind, bool deviceRefusal)
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		_ = await AskAsync(guard, probe);

		// Act
		await guard.ObserveAsync(probe, Failed(kind, deviceRefusal));
		ConnectionGuardDecision first = await AskAsync(guard, Attempt());
		ConnectionGuardDecision second = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(first.Allowed);
		Assert.True(second.Allowed);
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
		Assert.Equal(0, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies the limit that the probe has no lease: a probe that is never observed leaves the circuit half-open for ever, and every other attempt is refused however long it waits. The client observes every attempt it lets through, so this happens only to a connect
	/// that neither ends nor honors its cancellation, or when a decorator shows the guard another instance of the attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_WhenTheProbeIsNeverObserved_StaysHalfOpenWithoutALease()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, cooldownSeconds: 30);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		_ = await AskAsync(guard, Attempt());

		// Act
		time.Advance(TimeSpan.FromDays(365));
		ConnectionGuardDecision later = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(later.Allowed);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that the guard works without a clock of the container: made with none, it reads the system clock, counts the failures in a row and opens the circuit at the threshold without waiting for anything.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Constructor_WithoutAClock_UsesTheSystemClockAndStillCounts()
	{
		// Arrange
		CircuitBreakerGuard guard = new(new CircuitBreakerOptions { FailureThreshold = 3 });

		// Act
		await FailAsync(guard, DEVICE, 3);
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that only the probe ends the half-open state: the outcome of an attempt that was allowed before the circuit opened, and that ends while the probe is in flight, neither gives the probe back, nor closes the circuit, nor opens it again.
	/// </summary>
	/// <param name="outcome">The name of the outcome that the stray attempt ends with.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("cancelled")]
	[InlineData("not-attempted")]
	[InlineData("connected")]
	[InlineData("failed")]
	[InlineData("rejected-login")]
	public async Task ObserveAsync_OfAnAttemptThatIsNotTheProbe_LeavesTheHalfOpenCircuitAlone(string outcome)
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time);
		ConnectionAttempt stray = Attempt();
		_ = await AskAsync(guard, stray);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		_ = await AskAsync(guard, Attempt());
		ConnectionAttemptOutcome strayOutcome = outcome switch
		{
			"cancelled" => Cancelled(),
			"not-attempted" => NotAttempted(),
			"connected" => Connected(),
			"rejected-login" => Failed(NetTillerFailureKind.AuthenticationFailed, deviceRefusal: true),
			_ => ConnectFailed(),
		};

		// Act
		await guard.ObserveAsync(stray, strayOutcome);
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that an open circuit learns nothing from an attempt that was allowed before it opened: a late connection does not close it, and a late failure does not move its cooldown, which still runs from the failure that opened it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OnAnOpenCircuit_IgnoresTheOutcomeOfAnEarlierAttempt()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time, cooldownSeconds: 30);
		ConnectionAttempt early = Attempt();
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(20));

		// Act
		await guard.ObserveAsync(early, Connected());
		BreakerState afterTheConnection = guard.StateOf(DEVICE);
		await guard.ObserveAsync(early, Failed(NetTillerFailureKind.AuthenticationFailed, deviceRefusal: true));
		BreakerState afterTheLogin = guard.StateOf(DEVICE);
		await guard.ObserveAsync(early, ConnectFailed());
		time.Advance(TimeSpan.FromSeconds(10));
		ConnectionGuardDecision atTheCooldown = await AskAsync(guard, Attempt());

		// Assert
		Assert.Equal(BreakerState.Open, afterTheConnection);
		Assert.Equal(BreakerState.Open, afterTheLogin);
		Assert.True(atTheCooldown.Allowed);
	}
}
