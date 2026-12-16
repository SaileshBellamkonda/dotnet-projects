// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// Starting a sub-workflow under a caller-chosen id is a creation like <see cref="IWorkflowStore.CreateWorkflowAsync"/>,
	/// whichever way its start message arrives (a checkpoint's bootstrap, a send's bootstrap): what was sent to the id
	/// before it existed and is already due must not reach the new instance, so its first claim holds the start message
	/// and nothing else.
	/// </summary>
	/// <param name="viaCheckpoint">Whether the start arrives in the checkpoint of a claimed instance rather than in a send.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartingASubWorkflow_AfterAMessageSentToTheNotYetExistingInstance_ClaimsOnlyTheStartMessage(bool viaCheckpoint)
	{
		// The message is queued all the same and is older than the start message, so a claim delivers it ahead of the
		// start: the first message of a new instance must be its start.
		CancellationToken ct = TestContext.Current.CancellationToken;
		Func<IReadOnlyList<WorkflowOutboundMessage>, Task> deliver = await StartDeliveryAsync(viaCheckpoint).ConfigureAwait(false);
		string targetInstanceId = NewInstanceId();

		await Store.SendMessagesAsync([QueuedEvent(targetInstanceId, "stray")], ct).ConfigureAwait(false);
		await deliver([SubWorkflowStart(targetInstanceId, DateTime.UtcNow)]).ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(targetInstanceId, claim.InstanceId);
		Assert.Contains("ExecutionStarted", Assert.Single(claim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// A message that falls due only after the sub-workflow has started stays queued and is delivered after the start
	/// message, as it would be to an instance that already existed.
	/// </summary>
	/// <param name="viaCheckpoint">Whether the start arrives in the checkpoint of a claimed instance rather than in a send.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartingASubWorkflow_AfterAMessageDueLaterSentToTheNotYetExistingInstance_DeliversItAfterTheStartMessage(bool viaCheckpoint)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TimeSpan delay = TimeSpan.FromSeconds(4);
		DateTime executionCreatedAt = DateTime.UtcNow;
		Func<IReadOnlyList<WorkflowOutboundMessage>, Task> deliver = await StartDeliveryAsync(viaCheckpoint).ConfigureAwait(false);
		string targetInstanceId = NewInstanceId();

		await Store.SendMessagesAsync([QueuedEvent(targetInstanceId, "later", DateTime.UtcNow + delay)], ct).ConfigureAwait(false);
		await deliver([SubWorkflowStart(targetInstanceId, executionCreatedAt)]).ConfigureAwait(false);

		WorkflowClaim startClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(1), ct).ConfigureAwait(false))!;
		Assert.Contains("ExecutionStarted", Assert.Single(startClaim.Messages).Payload, StringComparison.Ordinal);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			targetInstanceId, startClaim.ExecutionId, executionCreatedAt, startClaim.LockToken,
			consumedMessageIds: [.. startClaim.Messages.Select(m => m.MessageId)]), ct).ConfigureAwait(false);

		// Claimable again only once the held message falls due, so this waits for it.
		WorkflowClaim? laterClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, delay + TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(laterClaim);
		Assert.Equal(targetInstanceId, laterClaim.InstanceId);
		Assert.Contains("\"later\"", Assert.Single(laterClaim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// A start message whose bootstrap finds the instance already there creates nothing, so it removes nothing: what
	/// was queued for the instance is still delivered.
	/// </summary>
	/// <param name="viaCheckpoint">Whether the start arrives in the checkpoint of a claimed instance rather than in a send.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartingASubWorkflow_UnderAnIdThatAlreadyHasAnInstance_LeavesWhatIsQueuedForItAlone(bool viaCheckpoint)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		Func<IReadOnlyList<WorkflowOutboundMessage>, Task> deliver = await StartDeliveryAsync(viaCheckpoint).ConfigureAwait(false);
		(string instanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		await Store.SendMessagesAsync([QueuedEvent(instanceId, "kept")], ct).ConfigureAwait(false);

		// The start message of this call is a duplicate: it waits with the others.
		await deliver([SubWorkflowStart(instanceId, DateTime.UtcNow)]).ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Equal(3, claim.Messages.Count);
		Assert.Contains(claim.Messages, m => m.Payload.Contains("\"kept\"", StringComparison.Ordinal));
	}

	/// <summary>
	/// An entity is created from the bootstrap of the first message that reaches it, and that first message is a
	/// signal, not a start: whatever already waits for its id stays queued.
	/// </summary>
	/// <param name="viaCheckpoint">Whether the signal that creates the entity arrives in the checkpoint of a claimed instance rather than in a send.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreatingAnEntityFromABootstrap_LeavesWhatWaitsForItsIdQueued(bool viaCheckpoint)
	{
		// A checkpoint queues a message to an entity it has no row for as it is, where a send skips it: that is how a
		// message comes to wait for an entity that does not exist yet.
		CancellationToken ct = TestContext.Current.CancellationToken;
		Func<IReadOnlyList<WorkflowOutboundMessage>, Task> queueWaiting = await StartDeliveryAsync(viaCheckpoint: true).ConfigureAwait(false);
		Func<IReadOnlyList<WorkflowOutboundMessage>, Task> deliver = await StartDeliveryAsync(viaCheckpoint).ConfigureAwait(false);
		string entityId = EntityInstanceId.Format("conformance", Guid.NewGuid().ToString("N"));

		await queueWaiting([QueuedEvent(entityId, "waiting")]).ConfigureAwait(false);
		await deliver(
			[
				QueuedEvent(entityId, "signal") with
				{
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap
					{
						ExecutionId = Guid.NewGuid().ToString("N"),
						ExecutionCreatedAt = DateTime.UtcNow,
						Name = "conformance",
						Version = string.Empty,
					},
				},
			]).ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(entityId, claim.InstanceId);
		Assert.Equal(2, claim.Messages.Count);
		Assert.Contains(claim.Messages, m => m.Payload.Contains("\"waiting\"", StringComparison.Ordinal));
	}

	/// <summary>
	/// Two start messages for one new id in one call create one instance, and only what is due before the earlier of
	/// the two starts is removed: a message due between them is still delivered.
	/// </summary>
	/// <param name="viaCheckpoint">Whether the starts arrive in the checkpoint of a claimed instance rather than in a send.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartingASubWorkflowTwiceInOneCall_RemovesOnlyWhatIsDueBeforeTheEarlierStart(bool viaCheckpoint)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		DateTime executionCreatedAt = DateTime.UtcNow;
		Func<IReadOnlyList<WorkflowOutboundMessage>, Task> deliver = await StartDeliveryAsync(viaCheckpoint).ConfigureAwait(false);
		string targetInstanceId = NewInstanceId();

		await Store.SendMessagesAsync(
			[
				QueuedEvent(targetInstanceId, "due"),
				QueuedEvent(targetInstanceId, "between", DateTime.UtcNow.AddSeconds(3)),
			],
			ct).ConfigureAwait(false);
		await deliver(
			[
				SubWorkflowStart(targetInstanceId, executionCreatedAt),
				SubWorkflowStart(targetInstanceId, executionCreatedAt, DateTime.UtcNow.AddSeconds(6)),
			]).ConfigureAwait(false);

		// What was due before the earlier start is gone and the start comes first. The rest is not due yet.
		WorkflowClaim startClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(1), ct).ConfigureAwait(false))!;
		Assert.Contains("ExecutionStarted", startClaim.Messages[0].Payload, StringComparison.Ordinal);
		Assert.DoesNotContain(startClaim.Messages, m => m.Payload.Contains("\"due\"", StringComparison.Ordinal));

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			targetInstanceId, startClaim.ExecutionId, executionCreatedAt, startClaim.LockToken,
			consumedMessageIds: [.. startClaim.Messages.Select(m => m.MessageId)]), ct).ConfigureAwait(false);

		// The message due between the two starts is delivered when it falls due, ahead of the second start.
		WorkflowClaim? betweenClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(8), ct).ConfigureAwait(false);

		Assert.NotNull(betweenClaim);
		Assert.Equal(targetInstanceId, betweenClaim.InstanceId);
		Assert.Contains("\"between\"", betweenClaim.Messages[0].Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// Prepares the delivery of messages the way a sub-workflow's start reaches the store: in the checkpoint of an
	/// instance this method has created and claimed, or in a send.
	/// </summary>
	/// <param name="viaCheckpoint">Whether the messages are delivered in a checkpoint rather than in a send.</param>
	/// <returns>The delivery, to be called with the messages once what has to be queued before them is.</returns>
	private async Task<Func<IReadOnlyList<WorkflowOutboundMessage>, Task>> StartDeliveryAsync(bool viaCheckpoint)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		if (!viaCheckpoint)
		{
			return messages => Store.SendMessagesAsync(messages, ct);
		}

		// Created and claimed now, before anything else exists, so that this claim is the instance's own and nothing else is claimed.
		(string senderInstanceId, string senderExecutionId, DateTime senderExecutionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim senderClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false))!;

		return messages => Store.CheckpointWorkflowAsync(BuildCheckpoint(
			senderInstanceId, senderExecutionId, senderExecutionCreatedAt, senderClaim.LockToken,
			consumedMessageIds: [.. senderClaim.Messages.Select(m => m.MessageId)],
			workflowMessages: messages), ct);
	}

	/// <summary>Builds a raised event for an instance, with no bootstrap, that falls due at <paramref name="availableAt"/> (at once when <see langword="null"/>).</summary>
	private static WorkflowOutboundMessage QueuedEvent(string targetInstanceId, string name, DateTime? availableAt = null) => new()
	{
		TargetInstanceId = targetInstanceId,
		Payload = $$"""{"eventType":"EventRaised","name":"{{name}}"}""",
		AvailableAt = availableAt,
	};

	/// <summary>Builds the start message of a sub-workflow, with the bootstrap that creates the instance it is addressed to.</summary>
	private static WorkflowOutboundMessage SubWorkflowStart(string targetInstanceId, DateTime executionCreatedAt, DateTime? availableAt = null) => new()
	{
		TargetInstanceId = targetInstanceId,
		Payload = """{"eventType":"ExecutionStarted"}""",
		AvailableAt = availableAt,
		TargetInstanceBootstrap = new WorkflowInstanceBootstrap
		{
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = executionCreatedAt,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
		},
	};
}
