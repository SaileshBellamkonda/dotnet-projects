// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a step task was scheduled for execution.
/// </summary>
public sealed class StepScheduledRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.StepScheduled;

	/// <summary>Gets the scheduled step's registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the scheduled step's registered version.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the serialized input the step was scheduled with, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the queryable key/value tags attached to this step's work item, if any.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <inheritdoc cref="ExecutionStartedRecord.TraceParent"/>
	public string? TraceParent { get; init; }

	/// <summary>Gets the W3C <c>tracestate</c> travelling with <see cref="TraceParent"/>, or <see langword="null"/> if there is none.</summary>
	/// <remarks>
	/// Carried because W3C requires vendor state to propagate with the context, and this is a genuine
	/// process boundary — dropping it would break propagation across the durable hop.
	/// <para>
	/// <strong>Truncated to <see langword="null"/> above 512 characters at every capture site.</strong> It is a
	/// caller-controlled string, it is persisted more than once per operation (a scheduled step writes it into both
	/// the history record and the outbound message), and nothing in the storage layer caps a payload. 512 is the
	/// W3C floor every vendor must be able to propagate, so nothing conformant is lost.
	/// </para>
	/// </remarks>
	public string? TraceState { get; init; }

	/// <summary>Gets how long a single attempt at this step may run before the worker fails it as timed out, or <see langword="null"/> for no attempt timeout.</summary>
	public TimeSpan? AttemptTimeout { get; init; }

	/// <summary>Gets which attempt of a retried call scheduled this step, counting from one, or <see langword="null"/> if no retry policy was involved.</summary>
	/// <remarks>
	/// Omitted from the wire form when <see langword="null"/>, so a step scheduled outside a retry keeps its shape and a
	/// history persisted before this property existed reads unchanged. Replay does not compare it. Where retries nest,
	/// the innermost one is recorded.
	/// </remarks>
	public int? Attempt { get; init; }
}
