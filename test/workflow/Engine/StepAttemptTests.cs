// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves a step scheduled under a retry policy records which attempt it is, counting from one, without adding
/// actions or moving task ids — so a history persisted before steps carried the number replays unchanged.
/// </summary>
public sealed class StepAttemptTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };
	private static readonly StepRetryPolicy _retry = new(TimeSpan.FromSeconds(1), maxAttempts: 3);

	internal interface IAttemptSteps
	{
		[Step(Name = "A", Version = "1.0")]
		Task<string?> EchoAsync();
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_ARetriedStep_NumbersEachAttemptFromOne(int failedAttempts)
	{
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(_retry, () => context.ScheduleStep<string>("A", null)));
		List<WorkflowEvent> history = [];
		for (int failed = 0; failed < failedAttempts; failed++)
		{
			history.AddRange(FailedAttempt(stepTaskId: failed * 2, name: "A"));
		}

		ScheduleStepAction action = Assert.IsType<ScheduleStepAction>(Assert.Single(Execute(definition, [.. history])));

		Assert.Equal(failedAttempts * 2, action.Id);
		Assert.Equal(failedAttempts + 1, action.Attempt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_AStepClientWithARetryPolicy_NumbersTheStepItSchedules()
	{
		ScriptedWorkflowDefinition definition = new((context, _) => context.CreateRetryableClient<IAttemptSteps>(_retry).EchoAsync());

		ScheduleStepAction action = Assert.IsType<ScheduleStepAction>(Assert.Single(Execute(definition, [.. FailedAttempt(stepTaskId: 0, name: "A")])));

		Assert.Equal(2, action.Attempt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_AttemptNumber_FollowsTheRetriedCallAcrossAwaitsAndNoFurther()
	{
		ScriptedWorkflowDefinition definition = new(async (context, _) =>
		{
			await context.ScheduleStep<string>("Before", null).ConfigureAwait(true);
			await context.RetryAsync(_retry, async () =>
			{
				await context.ScheduleStep<string>("First", null).ConfigureAwait(true);
				return await context.ScheduleStep<string>("Second", null).ConfigureAwait(true);
			}).ConfigureAwait(true);
			return await context.ScheduleStep<string>("After", null).ConfigureAwait(true);
		});
		WorkflowEvent[] untilSecond = [.. Completed(0, "Before"), .. Completed(1, "First")];

		ScheduleStepAction before = Assert.IsType<ScheduleStepAction>(Assert.Single(Execute(definition)));
		ScheduleStepAction second = Assert.IsType<ScheduleStepAction>(Assert.Single(Execute(definition, untilSecond)));
		ScheduleStepAction after = Assert.IsType<ScheduleStepAction>(Assert.Single(Execute(definition, [.. untilSecond, .. Completed(2, "Second")])));

		Assert.Null(before.Attempt);
		Assert.Equal("Second", second.Name);
		Assert.Equal(1, second.Attempt);
		Assert.Equal("After", after.Name);
		Assert.Null(after.Attempt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_NestedRetries_RecordTheInnermostAndRestoreTheOuterOne()
	{
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(_retry, async () =>
		{
			await context.RetryAsync(_retry, () => context.ScheduleStep<string>("Inner", null)).ConfigureAwait(true);
			return await context.ScheduleStep<string>("Outer", null).ConfigureAwait(true);
		}));

		// The outer call's first attempt fails on its second step, so everything after the timer is its second.
		WorkflowEvent[] secondOuterAttempt = [.. Completed(0, "Inner"), .. FailedAttempt(stepTaskId: 1, name: "Outer")];

		ScheduleStepAction inner = Assert.IsType<ScheduleStepAction>(Assert.Single(Execute(definition, secondOuterAttempt)));
		ScheduleStepAction outer = Assert.IsType<ScheduleStepAction>(Assert.Single(Execute(definition, [.. secondOuterAttempt, .. Completed(3, "Inner")])));

		Assert.Equal(1, inner.Attempt);
		Assert.Equal("Outer", outer.Name);
		Assert.Equal(2, outer.Attempt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Execute_AHistoryRecordedWithoutAttemptNumbers_ReplaysUnchanged()
	{
		ScriptedWorkflowDefinition definition = new((context, _) => context.RetryAsync(_retry, () => context.ScheduleStep<string>("A", null)));

		IReadOnlyList<WorkflowAction> actions = Execute(definition, [.. FailedAttempt(stepTaskId: 0, name: "A"), .. Completed(2, "A")]);

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(actions));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		Assert.Equal("ok", completion.Result);
		Assert.Equal(3, completion.Id);
	}

	/// <summary>The history of one attempt that failed, including the backoff timer that follows it, with no attempt number recorded.</summary>
	private static WorkflowEvent[] FailedAttempt(int stepTaskId, string name)
		=>
		[
			new StepScheduledRecord { EventId = stepTaskId, Name = name },
			new StepFailedRecord { EventId = -1, TaskScheduledId = stepTaskId, Reason = "boom" },
			new TimerCreatedRecord { EventId = stepTaskId + 1, FireAt = DateTime.UnixEpoch },
			new TimerFiredRecord { EventId = -1, TimerId = stepTaskId + 1, FireAt = DateTime.UnixEpoch },
		];

	private static WorkflowEvent[] Completed(int stepTaskId, string name)
		=>
		[
			new StepScheduledRecord { EventId = stepTaskId, Name = name },
			new StepCompletedRecord { EventId = -1, TaskScheduledId = stepTaskId, Result = "\"ok\"" },
		];

	private static IReadOnlyList<WorkflowAction> Execute(WorkflowDefinition definition, params WorkflowEvent[] history)
	{
		WorkflowReplayState state = new([new TurnStartedRecord { EventId = -1 }, new ExecutionStartedRecord { EventId = -1, Instance = _instance }, .. history]);
		return new WorkflowReplayExecutor(state, definition).Execute();
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}
}
