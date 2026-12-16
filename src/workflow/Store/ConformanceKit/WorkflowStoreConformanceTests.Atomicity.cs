// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Conformance;

public abstract partial class WorkflowStoreConformanceTests
{
	/// <summary>
	/// A single checkpoint call must land history events, the state transition, consumed-message deletion, and an
	/// outbound message to another instance together — the second instance's claim surfacing the new message proves
	/// all of it committed as one unit, not just the pieces this test reads back directly.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_AppliesHistoryStateAndMessages_Atomically()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		// The target instance already exists (created up front) — this test's focus is the checkpoint's own
		// atomicity. See CheckpointWorkflowAsync_WithTargetInstanceBootstrap_CreatesAndDeliversToTheNewInstance
		// below for the case where the target doesn't exist yet.
		(string targetInstanceId, _, _) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim targetStartClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.ReleaseWorkflowAsync(targetStartClaim.InstanceId, targetStartClaim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			newHistoryEvents: [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"TurnStarted"}""" }],
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			workflowMessages: [new WorkflowOutboundMessage { TargetInstanceId = targetInstanceId, Payload = """{"eventType":"EventRaised"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		IReadOnlyList<WorkflowHistoryEnvelope> history = await Store.GetHistoryEventsAsync(instanceId, executionId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Single(history);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(WorkflowStatus.Running, state.Status);

		// The consumed start message is gone; the second claim should surface the new workflow message
		// this checkpoint sent to a different instance, proving both sides of the checkpoint landed together.
		WorkflowClaim? targetClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(targetClaim);
		Assert.Equal(targetInstanceId, targetClaim.InstanceId);
		Assert.Contains(targetClaim.Messages, m => m.Payload.Contains("EventRaised", StringComparison.Ordinal));
	}

	/// <summary>
	/// A workflow started without a version records none on its start event, so every checkpoint of it carries a state
	/// whose <see cref="WorkflowSnapshot.Version"/> is <see langword="null"/>. The store takes it, as it took the empty
	/// version the instance was created with.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_OfAStateWithoutAVersion_IsStored()
	{
		string instanceId = NewInstanceId();
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = DateTime.UtcNow;
		await Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "ConformanceTestWorkflow",
			Version = string.Empty,
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			status: WorkflowStatus.Completed);

		await Store.CheckpointWorkflowAsync(checkpoint with { State = checkpoint.State! with { Version = null } }, TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(state);
		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.True(string.IsNullOrEmpty(state.Version), $"The store reports the version '{state.Version}'.");
	}

	/// <summary>
	/// A checkpoint targeting an instance that doesn't exist yet must create it via <c>TargetInstanceBootstrap</c>
	/// and deliver the message in the same atomic step — the only way a sub-workflow's first message can ever
	/// arrive, since a claim only ever discovers instances that already have a durable record. The new instance is hidden
	/// exactly when the bootstrap says so.
	/// </summary>
	/// <param name="isHidden">The flag the bootstrap carries.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_WithTargetInstanceBootstrap_CreatesAndDeliversToTheNewInstance(bool isHidden)
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		string targetInstanceId = NewInstanceId();
		string targetExecutionId = Guid.NewGuid().ToString("N");
		DateTime targetExecutionCreatedAt = DateTime.UtcNow;

		// The target instance has never been created — this is exactly how a sub-workflow's first message is
		// delivered: through the same generic workflow-message list as any other
		// message, with no separate creation call. Without TargetInstanceBootstrap, this message would be
		// enqueued but permanently unclaimable, since a claim only ever discovers instances that already have a
		// durable record.
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			workflowMessages:
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = targetInstanceId,
					Payload = """{"eventType":"ExecutionStarted"}""",
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap
					{
						ExecutionId = targetExecutionId,
						ExecutionCreatedAt = targetExecutionCreatedAt,
						Name = "ConformanceTestWorkflow",
						Version = "1.0",
						IsHidden = isHidden,
					},
				},
			]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? targetState = await Store.GetWorkflowStateAsync(targetInstanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(targetState);
		Assert.Equal(targetExecutionId, targetState.Instance.ExecutionId);
		Assert.Equal(WorkflowStatus.Pending, targetState.Status);
		Assert.Equal(isHidden, targetState.IsHidden);

		WorkflowClaim? targetClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(targetClaim);
		Assert.Equal(targetInstanceId, targetClaim.InstanceId);
		Assert.Equal(targetExecutionId, targetClaim.ExecutionId);
		Assert.Single(targetClaim.Messages);
	}

	/// <summary>
	/// An instance idled with an empty inbox is not currently claimable, but a checkpoint from an unrelated
	/// workflow that sends it a message must make it claimable again — the same path a raised event or a
	/// sub-workflow's completion uses.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ToAnIdleExistingInstance_MakesItClaimableAgain()
	{
		// An instance that reaches an empty inbox while still Running (idled, awaiting an external event or a
		// sub-workflow result) has no pending work and so is not currently claimable.
		(string idleInstanceId, string idleExecutionId, DateTime idleExecutionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim idleClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			idleInstanceId, idleExecutionId, idleExecutionCreatedAt, idleClaim.LockToken,
			consumedMessageIds: [.. idleClaim.Messages.Select(m => m.MessageId)]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Null(await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		// A second, unrelated workflow's checkpoint now sends the idled instance a message — the same
		// path a raised event or a sub-workflow's completion uses.
		(string senderInstanceId, string senderExecutionId, DateTime senderExecutionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim senderClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			senderInstanceId, senderExecutionId, senderExecutionCreatedAt, senderClaim.LockToken,
			consumedMessageIds: [.. senderClaim.Messages.Select(m => m.MessageId)],
			workflowMessages: [new WorkflowOutboundMessage { TargetInstanceId = idleInstanceId, Payload = """{"eventType":"EventRaised"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim? idleReclaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(idleReclaim);
		Assert.Equal(idleInstanceId, idleReclaim.InstanceId);
		Assert.Single(idleReclaim.Messages);
	}

	/// <summary>
	/// <c>SendMessagesAsync</c>, independent of any checkpoint, must also create a not-yet-existing target instance
	/// via <c>TargetInstanceBootstrap</c> and deliver its message atomically.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_WithTargetInstanceBootstrap_CreatesAndDeliversToTheNewInstance()
	{
		string targetInstanceId = NewInstanceId();
		string targetExecutionId = Guid.NewGuid().ToString("N");
		DateTime targetExecutionCreatedAt = DateTime.UtcNow;

		await Store.SendMessagesAsync([
			new WorkflowOutboundMessage
			{
				TargetInstanceId = targetInstanceId,
				Payload = """{"eventType":"ExecutionStarted"}""",
				TargetInstanceBootstrap = new WorkflowInstanceBootstrap
				{
					ExecutionId = targetExecutionId,
					ExecutionCreatedAt = targetExecutionCreatedAt,
					Name = "ConformanceTestWorkflow",
					Version = "1.0",
				},
			},
		], TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowSnapshot? targetState = await Store.GetWorkflowStateAsync(targetInstanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(targetState);
		Assert.Equal(targetExecutionId, targetState.Instance.ExecutionId);

		WorkflowClaim? targetClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(targetClaim);
		Assert.Equal(targetInstanceId, targetClaim.InstanceId);
		Assert.Single(targetClaim.Messages);
	}

	/// <summary>
	/// A checkpoint presenting the wrong lock token must throw <see cref="LeaseLostException"/> and leave no
	/// partial history behind, and must not disturb the real claim's own lease — it can still be completed
	/// normally afterward.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_WithStaleLockToken_ThrowsAndLeavesHistoryUnchanged()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		string wrongToken = Guid.NewGuid().ToString();

		await Assert.ThrowsAsync<LeaseLostException>(() => Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, wrongToken,
			newHistoryEvents: [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"TurnStarted"}""" }]), TestContext.Current.CancellationToken)).ConfigureAwait(false);

		IReadOnlyList<WorkflowHistoryEnvelope> history = await Store.GetHistoryEventsAsync(instanceId, executionId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Empty(history);

		// The real claim's lease is untouched by the rejected attempt — it can still be completed normally.
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, claim.LockToken,
			newHistoryEvents: [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"TurnStarted"}""" }],
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Single(await Store.GetHistoryEventsAsync(instanceId, executionId, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// A ContinueAsNew checkpoint must atomically mark the old execution <see cref="WorkflowStatus.ContinuedAsNew"/>
	/// and start a new Running execution under the same instance, with the new execution surfacing first from
	/// <c>GetAllExecutionStatesAsync</c> — an ordering guarantee the SPI once documented backwards.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ContinueAsNew_AtomicallyEndsOldExecutionAndStartsNew()
	{
		(string instanceId, string oldExecutionId, DateTime oldExecutionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		string newExecutionId = Guid.NewGuid().ToString("N");
		DateTime newExecutionCreatedAt = DateTime.UtcNow;

		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, newExecutionId, newExecutionCreatedAt, claim.LockToken,
			newHistoryEvents:
			[
				new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = """{"eventType":"TurnStarted"}""" },
				new WorkflowHistoryEnvelope { SequenceNumber = 1, Payload = """{"eventType":"ExecutionStarted"}""" },
			],
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			continuedFrom: new PriorWorkflowExecution { ExecutionId = oldExecutionId, ExecutionCreatedAt = oldExecutionCreatedAt }), TestContext.Current.CancellationToken).ConfigureAwait(false);

		IReadOnlyList<WorkflowSnapshot> allExecutions = await Store.GetAllExecutionStatesAsync(instanceId, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(2, allExecutions.Count);
		Assert.Contains(allExecutions, e => e.Instance.ExecutionId == oldExecutionId && e.Status == WorkflowStatus.ContinuedAsNew);
		Assert.Contains(allExecutions, e => e.Instance.ExecutionId == newExecutionId && e.Status == WorkflowStatus.Running);

		// Newest execution first, asserted by position rather than by membership: the order-independent
		// Assert.Contains above would not notice a flipped order.
		Assert.Equal(newExecutionId, allExecutions[0].Instance.ExecutionId);
		Assert.Equal(oldExecutionId, allExecutions[1].Instance.ExecutionId);

		WorkflowSnapshot? current = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(newExecutionId, current?.Instance.ExecutionId);

		Assert.Equal(2, (await Store.GetHistoryEventsAsync(instanceId, newExecutionId, TestContext.Current.CancellationToken).ConfigureAwait(false)).Count);
		Assert.Empty(await Store.GetHistoryEventsAsync(instanceId, oldExecutionId, TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	/// <summary>
	/// A ContinueAsNew checkpoint whose <c>continuedFrom</c> doesn't match the instance's real current execution
	/// must be rejected with <see cref="WorkflowStoreException"/>, rolling back entirely rather than repointing the
	/// current execution while orphaning it — the original execution stays Running with its lease and fencing
	/// token intact.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointWorkflowAsync_ContinueAsNew_WithAMismatchedPreviousExecution_ThrowsAndLeavesTheCurrentExecutionUnchanged()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim startClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		// Sends itself a follow-up message so it stays immediately claimable — an idled, empty-inbox instance
		// would make the second claim below return null for a reason unrelated to what this test is checking.
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, startClaim.LockToken,
			consumedMessageIds: [.. startClaim.Messages.Select(m => m.MessageId)],
			workflowMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EventRaised"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		// A previous execution that was never actually this instance's current execution — the adapter always
		// derives ContinuedFrom from the claim it's completing, so this can only happen via a caller bug. The
		// store must reject it rather than silently repoint CURRENT_EXECUTION_ID while orphaning a "current"
		// execution that never gets marked ContinuedAsNew.
		PriorWorkflowExecution bogusPreviousExecution = new() { ExecutionId = Guid.NewGuid().ToString("N"), ExecutionCreatedAt = DateTime.UtcNow.AddDays(-1) };

		await Assert.ThrowsAsync<WorkflowStoreException>(() => Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, Guid.NewGuid().ToString("N"), DateTime.UtcNow, claim.LockToken,
			consumedMessageIds: [.. claim.Messages.Select(m => m.MessageId)],
			continuedFrom: bogusPreviousExecution), TestContext.Current.CancellationToken)).ConfigureAwait(false);

		// The instance's real current execution is untouched — still the original, still Running, still
		// holding its lease (the whole checkpoint rolled back, fencing token included).
		WorkflowSnapshot? current = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(executionId, current?.Instance.ExecutionId);
		Assert.Equal(WorkflowStatus.Running, current?.Status);

		await Assert.ThrowsAsync<LeaseLostException>(
			() => Store.RenewWorkflowLockAsync(instanceId, Guid.NewGuid().ToString(), TestContext.Current.CancellationToken)).ConfigureAwait(false);
		DateTime renewedUntil = await Store.RenewWorkflowLockAsync(instanceId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.True(renewedUntil > claim.LockedUntil);
	}

	/// <summary>
	/// Completing a step must atomically delete the claimed step message and enqueue its response into the target
	/// workflow's inbox — a repeat step claim finds nothing, while a workflow claim immediately surfaces the
	/// response.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CompleteStepAsync_DeletesTheClaimAndEnqueuesTheResponse_Atomically()
	{
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim workflowClaim = (await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		await Store.CheckpointWorkflowAsync(BuildCheckpoint(
			instanceId, executionId, executionCreatedAt, workflowClaim.LockToken,
			consumedMessageIds: [.. workflowClaim.Messages.Select(m => m.MessageId)],
			stepMessages: [new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepScheduled"}""" }]), TestContext.Current.CancellationToken).ConfigureAwait(false);

		StepClaim stepClaim = (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		await Store.CompleteStepAsync(new StepCompletion
		{
			MessageId = stepClaim.MessageId,
			LockToken = stepClaim.LockToken,
			Response = new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepCompleted"}""" },
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		// The claimed step message is gone (a repeat claim finds nothing)...
		Assert.Null(await Store.TryClaimStepAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken).ConfigureAwait(false));

		// ...and the response landed in the workflow's inbox in the same atomic step.
		WorkflowClaim? followUpClaim = await Store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.NotNull(followUpClaim);
		Assert.Contains(followUpClaim.Messages, m => m.Payload.Contains("StepCompleted", StringComparison.Ordinal));
	}

	/// <summary>
	/// Creating an instance whose ID already exists must throw <see cref="WorkflowInstanceAlreadyExistsException"/>
	/// without disturbing the existing instance's current execution.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_WithADedupeConflict_ThrowsAndLeavesTheExistingInstanceUnchanged()
	{
		(string instanceId, string executionId, _) = await CreateInstanceAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<WorkflowInstanceAlreadyExistsException>(() => Store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = Guid.NewGuid().ToString("N"),
			ExecutionCreatedAt = DateTime.UtcNow,
			Name = "ConformanceTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken)).ConfigureAwait(false);

		WorkflowSnapshot? state = await Store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(executionId, state?.Instance.ExecutionId);
	}
}
