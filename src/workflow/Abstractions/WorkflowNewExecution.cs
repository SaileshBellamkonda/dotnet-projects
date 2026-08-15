// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Describes the new execution a <see cref="WorkflowCheckpointRequest"/> starts, atomically with finalizing the
/// execution it supersedes.
/// </summary>
/// <remarks>
/// Mirrors the continued-as-new checkpoint shape that storage providers already handle. <see cref="SeedState"/>'s entire
/// <see cref="WorkflowReplayState.NewEvents"/> list is the new execution's complete initial history — there is
/// no "past" for an execution that has never been persisted before.
/// </remarks>
public sealed record WorkflowNewExecution
{
	/// <summary>Gets the identifier assigned to the new execution.</summary>
	public required string NewExecutionId { get; init; }

	/// <summary>Gets the new execution's complete initial replay state, to be persisted as its starting history.</summary>
	public required WorkflowReplayState SeedState { get; init; }

	/// <summary>Gets why this new execution is being started.</summary>
	public required WorkflowNewExecutionReason Reason { get; init; }
}
