// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcherTests
{
	/// <summary>Builds a workflow that runs <c>A</c>, compensates with <c>Undo</c> if it fails, and then runs <paramref name="last"/>.</summary>
	private static ScriptedWorkflowDefinition CompensatedThen(string last)
		=> new(async (context, _) =>
		{
			try
			{
				await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			}
			catch (StepFailedException)
			{
				await context.ScheduleStep<string>("Undo", null).ConfigureAwait(true);
			}

			return await context.ScheduleStep<string>(last, null).ConfigureAwait(true);
		});

	/// <summary>Starts <c>inst-1</c> and delivers each of <paramref name="turns"/> to it in a turn of its own.</summary>
	private static async Task<WorkflowCheckpointRequest> RunTurnsAsync(WorkflowDefinition definition, params WorkflowMessage[][] turns)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowCheckpointRequest latest = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct).ConfigureAwait(false);
		foreach (WorkflowMessage[] messages in turns)
		{
			latest = await RunSingleBatchAsync(NextTurn(latest, messages), definition, ct).ConfigureAwait(false);
		}

		return latest;
	}

	/// <summary>Rewinds a failed <c>inst-1</c> and runs the first turn of the new execution.</summary>
	private static async Task<(WorkflowCheckpointRequest Rewound, WorkflowCheckpointRequest Again)> RewindAndRunAsync(WorkflowCheckpointRequest failed, WorkflowDefinition definition, ILogger? logger = null)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowMessage rewind = new() { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };
		WorkflowCheckpointRequest rewound = await RunSingleBatchAsync(NextTurn(failed, rewind), definition, ct, logger: logger).ConfigureAwait(false);
		WorkflowCheckpointRequest again = await RunSingleBatchAsync(NextTurn(rewound, [.. rewound.WorkflowMessages]), definition, ct).ConfigureAwait(false);

		return (rewound, again);
	}

	/// <summary>Builds the failure of task <paramref name="taskId"/> of <c>inst-1</c>.</summary>
	private static WorkflowMessage Fails(int taskId)
		=> new() { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = taskId, Reason = "boom" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };

	/// <summary>Builds the completion of task <paramref name="taskId"/> of <c>inst-1</c>.</summary>
	private static WorkflowMessage Succeeds(int taskId)
		=> new() { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = taskId, Result = "\"ok\"" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } };

	/// <summary>Builds the history of an instance suspended after its one step failed.</summary>
	private static WorkflowReplayState SuspendedAfterAFailedStep(WorkflowInstanceId instance)
		=> new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
			new ExecutionSuspendedRecord { EventId = -1, Reason = "paused" },
			new StepFailedRecord { EventId = -1, TaskScheduledId = 0, Reason = "boom" },
		]);

	/// <summary>Builds the failure of the one step <paramref name="request"/> queued.</summary>
	private static WorkflowMessage FailedStep(WorkflowCheckpointRequest request)
	{
		WorkflowMessage work = Assert.Single(request.StepMessages);
		return new() { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = work.Event.EventId, Reason = "boom" }, Instance = work.Instance };
	}

	/// <summary>Builds the failure of every step <paramref name="request"/> queued.</summary>
	private static WorkflowMessage[] FailedSteps(WorkflowCheckpointRequest request)
		=> [.. request.StepMessages.Select(work => new WorkflowMessage { Event = new StepFailedRecord { EventId = -1, TaskScheduledId = work.Event.EventId, Reason = "boom" }, Instance = work.Instance })];

	/// <summary>Copies a delay timer as a worker without attempt numbers recorded it; any other event is returned as it is.</summary>
	private static WorkflowEvent WithoutRetryAttempt(WorkflowEvent recorded)
		=> recorded is TimerCreatedRecord timer
			? new TimerCreatedRecord { EventId = timer.EventId, FireAt = timer.FireAt, Timestamp = timer.Timestamp }
			: recorded;

	/// <summary>Builds the completion of the one step <paramref name="request"/> queued.</summary>
	private static WorkflowMessage CompletedStep(WorkflowCheckpointRequest request)
	{
		WorkflowMessage work = Assert.Single(request.StepMessages);
		return new() { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = work.Event.EventId, Result = "\"ok\"" }, Instance = work.Instance };
	}

	/// <summary>Builds what a store hands out for a failed <c>inst-1</c> once it is rewound: what was already waiting, then the rewind.</summary>
	private static WorkflowWorkItem FailedInstanceRewindWorkItem(WorkflowReplayState failedState, params WorkflowMessage[] waiting)
		=> new()
		{
			InstanceId = "inst-1",
			ReplayState = failedState,
			NewMessages = [.. waiting, new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};

	/// <summary>Describes one kind of wait at task id zero: the history that opened it, what ends it, and the code awaiting it.</summary>
	private static (WorkflowEvent Recorded, WorkflowEvent Arrived, Func<WorkflowRunContext, Task<string>> Wait) OutstandingWait(WorkflowEventType arrival)
		=> arrival switch
		{
			WorkflowEventType.StepCompleted => (
				new StepScheduledRecord { EventId = 0, Name = "A" },
				new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"ok\"" },
				context => context.ScheduleStep<string>("A", null)),
			WorkflowEventType.SubWorkflowCompleted => (
				new SubWorkflowCreatedRecord { EventId = 0, Name = "Child", InstanceId = "child-1" },
				new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"ok\"" },
				context => context.CreateSubWorkflow<string>("Child", null, "child-1", null)),
			WorkflowEventType.EntityCallCompleted => (
				new EntityCallScheduledRecord { EventId = 0, InstanceId = "@counter@a", Name = "get" },
				new EntityCallCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"ok\"" },
				context => context.CallEntity<string>("@counter@a", "get", null)),
			WorkflowEventType.EntityLockGranted => (
				new EntityLockRequestedRecord { EventId = 0, LockSet = ["@counter@a"], ReplyToInstanceId = "inst-1", TaskScheduledId = 0 },
				new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = 0 },
				async context =>
				{
					IAsyncDisposable section = await context.LockEntities(["@counter@a"]).ConfigureAwait(true);
					await section.DisposeAsync().ConfigureAwait(true);
					return "ok";
				}),
			WorkflowEventType.EventRaised => (
				new TurnCompletedRecord { EventId = -1 },
				new EventRaisedRecord { EventId = -1, Name = "go", Input = "\"ok\"" },
				context => context.ReceiveEvent<string>("go")),
			_ => throw new ArgumentOutOfRangeException(nameof(arrival), arrival, "No wait is described for this event type."),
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
