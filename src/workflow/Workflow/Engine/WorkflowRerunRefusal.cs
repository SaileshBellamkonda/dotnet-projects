// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Why an execution cannot be run again from a task.
/// </summary>
public enum WorkflowRerunRefusal
{
	/// <summary>There is no such instance, or its history records no execution.</summary>
	InstanceNotFound,

	/// <summary>The instance has moved on from the execution the request was made for.</summary>
	StaleExecution,

	/// <summary>The execution is not completed, failed or terminated.</summary>
	NotFinished,

	/// <summary>The instance is a durable entity.</summary>
	EntityInstance,

	/// <summary>The instance is a sub-workflow; run its parent again instead.</summary>
	SubWorkflowInstance,

	/// <summary>The sequence number names no record that scheduled a step, sub-workflow, entity call or approval.</summary>
	NotATask,

	/// <summary>The task was recorded by the turn that ended the execution.</summary>
	StartedInFinalTurn,

	/// <summary>A critical section was entered before the task and left only after it, or never left, so it would not be held again.</summary>
	CriticalSectionOpen,

	/// <summary>A sub-workflow that would run again was given its instance id by the workflow, and that instance already exists.</summary>
	SubWorkflowInstanceIdChosen,

	/// <summary>The execution deadline in force when the task was asked for has passed.</summary>
	DeadlinePassed,

	/// <summary>The registered workflow does not replay the kept history and ask for the picked task again.</summary>
	NotReplayable,

	/// <summary>The workflow would ask for an approval, and the workflow store keeps none.</summary>
	ApprovalsUnsupported,

	/// <summary>The worker kept failing while it prepared the new execution, and gave up.</summary>
	ProcessingFailed,

	/// <summary>The workflow store cannot deliver a request to run again to a finished instance.</summary>
	RerunUnsupported,
}
