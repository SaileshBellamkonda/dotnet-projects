// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.CircuitBreakerFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The state machine of the circuit breaker, driven directly the way the client drives it (asked before an attempt, told how it ended) over a fake clock: which outcomes count, what clears the count, how a circuit opens, waits, lets one probe through and closes
/// or opens again, and what keeps the devices apart. No client, no device and no real time: the outcome of a test is a function of the order of its calls and of the time it advances.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CircuitBreakerGuardTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a device the guard has no history with is allowed, and that being asked takes no place in the table.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ForADeviceWithoutHistory_AllowsAndKeepsNothing()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider());

		// Act
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(ConnectionGuardDecision.ALLOWED_CODE, decision.ReasonCode);
		Assert.Equal(0, guard.TrackedDevices);
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that the guard refuses a missing attempt and a missing outcome, and a missing device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheMembers_WithoutTheirArguments_Throw()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider());

		// Act and Assert
		Assert.Equal("attempt", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.EvaluateAsync(null!, Ct))).ParamName);
		Assert.Equal("attempt", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(null!, Connected()))).ParamName);
		Assert.Equal("outcome", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await guard.ObserveAsync(Attempt(), null!))).ParamName);
		Assert.Equal("identity", Assert.Throws<ArgumentNullException>(() => guard.StateOf(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that a cancelled token ends the question before anything is reserved: a half-open circuit whose first question was cancelled still lets the next question through as the probe.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_WithACancelledToken_ThrowsAndReservesNoProbe()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerGuard guard = Guard(time);
		await OpenAsync(guard, DEVICE);
		time.Advance(TimeSpan.FromSeconds(30));
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await guard.EvaluateAsync(Attempt(), cancelled.Token));
		ConnectionGuardDecision probe = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(probe.Allowed);
		Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that the failures below the threshold leave the circuit closed, and the failure that reaches it opens it: with a threshold of three, two failures allow and the third refuses, with the reason code and the kind of refusal of a busy device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OpensTheCircuitAtTheThresholdAndNotBefore()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);

		// Act
		await FailAsync(guard, DEVICE, 2);
		ConnectionGuardDecision below = await AskAsync(guard, Attempt());
		BreakerState stateBelow = guard.StateOf(DEVICE);
		await FailAsync(guard, DEVICE, 1);
		ConnectionGuardDecision at = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(below.Allowed);
		Assert.Equal(BreakerState.Closed, stateBelow);
		Assert.False(at.Allowed);
		Assert.Equal("circuit-breaker.open", at.ReasonCode);
		Assert.Equal(ConnectionRefusal.Busy, at.Refusal);
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that a threshold of one opens the circuit at the first failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_WithAThresholdOfOne_OpensTheCircuitAtTheFirstFailure()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 1);

		// Act
		await FailAsync(guard, DEVICE, 1);
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that both transient connect failures count: a failure to connect and a connect that timed out each open the circuit.
	/// </summary>
	/// <param name="kind">The failure kind.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(NetTillerFailureKind.ConnectFailed)]
	[InlineData(NetTillerFailureKind.ConnectTimeout)]
	public async Task ObserveAsync_OfATransientConnectFailure_CountsTowardTheThreshold(NetTillerFailureKind kind)
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);

		// Act
		await FailAsync(guard, DEVICE, 3, Failed(kind));
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.False(decision.Allowed);
	}

	/// <summary>
	/// Verifies that a failure of any other kind never counts, however often it comes, and takes no place in the table: a rejected login, a rejected host key and every failure after the connect leave the circuit closed. The rows are the fifteen other kinds, as literals.
	/// </summary>
	/// <param name="kind">The failure kind.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(NetTillerFailureKind.Unknown)]
	[InlineData(NetTillerFailureKind.AuthenticationFailed)]
	[InlineData(NetTillerFailureKind.HostKeyRejected)]
	[InlineData(NetTillerFailureKind.ReadFailed)]
	[InlineData(NetTillerFailureKind.ReadTimeout)]
	[InlineData(NetTillerFailureKind.OutputLimitExceeded)]
	[InlineData(NetTillerFailureKind.PromptNotFound)]
	[InlineData(NetTillerFailureKind.ModeChangeFailed)]
	[InlineData(NetTillerFailureKind.ConfigRejected)]
	[InlineData(NetTillerFailureKind.CommitOutcomeUnknown)]
	[InlineData(NetTillerFailureKind.DeviceBusy)]
	[InlineData(NetTillerFailureKind.Unsupported)]
	[InlineData(NetTillerFailureKind.FileTransferFailed)]
	[InlineData(NetTillerFailureKind.LeaseStoreUnavailable)]
	[InlineData(NetTillerFailureKind.LockoutGuard)]
	[InlineData(NetTillerFailureKind.AuthorizationDenied)]
	[InlineData(NetTillerFailureKind.ProtocolError)]
	public async Task ObserveAsync_OfAnyOtherFailureKind_NeverCounts(NetTillerFailureKind kind)
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);

		// Act
		await FailAsync(guard, DEVICE, 10, Failed(kind, deviceRefusal: kind is NetTillerFailureKind.AuthenticationFailed));
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
		Assert.Equal(0, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the enumeration of failure kinds has the nineteen members that the tests above account for (the two that count and the seventeen that do not): a kind that is added fails this test until its row is added to the one that fits.
	/// </summary>
	[Fact]
	public void TheFailureKinds_AreTheTwoThatCountAndTheSeventeenThatDoNot()
	{
		// Arrange and Act
		NetTillerFailureKind[] kinds = Enum.GetValues<NetTillerFailureKind>();

		// Assert
		Assert.Equal(19, kinds.Length);
	}

	/// <summary>
	/// Verifies that a failure that is not classified never counts.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAFailureThatIsNotClassified_NeverCounts()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);

		// Act
		await FailAsync(guard, DEVICE, 10, Failed(kind: null));
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(0, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that only an outcome that is a failure counts: an outcome of another result never counts, whatever failure kind it carries.
	/// </summary>
	/// <param name="result">The result of the outcome.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ConnectionAttemptResult.Connected)]
	[InlineData(ConnectionAttemptResult.Cancelled)]
	[InlineData(ConnectionAttemptResult.NotAttempted)]
	public async Task ObserveAsync_OfAnOutcomeThatIsNotAFailure_NeverCounts(ConnectionAttemptResult result)
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);
		ConnectionAttemptOutcome outcome = new() { Result = result, FailureKind = NetTillerFailureKind.ConnectFailed };

		// Act
		await FailAsync(guard, DEVICE, 10, outcome);
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(0, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the failures have to be in a row: a connection that is made clears the count, so two failures, a connection and two more failures leave the circuit closed, and the entry of the device is gone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_OfAConnection_ClearsTheCountOfTheDevice()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);
		await FailAsync(guard, DEVICE, 2);

		// Act
		await guard.ObserveAsync(Attempt(), Connected());
		int trackedAfterTheConnection = guard.TrackedDevices;
		await FailAsync(guard, DEVICE, 2);
		ConnectionGuardDecision decision = await AskAsync(guard, Attempt());

		// Assert
		Assert.Equal(0, trackedAfterTheConnection);
		Assert.True(decision.Allowed);
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies the rule for a failure that shows the device answered: a login that the device refused (the kind is an authentication failure and the outcome says the device refused the credentials), a rejected host key or an authorization refusal (the device answered, whatever the outcome says about credentials) clears the count, as a connection does, so
	/// two connect failures, one of them, and two more connect failures leave the circuit closed and the entry of the device is gone after it. The rule is one line of the guard, so a change of that rule flips this test and the probe test below.
	/// </summary>
	/// <param name="kind">The failure kind that shows the device answered.</param>
	/// <param name="deviceRefusal">Whether the outcome says the device refused the credentials.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(NetTillerFailureKind.AuthenticationFailed, true)]
	[InlineData(NetTillerFailureKind.HostKeyRejected, false)]
	[InlineData(NetTillerFailureKind.AuthorizationDenied, false)]
	[InlineData(NetTillerFailureKind.AuthorizationDenied, true)]
	public async Task ObserveAsync_OfAFailureThatShowsTheDeviceAnswered_ClearsTheCount(NetTillerFailureKind kind, bool deviceRefusal)
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);

		// Act
		await FailAsync(guard, DEVICE, 2);
		await FailAsync(guard, DEVICE, 1, Failed(kind, deviceRefusal));
		int trackedAfterTheAnswer = guard.TrackedDevices;
		await FailAsync(guard, DEVICE, 2);

		// Assert
		Assert.Equal(0, trackedAfterTheAnswer);
		Assert.Equal(BreakerState.Closed, guard.StateOf(DEVICE));
		Assert.True((await AskAsync(guard, Attempt())).Allowed);
	}

	/// <summary>
	/// Verifies that an outcome that says nothing about whether the device is up neither counts nor clears: two connect failures, one such outcome and a third connect failure open the circuit, whatever the outcome is (a cancellation, an attempt that was never
	/// made, a read that timed out, a busy device, a failure that is not classified, and a login that failed for a local reason, such as a missing or undecodable credential, which never reached the device: the kind is an authentication failure and the outcome does not say
	/// the device refused the credentials). An outcome that is not a failure says nothing even when it carries the kind of a failed login or a rejected host key.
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
	public async Task ObserveAsync_OfAnOutcomeThatSaysNothingAboutTheDevice_NeitherCountsNorClears(ConnectionAttemptResult result, NetTillerFailureKind? kind, bool deviceRefusal)
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);

		// Act
		await FailAsync(guard, DEVICE, 2);
		await guard.ObserveAsync(Attempt(), new ConnectionAttemptOutcome { Result = result, FailureKind = kind, IsDeviceRefusal = deviceRefusal });
		BreakerState beforeTheThird = guard.StateOf(DEVICE);
		await FailAsync(guard, DEVICE, 1);

		// Assert
		Assert.Equal(BreakerState.Closed, beforeTheThird);
		Assert.Equal(BreakerState.Open, guard.StateOf(DEVICE));
	}

	/// <summary>
	/// Verifies that the devices are kept apart: the failures of one device never open the circuit of another, and an open circuit refuses its own device only.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ForTwoDevices_JudgesEachOnItsOwn()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);
		await FailAsync(guard, "device-a:22", 2);
		await FailAsync(guard, "device-b:22", 2);

		// Act
		await FailAsync(guard, "device-a:22", 1);
		ConnectionGuardDecision a = await AskAsync(guard, Attempt("device-a:22"));
		ConnectionGuardDecision b = await AskAsync(guard, Attempt("device-b:22"));
		ConnectionGuardDecision other = await AskAsync(guard, Attempt("device-c:22"));

		// Assert
		Assert.False(a.Allowed);
		Assert.True(b.Allowed);
		Assert.True(other.Allowed);
		Assert.Equal(BreakerState.Closed, guard.StateOf("device-b:22"));
	}

	/// <summary>
	/// Verifies that the identity of a device is compared without regard to the case of its letters, as the session pool compares it: the failures of two spellings add up on one circuit. The white space around an identity is the business of the client, which trims it
	/// before it makes the attempt, so the guard compares what it is given.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ForTwoSpellingsOfTheSameIdentity_SharesOneCircuit()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);

		// Act
		await FailAsync(guard, "Router-1.Example.Net:22", 2);
		await FailAsync(guard, "router-1.example.net:22", 1);

		// Assert
		Assert.Equal(BreakerState.Open, guard.StateOf("ROUTER-1.EXAMPLE.NET:22"));
		Assert.Equal(1, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the credential domain is not part of the key: a device that failed to connect in one domain is refused in every domain, because it is the device that cannot be reached.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_ForAnotherCredentialDomain_SharesTheCircuitOfTheDevice()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3);
		for (int count = 0; count < 3; count++)
		{
			await guard.ObserveAsync(Attempt(domain: null), ConnectFailed());
		}

		// Act
		ConnectionGuardDecision lab = await AskAsync(guard, Attempt(domain: "lab"));

		// Assert
		Assert.False(lab.Allowed);
	}

	/// <summary>
	/// Verifies that the guard copies every option when it is made: a change to the options object afterwards is not seen, neither the threshold, nor the cooldown, nor the bound on the devices.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Constructor_CopiesTheOptions()
	{
		// Arrange
		ManualTimeProvider time = new();
		CircuitBreakerOptions options = new() { FailureThreshold = 3, Cooldown = TimeSpan.FromSeconds(30), MaxTrackedDevices = 2 };
		CircuitBreakerGuard guard = new(options, time);
		options.FailureThreshold = 10;
		options.Cooldown = TimeSpan.FromHours(1);
		options.MaxTrackedDevices = 100;

		// Act
		await FailAsync(guard, DEVICE, 3);
		ConnectionGuardDecision refused = await AskAsync(guard, Attempt());
		time.Advance(TimeSpan.FromSeconds(30));
		ConnectionGuardDecision probe = await AskAsync(guard, Attempt());
		await FailAsync(guard, "device-b:22", 1);
		await FailAsync(guard, "device-c:22", 1);

		// Assert
		Assert.False(refused.Allowed);
		Assert.True(probe.Allowed);
		Assert.Equal(2, guard.TrackedDevices);
	}

	/// <summary>
	/// Verifies that the guard refuses options that do not validate, with fixed text that names no value, and a missing set of options.
	/// </summary>
	/// <param name="threshold">The failure threshold.</param>
	/// <param name="cooldownSeconds">The cooldown, in seconds.</param>
	/// <param name="capacity">The most devices to keep state for.</param>
	[Theory]
	[InlineData(0, 30, 4096)]
	[InlineData(5, 0, 4096)]
	[InlineData(5, 30, 0)]
	[InlineData(123456789, 30, 4096)]
	public void Constructor_WithOptionsThatDoNotValidate_Throws(int threshold, int cooldownSeconds, int capacity)
	{
		// Arrange
		CircuitBreakerOptions options = new() { FailureThreshold = threshold, Cooldown = TimeSpan.FromSeconds(cooldownSeconds), MaxTrackedDevices = capacity };

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => new CircuitBreakerGuard(options));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.StartsWith("The options of the circuit breaker are not valid.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("123456789", failure.Message, StringComparison.Ordinal);
		Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => new CircuitBreakerGuard(null!)).ParamName);
	}
}
