// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>What a <see cref="RunGraphNode"/> stands for.</summary>
public enum RunGraphNodeKind
{
	/// <summary>The start of the execution; carries the instance's input.</summary>
	Start,

	/// <summary>The end of the execution; carries the instance's output.</summary>
	End,

	/// <summary>Takes the place of <see cref="End"/> for an execution that continued as a new execution.</summary>
	ContinuedAsNew,

	/// <summary>A scheduled step.</summary>
	Step,

	/// <summary>A created sub-workflow.</summary>
	SubWorkflow,

	/// <summary>A call to a durable entity.</summary>
	EntityCall,

	/// <summary>An external event: a wait with a timeout, or an event that arrived without such a wait.</summary>
	EventWait,

	/// <summary>A durable timer.</summary>
	Timer,

	/// <summary>A lock on one or more durable entities, from its request to its release.</summary>
	EntityLock,

	/// <summary>An approval a group was asked for, from the request to its decision, expiry or withdrawal.</summary>
	Approval,
}
