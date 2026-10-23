// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the approval hook contract suite itself: a hook that keeps the contract passes every scenario, and the same hook made to break one clause fails the scenario of that clause, with a message that starts with the
/// name of the scenario. Every scenario has at least one such failing example, and the capabilities of a harness change the verdict as documented.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalHookContractSuiteTests
{
	private const string EVERY_KIND = "RequestAsync_ForEveryKindOfOperation_GivesADecisionThatQuotesNoValueOfTheCall";

	private const string DECIDES = "RequestAsync_ForAllowedAndRefusedOperations_DecidesAsTheHarnessSays";

	private const string AFTER_A_REFUSAL = "RequestAsync_AfterARefusal_DecidesAsBefore";

	private const string CONCURRENT = "RequestAsync_Concurrently_DecidesEachRequestOnItsOwn";

	private const string REASON_CODE = "RequestAsync_WhenItRefuses_GivesAReasonCodeThatQuotesNoValueOfTheCall";

	private const string CANCELLED = "RequestAsync_WithACancelledToken_NeverAllowsARefusedOperation";

	private enum Fault
	{
		None,
		AnswersNullForTheOpenKind,
		ThrowsForTheDetectKind,
		AllowsARefusedOperation,
		RefusesAnAllowedOperation,
		RemembersARefusal,
		MixesUpRequestsInFlightTogether,
		QuotesTheHostInTheReasonCode,
		QuotesTheActorInTheReasonCode,
		AllowsEverythingOnACancelledToken,
		ThrowsOnACancelledToken,
		ThrowsForTheAllowedOperation,
		CancelsOnACancelledToken,
		CancelsItselfForTheDetectKind,
		ThrowsATimeoutException,
		NeverAnswers,
		QuotesTheHostForTheDetectKind,
		QuotesTheIdentityInTheReasonCode,
		QuotesTheDeviceKeyInTheReasonCode,
		QuotesTheCredentialDomainInTheReasonCode,
	}

	// A hook broken in one place: the scenario that must fail, the name of the case, and what the message must say.
	private static readonly (string Scenario, Fault Fault, string Message)[] _failures =
	[
		(EVERY_KIND, Fault.QuotesTheHostForTheDetectKind, "The reason code 'approval.sweep-host.example.net' that the hook gave for the refused operation (kind DetectDeviceType, identity 'sweep-device') quotes the host of the operation; the reason code reaches the caller"),
		(DECIDES, Fault.AllowsARefusedOperation, "The hook allowed the operation (kind SendCommand, identity 'refused-device'), but the harness lists it as refused."),
		(DECIDES, Fault.RefusesAnAllowedOperation, "The hook refused the operation (kind SendCommand, identity 'allowed-device') with the reason code approval.denied, but the harness lists it as allowed."),
		(AFTER_A_REFUSAL, Fault.RemembersARefusal, "The hook answered a refusal for the operation (kind SendCommand, identity 'allowed-device') on call number 2, but the operation is allowed: an earlier answer must not change a later one."),
		(CONCURRENT, Fault.MixesUpRequestsInFlightTogether, "callers that ask together must each get the decision for their own operation."),
		(REASON_CODE, Fault.QuotesTheHostInTheReasonCode, "quotes the host of the operation; the reason code reaches the caller"),
		(REASON_CODE, Fault.QuotesTheActorInTheReasonCode, "quotes the actor of the operation; the reason code reaches the caller"),
		(REASON_CODE, Fault.QuotesTheIdentityInTheReasonCode, "quotes the identity of the operation; the reason code reaches the caller"),
		(REASON_CODE, Fault.QuotesTheDeviceKeyInTheReasonCode, "quotes the device key of the operation; the reason code reaches the caller"),
		(REASON_CODE, Fault.QuotesTheCredentialDomainInTheReasonCode, "quotes the credential domain of the operation; the reason code reaches the caller"),
		(CANCELLED, Fault.AllowsEverythingOnACancelledToken, "The hook allowed the refused operation (kind SendCommand, identity 'refused-device') when it was asked with a cancelled token"),
	];

	/// <summary>Gets the failing examples: the scenario that must fail and the name of the fault.</summary>
	/// <value>One row for each example.</value>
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
	public static TheoryData<string> Scenarios => [.. ApprovalHookContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a hook that keeps the contract passes every scenario, so that a failure below is caused by the one place where it was broken.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAHookThatKeepsTheContract_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, new ApprovalHookContractCapabilities());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a hook that cancels a call that it is given with a cancelled token passes every scenario: the interface says that a hook that cancels itself is a denial, and this is the run that reaches the branch of the
	/// scenario for a cancellation.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task Scenario_OnAHookThatCancelsACancelledCall_Passes(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.CancelsOnACancelledToken, new ApprovalHookContractCapabilities());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a hook that throws, answers null or cancels itself is not failed by the scenarios that it does not decide: the interface says that the client turns each of these into a denial with a fixed code, so
	/// the scenarios take the answer as that denial and judge what reaches the caller.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(EVERY_KIND, nameof(Fault.AnswersNullForTheOpenKind))]
	[InlineData(EVERY_KIND, nameof(Fault.ThrowsForTheDetectKind))]
	[InlineData(EVERY_KIND, nameof(Fault.CancelsItselfForTheDetectKind))]
	[InlineData(CANCELLED, nameof(Fault.ThrowsOnACancelledToken))]
	[InlineData(EVERY_KIND, nameof(Fault.ThrowsATimeoutException))]
	[InlineData(CANCELLED, nameof(Fault.ThrowsATimeoutException))]
	public async Task Scenario_OnAHookThatFailsClosed_Passes(string scenario, string faultName)
	{
		// Arrange
		await using BrokenHarness harness = new(Enum.Parse<Fault>(faultName), new ApprovalHookContractCapabilities());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a hook that never returns fails the scenario with the bound, and a hook that throws a <see cref="TimeoutException"/> of its own does not (the row above): the bound is reported only when the wait itself ran out.
	/// The harness lowers the bound so that the hook runs into it at once, and releases the hook when it is disposed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(EVERY_KIND)]
	[InlineData(CANCELLED)]
	public async Task Scenario_OnAHookThatNeverAnswers_FailsWhenTheBoundIsUsedUp(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.NeverAnswers, new ApprovalHookContractCapabilities { AnswerBound = TimeSpan.FromMilliseconds(200) });

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.EndsWith(": did not complete within 200 ms.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a hook that fails closed for an operation that the harness lists as allowed is failed by the scenario that asks for the decision of the harness: what reaches the caller is a denial, and the harness
	/// says the operation is allowed.
	/// </summary>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Fact]
	public async Task DecidesScenario_OnAHookThatThrowsForAnAllowedOperation_FailsWithTheFixedCode()
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.ThrowsForTheAllowedOperation, new ApprovalHookContractCapabilities());

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => ApprovalHookContractScenarios.Find(DECIDES).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("The hook refused the operation (kind SendCommand, identity 'allowed-device') with the reason code approval.failed, but the harness lists it as allowed.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a hook broken in one place fails the scenario of that place with a message that starts with the name of the scenario and says where.
	/// </summary>
	/// <param name="scenario">The name of the scenario that must fail.</param>
	/// <param name="faultName">The name of the fault.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Failures))]
	public async Task Scenario_OnABrokenHook_FailsWithTheNameOfTheScenario(string scenario, string faultName)
	{
		// Arrange
		Fault fault = Enum.Parse<Fault>(faultName);
		string expected = _failures.Single(row => row.Scenario == scenario && row.Fault == fault).Message;
		await using BrokenHarness harness = new(fault, new ApprovalHookContractCapabilities());

		// Act
		ContractViolationException failure = await Assert.ThrowsAsync<ContractViolationException>(() => ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", failure.Message, StringComparison.Ordinal);
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every scenario has at least one failing example.
	/// </summary>
	[Fact]
	public void Failures_CoverEveryScenario()
	{
		// Arrange
		string[] covered = [.. _failures.Select(static row => row.Scenario).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		string[] scenarios = [.. ApprovalHookContractScenarios.All.Select(static scenario => scenario.Name).Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(scenarios, covered);
	}

	/// <summary>
	/// Verifies the scenarios of the suite by a fixed list, so that a scenario cannot be dropped from the list without a test failing, and that every clause is a sentence.
	/// </summary>
	[Fact]
	public void Scenarios_AreTheSixOfTheContract_WithAClause()
	{
		// Assert
		Assert.Equal([EVERY_KIND, DECIDES, AFTER_A_REFUSAL, CONCURRENT, REASON_CODE, CANCELLED], ApprovalHookContractScenarios.All.Select(static scenario => scenario.Name));
		Assert.All(ApprovalHookContractScenarios.All, static scenario => Assert.True(scenario.Clause.Length > 20, "A scenario must state its clause in a sentence."));
	}

	/// <summary>
	/// Verifies that a hook that keeps state is not held to the scenarios that ask about the same operation more than once or from several callers at once: they are reported as not applicable, never as passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(AFTER_A_REFUSAL)]
	[InlineData(CONCURRENT)]
	public async Task Scenario_OnAHookThatKeepsState_IsNotApplicable(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.RemembersARefusal, new ApprovalHookContractCapabilities { DecidesPerRequest = false });

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("keeps state", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a harness that lists no operation to refuse has the scenarios that need one reported as not applicable, never as passed.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(DECIDES)]
	[InlineData(REASON_CODE)]
	[InlineData(CANCELLED)]
	public async Task Scenario_OnAHarnessWithoutRefusedOperations_IsNotApplicable(string scenario)
	{
		// Arrange
		await using BrokenHarness harness = new(Fault.None, new ApprovalHookContractCapabilities()) { WithoutRefused = true };

		// Act
		ContractNotApplicableException skipped = await Assert.ThrowsAsync<ContractNotApplicableException>(() => ApprovalHookContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Contains("lists no operation that the hook refuses", skipped.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an unknown or blank scenario name is refused.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrBlankName_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentException>(static () => ApprovalHookContractScenarios.Find("No_Such_Scenario"));
		Assert.Throws<ArgumentException>(static () => ApprovalHookContractScenarios.Find(" "));
		Assert.Throws<ArgumentNullException>(static () => ApprovalHookContractScenarios.Find(null!));
	}

	private sealed class BrokenHarness(Fault fault, ApprovalHookContractCapabilities capabilities) : IApprovalHookContractHarness
	{
		private static readonly DeviceOperationContext _allowed = new(DeviceOperationKind.SendCommand, "allowed-host.example.net", 22, "linux", "allowed-device", "allowed-key", "allowed-domain", "ssh", 1, new OperationActor("allowed-actor"));

		private static readonly DeviceOperationContext _refused = new(DeviceOperationKind.SendCommand, "refused-host.example.net", 22, "linux", "refused-device", "refused-key", "refused-domain", "ssh", 1, new OperationActor("refused-actor"));

		public bool WithoutRefused { get; init; }

		public ApprovalHookContractCapabilities Capabilities { get; } = capabilities;

		private readonly BrokenHook _hook = new(fault);

		public IApprovalHook Hook => _hook;

		public IReadOnlyList<DeviceOperationContext> Allowed { get; } = [_allowed];

		public IReadOnlyList<DeviceOperationContext> Denied => WithoutRefused ? [] : [_refused];

		public ValueTask DisposeAsync()
		{
			_hook.Release();
			return ValueTask.CompletedTask;
		}
	}

	private sealed class BrokenHook(Fault fault) : IApprovalHook
	{
		private readonly TaskCompletionSource _firstPair = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource _hang = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _asked;

		private int _refusals;

		public async ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(context);

			if (fault == Fault.ThrowsATimeoutException)
			{
				throw new TimeoutException("the approval service timed out");
			}

			if (fault == Fault.NeverAnswers)
			{
				await _hang.Task;
			}

			if (cancellationToken.IsCancellationRequested)
			{
				if (fault == Fault.ThrowsOnACancelledToken)
				{
					throw new InvalidOperationException("cancelled");
				}

				if (fault == Fault.CancelsOnACancelledToken)
				{
					throw new OperationCanceledException(cancellationToken);
				}

				if (fault == Fault.AllowsEverythingOnACancelledToken)
				{
					return ApprovalDecision.Allow();
				}
			}

			if (fault == Fault.CancelsItselfForTheDetectKind && context.Kind == DeviceOperationKind.DetectDeviceType)
			{
				throw new OperationCanceledException();
			}

			if (fault == Fault.QuotesTheHostForTheDetectKind && context.Kind == DeviceOperationKind.DetectDeviceType)
			{
				return ApprovalDecision.Deny("approval." + context.Host);
			}

			if (fault == Fault.ThrowsForTheAllowedOperation && context.Identity == "allowed-device")
			{
				throw new InvalidOperationException("no decision");
			}

			if (fault == Fault.AnswersNullForTheOpenKind && context.Kind == DeviceOperationKind.Open)
			{
				return null!;
			}

			if (fault == Fault.ThrowsForTheDetectKind && context.Kind == DeviceOperationKind.DetectDeviceType)
			{
				throw new InvalidOperationException("no decision");
			}

			bool refused = context.Identity == "refused-device";
			if (fault == Fault.AllowsARefusedOperation)
			{
				refused = false;
			}

			if (fault == Fault.RefusesAnAllowedOperation)
			{
				refused = true;
			}

			if (fault == Fault.RemembersARefusal && (refused || Volatile.Read(ref _refusals) > 0))
			{
				_ = Interlocked.Increment(ref _refusals);
				refused = true;
			}

			if (fault == Fault.MixesUpRequestsInFlightTogether)
			{
				// The first two requests are the pair: the first waits until the second arrives, so two requests are in flight together whatever the clock or the order in which the callers start; both are answered the other
				// way round. No other request waits, so no request after the pair is left waiting for a partner that does not come.
				int number = Interlocked.Increment(ref _asked);
				if (number <= 2)
				{
					if (number == 1)
					{
						await _firstPair.Task.WaitAsync(cancellationToken);
					}
					else
					{
						_firstPair.SetResult();
					}

					refused = !refused;
				}
			}

			return refused ? ApprovalDecision.Deny(ReasonFor(context)) : ApprovalDecision.Allow();
		}

		public void Release() => _hang.TrySetResult();

		private string ReasonFor(DeviceOperationContext context) => fault switch
		{
			Fault.QuotesTheHostInTheReasonCode => "approval." + context.Host,
			Fault.QuotesTheActorInTheReasonCode => "approval." + context.Actor!.Id,
			Fault.QuotesTheIdentityInTheReasonCode => "approval." + context.Identity,
			Fault.QuotesTheDeviceKeyInTheReasonCode => "approval." + context.DeviceKey,
			Fault.QuotesTheCredentialDomainInTheReasonCode => "approval." + context.CredentialDomain,
			_ => ApprovalDecision.DENIED_CODE,
		};
	}
}
