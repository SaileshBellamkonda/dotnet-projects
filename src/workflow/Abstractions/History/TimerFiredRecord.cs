// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a durable timer fired.
/// </summary>
public sealed class TimerFiredRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.TimerFired;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="TimerCreatedRecord"/> this firing corresponds to.</summary>
	public required int TimerId { get; init; }

	/// <summary>Gets the UTC instant the timer fired.</summary>
	public required DateTime FireAt { get; init; }
}
