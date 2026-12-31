// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Tuning for one <see cref="WorkflowRunContext.ScheduleStep{TResult}(string, string?, StepScheduleOptions, object?[])"/> call.
/// </summary>
public sealed class StepScheduleOptions
{
	/// <summary>Gets how long a single attempt at this step may run before the worker fails it as timed out, or <see langword="null"/> for no attempt timeout.</summary>
	/// <remarks>
	/// Enforced by the worker (<c>StepDispatcher</c>), not by this context — this only carries the value onto the
	/// scheduled step's history and work item. The failure it produces on expiry is retriable by default, the same
	/// as any other transient step failure, so the workflow's normal retry composition applies unchanged.
	/// </remarks>
	public TimeSpan? AttemptTimeout { get; init; }

	/// <summary>Gets a token that, when canceled, abandons this call's local wait for the step's result.</summary>
	/// <remarks>
	/// Abandons the <em>wait</em>, not the step itself: unlike <see cref="WorkflowRunContext.CreateTimer{T}"/>'s
	/// own cancellation, a step already carries real work a worker may have started, so nothing here tries to
	/// withdraw it before it is dispatched. The step still runs to completion (or its own failure/timeout), and its
	/// eventual result is simply discarded once nothing is waiting for it.
	/// </remarks>
	public CancellationToken? AbandonToken { get; init; }

	/// <summary>Gets the named limit this step runs under, or <see langword="null"/> for none.</summary>
	/// <value>The limit, and the key it is counted by. A step names one limit at most.</value>
	/// <remarks>The limit key is stored and shown in clear text, so put no personal data in it.</remarks>
	public WorkflowStepLimit? Limit { get; init; }

	/// <summary>Gets the level this step waits in.</summary>
	/// <value>Defaults to <see cref="WorkflowStepPriority.Normal"/>.</value>
	public WorkflowStepPriority Priority { get; init; } = WorkflowStepPriority.Normal;

	/// <summary>Gets the fairness key of this step, or<see langword="null"/> to use the key of the instance.</summary>
	/// <value>The key that this step is shared out under.</value>
	/// <remarks>The key is stored and shown in clear text, so use a neutral tenant id and no personal data.</remarks>
	public string? FairnessKey { get; init; }
}
