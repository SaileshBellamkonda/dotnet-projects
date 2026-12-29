// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>What became of a message.</summary>
/// <remarks>
/// A consumer acknowledges a message that was accepted, is a duplicate or was filtered, dead letters a rejected one, and
/// keeps one that is unavailable or failed.
/// </remarks>
public enum WorkflowTriggerOutcome
{
	/// <summary>The workflow start, or the start of the relay that raises the event, is committed.</summary>
	Accepted = 0,

	/// <summary>A message with the same key was handled before, so nothing was started.</summary>
	Duplicate = 1,

	/// <summary>The filter of the subscription did not match, so nothing was started.</summary>
	Filtered = 2,

	/// <summary>The message can never be handled. <see cref="WorkflowTriggerResult.Reason"/> says why.</summary>
	Rejected = 3,

	/// <summary>The workflow store is away, or nothing can take the message now.</summary>
	Unavailable = 4,

	/// <summary>Handling this message failed while the store answers.</summary>
	Failed = 5,
}
