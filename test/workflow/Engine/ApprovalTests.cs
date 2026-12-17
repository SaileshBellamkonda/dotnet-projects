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
public sealed partial class ApprovalTests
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
}
