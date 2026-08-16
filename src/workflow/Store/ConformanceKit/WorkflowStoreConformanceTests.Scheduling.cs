// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// Tags attached at creation must be both readable back off the instance's own state and queryable through
	/// <see cref="WorkflowQuery.Tags"/>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_WithTags_TagsAreReadableAndQueryable()
	{
		string instanceId = NewInstanceId();
		Dictionary<string, string> tags = new(StringComparer.Ordinal) { ["env"] = "prod", ["team"] = "payments" };

		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			Tags = tags,
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(tags, state?.Tags);

		WorkflowQueryResult matching = await Store.QueryAsync(
			new WorkflowQuery { Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod" } },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Contains(matching.Instances, i => i.Instance.InstanceId == instanceId);

		WorkflowQueryResult nonMatching = await Store.QueryAsync(
			new WorkflowQuery { Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "staging" } },
			TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.DoesNotContain(nonMatching.Instances, i => i.Instance.InstanceId == instanceId);
	}

	/// <summary>
	/// An instance created with a future <see cref="CreateWorkflowRequest.ScheduledStartTime"/> must not be
	/// claimable until that instant passes.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_WithAFutureScheduledStart_IsNotClaimableYet()
	{
		string instanceId = NewInstanceId();

		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			ScheduledStartTime = DateTime.UtcNow.AddHours(1),
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(claim);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state?.ScheduledStartTime);
	}

	/// <summary>
	/// A message sent to an instance before its scheduled start time must not pull it forward into claimability --
	/// the deferred start is held until it genuinely arrives.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ToAScheduledInstanceBeforeItsStartTime_LeavesItUnclaimable()
	{
		string instanceId = NewInstanceId();

		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			ScheduledStartTime = DateTime.UtcNow.AddHours(1),
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Null(claim);
	}

	/// <summary>
	/// Replacing a terminal instance (via <see cref="CreateWorkflowRequest.DedupeStatuses"/>) must remove any
	/// scheduled step message left outstanding from the execution it replaces -- otherwise the stale step would
	/// complete against, or simply outlive, an instance that has moved on to a brand-new execution.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_ReplacingATerminalInstance_RemovesItsStaleStepMessages()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }],
			status: WorkflowStatus.Failed), TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [WorkflowStatus.Failed],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimStepAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// Replacing an instance whose <see cref="CreateWorkflowRequest.DedupeStatuses"/> names a non-terminal status
	/// must be rejected outright, without touching the existing instance.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_WithANonTerminalDedupeStatus_ThrowsAndLeavesTheExistingInstanceUnchanged()
	{
		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<InvalidDedupeStatusException>(() => Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [WorkflowStatus.Running],
		}, TestContext.Current.CancellationToken)).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(executionId, state?.Instance.ExecutionId);
	}

	/// <summary>
	/// A message sent to an id nobody has created yet must not carry over into the instance created under that id
	/// later: the new instance's first claim holds its start message and nothing else.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_AfterAMessageSentToTheNotYetExistingInstance_ClaimsOnlyTheStartMessage()
	{
		// An early or misaddressed message is queued all the same. It is older than the start message, so a claim
		// would deliver it ahead of that message, and a new instance is meant to open with its start.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = NewInstanceId();

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }],
			ct).ConfigureAwait(false);
		await CreateInstanceAsync(instanceId).ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Contains("ExecutionStarted", Assert.Single(claim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// The same holds for an entity-shaped id, where a store never queues a message that carries no bootstrap for an
	/// entity it has no row for: whatever the route, the entity's first claim holds its start message and nothing else.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_AfterAMessageSentToTheNotYetExistingEntity_ClaimsOnlyTheStartMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string entityId = EntityInstanceId.Format("conformance", Guid.NewGuid().ToString("N"));

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = entityId, Payload = """{"eventType":"EventRaised"}""" }],
			ct).ConfigureAwait(false);
		await CreateInstanceAsync(entityId).ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(entityId, claim.InstanceId);
		Assert.Contains("ExecutionStarted", Assert.Single(claim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// A message that falls due only after the instance has started is not the message that blocks the start, so it
	/// stays queued and is delivered after the start message, as it would be to an instance that already existed.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_AfterAMessageDueLaterSentToTheNotYetExistingInstance_DeliversItAfterTheStartMessage()
	{
		// A delayed signal to an id that is created before it falls due is legitimate send-then-create. Only what
		// is already due when the instance is created can sort ahead of its start message.
		CancellationToken ct = TestContext.Current.CancellationToken;
		TimeSpan delay = TimeSpan.FromSeconds(4);
		string instanceId = NewInstanceId();

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""", AvailableAt = DateTime.UtcNow + delay }],
			ct).ConfigureAwait(false);
		(_, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync(instanceId).ConfigureAwait(false);

		WorkflowClaim startClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(1), ct).ConfigureAwait(false))!;
		Assert.Contains("ExecutionStarted", Assert.Single(startClaim.Messages).Payload, StringComparison.Ordinal);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, startClaim.LockToken,
			consumedMessageIds: [.. startClaim.Messages.Select(m => m.MessageId)]), ct).ConfigureAwait(false);

		// Claimable again only once the held message falls due, so this waits for it.
		WorkflowClaim? laterClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, delay + TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(laterClaim);
		Assert.Equal(instanceId, laterClaim.InstanceId);
		Assert.Contains("EventRaised", Assert.Single(laterClaim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// An instance created with a scheduled start holds its start message back until then, so a message that falls due
	/// before that instant is just as able to sort ahead of it as one that is already due, and must not survive the
	/// creation either.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_WithAScheduledStart_DropsAMessageThatFallsDueBeforeIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = NewInstanceId();
		DateTime scheduledStart = DateTime.UtcNow.AddSeconds(3);

		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""", AvailableAt = DateTime.UtcNow.AddSeconds(1) }],
			ct).ConfigureAwait(false);
		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			ScheduledStartTime = scheduledStart,
			DedupeStatuses = [],
		}, ct).ConfigureAwait(false);

		// Not claimable before the scheduled start, so this waits for it.
		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Contains("ExecutionStarted", Assert.Single(claim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// Creating an instance removes only what was queued for its own id: the messages already waiting in the inbox of
	/// another instance are still delivered to it.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_UnderAFreshId_LeavesTheQueuedMessagesOfOtherInstancesAlone()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string firstInstanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = firstInstanceId, Payload = """{"eventType":"EventRaised"}""" }],
			ct).ConfigureAwait(false);
		(string secondInstanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);

		// Claimed oldest first: the first instance became claimable before the second one was created.
		WorkflowClaim? firstClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
		WorkflowClaim? secondClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(firstClaim);
		Assert.Equal(firstInstanceId, firstClaim.InstanceId);
		Assert.Equal(2, firstClaim.Messages.Count);
		Assert.NotNull(secondClaim);
		Assert.Equal(secondInstanceId, secondClaim.InstanceId);
		Assert.Contains("ExecutionStarted", Assert.Single(secondClaim.Messages).Payload, StringComparison.Ordinal);
	}

	/// <summary>
	/// A message to an id that is never created does not disturb an unrelated instance: that instance is claimed
	/// with its start message alone, and nothing else is ever claimable.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_ToAnInstanceNobodyCreates_LeavesAnUnrelatedInstanceAlone()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await Store.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = NewInstanceId(), Payload = """{"eventType":"EventRaised"}""" }],
			ct).ConfigureAwait(false);
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);

		WorkflowClaim? claim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Contains("ExecutionStarted", Assert.Single(claim.Messages).Payload, StringComparison.Ordinal);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)]), ct).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), ct).ConfigureAwait(false));
	}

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
