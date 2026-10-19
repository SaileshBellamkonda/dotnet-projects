// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowStoreBinding"/>'s translation between the engine's in-memory types and the store SPI.
/// </summary>
/// <remarks>
/// Almost every field this layer produces is <em>derived</em>
/// rather than passed through. Each derivation gets its own test, because a wrong one does not fail loudly — it
/// produces a checkpoint the store accepts and silently mis-applies. The three that fail most quietly are called
/// out where they are tested: the consumed-message set, the lock-expiry write-back, and the fetch/process backoff.
/// </remarks>
public sealed class WorkflowStoreBindingTests
{
	private static readonly JsonPayloadSerializer _serializer = new();

	private static readonly DateTime _now = new(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullStore_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowStoreBinding(null!));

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

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_ConsumesEveryClaimedMessage_NotJustTheSurvivingOnes()
	{
		// Fails quietly if wrong. Reconciliation drops messages it will not act on, and a checkpoint that only
		// consumed the survivors would leave the dropped ones queued to be redelivered forever — the exact loop
		// the drop rules exist to end.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowWorkItem item = WorkItem("inst-1", "exec-1", ["m-1", "m-2", "m-3"]);
		await binding.CheckpointAsync(Request(item, StartedState("inst-1", "exec-1")), ct).ConfigureAwait(true);

		Assert.Equal(["m-1", "m-2", "m-3"], store.Checkpoints.Single().ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_NumbersNewHistoryFromThePastEventHighWaterMark()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowReplayState state = new([new TurnStartedRecord { EventId = -1 }, new TurnStartedRecord { EventId = -1 }]);
		state.AddEvent(new ExecutionStartedRecord { EventId = -1, Name = "Payroll" });
		state.AddEvent(new ExecutionCompletedRecord { EventId = -1, Status = WorkflowStatus.Completed });

		await binding.CheckpointAsync(Request(WorkItem("inst-1", "exec-1", ["m-1"]), state), ct).ConfigureAwait(true);

		// Two already persisted, so the two new ones continue at 2 and 3. Restarting at 0 would collide with the
		// existing rows and — because the store inserts idempotently on (instance, execution, sequence) — the
		// turn's events would be silently dropped rather than rejected.
		Assert.Equal([2L, 3L], store.Checkpoints.Single().NewHistoryEvents.Select(e => e.SequenceNumber));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_SplitsOutboundMessagesAcrossTheThreeDestinations()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowCheckpointRequest request = Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")) with
		{
			StepMessages = [Message(new StepScheduledRecord { EventId = 1, Name = "Charge" }, "inst-1")],
			TimerMessages = [Message(new TimerFiredRecord { EventId = 2, TimerId = 1, FireAt = _now.AddMinutes(5) }, "inst-1")],
			WorkflowMessages = [Message(new EventRaisedRecord { EventId = 3, Name = "Signal" }, "other-inst")],
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints.Single();
		Assert.Single(checkpoint.StepMessages);
		Assert.Single(checkpoint.TimerMessages);
		Assert.Equal("other-inst", Assert.Single(checkpoint.WorkflowMessages).TargetInstanceId);

		// AvailableAt is derived from the event being a timer, not from which list it arrived in.
		Assert.Equal(_now.AddMinutes(5), checkpoint.TimerMessages[0].AvailableAt);
		Assert.Null(checkpoint.StepMessages[0].AvailableAt);
		Assert.Null(checkpoint.WorkflowMessages[0].AvailableAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_AttachesABootstrapToASubWorkflowStart()
	{
		// Without this the child's start message is queued against an instance row nobody wrote, and is
		// unclaimable forever.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowMessage start = Message(
			new ExecutionStartedRecord { EventId = -1, Name = "Child", Version = "3.0" },
			"child-inst",
			"child-exec");

		WorkflowCheckpointRequest request = Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")) with
		{
			WorkflowMessages = [start],
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		WorkflowInstanceBootstrap bootstrap = Assert.Single(store.Checkpoints.Single().WorkflowMessages).TargetInstanceBootstrap!;
		Assert.Equal("child-exec", bootstrap.ExecutionId);
		Assert.Equal("Child", bootstrap.Name);
		Assert.Equal("3.0", bootstrap.Version);
		Assert.Equal(_now, bootstrap.ExecutionCreatedAt);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_ASubWorkflowStartsBootstrapSaysWhetherTheChildIsHidden(bool isHidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);
		WorkflowMessage start = Message(new ExecutionStartedRecord { EventId = -1, Name = "Child", IsHidden = isHidden }, "child-inst", "child-exec");
		WorkflowCheckpointRequest request = Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")) with
		{
			WorkflowMessages = [start],
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		Assert.Equal(isHidden, Assert.Single(store.Checkpoints.Single().WorkflowMessages).TargetInstanceBootstrap!.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_ASubWorkflowStartsBootstrapNamesTheParent()
	{
		// The child is listed under its parent and reports it before its first turn, so the parent has to travel
		// with the bootstrap that creates the instance rather than wait for the child's own first checkpoint.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);
		ParentWorkflowInfo parent = new()
		{
			Name = "Parent",
			Version = "2.0",
			TaskScheduleId = 7,
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
		};
		WorkflowMessage start = Message(new ExecutionStartedRecord { EventId = -1, Name = "Child", Parent = parent }, "child-inst", "child-exec");
		WorkflowCheckpointRequest request = Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")) with
		{
			WorkflowMessages = [start],
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		Assert.Equal(parent, Assert.Single(store.Checkpoints.Single().WorkflowMessages).TargetInstanceBootstrap!.Parent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_AnEntityBootstrapNamesNoParent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);
		WorkflowCheckpointRequest request = Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")) with
		{
			WorkflowMessages = [Message(new EventRaisedRecord { EventId = -1, Name = "add" }, "@counter@abc")],
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		Assert.Null(Assert.Single(store.Checkpoints.Single().WorkflowMessages).TargetInstanceBootstrap!.Parent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_OnlyAnExecutionStartedMessageGetsABootstrap()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowCheckpointRequest request = Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")) with
		{
			WorkflowMessages = [Message(new EventRaisedRecord { EventId = 1, Name = "Signal" }, "other-inst")],
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		Assert.Null(Assert.Single(store.Checkpoints.Single().WorkflowMessages).TargetInstanceBootstrap);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_ANewExecution_SeedsFromTheNewGenerationOnly_AndNamesTheSupersededOne()
	{
		// The engine hands over two histories — the old execution's tail and the new generation's seed — and the
		// checkpoint has one slot. Writing the tail too, or writing it under the new execution id, corrupts
		// sequence numbering for the rest of the instance's life.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowReplayState oldState = StartedState("inst-1", "exec-1");
		oldState.AddEvent(new ContinueAsNewRecord { EventId = -1, Status = WorkflowStatus.ContinuedAsNew });

		WorkflowReplayState seed = new();
		seed.AddEvent(new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-2" } });

		WorkflowWorkItem item = WorkItem("inst-1", "exec-1", ["m-1"]);
		WorkflowCheckpointRequest request = Request(item, oldState) with
		{
			NewExecution = new WorkflowNewExecution
			{
				NewExecutionId = "exec-2",
				SeedState = seed,
				Reason = WorkflowNewExecutionReason.ContinueAsNew,
			},
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints.Single();
		Assert.Equal("exec-2", checkpoint.ExecutionId);
		Assert.Equal(_now, checkpoint.ExecutionCreatedAt);
		Assert.Equal("exec-1", checkpoint.ContinuedFrom?.ExecutionId);
		Assert.Equal(item.ExecutionCreatedAt, checkpoint.ContinuedFrom?.ExecutionCreatedAt);

		// The seed only, renumbered from zero — not the old execution's trailing ContinueAsNew record.
		Assert.Equal([0L], checkpoint.NewHistoryEvents.Select(e => e.SequenceNumber));
		Assert.Single(checkpoint.NewHistoryEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_WithinOneExecution_LeavesContinuedFromNull()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowWorkItem item = WorkItem("inst-1", "exec-1", ["m-1"]);
		await binding.CheckpointAsync(Request(item, StartedState("inst-1", "exec-1")), ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints.Single();
		Assert.Null(checkpoint.ContinuedFrom);
		Assert.Equal("exec-1", checkpoint.ExecutionId);

		// Carried from the claim, never re-minted: re-minting would address a different execution row.
		Assert.Equal(item.ExecutionCreatedAt, checkpoint.ExecutionCreatedAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_PublishesASnapshotDerivedFromTheReplayState()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		await binding.CheckpointAsync(Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")), ct).ConfigureAwait(true);

		WorkflowSnapshot snapshot = store.Checkpoints.Single().State!;
		Assert.Equal("inst-1", snapshot.Instance.InstanceId);
		Assert.Equal("Payroll", snapshot.Name);
		Assert.Equal(WorkflowStatus.Running, snapshot.Status);

		// No source in the replay state, so it comes from the clock rather than being left at default.
		Assert.Equal(_now, snapshot.LastUpdatedTime);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_PublishesWhetherTheInstanceIsHidden(bool isHidden)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		await binding.CheckpointAsync(Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1", isHidden)), ct).ConfigureAwait(true);

		Assert.Equal(isHidden, store.Checkpoints.Single().State!.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_PublishesTheCustomStatusTheWorkflowReported()
	{
		// The one field the workflow authors about itself. It has no source in the replay state — it describes
		// where the workflow is now, not what it did — so it rides on the checkpoint request or it is simply lost.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowCheckpointRequest request = Request(WorkItem("inst-1", "exec-1", ["m-1"]), StartedState("inst-1", "exec-1")) with
		{
			CustomStatus = "\"3 of 7 invoices settled\"",
		};

		await binding.CheckpointAsync(request, ct).ConfigureAwait(true);

		Assert.Equal("\"3 of 7 invoices settled\"", store.Checkpoints.Single().State?.CustomStatus);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_ADiscardedBatch_ConsumesItsMessagesButPublishesNoState()
	{
		// The drop-rule path: history is corrupt or the instance was purged, so there is no execution to
		// describe. The messages must still be consumed or the batch is redelivered forever — but publishing a
		// synthesized state would resurrect a purged instance.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowReplayState stateWithNoExecutionStarted = new();
		stateWithNoExecutionStarted.AddEvent(new TurnStartedRecord { EventId = -1 });

		await binding.CheckpointAsync(Request(WorkItem("inst-1", "exec-1", ["m-1", "m-2"]), stateWithNoExecutionStarted), ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints.Single();
		Assert.Null(checkpoint.State);
		Assert.Equal(["m-1", "m-2"], checkpoint.ConsumedMessageIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_AFinishedExecutionLeftInPlace_RecordsItsHistoryButPublishesNoState()
	{
		// The shape of a batch discarded at a finished instance: no turn ran, so a snapshot would replace what the
		// execution published, its custom status included, with nothing.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);
		WorkflowReplayState finished = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" } },
			new ExecutionCompletedRecord { EventId = 0, Status = WorkflowStatus.Completed },
		]);
		finished.AddEvent(new TurnStartedRecord { EventId = -1 });

		await binding.CheckpointAsync(Request(WorkItem("inst-1", "exec-1", ["m-1"]), finished), ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints.Single();
		Assert.Null(checkpoint.State);
		Assert.Equal(2, Assert.Single(checkpoint.NewHistoryEvents).SequenceNumber);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RenewWorkflowAsync_WritesTheNewExpiryBackOntoTheWorkItem()
	{
		// Fails quietly if wrong. The renewal loop re-reads LockedUntilUtc every iteration to compute its next
		// delay; without the write-back it recomputes the same delay against a stale expiry forever.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new() { RenewedUntil = _now.AddMinutes(10) };
		WorkflowStoreBinding binding = NewBinding(store);

		WorkflowWorkItem item = WorkItem("inst-1", "exec-1", ["m-1"]);
		await binding.RenewWorkflowAsync(item, ct).ConfigureAwait(true);

		Assert.Equal(_now.AddMinutes(10), item.LockedUntilUtc);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RespondToStepAsync_AddressesTheResponseBackToTheSchedulingInstance()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = NewBinding(store);

		StepWorkItem item = new()
		{
			Id = "msg-1",
			LockedUntilUtc = _now.AddMinutes(1),
			LockToken = "tok-1",
			Message = Message(new StepScheduledRecord { EventId = 7, Name = "Charge" }, "inst-1", "exec-1"),
		};

		await binding.RespondToStepAsync(item, new StepCompletedRecord { EventId = -1, TaskScheduledId = 7, Result = "\"ok\"" }, ct).ConfigureAwait(true);

		StepCompletion completion = store.Completions.Single();
		Assert.Equal("msg-1", completion.MessageId);
		Assert.Equal("tok-1", completion.LockToken);
		Assert.Equal("inst-1", completion.Response.TargetInstanceId);

		// The dispatcher hands over a bare event; the addressed envelope is this layer's job to build.
		WorkflowMessage response = (WorkflowMessage)_serializer.Deserialize(completion.Response.Payload, typeof(WorkflowMessage))!;
		Assert.IsType<StepCompletedRecord>(response.Event);
		Assert.Equal("inst-1", response.Instance.InstanceId);
	}

	[Theory]
	[InlineData(typeof(WorkflowStoreConfigurationException), 0)]
	[InlineData(typeof(LeaseLostException), 0)]
	[InlineData(typeof(TransientWorkflowStoreException), 5)]
	[InlineData(typeof(InvalidOperationException), 0)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetFetchBackoffSeconds_OnlyStoreExceptionsBackOff(Type exceptionType, int expected)
	{
		// Fails quietly if wrong: the pump's hooks default to no backoff, so an unwired binding hot-loops against
		// a store that is down. Configuration errors do not back off because they will never resolve by waiting,
		// a lost lease does not because another worker already owns the work, and a non-store exception (e.g. one
		// this binding's own deserialize-failure wrap rethrows) does not because it already backs off on its own,
		// per item, via ComputeRetryDelay — throttling the whole loop for it too would be a redundant penalty
		// that also slows down every other, healthy item the same loop is fetching.
		Exception exception = (Exception)Activator.CreateInstance(exceptionType)!;

		Assert.Equal(expected, WorkflowStoreBinding.GetFetchBackoffSeconds(exception));
	}

	[Theory]
	[InlineData(typeof(WorkflowStoreConfigurationException), 0)]
	[InlineData(typeof(LeaseLostException), 0)]
	[InlineData(typeof(TransientWorkflowStoreException), 5)]
	[InlineData(typeof(InvalidOperationException), 0)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GetProcessBackoffSeconds_OnlyStoreExceptionsBackOff(Type exceptionType, int expected)
	{
		Exception exception = (Exception)Activator.CreateInstance(exceptionType)!;

		Assert.Equal(expected, WorkflowStoreBinding.GetProcessBackoffSeconds(exception));
	}

	[Theory]
	[InlineData(0, 1)]
	[InlineData(1, 1)]
	[InlineData(2, 2)]
	[InlineData(3, 4)]
	[InlineData(4, 8)]
	[InlineData(9, 256)]
	[InlineData(10, 300)]
	[InlineData(1_000_000, 300)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeRetryDelay_DoublesPerAttemptAndCapsAtFiveMinutes(int dequeueCount, int expectedSeconds)
	{
		// A dequeue count of 0 or 1 both mean "first attempt" - 0 is what an untracked claim (e.g. one predating
		// this counter) reports, and must not be treated as an already-huge streak.
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), WorkflowStoreBinding.ComputeRetryDelay(dequeueCount));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowWorker_NullStore_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowWorker((IWorkflowStore)null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowWorker_OverAStore_ClaimsThroughTheBindingAndCheckpointsBack()
	{
		// The end-to-end proof that the store constructor wires the binding to both dispatchers: nothing here
		// touches WorkflowStoreBinding directly, yet a claim placed in the store comes back as a checkpoint.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };

		// The start record carries its own Instance, exactly as WorkflowClient.StartWorkflowAsync writes it. The
		// replay executor requires it — a start record without one is a malformed history it refuses to execute.
		store.WorkflowClaim = Claim("inst-1", "exec-1", [Envelope(
			new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Instance = instance },
			"inst-1",
			"exec-1")]);

		// The real clock, deliberately: this test drives the pump, whose fetch and drain delays are scheduled on
		// the injected TimeProvider — a fixed one never advances, so those delays never fire and nothing runs.
		CapturingLogger logger = new();
		using WorkflowWorker worker = new(store) { Logger = logger };
		worker.AddWorkflow(new InstanceFactory<WorkflowDefinition>("Payroll", null, _ => new ScriptedWorkflow((_, _) => Task.FromResult<string?>("done"))));

		await worker.StartAsync(ct).ConfigureAwait(true);
		try
		{
			await store.Checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		}
		catch (TimeoutException)
		{
			Assert.Fail("No checkpoint arrived. Engine log:\n" + string.Join("\n", logger.Entries));
		}
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints[0];
		Assert.Equal("inst-1", checkpoint.InstanceId);
		Assert.Equal("exec-1", checkpoint.ExecutionId);
		Assert.Equal(["m-1"], checkpoint.ConsumedMessageIds);
		Assert.Equal(WorkflowStatus.Completed, checkpoint.State?.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowWorker_OverAStore_ClaimedWithAnEventAheadOfTheStart_StartsAndConsumesEveryClaimedMessage()
	{
		// A message queued for the id before its instance existed is claimed ahead of the start. The checkpoint that
		// comes back records the start before that message, and consumes both, so nothing is redelivered.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		store.WorkflowClaim = Claim("inst-1", "exec-1",
		[
			Envelope(new EventRaisedRecord { EventId = -1, Name = "ahead" }, "inst-1", string.Empty),
			Envelope(new ExecutionStartedRecord { EventId = -1, Name = "Payroll", Instance = instance }, "inst-1", "exec-1") with { MessageId = "m-2" },
		]);

		CapturingLogger logger = new();
		using WorkflowWorker worker = new(store) { Logger = logger };
		worker.AddWorkflow(new InstanceFactory<WorkflowDefinition>("Payroll", null, _ => new ScriptedWorkflow((_, _) => Task.FromResult<string?>("done"))));

		await worker.StartAsync(ct).ConfigureAwait(true);
		try
		{
			await store.Checkpointed.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		}
		catch (TimeoutException)
		{
			Assert.Fail("No checkpoint arrived. Engine log:\n" + string.Join("\n", logger.Entries));
		}
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = store.Checkpoints[0];
		Assert.Equal(["m-1", "m-2"], checkpoint.ConsumedMessageIds);
		Assert.Equal(WorkflowStatus.Completed, checkpoint.State?.Status);
		Assert.Equal(
			[WorkflowEventType.TurnStarted, WorkflowEventType.ExecutionStarted, WorkflowEventType.EventRaised],
			checkpoint.NewHistoryEvents.Take(3).Select(e => ((WorkflowEvent)_serializer.Deserialize(e.Payload, typeof(WorkflowEvent))!).EventType));
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	private static WorkflowStoreBinding NewBinding(FakeStore store)
		=> new(store) { TimeProvider = new FixedTimeProvider(new DateTimeOffset(_now)) };

	[Theory]
	[InlineData(WorkflowWorkItemKind.Workflow)]
	[InlineData(WorkflowWorkItemKind.Entity)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchWorkflowAsync_ClaimsFromTheConfiguredPool(WorkflowWorkItemKind kind)
	{
		// Entity and workflow work are queued separately, so a binding that always asked for one pool could never
		// drive an entity dispatcher — and would silently claim work it has no registration for.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { WorkItemKind = kind };

		await binding.FetchWorkflowAsync(TimeSpan.Zero, ct).ConfigureAwait(true);

		Assert.Equal([kind], store.ClaimedKinds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_SignalToAnEntity_CarriesABootstrapSoTheEntityAutoStarts()
	{
		// Without this the message is written against an instance with no row: never claimable, never reported,
		// silently lost. The store applies the bootstrap only when the instance is genuinely absent, so this costs
		// nothing for an entity that already exists.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add" }, "@counter@abc")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.NotNull(sent.TargetInstanceBootstrap);

		// The name half of "@name@key" is the registration name the entity dispatcher will resolve.
		Assert.Equal("counter", sent.TargetInstanceBootstrap.Name);
		Assert.NotEmpty(sent.TargetInstanceBootstrap.ExecutionId);

		// Only a start record can hide an instance, and a signal is not one.
		Assert.False(sent.TargetInstanceBootstrap.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_SignalToAnOrdinaryWorkflow_CarriesNoBootstrap()
	{
		// Auto-start is an entity rule only. Conjuring an ordinary instance from a stray message would turn a
		// misaddressed signal into a running workflow instead of the visible dead letter it should be.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add" }, "plain-instance")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.Null(sent.TargetInstanceBootstrap);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_DelayedSignal_IsEnqueuedInvisibleUntilItsDeliveryTime()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };
		DateTime deliverAt = _now.AddMinutes(30);

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add", DeliverAt = deliverAt }, "@counter@abc")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.Equal(deliverAt, sent.AvailableAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CheckpointAsync_UndelayedSignal_IsEnqueuedImmediately()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		WorkflowStoreBinding binding = new(store) { TimeProvider = new FixedTimeProvider(_now) };

		await binding.CheckpointAsync(
			Request(store, workflowMessages: [Message(new EventRaisedRecord { EventId = -1, Name = "add" }, "@counter@abc")]),
			ct).ConfigureAwait(true);

		WorkflowOutboundMessage sent = Assert.Single(Assert.Single(store.Checkpoints).WorkflowMessages);
		Assert.Null(sent.AvailableAt);
	}

	/// <summary>Builds the smallest checkpoint request that carries a set of outbound workflow messages.</summary>
	private static WorkflowCheckpointRequest Request(FakeStore store, IReadOnlyList<WorkflowMessage> workflowMessages)
	{
		store.WorkflowClaim = Claim("inst-1", "exec-1", []);
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Name = "Payroll",
			Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
		});

		return new WorkflowCheckpointRequest
		{
			WorkItem = new WorkflowWorkItem
			{
				InstanceId = "inst-1",
				ExecutionId = "exec-1",
				ExecutionCreatedAt = _now.AddHours(-1),
				LockToken = "tok-1",
				ReplayState = state,
				NewMessages = [],
			},
			ReplayState = state,
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = workflowMessages,
			NewExecution = null,
		};
	}

	private static WorkflowSnapshot Published(WorkflowStatus status) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "exec-1" },
		Name = "Payroll",
		Status = status,
		CustomStatus = "3 of 7",
		Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["tenant"] = "acme" },
	};

	private static WorkflowClaim Claim(string instanceId, string executionId, IReadOnlyList<WorkflowMessageEnvelope> messages) => new()
	{
		InstanceId = instanceId,
		ExecutionId = executionId,
		ExecutionCreatedAt = _now.AddHours(-1),
		LockToken = "tok-1",
		LockedUntil = _now.AddMinutes(1),
		Messages = messages,
	};

	private static WorkflowMessageEnvelope Envelope(WorkflowEvent workflowEvent, string instanceId, string executionId) => new()
	{
		MessageId = "m-1",
		Payload = _serializer.Serialize(Message(workflowEvent, instanceId, executionId))!,
	};

	private static WorkflowMessage Message(WorkflowEvent workflowEvent, string instanceId, string? executionId = null) => new()
	{
		Event = workflowEvent,
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
	};

	private static WorkflowWorkItem WorkItem(string instanceId, string executionId, IReadOnlyList<string> messageIds) => new()
	{
		InstanceId = instanceId,
		ExecutionId = executionId,
		ExecutionCreatedAt = _now.AddHours(-1),
		LockToken = "tok-1",
		LockedUntilUtc = _now.AddMinutes(1),
		ConsumedMessageIds = messageIds,
		ReplayState = new WorkflowReplayState(),
		NewMessages = [],
	};

	private static WorkflowReplayState StartedState(string instanceId, string executionId, bool isHidden = false)
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Name = "Payroll",
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Timestamp = _now.AddHours(-1),
			IsHidden = isHidden,
		});

		return state;
	}

	private static WorkflowCheckpointRequest Request(WorkflowWorkItem item, WorkflowReplayState state) => new()
	{
		WorkItem = item,
		ReplayState = state,
		StepMessages = [],
		TimerMessages = [],
		WorkflowMessages = [],
	};

	private sealed class CapturingLogger : Microsoft.Extensions.Logging.ILogger
	{
		public List<string> Entries { get; } = [];

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

		public void Log<TState>(
			Microsoft.Extensions.Logging.LogLevel logLevel,
			Microsoft.Extensions.Logging.EventId eventId,
			TState state,
			Exception? exception,
			Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);
			lock (Entries)
			{
				Entries.Add($"[{logLevel}] {formatter(state, exception)} {exception}");
			}
		}
	}

	private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => now;
	}

	private sealed class FakeStore : IWorkflowStore
	{
		Task<WorkflowCountResult> IWorkflowStateStore.CountAsync(WorkflowQuery query, CancellationToken cancellationToken)
			=> Task.FromResult(new WorkflowCountResult { CountsByStatus = new Dictionary<WorkflowStatus, long>() });

		public WorkflowClaim? WorkflowClaim { get; set; }

		public StepClaim? StepClaim { get; set; }

		public IReadOnlyList<WorkflowHistoryEnvelope> History { get; set; } = [];

		public DateTime RenewedUntil { get; set; }

		public List<WorkflowStoreCheckpoint> Checkpoints { get; } = [];

		public List<StepCompletion> Completions { get; } = [];

		public string HubName => "test-hub";

		/// <summary>Gets the pools this fake has been asked to claim from, in order.</summary>
		/// <remarks>
		/// Recorded rather than ignored. Entity and workflow work are queued separately, so a binding that asked
		/// for the wrong pool would claim work it cannot run — and a fake that discarded the argument would let
		/// that ship green.
		/// </remarks>
		public List<WorkflowWorkItemKind> ClaimedKinds { get; } = [];

		public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		{
			ClaimedKinds.Add(kind);
			return Task.FromResult(WorkflowClaim);
		}

		public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
			=> Task.FromResult(StepClaim);

		public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
			=> Task.FromResult(History);

		/// <summary>Completes once the first checkpoint arrives, so a pump-driven test has a deterministic wait.</summary>
		public TaskCompletionSource Checkpointed { get; } = new();

		public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
		{
			Checkpoints.Add(checkpoint);
			Checkpointed.TrySetResult();

			// One claim only: the pump would otherwise re-dispatch the same batch forever.
			WorkflowClaim = null;
			return Task.CompletedTask;
		}

		public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default)
		{
			Completions.Add(completion);
			return Task.CompletedTask;
		}

		public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
			=> Task.FromResult(RenewedUntil);

		public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
			=> Task.FromResult(RenewedUntil);

		/// <summary>Gets the instance id, lock token and delay the last delay-aware workflow abandon call was given.</summary>
		public (string InstanceId, string LockToken, TimeSpan RetryDelay)? LastWorkflowAbandonWithDelay { get; private set; }

		/// <summary>Gets the message id, lock token and delay the last delay-aware step abandon call was given.</summary>
		public (string MessageId, string LockToken, TimeSpan RetryDelay)? LastStepAbandonWithDelay { get; private set; }

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task AbandonWorkflowAsync(string instanceId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		{
			LastWorkflowAbandonWithDelay = (instanceId, lockToken, retryDelay);
			return Task.CompletedTask;
		}

		public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task AbandonStepAsync(string messageId, string lockToken, TimeSpan retryDelay, CancellationToken cancellationToken = default)
		{
			LastStepAbandonWithDelay = (messageId, lockToken, retryDelay);
			return Task.CompletedTask;
		}

		public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		/// <summary>Gets or sets what the store holds as published for the claimed execution.</summary>
		public WorkflowSnapshot? State { get; set; }

		/// <summary>Gets or sets the failure reading that state raises, or <see langword="null"/> to answer.</summary>
		public Exception? StateFailure { get; set; }

		public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
			=> StateFailure is null ? Task.FromResult(State) : Task.FromException<WorkflowSnapshot?>(StateFailure);

		public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
