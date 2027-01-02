// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Tuning for a step client created via <see cref="WorkflowRunContextExtensions.CreateClient{T}(WorkflowRunContext, StepCallOptions, string?)"/>,
/// applied to every method call on the returned proxy.
/// </summary>
public sealed class StepCallOptions
{
	/// <summary>Gets how long a single attempt at a step may run before the worker fails it as timed out, or <see langword="null"/> for no attempt timeout.</summary>
	/// <remarks>Carried onto every call as <see cref="Engine.StepScheduleOptions.AttemptTimeout"/> — see that property's own remarks for how it is enforced.</remarks>
	public TimeSpan? AttemptTimeout { get; init; }

	/// <summary>Gets how long a step call may take across every attempt combined, including retries, or <see langword="null"/> for no total timeout.</summary>
	/// <remarks>
	/// Enforced by <see cref="Internal.StepDeadlineProxy"/> racing a durable workflow timer against the call, layered
	/// on top of whatever <see cref="Retry"/> and <see cref="AttemptTimeout"/> already produce — see that type's own
	/// remarks for how the race abandons the wait without disturbing the step itself. A call that loses the race
	/// throws <see cref="Engine.Exceptions.StepDeadlineExceededException"/>.
	/// </remarks>
	public TimeSpan? TotalTimeout { get; init; }

	/// <summary>Gets the retry policy to wrap every call with, or <see langword="null"/> for no retry — a single attempt per call.</summary>
	public StepRetryPolicy? Retry { get; init; }

	/// <summary>Gets the named limit every call runs under, or <see langword="null"/> for none.</summary>
	/// <value>Carried onto every call as <see cref="Engine.StepScheduleOptions.Limit"/>.</value>
	public WorkflowStepLimit? Limit { get; init; }

	/// <summary>Gets the level every call waits in.</summary>
	/// <value>Defaults to <see cref="WorkflowStepPriority.Normal"/>.</value>
	public WorkflowStepPriority Priority { get; init; } = WorkflowStepPriority.Normal;

	/// <summary>Gets the fairness key of every call, or <see langword="null"/> to use the key of the instance.</summary>
	/// <value>Carried onto every call as <see cref="Engine.StepScheduleOptions.FairnessKey"/>.</value>
	public string? FairnessKey { get; init; }
}
