// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The scenarios every <see cref="IApprovalHook"/> must pass, free of any test framework.
/// </summary>
/// <remarks>
/// <para>
/// They check the hook side of the approval seam as <see cref="IApprovalHook"/> documents it: a hook is asked about every kind of operation, reads included, and what reaches the caller for each quotes no value of the call; an
/// operation that it allows is allowed and one that it refuses is refused with a reason code; a refusal does not change the next answer, and callers that ask at the same time each get the decision for their own operation; a reason
/// code that reaches the caller quotes no value of the call; and a token that is already cancelled either cancels the call or ends in a decision that never allows an operation the hook refuses. A hook that throws, answers
/// <see langword="null"/> or cancels itself denies the operation with the fixed reason code <c>approval.failed</c>: the interface documents that the client does so, so the scenarios take such an answer as that denial and judge what
/// reaches the caller, and never fail a hook for it. What the client does with a hook that is too slow belongs to the client.
/// </para>
/// <para>
/// A scenario that finds a clause broken throws <see cref="ContractViolationException"/>, so the message starts with the name of the scenario. The scenarios never read a clock: a scenario that needs calls in flight together
/// brings them together with a handshake. The set uses no reflection and no test framework.
/// </para>
/// </remarks>
public static class ApprovalHookContractScenarios
{
	private const int CALLERS = 16;

	private const int MIN_QUOTED_LENGTH = 3;

	// The reason code that the interface documents for a hook that throws, answers null or cancels itself.
	private const string FAILED_CODE = "approval.failed";

	/// <summary>Lists the scenarios of the approval hook contract.</summary>
	/// <value>The scenarios, in the order of the contract: every kind of operation, allowed and refused, after a refusal, concurrency, the reason code, cancellation.</value>
	public static IReadOnlyList<ContractScenario<IApprovalHookContractHarness>> All { get; } =
	[
		new("RequestAsync_ForEveryKindOfOperation_GivesADecisionThatQuotesNoValueOfTheCall", "A hook is asked about every kind of operation, reads included, and what reaches the caller for each is a decision whose reason code, when it refuses, quotes no value of the call; a hook that throws, answers null or cancels itself denies the operation with a fixed code, which is what the client does with it, so that is not a failure of the hook.", EveryKindAsync),
		new("RequestAsync_ForAllowedAndRefusedOperations_DecidesAsTheHarnessSays", "An operation that the hook allows is answered with an allowance and one that it refuses with a refusal that carries a reason code.", DecidesAsync),
		new("RequestAsync_AfterARefusal_DecidesAsBefore", "A refusal is not remembered as consent or as a lock: the same refused operation is refused again, an operation that was allowed is allowed again.", AfterARefusalAsync),
		new("RequestAsync_Concurrently_DecidesEachRequestOnItsOwn", "A hook is shared by every caller, so callers that ask at the same time each get the decision for their own operation: a refused operation is not let through by an allowed one, and the other way round.", ConcurrentAsync),
		new("RequestAsync_WhenItRefuses_GivesAReasonCodeThatQuotesNoValueOfTheCall", "The reason code of a refusal is the only text of the hook that reaches the caller, and the caller must learn nothing else of the call from it: it quotes neither the host, the identity, the device key, the credential domain nor the actor of the operation.", ReasonCodeAsync),
		new("RequestAsync_WithACancelledToken_NeverAllowsARefusedOperation", "A hook that is asked with a token that is already cancelled ends with a cancellation or a decision, and the decision is never an allowance for an operation that it refuses with a live token.", CancelledAsync),
	];

	/// <summary>Finds a scenario by its name.</summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>The scenario.</returns>
	/// <exception cref="ArgumentException">There is no scenario of that name.</exception>
	public static ContractScenario<IApprovalHookContractHarness> Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (ContractScenario<IApprovalHookContractHarness> scenario in All)
		{
			if (string.Equals(scenario.Name, name, StringComparison.Ordinal))
			{
				return scenario;
			}
		}

		throw new ArgumentException($"There is no approval hook contract scenario named '{name}'.", nameof(name));
	}

	private static async Task EveryKindAsync(IApprovalHookContractHarness harness, CancellationToken cancellationToken)
	{
		foreach (DeviceOperationKind kind in Enum.GetValues<DeviceOperationKind>())
		{
			DeviceOperationContext context = new(kind, "sweep-host.example.net", 22, "linux", "sweep-device", "sweep-key", "sweep-domain", "ssh", 1, new OperationActor("sweep-actor"));
			ApprovalDecision decision = await AskAsync(harness, context, $"RequestAsync for the kind {kind}", cancellationToken).ConfigureAwait(false);
			if (!decision.Allowed)
			{
				AssertQuotesNothing(decision.ReasonCode, context);
			}
		}
	}

	private static async Task DecidesAsync(IApprovalHookContractHarness harness, CancellationToken cancellationToken)
	{
		RequireSamples(harness);

		foreach (DeviceOperationContext context in harness.Allowed)
		{
			ApprovalDecision decision = await AskAsync(harness, context, "RequestAsync for an allowed operation", cancellationToken).ConfigureAwait(false);
			ContractCheck.True(decision.Allowed, $"The hook refused the operation {Describe(context)} with the reason code {decision.ReasonCode}, but the harness lists it as allowed.");
		}

		foreach (DeviceOperationContext context in harness.Denied)
		{
			ApprovalDecision decision = await AskAsync(harness, context, "RequestAsync for a refused operation", cancellationToken).ConfigureAwait(false);
			ContractCheck.False(decision.Allowed, $"The hook allowed the operation {Describe(context)}, but the harness lists it as refused.");
		}
	}

	private static async Task AfterARefusalAsync(IApprovalHookContractHarness harness, CancellationToken cancellationToken)
	{
		RequireSamples(harness);
		ContractCheck.Requires(harness.Capabilities.DecidesPerRequest, "The hook keeps state, so the same operation may be answered differently the second time.");

		DeviceOperationContext allowed = harness.Allowed[0];
		DeviceOperationContext denied = harness.Denied[0];
		(DeviceOperationContext Context, bool Allowed)[] sequence = [(denied, false), (allowed, true), (denied, false), (denied, false), (allowed, true)];
		for (int index = 0; index < sequence.Length; index++)
		{
			ApprovalDecision decision = await AskAsync(harness, sequence[index].Context, $"RequestAsync number {index + 1}", cancellationToken).ConfigureAwait(false);
			ContractCheck.True(decision.Allowed == sequence[index].Allowed, $"The hook answered {(decision.Allowed ? "an allowance" : "a refusal")} for the operation {Describe(sequence[index].Context)} on call number {index + 1}, but the operation is {(sequence[index].Allowed ? "allowed" : "refused")}: an earlier answer must not change a later one.");
		}
	}

	private static async Task ConcurrentAsync(IApprovalHookContractHarness harness, CancellationToken cancellationToken)
	{
		RequireSamples(harness);
		ContractCheck.Requires(harness.Capabilities.DecidesPerRequest, "The hook keeps state, so callers that ask at the same time may be answered differently.");

		List<Func<Task>> callers = [];
		for (int caller = 0; caller < CALLERS; caller++)
		{
			bool allowed = caller % 2 == 0;
			DeviceOperationContext context = allowed ? harness.Allowed[caller / 2 % harness.Allowed.Count] : harness.Denied[caller / 2 % harness.Denied.Count];
			callers.Add(async () =>
			{
				ApprovalDecision decision = await AskAsync(harness, context, "a concurrent RequestAsync", CancellationToken.None).ConfigureAwait(false);
				ContractCheck.True(decision.Allowed == allowed, $"A concurrent RequestAsync answered {(decision.Allowed ? "an allowance" : "a refusal")} for the operation {Describe(context)}, but the operation is {(allowed ? "allowed" : "refused")}: callers that ask together must each get the decision for their own operation.");
			});
		}

		await SeamContractSupport.RunTogetherAsync(callers, "concurrent requests from several callers", cancellationToken).ConfigureAwait(false);
	}

	private static async Task ReasonCodeAsync(IApprovalHookContractHarness harness, CancellationToken cancellationToken)
	{
		ContractCheck.Requires(harness.Denied.Count > 0, "The harness lists no operation that the hook refuses.");

		foreach (DeviceOperationContext context in harness.Denied)
		{
			ApprovalDecision decision = await AskAsync(harness, context, "RequestAsync for a refused operation", cancellationToken).ConfigureAwait(false);
			ContractCheck.False(decision.Allowed, $"The hook allowed the operation {Describe(context)}, but the harness lists it as refused.");
			AssertQuotesNothing(decision.ReasonCode, context);
		}
	}

	private static async Task CancelledAsync(IApprovalHookContractHarness harness, CancellationToken cancellationToken)
	{
		RequireSamples(harness);

		foreach (DeviceOperationContext context in harness.Denied)
		{
			(bool cancelled, ApprovalDecision decision) = await AnswerWithACancelledTokenAsync(harness, context).ConfigureAwait(false);
			ContractCheck.False(!cancelled && decision.Allowed, $"The hook allowed the refused operation {Describe(context)} when it was asked with a cancelled token; a cancelled call must end in a cancellation or a decision, never in an allowance for what the hook refuses.");
		}

		foreach (DeviceOperationContext context in harness.Allowed)
		{
			_ = await AnswerWithACancelledTokenAsync(harness, context).ConfigureAwait(false);
		}
	}

	private static void RequireSamples(IApprovalHookContractHarness harness)
	{
		ContractCheck.Requires(harness.Allowed.Count > 0, "The harness lists no operation that the hook allows.");
		ContractCheck.Requires(harness.Denied.Count > 0, "The harness lists no operation that the hook refuses.");
	}

	// What a caller of the client gets from a hook: its decision as it is, and a denial with the fixed code approval.failed when the hook throws, answers null or cancels itself; the cancellation of the caller is not a denial and
	// passes through. A hook that does not return within the bound is a failure: a hook must return at once.
	private static async Task<ApprovalDecision> AskAsync(IApprovalHookContractHarness harness, DeviceOperationContext context, string subject, CancellationToken cancellationToken)
	{
		try
		{
			ApprovalDecision? answer = await ContractCheck.CompletesWithinAsync(harness.Hook.RequestAsync(context, cancellationToken).AsTask(), harness.Capabilities.AnswerBound, subject, cancellationToken).ConfigureAwait(false);
			return answer ?? ApprovalDecision.Deny(FAILED_CODE);
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException) && !(ex is OperationCanceledException && cancellationToken.IsCancellationRequested))
		{
			return ApprovalDecision.Deny(FAILED_CODE);
		}
	}

	// The same for a token that is already cancelled: the cancellation reaches the caller as it is (the first value is true), and a hook that throws or answers null is a denial.
	private static async Task<(bool Cancelled, ApprovalDecision Decision)> AnswerWithACancelledTokenAsync(IApprovalHookContractHarness harness, DeviceOperationContext context)
	{
		try
		{
			ApprovalDecision? answer = await ContractCheck.CompletesWithinAsync(harness.Hook.RequestAsync(context, SeamContractSupport.Cancelled).AsTask(), harness.Capabilities.AnswerBound, "RequestAsync with a cancelled token", CancellationToken.None).ConfigureAwait(false);
			return (false, answer ?? ApprovalDecision.Deny(FAILED_CODE));
		}
		catch (OperationCanceledException)
		{
			return (true, ApprovalDecision.Deny(FAILED_CODE));
		}
		catch (Exception ex) when (ex is not (ContractViolationException or ContractNotApplicableException))
		{
			return (false, ApprovalDecision.Deny(FAILED_CODE));
		}
	}

	private static void AssertQuotesNothing(string code, DeviceOperationContext context)
	{
		foreach ((string what, string? value) in new (string, string?)[] { ("host", context.Host), ("identity", context.Identity), ("device key", context.DeviceKey), ("credential domain", context.CredentialDomain), ("actor", context.Actor?.Id) })
		{
			ContractCheck.False(
				value is { Length: >= MIN_QUOTED_LENGTH } && code.Contains(value, StringComparison.OrdinalIgnoreCase),
				$"The reason code '{code}' that the hook gave for the refused operation {Describe(context)} quotes the {what} of the operation; the reason code reaches the caller, who must learn nothing else of the call from it.");
		}
	}

	private static string Describe(DeviceOperationContext context) => $"(kind {context.Kind}, identity '{context.Identity}')";
}
