// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a durable timer was created.
/// </summary>
public sealed class TimerCreatedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.TimerCreated;

	/// <summary>Gets the UTC instant the timer is scheduled to fire.</summary>
	public required DateTime FireAt { get; init; }

	/// <summary>Gets the W3C <c>traceparent</c> of the turn that created this timer, or <see langword="null"/> if it was created outside a trace.</summary>
	/// <remarks>
	/// The turn a fired timer resumes only inherits the execution-start parent by default, losing the specific
	/// "this turn created this timer" link a long-running suspend/resume otherwise has no way to recover. The
	/// dispatcher looks this record back up by <see cref="TimerFiredRecord.TimerId"/> and adds it as a link on the
	/// firing turn's span, the same way <see cref="EventRaisedRecord.TraceParent"/> already does for external
	/// events. See <see cref="ExecutionStartedRecord.TraceParent"/> for why this is a plain string.
	/// </remarks>
	public string? TraceParent { get; init; }

	/// <inheritdoc cref="StepScheduledRecord.TraceState"/>
	public string? TraceState { get; init; }

	/// <summary>Gets the name of the event this timer raced as a receive timeout, or <see langword="null"/> for a plain timer.</summary>
	/// <remarks>Omitted from the wire form when <see langword="null"/>, so a timer unrelated to any receive leaves no trace of this field and existing goldens do not change.</remarks>
	public string? EventName { get; init; }

	/// <summary>Gets whether this timer is a workflow-level execution deadline rather than a plain timer or a receive-timeout race.</summary>
	/// <remarks>Omitted from the wire form when <see langword="false"/>, so a timer unrelated to any deadline leaves no trace of this field and existing goldens do not change.</remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool IsExecutionDeadline { get; init; }

	/// <summary>Gets the number, from one, of the retry attempt this delay follows, or <see langword="null"/> for a timer that is not a retry delay.</summary>
	/// <remarks>
	/// Also <see langword="null"/> on a delay recorded before the property existed; omitted from the wire form then. A
	/// retried call whose delays carry it gets its whole budget again when the instance is rewound. A worker that
	/// predates the property ignores it and replays such a history differently, so upgrade all workers together.
	/// </remarks>
	public int? RetryAttempt { get; init; }
}
