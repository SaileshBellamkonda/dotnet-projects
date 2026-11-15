// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using GoldBull.NetTiller.TestKit.TestDoubles;
using Microsoft.Extensions.Logging;
using static GoldBull.NetTiller.Resilience.Lockout.LockoutGuardFixtures;

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// Tests of what the lockout guard records: the counters of the locks and of the refusals (no tag), the counter of the pairs that met a full table (the outcome as its only tag), and the two log messages. A lock is counted where the cooldown starts, a refusal where an attempt is refused,
/// a message is written for a lock and for the first pair that cannot be counted, never for an attempt; and a fault of a listener or a logger never changes a decision.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LockoutTelemetryTests : IDisposable
{
	private const string LOCKS = "nettiller.lockout.locks";

	private const string REFUSALS = "nettiller.lockout.refusals";

	private const string OVERFLOWS = "nettiller.lockout.overflows";

	private static readonly TimeSpan _cooldown = TimeSpan.FromMinutes(15);

	private readonly ManualTimeProvider _clock = new();

	private readonly MeterCapture _meters = new();

	private readonly EventLogger _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private DeviceLockoutGuard Make(int maxRefusals = 3, int capacity = 16384, ILogger? logger = null, Meter? meter = null, bool withMeter = true) =>
		new(new LockoutGuardOptions { MaxRefusals = maxRefusals, Cooldown = _cooldown, MaxTrackedEntries = capacity }, _clock, withMeter ? meter ?? NetTillerTelemetry.GetMeter(_meters) : null, logger ?? _logger);

	private static ConnectionAttempt SecretAttempt(string identity, string fingerprint) => new()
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
		MaxAttempts = 1,
		Purpose = ConnectionPurpose.Session,
		CredentialFingerprint = fingerprint,
	};

	/// <summary>The outcome tags of the measurements of an instrument that has the outcome as its only tag, in order; each measurement must be a count of one.</summary>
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

	/// <summary>The number of measurements of an instrument that has no tag; each must be a count of one with no tag.</summary>
	private int Count(string instrument)
	{
		IReadOnlyList<ObservedMeasurement> measurements = _meters.Of(instrument);
		Assert.All(measurements, measurement =>
		{
			Assert.Equal(1.0, measurement.Value);
			Assert.Empty(measurement.Tags);
		});
		return measurements.Count;
	}

	private int[] Ids() => [.. _logger.Events.Select(static logged => logged.EventId)];

	/// <inheritdoc/>
	public void Dispose() => _meters.Dispose();

	/// <summary>
	/// Verifies that the refusal that reaches the limit counts one lock (no tag) and writes one Warning message with the pinned id, name and text and the limit and the cooldown as its only values, while the refusals before it record nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheRefusalThatReachesTheLimit_CountsOneLock_AndLogsIt()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 2);
		int locksBefore = Count(LOCKS);
		int logsBefore = _logger.Events.Count;

		// Act
		await RefuseAsync(guard, Attempt(), 1);

		// Assert
		Assert.Equal((0, 0), (locksBefore, logsBefore));
		Assert.Equal(1, Count(LOCKS));
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal((14005, "LockoutLocked", LogLevel.Warning), (logged.EventId, logged.EventName, logged.Level));
		Assert.Equal("A pair of a device and credentials reached the refusal limit and is locked for the cooldown. MaxRefusals=3, CooldownMs=900000.", logged.Message);
		Assert.Equal<string[]>(["CooldownMs", "MaxRefusals", "{OriginalFormat}"], [.. logged.State.Keys.Order(StringComparer.Ordinal)]);
		Assert.Equal(3, logged.State["MaxRefusals"]);
		Assert.Equal(900000.0, logged.State["CooldownMs"]);
		Assert.Empty(_meters.Of(OVERFLOWS));
	}

	/// <summary>
	/// Verifies that a limit of one locks the pair at its first refusal, in the branch that creates the entry, and counts and logs that lock.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ALimitOfOne_LocksAtTheFirstRefusal_AndCountsIt()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(maxRefusals: 1);

		// Act
		await RefuseAsync(guard, Attempt(), 1);

		// Assert
		Assert.Equal(1, Count(LOCKS));
		Assert.Equal([14005], Ids());
		Assert.Equal(1, Assert.Single(_logger.Events).State["MaxRefusals"]);
	}

	/// <summary>
	/// Verifies that every attempt that a locked pair is refused counts one refusal (no tag) and writes no message, and that an allowed attempt and an attempt of another pair record nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EveryRefusedAttempt_CountsOneRefusal_AndAllowedAttemptsCountNone()
	{
		// Arrange
		DeviceLockoutGuard guard = Make();
		bool beforeTheLock = (await AskAsync(guard, Attempt(), Ct)).Allowed;
		await RefuseAsync(guard, Attempt(), 3);

		// Act
		bool[] refused = [(await AskAsync(guard, Attempt(), Ct)).Allowed, (await AskAsync(guard, Attempt(), Ct)).Allowed];
		bool otherDevice = (await AskAsync(guard, Attempt("device-b:22"), Ct)).Allowed;
		bool otherCredentials = (await AskAsync(guard, Attempt(fingerprint: "fingerprint-2"), Ct)).Allowed;

		// Assert
		Assert.True(beforeTheLock);
		Assert.Equal([false, false], refused);
		Assert.True(otherDevice);
		Assert.True(otherCredentials);
		Assert.Equal(2, Count(REFUSALS));
		Assert.Equal(1, Count(LOCKS));
		Assert.Equal([14005], Ids());
	}

	/// <summary>
	/// Verifies that a refusal by the device that arrives while the pair is locked (it belongs to an attempt that was allowed earlier) is not a new lock: the cooldown does not start again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ARefusalDuringTheLock_IsNotANewLock()
	{
		// Arrange
		DeviceLockoutGuard guard = Make();
		await RefuseAsync(guard, Attempt(), 3);

		// Act
		await RefuseAsync(guard, Attempt(), 2);

		// Assert
		Assert.Equal(1, Count(LOCKS));
		Assert.Single(_logger.Events);
	}

	/// <summary>
	/// Verifies that the next refusal after the cooldown, which is at the limit at once because the count stays there, is a new lock that is counted and logged again, and that it is counted at the moment the cooldown starts again and not before.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheNextRefusalAfterTheCooldown_IsANewLock()
	{
		// Arrange
		DeviceLockoutGuard guard = Make();
		await RefuseAsync(guard, Attempt(), 3);
		_clock.Advance(_cooldown);
		int locksAfterTheCooldown = Count(LOCKS);

		// Act
		await RefuseAsync(guard, Attempt(), 1);

		// Assert
		Assert.Equal(1, locksAfterTheCooldown);
		Assert.Equal(2, Count(LOCKS));
		Assert.Equal([14005, 14005], Ids());
	}

	/// <summary>
	/// Verifies that a connection that clears the count means that the refusals that follow start from zero: two, a connection and two again lock nothing and record nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AConnection_ClearsTheCount_SoNothingIsLocked()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(maxRefusals: 3);
		await RefuseAsync(guard, Attempt(), 2);
		await guard.ObserveAsync(Attempt(), Connected());

		// Act
		await RefuseAsync(guard, Attempt(), 2);

		// Assert
		Assert.Empty(_meters.Of(LOCKS));
		Assert.Empty(_logger.Events);
	}

	/// <summary>
	/// Verifies that the first refusal of a pair that meets a full table in which nothing can be replaced counts an untracked overflow with the outcome as its only tag, writes the message for a full table once with the capacity as its only value, and counts the next pair of the same episode without writing again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ANewPairOnAFullTable_IsCountedUntracked_AndLoggedOncePerEpisode()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(capacity: 2);
		await RefuseAsync(guard, Attempt("device-1:22"), 1);
		await RefuseAsync(guard, Attempt("device-2:22"), 1);

		// Act
		await RefuseAsync(guard, Attempt("device-3:22"), 1);
		await RefuseAsync(guard, Attempt("device-4:22"), 1);

		// Assert
		Assert.Equal(2, guard.TrackedEntries);
		Assert.Equal(["untracked", "untracked"], Outcomes(OVERFLOWS));
		LoggedEvent logged = Assert.Single(_logger.Events);
		Assert.Equal((14006, "LockoutUntracked", LogLevel.Warning), (logged.EventId, logged.EventName, logged.Level));
		Assert.Equal("The lockout table is full and no entry could be replaced, so a refusal by a device is not counted and its device is allowed. Capacity=2.", logged.Message);
		Assert.Equal<string[]>(["Capacity", "{OriginalFormat}"], [.. logged.State.Keys.Order(StringComparer.Ordinal)]);
		Assert.Equal(2, logged.State["Capacity"]);
		Assert.Empty(_meters.Of(LOCKS));
	}

	/// <summary>
	/// Verifies that a pair that takes the place of an entry that was idle for a cooldown counts a replaced overflow and ends the episode, so the next time nothing can be replaced the message is written again: two episodes, two messages.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AnIdleEntry_ThatIsReplaced_IsCounted_AndEndsTheEpisode()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(capacity: 2);
		await RefuseAsync(guard, Attempt("device-1:22"), 1);
		await RefuseAsync(guard, Attempt("device-2:22"), 1);
		await RefuseAsync(guard, Attempt("device-3:22"), 1);
		_clock.Advance(_cooldown);

		// Act
		await RefuseAsync(guard, Attempt("device-4:22"), 1);
		await RefuseAsync(guard, Attempt("device-5:22"), 1);
		int logsAfterTheReplacements = _logger.Events.Count;
		await RefuseAsync(guard, Attempt("device-6:22"), 1);

		// Assert
		Assert.Equal(["untracked", "replaced", "replaced", "untracked"], Outcomes(OVERFLOWS));
		Assert.Equal(1, logsAfterTheReplacements);
		Assert.Equal([14006, 14006], Ids());
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies that a pair that replaces an idle entry and reaches the limit in the same refusal counts both: a replaced overflow and a lock.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AReplacementThatLocksTheNewPair_CountsBoth()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(maxRefusals: 1, capacity: 1);
		await RefuseAsync(guard, Attempt("device-1:22"), 1);
		_clock.Advance(_cooldown);

		// Act
		await RefuseAsync(guard, Attempt("device-2:22"), 1);

		// Assert
		Assert.Equal(2, Count(LOCKS));
		Assert.Equal(["replaced"], Outcomes(OVERFLOWS));
		Assert.False((await AskAsync(guard, Attempt("device-2:22"), Ct)).Allowed);
		Assert.True((await AskAsync(guard, Attempt("device-1:22"), Ct)).Allowed);
	}

	/// <summary>
	/// Verifies that a logger that throws changes nothing: the pair is locked and its attempts are refused, and the logger was reached for the lock only.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheLoggerThrows_ThePairIsStillLocked()
	{
		// Arrange
		ThrowingLogger logger = new();
		DeviceLockoutGuard guard = Make(logger: logger);

		// Act
		await RefuseAsync(guard, Attempt(), 3);
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt(), Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("lockout.active", decision.ReasonCode);
		Assert.Equal(1, logger.LogCalls);
		Assert.Equal(1, Count(LOCKS));
	}

	/// <summary>
	/// Verifies that a listener that throws changes nothing, in the decision that matters: the pair is locked, and the refusal of its attempt is still the refusal of the lock, not a fault, because the guard never throws for an attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheListenerThrows_TheLockAndItsRefusalStandAndNothingEscapes()
	{
		// Arrange
		using ThrowingMeter throwing = new();
		DeviceLockoutGuard guard = Make(meter: throwing.Meter);
		await RefuseAsync(guard, Attempt(), 3);

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt(), Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("lockout.active", decision.ReasonCode);
		Assert.Equal(2, throwing.Calls);
	}

	/// <summary>
	/// Verifies that a logger that runs out of memory is not hidden by the guard.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheLoggerRunsOutOfMemory_TheGuardDoesNotHideIt()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(logger: new OutOfMemoryLogger());
		await RefuseAsync(guard, Attempt(), 2);

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await RefuseAsync(guard, Attempt(), 1));
	}

	/// <summary>
	/// Verifies that nothing about the device or the credentials leaves the guard: whatever the identity and the fingerprint are, no tag exists on the counters that have none, the tag of the table counter is the outcome with a fixed value, and no message contains the identity or the fingerprint.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task NothingAboutTheDeviceOrTheCredentials_IsATagOrInAMessage()
	{
		// Arrange: the identity, the host, the credential domain and the fingerprint of every attempt hold the word secret
		const string secretDevice = "secret-edge-9.example.net:22";
		const string secretFingerprint = "secret-fingerprint-xyz";
		DeviceLockoutGuard guard = Make(maxRefusals: 1, capacity: 1);
		EventLogger control = new();
		LoggerControl.Write(control, "Fingerprint", secretFingerprint);

		// Act: lock, refuse, overflow
		await RefuseAsync(guard, SecretAttempt(secretDevice, secretFingerprint), 1);
		_ = await AskAsync(guard, SecretAttempt(secretDevice, secretFingerprint), Ct);
		await RefuseAsync(guard, SecretAttempt(secretDevice + "-2", secretFingerprint), 1);

		// Assert
		Assert.Equal(1, Count(LOCKS));
		Assert.Equal(1, Count(REFUSALS));
		Assert.Equal(["untracked"], Outcomes(OVERFLOWS));
		Assert.Equal([14005, 14006], Ids());
		Assert.Contains("secret-fingerprint", control.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", _logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a guard without a meter still writes its messages: the pair is locked and its message is written, and nothing is counted because there is nothing to count on.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WithoutAMeter_TheMessagesAreStillWritten()
	{
		// Arrange
		DeviceLockoutGuard guard = Make(withMeter: false);

		// Act
		await RefuseAsync(guard, Attempt(), 3);

		// Assert
		Assert.Equal([14005], Ids());
		Assert.Empty(_meters.Of(LOCKS));
	}

	/// <summary>
	/// Verifies that a listener that throws does not take away the message of the same lock: the pair is locked, the message is written, and the listener was reached.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WhenTheListenerThrows_TheMessageOfTheSameLockIsStillWritten()
	{
		// Arrange
		using ThrowingMeter throwing = new();
		DeviceLockoutGuard guard = Make(meter: throwing.Meter);

		// Act
		await RefuseAsync(guard, Attempt(), 3);

		// Assert
		Assert.Equal([14005], Ids());
		Assert.Equal(1, throwing.Calls);
		Assert.False((await AskAsync(guard, Attempt(), Ct)).Allowed);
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
		DeviceLockoutGuard guard = Make(meter: throwing.Meter);
		await RefuseAsync(guard, Attempt(), 2);

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await RefuseAsync(guard, Attempt(), 1));
	}

	/// <summary>
	/// Verifies that an episode of a full table that ends because room was made by removal, not by replacement (a reset of the device, or a connection that clears the pair), is an ended episode: a pair that is counted in the room ends it, and the next time the table has no room for a newcomer the message is written again.
	/// </summary>
	/// <param name="how">How the room is made: reset or connection.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("reset")]
	[InlineData("connection")]
	public async Task AnEpisode_EndedByRoomMadeByRemoval_BeginsAnotherWhenTheTableFillsAgain(string how)
	{
		// Arrange
		DeviceLockoutGuard guard = Make(capacity: 2);
		await RefuseAsync(guard, Attempt("device-1:22"), 1);
		await RefuseAsync(guard, Attempt("device-2:22"), 1);
		await RefuseAsync(guard, Attempt("device-3:22"), 1);
		if (how == "reset")
		{
			Assert.True(guard.Reset("device-1:22"));
		}
		else
		{
			await guard.ObserveAsync(Attempt("device-1:22"), Connected());
		}

		// Act
		await RefuseAsync(guard, Attempt("device-4:22"), 1);
		int logsWhileThePairWasCounted = _logger.Events.Count;
		await RefuseAsync(guard, Attempt("device-5:22"), 1);

		// Assert
		Assert.Equal(1, logsWhileThePairWasCounted);
		Assert.Equal([14006, 14006], Ids());
		Assert.Equal(["untracked", "untracked"], Outcomes(OVERFLOWS));
		Assert.Equal(2, guard.TrackedEntries);
	}

	/// <summary>
	/// Verifies, through the verb and a container, that the meter of NetTiller publishes exactly the three counters of the lockout guard with the pinned names, units and descriptions, in that order, and that the guard of the container writes under its own category and counts through the instruments that the container published.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLockoutGuard_PublishesTheThreeCounters_AndRecordsThroughThem()
	{
		// Arrange
		using InstrumentCapture instruments = new(_meters);
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<ILogger<DeviceLockoutGuard>>(new TypedEventLogger<DeviceLockoutGuard>(_logger));
		_ = services.AddSingleton<TimeProvider>(_clock);
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options => options.MaxRefusals = 1));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceLockoutGuard guard = Assert.Single(provider.GetServices<IConnectionGuard>().OfType<DeviceLockoutGuard>());

		// Act
		await guard.ObserveAsync(Attempt(), Refused());
		_ = await guard.EvaluateAsync(Attempt(), Ct);

		// Assert
		Assert.Equal(
			[
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.lockout.locks", "{lock}", "The times a pair of a device and credentials reached the refusal limit of the lockout guard and was locked for the cooldown.", "Counter`1"),
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.lockout.refusals", "{attempt}", "The attempts to connect to a device that the lockout guard refused because the pair of the device and its credentials was locked.", "Counter`1"),
				new PublishedInstrument("GoldBull.NetTiller", "nettiller.lockout.overflows", "{pair}", "The pairs of a device and credentials that were refused by the device and met a full table of the lockout guard: an idle entry was replaced, or the pair was not counted.", "Counter`1"),
			],
			instruments.Named("nettiller.lockout."));
		Assert.Equal((1, 1), (Count(LOCKS), Count(REFUSALS)));
		Assert.Equal([14005], Ids());
		Assert.Equal(["GoldBull.NetTiller.Resilience.Lockout.DeviceLockoutGuard"], _logger.Categories);
	}

	/// <summary>
	/// Verifies that a container without the telemetry of NetTiller still gets a working lockout guard: the pair is locked and its attempts are refused, and nothing is counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLockoutGuard_WhenTheContainerHasNoTelemetry_StillLocksAndRefuses()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_clock);
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddLockoutGuard().UpdateLockoutGuard(static options => options.MaxRefusals = 1));
		_ = services.RemoveAll<NetTillerTelemetry>();
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceLockoutGuard guard = Assert.Single(provider.GetServices<IConnectionGuard>().OfType<DeviceLockoutGuard>());

		// Act
		await guard.ObserveAsync(Attempt(), Refused());
		bool allowed = (await AskAsync(guard, Attempt(), Ct)).Allowed;

		// Assert
		Assert.False(allowed);
	}
}
