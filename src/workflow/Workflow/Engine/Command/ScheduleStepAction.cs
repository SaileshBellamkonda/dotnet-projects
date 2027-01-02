// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that a step task be scheduled for execution.
/// </summary>
public sealed class ScheduleStepAction : WorkflowAction
{
	/// <summary>Gets the step's registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the step's registered version.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the step's serialized input, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the queryable key/value tags to attach to this step's work item, if any.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets how long a single attempt at this step may run before the worker fails it as timed out, or <see langword="null"/> for no attempt timeout.</summary>
	public TimeSpan? AttemptTimeout { get; init; }

	/// <summary>Gets or sets which attempt of a retried call schedules this step, counting from one, or <see langword="null"/> if no retry policy is involved.</summary>
	/// <remarks>Settable: a retry budget that starts again while the step is not yet recorded makes it the first attempt.</remarks>
	public int? Attempt { get; set; }

	/// <summary>Gets the named limit the step runs under, or <see langword="null"/> when it names none.</summary>
	/// <value>The limit that the step call states.</value>
	public WorkflowStepLimit? Limit { get; init; }

	/// <summary>Gets the level the step waits in.</summary>
	/// <value>Defaults to <see cref="WorkflowStepPriority.Normal"/>.</value>
	public WorkflowStepPriority Priority { get; init; } = WorkflowStepPriority.Normal;

	/// <summary>Gets the fairness key that the step call states, or <see langword="null"/> to use the key of the instance.</summary>
	/// <value>The key of this step alone.</value>
	public string? FairnessKey { get; init; }
}
