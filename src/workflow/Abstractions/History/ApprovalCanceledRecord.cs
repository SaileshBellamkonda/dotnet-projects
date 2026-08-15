// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that the workflow withdrew an approval nobody had decided, by canceling its token.
/// </summary>
/// <remarks>
/// Written only for a withdrawal. An approval left behind because its execution ended or was replaced is closed in
/// the store without a record.
/// </remarks>
public sealed class ApprovalCanceledRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ApprovalCanceled;

	/// <summary>Gets the <see cref="WorkflowEvent.EventId"/> of the <see cref="ApprovalRequestedRecord"/> that was withdrawn.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the identifier of the withdrawn approval.</summary>
	public required string ApprovalId { get; init; }
}
