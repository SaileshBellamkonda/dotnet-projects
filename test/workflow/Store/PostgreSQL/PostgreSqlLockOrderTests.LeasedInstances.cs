// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLockOrderTests
{
	#region Leased instances

	/// <summary>
	/// A message sent to a claimed instance leaves its visibility at the lease expiry, so that it stays out of the range the
	/// claim index is scanned over, and the checkpoint that releases the claim reveals it again from its inbox.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessages_ToALeasedInstance_KeepsItsVisibilityAtTheLeaseExpiryUntilTheCheckpoint()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"leased-{Guid.NewGuid():N}";
		WorkflowClaim claim = await CreateAndClaimAsync(instanceId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		Visibility leased = await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true);
		DateTime sentAt = PastInstant();

		await Store.SendMessagesAsync([EventMessage(instanceId, sentAt)], ct).ConfigureAwait(true);

		Visibility afterSend = await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true);
		Assert.Equal(leased.VisibleAt, afterSend.VisibleAt);
		Assert.Equal(sentAt, afterSend.PendingAt);
		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), ct).ConfigureAwait(true));

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(claim, workflowMessages: [], stepMessages: [], customStatus: null), ct).ConfigureAwait(true);

		Assert.Equal(sentAt, (await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true)).VisibleAt);
		WorkflowClaim? next = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), ct).ConfigureAwait(true);
		Assert.Equal(instanceId, next?.InstanceId);
	}

	/// <summary>The same rule for a message another instance's checkpoint queues to a claimed instance.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_MessagingALeasedInstance_KeepsItsVisibilityAtTheLeaseExpiry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string targetId = $"leased-target-{Guid.NewGuid():N}";
		_ = await CreateAndClaimAsync(targetId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		Visibility leased = await ReadVisibilityAsync(targetId, ct).ConfigureAwait(true);
		WorkflowClaim sender = await CreateAndClaimAsync($"leased-sender-{Guid.NewGuid():N}", WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		DateTime sentAt = PastInstant();

		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(sender, workflowMessages: [EventMessage(targetId, sentAt)], stepMessages: [], customStatus: null),
			ct).ConfigureAwait(true);

		Visibility after = await ReadVisibilityAsync(targetId, ct).ConfigureAwait(true);
		Assert.Equal(leased.VisibleAt, after.VisibleAt);
		Assert.Equal(sentAt, after.PendingAt);
	}

	/// <summary>The same rule for the decision an approval resolution queues to the instance that asked while it is claimed.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ResolveApproval_OfALeasedInstance_KeepsItsVisibilityAtTheLeaseExpiry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = $"leased-approval-{Guid.NewGuid():N}";
		string approvalId = Guid.NewGuid().ToString("N");
		WorkflowClaim opening = await CreateAndClaimAsync(instanceId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		DateTime expiresAt = DateTime.UtcNow.AddHours(1);

		await Store.CheckpointWorkflowAsync(
			BuildCheckpoint(opening, workflowMessages: [], stepMessages: [], customStatus: null) with
			{
				Approvals = new WorkflowStoreApprovalChanges
				{
					Opened =
					[
						new WorkflowStoreApprovalOpening
						{
							Approval = new WorkflowApprovalRequest
							{
								ApprovalId = approvalId,
								InstanceId = instanceId,
								ExecutionId = opening.ExecutionId,
								TaskScheduledId = 0,
								GroupName = "operations",
								Description = "Visibility test approval",
								RequestedAt = DateTime.UtcNow,
								ExpiresAt = expiresAt,
							},
							TimeoutMessage = EventMessage(instanceId, expiresAt),
						},
					],
					Closed = [],
				},
			},
			ct).ConfigureAwait(true);
		await Store.SendMessagesAsync([EventMessage(instanceId, PastInstant())], ct).ConfigureAwait(true);
		_ = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(CLAIM_TIMEOUT_SECONDS), ct).ConfigureAwait(true);
		Visibility leased = await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true);

		WorkflowApprovalResolveResult resolved = await ((IWorkflowApprovalStore)_store!).ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approvalId,
				Result = new ApprovalResult(ApprovalDecision.Approve),
				Message = EventMessage(instanceId, PastInstant()),
			},
			ct).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalResolveResult.Accepted, resolved);
		Assert.Equal(leased.VisibleAt, (await ReadVisibilityAsync(instanceId, ct).ConfigureAwait(true)).VisibleAt);
	}

	/// <summary>A checkpoint that carries no lock token is refused as a lost lease, even against an instance nobody has claimed.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_WithANullLockToken_IsRefusedAsALostLease()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CreateWorkflowRequest request = NewCreateRequest($"unclaimed-{Guid.NewGuid():N}");
		await Store.CreateWorkflowAsync(request, ct).ConfigureAwait(true);

		// The store's checkpoint always carries a token, so the procedure is called directly: the four identity arguments, the
		// NULL token, and NULL for each of the other 32 arguments that have no default.
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			$"CALL workflow.sp_checkpoint_workflow(@hub, @id, @execution, @created, NULL{string.Concat(Enumerable.Repeat(", NULL", 32))})");
		await using (command.ConfigureAwait(true))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", request.InstanceId);
			_ = command.Parameters.AddWithValue("execution", request.ExecutionId);
			_ = command.Parameters.AddWithValue("created", request.ExecutionCreatedAt);

			PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);

			Assert.Equal("DT001", refused.SqlState);
		}
	}

	/// <summary>A checkpoint consumes only messages of its own instance: an id of another instance's message fails the call, which applies nothing.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_ConsumingAnotherInstancesMessage_FailsAndDeletesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string ownId = $"consume-own-{Guid.NewGuid():N}";
		string otherId = $"consume-other-{Guid.NewGuid():N}";
		WorkflowClaim claim = await CreateAndClaimAsync(ownId, WorkflowWorkItemKind.Workflow, ct).ConfigureAwait(true);
		await Store.CreateWorkflowAsync(NewCreateRequest(otherId), ct).ConfigureAwait(true);
		string foreignMessageId = (await ScalarStringAsync(
			"SELECT message_id::text FROM workflow.messages WHERE hub = @hub AND target_instance_id = @id", otherId, ct).ConfigureAwait(true))!;
		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(claim, workflowMessages: [], stepMessages: [], customStatus: null);

		WorkflowStoreException failed = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => Store.CheckpointWorkflowAsync(
			checkpoint with { ConsumedMessageIds = [.. checkpoint.ConsumedMessageIds, foreignMessageId] },
			ct)).ConfigureAwait(true);

		Assert.Equal("22023", failed.ProviderErrorCode);
		const string COUNT = "SELECT COUNT(*) FROM workflow.messages WHERE hub = @hub AND target_instance_id = @id";
		Assert.Equal(1L, await CountAsync(COUNT, otherId, ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountAsync(COUNT, ownId, ct).ConfigureAwait(true));
	}

	#endregion
}
