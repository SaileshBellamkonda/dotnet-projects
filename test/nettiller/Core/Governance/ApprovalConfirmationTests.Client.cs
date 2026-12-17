// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class ApprovalConfirmationTests
{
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
