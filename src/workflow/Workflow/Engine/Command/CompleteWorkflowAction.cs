// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that the workflow instance's current execution be finalized — completed, failed, terminated, or
/// continued as a new execution.
/// </summary>
/// <remarks>
/// <see cref="CarryoverEvents"/> is a get-only mutable list rather than an <c>init</c>-settable one, deliberately
/// diverging from this repo's usual "DTOs are <c>sealed record</c> with <c>required</c>+<c>init</c>" convention —
/// this is a command object built incrementally over the course of one <see cref="WorkflowReplayExecutor.Execute"/>
/// call (external events raised while a continue-as-new is pending are appended to it as they arrive), then read
/// once by the dispatcher after execution finishes.
/// </remarks>
public sealed class CompleteWorkflowAction : WorkflowAction
{
	/// <summary>Gets this execution's final lifecycle status.</summary>
	public required WorkflowStatus Status { get; init; }

	/// <summary>Gets the serialized result of a successful completion, or <see langword="null"/> if not applicable.</summary>
	public string? Result { get; init; }

	/// <summary>Gets the details of the failure that ended this execution, if <see cref="Status"/> is <see cref="WorkflowStatus.Failed"/>.</summary>
	public FailureDetails? FailureDetails { get; init; }

	/// <summary>Gets the registered version the next execution should run under, for a continue-as-new transition, or <see langword="null"/> to keep the current version.</summary>
	public string? NewVersion { get; init; }

	/// <summary>Gets the events that should be replayed into the next execution generation, for a continue-as-new transition.</summary>
	public IList<WorkflowEvent> CarryoverEvents { get; } = [];
}
