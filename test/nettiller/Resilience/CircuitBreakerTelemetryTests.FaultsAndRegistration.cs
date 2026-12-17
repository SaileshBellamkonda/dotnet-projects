// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using GoldBull.NetTiller.TestKit.TestDoubles;
using Microsoft.Extensions.Logging;
using static GoldBull.NetTiller.Resilience.CircuitBreakerFixtures;

namespace GoldBull.NetTiller.Resilience;

public sealed partial class CircuitBreakerTelemetryTests
{
	/// <summary>
	/// Verifies that a logger that throws changes nothing: the circuit opens, refuses, and the logger was reached for the opening only.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheLoggerThrows_TheCircuitStillOpensAndRefuses()
	{
		// Arrange
		ThrowingLogger logger = new();
		CircuitBreakerGuard guard = Make(logger: logger);

		// Act
		await FailAsync(guard, DEVICE, 3);
		bool allowed = (await AskAsync(guard, Attempt())).Allowed;

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
		Assert.False(allowed);
		Assert.Equal(1, logger.LogCalls);
		Assert.Equal(["opened"], Outcomes(TRANSITIONS));
	}

	/// <summary>
	/// Verifies that a listener that throws changes nothing, in the decision that matters most: the probe is let through when the half-opening is counted by a listener that throws, and the outcome of the probe, which closes the circuit, is not lost, so the circuit is not left half open for good.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheListenerThrows_TheProbeIsStillAdmitted_AndItsOutcomeStillClosesTheCircuit()
	{
		// Arrange
		using ThrowingMeter throwing = new();
		CircuitBreakerGuard guard = Make(meter: throwing.Meter);
		await OpenAsync(guard, DEVICE);
		_clock.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, probe);
		await guard.ObserveAsync(probe, Connected());

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
		Assert.Equal(3, throwing.Calls);
	}

	/// <summary>
	/// Verifies that a logger that runs out of memory is not hidden by the guard.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheLoggerRunsOutOfMemory_TheGuardDoesNotHideIt()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(logger: new OutOfMemoryLogger());
		await FailAsync(guard, DEVICE, 2);

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await FailAsync(guard, DEVICE, 1));
	}

	/// <summary>
	/// Verifies that nothing about the device leaves the guard: whatever the identity of the device is, the tags of every measurement are the outcome with one of the five literals and no message contains the identity.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task NothingAboutTheDevice_IsATagOrInAMessage()
	{
		// Arrange: the identity, the host, the credential domain and the fingerprint of every attempt hold the word secret
		const string secret = "secret-edge-9.example.net:22";
		CircuitBreakerGuard guard = Make(threshold: 2, capacity: 1);
		EventLogger control = new();
		LoggerControl.Write(control, "Host", "secret-host.example.net");

		// Act: open, probe, close, then overflow
		await guard.ObserveAsync(SecretAttempt(secret), ConnectFailed());
		await guard.ObserveAsync(SecretAttempt(secret), ConnectFailed());
		_clock.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = SecretAttempt(secret);
		_ = await AskAsync(guard, probe);
		await guard.ObserveAsync(probe, Connected());
		await guard.ObserveAsync(SecretAttempt(secret), ConnectFailed());
		await guard.ObserveAsync(SecretAttempt(secret + "-2"), ConnectFailed());

		// Assert
		string[] allowed = ["opened", "half_opened", "closed", "replaced", "untracked"];
		string[] outcomes = [.. Outcomes(TRANSITIONS), .. Outcomes(OVERFLOWS)];
		Assert.NotEmpty(outcomes);
		Assert.All(outcomes, outcome => Assert.Contains(outcome, allowed));
		Assert.Equal([14002, 14003, 14004], Ids());
		Assert.Contains("secret-host", control.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a breaker without a meter still writes its messages: the circuit opens and closes, both messages are written, and nothing is counted because there is nothing to count on.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WithoutAMeter_TheMessagesAreStillWritten()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(withMeter: false);
		await OpenAsync(guard, DEVICE);
		_clock.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		Assert.True((await AskAsync(guard, probe)).Allowed);

		// Act
		await guard.ObserveAsync(probe, Connected());

		// Assert
		Assert.Equal([14002, 14003], Ids());
		Assert.Empty(_meters.Of(TRANSITIONS));
	}

	/// <summary>
	/// Verifies that a listener that throws does not take away the message of the same transition: the circuit opens, the message of the opening is written, and the listener was reached.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheListenerThrows_TheMessageOfTheSameTransitionIsStillWritten()
	{
		// Arrange
		using ThrowingMeter throwing = new();
		CircuitBreakerGuard guard = Make(meter: throwing.Meter);

		// Act
		await FailAsync(guard, DEVICE, 3);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
		Assert.Equal([14002], Ids());
		Assert.Equal(1, throwing.Calls);
	}

	/// <summary>
	/// Verifies that a listener that runs out of memory is not hidden by the guard.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheListenerRunsOutOfMemory_TheGuardDoesNotHideIt()
	{
		// Arrange
		using ThrowingMeter throwing = ThrowingMeter.OutOfMemory();
		CircuitBreakerGuard guard = Make(meter: throwing.Meter);
		await FailAsync(guard, DEVICE, 2);

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await FailAsync(guard, DEVICE, 1));
	}

	/// <summary>
	/// Verifies that an episode of a full table that ends because room was made by removal, not by replacement (a connection clears a circuit), is an ended episode: a device that is tracked in the room ends it, and the next time the table has no room for a newcomer the message is written again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnEpisode_EndedByRoomMadeByRemoval_BeginsAnotherWhenTheTableFillsAgain()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(capacity: 2);
		await FailAsync(guard, "device-1:22", 1);
		await FailAsync(guard, "device-2:22", 1);
		await FailAsync(guard, "device-3:22", 1);
		await guard.ObserveAsync(Attempt("device-1:22"), Connected());

		// Act
		await FailAsync(guard, "device-4:22", 1);
		int logsWhileTheNewcomerWasTracked = _logger.Events.Count;
		await FailAsync(guard, "device-5:22", 1);

		// Assert
		Assert.Equal(1, logsWhileTheNewcomerWasTracked);
		Assert.Equal([14004, 14004], Ids());
		Assert.Equal(["untracked", "untracked"], Outcomes(OVERFLOWS));
		Assert.Equal(2, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that an attempt that a half-open circuit refuses while its probe is in flight records nothing: a refusal is no transition, whether the circuit is open or half open.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ARefusalWhileHalfOpen_WithAProbeInFlight_RecordsNothing()
	{
		// Arrange
		CircuitBreakerGuard guard = Make();
		await OpenAsync(guard, DEVICE);
		_clock.Advance(TimeSpan.FromSeconds(30));
		Assert.True((await AskAsync(guard, Attempt())).Allowed);
		string[] before = Outcomes(TRANSITIONS);
		int logsBefore = _logger.Events.Count;

		// Act
		bool[] allowed = [(await AskAsync(guard, Attempt())).Allowed, (await AskAsync(guard, Attempt())).Allowed];

		// Assert
		Assert.Equal(["opened", "half_opened"], before);
		Assert.Equal([false, false], allowed);
		Assert.Equal(before, Outcomes(TRANSITIONS));
		Assert.Equal(logsBefore, _logger.Events.Count);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies, through the verb and a container, that the meter of NetTiller publishes exactly the two counters of the breaker with the pinned names, units and descriptions, in that order, and that the guard of the container writes under its own category and counts through the instrument that the container published.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCircuitBreaker_PublishesTheTwoCounters_AndRecordsThroughThem()
	{
		// Arrange
		using InstrumentCapture instruments = new(_meters);
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<ILogger<CircuitBreakerGuard>>(new TypedEventLogger<CircuitBreakerGuard>(_logger));
		_ = services.AddSingleton<TimeProvider>(_clock);
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options => options.FailureThreshold = 1));
		using ServiceProvider provider = services.BuildServiceProvider();
		CircuitBreakerGuard guard = Assert.Single(provider.GetServices<IConnectionGuard>().OfType<CircuitBreakerGuard>());

		// Act
		await guard.ObserveAsync(Attempt(), ConnectFailed());

		// Assert
		Assert.Equal(
			[
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.circuit.transitions", "{transition}", "The transitions of the circuits of the circuit breaker: opened, half opened or closed.", "Counter`1"),
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.circuit.overflows", "{device}", "The devices that failed to connect and met a full table of the circuit breaker: an idle circuit was replaced, or the device was not tracked.", "Counter`1"),
			],
			instruments.Named("nettiller.circuit."));
		Assert.Equal(["opened"], Outcomes(TRANSITIONS));
		Assert.Equal([14002], Ids());
		Assert.Equal(["GoldBull.NetTiller.Resilience.CircuitBreaker.CircuitBreakerGuard"], _logger.Categories);
	}

	/// <summary>
	/// Verifies that a container without the telemetry of NetTiller still gets a working breaker: the circuit opens and refuses, and nothing is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddCircuitBreaker_WhenTheContainerHasNoTelemetry_StillOpensAndRefuses()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_clock);
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddCircuitBreaker().UpdateCircuitBreaker(static options => options.FailureThreshold = 1));
		_ = services.RemoveAll<NetTillerTelemetry>();
		using ServiceProvider provider = services.BuildServiceProvider();
		CircuitBreakerGuard guard = Assert.Single(provider.GetServices<IConnectionGuard>().OfType<CircuitBreakerGuard>());

		// Act
		await guard.ObserveAsync(Attempt(), ConnectFailed());
		bool allowed = (await AskAsync(guard, Attempt())).Allowed;

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
		Assert.False(allowed);
	}
}
