// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>What <see cref="IWorkflowChangeFeed"/> says happened to an instance, or that the watcher must read again.</summary>
/// <remarks>
/// A kind is a hint about which read to repeat, never a description of the change: the history, the state and the step
/// queue of the instance are what a watcher reads to learn what the change was.
/// </remarks>
public enum WorkflowChangeKind
{
	/// <summary>
	/// Not a change of one instance: the watcher may have missed any number of them and must read what it shows again.
	/// </summary>
	/// <remarks>
	/// Always the first item of a watch, and sent again whenever the feed could have dropped a change: after its source
	/// connection was lost and came back, and when the watcher fell too far behind to be told each change.
	/// </remarks>
	ResyncRequired = 0,

	/// <summary>An instance was created, or replaced by a new execution of the same id.</summary>
	Created,

	/// <summary>A turn of the instance was checkpointed: history, state or the steps it scheduled changed.</summary>
	Checkpointed,

	/// <summary>A worker claimed a step of the instance, so it reads as running.</summary>
	StepClaimed,

	/// <summary>A step of the instance was completed and is gone from the step queue.</summary>
	StepCompleted,

	/// <summary>A worker gave a step of the instance back, so it reads as queued again.</summary>
	StepAbandoned,

	/// <summary>A decision on an approval of the instance was accepted.</summary>
	ApprovalResolved,
}
