// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class ApprovalTests
{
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
}
