// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// Tests of the callback approval through the real client, with a command policy double that asks for approval in place of the policy engine: a callback that only allows approves nothing, a callback that lists the code it was asked about is honoured and the session write gate
/// sees exactly that code, a callback that lists another code approves nothing, a callback that denies refuses with its own code, a callback that throws, answers nothing or is late refuses with the fixed codes, the callback never sees a command, and the other hooks of the container
/// are still asked and still have to confirm.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ApprovalEndToEndTests
{
	private const string WINDOW = "change.window";

	private const string TICKET = "ticket.open";

	private const string CANARY = "canary-secret-7f3a91";

	private const string UNCONFIRMED_TEXT = "The request needs an approval that no approval hook confirmed (reason code: policy.approval-unconfirmed). Nothing was sent to the device.";

	private const string UNAVAILABLE_TEXT = "The request needs an approval and no approval hook is registered (reason code: policy.approval-unavailable). Nothing was sent to the device.";

	// The public members of the context, by name: the ones the callback can read, and the ones that the rendering in the test of what the callback sees covers.
	private static readonly string[] _visibleMembers = ["Access", "Actor", "ApprovalReasonCodes", "CommandCount", "CredentialDomain", "DeviceKey", "DeviceType", "Host", "Identity", "IsDryRun", "Items", "Kind", "OperationName", "Port", "Protocol", "TransportName"];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string HookRefusal(string code) => $"The operation was refused by the approval hook (reason code: {code}). Nothing was sent to the device.";

	private static Task<CommandResult> Run(INetTillerClient client, string command) => client.SendCommandAsync(ApprovalRig.Target(), command, cancellationToken: Ct);

	private static ValueTask<ApprovalDecision?> Answer(ApprovalDecision? decision) => ValueTask.FromResult(decision);

	private static Action<IServiceCollection> AsksWindowForUname() => static services => services.AddSingleton<ICommandPolicy>(new AskingPolicy("uname -a", WINDOW));

	private static Action<IServiceCollection> AsksWindowForUnameAndTicketForHostname() => static services => services.AddSingleton<ICommandPolicy>(new AskingPolicy("uname -a", WINDOW)).AddSingleton<ICommandPolicy>(new AskingPolicy("hostname", TICKET));

	/// <summary>
	/// Verifies that a callback that allows without naming a code approves nothing: the request that a policy sent for approval is refused with the fixed text and the code <c>policy.approval-unconfirmed</c>, the callback was asked with the code, the audit records the request as denied
	/// with that code, and nothing is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatAPolicySendsForApproval_IsRefusedWhenTheCallbackAllowsWithoutNamingTheCode()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Allow());
		AuditSpy sink = new();
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback).AddAuditSink(sink), AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));
		AuditEvent denied = Assert.Single(sink.Events);

		// Assert
		Assert.Equal(UNCONFIRMED_TEXT, refusal.Message);
		Assert.Equal(["change.window"], Assert.Single(probe.Contexts).ApprovalReasonCodes);
		Assert.Equal(AuditOutcome.Denied, denied.Outcome);
		Assert.Equal("policy.approval-unconfirmed", denied.ReasonCode);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a callback that lists the code it was asked about is honoured end to end: the command runs, the session write gate sees exactly that code as approved for every write of the call, and the callback was asked once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatAPolicySendsForApproval_RunsWhenTheCallbackListsTheCode_AndTheGateSeesExactlyThatCode()
	{
		// Arrange
		CallbackProbe probe = new((context, _) => Answer(context.ApprovalReasonCodes.Contains("change.window") ? ApprovalDecision.Approve(["change.window"]) : ApprovalDecision.Deny("change-window.closed")));
		GateSpy gate = new();
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), services =>
		{
			AsksWindowForUname()(services);
			_ = services.AddSingleton<ISessionWriteGate>(gate);
		});

		// Act
		CommandResult result = await Run(rig.Client, "uname -a");

		// Assert
		Assert.Equal("Linux lab 6.8.0-generic x86_64", result.Output);
		Assert.Single(probe.Contexts);
		Assert.NotEmpty(gate.Approved);
		Assert.All(gate.Approved, static codes => Assert.Equal(["change.window"], codes));
	}

	/// <summary>
	/// Verifies that two policies that ask under different codes are told apart by a callback that lists one of them: the request under the listed code runs, a request under the other code is refused <c>policy.approval-unconfirmed</c> and a batch that carries both is refused as a whole,
	/// so nothing of the refused requests is written to the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallbackListsOneOfTwoCodes_RefusesTheRequestsThatAskUnderTheOther()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUnameAndTicketForHostname());

		// Act
		CommandResult listed = await Run(rig.Client, "uname -a");
		DeviceUnsupportedException other = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "hostname"));
		DeviceUnsupportedException batch = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(ApprovalRig.Target(), ["uname -a", "hostname"], cancellationToken: Ct));

		// Assert
		Assert.Equal("Linux lab 6.8.0-generic x86_64", listed.Output);
		Assert.Equal(UNCONFIRMED_TEXT, other.Message);
		Assert.Equal(UNCONFIRMED_TEXT, batch.Message);
		Assert.Equal([["change.window"], ["ticket.open"], ["change.window", "ticket.open"]], probe.Contexts.Select(static context => context.ApprovalReasonCodes.ToArray()));
		Assert.DoesNotContain(rig.Ssh.Writes, static write => write.Contains("hostname", StringComparison.Ordinal));
		Assert.Single(rig.Ssh.Writes, static write => write.Contains("uname -a", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a callback that lists every code that was asked, and the code order of the asking, approves a batch whose commands ask under two codes, and that the gate sees both codes in the order in which the policies asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhenTheCallbackListsEveryCodeThatWasAsked_RunsTheBatch_AndTheGateSeesBothCodes()
	{
		// Arrange
		CallbackProbe probe = new((context, _) => Answer(ApprovalDecision.Approve([.. context.ApprovalReasonCodes.Where(static code => code is "change.window" or "ticket.open")])));
		GateSpy gate = new();
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), services =>
		{
			AsksWindowForUnameAndTicketForHostname()(services);
			_ = services.AddSingleton<ISessionWriteGate>(gate);
		});

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(ApprovalRig.Target(), ["uname -a", "hostname"], cancellationToken: Ct);

		// Assert
		Assert.Equal(["Linux lab 6.8.0-generic x86_64", "lab"], results.Select(static result => result.Output));
		Assert.NotEmpty(gate.Approved);
		Assert.All(gate.Approved, static codes => Assert.Equal(["change.window", "ticket.open"], codes));
	}

	/// <summary>
	/// Verifies that a callback that lists a code that was not asked about approves nothing: the request is refused <c>policy.approval-unconfirmed</c>, and nothing is written to the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallbackListsOnlyACodeThatWasNotAsked_IsRefusedAndWritesNothing()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Approve(["another.code"]));
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));

		// Assert
		Assert.Equal(UNCONFIRMED_TEXT, refusal.Message);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a callback that denies is honoured with its own reason code, for a request that a policy sent for approval and for one that no policy asked about, and that nothing is sent to the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallbackDenies_IsRefusedWithTheCodeOfTheCallback()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Deny("change-window.closed"));
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUname());

		// Act
		DeviceUnsupportedException asked = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));
		DeviceUnsupportedException plain = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -r"));

		// Assert
		Assert.Equal(HookRefusal("change-window.closed"), asked.Message);
		Assert.Equal(HookRefusal("change-window.closed"), plain.Message);
		Assert.Equal(2, probe.Contexts.Count);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that the callback is asked about a request that no policy asked about too, with no reason code, and that the session write gate then sees no approved code: an allowance is all the callback owes, and it approves nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThatNoPolicyAsksAbout_IsStillAskedOfTheCallback_WithNoCodes()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Allow());
		GateSpy gate = new();
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), services => services.AddSingleton<ISessionWriteGate>(gate));

		// Act
		CommandResult result = await Run(rig.Client, "uname -r");

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Empty(Assert.Single(probe.Contexts).ApprovalReasonCodes);
		Assert.NotEmpty(gate.Approved);
		Assert.All(gate.Approved, static codes => Assert.Empty(codes));
	}

	/// <summary>
	/// Verifies that the callback is asked for the clients of every credential domain: a call through the client of the <c>lab</c> domain, which is reached over another protocol, asks it with that domain and the code that was asked, and is honoured.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ThroughAKeyedDomain_AsksTheSameCallback()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), static services => services.AddSingleton<ICommandPolicy>(new AskingPolicy("show clock", WINDOW)));

		// Act
		CommandResult result = await rig.LabClient.SendCommandAsync(ApprovalRig.Target() with { DeviceType = "cisco_ios" }, "show clock", cancellationToken: Ct);

		// Assert
		Assert.Contains("12:00:00", result.Output, StringComparison.Ordinal);
		DeviceOperationContext context = Assert.Single(probe.Contexts);
		Assert.Equal("lab", context.CredentialDomain);
		Assert.Equal(["change.window"], context.ApprovalReasonCodes);
	}

	/// <summary>
	/// Verifies that a hook of another package that allows without confirming the code blocks the approval, whether it was added before or after the callback approval: the request is refused <c>policy.approval-unconfirmed</c>, although the callback listed the code, and both were asked.
	/// </summary>
	/// <param name="foreignFirst"><see langword="true"/> when the other hook is added before the callback approval.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_WithAHookOfAnotherPackageThatAllowsWithoutConfirming_IsRefused_WhateverTheOrder(bool foreignFirst)
	{
		// Arrange
		FixedHook foreign = new(ApprovalDecision.Allow());
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		using ApprovalRig rig = new(
			governance => _ = foreignFirst
				? governance.AddApprovalHook(foreign).AddCallbackApproval(probe.Callback)
				: governance.AddCallbackApproval(probe.Callback).AddApprovalHook(foreign),
			AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));

		// Assert
		Assert.Equal(UNCONFIRMED_TEXT, refusal.Message);
		Assert.Equal(1, foreign.Calls);
		Assert.Single(probe.Contexts);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a hook of another package that confirms the same code does not get in the way of the callback approval, whichever was added first: the request runs.
	/// </summary>
	/// <param name="foreignFirst"><see langword="true"/> when the other hook is added before the callback approval.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_WithAHookOfAnotherPackageThatConfirmsTheSameCode_Runs_WhateverTheOrder(bool foreignFirst)
	{
		// Arrange
		FixedHook foreign = new(ApprovalDecision.Approve(["change.window"]));
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		using ApprovalRig rig = new(
			governance => _ = foreignFirst
				? governance.AddApprovalHook(foreign).AddCallbackApproval(probe.Callback)
				: governance.AddCallbackApproval(probe.Callback).AddApprovalHook(foreign),
			AsksWindowForUname());

		// Act
		CommandResult result = await Run(rig.Client, "uname -a");

		// Assert
		Assert.Equal("Linux lab 6.8.0-generic x86_64", result.Output);
		Assert.Equal(1, foreign.Calls);
		Assert.Single(probe.Contexts);
	}

	/// <summary>
	/// Verifies the order of the hooks: a hook of another package that denies stops the chain, so it refuses with its own code, and the callback is never asked when that hook was added first and is asked once when it was added second.
	/// </summary>
	/// <param name="foreignFirst"><see langword="true"/> when the other hook is added before the callback approval.</param>
	/// <param name="callbackAsked">How often the callback is asked.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true, 0)]
	[InlineData(false, 1)]
	public async Task SendCommandAsync_WithAHookOfAnotherPackageThatDenies_IsRefusedWithItsCode_AndTheOrderDecidesWhoIsAsked(bool foreignFirst, int callbackAsked)
	{
		// Arrange
		FixedHook foreign = new(ApprovalDecision.Deny("ticket.missing"));
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		using ApprovalRig rig = new(
			governance => _ = foreignFirst
				? governance.AddApprovalHook(foreign).AddCallbackApproval(probe.Callback)
				: governance.AddCallbackApproval(probe.Callback).AddApprovalHook(foreign),
			AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));

		// Assert
		Assert.Equal(HookRefusal("ticket.missing"), refusal.Message);
		Assert.Equal(1, foreign.Calls);
		Assert.Equal(callbackAsked, probe.Contexts.Count);
	}

	/// <summary>
	/// Verifies that adding the callback approval and removing it in the same scope leaves no hook behind: the request that a policy sent for approval is then refused <c>policy.approval-unavailable</c>, as in a container that never had one, and the callback is never asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AfterTheApprovalWasRemoved_IsRefusedAsUnavailable_AndTheCallbackIsNeverAsked()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback).RemoveCallbackApproval(), AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));

		// Assert
		Assert.Equal(UNAVAILABLE_TEXT, refusal.Message);
		Assert.Empty(probe.Contexts);
	}

	/// <summary>
	/// Verifies which callback is asked when the approval is added more than once: the same callback twice is the one callback, asked once; another callback in a second call is a problem of the feature log, and a container with that problem builds no client at all, so
	/// neither callback is ever asked and no operation runs; and after a removal the next callback added is the one in force.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_AsksTheCallbackThatIsInForce_AndAContainerWithTwoDifferentCallbacksBuildsNoClient()
	{
		// Arrange
		CallbackProbe firstOfTwo = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		CallbackProbe secondOfTwo = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		CallbackProbe once = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		CallbackProbe removed = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		CallbackProbe replacement = CallbackProbe.Answering(ApprovalDecision.Approve(["change.window"]));
		using ApprovalRig different = new(governance => governance.AddCallbackApproval(firstOfTwo.Callback).AddCallbackApproval(secondOfTwo.Callback), AsksWindowForUname());
		using ApprovalRig same = new(governance => governance.AddCallbackApproval(once.Callback).AddCallbackApproval(once.Callback), AsksWindowForUname());
		using ApprovalRig replaced = new(governance => governance.AddCallbackApproval(removed.Callback).RemoveCallbackApproval().AddCallbackApproval(replacement.Callback), AsksWindowForUname());

		// Act
		OptionsValidationException unusable = Assert.Throws<OptionsValidationException>(() => different.Client);
		_ = await Run(same.Client, "uname -a");
		_ = await Run(replaced.Client, "uname -a");

		// Assert
		Assert.Equal("NetTiller feature problem on the seam 'governance' (key 'callback-approval'): A callback approval is already in force with another callback: the callback of this call is not used and the first one stays in force. Remove the approval first to replace its callback.", Assert.Single(unusable.Failures));
		Assert.Empty(firstOfTwo.Contexts);
		Assert.Empty(secondOfTwo.Contexts);
		Assert.Single(once.Contexts);
		Assert.Empty(same.Provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Empty(removed.Contexts);
		Assert.Single(replacement.Contexts);
		Assert.Empty(replaced.Provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}
}
