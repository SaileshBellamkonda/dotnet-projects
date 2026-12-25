// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The published state of one execution of an instance. The collections it holds are the store's own copies.
/// </summary>
internal sealed class InMemoryExecution
{
	/// <summary>Gets the instance id.</summary>
	internal required string InstanceId { get; init; }

	/// <summary>Gets the execution id.</summary>
	internal required string ExecutionId { get; init; }

	/// <summary>Gets when the execution was created.</summary>
	internal required DateTime CreatedAt { get; init; }

	/// <summary>Gets the name of the workflow.</summary>
	internal required string Name { get; init; }

	/// <summary>Gets the version of the workflow, empty for one started without a version.</summary>
	internal required string Version { get; init; }

	/// <summary>Gets or sets the status.</summary>
	internal required WorkflowStatus Status { get; set; }

	/// <summary>Gets or sets when the state was last written.</summary>
	internal required DateTime LastUpdatedAt { get; set; }

	/// <summary>Gets a value indicating whether the instance was hidden when the execution was created.</summary>
	internal bool IsHidden { get; init; }

	/// <summary>Gets or sets the input.</summary>
	internal string? Input { get; set; }

	/// <summary>Gets or sets the output.</summary>
	internal string? Output { get; set; }

	/// <summary>Gets or sets the custom status.</summary>
	internal string? CustomStatus { get; set; }

	/// <summary>Gets or sets the failure.</summary>
	internal FailureDetails? FailureDetails { get; set; }

	/// <summary>Gets or sets the tags.</summary>
	internal Dictionary<string, string> Tags { get; set; } = [];

	/// <summary>Gets or sets the instance id of the parent.</summary>
	internal string? ParentInstanceId { get; set; }

	/// <summary>Gets or sets the execution id of the parent.</summary>
	internal string? ParentExecutionId { get; set; }

	/// <summary>Gets or sets the id of the parent's task that started this execution.</summary>
	internal int? ParentTaskScheduleId { get; set; }

	/// <summary>Gets the time a deferred execution was created to start at.</summary>
	internal DateTime? ScheduledStartTime { get; init; }

	/// <summary>Gets or sets when the execution finished.</summary>
	internal DateTime? CompletedTime { get; set; }

	/// <summary>Gets or sets the size of the state.</summary>
	internal long Size { get; set; }

	/// <summary>Gets or sets the compressed size of the state.</summary>
	internal long CompressedSize { get; set; }

	/// <summary>Gets or sets the generation.</summary>
	internal int? Generation { get; set; }

	/// <summary>Gets or sets the names of the events the execution waits for.</summary>
	internal string[]? PendingEvents { get; set; }
}
