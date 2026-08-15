// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>One log entry of an execution, as <see cref="IWorkflowLogStore"/> keeps it.</summary>
/// <remarks>
/// The text is stored as given: whatever has to be redacted must already be redacted.
/// </remarks>
public sealed record WorkflowLogEntry
{
	/// <summary>Gets the entry's position in its execution's log, from one. Assigned by the store, and ignored on an append.</summary>
	public long SequenceNumber { get; init; }

	/// <summary>Gets the UTC instant the entry was written.</summary>
	public required DateTime Timestamp { get; init; }

	/// <summary>Gets the entry's severity.</summary>
	public required WorkflowLogLevel Level { get; init; }

	/// <summary>Gets the logger category that wrote the entry.</summary>
	public required string Category { get; init; }

	/// <summary>Gets the numeric id of the logged event, or zero when it has none.</summary>
	public int EventId { get; init; }

	/// <summary>Gets the name of the logged event, or <see langword="null"/> when it has none.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets the formatted message.</summary>
	public required string Message { get; init; }

	/// <summary>Gets the logged exception as text, or <see langword="null"/> when none was logged.</summary>
	public string? ExceptionText { get; init; }

	/// <summary>Gets the task id of the step that wrote the entry, or <see langword="null"/> for one the workflow itself wrote.</summary>
	public int? TaskId { get; init; }

	/// <summary>Gets the name of the step that wrote the entry, or <see langword="null"/> for one the workflow itself wrote.</summary>
	public string? StepName { get; init; }
}
