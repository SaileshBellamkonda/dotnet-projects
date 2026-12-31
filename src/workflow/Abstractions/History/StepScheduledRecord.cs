// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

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

	/// <summary>Gets the named limit the step runs under, or <see langword="null"/> when it names none.</summary>
	/// <remarks>Replay compares steps by name only, so it does not compare this, the priority or the fairness key.</remarks>
	public WorkflowStepLimit? Limit { get; init; }

	/// <summary>Gets the level the step waits in, or <see langword="null"/> for <see cref="WorkflowStepPriority.Normal"/>.</summary>
	/// <value><see cref="WorkflowStepPriority.High"/>, <see cref="WorkflowStepPriority.Low"/> or <see langword="null"/>.</value>
	/// <remarks>
	/// <see cref="WorkflowStepPriority.Normal"/> reads as <see langword="null"/>, which the wire form leaves out, so a
	/// history of steps that ask for no level keeps its shape.
	/// </remarks>
	public WorkflowStepPriority? Priority { get; init => field = value == WorkflowStepPriority.Normal ? null : value; }

	/// <summary>Gets the fairness key the step is counted and ordered by, or <see langword="null"/> when it has none.</summary>
	/// <remarks>
	/// It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as <see langword="null"/>, which the wire form leaves out.
	/// </remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }
}
