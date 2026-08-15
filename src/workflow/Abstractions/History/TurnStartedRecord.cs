// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a dispatch turn began processing a batch of messages.
/// </summary>
public sealed class TurnStartedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.TurnStarted;

	/// <summary>Gets or sets the results of the global steps this turn computed.</summary>
	/// <value>The results in the order they were computed, or <see langword="null"/> when the turn computed none.</value>
	/// <remarks>
	/// Settable because the record is created before the workflow runs. Set it only on the record of the turn that is
	/// running, and only to a list with entries, so that a turn without results keeps the wire form it always had.
	/// </remarks>
	public IReadOnlyList<GlobalStepResult>? GlobalResults { get; set; }
}
