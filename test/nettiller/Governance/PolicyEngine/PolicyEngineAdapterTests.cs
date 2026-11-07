// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of the two faces of the engine, the command policy that judges the commands of a request at the preflight and the write gate that judges the exact text a session writes: how each turns the decision of the rules into the decision
/// of its seam, what the gate does with a request for approval, and what it does when the session has no context.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyEngineAdapterTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static WriteGateRequest Request(PolicyContext? operation, params IEnumerable<GatedWrite> writes) => new() { Writes = [.. writes], DeviceType = "cisco_ios", Operation = operation };

	private static GatedWrite Write(string text, WriteKind kind = WriteKind.Command) => new() { Kind = kind, Text = text };

	/// <summary>
	/// Verifies that the command policy answers an allowance for a request that no rule matches, a denial with the code of the rule for a request that a denying rule matches, and a request for approval, not allowed and with the flag, for a request that a rule sends for approval.
	/// </summary>
	[Fact]
	public void Policy_TurnsTheVerdictIntoTheDecisionOfTheSeam()
	{
		// Arrange
		PolicyEngineCommandPolicy policy = new(SetOf(Rule(PolicyEffect.Deny, "policy.no-reload", commands: ["^reload"]), Rule(PolicyEffect.RequireApproval, commands: ["^write "])));

		// Act
		CommandPolicyDecision allowed = policy.Evaluate(Context(), ["show clock"]);
		CommandPolicyDecision denied = policy.Evaluate(Context(), ["reload"]);
		CommandPolicyDecision approval = policy.Evaluate(Context(), ["write memory"]);

		// Assert
		Assert.Equal(CommandPolicyDecision.Allow(), allowed);
		Assert.Equal(CommandPolicyDecision.Deny("policy.no-reload"), denied);
		Assert.Equal(CommandPolicyDecision.RequireApproval(), approval);
		Assert.True(approval.RequiresApproval);
		Assert.False(denied.RequiresApproval);
	}

	/// <summary>
	/// Verifies that the command policy judges by the device type and the host of the context it is given, and by the actor in it.
	/// </summary>
	[Fact]
	public void Policy_JudgesByTheContextItIsGiven()
	{
		// Arrange
		PolicyEngineCommandPolicy policy = new(SetOf(Rule(PolicyEffect.Deny, roles: ["operator"], deviceTypes: ["cisco_ios"], sites: [@"\.lon1\."], operations: [DeviceOperationKind.SendConfig])));

		// Act
		CommandPolicyDecision matching = policy.Evaluate(Context(DeviceOperationKind.SendConfig, actor: Actor("operator")), ["hostname r1"]);
		CommandPolicyDecision otherType = policy.Evaluate(Context(DeviceOperationKind.SendConfig, deviceType: "cisco_nxos", actor: Actor("operator")), ["hostname r1"]);
		CommandPolicyDecision otherHost = policy.Evaluate(Context(DeviceOperationKind.SendConfig, NEW_YORK_HOST, actor: Actor("operator")), ["hostname r1"]);
		CommandPolicyDecision otherActor = policy.Evaluate(Context(DeviceOperationKind.SendConfig, actor: Actor("admin")), ["hostname r1"]);

		// Assert
		Assert.False(matching.Allowed);
		Assert.True(otherType.Allowed);
		Assert.True(otherHost.Allowed);
		Assert.True(otherActor.Allowed);
	}

	/// <summary>
	/// Verifies that an allowing rule gives its own reason code through the command policy, and that a request that no rule matches gives the code of an allowance.
	/// </summary>
	[Fact]
	public void Policy_GivesTheReasonCodeOfAnAllowingRule()
	{
		// Arrange
		PolicyEngineCommandPolicy policy = new(SetOf(Rule(PolicyEffect.Allow, "policy.fine", commands: ["^show "])));

		// Act
		CommandPolicyDecision byRule = policy.Evaluate(Context(), ["show clock"]);
		CommandPolicyDecision byDefault = policy.Evaluate(Context(), ["reload"]);

		// Assert
		Assert.Equal(CommandPolicyDecision.Allow("policy.fine"), byRule);
		Assert.Equal(CommandPolicyDecision.Allow("policy.allowed"), byDefault);
	}

	/// <summary>
	/// Verifies that the command policy refuses a request whose commands need approval under different codes, with the code <c>policy.approval-mixed</c>, as a denial that does not ask for approval, and asks for approval for a request with one code.
	/// </summary>
	[Fact]
	public void Policy_RefusesARequestThatNeedsApprovalUnderDifferentCodes()
	{
		// Arrange
		PolicyEngineCommandPolicy policy = new(SetOf(Rule(PolicyEffect.RequireApproval, "policy.window-a", commands: ["^a"]), Rule(PolicyEffect.RequireApproval, "policy.window-b", commands: ["^b"])));

		// Act
		CommandPolicyDecision mixed = policy.Evaluate(Context(), ["a1", "b1"]);
		CommandPolicyDecision single = policy.Evaluate(Context(), ["a1", "a2"]);

		// Assert
		Assert.Equal(CommandPolicyDecision.Deny("policy.approval-mixed"), mixed);
		Assert.False(mixed.RequiresApproval);
		Assert.Equal(CommandPolicyDecision.RequireApproval("policy.window-a"), single);
	}

	/// <summary>
	/// Verifies the arguments of the command policy.
	/// </summary>
	[Fact]
	public void Policy_WithoutItsArguments_Throws()
	{
		// Arrange
		PolicyEngineCommandPolicy policy = new(SetOf());

		// Act and Assert
		Assert.Equal("context", Assert.Throws<ArgumentNullException>(() => policy.Evaluate(null!, [])).ParamName);
		Assert.Equal("commands", Assert.Throws<ArgumentNullException>(() => policy.Evaluate(Context(), null!)).ParamName);
		Assert.Equal("texts", Assert.Throws<ArgumentNullException>(() => policy.Evaluate(Context(), [null!])).ParamName);
	}

	/// <summary>
	/// Verifies that the write gate allows a write that no rule matches and refuses one that a denying rule matches, with the code of the rule and nothing else.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_AllowsWhatNoRuleMatches_AndRefusesWhatADenyingRuleMatches()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf(Rule(PolicyEffect.Deny, "policy.no-erase", commands: ["^erase "])));

		// Act
		CommandPolicyDecision allowed = await gate.EvaluateAsync(Request(Context(), Write("show clock")), Ct);
		CommandPolicyDecision denied = await gate.EvaluateAsync(Request(Context(), Write("erase startup-config")), Ct);

		// Assert
		Assert.Equal(CommandPolicyDecision.Allow(), allowed);
		Assert.Equal(CommandPolicyDecision.Deny("policy.no-erase"), denied);
	}

	/// <summary>
	/// Verifies that the gate judges every write of a request, the last one included, and that a raw write is judged without the line break that ends it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_JudgesEveryWriteOfTheRequest_AndTrimsTheText()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf(Rule(PolicyEffect.Deny, commands: ["^erase "])));
		WriteGateRequest request = Request(
			Context(),
			Write("configure terminal", WriteKind.ConfigModeCommand),
			Write("hostname r1", WriteKind.ConfigLine),
			Write("erase startup-config\n", WriteKind.Raw));

		// Act
		CommandPolicyDecision decision = await gate.EvaluateAsync(request, Ct);

		// Assert
		Assert.False(decision.Allowed);
	}

	/// <summary>
	/// Verifies that a list of what is allowed (the default effect of a denial, and rules that allow commands) refuses at the gate a write that has no text of a command, a save, until a rule allows the empty text, because the gate judges every write with the text it has.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_WithAListOfWhatIsAllowed_RefusesAWriteWithNoText_UntilARuleAllowsIt()
	{
		// Arrange
		PolicyEngineWriteGate strict = new(AllowListOf(Rule(PolicyEffect.Allow, commands: ["^show "])));
		PolicyEngineWriteGate withSave = new(AllowListOf(Rule(PolicyEffect.Allow, commands: ["^show ", "^$"])));
		WriteGateRequest save = Request(Context(), Write(string.Empty, WriteKind.Save));

		// Act
		CommandPolicyDecision refused = await strict.EvaluateAsync(save, Ct);
		CommandPolicyDecision allowed = await withSave.EvaluateAsync(save, Ct);
		CommandPolicyDecision command = await strict.EvaluateAsync(Request(Context(), Write("show clock")), Ct);

		// Assert
		Assert.Equal(CommandPolicyDecision.Deny(), refused);
		Assert.Equal(CommandPolicyDecision.Allow(), allowed);
		Assert.Equal(CommandPolicyDecision.Allow(), command);
	}

	/// <summary>
	/// Verifies that the gate asks the rules about the device type of the request, and that a request with no operation context is judged on what is known: the device type and the text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_WithoutAnOperationContext_JudgesTheDeviceTypeAndTheText()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf(Rule(PolicyEffect.Deny, deviceTypes: ["cisco_ios"], commands: ["^reload"]), Rule(PolicyEffect.Deny, "policy.by-role", roles: ["operator"], commands: ["^write erase"])));

		// Act
		CommandPolicyDecision byType = await gate.EvaluateAsync(Request(null, Write("reload")), Ct);
		CommandPolicyDecision byRoleWithoutContext = await gate.EvaluateAsync(Request(null, Write("write erase")), Ct);
		CommandPolicyDecision allowed = await gate.EvaluateAsync(Request(null, Write("show clock")), Ct);
		CommandPolicyDecision otherType = await gate.EvaluateAsync(new WriteGateRequest { Writes = [Write("reload")], DeviceType = "cisco_nxos" }, Ct);

		// Assert
		Assert.False(byType.Allowed);
		Assert.Equal("policy.by-role", byRoleWithoutContext.ReasonCode);
		Assert.True(allowed.Allowed);
		Assert.True(otherType.Allowed);
	}

	/// <summary>
	/// Verifies that a write that needs approval is refused with the code <c>policy.approval-not-granted</c>, which does not read as a request that is still pending, unless the code of its own rule was approved: not when the session has no context, not when nobody was
	/// asked, not when another code was approved, and yes when its code was.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_RefusesAWriteThatNeedsApprovalUnlessItsCodeWasApproved()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf(Rule(PolicyEffect.RequireApproval, "policy.change-window", commands: ["^write "])));

		// Act
		CommandPolicyDecision withoutContext = await gate.EvaluateAsync(Request(null, Write("write memory")), Ct);
		CommandPolicyDecision notAsked = await gate.EvaluateAsync(Request(Context(), Write("write memory")), Ct);
		CommandPolicyDecision otherCode = await gate.EvaluateAsync(Request(Context(approvedReasonCodes: ["policy.other"]), Write("write memory")), Ct);
		CommandPolicyDecision approved = await gate.EvaluateAsync(Request(Context(approvedReasonCodes: ["policy.other", "policy.change-window"]), Write("write memory")), Ct);

		// Assert
		CommandPolicyDecision notGranted = CommandPolicyDecision.Deny("policy.approval-not-granted");
		Assert.Equal("policy.approval-not-granted", PolicyEngineWriteGate.NOT_GRANTED_CODE);
		Assert.Equal(notGranted, withoutContext);
		Assert.Equal(notGranted, notAsked);
		Assert.Equal(notGranted, otherCode);
		Assert.Equal(CommandPolicyDecision.Allow(), approved);
	}

	/// <summary>
	/// Verifies that the gate looks at the code of each write that needs approval and not at the code of the first: with two codes in one request, approving one of them allows the writes under it and refuses the request for the other, in either order of the writes.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_JudgesTheCodeOfEachWriteOnItsOwn()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf(Rule(PolicyEffect.RequireApproval, "policy.window-a", commands: ["^a"]), Rule(PolicyEffect.RequireApproval, "policy.window-b", commands: ["^b"])));

		// Act
		CommandPolicyDecision onlyA = await gate.EvaluateAsync(Request(Context(approvedReasonCodes: ["policy.window-a"]), Write("a1"), Write("b1")), Ct);
		CommandPolicyDecision onlyB = await gate.EvaluateAsync(Request(Context(approvedReasonCodes: ["policy.window-b"]), Write("a1"), Write("b1")), Ct);
		CommandPolicyDecision onlyAReversed = await gate.EvaluateAsync(Request(Context(approvedReasonCodes: ["policy.window-a"]), Write("b1"), Write("a1")), Ct);
		CommandPolicyDecision both = await gate.EvaluateAsync(Request(Context(approvedReasonCodes: ["policy.window-a", "policy.window-b"]), Write("a1"), Write("b1")), Ct);
		CommandPolicyDecision justA = await gate.EvaluateAsync(Request(Context(approvedReasonCodes: ["policy.window-a"]), Write("a1"), Write("a2")), Ct);

		// Assert
		CommandPolicyDecision notGranted = CommandPolicyDecision.Deny("policy.approval-not-granted");
		Assert.Equal(notGranted, onlyA);
		Assert.Equal(notGranted, onlyB);
		Assert.Equal(notGranted, onlyAReversed);
		Assert.Equal(CommandPolicyDecision.Allow(), both);
		Assert.Equal(CommandPolicyDecision.Allow(), justA);
	}

	/// <summary>
	/// Verifies that an approval never turns a denial into an allowance and that a denial is refused with its own code before a write that is not approved is: a write that a rule denies is refused when its neighbour was approved, in either order, and the code
	/// of the denial is the one the refusal gives.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_NeverLetsAnApprovalOverrideADenial_AndRefusesADenialWithItsOwnCode()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf(Rule(PolicyEffect.RequireApproval, commands: ["^write "]), Rule(PolicyEffect.Deny, "policy.no-erase", commands: ["^write erase"])));
		PolicyContext approved = Context(approvedReasonCodes: ["policy.approval-required"]);

		// Act
		CommandPolicyDecision denialLast = await gate.EvaluateAsync(Request(approved, Write("write memory"), Write("write erase")), Ct);
		CommandPolicyDecision denialFirst = await gate.EvaluateAsync(Request(approved, Write("write erase"), Write("write memory")), Ct);
		CommandPolicyDecision notApproved = await gate.EvaluateAsync(Request(Context(), Write("write memory"), Write("write erase")), Ct);

		// Assert
		Assert.Equal(CommandPolicyDecision.Deny("policy.no-erase"), denialLast);
		Assert.Equal(CommandPolicyDecision.Deny("policy.no-erase"), denialFirst);
		Assert.Equal(CommandPolicyDecision.Deny("policy.no-erase"), notApproved);
	}

	/// <summary>
	/// Verifies that the gate decides even for a token that is already canceled, as a gate that never waits does, and that a refused write stays refused.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_WithACanceledToken_StillRefusesARefusedWrite()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf(Rule(PolicyEffect.Deny, commands: ["^erase "])));
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		// Act
		CommandPolicyDecision decision = await gate.EvaluateAsync(Request(Context(), Write("erase startup-config")), canceled.Token);

		// Assert
		Assert.False(decision.Allowed);
	}

	/// <summary>
	/// Verifies the arguments of the gate.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Gate_WithoutItsRequest_Throws()
	{
		// Arrange
		PolicyEngineWriteGate gate = new(SetOf());

		// Act and Assert
		Assert.Equal("request", (await Assert.ThrowsAsync<ArgumentNullException>(async () => await gate.EvaluateAsync(null!, Ct))).ParamName);
	}
}
