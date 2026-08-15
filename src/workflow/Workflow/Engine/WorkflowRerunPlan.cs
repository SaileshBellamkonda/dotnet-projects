// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// What running an execution again from one of its tasks does, or why it cannot be done.
/// </summary>
/// <remarks>Made by <see cref="WorkflowRerunPlanner"/>.</remarks>
public sealed class WorkflowRerunPlan
{
	/// <summary>Initializes a new instance of the <see cref="WorkflowRerunPlan"/> class.</summary>
	internal WorkflowRerunPlan()
	{
	}

	/// <summary>Gets why the execution cannot be run again from the task, or <see langword="null"/> if it can.</summary>
	public WorkflowRerunRefusal? Refusal { get; internal init; }

	/// <summary>Gets the refusal in words, or <see langword="null"/> if there is none.</summary>
	public string? RefusalReason { get; internal init; }

	/// <summary>Gets the tasks the execution ran that are run again, in the order history records them; empty when refused.</summary>
	/// <remarks>The new execution runs what the workflow asks for then, which need not be these tasks.</remarks>
	public IReadOnlyList<WorkflowRerunTask> TasksToRun { get; internal init; } = [];

	/// <summary>Gets the record that scheduled the picked task.</summary>
	internal WorkflowEvent? Picked { get; init; }

	/// <summary>Gets the instant of the turn that recorded the picked task.</summary>
	internal DateTime PickedTurnTime { get; init; }

	/// <summary>Gets the history the new execution replays: everything up to the end of the picked task's turn, without the tasks to ask for again.</summary>
	internal IReadOnlyList<WorkflowEvent> KeptHistory { get; init; } = [];

	/// <summary>Gets what arrived after the kept history and is delivered to the new execution: results of kept tasks, and external events.</summary>
	internal IReadOnlyList<WorkflowEvent> Inputs { get; init; } = [];

	/// <summary>Gets the names of the external events the new execution is given again, in order; one name per event.</summary>
	public IReadOnlyList<string> EventsToDeliver => [.. Inputs.OfType<EventRaisedRecord>().Select(static raised => raised.Name)];

	/// <summary>Gets the timers the kept history has not seen fire, which the new execution sets again.</summary>
	/// <remarks>
	/// The execution deadline keeps its instant. Any other timer is set for the time it had left when the picked task
	/// was asked for, so its recorded instant is not the one it fires at.
	/// </remarks>
	public IReadOnlyList<TimerCreatedRecord> PendingTimers { get; internal init; } = [];

	/// <summary>Gets the entities to release, locked only after the kept history and never released.</summary>
	/// <remarks>One the new execution locks again in its first turn is left held for it.</remarks>
	public IReadOnlyList<string> LocksToRelease { get; internal init; } = [];
}
