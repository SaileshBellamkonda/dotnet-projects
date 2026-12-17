// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowStoreBindingTests
{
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
}
