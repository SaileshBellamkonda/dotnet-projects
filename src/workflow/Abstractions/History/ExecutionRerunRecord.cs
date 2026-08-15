// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a finished execution was run again from one of its tasks.
/// </summary>
/// <remarks>
/// The request sent to the instance and, in the history of the execution it creates, the mark of where the old history
/// was cut: what precedes it was kept, and what follows it was decided by the new execution. A worker whose binary
/// predates this record cannot read a message or history that carries it, so upgrade all workers before asking for one.
/// </remarks>
public sealed class ExecutionRerunRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.ExecutionRerun;

	/// <summary>Gets the sequence number, in the history run again, of the record that scheduled the picked task.</summary>
	public required long FromSequenceNumber { get; init; }

	/// <summary>Gets the execution the request was made for; the request is refused if the instance has moved on to another.</summary>
	public required string ExpectedExecutionId { get; init; }

	/// <summary>Gets the caller-supplied reason, or <see langword="null"/> if none was supplied.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets the W3C <c>traceparent</c> of the operation that made the request, or <see langword="null"/> if it was made outside a trace.</summary>
	/// <remarks>See <see cref="ExecutionRewoundRecord.TraceParent"/>.</remarks>
	public string? TraceParent { get; init; }

	/// <inheritdoc cref="StepScheduledRecord.TraceState"/>
	public string? TraceState { get; init; }
}
