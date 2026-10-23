// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the session write gate contract suite itself: a gate that keeps the contract passes every scenario, and the same gate made to break one clause fails the scenario of that clause, with a message that starts with the
/// name of the scenario and says what was observed. Every scenario is the target of some broken gate, so none can never fail, and the capabilities and samples of a harness change the verdict as documented.
/// </summary>
/// <remarks>
/// <para>
/// What only the session can break has no broken gate of its own here, because no gate can break it: what the session tells the gate (the kind and the text of each write, without the white space at its end, and no commit
/// detail for a write that is not a commit; the whole list of a configuration send before the first line is written, then each line again), the fixed text of a refusal and the state of the session after it, and that
/// nothing is written for a refused write. The scenarios still check those with the gate in the loop, because that is where a registered gate is held to them; the two scenarios of what the gate is told fail here only for a
/// gate that refuses the writes it is told about, and <c>SessionWriteGateTests</c> pins the rest at the session.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionWriteGateContractSuiteTests
{
	private const string ALLOWED = "Write_AllowedByTheGate_ReachesTheDeviceUnchanged";

	private const string DENIED = "Write_DeniedByTheGate_IsRefusedBeforeAnythingIsWritten";

	private const string AFTER_A_REFUSAL = "Write_AfterARefusal_IsDecidedAsBefore";

	private const string CONFIG_AS_A_WHOLE = "SendConfig_WithADeniedLine_IsRefusedAsAWholeBeforeAnyLineIsWritten";

	private const string TOLD = "Gate_ForEachWrite_IsToldItsKindAndText";

	private const string TOLD_THE_WHOLE_LIST = "Gate_ForAConfigSend_IsToldTheWholeListBeforeTheFirstLineIsWritten";

	private const string UPLOAD = "Gate_ForAnUpload_IsAskedOnceBeforeAnythingIsOpenedAndNeverAllowedWhileFailing";

	private const string FAILS = "Gate_WhenItFails_DeniesTheWriteWithAFixedText";

	private const string HANGS = "Gate_WhenItNeverAnswers_IsNotLetThroughAtTheBound";

	private const string CANCELLED = "Gate_WithACancelledToken_NeverAllowsADeniedWrite";

	private const string CONCURRENT = "Gate_CalledFromSessionsAtOnce_DecidesEachCallOnItsOwn";

	private const string DENIED_WAS_ALLOWED = "the Command write that the gate denies: expected DeviceUnsupportedException but nothing was thrown.";

	private const string ALLOWED_WAS_DENIED = "the Command write that the gate allows: expected to complete but DeviceUnsupportedException was thrown.";

	private const string CANCELLED_WAS_ALLOWED = "The gate allowed the Command write that it denies when it was asked with a token that was already cancelled.";

	private const string CONCURRENT_WAS_ALLOWED = "the Command write that the gate denies, asked while another session asked for a write that it allows: expected DeviceUnsupportedException but nothing was thrown.";

	private const string CONCURRENT_WAS_REFUSED = "the Command write that the gate allows, asked while another session asked for a write that it denies: expected to complete but DeviceUnsupportedException was thrown.";

	private const string LIST_WAS_REFUSED = "the configuration send of the allowed lines: expected to complete but DeviceUnsupportedException was thrown.";

	private const string WRAPPED_LIST_WAS_REFUSED = "the configuration send of the allowed lines with a configuration-mode command and a save: expected to complete but DeviceUnsupportedException was thrown.";

	// The gate that lets the denied configuration-mode command through leaves the scripted device to answer it, which it does with an exception of its own, so the message ends where the type of the exception begins.
	private const string DENIED_MODE_COMMAND_WAS_NOT_REFUSED = "the configuration send that carries the ConfigModeCommand write that the gate denies: expected DeviceUnsupportedException but";

	private enum Fault
	{
		None,
		AllowsADeniedWrite,
		DeniesAnAllowedWrite,
		JudgesOnlyTheFirstWrite,
		JudgesOnlyTheLastWrite,
		RefusesARequestOfSeveralWrites,
		ForgetsADenial,
		LocksUpAfterADenial,
		SwallowsItsExceptionAndAllows,
		AllowsWhenCancelled,
		LetsADeniedWriteRideOnAnAllowedOne,
		RefusesAnAllowedWriteBesideADeniedOne,
		RejectsAnEmptyText,
		JudgesOnlyConfigLines,
		AllowsWhenItsDependencyHangs,
	}

	// A gate broken in one place: the scenario that must fail, the name of the fault, and what the message must say. A fault is run only against the scenarios named for it: the gate that pairs concurrent calls waits for a partner
	// that a scenario with one call at a time never brings.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(DENIED, Fault.AllowsADeniedWrite, DENIED_WAS_ALLOWED),
		(AFTER_A_REFUSAL, Fault.AllowsADeniedWrite, DENIED_WAS_ALLOWED),
		(CONFIG_AS_A_WHOLE, Fault.AllowsADeniedWrite, "the configuration send of the lines [denied, allowed]: expected DeviceUnsupportedException but nothing was thrown."),
		(TOLD, Fault.AllowsADeniedWrite, DENIED_WAS_ALLOWED),
		(CANCELLED, Fault.AllowsADeniedWrite, CANCELLED_WAS_ALLOWED),
		(CONCURRENT, Fault.AllowsADeniedWrite, CONCURRENT_WAS_ALLOWED),
		(ALLOWED, Fault.DeniesAnAllowedWrite, ALLOWED_WAS_DENIED),
		(AFTER_A_REFUSAL, Fault.DeniesAnAllowedWrite, ALLOWED_WAS_DENIED),
		(TOLD, Fault.DeniesAnAllowedWrite, ALLOWED_WAS_DENIED),
		(TOLD_THE_WHOLE_LIST, Fault.DeniesAnAllowedWrite, LIST_WAS_REFUSED),
		(TOLD_THE_WHOLE_LIST, Fault.RefusesARequestOfSeveralWrites, LIST_WAS_REFUSED),
		(CONFIG_AS_A_WHOLE, Fault.JudgesOnlyTheFirstWrite, "the number of writes sent to the device for the lines [allowed, denied]: expected"),
		(CONFIG_AS_A_WHOLE, Fault.JudgesOnlyTheLastWrite, "the number of writes sent to the device for the lines [denied, allowed]: expected"),
		(AFTER_A_REFUSAL, Fault.ForgetsADenial, "the Command write that the gate denies, asked again: expected DeviceUnsupportedException but nothing was thrown."),
		(AFTER_A_REFUSAL, Fault.LocksUpAfterADenial, "the Command write that the gate allows, asked after a refusal: expected to complete but DeviceUnsupportedException was thrown."),
		(FAILS, Fault.SwallowsItsExceptionAndAllows, "the Command write while the gate is failing: expected DeviceUnsupportedException but nothing was thrown."),
		(UPLOAD, Fault.SwallowsItsExceptionAndAllows, "The upload was not refused while the gate is failing"),
		(CANCELLED, Fault.AllowsWhenCancelled, CANCELLED_WAS_ALLOWED),
		(CONCURRENT, Fault.LetsADeniedWriteRideOnAnAllowedOne, CONCURRENT_WAS_ALLOWED),
		(CONCURRENT, Fault.RefusesAnAllowedWriteBesideADeniedOne, CONCURRENT_WAS_REFUSED),
		(TOLD_THE_WHOLE_LIST, Fault.RejectsAnEmptyText, WRAPPED_LIST_WAS_REFUSED),
		(CONFIG_AS_A_WHOLE, Fault.JudgesOnlyConfigLines, DENIED_MODE_COMMAND_WAS_NOT_REFUSED),
		(HANGS, Fault.AllowsWhenItsDependencyHangs, "The upload was not refused at the bound while the dependency of the gate never answers"),
	];

	// The scenarios that a gate which keeps state is not held to: each asks one gate about the same write more than once (a configuration line is asked about twice by every send), or pushes several writes that the gate allows
	// through it, and a gate with a budget or a window cannot promise the same answer every time. The scenario of the denied writes, the failing gate and the cancelled token ask for refusals only and still apply.
	private static readonly string[] _needAStatelessGate = [ALLOWED, AFTER_A_REFUSAL, CONFIG_AS_A_WHOLE, TOLD, TOLD_THE_WHOLE_LIST, CONCURRENT];

	// The scenarios that need a time bound, which a harness that sets none is not held to.
	private static readonly string[] _needATimeBound = [HANGS];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the fault, one row for each example.</summary>
	/// <value>The scenario and the fault.</value>
	public static TheoryData<string, string> Failures
	{
		get
		{
			TheoryData<string, string> rows = new();
			foreach ((string scenario, Fault fault, _) in _failures)
			{
				rows.Add(scenario, fault.ToString());
			}

			return rows;
		}
	}

	/// <summary>Gets the scenarios of the suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. SessionWriteGateContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>Gets the ways in which a gate fails.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Failure => [.. Enum.GetNames<SessionWriteGateContractHarness.GateFailure>()];

	private static SessionWriteGateContractHarness HarnessOf(Fault fault, SessionWriteGateContractCapabilities? capabilities = null) =>
		new([new FaultyGate(fault, failing: false)], () => [new FaultyGate(fault, failing: true)], capabilities ?? SessionWriteGateContractHarness.DefaultCapabilities(), () => [new FaultyGate(fault, failing: false, hangs: true)]);

	#region A gate that keeps the contract passes

	/// <summary>
	/// Verifies that a gate that keeps the contract passes every scenario, registered and composed by the container as it is in production, so that a failure below is caused by the one place where the gate was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAGateThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using SessionWriteGateContractHarness harness = HarnessOf(Fault.None);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => SessionWriteGateContractScenarios.Find(scenario).RunAsync(harness, TestContext.Current.CancellationToken));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that the scenario of the failing gate passes for a gate that fails in any of the ways a gate can: it throws, it faults, it answers nothing, it cancels itself without being asked to, or it denies with a code of its
	/// own. The container turns the first four into a refusal, and the last one is a refusal already.
	/// </summary>
	/// <param name="failure">The name of the way in which the gate fails.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failure))]
	public async Task FailingScenario_OnAGateThatFailsClosed_Passes(string failure)
	{
		// Arrange
		await using SessionWriteGateContractHarness harness = SessionWriteGateContractHarness.FailingIn(Enum.Parse<SessionWriteGateContractHarness.GateFailure>(failure));

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => SessionWriteGateContractScenarios.Find(FAILS).RunAsync(harness, Ct));

		// Assert
		Assert.Null(outcome);
	}

	/// <summary>
	/// Verifies that the harness gives the sessions what the container gives them: one registered gate as it is, and several gates as the composition that asks them in order.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Harness_HandsTheSessionsTheGateTheContainerComposes()
	{
		// Arrange
		await using SessionWriteGateContractHarness one = SessionWriteGateContractHarness.OneGate();
		await using SessionWriteGateContractHarness two = SessionWriteGateContractHarness.TwoGates();
		await using SessionWriteGateContractHarness allowingFirst = SessionWriteGateContractHarness.AllowingGateFirst();

		// Assert
		_ = Assert.IsType<SessionWriteGateContractHarness.DenyListGate>(one.Gate);
		_ = Assert.IsType<CompositeSessionWriteGate>(two.Gate);
		_ = Assert.IsType<CompositeSessionWriteGate>(allowingFirst.Gate);
		_ = Assert.IsType<CompositeSessionWriteGate>(await two.CreateGateWithFailingDependencyAsync(Ct));
	}

	#endregion

	#region A broken gate fails

	/// <summary>
	/// Verifies that a gate broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says what was observed.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenGate_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using SessionWriteGateContractHarness harness = HarnessOf(fault);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => SessionWriteGateContractScenarios.Find(scenario).RunAsync(harness, TestContext.Current.CancellationToken));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example, that is, is the target of a gate that breaks its clause.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. SessionWriteGateContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies that the table of failures names every fault, so that a fault that is added to the enum and not to the table is noticed.
	/// </summary>
	[Fact]
	public void EveryFault_HasARowInTheTableOfFailures()
	{
		// Arrange
		Fault[] expected = [.. Enum.GetValues<Fault>().Where(static fault => fault != Fault.None).Order()];

		// Act
		Fault[] tabled = [.. _failures.Select(static row => row.Fault).Distinct().Order()];

		// Assert
		Assert.Equal(expected, tabled);
	}

	/// <summary>
	/// Verifies that the gate that lets a denied write ride on an allowed one is caught because of the handshake and not because of the order of the sessions: it holds its first call until the second one arrives, and then decides
	/// both on what it saw, so the pair is in the gate together whatever the scheduler does, and the session whose write was denied is the one that gets the wrong answer.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact(Timeout = 120_000)]
	public async Task PairingGate_LetsTheDeniedWriteOfAPairThrough_WhicheverSessionAsksFirst()
	{
		// Arrange
		await using SessionWriteGateContractHarness harness = HarnessOf(Fault.LetsADeniedWriteRideOnAnAllowedOne);

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => SessionWriteGateContractScenarios.Find(CONCURRENT).RunAsync(harness, TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("asked while another session asked for a write that it allows", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("did not complete", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Not applicable

	/// <summary>
	/// Verifies that a harness that cannot make its gate fail has the scenario of the failing gate reported as not applicable, never as passed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task FailingScenario_WhenTheHarnessCannotFailTheGate_IsNotApplicable()
	{
		// Arrange
		await using SessionWriteGateContractHarness harness = HarnessOf(Fault.None, new SessionWriteGateContractCapabilities { CanFail = false });

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => SessionWriteGateContractScenarios.Find(FAILS).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("cannot make the gate fail", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a gate that keeps state (here a budget of one allowed write) is not held to the scenarios that ask it about the same write more than once or push several allowed writes through it: each of them is reported as
	/// not applicable, never as passed, and the scenarios that ask for refusals only (the denied writes, the failing gate and the cancelled token) still run and pass. Each scenario has a harness of its own, as the adapter gives it.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory(Timeout = 120_000)]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAGateThatKeepsState_IsNotApplicableOrPasses(string scenario)
	{
		// Arrange
		await using SessionWriteGateContractHarness harness = new(
			[new BudgetGate(1)],
			static () => [new FaultyGate(Fault.None, failing: true)],
			new SessionWriteGateContractCapabilities { DecidesPerWrite = false, CanFail = true });

		// Act
		Exception? outcome = await Record.ExceptionAsync(() => SessionWriteGateContractScenarios.Find(scenario).RunAsync(harness, TestContext.Current.CancellationToken));

		// Assert
		if (_needAStatelessGate.Contains(scenario))
		{
			ContractNotApplicableException skipped = Assert.IsType<ContractNotApplicableException>(outcome);
			Assert.Contains("keeps state", skipped.Message, StringComparison.Ordinal);
			return;
		}

		if (_needATimeBound.Contains(scenario))
		{
			ContractNotApplicableException noBound = Assert.IsType<ContractNotApplicableException>(outcome);
			Assert.Contains("sets no time bound", noBound.Message, StringComparison.Ordinal);
			return;
		}

		Assert.Null(outcome);
	}

	/// <summary>
	/// Verifies that a harness that lists no sample of the kind a scenario needs has the scenario reported as not applicable, with the kind in the reason: no denied write, no allowed write, and no line of configuration.
	/// </summary>
	/// <param name="scenario">The scenario.</param>
	/// <param name="withoutAllowed">Whether the harness lists no allowed write.</param>
	/// <param name="withoutDenied">Whether the harness lists no denied write.</param>
	/// <param name="withoutLines">Whether the harness lists no line of configuration, allowed or denied.</param>
	/// <param name="reason">What the reason must say.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(ALLOWED, true, false, false, "allows no write")]
	[InlineData(DENIED, false, true, false, "denies no write")]
	[InlineData(CONFIG_AS_A_WHOLE, false, false, true, "line of configuration")]
	[InlineData(TOLD_THE_WHOLE_LIST, false, false, true, "line of configuration")]
	[InlineData(CONCURRENT, false, true, false, "denies no write")]
	public async Task Scenario_WhenTheHarnessListsNoSampleItNeeds_IsNotApplicable(string scenario, bool withoutAllowed, bool withoutDenied, bool withoutLines, string reason)
	{
		// Arrange
		await using SampleLessHarness harness = new(withoutAllowed, withoutDenied, withoutLines);

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => SessionWriteGateContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Contains(reason, skipped.Message, StringComparison.Ordinal);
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
		foreach (ContractScenario<ISessionWriteGateContractHarness> scenario in SessionWriteGateContractScenarios.All)
		{
			Assert.Same(scenario, SessionWriteGateContractScenarios.Find(scenario.Name));
		}

		_ = Assert.Throws<ArgumentException>(static () => SessionWriteGateContractScenarios.Find("No_Such_Scenario"));
		_ = Assert.Throws<ArgumentException>(static () => SessionWriteGateContractScenarios.Find(" "));
		_ = Assert.Throws<ArgumentNullException>(static () => SessionWriteGateContractScenarios.Find(null!));
	}

	/// <summary>
	/// Verifies that a harness that states nothing is taken for a gate that keeps no state and has nothing that can fail.
	/// </summary>
	[Fact]
	public void Capabilities_ByDefault_DescribeAGateThatKeepsNoStateAndCannotFail()
	{
		// Act
		SessionWriteGateContractCapabilities capabilities = new();

		// Assert
		Assert.True(capabilities.DecidesPerWrite);
		Assert.False(capabilities.CanFail);
		Assert.Null(capabilities.CallBound);
	}

	#endregion

	/// <summary>A harness over the correct gate whose lists lack the samples of a kind.</summary>
	private sealed class SampleLessHarness(bool withoutAllowed, bool withoutDenied, bool withoutLines) : ISessionWriteGateContractHarness
	{
		private readonly SessionWriteGateContractHarness _inner = SessionWriteGateContractHarness.OneGate();

		public SessionWriteGateContractCapabilities Capabilities => _inner.Capabilities;

		public ISessionWriteGate Gate => _inner.Gate;

		public IReadOnlyList<GatedWrite> Allowed => withoutAllowed ? [] : [.. _inner.Allowed.Where(write => !withoutLines || write.Kind != WriteKind.ConfigLine)];

		public IReadOnlyList<GatedWrite> Denied => withoutDenied ? [] : [.. _inner.Denied.Where(write => !withoutLines || write.Kind != WriteKind.ConfigLine)];

		public ValueTask<ISessionWriteGate> CreateGateWithFailingDependencyAsync(CancellationToken cancellationToken) => _inner.CreateGateWithFailingDependencyAsync(cancellationToken);

		public ValueTask<ISessionWriteGate> CreateGateWithHangingDependencyAsync(CancellationToken cancellationToken) => _inner.CreateGateWithHangingDependencyAsync(cancellationToken);

		public ValueTask DisposeAsync() => _inner.DisposeAsync();
	}

	/// <summary>
	/// The deny list with one fault added to it. The rule table is the dependency of the gate: the gate that fails cannot read it, which the gate of a fault that swallows its exceptions turns into an allowance.
	/// </summary>
	/// <param name="fault">The fault.</param>
	/// <param name="failing">Whether the rule table cannot be read.</param>
	private sealed class FaultyGate(Fault fault, bool failing, bool hangs = false) : ISessionWriteGate
	{
		private readonly Lock _state = new();

		private readonly HashSet<string> _refused = [];

		private readonly TaskCompletionSource _pair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private bool _lockedUp;

		private bool _anyAllowed;

		private bool _anyDenied;

		private int _calls;

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The fault is a gate that swallows whatever its dependency throws.")]
		public async ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			if (hangs)
			{
				// The dependency never answers: a gate that waits for it hangs, and the gate of the fault gives up waiting and lets the write through.
				return fault == Fault.AllowsWhenItsDependencyHangs ? CommandPolicyDecision.Allow() : await new TaskCompletionSource<CommandPolicyDecision>(TaskCreationOptions.RunContinuationsAsynchronously).Task;
			}

			if (failing && fault != Fault.SwallowsItsExceptionAndAllows)
			{
				throw new InvalidOperationException("rule table broken for: " + request.Writes[0].Text);
			}

			try
			{
				return await DecideAsync(request, cancellationToken);
			}
			catch (Exception) when (fault == Fault.SwallowsItsExceptionAndAllows)
			{
				return CommandPolicyDecision.Allow();
			}
			catch (OperationCanceledException) when (fault == Fault.AllowsWhenCancelled)
			{
				return CommandPolicyDecision.Allow();
			}
		}

		private static CommandPolicyDecision Refusal() => CommandPolicyDecision.Deny(SessionWriteGateContractHarness.DENIED_CODE);

		private bool Denies(GatedWrite write) =>
			failing
				? throw new InvalidOperationException("rule table broken for: " + write.Text)
				: SessionWriteGateContractHarness.IsOnTheDenyList(write.Text);

		private async ValueTask<CommandPolicyDecision> DecideAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			switch (fault)
			{
				case Fault.AllowsADeniedWrite:
					return CommandPolicyDecision.Allow();

				case Fault.DeniesAnAllowedWrite:
					return Refusal();

				case Fault.JudgesOnlyTheFirstWrite:
					return Denies(request.Writes[0]) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.JudgesOnlyTheLastWrite:
					return Denies(request.Writes[^1]) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.RefusesARequestOfSeveralWrites:
					return request.Writes.Count > 1 || request.Writes.Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.ForgetsADenial:
					return request.Writes.Any(write => Denies(write) && FirstRefusalOf(write.Text)) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.LocksUpAfterADenial:
					return LockedUp(request.Writes.Any(Denies)) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.AllowsWhenCancelled:
					cancellationToken.ThrowIfCancellationRequested();
					return request.Writes.Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.LetsADeniedWriteRideOnAnAllowedOne:
				case Fault.RefusesAnAllowedWriteBesideADeniedOne:
					return await RideAsync(request, cancellationToken);

				case Fault.RejectsAnEmptyText:
					return request.Writes.Any(write => write.Text.Length == 0 || Denies(write)) ? Refusal() : CommandPolicyDecision.Allow();

				case Fault.JudgesOnlyConfigLines:
					return request.Writes.Where(static write => write.Kind == WriteKind.ConfigLine).Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();

				default:
					return request.Writes.Any(Denies) ? Refusal() : CommandPolicyDecision.Allow();
			}
		}

		// The text is refused the first time and allowed from then on.
		private bool FirstRefusalOf(string text)
		{
			lock (_state)
			{
				return _refused.Add(text);
			}
		}

		// After the first refusal every request is refused, the allowed ones too.
		private bool LockedUp(bool denied)
		{
			lock (_state)
			{
				_lockedUp |= denied;
				return _lockedUp;
			}
		}

		// The first two calls are the pair: each notes whether its own write is allowed or denied, the first waits until the second has arrived, and then both answer with the verdict of the pair. The verdict of the fault that
		// lets a denied write ride is an allowance when either write is allowed; the verdict of the fault that refuses an allowed write is a refusal when either write is denied. A call takes its place in the pair and notes its
		// own write in one critical section, so the second call can only open the pair after the first has noted its write, and both read the verdict after both have noted theirs: the wrong answer goes to the same write in
		// every order of arrival, whatever the scheduler does. The calls after the pair wait for no one.
		private async ValueTask<CommandPolicyDecision> RideAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			bool denied = request.Writes.Any(Denies);
			int number;
			lock (_state)
			{
				number = ++_calls;
				if (number <= 2)
				{
					_anyAllowed |= !denied;
					_anyDenied |= denied;
				}
			}

			if (number > 2)
			{
				return denied ? Refusal() : CommandPolicyDecision.Allow();
			}

			if (number == 1)
			{
				await _pair.Task.WaitAsync(cancellationToken);
			}
			else
			{
				_pair.SetResult();
			}

			bool allowed;
			lock (_state)
			{
				allowed = fault == Fault.LetsADeniedWriteRideOnAnAllowedOne ? _anyAllowed : !_anyDenied;
			}

			return allowed ? CommandPolicyDecision.Allow() : Refusal();
		}
	}

	/// <summary>
	/// A gate that keeps state, as a rate limit or a budget does: it refuses what the deny list refuses, allows as many of the other writes as its budget holds, and refuses every write after that, so the answer to a write depends
	/// on the writes that were asked before it.
	/// </summary>
	/// <param name="budget">The number of writes that the gate allows.</param>
	private sealed class BudgetGate(int budget) : ISessionWriteGate
	{
		private readonly Lock _state = new();

		private int _allowed;

		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(request);

			bool allowed = false;
			if (!request.Writes.Any(static write => SessionWriteGateContractHarness.IsOnTheDenyList(write.Text)))
			{
				lock (_state)
				{
					allowed = _allowed < budget;
					_allowed += allowed ? 1 : 0;
				}
			}

			return ValueTask.FromResult(allowed ? CommandPolicyDecision.Allow() : CommandPolicyDecision.Deny(SessionWriteGateContractHarness.DENIED_CODE));
		}
	}
}
