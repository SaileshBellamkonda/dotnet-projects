// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowCheckpointRequest"/>/<see cref="WorkflowNewExecution"/>'s shape (the
/// advisor-endorsed unified checkpoint model): a single checkpoint call always describes exactly one execution
/// (<see cref="WorkflowCheckpointRequest.ReplayState"/>) plus, only when a continue-as-new or rewind transition
/// occurred, exactly one new-execution seed — never a per-generation transition for a chained batch
/// (intermediate generations within one chained batch are never independently
/// durable).
/// </summary>
public sealed class WorkflowCheckpointRequestTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NewExecution_IsNullByDefault()
	{
		WorkflowCheckpointRequest request = new()
		{
			WorkItem = CreateWorkItem(),
			ReplayState = new WorkflowReplayState(),
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = [],
		};

		Assert.Null(request.NewExecution);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NewExecution_CarriesTheSeedStateAndReason()
	{
		WorkflowReplayState seedState = new();
		WorkflowNewExecution newExecution = new()
		{
			NewExecutionId = "new-execution-id",
			SeedState = seedState,
			Reason = WorkflowNewExecutionReason.ContinueAsNew,
		};

		WorkflowCheckpointRequest request = new()
		{
			WorkItem = CreateWorkItem(),
			ReplayState = new WorkflowReplayState(),
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = [],
			NewExecution = newExecution,
		};

		Assert.Equal("new-execution-id", request.NewExecution!.NewExecutionId);
		Assert.Same(seedState, request.NewExecution.SeedState);
		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, request.NewExecution.Reason);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OutboundMessageLists_AreIndependentlySettable()
	{
		WorkflowMessage stepMessage = CreateMessage();
		WorkflowMessage timerMessage = CreateMessage();
		WorkflowMessage workflowMessage = CreateMessage();

		WorkflowCheckpointRequest request = new()
		{
			WorkItem = CreateWorkItem(),
			ReplayState = new WorkflowReplayState(),
			StepMessages = [stepMessage],
			TimerMessages = [timerMessage],
			WorkflowMessages = [workflowMessage],
		};

		Assert.Same(stepMessage, Assert.Single(request.StepMessages));
		Assert.Same(timerMessage, Assert.Single(request.TimerMessages));
		Assert.Same(workflowMessage, Assert.Single(request.WorkflowMessages));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WorkflowNewExecutionReason_HasExactlyThreeMembers()
		=> Assert.Equal([WorkflowNewExecutionReason.ContinueAsNew, WorkflowNewExecutionReason.Rewind, WorkflowNewExecutionReason.Rerun], Enum.GetValues<WorkflowNewExecutionReason>());

	private static WorkflowWorkItem CreateWorkItem() => new() { InstanceId = "instance-1", ReplayState = new WorkflowReplayState(), NewMessages = [] };

	private static WorkflowMessage CreateMessage() => new()
	{
		Event = new TurnCompletedRecord { EventId = 1 },
		Instance = new WorkflowInstanceId { InstanceId = "instance-1" },
	};
}
