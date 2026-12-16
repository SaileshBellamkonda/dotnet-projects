// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowStoreBindingTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_RebuildsHistoryAsPastEventsAndMessagesAsNew()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim("inst-1", "exec-1", [Envelope(new ExecutionStartedRecord { EventId = -1, Name = "Payroll" }, "inst-1", "exec-1")]);
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = _serializer.Serialize(new TurnStartedRecord { EventId = -1 })! }];

		WorkflowStoreBinding binding = NewBinding(store);
		WorkflowWorkItem? item = await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true);

		Assert.NotNull(item);
		Assert.Equal("inst-1", item.InstanceId);

		// Persisted history replays as PAST events; the claimed batch arrives as NEW messages. Folding the
		// claimed messages into history here would make the dispatcher replay them as though already applied.
		Assert.Single(item.ReplayState.PastEvents);
		Assert.Empty(item.ReplayState.NewEvents);
		Assert.Single(item.NewMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_NothingAvailable_ReturnsNullRatherThanAnEmptyItem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowStoreBinding binding = NewBinding(new FakeStore());

		Assert.Null(await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_HistoryDeserializeFailure_AbandonsTheClaimWithComputedDelayAndRethrows()
	{
		// The claim already succeeded by the time history deserialization fails. Without the abandon-and-rethrow
		// wrap, this claim would leak — sitting locked until its lease expired on its own rather than backing off.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim("inst-1", "exec-1", []) with { DequeueCount = 3 };
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "not valid json" }];

		WorkflowStoreBinding binding = NewBinding(store);

		await Assert.ThrowsAnyAsync<Exception>(() => binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct)).ConfigureAwait(true);

		Assert.Equal(("inst-1", "tok-1", WorkflowStoreBinding.ComputeRetryDelay(3)), store.LastWorkflowAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchStepAsync_MessageDeserializeFailure_AbandonsTheClaimWithComputedDelayAndRethrows()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new()
		{
			StepClaim = new StepClaim
			{
				MessageId = "m-1",
				InstanceId = "inst-1",
				ExecutionId = "exec-1",
				LockToken = "tok-1",
				LockedUntil = _now.AddMinutes(1),
				DequeueCount = 2,
				Payload = "not valid json",
			},
		};

		WorkflowStoreBinding binding = NewBinding(store);

		await Assert.ThrowsAnyAsync<Exception>(() => binding.FetchStepAsync(TimeSpan.FromSeconds(1), ct)).ConfigureAwait(true);

		Assert.Equal(("m-1", "tok-1", WorkflowStoreBinding.ComputeRetryDelay(2)), store.LastStepAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_DeserializeFailureAtMaxDeliveryAttempts_PublishesFailedAtTheStoreLevel()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim("inst-1", "exec-1", [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = "{}" }]) with { DequeueCount = 10 };
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "not valid json" }];

		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowWorkItem? item = await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true);

		// Consumed and given up on, not left for the dispatcher to run — there is no valid WorkflowWorkItem an
		// unreadable claim could ever produce.
		Assert.Null(item);
		WorkflowStoreCheckpoint checkpoint = Assert.Single(store.Checkpoints);
		Assert.Equal("inst-1", checkpoint.InstanceId);
		Assert.Equal(["m-1"], checkpoint.ConsumedMessageIds);
		Assert.Empty(checkpoint.NewHistoryEvents);
		Assert.NotNull(checkpoint.State);
		Assert.Equal(WorkflowStatus.Failed, checkpoint.State!.Status);
		Assert.True(checkpoint.State.FailureDetails!.IsNonRetriable);
		Assert.Equal(typeof(PoisonedWorkItemException).FullName, checkpoint.State.FailureDetails.ErrorType);
		Assert.Null(store.LastWorkflowAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_DeserializeFailureBelowMaxDeliveryAttempts_StillBacksOffAndRethrowsInsteadOfPublishingFailed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim("inst-1", "exec-1", []) with { DequeueCount = 9 };
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "not valid json" }];

		WorkflowStoreBinding binding = NewBinding(store);

		await Assert.ThrowsAnyAsync<Exception>(() => binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct)).ConfigureAwait(true);

		Assert.Empty(store.Checkpoints);
		Assert.NotNull(store.LastWorkflowAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_EntityKindDeserializeFailureAtMax_DiscardsWithoutPublishingFailed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim("@missing@k", "exec-1", [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = "{}" }]) with { DequeueCount = 10 };
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "not valid json" }];

		WorkflowStoreBinding binding = new(store) { WorkItemKind = WorkflowWorkItemKind.Entity };

		WorkflowWorkItem? item = await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true);

		Assert.Null(item);
		WorkflowStoreCheckpoint checkpoint = Assert.Single(store.Checkpoints);
		Assert.Equal(["m-1"], checkpoint.ConsumedMessageIds);
		Assert.Null(checkpoint.State);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_EntityKindUnreadableMessageAtMax_HandsOnTheLockReleasesAndConsumesTheWholeClaim()
	{
		// The history reads, so the state and the lock's holder are known. A release dropped with the unreadable
		// message would leave the entity locked for good.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim(
			"@counter@k",
			"exec-1",
			[
				new WorkflowMessageEnvelope { MessageId = "m-1", Payload = "not valid json" },
				Envelope(new EntityLockReleasedRecord { EventId = -1, LockedBy = "holder" }, "@counter@k", "exec-1") with { MessageId = "m-2" },
				Envelope(new EventRaisedRecord { EventId = -1, Name = "add", Input = "1" }, "@counter@k", "exec-1") with { MessageId = "m-3" },
			]) with { DequeueCount = 10 };
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = _serializer.Serialize(new TurnStartedRecord { EventId = -1 })! }];

		WorkflowStoreBinding binding = new(store) { WorkItemKind = WorkflowWorkItemKind.Entity };

		WorkflowWorkItem? item = await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true);

		Assert.NotNull(item);
		Assert.IsType<EntityLockReleasedRecord>(Assert.Single(item.NewMessages).Event);
		Assert.Equal(["m-1", "m-2", "m-3"], item.ConsumedMessageIds);
		Assert.Single(item.ReplayState.PastEvents);
		Assert.Equal(10, item.DequeueCount);
		Assert.Empty(store.Checkpoints);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_EntityKindUnreadableHistoryAtMax_DiscardsTheLockReleaseToo()
	{
		// Neither the state nor the holder can be read, so nothing may be rewritten; keeping the release queued
		// would repeat the claim forever.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim(
			"@counter@k",
			"exec-1",
			[Envelope(new EntityLockReleasedRecord { EventId = -1, LockedBy = "holder" }, "@counter@k", "exec-1")]) with { DequeueCount = 10 };
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "not valid json" }];

		WorkflowStoreBinding binding = new(store) { WorkItemKind = WorkflowWorkItemKind.Entity };

		Assert.Null(await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = Assert.Single(store.Checkpoints);
		Assert.Equal(["m-1"], checkpoint.ConsumedMessageIds);
		Assert.Null(checkpoint.State);
		Assert.Null(store.LastWorkflowAbandonWithDelay);
	}

	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Terminated)]
	[InlineData(WorkflowStatus.Failed)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_DeserializeFailureAtMaxOnAFinishedExecution_ConsumesTheMessagesAndPublishesNoState(WorkflowStatus status)
	{
		// A finished execution is claimed only to rewind it or run it again. Failing it would replace its outcome, output
		// and custom status over a request that could not be read.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { State = Published(status) };
		store.WorkflowClaim = Claim("inst-1", "exec-1", [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = "not valid json" }]) with { DequeueCount = 10 };

		WorkflowStoreBinding binding = NewBinding(store);

		Assert.Null(await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true));

		WorkflowStoreCheckpoint checkpoint = Assert.Single(store.Checkpoints);
		Assert.Equal(["m-1"], checkpoint.ConsumedMessageIds);
		Assert.Empty(checkpoint.NewHistoryEvents);
		Assert.Null(checkpoint.State);
		Assert.Null(store.LastWorkflowAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_DeserializeFailureAtMaxOnARunningExecution_FailsItKeepingCustomStatusAndTags()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { State = Published(WorkflowStatus.Running) };
		store.WorkflowClaim = Claim("inst-1", "exec-1", [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = "not valid json" }]) with { DequeueCount = 10 };

		WorkflowStoreBinding binding = NewBinding(store);

		Assert.Null(await binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(true));

		WorkflowSnapshot state = Assert.Single(store.Checkpoints).State!;
		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Equal("3 of 7", state.CustomStatus);
		Assert.Equal("acme", state.Tags!["tenant"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_DeserializeFailureAtMax_WithTheStateUnreadable_AbandonsRatherThanFailingBlind()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { StateFailure = new TimeoutException("storage unreachable") };
		store.WorkflowClaim = Claim("inst-1", "exec-1", [new WorkflowMessageEnvelope { MessageId = "m-1", Payload = "not valid json" }]) with { DequeueCount = 10 };

		WorkflowStoreBinding binding = NewBinding(store);

		await Assert.ThrowsAsync<TimeoutException>(() => binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct)).ConfigureAwait(true);

		Assert.Empty(store.Checkpoints);
		Assert.Equal(("inst-1", "tok-1", WorkflowStoreBinding.ComputeRetryDelay(10)), store.LastWorkflowAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_MaxDeliveryAttemptsZero_NeverPublishesFailed_EvenWithAHugeDequeueCount()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.WorkflowClaim = Claim("inst-1", "exec-1", []) with { DequeueCount = 1_000 };
		store.History = [new WorkflowHistoryEnvelope { SequenceNumber = 0, Payload = "not valid json" }];

		WorkflowStoreBinding binding = new(store) { MaxDeliveryAttempts = 0 };

		await Assert.ThrowsAnyAsync<Exception>(() => binding.FetchWorkflowAsync(TimeSpan.FromSeconds(1), ct)).ConfigureAwait(true);

		Assert.Empty(store.Checkpoints);
		Assert.NotNull(store.LastWorkflowAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonWorkflowAsync_OneArgOverload_AppliesComputedRetryDelay()
	{
		// This is the overload a processing failure abandons through (WorkflowDispatcher.AbandonWorkItem), so an
		// item that keeps failing must back off further each time rather than hot-looping back onto the queue.
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);
		WorkflowWorkItem item = WorkItem("inst-1", "exec-1", []);
		item.DequeueCount = 4;

		await binding.AbandonWorkflowAsync(item).ConfigureAwait(true);

		Assert.Equal(("inst-1", "tok-1", WorkflowStoreBinding.ComputeRetryDelay(4)), store.LastWorkflowAbandonWithDelay);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AbandonStepAsync_OneArgOverload_AppliesComputedRetryDelay()
	{
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);
		StepWorkItem item = new()
		{
			Id = "m-1",
			LockToken = "tok-1",
			LockedUntilUtc = _now.AddMinutes(1),
			DequeueCount = 7,
			Message = Message(new TurnStartedRecord { EventId = -1 }, "inst-1"),
		};

		await binding.AbandonStepAsync(item).ConfigureAwait(true);

		Assert.Equal(("m-1", "tok-1", WorkflowStoreBinding.ComputeRetryDelay(7)), store.LastStepAbandonWithDelay);
	}
}
