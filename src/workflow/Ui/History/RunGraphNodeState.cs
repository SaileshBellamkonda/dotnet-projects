// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>The state of a <see cref="RunGraphNode"/> according to the execution's history.</summary>
public enum RunGraphNodeState
{
	/// <summary>Not reached: an execution that has not started, or the end of one that has not ended.</summary>
	Pending,

	/// <summary>A step, sub-workflow or entity call that was scheduled and has no recorded outcome yet.</summary>
	Scheduled,

	/// <summary>A timer, event wait, lock request or approval that has not resolved yet.</summary>
	Waiting,

	/// <summary>A granted entity lock that has not been released.</summary>
	Held,

	/// <summary>Finished successfully: for a lock, released; for an event, received; for a timer, fired.</summary>
	Completed,

	/// <summary>Finished with a failure.</summary>
	Failed,

	/// <summary>An event wait whose timeout fired before the event arrived, or an approval nobody decided in time.</summary>
	TimedOut,

	/// <summary>The execution was terminated.</summary>
	Terminated,

	/// <summary>The execution was canceled, or an approval was withdrawn before anyone decided it.</summary>
	Canceled,

	/// <summary>The execution continued as a new execution.</summary>
	ContinuedAsNew,

	/// <summary>
	/// The execution ended and its history records no outcome for this node, which does not say whether the work
	/// finished or how.
	/// </summary>
	NotRecorded,

	/// <summary>An approval that was granted.</summary>
	Approved,

	/// <summary>An approval that was refused.</summary>
	Denied,

	/// <summary>
	/// A scheduled step that waits for a worker. History does not say this: <see cref="RunGraphStepStates"/> adds it from
	/// the step queue.
	/// </summary>
	Queued,

	/// <summary>
	/// A scheduled step that a worker holds. History does not say this: <see cref="RunGraphStepStates"/> adds it from the
	/// step queue.
	/// </summary>
	Running,
}
