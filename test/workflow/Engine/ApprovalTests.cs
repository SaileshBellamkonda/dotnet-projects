// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves approval as an engine primitive, turn by turn through a real <see cref="WorkflowDispatcher"/>: what a
/// checkpoint opens and closes, that a decision resumes the workflow and replays the same way afterwards, and that an
/// open approval behaves like a timer through completion, withdrawal, suspension, termination, failure,
/// continue-as-new and rewind.
/// </summary>
public sealed class ApprovalTests
{
	private const string GROUP = "operations";
	private const string DESCRIPTION = "Restart the core router";

	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _oneHour = TimeSpan.FromHours(1);
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Request_IsRecordedAndOpened_WithAnExpiryCountedFromTheTurn()
	{
		WorkflowCheckpointRequest request = await RunAsync(Start(), WaitingWorkflow()).ConfigureAwait(true);

		ApprovalRequestedRecord recorded = Assert.Single(request.ReplayState.NewEvents.OfType<ApprovalRequestedRecord>());
		TurnStartedRecord turn = Assert.Single(request.ReplayState.NewEvents.OfType<TurnStartedRecord>());
		WorkflowApprovalRequest opened = Assert.Single(request.OpenedApprovals);
		Assert.Equal(0, recorded.EventId);
		Assert.Equal(_oneHour, recorded.Timeout);
		Assert.Equal(turn.Timestamp + _oneHour, recorded.ExpiresAt);
		Assert.Equal(recorded.ApprovalId, opened.ApprovalId);
		Assert.Equal("inst-1", opened.InstanceId);
		Assert.Equal("exec-1", opened.ExecutionId);
		Assert.Equal(0, opened.TaskScheduledId);
		Assert.Equal(GROUP, opened.GroupName);
		Assert.Equal(DESCRIPTION, opened.Description);
		Assert.Equal(turn.Timestamp, opened.RequestedAt);
		Assert.Equal(recorded.ExpiresAt, opened.ExpiresAt);
		Assert.Empty(request.ClosedApprovalIds);
		Assert.Empty(request.TimerMessages);
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
	}

	[Theory]
	[InlineData(ApprovalDecision.Approve, null)]
	[InlineData(ApprovalDecision.Deny, "not during business hours")]
	[InlineData(ApprovalDecision.TimeOut, null)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decision_ResumesTheWorkflow_AndReplaysTheSameWayAfterwards(ApprovalDecision decision, string? reason)
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			ApprovalResult result = await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true);
			await context.ScheduleStep<string>("Apply", null).ConfigureAwait(true);
			return $"{result.Decision}:{result.Reason}";
		});

		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);
		WorkflowCheckpointRequest decided = await RunAsync(NextTurn(requested, Decide(approval, decision, reason)), definition).ConfigureAwait(true);

		Assert.Equal(1, Assert.Single(decided.StepMessages).Event.EventId);

		// This turn replays the request and the decision from history before it reaches anything new.
		WorkflowCheckpointRequest completed = await RunAsync(NextTurn(decided, To(new StepCompletedRecord { EventId = -1, TaskScheduledId = 1 })), definition).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.Single(completed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal($"{decision}:{reason}", completion.Result);
		Assert.Empty(completed.OpenedApprovals);
		Assert.Empty(completed.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_Timeout_IsQueuedForTheExpiryAndAnswersTheApproval()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = await CheckpointThroughTheBindingAsync(requested).ConfigureAwait(true);

		Assert.NotNull(checkpoint.Approvals);
		Assert.Empty(checkpoint.Approvals.Closed);
		Assert.Empty(checkpoint.TimerMessages);
		WorkflowStoreApprovalOpening opening = Assert.Single(checkpoint.Approvals.Opened);
		Assert.Equal("inst-1", opening.TimeoutMessage.TargetInstanceId);
		Assert.Equal(opening.Approval.ExpiresAt, opening.TimeoutMessage.AvailableAt);
		WorkflowMessage timeout = Assert.IsType<WorkflowMessage>(JsonPayloadSerializer.Default.Deserialize(opening.TimeoutMessage.Payload, typeof(WorkflowMessage)));
		Assert.Equal(opening.Approval.ExpiresAt, timeout.Event.Timestamp);
		Assert.Equal("exec-1", timeout.Instance.ExecutionId);

		WorkflowCheckpointRequest timedOut = await RunAsync(NextTurn(requested, timeout), definition).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.Single(timedOut.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(nameof(ApprovalDecision.TimeOut), completion.Result);
	}

	[Theory]
	[InlineData(ApprovalDecision.Approve, null)]
	[InlineData(ApprovalDecision.Deny, "too late")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decision_AfterTheEngineTimedTheApprovalOut_IsRefusedAsExpired(ApprovalDecision decision, string? reason)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(InMemoryWorkflowApprovalStore store, WorkflowApprovalRequest approval, _) = await OpenAndTimeOutThroughTheEngineAsync().ConfigureAwait(true);

		WorkflowApprovalResolveResult late = await store.ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approval.ApprovalId,
				Result = new ApprovalResult(decision, reason),
				Message = new WorkflowOutboundMessage { TargetInstanceId = approval.InstanceId, Payload = "late decision" },
			},
			ct).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalResolveResult.Expired, late);
		Assert.Equal(WorkflowApprovalStatus.TimedOut, (await store.GetApprovalAsync(approval.ApprovalId, ct).ConfigureAwait(true))!.Status);

		// The refused decision queued nothing for the workflow.
		Assert.Empty(store.TakeDueMessages());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Timeout_TellsTheGateTheApprovalTimedOut_OnceAfterItsOpening()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(InMemoryWorkflowApprovalStore store, WorkflowApprovalRequest approval, OffsetTimeProvider clock) = await OpenAndTimeOutThroughTheEngineAsync().ConfigureAwait(true);
		RecordingGate gate = new();
		using WorkflowApprovalGateDispatcher dispatcher = new(store, gate) { TimeProvider = clock };

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		await gate.ClosedSeen.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: false, ct).ConfigureAwait(true);

		string[] expected = [$"open {approval.ApprovalId}", $"close {approval.ApprovalId} {WorkflowApprovalStatus.TimedOut}"];
		Assert.Equal(expected, gate.Calls);
		WorkflowApproval closed = Assert.Single(gate.Closed);
		Assert.Equal(approval, closed.Request);
		Assert.Equal(WorkflowApprovalStatus.TimedOut, closed.Status);
		Assert.Null(closed.DecidedBy);
		Assert.NotNull(closed.CompletedAt);

		// Both notices were acknowledged, and nothing more is waiting for the gate.
		Assert.Null(await store.TryClaimApprovalNoticeAsync(TimeSpan.Zero, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_WithoutApprovals_CarriesNone()
	{
		WorkflowCheckpointRequest request = await RunAsync(Start(), new ScriptedWorkflowDefinition((_, _) => Task.FromResult<string?>("done"))).ConfigureAwait(true);

		WorkflowStoreCheckpoint checkpoint = await CheckpointThroughTheBindingAsync(request).ConfigureAwait(true);

		Assert.Null(checkpoint.Approvals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Decision_NamingAnotherApprovalUnderTheSameTask_AnswersNothing()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest other = Assert.Single(requested.OpenedApprovals) with { ApprovalId = "another" };

		WorkflowCheckpointRequest request = await RunAsync(NextTurn(requested, Decide(other, ApprovalDecision.Approve)), definition).ConfigureAwait(true);

		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OpenApproval_HoldsCompletionUntilItIsDecided()
	{
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			_ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour);
			return Task.FromResult<string?>("done");
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.DoesNotContain(requested.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);

		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);
		WorkflowCheckpointRequest decided = await RunAsync(NextTurn(requested, Decide(approval, ApprovalDecision.Approve)), definition).ConfigureAwait(true);

		Assert.Equal("done", Assert.Single(decided.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TokenCanceledInALaterTurn_RecordsTheWithdrawalAndClosesTheApproval()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			using CancellationTokenSource withdraw = new();
			Task<ApprovalResult> approval = context.RequestApproval(GROUP, DESCRIPTION, _oneHour, withdraw.Token);
			await context.ReceiveEvent<string>("withdraw").ConfigureAwait(true);
			Cancel(withdraw);
			await context.ScheduleStep<string>("After", null).ConfigureAwait(true);
			return approval.IsCanceled ? "withdrawn" : "still open";
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest opened = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest withdrawn = await RunAsync(NextTurn(requested, To(new EventRaisedRecord { EventId = -1, Name = "withdraw" })), definition).ConfigureAwait(true);

		ApprovalCanceledRecord canceled = Assert.Single(withdrawn.ReplayState.NewEvents.OfType<ApprovalCanceledRecord>());
		Assert.Equal(1, canceled.EventId);
		Assert.Equal(0, canceled.TaskScheduledId);
		Assert.Equal(opened.ApprovalId, canceled.ApprovalId);
		Assert.Equal([opened.ApprovalId], withdrawn.ClosedApprovalIds);
		Assert.Equal(2, Assert.Single(withdrawn.StepMessages).Event.EventId);

		// Replaying the withdrawal has to reproduce it at the same sequence number, or this turn fails.
		WorkflowCheckpointRequest completed = await RunAsync(NextTurn(withdrawn, To(new StepCompletedRecord { EventId = -1, TaskScheduledId = 2 })), definition).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.Single(completed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal("withdrawn", completion.Result);
		Assert.Empty(completed.ClosedApprovalIds);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TokenCanceledBeforeTheRequestIsRecorded_OpensNothing(bool canceledBeforeAsking)
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			using CancellationTokenSource withdraw = new();
			if (canceledBeforeAsking)
			{
				Cancel(withdraw);
			}

			_ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour, withdraw.Token);
			Cancel(withdraw);
			await context.ScheduleStep<string>("After", null).ConfigureAwait(true);
			return "done";
		});

		WorkflowCheckpointRequest request = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Empty(request.OpenedApprovals);
		Assert.Empty(request.ClosedApprovalIds);
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ApprovalRequestedRecord or ApprovalCanceledRecord);

		// The withdrawn request still took its sequence number, as every replay of this body does.
		Assert.Equal(1, Assert.Single(request.StepMessages).Event.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Suspend_KeepsTheApprovalOpenAndAppliesTheDecisionOnResume()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest suspended = await RunAsync(NextTurn(requested, To(new ExecutionSuspendedRecord { EventId = -1, Reason = "pause" })), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Suspended, suspended.ReplayState.Status);
		Assert.Empty(suspended.ClosedApprovalIds);

		WorkflowCheckpointRequest decided = await RunAsync(NextTurn(suspended, Decide(approval, ApprovalDecision.Approve)), definition).ConfigureAwait(true);

		Assert.DoesNotContain(decided.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);

		WorkflowCheckpointRequest resumed = await RunAsync(NextTurn(decided, To(new ExecutionResumedRecord { EventId = -1, Reason = "go" })), definition).ConfigureAwait(true);

		Assert.Equal(nameof(ApprovalDecision.Approve), Assert.Single(resumed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Terminate_ClosesTheOpenApproval()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest terminated = await RunAsync(NextTurn(requested, To(new ExecutionTerminatedRecord { EventId = -1, Input = "stop" })), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Terminated, terminated.ReplayState.Status);
		Assert.Equal([approval.ApprovalId], terminated.ClosedApprovalIds);
		Assert.Empty(terminated.OpenedApprovals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ExecutionEndingInTheBatchThatAsked_NeverOpensTheApproval()
	{
		WorkflowWorkItem workItem = Start();
		workItem.NewMessages.Add(To(new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }));

		WorkflowCheckpointRequest request = await RunAsync(workItem, WaitingWorkflow()).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Terminated, request.ReplayState.Status);
		Assert.Single(request.ReplayState.NewEvents.OfType<ApprovalRequestedRecord>());
		Assert.Empty(request.OpenedApprovals);
		Assert.Empty(request.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NonDeterministicFailure_ClosesTheOpenApproval()
	{
		ScriptedWorkflowDefinition changed = new(async (context, _) => (await context.RequestApproval("security", DESCRIPTION, _oneHour).ConfigureAwait(true)).Reason);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState([Started(), Requested("approval-1")]),
			NewMessages = [To(new EventRaisedRecord { EventId = -1, Name = "poke" })],
		};

		WorkflowCheckpointRequest request = await RunAsync(workItem, changed).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, request.ReplayState.Status);
		Assert.Equal(["approval-1"], request.ClosedApprovalIds);
		Assert.Empty(request.OpenedApprovals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PoisonedWorkItem_ClosesTheOpenApproval()
	{
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState([Started(), Requested("approval-1")]),
			NewMessages = [To(new EventRaisedRecord { EventId = -1, Name = "poke" })],
			DequeueCount = 10,
		};

		WorkflowCheckpointRequest request = await RunAsync(workItem, WaitingWorkflow(), configure: dispatcher => dispatcher.Use((_, _) => Task.FromException(new InvalidOperationException("boom")))).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, request.ReplayState.Status);
		Assert.Equal(["approval-1"], request.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_WaitsForAnOpenApprovalAsItWaitsForATimer()
	{
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				_ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour);
				context.ContinueAsNew("next");
			}

			return Task.FromResult<string?>("done");
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Null(requested.NewExecution);

		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);
		WorkflowCheckpointRequest decided = await RunAsync(NextTurn(requested, Decide(approval, ApprovalDecision.Approve)), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, decided.NewExecution!.Reason);
		Assert.Empty(decided.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_AfterWithdrawingTheApproval_ClosesItWithTheTransition()
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			if (input is null)
			{
				using CancellationTokenSource withdraw = new();
				_ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour, withdraw.Token);
				await context.ReceiveEvent<string>("go").ConfigureAwait(true);
				Cancel(withdraw);
				context.ContinueAsNew("next");
			}

			return "done";
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		WorkflowCheckpointRequest continued = await RunAsync(NextTurn(requested, To(new EventRaisedRecord { EventId = -1, Name = "go" })), definition).ConfigureAwait(true);

		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, continued.NewExecution!.Reason);
		Assert.Equal([approval.ApprovalId], continued.ClosedApprovalIds);
		Assert.Empty(continued.OpenedApprovals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_AnApprovalAskedByTheNextGeneration_IsAddressedToIt()
	{
		ScriptedWorkflowDefinition definition = new(async (context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("next");
				return null;
			}

			return (await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true)).Reason;
		});

		WorkflowCheckpointRequest request = await RunAsync(Start(), definition).ConfigureAwait(true);

		Assert.Equal(request.NewExecution!.NewExecutionId, Assert.Single(request.OpenedApprovals).ExecutionId);
		Assert.Single(request.NewExecution.SeedState.NewEvents.OfType<ApprovalRequestedRecord>());
		Assert.Empty(request.ClosedApprovalIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_AsksAgainWithANewIdAndExpiry_AndRefusesDecisionsOnTheOldOne()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		ApprovalRequestedRecord old = Requested("old");
		WorkflowReplayState failedState = new([Started(), old, new ExecutionCompletedRecord { EventId = -1, Status = WorkflowStatus.Failed }]);
		WorkflowMessage stale = To(new ApprovalResolvedRecord { EventId = -1, TaskScheduledId = 0, ApprovalId = "old", Decision = ApprovalDecision.Approve });
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = failedState,
			// A decision made before the failure and claimed together with the rewind.
			NewMessages = [stale, new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};

		WorkflowCheckpointRequest rewound = await RunAsync(workItem, definition).ConfigureAwait(true);

		WorkflowApprovalRequest reissued = Assert.Single(rewound.OpenedApprovals);
		TurnStartedRecord turn = Assert.Single(rewound.ReplayState.NewEvents.OfType<TurnStartedRecord>());
		Assert.NotEqual("old", reissued.ApprovalId);
		Assert.Equal(rewound.NewExecution!.NewExecutionId, reissued.ExecutionId);
		Assert.Equal(0, reissued.TaskScheduledId);
		Assert.Equal(turn.Timestamp + _oneHour, reissued.ExpiresAt);

		Assert.Equal(["old"], rewound.ClosedApprovalIds);
		Assert.Equal(reissued.ApprovalId, Assert.Single(rewound.NewExecution.SeedState.Events.OfType<ApprovalRequestedRecord>()).ApprovalId);
		Assert.Empty(rewound.NewExecution.SeedState.Events.OfType<ApprovalResolvedRecord>());

		WorkflowCheckpointRequest retried = await RunAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition).ConfigureAwait(true);

		Assert.Empty(retried.OpenedApprovals);
		Assert.DoesNotContain(retried.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);

		// The old decision again: addressed to the superseded execution, and addressed to no execution at all.
		WorkflowMessage unpinned = new() { Event = stale.Event, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest late = await RunAsync(NextTurn(retried, stale, unpinned), definition).ConfigureAwait(true);

		Assert.DoesNotContain(late.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);

		WorkflowCheckpointRequest answered = await RunAsync(NextTurn(late, Decide(reissued, ApprovalDecision.Deny, "no")), definition).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.Single(answered.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal(nameof(ApprovalDecision.Deny), completion.Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_KeepsADecidedApproval()
	{
		WorkflowReplayState failedState = new(
		[
			Started(),
			Requested("approval-1"),
			new ApprovalResolvedRecord { EventId = -1, TaskScheduledId = 0, ApprovalId = "approval-1", Decision = ApprovalDecision.Approve },
			new StepScheduledRecord { EventId = 1, Name = "Apply" },
			new StepFailedRecord { EventId = -1, TaskScheduledId = 1, Reason = "boom" },
			new ExecutionCompletedRecord { EventId = 2, Status = WorkflowStatus.Failed },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = failedState,
			NewMessages = [To(new ExecutionRewoundRecord { EventId = -1, Reason = "retry" })],
		};

		WorkflowCheckpointRequest rewound = await RunAsync(workItem, WaitingWorkflow()).ConfigureAwait(true);

		Assert.Empty(rewound.OpenedApprovals);
		Assert.Empty(rewound.ClosedApprovalIds);
		Assert.Equal("approval-1", Assert.Single(rewound.NewExecution!.SeedState.Events.OfType<ApprovalRequestedRecord>()).ApprovalId);
		Assert.Single(rewound.NewExecution.SeedState.Events.OfType<ApprovalResolvedRecord>());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ADeniedApproval_KeepsItsDecisionAndReason()
	{
		ScriptedWorkflowDefinition definition = RefusableWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunAsync(NextTurn(requested, Decide(Assert.Single(requested.OpenedApprovals), ApprovalDecision.Deny, "no")), definition).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		WorkflowCheckpointRequest rewound = await RunAsync(NextTurn(failed, Rewind()), definition).ConfigureAwait(true);

		Assert.Empty(rewound.OpenedApprovals);
		Assert.Empty(rewound.ClosedApprovalIds);
		ApprovalResolvedRecord kept = Assert.Single(rewound.NewExecution!.SeedState.Events.OfType<ApprovalResolvedRecord>());
		Assert.Equal(ApprovalDecision.Deny, kept.Decision);
		Assert.Equal("no", kept.Reason);

		// The workflow replays the denial it kept, and fails as it did before.
		WorkflowCheckpointRequest retried = await RunAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition).ConfigureAwait(true);

		Assert.Empty(retried.OpenedApprovals);
		ExecutionCompletedRecord completion = Assert.Single(retried.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.Contains(nameof(ApprovalDecision.Deny), completion.Result, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ATimedOutApproval_IsAskedAgainAndTheOldDecisionAnswersNothing()
	{
		ScriptedWorkflowDefinition definition = RefusableWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowApprovalRequest old = Assert.Single(requested.OpenedApprovals);
		WorkflowMessage refusal = Decide(old, ApprovalDecision.TimeOut);
		WorkflowCheckpointRequest failed = await RunAsync(NextTurn(requested, refusal), definition).ConfigureAwait(true);
		Assert.Equal(WorkflowStatus.Failed, failed.ReplayState.Status);

		WorkflowCheckpointRequest rewound = await RunAsync(NextTurn(failed, Rewind()), definition).ConfigureAwait(true);

		WorkflowApprovalRequest asked = Assert.Single(rewound.OpenedApprovals);
		Assert.NotEqual(old.ApprovalId, asked.ApprovalId);
		Assert.Equal(old.TaskScheduledId, asked.TaskScheduledId);
		Assert.Equal(rewound.NewExecution!.NewExecutionId, asked.ExecutionId);
		Assert.Empty(rewound.ClosedApprovalIds);
		Assert.Empty(rewound.NewExecution.SeedState.Events.OfType<ApprovalResolvedRecord>());

		// The old decision again: addressed to the superseded execution, and addressed to no execution at all.
		WorkflowMessage unpinned = new() { Event = refusal.Event, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest retried = await RunAsync(NextTurn(rewound, [.. rewound.WorkflowMessages, refusal, unpinned]), definition).ConfigureAwait(true);

		Assert.DoesNotContain(retried.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);

		WorkflowCheckpointRequest approved = await RunAsync(NextTurn(retried, Decide(asked, ApprovalDecision.Approve)), definition).ConfigureAwait(true);

		Assert.Equal("applied", Assert.Single(approved.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ATimeoutFollowedOnlyByAStepThatFailed_IsAskedAgain()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			ApprovalResult result = await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true);
			if (result.Decision != ApprovalDecision.Approve)
			{
				await context.ScheduleStep<string>("Notify", null).ConfigureAwait(true);
				throw new InvalidOperationException("not approved");
			}

			return "applied";
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest notifying = await RunAsync(NextTurn(requested, Decide(Assert.Single(requested.OpenedApprovals), ApprovalDecision.TimeOut)), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunAsync(NextTurn(notifying, To(new StepFailedRecord { EventId = -1, TaskScheduledId = 1, Reason = "boom" })), definition).ConfigureAwait(true);

		WorkflowCheckpointRequest rewound = await RunAsync(NextTurn(failed, Rewind()), definition).ConfigureAwait(true);

		Assert.Single(rewound.OpenedApprovals);
		Assert.DoesNotContain(rewound.NewExecution!.SeedState.Events, e => e is StepScheduledRecord or ApprovalResolvedRecord);

		WorkflowCheckpointRequest retried = await RunAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition).ConfigureAwait(true);

		Assert.DoesNotContain(retried.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Empty(retried.StepMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ATimeoutTheWorkflowCarriedOnPast_Stands()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			ApprovalResult result = await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true);
			await context.ScheduleStep<string>("Record", null).ConfigureAwait(true);
			await context.ScheduleStep<string>("Apply", null).ConfigureAwait(true);
			return result.Decision.ToString();
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest recording = await RunAsync(NextTurn(requested, Decide(Assert.Single(requested.OpenedApprovals), ApprovalDecision.TimeOut)), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest applying = await RunAsync(NextTurn(recording, To(new StepCompletedRecord { EventId = -1, TaskScheduledId = 1 })), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunAsync(NextTurn(applying, To(new StepFailedRecord { EventId = -1, TaskScheduledId = 2, Reason = "boom" })), definition).ConfigureAwait(true);

		WorkflowCheckpointRequest rewound = await RunAsync(NextTurn(failed, Rewind()), definition).ConfigureAwait(true);

		Assert.Empty(rewound.OpenedApprovals);
		Assert.Single(rewound.NewExecution!.SeedState.Events.OfType<ApprovalResolvedRecord>());

		WorkflowCheckpointRequest retried = await RunAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition).ConfigureAwait(true);

		Assert.DoesNotContain(retried.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal(2, Assert.Single(retried.StepMessages).Event.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ATimeoutHandledByAFailureTheWorkflowCaught_Stands()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			ApprovalResult result = await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true);
			if (result.Decision == ApprovalDecision.TimeOut)
			{
				try
				{
					await context.ScheduleStep<string>("Escalate", null).ConfigureAwait(true);
				}
				catch (StepFailedException)
				{
					// Escalating is best effort.
				}
			}

			return await context.ScheduleStep<string>("Apply", null).ConfigureAwait(true);
		});
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest escalating = await RunAsync(NextTurn(requested, Decide(Assert.Single(requested.OpenedApprovals), ApprovalDecision.TimeOut)), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest applying = await RunAsync(NextTurn(escalating, To(new StepFailedRecord { EventId = -1, TaskScheduledId = 1, Reason = "boom" })), definition).ConfigureAwait(true);
		WorkflowCheckpointRequest failed = await RunAsync(NextTurn(applying, To(new StepFailedRecord { EventId = -1, TaskScheduledId = 2, Reason = "boom" })), definition).ConfigureAwait(true);

		WorkflowCheckpointRequest rewound = await RunAsync(NextTurn(failed, Rewind()), definition).ConfigureAwait(true);

		Assert.Empty(rewound.OpenedApprovals);
		Assert.Single(rewound.NewExecution!.SeedState.Events.OfType<ApprovalResolvedRecord>());

		WorkflowCheckpointRequest retried = await RunAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition).ConfigureAwait(true);

		Assert.DoesNotContain(retried.ReplayState.NewEvents, e => e is ExecutionCompletedRecord);
		Assert.Equal("Apply", Assert.IsType<StepScheduledRecord>(Assert.Single(retried.StepMessages).Event).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ATimedOutApproval_LeavesItsRowDecidedAndOpensANewOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		OffsetTimeProvider clock = new();
		ScriptedApprovalWorkflowStore store = new(clock);
		WorkflowStoreBinding binding = new(store);
		WorkflowClient client = new(store);
		ScriptedWorkflowDefinition definition = RefusableWorkflow();

		// A claim names the execution it is for, which is what the store then holds as the current one.
		WorkflowWorkItem start = Start();
		start.ExecutionId = "exec-1";

		WorkflowCheckpointRequest requested = await RunAsync(start, definition, timeProvider: clock).ConfigureAwait(true);
		await binding.CheckpointAsync(requested, ct).ConfigureAwait(true);
		string old = Assert.Single(requested.OpenedApprovals).ApprovalId;

		// Nobody decides, so the engine's timeout falls due and answers the workflow.
		clock.Advance(_oneHour + TimeSpan.FromMinutes(1));
		WorkflowOutboundMessage queued = Assert.Single(store.Approvals.TakeDueMessages());
		WorkflowWorkItem refused = NextTurn(requested, Assert.IsType<WorkflowMessage>(JsonPayloadSerializer.Default.Deserialize(queued.Payload, typeof(WorkflowMessage))));
		refused.ExecutionId = "exec-1";
		WorkflowCheckpointRequest failed = await RunAsync(refused, definition, timeProvider: clock).ConfigureAwait(true);
		await binding.CheckpointAsync(failed, ct).ConfigureAwait(true);

		WorkflowWorkItem rewinding = NextTurn(failed, Rewind());
		rewinding.ExecutionId = "exec-1";
		WorkflowCheckpointRequest rewound = await RunAsync(rewinding, definition, timeProvider: clock).ConfigureAwait(true);
		await binding.CheckpointAsync(rewound, ct).ConfigureAwait(true);
		string asked = Assert.Single(rewound.OpenedApprovals).ApprovalId;

		Assert.Equal(WorkflowApprovalStatus.TimedOut, (await store.GetApprovalAsync(old, ct).ConfigureAwait(true))!.Status);
		Assert.Equal(WorkflowApprovalStatus.Pending, (await store.GetApprovalAsync(asked, ct).ConfigureAwait(true))!.Status);
		Assert.Equal(WorkflowApprovalResolveResult.Expired, await client.ResolveApprovalAsync(old, new ApprovalResult(ApprovalDecision.Approve), "alex", ct).ConfigureAwait(true));
		Assert.Equal(WorkflowApprovalResolveResult.Accepted, await client.ResolveApprovalAsync(asked, new ApprovalResult(ApprovalDecision.Approve), "alex", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Rewind_ADecisionClaimedWithTheRewindOfASuspendedInstance_IsStillApplied()
	{
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowInstanceId target = new() { InstanceId = "inst-1" };
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState([Started(), Requested("approval-1"), new ExecutionSuspendedRecord { EventId = -1, Reason = "pause" }]),
			NewMessages =
			[
				new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = target },
				To(new ApprovalResolvedRecord { EventId = -1, TaskScheduledId = 0, ApprovalId = "approval-1", Decision = ApprovalDecision.Approve }),
			],
		};

		WorkflowCheckpointRequest rewound = await RunAsync(workItem, definition).ConfigureAwait(true);

		Assert.NotNull(rewound.NewExecution);
		Assert.Empty(rewound.OpenedApprovals);

		WorkflowMessage resume = new() { Event = new ExecutionResumedRecord { EventId = -1, Reason = "go" }, Instance = target };
		WorkflowCheckpointRequest resumed = await RunAsync(NextTurn(rewound, resume), definition).ConfigureAwait(true);

		Assert.Equal(nameof(ApprovalDecision.Approve), Assert.Single(resumed.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ClientDecision_ReachesTheWaitingWorkflow()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowWorkItem start = Start();

		// A claim names the execution it is for, which is what the store then holds as the current one.
		start.ExecutionId = "exec-1";
		WorkflowCheckpointRequest requested = await RunAsync(start, definition).ConfigureAwait(true);
		await new WorkflowStoreBinding(store).CheckpointAsync(requested, ct).ConfigureAwait(true);
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		WorkflowApprovalResolveResult result = await new WorkflowClient(store)
			.ResolveApprovalAsync(approval.ApprovalId, new ApprovalResult(ApprovalDecision.Deny, "no"), "alex", ct).ConfigureAwait(true);

		Assert.Equal(WorkflowApprovalResolveResult.Accepted, result);
		WorkflowOutboundMessage queued = Assert.Single(store.Approvals.TakeDueMessages());
		WorkflowMessage message = Assert.IsType<WorkflowMessage>(JsonPayloadSerializer.Default.Deserialize(queued.Payload, typeof(WorkflowMessage)));
		Assert.Equal("exec-1", message.Instance.ExecutionId);

		WorkflowCheckpointRequest answered = await RunAsync(NextTurn(requested, message), definition).ConfigureAwait(true);

		Assert.Equal(nameof(ApprovalDecision.Deny), Assert.Single(answered.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Request_OnADispatcherThatKeepsNoApprovals_FailsTheWorkflowAndSendsNothing()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			Task<string> step = context.ScheduleStep<string>("Before", null);
			ApprovalResult result = await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true);
			return result.Decision + await step.ConfigureAwait(true);
		});

		WorkflowCheckpointRequest request = await RunAsync(Start(), definition, supportsApprovals: false).ConfigureAwait(true);

		ExecutionCompletedRecord completion = Assert.Single(request.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>());
		Assert.Equal(WorkflowStatus.Failed, completion.Status);
		Assert.True(completion.FailureDetails!.IsNonRetriable);
		Assert.Contains(nameof(IWorkflowApprovalStore), completion.FailureDetails.ErrorMessage, StringComparison.Ordinal);
		Assert.DoesNotContain(request.ReplayState.NewEvents, e => e is ApprovalRequestedRecord or StepScheduledRecord);
		Assert.Empty(request.OpenedApprovals);
		Assert.Empty(request.StepMessages);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Terminate_InTheBatchThatAsks_StaysATerminationWhereApprovalsAreNotKept()
	{
		WorkflowWorkItem workItem = Start();
		workItem.NewMessages.Add(To(new ExecutionTerminatedRecord { EventId = -1, Input = "stop" }));

		WorkflowCheckpointRequest request = await RunAsync(workItem, WaitingWorkflow(), supportsApprovals: false).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Terminated, request.ReplayState.Status);
		Assert.Empty(request.OpenedApprovals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Worker_OverAStoreWithoutTheApprovalFacet_FailsTheRequestingWorkflow()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowStore store = new();
		store.EnqueueWorkflow(new WorkflowClaim
		{
			InstanceId = "inst-1",
			ExecutionId = "exec-1",
			ExecutionCreatedAt = DateTime.UtcNow,
			LockToken = "token",
			LockedUntil = DateTime.UtcNow.AddMinutes(10),
			Messages = [new WorkflowMessageEnvelope { MessageId = "m-0", Payload = JsonPayloadSerializer.Default.Serialize(To(Started()))! }],
		});
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		using WorkflowWorker worker = new(store);
		worker.AddWorkflows(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));

		await worker.StartAsync(ct).ConfigureAwait(true);
		WorkflowStoreCheckpoint checkpoint = await store.CheckpointFor("inst-1").WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, checkpoint.State!.Status);
		Assert.Contains(nameof(IWorkflowApprovalStore), checkpoint.State.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Null(checkpoint.Approvals);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Checkpoint_OpeningAnApprovalOnAStoreWithoutTheFacet_IsRefused()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowCheckpointRequest request = await RunAsync(Start(), WaitingWorkflow()).ConfigureAwait(true);
		WorkflowStoreBinding binding = new(new ScriptedWorkflowStore());

		await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(() => binding.CheckpointAsync(request, ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RequestApproval_InvalidArguments_FailTheTaskAndAskNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ReplayWorkflowRunContext context = new(_instance, new JsonPayloadSerializer());

		await Assert.ThrowsAsync<ArgumentException>(() => context.RequestApproval(" ", DESCRIPTION, _oneHour, ct)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => context.RequestApproval(GROUP, string.Empty, _oneHour, ct)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => context.RequestApproval(GROUP, DESCRIPTION, TimeSpan.Zero, ct)).ConfigureAwait(true);

		Assert.Empty(context.PendingActions);
		Assert.False(context.HasOpenTasks);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RequestApproval_OnAContextWithoutApprovalSupport_Throws()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		BareRunContext context = new();

		Assert.Throws<NotSupportedException>(() => { _ = context.RequestApproval(GROUP, DESCRIPTION, _oneHour, ct); });
	}

	/// <summary>A workflow that asks for one approval and returns the decision's name.</summary>
	private static ScriptedWorkflowDefinition WaitingWorkflow()
		=> new(async (context, _) => (await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true)).Decision.ToString());

	/// <summary>A workflow that asks for one approval and fails unless it is granted.</summary>
	private static ScriptedWorkflowDefinition RefusableWorkflow()
		=> new(async (context, _) =>
		{
			ApprovalResult result = await context.RequestApproval(GROUP, DESCRIPTION, _oneHour).ConfigureAwait(true);
			return result.Decision == ApprovalDecision.Approve ? "applied" : throw new InvalidOperationException($"The approval ended in {result.Decision}.");
		});

	private static WorkflowMessage Rewind()
		=> new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };

	private static void Cancel(CancellationTokenSource source) => source.Cancel();

	private static ExecutionStartedRecord Started() => new() { EventId = -1, Name = "TestWorkflow", Instance = _instance };

	private static ApprovalRequestedRecord Requested(string approvalId)
		=> new()
		{
			EventId = 0,
			ApprovalId = approvalId,
			GroupName = GROUP,
			Description = DESCRIPTION,
			Timeout = _oneHour,
			ExpiresAt = DateTime.UnixEpoch,
		};

	private static WorkflowMessage To(WorkflowEvent workflowEvent) => new() { Event = workflowEvent, Instance = _instance };

	/// <summary>Builds the message a store queues when an approval is decided.</summary>
	private static WorkflowMessage Decide(WorkflowApprovalRequest approval, ApprovalDecision decision, string? reason = null)
		=> new()
		{
			Event = new ApprovalResolvedRecord { EventId = -1, TaskScheduledId = approval.TaskScheduledId, ApprovalId = approval.ApprovalId, Decision = decision, Reason = reason },
			Instance = new WorkflowInstanceId { InstanceId = approval.InstanceId, ExecutionId = approval.ExecutionId },
		};

	private static WorkflowWorkItem Start()
		=> new()
		{
			InstanceId = "inst-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages = [To(Started())],
		};

	/// <summary>Builds the work item a store hands out once <paramref name="request"/> is checkpointed and <paramref name="messages"/> arrive.</summary>
	private static WorkflowWorkItem NextTurn(WorkflowCheckpointRequest request, params WorkflowMessage[] messages)
		=> new()
		{
			InstanceId = request.WorkItem.InstanceId,
			ReplayState = new WorkflowReplayState(request.NewExecution?.SeedState.Events ?? request.ReplayState.Events),
			NewMessages = [.. messages],
		};

	private static async Task<WorkflowCheckpointRequest> RunAsync(
		WorkflowWorkItem workItem,
		WorkflowDefinition definition,
		Action<WorkflowDispatcher>? configure = null,
		bool supportsApprovals = true,
		TimeProvider? timeProvider = null)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		int served = 0;
		using WorkflowDispatcher dispatcher = new(
			"approvals",
			(_, _) => Task.FromResult<WorkflowWorkItem?>(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			SupportsApprovals = supportsApprovals,
			TimeProvider = timeProvider ?? TimeProvider.System,
		};
		configure?.Invoke(dispatcher);

		await dispatcher.StartAsync(ct).ConfigureAwait(false);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(false);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(false);

		return result;
	}

	/// <summary>
	/// Asks for an approval through a real dispatcher, opens it in an in-memory store through the real binding, lets the
	/// clock pass its expiry and takes the engine's timeout, which answers the workflow and records the approval as timed out.
	/// </summary>
	private static async Task<(InMemoryWorkflowApprovalStore Store, WorkflowApprovalRequest Approval, OffsetTimeProvider Clock)> OpenAndTimeOutThroughTheEngineAsync()
	{
		OffsetTimeProvider clock = new();
		InMemoryWorkflowApprovalStore store = new() { TimeProvider = clock };
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition, timeProvider: clock).ConfigureAwait(false);
		store.ApplyCheckpoint(await CheckpointThroughTheBindingAsync(requested).ConfigureAwait(false));
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		// Nothing is due while the approval is open.
		Assert.Empty(store.TakeDueMessages());

		clock.Advance(_oneHour + TimeSpan.FromMinutes(1));
		WorkflowMessage timeout = Assert.IsType<WorkflowMessage>(JsonPayloadSerializer.Default.Deserialize(Assert.Single(store.TakeDueMessages()).Payload, typeof(WorkflowMessage)));
		WorkflowCheckpointRequest timedOut = await RunAsync(NextTurn(requested, timeout), definition, timeProvider: clock).ConfigureAwait(false);
		Assert.Equal(nameof(ApprovalDecision.TimeOut), Assert.Single(timedOut.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
		Assert.Equal(WorkflowApprovalStatus.TimedOut, (await store.GetApprovalAsync(approval.ApprovalId).ConfigureAwait(false))!.Status);

		return (store, approval, clock);
	}

	private static async Task<WorkflowStoreCheckpoint> CheckpointThroughTheBindingAsync(WorkflowCheckpointRequest request)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();

		await new WorkflowStoreBinding(store).CheckpointAsync(request, ct).ConfigureAwait(false);

		return await store.CheckpointFor(request.WorkItem.InstanceId).WaitAsync(_assertionTimeout, ct).ConfigureAwait(false);
	}

	/// <summary>A clock that runs with the system's and can be moved forward, so that an expiry passes without a wait.</summary>
	private sealed class OffsetTimeProvider : TimeProvider
	{
		private long _offsetTicks;

		public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

		public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);
	}

	/// <summary>A gate that records what it was told, and when it was told a close.</summary>
	private sealed class RecordingGate : IWorkflowApprovalGate
	{
		public ConcurrentQueue<string> Calls { get; } = new();

		public ConcurrentQueue<WorkflowApproval> Closed { get; } = new();

		public TaskCompletionSource ClosedSeen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default)
		{
			Calls.Enqueue($"open {approval.ApprovalId}");
			return Task.CompletedTask;
		}

		public Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
		{
			Calls.Enqueue($"close {approval.Request.ApprovalId} {approval.Status}");
			Closed.Enqueue(approval);
			ClosedSeen.TrySetResult();
			return Task.CompletedTask;
		}
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	/// <summary>A run context written before approvals existed: it overrides every abstract member and nothing more.</summary>
	private sealed class BareRunContext : WorkflowRunContext
	{
		public override WorkflowInstanceId Instance => _instance;

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => DateTime.UnixEpoch;

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => throw new NotSupportedException();
	}
}
