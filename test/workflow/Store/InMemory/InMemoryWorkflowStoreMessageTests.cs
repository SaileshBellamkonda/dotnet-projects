// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests when a message is dropped, held back or delivered, for the cases the conformance kit does not reach. Each
/// expectation is what the routine named on the test does in the PostgreSQL store.
/// </summary>
/// <remarks>Every claim waits for no time: the clock stands still, so a wait would never end.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreMessageTests
{
	private const string ENTITY = "@counter@one";

	private static readonly TimeSpan _untilStart = TimeSpan.FromHours(1);

	private readonly ManualTimeProvider _clock = new();
	private readonly IWorkflowStore _store;

	public InMemoryWorkflowStoreMessageTests()
		=> _store = new InMemoryWorkflowStore(new InMemoryWorkflowStoreOptions { HubName = "messages" }, timeProvider: _clock);

	[Fact]
	public void CanReviveForRerun_IsDeclared() => Assert.True(_store.CanReviveForRerun);

	// sp_send_messages: an entity target that does not exist and that no message of the call creates.
	[Fact]
	public async Task SendMessagesAsync_ToAnAbsentEntityWithoutABootstrap_DropsTheMessage()
	{
		await SendAsync(Message(ENTITY, "lost"));
		_clock.Advance(TimeSpan.FromSeconds(1));
		await SendAsync(Message(ENTITY, "first", Bootstrap()));

		Assert.Equal(["first"], await ClaimPayloadsAsync(WorkflowWorkItemKind.Entity));
	}

	// sp_checkpoint_workflow queues it all the same, and an entity loses nothing when it is created.
	[Fact]
	public async Task CheckpointWorkflowAsync_ToAnAbsentEntityWithoutABootstrap_KeepsTheMessage()
	{
		await CreateAsync("parent");
		await CheckpointAsync(await ClaimAsync(), workflowMessages: [Message(ENTITY, "early")]);
		_clock.Advance(TimeSpan.FromSeconds(1));
		await SendAsync(Message(ENTITY, "later", Bootstrap()));

		Assert.Equal(["early", "later"], await ClaimPayloadsAsync(WorkflowWorkItemKind.Entity));
	}

	// sp_send_messages: a new instance opens with its start, so what was due before it is removed.
	[Fact]
	public async Task SendMessagesAsync_CreatingAnInstance_RemovesWhatWasSentToItsIdBefore()
	{
		await SendAsync(Message("child", "stale"));
		_clock.Advance(TimeSpan.FromSeconds(1));

		await SendAsync(Message("child", "start", Bootstrap()));

		Assert.Equal(["start"], await ClaimPayloadsAsync(WorkflowWorkItemKind.Workflow));
	}

	// sp_checkpoint_workflow: the same for a child a checkpoint starts.
	[Fact]
	public async Task CheckpointWorkflowAsync_CreatingAnInstance_RemovesWhatWasSentToItsIdBefore()
	{
		await CreateAsync("parent");
		WorkflowClaim parent = await ClaimAsync();
		await SendAsync(Message("child", "stale"));
		_clock.Advance(TimeSpan.FromSeconds(1));

		await CheckpointAsync(parent, workflowMessages: [Message("child", "start", Bootstrap())]);

		Assert.Equal(["start"], await ClaimPayloadsAsync(WorkflowWorkItemKind.Workflow));
	}

	// sp_checkpoint_workflow: a message to a deferred instance waits for the start and follows the start message.
	[Fact]
	public async Task CheckpointWorkflowAsync_ToADeferredInstance_HoldsTheMessageUntilTheStart()
	{
		await CreateAsync("sender");
		WorkflowClaim sender = await ClaimAsync();
		await CreateAsync("deferred", _clock.Now + _untilStart);

		await CheckpointAsync(sender, workflowMessages: [Message("deferred", "event")]);

		_clock.Advance(_untilStart - TimeSpan.FromTicks(1));
		Assert.Null(await TryClaimAsync(WorkflowWorkItemKind.Workflow));
		_clock.Advance(TimeSpan.FromTicks(1));
		Assert.Equal(["deferred", "event"], await ClaimPayloadsAsync(WorkflowWorkItemKind.Workflow));
	}

	// sp_complete_step holds no response back: the engine sends one to the instance that scheduled the step, which has
	// started by then.
	[Fact]
	public async Task CompleteStepAsync_ToADeferredInstance_DoesNotHoldTheResponse()
	{
		await CreateAsync("sender");
		await CheckpointAsync(await ClaimAsync(), stepMessages: [Message("sender", "step")]);
		StepClaim step = Assert.IsType<StepClaim>(await _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));
		await CreateAsync("deferred", _clock.Now + _untilStart);

		await _store.CompleteStepAsync(
			new StepCompletion { MessageId = step.MessageId, LockToken = step.LockToken, Response = Message("deferred", "response") },
			TestContext.Current.CancellationToken);

		Assert.Equal(["response"], await ClaimPayloadsAsync(WorkflowWorkItemKind.Workflow));
	}

	private static WorkflowInstanceBootstrap Bootstrap() => new()
	{
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = "Child",
		Version = "1.0",
	};

	private static WorkflowOutboundMessage Message(string target, string payload, WorkflowInstanceBootstrap? bootstrap = null)
		=> new() { TargetInstanceId = target, Payload = payload, TargetInstanceBootstrap = bootstrap };

	/// <summary>Creates an instance whose start message has the instance id as its payload.</summary>
	private Task CreateAsync(string instanceId, DateTime? scheduledStart = null)
		=> _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = instanceId,
			ScheduledStartTime = scheduledStart,
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private Task SendAsync(WorkflowOutboundMessage message)
		=> _store.SendMessagesAsync([message], TestContext.Current.CancellationToken);

	private Task<WorkflowClaim?> TryClaimAsync(WorkflowWorkItemKind kind)
		=> _store.TryClaimWorkflowAsync(kind, TimeSpan.Zero, TestContext.Current.CancellationToken);

	private async Task<WorkflowClaim> ClaimAsync()
		=> Assert.IsType<WorkflowClaim>(await TryClaimAsync(WorkflowWorkItemKind.Workflow).ConfigureAwait(false));

	private async Task<string[]> ClaimPayloadsAsync(WorkflowWorkItemKind kind)
	{
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(await TryClaimAsync(kind).ConfigureAwait(false));
		return [.. claim.Messages.Select(message => message.Payload)];
	}

	private Task CheckpointAsync(
		WorkflowClaim claim,
		IReadOnlyList<WorkflowOutboundMessage>? workflowMessages = null,
		IReadOnlyList<WorkflowOutboundMessage>? stepMessages = null)
		=> _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = claim.InstanceId,
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = workflowMessages ?? [],
			TimerMessages = [],
			StepMessages = stepMessages ?? [],
		}, TestContext.Current.CancellationToken);
}
