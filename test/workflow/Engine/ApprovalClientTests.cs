// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowClient"/> as an <see cref="IWorkflowApprovalClient"/>: every result of a decision comes
/// back to the caller, the queued message is addressed to the execution that asked, and a store without the facet is
/// refused.
/// </summary>
public sealed class ApprovalClientTests
{
	private static readonly TimeSpan _oneHour = TimeSpan.FromHours(1);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_Accepted_QueuesTheDecisionForTheExecutionThatAsked()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();
		WorkflowApprovalRequest approval = Open(store);
		WorkflowClient client = new(store);

		WorkflowApprovalResolveResult result = await client.ResolveApprovalAsync(approval.ApprovalId, new ApprovalResult(ApprovalDecision.Approve, "looks good"), "alex", ct).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalResolveResult.Accepted, result);
		WorkflowOutboundMessage queued = Assert.Single(store.Approvals.TakeDueMessages());
		Assert.Equal("inst-1", queued.TargetInstanceId);
		WorkflowMessage message = Assert.IsType<WorkflowMessage>(JsonPayloadSerializer.Default.Deserialize(queued.Payload, typeof(WorkflowMessage)));
		Assert.Equal("exec-1", message.Instance.ExecutionId);
		ApprovalResolvedRecord resolved = Assert.IsType<ApprovalResolvedRecord>(message.Event);
		Assert.Equal(3, resolved.TaskScheduledId);
		Assert.Equal(approval.ApprovalId, resolved.ApprovalId);
		Assert.Equal(ApprovalDecision.Approve, resolved.Decision);
		Assert.Equal("looks good", resolved.Reason);
		Assert.Equal("alex", resolved.DecidedBy);

		WorkflowApproval? stored = await client.GetApprovalAsync(approval.ApprovalId, ct).ConfigureAwait(true);
		Assert.Equal(WorkflowApprovalStatus.Approved, stored!.Status);
		WorkflowApprovalQueryResult pending = await client.QueryApprovalsAsync(new WorkflowApprovalQuery { Statuses = [WorkflowApprovalStatus.Pending] }, ct).ConfigureAwait(true);
		Assert.Empty(pending.Approvals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApprovalAsync_ReturnsEveryRefusalAndQueuesNothingForIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();
		WorkflowApprovalRequest decided = Open(store);
		WorkflowApprovalRequest open = Open(store);
		WorkflowClient client = new(store);
		ApprovalResult approve = new(ApprovalDecision.Approve);
		Assert.Equal(WorkflowApprovalResolveResult.Accepted, await client.ResolveApprovalAsync(decided.ApprovalId, approve, cancellationToken: ct).ConfigureAwait(true));
		Assert.Single(store.Approvals.TakeDueMessages());
		WorkflowApprovalRequest expired = Open(store, lifetime: -_oneHour);

		Assert.Equal(WorkflowApprovalResolveResult.NotFound, await client.ResolveApprovalAsync("unknown", approve, cancellationToken: ct).ConfigureAwait(true));
		Assert.Equal(WorkflowApprovalResolveResult.AlreadyResolved, await client.ResolveApprovalAsync(decided.ApprovalId, approve, cancellationToken: ct).ConfigureAwait(true));
		Assert.Equal(WorkflowApprovalResolveResult.Expired, await client.ResolveApprovalAsync(expired.ApprovalId, approve, cancellationToken: ct).ConfigureAwait(true));
		Assert.Equal(WorkflowApprovalResolveResult.NotAllowed, await client.ResolveApprovalAsync(open.ApprovalId, new ApprovalResult(ApprovalDecision.TimeOut), cancellationToken: ct).ConfigureAwait(true));

		// Only the expired approval's own timeout is due: a refused decision queued nothing.
		Assert.Equal(TimeoutOf(expired).Payload, Assert.Single(store.Approvals.TakeDueMessages()).Payload);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApprovalCalls_OverAStoreWithoutTheFacet_AreNotSupported()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowClient client = new(new ScriptedWorkflowStore());

		await Assert.ThrowsAsync<NotSupportedException>(() => client.GetApprovalAsync("a", ct)).ConfigureAwait(true);
		await Assert.ThrowsAsync<NotSupportedException>(() => client.QueryApprovalsAsync(new WorkflowApprovalQuery(), ct)).ConfigureAwait(true);
		await Assert.ThrowsAsync<NotSupportedException>(() => client.ResolveApprovalAsync("a", new ApprovalResult(ApprovalDecision.Approve), cancellationToken: ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InMemoryStore_TerminalCheckpoint_ClosesWhatIsPending()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();
		WorkflowApprovalRequest approval = Open(store);

		store.Approvals.ApplyCheckpoint(Checkpoint(changes: null, WorkflowStatus.Terminated));

		WorkflowApproval? stored = await store.GetApprovalAsync(approval.ApprovalId, ct).ConfigureAwait(true);
		Assert.Equal(WorkflowApprovalStatus.Closed, stored!.Status);
		Assert.Equal(WorkflowApprovalResolveResult.AlreadyResolved, await new WorkflowClient(store).ResolveApprovalAsync(approval.ApprovalId, new ApprovalResult(ApprovalDecision.Approve), cancellationToken: ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InMemoryStore_DueTimeout_IsHandedOutOnceAndTimesTheApprovalOut()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();
		WorkflowApprovalRequest approval = NewApproval(-_oneHour);
		WorkflowOutboundMessage timeout = TimeoutOf(approval);
		store.Approvals.ApplyCheckpoint(Checkpoint(new WorkflowStoreApprovalChanges { Opened = [new WorkflowStoreApprovalOpening { Approval = approval, TimeoutMessage = timeout }], Closed = [] }));

		Assert.Equal(timeout, Assert.Single(store.Approvals.TakeDueMessages()));
		Assert.Empty(store.Approvals.TakeDueMessages());

		WorkflowApproval? stored = await store.GetApprovalAsync(approval.ApprovalId, ct).ConfigureAwait(true);
		Assert.Equal(WorkflowApprovalStatus.TimedOut, stored!.Status);
	}

	/// <summary>Opens an approval on the store with its timeout message, as a checkpoint of its instance would.</summary>
	private static WorkflowApprovalRequest Open(ScriptedApprovalWorkflowStore store, TimeSpan? lifetime = null)
	{
		WorkflowApprovalRequest approval = NewApproval(lifetime ?? _oneHour);
		store.Approvals.ApplyCheckpoint(Checkpoint(new WorkflowStoreApprovalChanges { Opened = [new WorkflowStoreApprovalOpening { Approval = approval, TimeoutMessage = TimeoutOf(approval) }], Closed = [] }));
		return approval;
	}

	/// <summary>Builds the message that times an approval out, due at its expiry.</summary>
	private static WorkflowOutboundMessage TimeoutOf(WorkflowApprovalRequest approval)
		=> new() { TargetInstanceId = approval.InstanceId, Payload = $"timeout {approval.ApprovalId}", AvailableAt = approval.ExpiresAt };

	private static WorkflowApprovalRequest NewApproval(TimeSpan lifetime)
	{
		DateTime requestedAt = DateTime.UtcNow;
		return new WorkflowApprovalRequest
		{
			ApprovalId = Guid.NewGuid().ToString("N"),
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			TaskScheduledId = 3,
			GroupName = "operations",
			Description = "Restart the core router",
			RequestedAt = requestedAt,
			ExpiresAt = requestedAt + lifetime,
		};
	}

	private static WorkflowStoreCheckpoint Checkpoint(WorkflowStoreApprovalChanges? changes, WorkflowStatus status = WorkflowStatus.Running)
		=> new()
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			ExecutionCreatedAt = DateTime.UtcNow,
			LockToken = "token",
			NewHistoryEvents = [],
			ConsumedMessageIds = [],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			Approvals = changes,
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
				Name = "TestWorkflow",
				Status = status,
				CreatedTime = DateTime.UtcNow,
				LastUpdatedTime = DateTime.UtcNow,
			},
		};
}
