// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

public sealed partial class ApprovalEndToEndTests
{
	/// <summary>
	/// Verifies that a callback that throws, whether before it returns its task or in it, refuses the request with the fixed text and the code <c>approval.failed</c>, and that the text of the failure is in no exception, no audit event and no finding of the feature log.
	/// </summary>
	/// <param name="throwsBeforeReturningATask"><see langword="true"/> for a callback that throws at once, <see langword="false"/> for one whose task faults.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_WhenTheCallbackThrows_IsRefusedWithTheFixedCode_AndTheFailureTextIsNowhere(bool throwsBeforeReturningATask)
	{
		// Arrange
		CallbackProbe probe = new((_, _) => throwsBeforeReturningATask
			? throw new InvalidOperationException(CANARY)
			: ValueTask.FromException<ApprovalDecision?>(new InvalidOperationException(CANARY)));
		AuditSpy sink = new();
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback).AddAuditSink(sink), AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));
		AuditEvent denied = Assert.Single(sink.Events);
		FeatureCatalog catalog = rig.Provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(HookRefusal("approval.failed"), refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.Equal("approval.failed", denied.ReasonCode);
		Assert.DoesNotContain(CANARY, refusal.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(CANARY, denied.ToString(), StringComparison.Ordinal);
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.OpenProblems);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a callback that answers nothing refuses the request with the fixed text and the code <c>approval.failed</c>, and that nothing is written to the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallbackAnswersNothing_IsRefusedWithTheFixedCode()
	{
		// Arrange
		CallbackProbe probe = CallbackProbe.Answering(decision: null);
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));

		// Assert
		Assert.Equal(HookRefusal("approval.failed"), refusal.Message);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that a callback that does not answer is given the whole of the default timeout, 30 seconds on the fake clock of the container, and no longer: the call is still waiting after 29 seconds and is refused with the fixed text and the code <c>approval.timeout</c> after the 30th,
	/// although the callback never looks at its token, and nothing is written to the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallbackDoesNotAnswer_IsRefusedAfterTheDefaultTimeoutOf30Seconds()
	{
		// Arrange
		TaskCompletionSource<ApprovalDecision?> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CallbackProbe probe = new((_, _) =>
		{
			_ = asked.TrySetResult();
			return new ValueTask<ApprovalDecision?>(pending.Task);
		});
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUname());
		Task<CommandResult> call = Run(rig.Client, "uname -a");
		await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Act
		rig.Time.Advance(TimeSpan.FromSeconds(29));
		bool waitingAfter29 = !call.IsCompleted;
		rig.Time.Advance(TimeSpan.FromSeconds(1));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.True(waitingAfter29);
		Assert.Equal(HookRefusal("approval.timeout"), refusal.Message);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies that the token the callback is given is canceled when the timeout has passed, so a callback that observes it can stop, and that the request is refused with the code <c>approval.timeout</c>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheTimeoutPasses_CancelsTheTokenOfTheCallback()
	{
		// Arrange
		TaskCompletionSource canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CallbackProbe probe = CallbackProbe.WaitingForCancellation(asked, canceled);
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUname());
		Task<CommandResult> call = Run(rig.Client, "uname -a");
		await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Act
		rig.Time.Advance(TimeSpan.FromSeconds(30));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		await canceled.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		Assert.Equal(HookRefusal("approval.timeout"), refusal.Message);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller reaches the callback as the cancellation of its token and the caller as a cancellation, never as a refusal of the approval.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallerCancels_CancelsTheTokenOfTheCallback_AndIsNotARefusal()
	{
		// Arrange
		TaskCompletionSource canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CallbackProbe probe = CallbackProbe.WaitingForCancellation(asked, canceled);
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUname());
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> call = rig.Client.SendCommandAsync(ApprovalRig.Target(), "uname -a", cancellationToken: caller.Token);
		await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

		// Act
		await caller.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		await canceled.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		Assert.Empty(rig.Ssh.Transports);
	}

	/// <summary>
	/// Verifies what the callback sees: the operation, the device, the actor, the number of commands and the reason code that was asked, as the fixed text below, and nothing else; the text of the command, which carries a canary here, is not in it. The text is the one text of every member that
	/// the context makes public, and the members themselves are pinned by name, so a member that a later version of the core adds, which could carry text, fails this test and has to be reviewed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_ShowsTheCallbackTheOperationAndTheCodeAndNeverTheCommand()
	{
		// Arrange
		string seen = string.Empty;
		CallbackProbe probe = new((context, _) =>
		{
			seen = string.Join('|', [context.Kind, context.Host, context.Port, context.DeviceType, context.Identity, context.DeviceKey ?? "-", context.CredentialDomain ?? "-", context.TransportName ?? "-", context.CommandCount, context.Actor?.Id ?? "-", string.Join(',', context.Actor?.Roles ?? []), string.Join(',', context.ApprovalReasonCodes), context.Items.Count, context]);
			return Answer(ApprovalDecision.Deny("change-window.closed"));
		});
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), static services => services.AddSingleton<ICommandPolicy>(new AskingPolicy(CANARY, WINDOW)));

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(ApprovalRig.Target("alice"), $"uname -a {CANARY}", cancellationToken: Ct));

		// Assert
		Assert.Equal("SendCommand|192.0.2.10|22|linux|192.0.2.10:22|-|-|ssh|1|alice|netops|change.window|0|DeviceOperationContext { SendCommand, linux }", seen);
		Assert.DoesNotContain(CANARY, seen, StringComparison.Ordinal);
		Assert.Equal(_visibleMembers, typeof(DeviceOperationContext).GetProperties().Select(static property => property.Name).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a callback that writes to the <c>Items</c> of the context changes neither the approval nor what the session write gate sees nor the audit outcome: <c>Items</c> is a free-form dictionary that NetTiller.Core never reads (it is for the filters of plugins), so the shared
	/// context is no way for a callback to approve more, and a snapshot of the context would add nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheCallbackWritesToTheItemsOfTheContext_ChangesNeitherTheApprovalNorTheGateNorTheAudit()
	{
		// Arrange
		CallbackProbe probe = new((context, _) =>
		{
			context.Items["approved"] = true;
			context.Items["approval-reason-codes"] = "ticket.open";
			context.Items["denial"] = "change-window.closed";
			return Answer(ApprovalDecision.Approve(["change.window"]));
		});
		GateSpy gate = new();
		AuditSpy sink = new();
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback).AddAuditSink(sink), services =>
		{
			AsksWindowForUname()(services);
			_ = services.AddSingleton<ISessionWriteGate>(gate);
		});

		// Act
		CommandResult result = await Run(rig.Client, "uname -a");

		// Assert
		Assert.Equal("Linux lab 6.8.0-generic x86_64", result.Output);
		Assert.Equal(["approval-reason-codes", "approved", "denial"], Assert.Single(probe.Contexts).Items.Keys.Order(StringComparer.Ordinal));
		Assert.NotEmpty(gate.Approved);
		Assert.All(gate.Approved, static codes => Assert.Equal(["change.window"], codes));
		Assert.NotEmpty(sink.Events);
		Assert.All(sink.Events, static auditEvent => Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome));
	}

	/// <summary>
	/// Verifies that a callback that cancels itself, by throwing a cancellation or by returning a canceled task, while neither the caller nor the timeout has canceled anything, is refused like a callback that fails: the fixed text and the code <c>approval.failed</c>, and nothing is
	/// written to the device.
	/// </summary>
	/// <param name="throwsBeforeReturningATask"><see langword="true"/> for a callback that throws the cancellation at once, <see langword="false"/> for one that returns a canceled task.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_WhenTheCallbackCancelsItself_IsRefusedWithTheFixedCodeOfAFailure(bool throwsBeforeReturningATask)
	{
		// Arrange
		CallbackProbe probe = new((_, _) => throwsBeforeReturningATask
			? throw new OperationCanceledException()
			: ValueTask.FromCanceled<ApprovalDecision?>(new CancellationToken(canceled: true)));
		using ApprovalRig rig = new(governance => governance.AddCallbackApproval(probe.Callback), AsksWindowForUname());

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => Run(rig.Client, "uname -a"));

		// Assert
		Assert.Equal(HookRefusal("approval.failed"), refusal.Message);
		Assert.Single(probe.Contexts);
		Assert.Empty(rig.Ssh.Transports);
	}
}
