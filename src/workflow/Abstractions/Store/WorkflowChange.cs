// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// One signal of <see cref="IWorkflowChangeFeed"/>: an instance changed, or the watcher must read again.
/// </summary>
/// <remarks>
/// Deliberately small. It names the instance and the execution and says nothing of the change itself, so that however
/// large a history grows a signal stays a few dozen bytes, and the watcher reads what it needs afterwards (the history
/// after the sequence number it last saw is contiguous, so a delta read misses nothing).
/// </remarks>
public sealed record WorkflowChange
{
	/// <summary>Gets the signal that stands for any number of missed changes: <see cref="WorkflowChangeKind.ResyncRequired"/>, naming no instance.</summary>
	public static WorkflowChange Resync { get; } = new()
	{
		InstanceId = string.Empty,
		ExecutionId = string.Empty,
		Kind = WorkflowChangeKind.ResyncRequired,
	};

	/// <summary>Gets the instance that changed, or an empty string for <see cref="WorkflowChangeKind.ResyncRequired"/>.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution of the instance the change belongs to, or an empty string for <see cref="WorkflowChangeKind.ResyncRequired"/>.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets what happened, or that the watcher must read again.</summary>
	public required WorkflowChangeKind Kind { get; init; }
}
