// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow instance continued as a new execution, carrying the new execution's input as
/// <see cref="ExecutionCompletedRecord.Result"/>.
/// </summary>
public sealed class ContinueAsNewRecord : ExecutionCompletedRecord
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ContinueAsNew;
}
