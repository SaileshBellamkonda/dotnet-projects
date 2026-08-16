// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises reviving a finished instance: which message revives which status, what
/// <see cref="IWorkflowMessageTransport.CanReviveForRerun"/> promises about a request to run again, and that a rewind
/// still reaches failed instances only. The cases about running again are skipped for a store that does not claim it.
/// </summary>
public abstract partial class WorkflowStoreConformanceTests
{
	private const string RERUN_PAYLOAD = """{"eventType":"ExecutionRerun"}""";
	private const string REWIND_PAYLOAD = """{"eventType":"ExecutionRewound"}""";

	/// <summary>More messages than a provider is likely to hand over in one claim of a running instance.</summary>
	private const int DEAD_LETTER_COUNT = 120;

	/// <summary>A request to run again revives a finished instance, and the claim delivers everything it was sent, dead letters included.</summary>
	/// <param name="status">The status the instance finished with.</param>
	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[InlineData(WorkflowStatus.Terminated)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ARequestToRunAgain_ClaimsAFinishedInstanceWithEveryDeadLetter(WorkflowStatus status)
	{
		RequireRerunSupport();
		(string instanceId, _, _) = await FinishInstanceAsync(status).ConfigureAwait(false);
		await Store.SendMessagesAsync(
			[.. Enumerable.Range(0, DEAD_LETTER_COUNT).Select(_ => new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" })],
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		await AssertNothingClaimableAsync().ConfigureAwait(false);

		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);

		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		Assert.Equal(DEAD_LETTER_COUNT + 1, claim.Messages.Count);
		Assert.Single(claim.Messages, message => string.Equals(message.Payload, RERUN_PAYLOAD, StringComparison.Ordinal));
	}

	/// <summary>A canceled instance cannot be run again, so its inbox dead-letters the request.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ARequestToRunAgain_LeavesACanceledInstanceUnclaimable()
	{
		RequireRerunSupport();
		(string instanceId, _, _) = await FinishInstanceAsync(WorkflowStatus.Canceled).ConfigureAwait(false);

		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);

		await AssertNothingClaimableAsync().ConfigureAwait(false);
	}

	/// <summary>A rewind revives a failed instance only.</summary>
	/// <param name="status">The status the instance finished with.</param>
	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Terminated)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ARewind_LeavesACompletedOrTerminatedInstanceUnclaimable(WorkflowStatus status)
	{
		(string instanceId, _, _) = await FinishInstanceAsync(status).ConfigureAwait(false);

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = REWIND_PAYLOAD, RevivesTerminalInstance = true }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		await AssertNothingClaimableAsync().ConfigureAwait(false);
	}

	/// <summary>An ordinary message arriving after a request that revives an instance does not take the revival away.</summary>
	/// <param name="rewind">Whether the revival is a rewind rather than a request to run again.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ALaterOrdinaryMessage_LeavesARevivalWaiting(bool rewind)
	{
		RequireRerunSupport();
		(string instanceId, _, _) = await FinishInstanceAsync(WorkflowStatus.Failed).ConfigureAwait(false);
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage
			{
				TargetInstanceId = instanceId,
				Payload = rewind ? REWIND_PAYLOAD : RERUN_PAYLOAD,
				RevivesTerminalInstance = rewind,
				RevivesForRerun = !rewind,
			}],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		await PokeAsync(instanceId).ConfigureAwait(false);

		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		Assert.Equal(2, claim.Messages.Count);
	}

	/// <summary>A step that answers late, after a request to run again, does not take the revival away.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStepAsync_ALateResponse_LeavesARequestToRunAgainWaiting()
	{
		RequireRerunSupport();
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim first = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, first.LockToken,
			consumedMessageIds: [.. first.Messages.Select(m => m.MessageId)],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }],
			status: WorkflowStatus.Failed), TestContext.Current.CancellationToken).ConfigureAwait(false);
		StepClaim? step = await Store.TryClaimStepAsync(_workWait, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(step);
		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);

		await Store.CompleteStepAsync(
			new StepCompletion
			{
				MessageId = step.MessageId,
				LockToken = step.LockToken,
				Response = new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepCompleted"}""" },
			},
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		Assert.Equal(2, claim.Messages.Count);
	}

	/// <summary>The new execution a run again creates is published with everything it decided.</summary>
	/// <param name="status">The status the execution run again finished with.</param>
	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[InlineData(WorkflowStatus.Terminated)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ContinuedFromAFinishedExecution_PublishesEverythingTheNewOneDecided(WorkflowStatus status)
	{
		RequireRerunSupport();
		(string instanceId, _, _) = await FinishInstanceAsync(status).ConfigureAwait(false);
		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		string newExecutionId = Guid.NewGuid().ToString("N");
		WorkflowApprovalRequest? approval = Store is IWorkflowApprovalStore ? BuildApproval(instanceId, newExecutionId) : null;

		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(
			instanceId, newExecutionId, DateTime.UtcNow, claim.LockToken,
			newHistoryEvents: [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"ExecutionStarted"}""" }],
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			workflowMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			timerMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"TimerFired"}""" }],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }],
			continuedFrom: new PriorWorkflowExecution { ExecutionId = claim.ExecutionId, ExecutionCreatedAt = claim.ExecutionCreatedAt });
		await Store.CheckpointWorkflowAsync(
			approval is null ? checkpoint : checkpoint with { Approvals = new WorkflowStoreApprovalChanges { Opened = [BuildOpening(approval)], Closed = [] } },
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(newExecutionId, state.Instance.ExecutionId);
		Assert.Equal(WorkflowStatus.Running, state.Status);
		Assert.Single(await Store.GetHistoryEventsAsync(instanceId, newExecutionId, TestContext.Current.CancellationToken).ConfigureAwait(false));

		StepClaim? step = await Store.TryClaimStepAsync(_workWait, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(step);
		Assert.Equal(newExecutionId, step.ExecutionId);

		WorkflowClaim next = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		Assert.Equal(2, next.Messages.Count);

		if (approval is not null)
		{
			WorkflowApproval? opened = await ((IWorkflowApprovalStore)Store).GetApprovalAsync(approval.ApprovalId, TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.Equal(WorkflowApprovalStatus.Pending, opened?.Status);
		}
	}

	/// <summary>A refused request is consumed by a checkpoint that publishes nothing, which leaves the instance as it was.</summary>
	/// <param name="status">The status the instance finished with.</param>
	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[InlineData(WorkflowStatus.Terminated)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_WithNoState_OnARevivedInstance_OnlyConsumesMessages(WorkflowStatus status)
	{
		RequireRerunSupport();
		(string instanceId, string executionId, _) = await FinishInstanceAsync(status).ConfigureAwait(false);
		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);

		await ConsumeOnlyAsync(claim).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(executionId, state.Instance.ExecutionId);
		Assert.Equal(status, state.Status);
		Assert.Empty(await Store.GetHistoryEventsAsync(instanceId, executionId, TestContext.Current.CancellationToken).ConfigureAwait(false));
		await AssertNothingClaimableAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// A checkpoint that records history and publishes no state, as the engine's does when it refuses a request claimed with
	/// other messages, leaves what the finished execution published, its custom status included.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_WithHistoryButNoState_OnARevivedInstance_KeepsWhatItPublished()
	{
		RequireRerunSupport();
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim started = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		WorkflowStoreCheckpoint finishing = BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, started.LockToken,
			consumedMessageIds: [.. started.Messages.Select(message => message.MessageId)],
			status: WorkflowStatus.Completed);
		await Store.CheckpointWorkflowAsync(
			finishing with { State = finishing.State! with { CustomStatus = "\"settled\"" } },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		WorkflowStoreCheckpoint refused = BuildCheckpoint(
			claim.InstanceId, claim.ExecutionId, claim.ExecutionCreatedAt, claim.LockToken,
			newHistoryEvents: [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"EventRaised"}""" }],
			consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)]);

		await Store.CheckpointWorkflowAsync(refused with { State = null }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Equal("\"settled\"", state.CustomStatus);
		Assert.Single(await Store.GetHistoryEventsAsync(instanceId, executionId, TestContext.Current.CancellationToken).ConfigureAwait(false));
		await AssertNothingClaimableAsync().ConfigureAwait(false);
	}

	/// <summary>A request that arrives while the instance is claimed is not lost when that claim leaves the instance finished.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_KeepsARequestToRunAgainThatArrivedWhileClaimed()
	{
		RequireRerunSupport();
		(string instanceId, _, _) = await FinishInstanceAsync(WorkflowStatus.Completed).ConfigureAwait(false);
		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);

		await ConsumeOnlyAsync(claim).ConfigureAwait(false);

		WorkflowClaim next = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		Assert.Single(next.Messages);
	}

	/// <summary>A finished instance with a request to run again still waiting is not purged; once the request is consumed it is.</summary>
	/// <param name="status">The status the instance finished with.</param>
	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[InlineData(WorkflowStatus.Terminated)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PurgeInstancesAsync_KeepsAnInstanceWithARequestToRunAgainWaiting(WorkflowStatus status)
	{
		RequireRerunSupport();
		(string instanceId, _, _) = await FinishInstanceAsync(status).ConfigureAwait(false);
		await AskToRunAgainAsync(instanceId).ConfigureAwait(false);
		WorkflowPurgeFilter filter = new() { CreatedTimeFrom = DateTime.UnixEpoch, RuntimeStatus = [status], InstanceIds = [instanceId] };

		WorkflowPurgeResult waiting = await Store.PurgeInstancesAsync(filter, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, waiting.DeletedInstanceCount);
		await ConsumeOnlyAsync(await ClaimInstanceAsync(instanceId).ConfigureAwait(false)).ConfigureAwait(false);
		WorkflowPurgeResult consumed = await Store.PurgeInstancesAsync(filter, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(1, consumed.DeletedInstanceCount);
	}

	private void RequireRerunSupport()
		=> Assert.SkipUnless(Store.CanReviveForRerun, "The store does not deliver a request to run a finished instance again.");

	/// <summary>Creates an instance and finishes it with the status in the checkpoint of its first turn.</summary>
	private async Task<(string InstanceId, string ExecutionId, DateTime ExecutionCreatedAt)> FinishInstanceAsync(WorkflowStatus status)
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		await CheckpointNextTurnAsync(instanceId, executionId, executionCreatedAt, status: status).ConfigureAwait(false);
		return (instanceId, executionId, executionCreatedAt);
	}

	private Task AskToRunAgainAsync(string instanceId)
		=> Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = RERUN_PAYLOAD, RevivesForRerun = true }],
			TestContext.Current.CancellationToken);

	/// <summary>Checkpoints a claim the way the engine does when it refuses a request: the messages are consumed and nothing is published.</summary>
	private Task ConsumeOnlyAsync(WorkflowClaim claim)
	{
		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(
			claim.InstanceId, claim.ExecutionId, claim.ExecutionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)]);

		return Store.CheckpointWorkflowAsync(checkpoint with { State = null }, TestContext.Current.CancellationToken);
	}

	private async Task AssertNothingClaimableAsync()
		=> Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, _noWorkWait, TestContext.Current.CancellationToken).ConfigureAwait(false));
}
