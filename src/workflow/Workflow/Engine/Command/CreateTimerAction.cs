// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that a durable timer be created.
/// </summary>
public sealed class CreateTimerAction : WorkflowAction
{
	/// <summary>Gets the UTC instant the timer should fire.</summary>
	public required DateTime FireAt { get; init; }

	/// <summary>Gets the name of the event this timer is racing as a receive timeout, or <see langword="null"/> for a plain timer raised through <see cref="WorkflowRunContext.CreateTimer{T}"/> directly.</summary>
	/// <remarks>Carried purely for the replay determinism check in <see cref="ReplayWorkflowRunContext.HandleTimerCreatedEvent"/> — it plays no role in when or whether the timer fires.</remarks>
	public string? EventName { get; init; }

	/// <summary>Gets whether this timer is a workflow-level execution deadline rather than a plain timer or a receive-timeout race.</summary>
	/// <remarks>
	/// Set by <see cref="WorkflowRunContext.SetDeadline"/> only. Read back by <see cref="ReplayWorkflowRunContext.HandleTimerFiredEvent"/>
	/// to distinguish an ordinary timer firing (resumes whatever awaited it) from a deadline firing (fails the
	/// execution unconditionally, regardless of what the body is doing).
	/// </remarks>
	public bool IsExecutionDeadline { get; init; }

	/// <summary>Gets the number, from one, of the retry attempt this timer is the delay after, or <see langword="null"/> for any other timer.</summary>
	public int? RetryAttempt { get; init; }
}
