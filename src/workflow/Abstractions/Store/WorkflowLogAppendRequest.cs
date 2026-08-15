// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Entries to append to one execution's log, with the limits the store applies to them.</summary>
public sealed record WorkflowLogAppendRequest
{
	/// <summary>Gets the instance the entries belong to.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution the entries belong to.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the entries, in the order they were written.</summary>
	public required IReadOnlyList<WorkflowLogEntry> Entries { get; init; }

	/// <summary>Gets the most UTF-8 bytes one entry's message and exception text keep together; what is beyond is cut off.</summary>
	public int MaxEntryBytes { get; init; } = WorkflowLogLimits.DEFAULT_MAX_ENTRY_BYTES;

	/// <summary>Gets the most entries the execution keeps, the marker that says the limit was reached not counted.</summary>
	public int MaxEntriesPerExecution { get; init; } = WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION;
}
