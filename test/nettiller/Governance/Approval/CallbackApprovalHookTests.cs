// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// Tests of the approval hook that wraps a callback, called directly with the context of a call that the real client made, whose reason codes a test cannot set itself: the codes it approves are the codes that were asked and that the callback listed, in the order in which
/// they were asked and nothing else; a denial keeps the code of the callback and drops the codes it lists; an answer of nothing and a failure of the callback are not caught here, so the client maps them to the fixed codes; and the hook passes on the context and the token as given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CallbackApprovalHookTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static CallbackApprovalHook HookOf(ApprovalDecision? answer) => new(CallbackProbe.Answering(answer).Callback);

	private static DeviceOperationContext ContextWithoutCodes() => new(DeviceOperationKind.SendCommand, ApprovalRig.HOST, 22, "linux", $"{ApprovalRig.HOST}:22");

	// The context of a call through the real client, in which the policies asked under the codes change.window and ticket.open, in that order: the codes of a context are noted by the client and cannot be set by a test.
	private static async Task<DeviceOperationContext> ContextAskedUnderBothCodesAsync()
	{
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Deny("change-window.closed"));
		using ApprovalRig rig = new(
			governance => governance.AddCallbackApproval(probe.Callback),
			static services => services.AddSingleton<ICommandPolicy>(new AskingPolicy("uname -a", "change.window")).AddSingleton<ICommandPolicy>(new AskingPolicy("hostname", "ticket.open")));

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(ApprovalRig.Target(), ["uname -a", "hostname"], cancellationToken: Ct));
		return Assert.Single(probe.Contexts);
	}

	/// <summary>
	/// Verifies that the hook refuses a missing callback and a missing context, naming the parameter.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Hook_WithoutItsArguments_Throws()
	{
		// Arrange
		CallbackApprovalHook hook = HookOf(ApprovalDecision.Allow());

		// Act
		ArgumentNullException withoutCallback = Assert.Throws<ArgumentNullException>(() => new CallbackApprovalHook(null!));
		ArgumentNullException withoutContext = await Assert.ThrowsAsync<ArgumentNullException>(async () => await hook.RequestAsync(null!, Ct));

		// Assert
		Assert.Equal("callback", withoutCallback.ParamName);
		Assert.Equal("context", withoutContext.ParamName);
	}

	/// <summary>
	/// Verifies that the hook approves the codes that were asked and that the callback listed, in the order in which they were asked and not in the order of the callback, and not a code that the callback listed and nobody asked about.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RequestAsync_ApprovesTheCodesThatWereAskedAndListed_InTheOrderOfTheAsking_AndNoOther()
	{
		// Arrange
		DeviceOperationContext context = await ContextAskedUnderBothCodesAsync();
		CallbackApprovalHook hook = HookOf(ApprovalDecision.Approve(["another.code", "ticket.open", "change.window"]));

		// Act
		ApprovalDecision decision = await hook.RequestAsync(context, Ct);

		// Assert
		Assert.Equal(["change.window", "ticket.open"], context.ApprovalReasonCodes);
		Assert.True(decision.Allowed);
		Assert.Equal(["change.window", "ticket.open"], decision.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the hook approves only the one of two asked codes that the callback listed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RequestAsync_ApprovesOnlyTheAskedCodeThatTheCallbackListed()
	{
		// Arrange
		DeviceOperationContext context = await ContextAskedUnderBothCodesAsync();
		CallbackApprovalHook hook = HookOf(ApprovalDecision.Approve(["ticket.open", "another.code"]));

		// Act
		ApprovalDecision decision = await hook.RequestAsync(context, Ct);

		// Assert
		Assert.True(decision.Allowed);
		Assert.Equal(["ticket.open"], decision.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the hook approves no code when the callback listed none of the asked codes, and that it allows, which the client reads as an approval of nothing: neither a callback that only allows nor one that lists a code nobody asked about approves anything.
	/// </summary>
	/// <param name="listed">The codes the callback lists, separated by commas; the empty text for a callback that only allows.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("another.code")]
	[InlineData("change.windows,ticket")]
	public async Task RequestAsync_ApprovesNoCode_WhenTheCallbackListsNoneOfTheAskedCodes(string listed)
	{
		// Arrange
		DeviceOperationContext context = await ContextAskedUnderBothCodesAsync();
		CallbackApprovalHook hook = HookOf(ApprovalDecision.Approve(string.IsNullOrEmpty(listed) ? [] : listed.Split(',')));

		// Act
		ApprovalDecision decision = await hook.RequestAsync(context, Ct);

		// Assert
		Assert.True(decision.Allowed);
		Assert.Empty(decision.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the hook approves no code for a call that no policy asked about, whatever the callback lists.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RequestAsync_ForACallThatNoPolicyAskedAbout_ApprovesNoCode_WhateverTheCallbackLists()
	{
		// Arrange
		CallbackApprovalHook hook = HookOf(ApprovalDecision.Approve(["change.window"]));

		// Act
		ApprovalDecision decision = await hook.RequestAsync(ContextWithoutCodes(), Ct);

		// Assert
		Assert.True(decision.Allowed);
		Assert.Empty(decision.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the reason code of an allowance of the callback is the reason code of the answer of the hook.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RequestAsync_KeepsTheReasonCodeOfTheAllowance()
	{
		// Arrange
		CallbackApprovalHook hook = HookOf(ApprovalDecision.Approve(["change.window"], "ticket.verified"));

		// Act
		ApprovalDecision decision = await hook.RequestAsync(ContextWithoutCodes(), Ct);

		// Assert
		Assert.Equal("ticket.verified", decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that a denial of the callback is a denial with the code of the callback and no approved code, even when the denial lists codes: the codes mean something on an allowance only, and the hook does not carry them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RequestAsync_ForADenial_KeepsTheReasonCode_AndDropsTheCodesItLists()
	{
		// Arrange
		DeviceOperationContext context = await ContextAskedUnderBothCodesAsync();
		CallbackApprovalHook hook = HookOf(new ApprovalDecision { Allowed = false, ReasonCode = "change-window.closed", ApprovedReasonCodes = ["change.window"] });

		// Act
		ApprovalDecision decision = await hook.RequestAsync(context, Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal("change-window.closed", decision.ReasonCode);
		Assert.Empty(decision.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that an answer of nothing is not turned into an answer by the hook: it fails, with a fixed message, and the client reads a hook that fails as a refusal with the code <c>approval.failed</c>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RequestAsync_WhenTheCallbackAnswersNothing_Fails()
	{
		// Arrange
		CallbackApprovalHook hook = HookOf(answer: null);

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => await hook.RequestAsync(ContextWithoutCodes(), Ct));

		// Assert
		Assert.Equal("The approval callback answered nothing.", failure.Message);
	}

	/// <summary>
	/// Verifies that the hook does not catch what the callback throws, at once or in its task: the same exception reaches the client, which refuses with the fixed code and never uses its text.
	/// </summary>
	/// <param name="throwsBeforeReturningATask"><see langword="true"/> for a callback that throws at once, <see langword="false"/> for one whose task faults.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RequestAsync_WhenTheCallbackThrows_LetsTheSameExceptionThrough(bool throwsBeforeReturningATask)
	{
		// Arrange
		InvalidOperationException thrown = new("callback failure");
		CallbackApprovalHook hook = new((_, _) => throwsBeforeReturningATask ? throw thrown : ValueTask.FromException<ApprovalDecision?>(thrown));

		// Act
		InvalidOperationException caught = await Assert.ThrowsAsync<InvalidOperationException>(async () => await hook.RequestAsync(ContextWithoutCodes(), Ct));

		// Assert
		Assert.Same(thrown, caught);
	}

	/// <summary>
	/// Verifies that the hook gives the callback the context and the token that it was given, the same objects, so the callback sees what every other hook sees and observes the cancellation of the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RequestAsync_GivesTheCallbackTheContextAndTheTokenItWasGiven()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Allow());
		CallbackApprovalHook hook = new(probe.Callback);
		DeviceOperationContext context = ContextWithoutCodes();
		using CancellationTokenSource source = new();

		// Act
		_ = await hook.RequestAsync(context, source.Token);

		// Assert
		Assert.Same(context, Assert.Single(probe.Contexts));
		Assert.Equal(source.Token, Assert.Single(probe.Tokens));
	}
}
