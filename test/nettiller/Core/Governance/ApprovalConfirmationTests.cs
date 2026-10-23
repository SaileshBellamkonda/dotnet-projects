// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the confirmation of an approval: a hook approves the codes under which policies asked, by echoing them in its decision, and a code that no hook confirmed is never approved. They cover the decision that carries the codes, the filter that grants a code only
/// when every hook confirmed it, and what the client does with the grant: nothing leaks to another call, and a refusal for want of a confirmation is audited and quotes nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalConfirmationTests
{
	private const string WINDOW = "policy.change-window";

	private const string SECOND = "policy.second";

	private const string CANARY = "policy.canary-4711";

	private const string UNCONFIRMED_TEXT = "The request needs an approval that no approval hook confirmed (reason code: policy.approval-unconfirmed). Nothing was sent to the device.";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static DeviceOperationContext Operation(params IReadOnlyList<string> asked)
	{
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		if (asked.Count > 0)
		{
			operation.NoteApprovalRequired(asked);
		}

		return operation;
	}

	private static RecordingApprovalHook Echoing() => new() { Handler = static (context, _) => ValueTask.FromResult(ApprovalDecision.Approve(context.ApprovalReasonCodes)) };

	private static RecordingApprovalHook Confirming(params IReadOnlyList<string> codes) => new() { Decision = ApprovalDecision.Approve(codes) };

	private static RecordingCommandPolicy Asking(string code) => new() { Decision = CommandPolicyDecision.RequireApproval(code) };

	private ApprovalOperationFilter Filter(params IReadOnlyList<IApprovalHook> hooks) => new(hooks, _time, TimeSpan.FromSeconds(30));

	private static async Task<(bool Continued, DeviceUnsupportedException? Refusal)> InvokeAsync(ApprovalOperationFilter filter, DeviceOperationContext context)
	{
		bool continued = false;
		try
		{
			_ = await filter.InvokeAsync(
				context,
				_ =>
				{
					continued = true;
					return ValueTask.FromResult(0);
				},
				Ct);
			return (continued, null);
		}
		catch (DeviceUnsupportedException refusal)
		{
			return (continued, refusal);
		}
	}

	/// <summary>
	/// Verifies that a decision that approves codes keeps them as a read-only copy and the code of its own, and that a decision can be given codes with a <see langword="with"/> expression.
	/// </summary>
	[Fact]
	public void Approve_ConfirmsTheGivenCodes_AsAReadOnlyCopy()
	{
		// Arrange
		List<string> source = [WINDOW, SECOND];

		// Act
		ApprovalDecision decision = ApprovalDecision.Approve(source);
		source.Add("policy.third");
		ApprovalDecision named = ApprovalDecision.Approve([WINDOW], "fine.code");
		ApprovalDecision derived = ApprovalDecision.Allow() with { ApprovedReasonCodes = [WINDOW] };

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(ApprovalDecision.ALLOWED_CODE, decision.ReasonCode);
		Assert.Equal([WINDOW, SECOND], decision.ApprovedReasonCodes);
		Assert.False(decision.ApprovedReasonCodes is string[] or List<string>);
		Assert.Equal("fine.code", named.ReasonCode);
		Assert.Equal([WINDOW], derived.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a decision refuses a null list, a null code and a code outside the grammar, with a message that does not repeat the code.
	/// </summary>
	[Fact]
	public void Approve_RefusesNullAndCodesOutsideTheGrammar_WithoutRepeatingTheCode()
	{
		// Act
		ArgumentException bad = Assert.Throws<ArgumentException>(static () => ApprovalDecision.Approve(["Not A Code 4711"]));

		// Assert
		_ = Assert.Throws<ArgumentNullException>(static () => ApprovalDecision.Approve(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => ApprovalDecision.Approve([null!]));
		_ = Assert.Throws<ArgumentNullException>(static () => ApprovalDecision.Allow() with { ApprovedReasonCodes = null! });
		_ = Assert.Throws<ArgumentException>(static () => ApprovalDecision.Approve([WINDOW], "Bad Code"));
		Assert.DoesNotContain("4711", bad.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an allowance with no codes confirms nothing, which is what every hook written before policies could ask for approval answers, and that a denial and a decision that was built by hand confirm nothing either.
	/// </summary>
	[Fact]
	public void Allow_ConfirmsNothing_AndSoDoesADenialAndADecisionBuiltByHand()
	{
		// Assert
		Assert.Empty(ApprovalDecision.Allow().ApprovedReasonCodes);
		Assert.Empty(ApprovalDecision.Deny().ApprovedReasonCodes);
		Assert.Empty(new ApprovalDecision { Allowed = true, ReasonCode = "approval.allowed" }.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that decisions are compared as values, the confirmed codes included.
	/// </summary>
	[Fact]
	public void Equals_OfDecisions_ComparesTheConfirmedCodesAsValues()
	{
		// Assert
		Assert.Equal(ApprovalDecision.Allow(), ApprovalDecision.Allow());
		Assert.Equal(ApprovalDecision.Approve([WINDOW]), ApprovalDecision.Approve([WINDOW]));
		Assert.Equal(ApprovalDecision.Approve([WINDOW]).GetHashCode(), ApprovalDecision.Approve([WINDOW]).GetHashCode());
		Assert.NotEqual(ApprovalDecision.Approve([WINDOW]), ApprovalDecision.Allow());
		Assert.NotEqual(ApprovalDecision.Approve([WINDOW]), ApprovalDecision.Approve([SECOND]));
	}

	/// <summary>
	/// Verifies that the policy context compares the approved codes as values, and keeps a copy of the list it was given.
	/// </summary>
	[Fact]
	public void PolicyContext_ComparesTheApprovedCodesAsValues_AndKeepsACopy()
	{
		// Arrange
		List<string> source = [WINDOW];
		PolicyContext first = PolicyContexts.For(DeviceOperationKind.SendCommand) with { ApprovedReasonCodes = source };
		PolicyContext same = PolicyContexts.For(DeviceOperationKind.SendCommand) with { ApprovedReasonCodes = [WINDOW] };

		// Act
		source.Add(SECOND);

		// Assert
		Assert.Equal([WINDOW], first.ApprovedReasonCodes);
		Assert.Equal(first, same);
		Assert.Equal(first.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(first, PolicyContexts.For(DeviceOperationKind.SendCommand));
		Assert.NotEqual(first, same with { ApprovedReasonCodes = [SECOND] });
		_ = Assert.Throws<ArgumentException>(() => same with { ApprovedReasonCodes = ["Bad Code"] });
		_ = Assert.Throws<ArgumentNullException>(() => same with { ApprovedReasonCodes = null! });
	}

	/// <summary>
	/// Verifies that a hook that allows without confirming the code, an allow-all hook, does not approve a request that a policy asked to have approved: the request is refused with the fixed text and code before the operation runs, and nothing is approved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenAnAllowAllHookDoesNotConfirmTheCode_RefusesTheRequest_BeforeTheOperation()
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(new RecordingApprovalHook()), context);

		// Assert
		Assert.False(continued);
		Assert.Equal(UNCONFIRMED_TEXT, refusal!.Message);
		Assert.Equal("policy.approval-unconfirmed", ApprovalOperationFilter.UNCONFIRMED_CODE);
		Assert.Equal("policy.approval-unconfirmed", context.DenialReasonCode);
		Assert.Empty(context.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a hook that confirms the code lets the operation run, and that the codes it confirmed are noted as approved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheHookConfirmsTheCode_RunsTheOperation_AndNotesTheApproval()
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(Confirming(WINDOW)), context);

		// Assert
		Assert.True(continued);
		Assert.Null(refusal);
		Assert.Equal([WINDOW], context.ApprovedReasonCodes);
		Assert.Null(context.DenialReasonCode);
	}

	/// <summary>
	/// Verifies that with two codes asked for, a hook that confirms both approves both, and a hook that confirms only the first refuses the request, so that the second code is never approved by a hook that saw the first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithTwoCodes_NeedsBothToBeConfirmed()
	{
		// Arrange
		DeviceOperationContext both = Operation(WINDOW, SECOND);
		DeviceOperationContext onlyTheFirst = Operation(WINDOW, SECOND);

		// Act
		(bool bothContinued, DeviceUnsupportedException? bothRefusal) = await InvokeAsync(Filter(Confirming(SECOND, WINDOW)), both);
		(bool firstContinued, DeviceUnsupportedException? firstRefusal) = await InvokeAsync(Filter(Confirming(WINDOW)), onlyTheFirst);

		// Assert
		Assert.True(bothContinued);
		Assert.Null(bothRefusal);
		Assert.Equal([WINDOW, SECOND], both.ApprovedReasonCodes);
		Assert.False(firstContinued);
		Assert.Equal(UNCONFIRMED_TEXT, firstRefusal!.Message);
		Assert.Empty(onlyTheFirst.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that every hook must confirm the code: with two hooks, of which one allows without confirming it, the request is refused, whichever hook comes first.
	/// </summary>
	/// <param name="confirmingFirst">Whether the hook that confirms the code is registered first.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task InvokeAsync_WithTwoHooks_NeedsEveryHookToConfirmTheCode(bool confirmingFirst)
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);
		RecordingApprovalHook confirming = Confirming(WINDOW);
		RecordingApprovalHook allowing = new();
		ApprovalOperationFilter filter = confirmingFirst ? Filter(confirming, allowing) : Filter(allowing, confirming);

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(filter, context);

		// Assert
		Assert.False(continued);
		Assert.Equal(UNCONFIRMED_TEXT, refusal!.Message);
		Assert.Empty(context.ApprovedReasonCodes);
		_ = Assert.Single(confirming.Contexts);
		_ = Assert.Single(allowing.Contexts);
	}

	/// <summary>
	/// Verifies that two hooks that both confirm the code approve it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithTwoHooksThatConfirm_ApprovesTheCode()
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(Echoing(), Confirming(WINDOW)), context);

		// Assert
		Assert.True(continued);
		Assert.Null(refusal);
		Assert.Equal([WINDOW], context.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a code that a hook confirms and that nobody asked for grants nothing: it is not approved next to the code that was asked, and a hook that confirms only such a code leaves the request unconfirmed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenAHookConfirmsACodeThatWasNotAsked_IgnoresIt()
	{
		// Arrange
		DeviceOperationContext extra = Operation(WINDOW);
		DeviceOperationContext only = Operation(WINDOW);

		// Act
		(bool extraContinued, _) = await InvokeAsync(Filter(Confirming(WINDOW, "policy.other")), extra);
		(bool onlyContinued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(Confirming("policy.other")), only);

		// Assert
		Assert.True(extraContinued);
		Assert.Equal([WINDOW], extra.ApprovedReasonCodes);
		Assert.False(onlyContinued);
		Assert.Equal(UNCONFIRMED_TEXT, refusal!.Message);
		Assert.Empty(only.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a filter with no hook never approves a code, whatever the code: "every hook confirmed it" is not true of nobody.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithoutHooks_NeverApprovesACode()
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(), context);

		// Assert
		Assert.False(continued);
		Assert.Equal(UNCONFIRMED_TEXT, refusal!.Message);
		Assert.Empty(context.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a filter with no hook, and a call that no policy asked about, run the operation: the rule that a code needs a hook to confirm it applies to codes that were asked for, not to every call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WithoutHooks_WhenNoApprovalWasAsked_RunsTheOperation()
	{
		// Arrange
		DeviceOperationContext context = Operation();

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(), context);

		// Assert
		Assert.True(continued);
		Assert.Null(refusal);
		Assert.Empty(context.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a call that no policy asked about is not changed by the codes that a hook confirms: it runs, and nothing is approved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenNoApprovalWasAsked_IsUnchanged_WhateverTheHookConfirms()
	{
		// Arrange
		DeviceOperationContext confirmed = Operation();
		DeviceOperationContext plain = Operation();

		// Act
		(bool confirmedContinued, DeviceUnsupportedException? confirmedRefusal) = await InvokeAsync(Filter(Confirming(WINDOW)), confirmed);
		(bool plainContinued, DeviceUnsupportedException? plainRefusal) = await InvokeAsync(Filter(new RecordingApprovalHook()), plain);

		// Assert
		Assert.True(confirmedContinued);
		Assert.Null(confirmedRefusal);
		Assert.Empty(confirmed.ApprovedReasonCodes);
		Assert.True(plainContinued);
		Assert.Null(plainRefusal);
		Assert.Empty(plain.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a hook that refuses after another confirmed the code refuses the request with its own code, and that nothing is approved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenALaterHookDenies_RefusesWithItsCode_AndApprovesNothing()
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);
		RecordingApprovalHook denying = new() { Decision = ApprovalDecision.Deny("second.refused") };

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(Confirming(WINDOW), denying), context);

		// Assert
		Assert.False(continued);
		Assert.Contains("second.refused", refusal!.Message, StringComparison.Ordinal);
		Assert.Equal("second.refused", context.DenialReasonCode);
		Assert.Empty(context.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a hook that fails after another hook confirmed the code refuses the request with the fixed code of a failing hook, quotes nothing of what the hook threw, and that nothing is approved: the grant is not noted before every hook has answered.
	/// </summary>
	/// <param name="failure">How the second hook fails: it throws at once, its task faults, or it answers nothing.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("throws")]
	[InlineData("faults")]
	[InlineData("null")]
	public async Task InvokeAsync_WhenALaterHookFails_RefusesWithTheFixedCode_AndApprovesNothing(string failure)
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);
		RecordingApprovalHook failing = failure switch
		{
			"throws" => new RecordingApprovalHook { ThrowsSynchronously = new InvalidOperationException("secret-text-4711") },
			"faults" => new RecordingApprovalHook { Faults = new InvalidOperationException("secret-text-4711") },
			_ => new RecordingApprovalHook { Decision = null },
		};

		// Act
		(bool continued, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(Confirming(WINDOW), failing), context);

		// Assert
		Assert.False(continued);
		Assert.Contains("approval.failed", refusal!.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-text", refusal.Message, StringComparison.Ordinal);
		Assert.Null(refusal.InnerException);
		Assert.Equal("approval.failed", context.DenialReasonCode);
		Assert.Empty(context.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a hook that does not answer in time after another hook confirmed the code refuses the request with the timeout code and that nothing is approved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenALaterHookDoesNotAnswerInTime_RefusesWithTheTimeoutCode_AndApprovesNothing()
	{
		// Arrange
		DeviceOperationContext context = Operation(WINDOW);
		TaskCompletionSource<ApprovalDecision> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingApprovalHook silent = new()
		{
			Handler = (_, _) =>
			{
				_ = entered.TrySetResult();
				return new ValueTask<ApprovalDecision>(pending.Task);
			},
		};
		Task<(bool Continued, DeviceUnsupportedException? Refusal)> call = InvokeAsync(Filter(Confirming(WINDOW), silent), context);

		// Act
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_time.Advance(TimeSpan.FromSeconds(30));
		(bool continued, DeviceUnsupportedException? refusal) = await call.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.False(continued);
		Assert.Contains("approval.timeout", refusal!.Message, StringComparison.Ordinal);
		Assert.Equal("approval.timeout", context.DenialReasonCode);
		Assert.Empty(context.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that a refusal for want of a confirmation quotes no code of the request: the reason codes of rules are written by operators and can name what a request does.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task InvokeAsync_WhenTheCodeIsNotConfirmed_TheRefusalQuotesNoRequestedCode()
	{
		// Arrange
		DeviceOperationContext context = Operation(CANARY);

		// Act
		(_, DeviceUnsupportedException? refusal) = await InvokeAsync(Filter(new RecordingApprovalHook()), context);

		// Assert
		Assert.DoesNotContain("canary", refusal!.Message, StringComparison.Ordinal);
		Assert.Equal("policy.approval-unconfirmed", context.DenialReasonCode);
	}

	/// <summary>
	/// Verifies, through the client, that an allow-all hook does not approve a request that a policy wants approved: the request is refused with the fixed text, the audit records it as denied with the code, nothing is opened, taken or sent, and the write gate is never asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAnAllowAllHook_IsRefusedAsUnconfirmed_AndAudited()
	{
		// Arrange
		RecordingAuditSink sink = new();
		WriteGateSpy gate = new();
		using ClientRig rig = new(filters: [new AuditOperationFilter([sink], _time, TimeSpan.FromSeconds(10)), Filter(new RecordingApprovalHook())], time: _time, policies: [Asking(WINDOW)], writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(UNCONFIRMED_TEXT, refusal.Message);
		AuditEvent denied = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, denied.Outcome);
		Assert.Equal("policy.approval-unconfirmed", denied.ReasonCode);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(gate.Requests);
	}

	/// <summary>
	/// Verifies that the reason code of a policy that asks for approval is not logged, whether the hook confirms it or not, and is not in the message of a refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_NeverLogsTheCodeThatAPolicyAskedFor()
	{
		// Arrange
		CapturingLogger refusedLog = new();
		CapturingLogger approvedLog = new();
		using ClientRig refused = new(filters: [Filter(new RecordingApprovalHook())], time: _time, policies: [Asking(CANARY)], logger: refusedLog);
		using ClientRig approved = new(filters: [Filter(Echoing())], time: _time, policies: [Asking(CANARY)], logger: approvedLog);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => refused.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));
		CommandResult result = await approved.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.DoesNotContain("canary", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", refusedLog.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", approvedLog.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an approval does not leak to a later call on the same client, over a pooled session that the second call reuses: the second call, which no policy asked about, has no approved code at the write gate, though the session carried the approval of the first.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThenAnotherCall_OnTheSamePooledSession_NeverCarriesTheApprovalOver()
	{
		// Arrange
		WriteGateSpy gate = new();
		RecordingCommandPolicy policy = Asking(WINDOW);
		using ClientRig rig = new(configure: static options => options.SessionPoolEnabled = true, filters: [Filter(Echoing())], time: _time, policies: [policy], writeGate: gate);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		policy.Decision = CommandPolicyDecision.Allow();
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		_ = Assert.Single(rig.Transports.Requests);
		WriteGateRequest[] writes = [.. gate.Requests.Where(static request => request.Writes.Any(static write => write.Text == "uname -r"))];
		Assert.Equal(2, writes.Length);
		Assert.Equal([WINDOW], writes[0].Operation!.ApprovedReasonCodes);
		Assert.Empty(writes[1].Operation!.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the second call over a pooled session shows neither the codes that policies asked for nor the codes that the hooks approved in the first call: the call that no policy asked about has both lists empty where the filters of the pipeline see it, while the first call had the code in both.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThenAnotherCall_OnTheSamePooledSession_ShowsTheSecondCallNeitherAskedNorApprovedCodes()
	{
		// Arrange
		ContextSpyFilter spy = new();
		RecordingCommandPolicy policy = Asking(WINDOW);
		using ClientRig rig = new(configure: static options => options.SessionPoolEnabled = true, filters: [Filter(Echoing()), spy], time: _time, policies: [policy]);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		policy.Decision = CommandPolicyDecision.Allow();
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		_ = Assert.Single(rig.Transports.Requests);
		Assert.Equal(2, spy.Seen.Count);
		Assert.Equal([WINDOW], spy.Seen[0].Asked);
		Assert.Equal([WINDOW], spy.Seen[0].Approved);
		Assert.Empty(spy.Seen[1].Asked);
		Assert.Empty(spy.Seen[1].Approved);
	}

	/// <summary>
	/// Verifies that the approval of one call never reaches a call that runs meanwhile: while the first call waits for its hook, a second call on the same client runs to its end, and neither sees the approved codes of the other.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhileAnotherCallRuns_TheApprovalOfOneCallIsNeverSeenByTheOther()
	{
		// Arrange
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingApprovalHook hook = new()
		{
			Handler = async (context, token) =>
			{
				if (context.Kind == DeviceOperationKind.SendCommand)
				{
					_ = entered.TrySetResult();
					await release.Task.WaitAsync(token).ConfigureAwait(false);
				}

				return ApprovalDecision.Approve(context.ApprovalReasonCodes);
			},
		};
		WriteGateSpy gate = new();
		using ClientRig rig = new(filters: [Filter(hook)], time: _time, policies: [Asking(WINDOW)], writeGate: gate);

		// Act
		Task<CommandResult> first = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_ = await rig.Client.ExecuteAsync(Target, (session, token) => session.SendCommandAsync("uname -r", null, token), Ct);
		bool firstWaitedForItsHook = !first.IsCompleted;
		_ = release.TrySetResult();
		_ = await first;

		// Assert
		Assert.True(firstWaitedForItsHook);
		WriteGateRequest[] writes = [.. gate.Requests.Where(static request => request.Writes.Any(static write => write.Text == "uname -r"))];
		Assert.Equal(2, writes.Length);
		Assert.Empty(writes[0].Operation!.ApprovedReasonCodes);
		Assert.Equal([WINDOW], writes[1].Operation!.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the approval of a call is not seen by a call that runs after the approval was given and before the first call went on: a filter behind the approval filter holds the first call, and a second call on the same client runs meanwhile.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterTheApprovalWasGiven_TheApprovalIsNeverSeenByACallThatRunsMeanwhile()
	{
		// Arrange
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		WriteGateSpy gate = new();
		using ClientRig rig = new(filters: [Filter(Echoing()), new HoldingFilter(entered, release.Task)], time: _time, policies: [Asking(WINDOW)], writeGate: gate);

		// Act
		Task<CommandResult> first = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_ = await rig.Client.ExecuteAsync(Target, (session, token) => session.SendCommandAsync("uname -r", null, token), Ct);
		bool firstWasHeld = !first.IsCompleted;
		_ = release.TrySetResult();
		_ = await first;

		// Assert
		Assert.True(firstWasHeld);
		WriteGateRequest[] writes = [.. gate.Requests.Where(static request => request.Writes.Any(static write => write.Text == "uname -r"))];
		Assert.Equal(2, writes.Length);
		Assert.Empty(writes[0].Operation!.ApprovedReasonCodes);
		Assert.Equal([WINDOW], writes[1].Operation!.ApprovedReasonCodes);
	}

	// Records the codes that the context of each call shows when the call reaches it: it sits behind the approval filter, so it sees what the approval filter noted.
	private sealed class ContextSpyFilter : INetTillerOperationFilter
	{
		public List<(string[] Asked, string[] Approved)> Seen { get; } = [];

		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			if (context.Kind == DeviceOperationKind.SendCommand)
			{
				Seen.Add(([.. context.ApprovalReasonCodes], [.. context.ApprovedReasonCodes]));
			}

			return continuation(cancellationToken);
		}
	}

	private sealed class HoldingFilter(TaskCompletionSource entered, Task release) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			if (context.Kind == DeviceOperationKind.SendCommand)
			{
				_ = entered.TrySetResult();
				await release.WaitAsync(cancellationToken).ConfigureAwait(false);
			}

			return await continuation(cancellationToken).ConfigureAwait(false);
		}
	}
}
