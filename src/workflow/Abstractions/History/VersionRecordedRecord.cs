// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a workflow's <c>GetVersion</c> call pinned <see cref="Value"/> for <see cref="VersionKey"/>, on
/// its first evaluation.
/// </summary>
public sealed class VersionRecordedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.VersionRecorded;

	/// <summary>Gets the version key this record pins a value for.</summary>
	public required string VersionKey { get; init; }

	/// <summary>Gets the pinned value, returned by every later <c>GetVersion</c> call for the same key regardless of the default it is called with.</summary>
	public required string Value { get; init; }

	/// <summary>Gets whether the call that wrote this record took a task id, which the first call for the same key must take again on every later replay.</summary>
	/// <remarks>
	/// <see langword="false"/> on a record carried across a continue-as-new, which took no task id in the new execution,
	/// and on a record persisted before this property existed, for which replay infers the answer from the history
	/// around the record. Omitted from the wire form when <see langword="false"/>, so such a record keeps its shape.
	/// </remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool ConsumesTaskId { get; init; }
}
