// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>One entry of an execution's log.</summary>
internal sealed record WorkflowLogEntryResponse
{
	/// <summary>Gets the entry's position in its execution's log: the cursor a later read continues after.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets when the entry was written.</summary>
	public required DateTimeOffset Timestamp { get; init; }

	/// <summary>Gets the severity, as its published name.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Level { get; init; }

	/// <summary>Gets the logger category that wrote the entry.</summary>
	public required string Category { get; init; }

	/// <summary>Gets the numeric id of the logged event, or zero when it has none.</summary>
	public int EventId { get; init; }

	/// <summary>Gets the name of the logged event, when it has one.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets the formatted message.</summary>
	public required string Message { get; init; }

	/// <summary>Gets the logged exception as text, when one was logged.</summary>
	public string? ExceptionText { get; init; }

	/// <summary>Gets the task id of the step that wrote the entry, or <see langword="null"/> for one the workflow wrote.</summary>
	public int? TaskId { get; init; }

	/// <summary>Gets the name of the step that wrote the entry, or <see langword="null"/> for one the workflow wrote.</summary>
	public string? StepName { get; init; }

	/// <summary>Maps a stored entry onto this API's shape.</summary>
	/// <param name="entry">The entry to map.</param>
	/// <returns>The entry as this API reports it.</returns>
	public static WorkflowLogEntryResponse From(WorkflowLogEntry entry)
	{
		ArgumentNullException.ThrowIfNull(entry);

		return new WorkflowLogEntryResponse
		{
			SequenceNumber = entry.SequenceNumber,
			Timestamp = new DateTimeOffset(DateTime.SpecifyKind(entry.Timestamp, DateTimeKind.Utc)),
			Level = entry.Level.ToString(),
			Category = entry.Category,
			EventId = entry.EventId,
			EventName = entry.EventName,
			Message = entry.Message,
			ExceptionText = entry.ExceptionText,
			TaskId = entry.TaskId,
			StepName = entry.StepName,
		};
	}
}
