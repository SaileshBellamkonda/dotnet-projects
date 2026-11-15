// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using GoldBull.NetTiller.TestKit.TestDoubles;
using Microsoft.Extensions.Logging;
using static GoldBull.NetTiller.Resilience.CircuitBreakerFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of what the circuit breaker records: the counter of the transitions of its circuits (tagged by the outcome only), the counter of the devices that met a full table, and the three log messages. Each edge of the state machine has a row of its own, so a transition is counted
/// where the state changes and nowhere else; the messages are written for opening, closing and for the first device that cannot be tracked, never for an attempt; and a fault of a listener or a logger never changes a decision.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerTelemetryTests : IDisposable
{
	private const string TRANSITIONS = "nettiller.circuit.transitions";

	private const string OVERFLOWS = "nettiller.circuit.overflows";

	private readonly ManualTimeProvider _clock = new();

	private readonly MeterCapture _meters = new();

	private readonly EventLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private CircuitBreakerGuard Make(int threshold = 3, int capacity = 4096, ILogger? logger = null, Meter? meter = null, bool withMeter = true) =>
		new(new CircuitBreakerOptions { FailureThreshold = threshold, Cooldown = TimeSpan.FromSeconds(30), MaxTrackedDevices = capacity }, _clock, withMeter ? meter ?? NetTillerTelemetry.GetMeter(_meters) : null, logger ?? _logger);

	private static ConnectionAttempt SecretAttempt(string identity) => new()
	{
		Operation = new PolicyContext
		{
			Kind = DeviceOperationKind.SendCommand,
			Host = "secret-host.example.net",
			Port = 22,
			DeviceType = "linux",
			Identity = identity,
			CredentialDomain = "secret-domain-x",
		},
		Number = 1,
		MaxAttempts = 3,
		Purpose = ConnectionPurpose.Session,
		CredentialFingerprint = "secret-fingerprint-z",
	};

	/// <summary>The outcome tags of the measurements of an instrument, in order; each measurement must be a count of one with the outcome as its only tag.</summary>
	private string[] Outcomes(string instrument)
	{
		IReadOnlyList<ObservedMeasurement> measurements = _meters.Of(instrument);
		Assert.All(measurements, measurement =>
		{
			Assert.Equal(1.0, measurement.Value);
			Assert.Equal(["outcome"], measurement.Tags.Keys.ToArray());
		});
		return [.. measurements.Select(static measurement => (string)measurement.Tags["outcome"]!)];
	}

	private int[] Ids() => [.. _logger.Events.Select(static logged => logged.EventId)];

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	/// <summary>
	/// Verifies that the failure that reaches the threshold counts one opened transition with the outcome as its only tag and writes one Warning message with the pinned id, name and text, and the threshold and the cooldown as its only values; the failures before it record nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Opening_CountsOneOpenedTransition_AndLogsIt()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(threshold: 3);
		await FailAsync(guard, DEVICE, 2);
		int measurementsBefore = _meters.Of(TRANSITIONS).Count;
		int logsBefore = _logger.Events.Count;

		// Act
		await FailAsync(guard, DEVICE, 1);

		// Assert
		Assert.Equal((0, 0), (measurementsBefore, logsBefore));
		Assert.Equal(["opened"], Outcomes(TRANSITIONS));
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal((14002, "CircuitOpened", LogLevel.Warning), (logged.EventId, logged.EventName, logged.Level));
		Assert.Equal("A circuit opened after repeated connect failures, so connects to that device are refused for the cooldown. FailureThreshold=3, CooldownMs=30000.", logged.Message);
		Assert.Equal<string[]>(["CooldownMs", "FailureThreshold", "{OriginalFormat}"], [.. logged.State.Keys.Order(StringComparer.Ordinal)]);
		Assert.Equal(3, logged.State["FailureThreshold"]);
		Assert.Equal(30000.0, logged.State["CooldownMs"]);
		Assert.Empty(_meters.Of(OVERFLOWS));
	}

	/// <summary>
	/// Verifies that a threshold of one opens the circuit at the first failure of a device that had no entry, and that this is an opened transition with its message: the entry is made already open, outside the branch that counts failures of a closed circuit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AThresholdOfOne_OpensAtTheFirstFailure_AndCountsIt()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(threshold: 1);

		// Act
		await FailAsync(guard, DEVICE, 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
		Assert.Equal(["opened"], Outcomes(TRANSITIONS));
		Assert.Equal([14002], Ids());
		Assert.Equal(1, Assert.Single(_logger.Events).State["FailureThreshold"]);
	}

	/// <summary>
	/// Verifies that the attempts that an open circuit refuses record nothing: a refusal is not a transition.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Refusals_OfAnOpenCircuit_RecordNothing()
	{
		// Arrange
		CircuitBreakerGuard guard = Make();
		await OpenAsync(guard, DEVICE);

		// Act
		bool[] allowed = [(await AskAsync(guard, Attempt())).Allowed, (await AskAsync(guard, Attempt())).Allowed, (await AskAsync(guard, Attempt())).Allowed];

		// Assert
		Assert.Equal([false, false, false], allowed);
		Assert.Equal(["opened"], Outcomes(TRANSITIONS));
		Assert.Single(_logger.Events);
	}

	/// <summary>
	/// Verifies that the attempt that is let through after the cooldown as the probe counts one half_opened transition and writes no message, and that an open circuit that is still cooling down does not.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheProbe_AfterTheCooldown_CountsOneHalfOpenedTransition_WithoutAMessage()
	{
		// Arrange
		CircuitBreakerGuard guard = Make();
		await OpenAsync(guard, DEVICE);
		_clock.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
		bool beforeTheCooldown = (await AskAsync(guard, Attempt())).Allowed;

		// Act
		_clock.Advance(TimeSpan.FromTicks(1));
		bool probe = (await AskAsync(guard, Attempt())).Allowed;

		// Assert
		Assert.False(beforeTheCooldown);
		Assert.True(probe);
		Assert.Equal(["opened", "half_opened"], Outcomes(TRANSITIONS));
		Assert.Equal([14002], Ids());
	}

	/// <summary>
	/// Verifies that a probe that was given back (it ended without saying anything about the device) and is replaced by the next attempt is not another half-opening: the state did not change, so one half_opened transition is all there is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AProbeThatWasGivenBack_AndReplacedByAnother_IsNotAnotherHalfOpening()
	{
		// Arrange
		CircuitBreakerGuard guard = Make();
		await OpenAsync(guard, DEVICE);
		_clock.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt first = Attempt();
		Assert.True((await AskAsync(guard, first)).Allowed);
		await guard.ObserveAsync(first, Cancelled());

		// Act
		bool second = (await AskAsync(guard, Attempt())).Allowed;

		// Assert
		Assert.True(second);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
		Assert.Equal(["opened", "half_opened"], Outcomes(TRANSITIONS));
	}

	/// <summary>
	/// Verifies that a probe that shows the device is up closes the circuit and that this is one closed transition with an Information message that holds no value: a connection, a refused login and a rejected host key each show the device answered.
	/// </summary>
	/// <param name="shape">The way the probe ended: connected, refused, or host key.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("connected")]
	[InlineData("refused")]
	[InlineData("host-key")]
	public async Task AProbeThatShowsTheDeviceIsUp_ClosesTheCircuit_CountsItAndLogsIt(string shape)
	{
		// Arrange
		CircuitBreakerGuard guard = Make();
		await OpenAsync(guard, DEVICE);
		_clock.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		Assert.True((await AskAsync(guard, probe)).Allowed);
		ConnectionAttemptOutcome outcome = shape switch
		{
			"connected" => Connected(),
			"refused" => Failed(NetTillerFailureKind.AuthenticationFailed, deviceRefusal: true),
			_ => Failed(NetTillerFailureKind.HostKeyRejected),
		};

		// Act
		await guard.ObserveAsync(probe, outcome);

		// Assert
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
		Assert.Equal(["opened", "half_opened", "closed"], Outcomes(TRANSITIONS));
		Assert.Equal([14002, 14003], Ids());
		LoggedEvent closed = _logger.Events[1];
		Assert.Equal((14003, "CircuitClosed", LogLevel.Information, "A circuit closed: a device that had failed to connect answered again."), (closed.EventId, closed.EventName, closed.Level, closed.Message));
		Assert.Equal(["{OriginalFormat}"], closed.State.Keys.ToArray());
	}

	/// <summary>
	/// Verifies that a probe that fails to connect opens the circuit again and that this counts an opened transition but writes no message: the message is for the first opening, so a device that stays down does not write one for each cooldown.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AProbeThatFails_ReopensTheCircuit_CountsItWithoutAMessage()
	{
		// Arrange
		CircuitBreakerGuard guard = Make();
		await OpenAsync(guard, DEVICE);
		_clock.Advance(TimeSpan.FromSeconds(30));
		ConnectionAttempt probe = Attempt();
		Assert.True((await AskAsync(guard, probe)).Allowed);

		// Act
		await guard.ObserveAsync(probe, ConnectFailed());

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
		Assert.Equal(["opened", "half_opened", "opened"], Outcomes(TRANSITIONS));
		Assert.Equal([14002], Ids());
	}

	/// <summary>
	/// Verifies that a closed circuit that a connection, a refused login or a rejected host key clears is the end of an entry and not a transition: nothing is counted and nothing is written, and the closed outcome is counted only for a half-open circuit.
	/// </summary>
	/// <param name="shape">The way the attempt ended: connected, refused, or host key.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("connected")]
	[InlineData("refused")]
	[InlineData("host-key")]
	public async Task AClosedCircuit_ClearedByAnAnswer_IsNoTransition(string shape)
	{
		// Arrange
		CircuitBreakerGuard guard = Make(threshold: 3);
		await FailAsync(guard, DEVICE, 2);
		ConnectionAttemptOutcome outcome = shape switch
		{
			"connected" => Connected(),
			"refused" => Failed(NetTillerFailureKind.AuthenticationFailed, deviceRefusal: true),
			_ => Failed(NetTillerFailureKind.HostKeyRejected),
		};

		// Act
		await guard.ObserveAsync(Attempt(), outcome);

		// Assert
		Assert.Equal(0, guard.TrackedDevices);
		Assert.Empty(_meters.Of(TRANSITIONS));
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies that a first failure that meets a full table in which nothing can be replaced counts an untracked overflow with the outcome as its only tag, writes the message for a full table once with the capacity as its only value, and writes nothing for the next untracked device of the same episode, which is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ANewDeviceOnAFullTable_IsCountedUntracked_AndLoggedOncePerEpisode()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(capacity: 2);
		await FailAsync(guard, "device-1:22", 1);
		await FailAsync(guard, "device-2:22", 1);

		// Act
		await FailAsync(guard, "device-3:22", 1);
		await FailAsync(guard, "device-4:22", 1);

		// Assert
		Assert.Equal(2, guard.TrackedDevices);
		Assert.Equal(["untracked", "untracked"], Outcomes(OVERFLOWS));
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal((14004, "CircuitUntracked", LogLevel.Warning), (logged.EventId, logged.EventName, logged.Level));
		Assert.Equal("The circuit table is full and no circuit could be replaced, so a device that failed to connect is not tracked and is allowed. Capacity=2.", logged.Message);
		Assert.Equal<string[]>(["Capacity", "{OriginalFormat}"], [.. logged.State.Keys.Order(StringComparer.Ordinal)]);
		Assert.Equal(2, logged.State["Capacity"]);
		Assert.Empty(_meters.Of(TRANSITIONS));
	}

	/// <summary>
	/// Verifies that a first failure that takes the place of a circuit that was idle for a cooldown counts a replaced overflow and ends the episode, so that the next time no circuit can be replaced the message is written again: two episodes, two messages.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnIdleCircuit_ThatIsReplaced_IsCounted_AndEndsTheEpisode()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(capacity: 2);
		await FailAsync(guard, "device-1:22", 1);
		await FailAsync(guard, "device-2:22", 1);
		await FailAsync(guard, "device-3:22", 1);
		_clock.Advance(TimeSpan.FromSeconds(30));

		// Act
		await FailAsync(guard, "device-4:22", 1);
		await FailAsync(guard, "device-5:22", 1);
		int logsAfterTheReplacements = _logger.Events.Count;
		await FailAsync(guard, "device-6:22", 1);

		// Assert
		Assert.Equal(["untracked", "replaced", "replaced", "untracked"], Outcomes(OVERFLOWS));
		Assert.Equal(1, logsAfterTheReplacements);
		Assert.Equal([14004, 14004], Ids());
		Assert.Equal(2, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that an open circuit whose cooldown has passed and that nobody probed is a circuit that a newcomer may forget: the replacement is counted as replaced, the device of the forgotten circuit is allowed again, and a newcomer that opens at once is counted as opened too, in the same decision.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnOpenCircuit_PastItsCooldown_ThatIsForgotten_IsCounted_AndTheDeviceIsAllowed()
	{
		// Arrange
		CircuitBreakerGuard guard = Make(threshold: 1, capacity: 2);
		await FailAsync(guard, "device-1:22", 1);
		_clock.Advance(TimeSpan.FromSeconds(1));
		await FailAsync(guard, "device-2:22", 1);
		_clock.Advance(TimeSpan.FromSeconds(29));

		// Act
		await FailAsync(guard, "device-3:22", 1);

		// Assert
		Assert.Equal(["opened", "opened", "opened"], Outcomes(TRANSITIONS));
		Assert.Equal(["replaced"], Outcomes(OVERFLOWS));
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-1:22"));
		Assert.True((await AskAsync(guard, Attempt("device-1:22"))).Allowed);
		Assert.Equal(BreakerState.Open, guard.StateOf("device-3:22"));
	}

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
