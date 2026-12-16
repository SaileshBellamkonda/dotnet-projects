// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the approval requirement that a command policy can put on a request: the decision that asks for it, what the enforcer does with it, what the approval hooks and the write gate see of it, and what the client does when no
/// hook can answer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ApprovalRequirementTests
{
	private const string UNAVAILABLE_TEXT = "The request needs an approval and no approval hook is registered (reason code: policy.approval-unavailable). Nothing was sent to the device.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static DeviceTarget CiscoTarget => new(ClientRig.HOST, DeviceType: "cisco_ios");

	private static ApprovalOperationFilter Filter(ManualTimeProvider time, params IReadOnlyList<IApprovalHook> hooks) => new(hooks, time, TimeSpan.FromSeconds(30));

	private static RecordingApprovalHook Echoing() => new() { Handler = static (context, _) => ValueTask.FromResult(ApprovalDecision.Approve(context.ApprovalReasonCodes)) };

	/// <summary>
	/// Verifies that the decision that asks for approval is not allowed, has the flag set and the documented default code, and that the other two decisions do not have the flag.
	/// </summary>
	[Fact]
	public void RequireApproval_WithoutACode_IsNotAllowed_AsksForApproval_AndHasTheDefaultCode()
	{
		// Act
		CommandPolicyDecision decision = CommandPolicyDecision.RequireApproval();

		// Assert
		Assert.False(decision.Allowed);
		Assert.True(decision.RequiresApproval);
		Assert.Equal("policy.approval-required", decision.ReasonCode);
		Assert.Equal("policy.approval-required", CommandPolicyDecision.APPROVAL_REQUIRED_CODE);
		Assert.False(CommandPolicyDecision.Allow().RequiresApproval);
		Assert.False(CommandPolicyDecision.Deny().RequiresApproval);
	}

	/// <summary>
	/// Verifies that the decision that asks for approval keeps a code of the grammar and refuses a code outside it with a message that does not repeat the code.
	/// </summary>
	[Fact]
	public void RequireApproval_WithACode_KeepsItAndRefusesACodeOutsideTheGrammar()
	{
		// Act
		CommandPolicyDecision decision = CommandPolicyDecision.RequireApproval("policy.change-window");
		ArgumentException refusal = Assert.Throws<ArgumentException>(static () => CommandPolicyDecision.RequireApproval("Not A Code 4711"));

		// Assert
		Assert.Equal("policy.change-window", decision.ReasonCode);
		Assert.DoesNotContain("4711", refusal.Message, StringComparison.Ordinal);
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyDecision.RequireApproval(null!));
	}

	/// <summary>
	/// Verifies that a decision that asks for approval is never an allowance, whatever the order in which its members are set and however it is copied: a hand-built decision that says allowed and asks for approval is the decision that asks for approval, a decision
	/// that asks for approval cannot be turned into an allowance by copying it, and the flag is never lost by an allowance that is given it.
	/// </summary>
	[Fact]
	public void ADecisionThatRequiresApproval_IsNeverAllowed_WhateverTheOrderOrTheCopy()
	{
		// Arrange
		CommandPolicyDecision expected = CommandPolicyDecision.RequireApproval("policy.change-window");

		// Act
		CommandPolicyDecision allowedFirst = new() { Allowed = true, RequiresApproval = true, ReasonCode = "policy.change-window" };
		CommandPolicyDecision flagFirst = new() { RequiresApproval = true, Allowed = true, ReasonCode = "policy.change-window" };
		CommandPolicyDecision lifted = expected with { Allowed = true };
		CommandPolicyDecision flagged = CommandPolicyDecision.Allow("policy.change-window") with { RequiresApproval = true };
		CommandPolicyDecision cleared = expected with { RequiresApproval = false };

		// Assert
		Assert.All([allowedFirst, flagFirst, lifted, flagged], static decision =>
		{
			Assert.False(decision.Allowed);
			Assert.True(decision.RequiresApproval);
		});
		Assert.Equal(expected, allowedFirst);
		Assert.Equal(expected, flagFirst);
		Assert.Equal(expected, lifted);
		Assert.Equal(expected, flagged);
		Assert.False(cleared.Allowed);
		Assert.False(cleared.RequiresApproval);
		Assert.True(CommandPolicyDecision.Allow().Allowed);
		Assert.False(CommandPolicyDecision.Allow().RequiresApproval);
		Assert.False(CommandPolicyDecision.Deny().Allowed);
	}

	/// <summary>
	/// Verifies that the enforcer takes a policy answer that says allowed and asks for approval for a request for approval, never for an allowance: nothing is refused at the check, the code is noted for the hooks, and a container with no hook refuses the request.
	/// </summary>
	[Fact]
	public void Check_OfAPolicyThatAnswersAllowedAndRequiresApproval_NotesTheCode_AndTheApprovalPathRefusesItWithoutAHook()
	{
		// Arrange
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		RecordingCommandPolicy policy = new() { Decision = new CommandPolicyDecision { Allowed = true, RequiresApproval = true, ReasonCode = "policy.change-window" } };

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([policy], operation, ["uname -r"]);
		DeviceUnsupportedException? noHook = CommandPolicyEnforcer.CheckApprovalPath(operation, approvalAvailable: false);

		// Assert
		Assert.Null(refusal);
		Assert.Equal(["policy.change-window"], operation.ApprovalReasonCodes);
		Assert.Contains("policy.approval-unavailable", noHook!.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies, through the client, that a policy that answers allowed and asks for approval gets a request that is refused when no hook exists and when the hooks allow it without confirming the code, and that nothing reaches the device: it never reads as an allowance.
	/// </summary>
	/// <param name="withAnAllowAllHook"><see langword="true"/> to register a hook that allows everything and confirms nothing.</param>
	/// <param name="code">The reason code of the refusal.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false, "policy.approval-unavailable")]
	[InlineData(true, "policy.approval-unconfirmed")]
	public async Task SendCommandAsync_WhenAPolicyAnswersAllowedAndRequiresApproval_IsRefused_AndNothingIsSent(bool withAnAllowAllHook, string code)
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingCommandPolicy policy = new() { Decision = new CommandPolicyDecision { Allowed = true, RequiresApproval = true, ReasonCode = "policy.change-window" } };
		using ClientRig rig = new(filters: withAnAllowAllHook ? [Filter(time, new RecordingApprovalHook())] : null, time: time, policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains(code, refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that the operation context starts without an approval requirement and without an approval, that the first set of codes that were asked for is kept as it was given (without a repeated code, in order), that a later note changes nothing, that
	/// a code outside the grammar or a null list is refused even after a note, that an empty list is no note, and that a caller that holds a list cannot change it, neither through the list it gave nor through the list it reads.
	/// </summary>
	[Fact]
	public void OperationContext_NotesTheFirstApprovalRequirement_AndRefusesACodeOutsideTheGrammar()
	{
		// Arrange
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		IReadOnlyList<string> freshAsked = operation.ApprovalReasonCodes;
		IReadOnlyList<string> freshApproved = operation.ApprovedReasonCodes;
		List<string> given = ["policy.first", "policy.second", "policy.first"];

		// Act
		operation.NoteApprovalRequired([]);
		IReadOnlyList<string> afterEmpty = operation.ApprovalReasonCodes;
		operation.NoteApprovalRequired(given);
		given.Add("policy.third");
		operation.NoteApprovalRequired(["policy.later"]);
		_ = Assert.Throws<ArgumentException>(() => operation.NoteApprovalRequired(["Bad Code"]));
		_ = Assert.Throws<ArgumentNullException>(() => operation.NoteApprovalRequired(null!));

		// Assert
		Assert.Empty(freshAsked);
		Assert.Empty(freshApproved);
		Assert.Empty(afterEmpty);
		Assert.Equal(["policy.first", "policy.second"], operation.ApprovalReasonCodes);
		Assert.Empty(operation.ApprovedReasonCodes);
		Assert.False(operation.ApprovalReasonCodes is string[] or List<string>);
		Assert.True(((ICollection<string>)operation.ApprovalReasonCodes).IsReadOnly);
	}

	/// <summary>
	/// Verifies that the approval that was given is noted once and as it was given (without a repeated code), that a later note cannot add a code, that a code outside the grammar or a null list is refused, that an empty list is no note, and that a caller
	/// cannot change the list it reads.
	/// </summary>
	[Fact]
	public void OperationContext_NotesTheFirstApproval_AndNeverGrowsIt()
	{
		// Arrange
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);

		// Act
		operation.NoteApproved([]);
		IReadOnlyList<string> afterEmpty = operation.ApprovedReasonCodes;
		operation.NoteApproved(["policy.first", "policy.first"]);
		operation.NoteApproved(["policy.first", "policy.second"]);
		_ = Assert.Throws<ArgumentException>(() => operation.NoteApproved(["Bad Code"]));
		_ = Assert.Throws<ArgumentNullException>(() => operation.NoteApproved(null!));

		// Assert
		Assert.Empty(afterEmpty);
		Assert.Equal(["policy.first"], operation.ApprovedReasonCodes);
		Assert.False(operation.ApprovedReasonCodes is string[] or List<string>);
		Assert.True(((ICollection<string>)operation.ApprovedReasonCodes).IsReadOnly);
	}

	/// <summary>
	/// Verifies that the approved codes are a state of the operation context that the policy context takes over, that a policy context made before the approval does not have them, and that a requirement alone is no approval.
	/// </summary>
	[Fact]
	public void PolicyContext_TakesOverTheApprovedCodesOfTheOperationContext()
	{
		// Arrange
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		PolicyContext before = PolicyContext.From(operation);

		// Act
		operation.NoteApprovalRequired(["policy.change-window"]);
		PolicyContext required = PolicyContext.From(operation);
		operation.NoteApproved(["policy.change-window"]);
		PolicyContext granted = PolicyContext.From(operation);

		// Assert
		Assert.Empty(before.ApprovedReasonCodes);
		Assert.Empty(required.ApprovedReasonCodes);
		Assert.Equal(["policy.change-window"], granted.ApprovedReasonCodes);
		Assert.NotEqual(required, granted);
	}

	/// <summary>
	/// Verifies that a policy that asks for approval refuses nothing and leaves its code on the operation, and that a call with no such policy leaves no code.
	/// </summary>
	[Fact]
	public void Check_WhenAPolicyRequiresApproval_RefusesNothing_AndNotesTheCode()
	{
		// Arrange
		DeviceOperationContext asked = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		DeviceOperationContext plain = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		RecordingCommandPolicy allower = new();

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([approver], asked, "reload");
		DeviceUnsupportedException? plainRefusal = CommandPolicyEnforcer.Check([allower], plain, "show clock");

		// Assert
		Assert.Null(refusal);
		Assert.Equal(["policy.change-window"], asked.ApprovalReasonCodes);
		Assert.Null(asked.DenialReasonCode);
		Assert.Null(plainRefusal);
		Assert.Empty(plain.ApprovalReasonCodes);
	}

	/// <summary>
	/// Verifies that a later denial wins over an earlier request for approval, notes the denial and leaves no approval requirement, and that a denial before the request stops the chain.
	/// </summary>
	[Fact]
	public void Check_WhenAnotherPolicyDenies_TheDenialWins_AndNoApprovalIsNoted()
	{
		// Arrange
		DeviceOperationContext after = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		DeviceOperationContext before = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		RecordingCommandPolicy denier = new() { Decision = CommandPolicyDecision.Deny("policy.no-reload") };

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([approver, denier], after, "reload");
		DeviceUnsupportedException? earlyRefusal = CommandPolicyEnforcer.Check([denier, approver], before, "reload");

		// Assert
		Assert.Contains("policy.no-reload", refusal!.Message, StringComparison.Ordinal);
		Assert.Equal("policy.no-reload", after.DenialReasonCode);
		Assert.Empty(after.ApprovalReasonCodes);
		Assert.Contains("policy.no-reload", earlyRefusal!.Message, StringComparison.Ordinal);
		Assert.Empty(before.ApprovalReasonCodes);
		Assert.Single(approver.Evaluations);
	}

	/// <summary>
	/// Verifies that the codes of several requests for approval are all noted, each once and in the order the policies asked, and that the policies after the first request are still asked.
	/// </summary>
	[Fact]
	public void Check_WithSeveralPoliciesThatRequireApproval_NotesTheDistinctCodesInOrder_AndAsksThemAll()
	{
		// Arrange
		DeviceOperationContext operation = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		RecordingCommandPolicy first = new() { Decision = CommandPolicyDecision.RequireApproval("policy.first") };
		RecordingCommandPolicy allower = new();
		RecordingCommandPolicy second = new() { Decision = CommandPolicyDecision.RequireApproval("policy.second") };
		RecordingCommandPolicy again = new() { Decision = CommandPolicyDecision.RequireApproval("policy.first") };

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.Check([first, allower, second, again], operation, "reload");

		// Assert
		Assert.Null(refusal);
		Assert.Equal(["policy.first", "policy.second"], operation.ApprovalReasonCodes);
		Assert.Single(first.Evaluations);
		Assert.Single(allower.Evaluations);
		Assert.Single(second.Evaluations);
		Assert.Single(again.Evaluations);
	}

	/// <summary>
	/// Verifies the check that a request that asks for approval has a hook to ask: it refuses with the fixed text and the code, and notes the denial, when no approval hook exists, and does nothing when a hook exists or no approval was asked for.
	/// </summary>
	[Fact]
	public void CheckApprovalPath_WithoutAHook_RefusesARequestThatAsksForApproval_AndOtherwiseDoesNothing()
	{
		// Arrange
		DeviceOperationContext asked = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		asked.NoteApprovalRequired(["policy.change-window"]);
		DeviceOperationContext answered = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);
		answered.NoteApprovalRequired(["policy.change-window"]);
		DeviceOperationContext plain = PolicyContexts.OperationFor(DeviceOperationKind.SendCommand);

		// Act
		DeviceUnsupportedException? refusal = CommandPolicyEnforcer.CheckApprovalPath(asked, approvalAvailable: false);
		DeviceUnsupportedException? withAHook = CommandPolicyEnforcer.CheckApprovalPath(answered, approvalAvailable: true);
		DeviceUnsupportedException? noApproval = CommandPolicyEnforcer.CheckApprovalPath(plain, approvalAvailable: false);

		// Assert
		Assert.Equal(UNAVAILABLE_TEXT, refusal!.Message);
		Assert.Equal("policy.approval-unavailable", asked.DenialReasonCode);
		Assert.Null(withAHook);
		Assert.Null(answered.DenialReasonCode);
		Assert.Null(noApproval);
		Assert.Null(plain.DenialReasonCode);
	}

	/// <summary>
	/// Verifies that the check of the approval path refuses a missing operation context.
	/// </summary>
	[Fact]
	public void CheckApprovalPath_WithoutAnOperation_Throws() =>
		_ = Assert.Throws<ArgumentNullException>(static () => CommandPolicyEnforcer.CheckApprovalPath(null!, approvalAvailable: true));
}
