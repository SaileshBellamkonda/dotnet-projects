// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>What a worker tells the registry about itself.</summary>
/// <remarks>The sizes a registry accepts are those of <see cref="WorkflowWorkerRegistryLimits"/>.</remarks>
public sealed record WorkflowWorkerRegistration
{
	/// <summary>Gets the id that tells this worker from every other one of the hub.</summary>
	public required string WorkerId { get; init; }

	/// <summary>Gets how often this worker says it is still there.</summary>
	public required TimeSpan HeartbeatInterval { get; init; }

	/// <summary>Gets the workflows and entities this worker runs.</summary>
	public IReadOnlyList<WorkflowDefinitionDescriptor> Definitions { get; init; } = [];

	/// <summary>Gets the steps this worker runs.</summary>
	public IReadOnlyList<WorkflowStepDescriptor> Steps { get; init; } = [];
}
