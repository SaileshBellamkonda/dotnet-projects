// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>One worker the registry knows, and whether it has been heard from lately.</summary>
public sealed record WorkflowWorkerInfo
{
	/// <summary>Gets the worker's id.</summary>
	public required string WorkerId { get; init; }

	/// <summary>Gets how often the worker said it would send a heartbeat.</summary>
	public required TimeSpan HeartbeatInterval { get; init; }

	/// <summary>Gets when the worker last registered, in UTC.</summary>
	public required DateTime RegisteredAt { get; init; }

	/// <summary>Gets when the worker was last heard from, in UTC.</summary>
	public required DateTime LastHeartbeatAt { get; init; }

	/// <summary>
	/// Gets whether the worker has been silent for longer than <see cref="WorkflowWorkerRegistryLimits.STALE_AFTER_INTERVALS"/>
	/// heartbeat intervals.
	/// </summary>
	/// <remarks>Decided by the registry on its own clock, so that the clocks of its readers do not matter.</remarks>
	public required bool IsStale { get; init; }

	/// <summary>Gets the workflows and entities the worker runs.</summary>
	public IReadOnlyList<WorkflowDefinitionDescriptor> Definitions { get; init; } = [];

	/// <summary>Gets the steps the worker runs.</summary>
	public IReadOnlyList<WorkflowStepDescriptor> Steps { get; init; } = [];
}
