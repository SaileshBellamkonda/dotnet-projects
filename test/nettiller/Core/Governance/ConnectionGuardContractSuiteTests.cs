// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the connection guard contract suite itself: a guard that keeps the contract passes every scenario, and the same guard made to break one clause fails the scenario of that clause with a message that starts with the name
/// of the scenario and says what was observed. Every scenario is the target of some broken guard, and a scenario that a capability of the harness rules out is reported as not applicable and not as passed.
/// </summary>
/// <remarks>
/// <para>
/// What only the client can break has no broken guard of its own here, because no guard can break it: the fixed text of a refusal and of the refusal for a guard that fails (<c>guard.failed</c>), the release of the lease, the
/// creation of no transport, the order in which the guards are asked, the values of the outcome that the guard is told (a connection, a failure with its category, a cancellation, an attempt that was never made), the attempt it is
/// told about, and that a failure while it learns changes nothing for the caller. The scenarios still check those with the guard in the loop, because that is where a registered guard is held to them, and they fail here only for a
/// guard that throws while it decides or learns, or refuses a device that it has no history with; <c>ConnectionGuardTests</c> pins the rest at the client.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionGuardContractSuiteTests
{
	private const string FIRST_ATTEMPT = "Evaluate_ForADeviceWithoutHistory_AllowsTheFirstAttempt";

	private const string RETRY = "Evaluate_WithTheConnectRetry_IsAskedOnceForEveryAttempt";

	private const string DRIVEN_TO_REFUSE = "Evaluate_WhenDrivenToRefuse_RefusesTheCallBeforeAnythingIsOpened";

	private const string REFUSAL_CODE = "Evaluate_WhenItRefuses_NamesItsOwnReasonCodeAndTheKindItDeclares";

	private const string TWO_DEVICES = "Evaluate_ForTwoDevices_JudgesEachOnItsOwn";

	private const string TOLD_HOW_IT_ENDED = "Observe_AfterEveryAttempt_IsToldHowItEnded";

	private const string FAILS_TO_LEARN = "Observe_WhenTheGuardFailsToLearn_DoesNotChangeTheResultOfTheAttempt";

	private const string NOT_ATTEMPTED = "Observe_WhenALaterGuardRefuses_IsToldNotAttemptedAndGivesBackWhatItHeld";

	private const string CANCELLED_WHILE_DECIDING = "Observe_WhenTheCallerCancelsWhileALaterGuardDecides_IsToldCancelledAndGivesBackWhatItHeld";

	private const string CANCELLED_WHILE_CONNECTING = "Observe_WhenTheCallerCancelsWhileConnecting_IsToldCancelledAndGivesBackWhatItHeld";

	private const string FAILS_CLOSED = "Evaluate_WhenAGuardThrowsOrAnswersNothing_RefusesWithFixedText";

	private const string HUNG_LATER = "Evaluate_WhenALaterGuardNeverAnswers_RefusesAtTheBoundAndGivesBackWhatItHeld";

	private const string FILE_CHANNEL = "Evaluate_ForTheFileChannelOfATransfer_IsAskedAfterTheShell";

	private const string CONCURRENT = "Evaluate_ForConcurrentAttemptsAtDifferentDevices_DecidesEachOnItsOwn";

	private const string THREW_FROM_OBSERVE = "The guard threw InvalidOperationException from ObserveAsync, which must not throw";

	private const string THREW_FROM_EVALUATE = "The guard threw InvalidOperationException from EvaluateAsync";

	// The guard that is asked for the harness: the one that refuses as busy, or the one that refuses as locked out.
	private enum Mode
	{
		RateLimited,
		LockingOut,
	}

	// A guard broken in one place: the scenario that must fail, the name of the fault, the guard it is given to, and what the message must say.
	private static readonly (string Scenario, ConnectionGuardFault Fault, Mode Mode, string Message)[] _failures =
	[
		(FIRST_ATTEMPT, ConnectionGuardFault.AlwaysRefuses, Mode.RateLimited, "the first call to a device that the guard has no history with ended with DeviceBusyException, but the guard has to allow it"),
		(RETRY, ConnectionGuardFault.RefusesRepeatedAttempts, Mode.RateLimited, "the call with the connect retry ended with DeviceBusyException after the guard was asked 2 times"),
		(RETRY, ConnectionGuardFault.ThrowsOnEvaluate, Mode.RateLimited, THREW_FROM_EVALUATE + ": a guard answers with a decision"),
		(RETRY, ConnectionGuardFault.AnswersNothing, Mode.RateLimited, "The guard answered nothing from EvaluateAsync"),
		(DRIVEN_TO_REFUSE, ConnectionGuardFault.NeverRefuses, Mode.RateLimited, "the call to the device that the guard was driven to refuse was not refused"),
		(DRIVEN_TO_REFUSE, ConnectionGuardFault.NeverRefuses, Mode.LockingOut, "the call to the device that the guard was driven to refuse was not refused"),
		(DRIVEN_TO_REFUSE, ConnectionGuardFault.RefusesByThrowing, Mode.RateLimited, "The guard threw DeviceBusyException from EvaluateAsync"),
		(REFUSAL_CODE, ConnectionGuardFault.RefusesWithTheCodeOfAnAllowance, Mode.RateLimited, "the refusal of the guard carries the reason code 'guard.allowed'"),
		(REFUSAL_CODE, ConnectionGuardFault.RefusesWithTheWrongKind, Mode.RateLimited, "the refusal of the guard is of the kind LockedOut, but the harness declares Busy"),
		(REFUSAL_CODE, ConnectionGuardFault.RefusesWithTheWrongKind, Mode.LockingOut, "the refusal of the guard is of the kind Busy, but the harness declares LockedOut"),
		(TWO_DEVICES, ConnectionGuardFault.SharesOneStateAcrossDevices, Mode.RateLimited, "the call to a device that the guard was not driven to refuse ended with DeviceBusyException, judged by what the guard learned about another device"),
		(TWO_DEVICES, ConnectionGuardFault.RemembersOnlyTheLastDevice, Mode.RateLimited, "the call to the device that the guard was driven to refuse was allowed after a call to another device connected: the guard forgot what it had learned"),
		(TOLD_HOW_IT_ENDED, ConnectionGuardFault.ThrowsOnObserve, Mode.RateLimited, THREW_FROM_OBSERVE),
		(FAILS_TO_LEARN, ConnectionGuardFault.ThrowsOnObserve, Mode.RateLimited, THREW_FROM_OBSERVE),
		(NOT_ATTEMPTED, ConnectionGuardFault.KeepsTheReservationAfterNotAttempted, Mode.RateLimited, "the call after an attempt that the guard allowed and that was never made ended with DeviceBusyException: the guard kept what it held for that attempt"),
		(NOT_ATTEMPTED, ConnectionGuardFault.ThrowsOnObservingNotAttempted, Mode.RateLimited, THREW_FROM_OBSERVE),
		(CANCELLED_WHILE_DECIDING, ConnectionGuardFault.KeepsTheReservationAfterCancellation, Mode.RateLimited, "the call after an attempt that the caller cancelled ended with DeviceBusyException: the guard kept what it held for that attempt"),
		(CANCELLED_WHILE_CONNECTING, ConnectionGuardFault.KeepsTheReservationAfterCancellation, Mode.RateLimited, "the call after an attempt that the caller cancelled ended with DeviceBusyException: the guard kept what it held for that attempt"),
		(FAILS_CLOSED, ConnectionGuardFault.ThrowsOnObservingNotAttempted, Mode.RateLimited, THREW_FROM_OBSERVE),
		(HUNG_LATER, ConnectionGuardFault.KeepsTheReservationAfterNotAttempted, Mode.RateLimited, "the call after an attempt that was refused at the bound ended with DeviceBusyException: the guard kept what it held for that attempt"),
		(HUNG_LATER, ConnectionGuardFault.ThrowsOnObservingNotAttempted, Mode.RateLimited, THREW_FROM_OBSERVE),
		(FILE_CHANNEL, ConnectionGuardFault.RefusesTheFileChannel, Mode.RateLimited, "the guard refused the attempt for the file channel of the transfer, but it has no history with the device"),
		(FILE_CHANNEL, ConnectionGuardFault.ThrowsForTheFileChannel, Mode.RateLimited, THREW_FROM_EVALUATE),
		(CONCURRENT, ConnectionGuardFault.SharesOneStateAcrossDevices, Mode.RateLimited, "ended with DeviceBusyException while the attempts at other devices were in flight"),
		(CONCURRENT, ConnectionGuardFault.NeverRefuses, Mode.RateLimited, "the call to the device that the guard was driven to refuse was not refused while the attempts at other devices were in flight"),
	];

	// The scenarios that need a refusal, which a harness that cannot drive its guard to one is not held to.
	private static readonly string[] _needRefusal = [DRIVEN_TO_REFUSE, REFUSAL_CODE, TWO_DEVICES];

	// The scenarios that need a time bound, which a harness that sets none is not held to.
	private static readonly string[] _needATimeBound = [HUNG_LATER];

	// The scenarios that make calls to several devices, which a guard with a limit for the whole client is not held to.
	private static readonly string[] _needIndependentDevices = [TWO_DEVICES, TOLD_HOW_IT_ENDED, FAILS_TO_LEARN, CONCURRENT];

	/// <summary>Gets the failing examples: the scenario that must fail, the name of the fault and the guard it is given to.</summary>
	/// <value>One row for each example.</value>
	public static TheoryData<string, string, string> Failures
	{
		get
		{
			TheoryData<string, string, string> rows = new();
			foreach ((string scenario, ConnectionGuardFault fault, Mode mode, _) in _failures)
			{
				rows.Add(scenario, fault.ToString(), mode.ToString());
			}

			return rows;
		}
	}

	/// <summary>Gets every scenario of the suite with each of the two guards.</summary>
	/// <value>The name of the scenario and the guard.</value>
	public static TheoryData<string, string> ScenariosWithBothGuards
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach (ContractScenario<IConnectionGuardContractHarness> scenario in ConnectionGuardContractScenarios.All)
			{
				rows.Add(scenario.Name, nameof(Mode.RateLimited));
				rows.Add(scenario.Name, nameof(Mode.LockingOut));
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. ConnectionGuardContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets the scenarios that need a refusal.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> NeedARefusal => [.. _needRefusal];

	/// <summary>Gets the scenarios that need a time bound.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> NeedATimeBound => [.. _needATimeBound];

	/// <summary>Gets the scenarios that make calls to several devices.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> NeedIndependentDevices => [.. _needIndependentDevices];

	private static ConnectionGuardContractHarness HarnessOf(Mode mode, ConnectionGuardFault fault = ConnectionGuardFault.None) =>
		mode == Mode.LockingOut ? ConnectionGuardContractHarness.LockingOut(fault) : ConnectionGuardContractHarness.RateLimited(fault);

	// A scenario that ends with anything but a pass has an exception here; null is a pass.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The test exists to record whatever a scenario throws for a broken guard.")]
	private static async Task<Dictionary<string, Exception?>> RunAllAsync(Func<IConnectionGuardContractHarness> create, CancellationToken cancellationToken)
	{
		Dictionary<string, Exception?> outcomes = [];
		foreach (ContractScenario<IConnectionGuardContractHarness> scenario in ConnectionGuardContractScenarios.All)
		{
			IConnectionGuardContractHarness harness = create();
			await using (harness)
			{
				try
				{
					await scenario.RunAsync(harness, cancellationToken);
					outcomes[scenario.Name] = null;
				}
				catch (Exception failure)
				{
					outcomes[scenario.Name] = failure;
				}
			}
		}

		return outcomes;
	}

	#region A guard that keeps the contract

	/// <summary>
	/// Verifies that a guard that keeps the contract passes every scenario, whichever refusal it gives, so that a failure below is caused by the one place where the guard was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="mode">The guard.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(ScenariosWithBothGuards))]
	public async Task Scenario_OnAGuardThatKeepsTheContract_Passes(string scenario, string mode)
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using ConnectionGuardContractHarness harness = HarnessOf(Enum.Parse<Mode>(mode));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ConnectionGuardContractScenarios.Find(scenario).RunAsync(harness, cancellationToken));

		// Assert
		Assert.Null(failure);
	}

	#endregion

	#region Broken guards fail

	/// <summary>
	/// Verifies that a guard broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says what was observed.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <param name="modeName">The guard that has the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenGuard_FailsWithTheNameOfTheScenario(string scenario, string faultName, string modeName)
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ConnectionGuardFault fault = Enum.Parse<ConnectionGuardFault>(faultName);
		Mode mode = Enum.Parse<Mode>(modeName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault && row.Mode == mode).Message;
		await using ConnectionGuardContractHarness harness = HarnessOf(mode, fault);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => ConnectionGuardContractScenarios.Find(scenario).RunAsync(harness, cancellationToken));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every scenario of the suite is the target of at least one broken guard, that is, is named in the table of faults above, and so is checked to fail for a fault of its own clause (that fault fails the scenario
	/// by name, in the test above), and that the table names no scenario that does not exist.
	/// </summary>
	[Fact]
	public void EveryScenario_IsTargetedByABrokenGuard()
	{
		// Arrange
		string[] all = [.. ConnectionGuardContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];
		string[] targeted = [.. _failures.Select(static entry => entry.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.NotEmpty(all);
		Assert.Empty(all.Except(targeted, StringComparer.Ordinal));
		Assert.Empty(targeted.Except(all, StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the table of faults names every fault, so that a fault that is added to the enum and not to the table is noticed: the faults of the table are all the faults but <see cref="ConnectionGuardFault.None"/>.
	/// </summary>
	[Fact]
	public void EveryFault_HasAnEntryInTheTableOfFailures()
	{
		// Arrange
		ConnectionGuardFault[] expected = [.. Enum.GetValues<ConnectionGuardFault>().Where(static fault => fault != ConnectionGuardFault.None).Order()];

		// Act
		ConnectionGuardFault[] tabled = [.. _failures.Select(static entry => entry.Fault).Distinct().Order()];

		// Assert
		Assert.Equal(expected, tabled);
	}

	/// <summary>
	/// Verifies what a guard that refuses every attempt, a device it has no history with included, passes and fails: it is a guard that refuses when it is driven to, so the two scenarios about a refusal pass, and every
	/// scenario that needs an allowance fails with a contract violation whose message starts with its name (and never with another exception, or a hang).
	/// </summary>
	/// <returns>A task that completes when every scenario has run.</returns>
	[Fact(Timeout = 120_000)]
	public async Task Suite_OnAGuardThatAlwaysRefuses_FailsEveryScenarioThatNeedsAnAllowance_ByName()
	{
		// Arrange
		string[] refusals = [DRIVEN_TO_REFUSE, REFUSAL_CODE];

		// Act
		Dictionary<string, Exception?> outcomes = await RunAllAsync(() => ConnectionGuardContractHarness.RateLimited(ConnectionGuardFault.AlwaysRefuses), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ConnectionGuardContractScenarios.All.Count, outcomes.Count);
		foreach ((string name, Exception? outcome) in outcomes)
		{
			if (refusals.Contains(name))
			{
				Assert.True(outcome is null, $"{name}: {outcome}");
				continue;
			}

			ContractViolationException violation = Assert.IsType<ContractViolationException>(outcome);
			Assert.StartsWith(name + ": ", violation.Message, StringComparison.Ordinal);
		}
	}

	#endregion

	#region Not applicable

	/// <summary>
	/// Verifies that a scenario that needs a refusal is reported as not applicable, with the reason, and not as passed, when the harness says that its guard cannot be driven to one.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(NeedARefusal))]
	public async Task Scenario_ThatNeedsARefusal_WhenTheGuardCannotBeDrivenToOne_IsNotApplicable(string scenario)
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using ConnectionGuardContractHarness harness = ConnectionGuardContractHarness.WithCapabilities(new ConnectionGuardContractCapabilities { CanBeDrivenToRefusal = false });

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => ConnectionGuardContractScenarios.Find(scenario).RunAsync(harness, cancellationToken));

		// Assert
		Assert.False(string.IsNullOrWhiteSpace(skipped.Message));
	}

	/// <summary>
	/// Verifies that a scenario that needs a time bound is reported as not applicable, never as passed, when the harness sets none.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(NeedATimeBound))]
	public async Task Scenario_ThatNeedsATimeBound_WhenTheHarnessSetsNone_IsNotApplicable(string scenario)
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using ConnectionGuardContractHarness harness = ConnectionGuardContractHarness.WithCapabilities(new ConnectionGuardContractCapabilities());

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => ConnectionGuardContractScenarios.Find(scenario).RunAsync(harness, cancellationToken));

		// Assert
		Assert.Contains("sets no time bound", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a scenario that makes calls to several devices is reported as not applicable when the harness says that its guard keeps a state for the whole client.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(NeedIndependentDevices))]
	public async Task Scenario_ThatComparesDevices_WhenTheGuardKeepsOneStateForAll_IsNotApplicable(string scenario)
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using ConnectionGuardContractHarness harness = ConnectionGuardContractHarness.WithCapabilities(new ConnectionGuardContractCapabilities { KeepsStatePerDevice = false });

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => ConnectionGuardContractScenarios.Find(scenario).RunAsync(harness, cancellationToken));

		// Assert
		Assert.False(string.IsNullOrWhiteSpace(skipped.Message));
	}

	/// <summary>
	/// Verifies that the scenarios that a guard with one state for the whole client is not held to are exactly the ones that make calls to several devices: each of them is reported as not applicable, and every other scenario still
	/// runs and passes.
	/// </summary>
	/// <returns>A task that completes when every scenario has run.</returns>
	[Fact(Timeout = 120_000)]
	public async Task Suite_OnAGuardThatKeepsOneStateForAll_ReportsExactlyTheScenariosThatCompareDevicesAsNotApplicable()
	{
		// Act
		Dictionary<string, Exception?> outcomes = await RunAllAsync(() => ConnectionGuardContractHarness.WithCapabilities(new ConnectionGuardContractCapabilities { KeepsStatePerDevice = false, CallBound = ConnectionGuardContractHarness.CallBound }), TestContext.Current.CancellationToken);

		// Assert
		foreach ((string name, Exception? outcome) in outcomes)
		{
			if (_needIndependentDevices.Contains(name))
			{
				_ = Assert.IsType<ContractNotApplicableException>(outcome);
			}
			else
			{
				Assert.True(outcome is null, $"{name}: {outcome}");
			}
		}
	}

	/// <summary>
	/// Verifies that a guard that cannot be driven to a refusal still passes every scenario that does not need one, and that the concurrency scenario then runs its first part: not applicable is the verdict only for what
	/// cannot be exercised.
	/// </summary>
	/// <returns>A task that completes when every scenario has run.</returns>
	[Fact(Timeout = 120_000)]
	public async Task Suite_OnAGuardThatCannotBeDrivenToRefusal_PassesEveryScenarioThatDoesNotNeedOne()
	{
		// Act
		Dictionary<string, Exception?> outcomes = await RunAllAsync(() => ConnectionGuardContractHarness.WithCapabilities(new ConnectionGuardContractCapabilities { CanBeDrivenToRefusal = false, CallBound = ConnectionGuardContractHarness.CallBound }), TestContext.Current.CancellationToken);

		// Assert
		foreach ((string name, Exception? outcome) in outcomes)
		{
			if (_needRefusal.Contains(name))
			{
				_ = Assert.IsType<ContractNotApplicableException>(outcome);
			}
			else
			{
				Assert.True(outcome is null, $"{name}: {outcome}");
			}
		}
	}

	#endregion

	#region The scenario that lets attempts overlap

	/// <summary>
	/// Verifies that the concurrency scenario really holds every attempt in flight at the same moment: a guard that records how many attempts it allowed and has not yet been told about sees all four devices at once, which is
	/// what lets a guard that limits the whole client fail it, and does not depend on the clock or on the order in which the calls start.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact(Timeout = 120_000)]
	public async Task ConcurrentScenario_HoldsEveryAttemptInFlightAtTheSameMoment()
	{
		// Arrange
		await using OverlapRecordingHarness harness = new();

		// Act
		await ConnectionGuardContractScenarios.Find(CONCURRENT).RunAsync(harness, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(4, harness.MostInFlight);
	}

	#endregion

	#region The list of scenarios

	/// <summary>
	/// Verifies that every scenario can be found by its name, and that an unknown, blank or missing name is refused.
	/// </summary>
	[Fact]
	public void Find_ReturnsTheScenarioOfTheName_AndRefusesAnyOtherName()
	{
		// Act and Assert
		foreach (ContractScenario<IConnectionGuardContractHarness> scenario in ConnectionGuardContractScenarios.All)
		{
			Assert.Same(scenario, ConnectionGuardContractScenarios.Find(scenario.Name));
		}

		_ = Assert.Throws<ArgumentException>(static () => ConnectionGuardContractScenarios.Find("No_Such_Scenario"));
		_ = Assert.Throws<ArgumentException>(static () => ConnectionGuardContractScenarios.Find(" "));
		_ = Assert.Throws<ArgumentNullException>(static () => ConnectionGuardContractScenarios.Find(null!));
	}

	/// <summary>
	/// Verifies that a harness that states nothing is taken for a guard that can be driven to a refusal, refuses as busy and keeps its state for each device.
	/// </summary>
	[Fact]
	public void Capabilities_ByDefault_DescribeAGuardThatRefusesAsBusyAndJudgesEachDevice()
	{
		// Act
		ConnectionGuardContractCapabilities capabilities = new();

		// Assert
		Assert.True(capabilities.CanBeDrivenToRefusal);
		Assert.Equal(ConnectionRefusal.Busy, capabilities.Refusal);
		Assert.True(capabilities.KeepsStatePerDevice);
		Assert.Null(capabilities.CallBound);
	}

	#endregion

	/// <summary>A harness over a guard that allows every attempt and records how many were in flight at once, to show that the concurrency scenario overlaps its attempts.</summary>
	private sealed class OverlapRecordingHarness : IConnectionGuardContractHarness
	{
		private readonly OverlapRecordingGuard _guard = new();

		/// <inheritdoc/>
		public ConnectionGuardContractCapabilities Capabilities { get; } = new() { CanBeDrivenToRefusal = false };

		/// <inheritdoc/>
		public IConnectionGuard Guard => _guard;

		/// <inheritdoc/>
		public ManualTimeProvider Clock { get; } = new();

		/// <summary>Gets the most attempts that the guard allowed and was not yet told about.</summary>
		public int MostInFlight => _guard.MostInFlight;

		/// <inheritdoc/>
		public ValueTask DriveToRefusalAsync(ConnectionGuardContractDriver driver, string device, CancellationToken cancellationToken) => ValueTask.CompletedTask;

		/// <inheritdoc/>
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>A guard that allows everything and keeps the high-water mark of the attempts it has allowed and not been told about.</summary>
	private sealed class OverlapRecordingGuard : IConnectionGuard
	{
		private int _inFlight;

		private int _most;

		/// <summary>Gets the most attempts in flight at the same moment.</summary>
		public int MostInFlight => Volatile.Read(ref _most);

		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
		{
			int now = Interlocked.Increment(ref _inFlight);
			int seen = Volatile.Read(ref _most);
			while (now > seen && Interlocked.CompareExchange(ref _most, now, seen) != seen)
			{
				seen = Volatile.Read(ref _most);
			}

			return ValueTask.FromResult(ConnectionGuardDecision.Allow());
		}

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			_ = Interlocked.Decrement(ref _inFlight);
			return ValueTask.CompletedTask;
		}
	}
}
