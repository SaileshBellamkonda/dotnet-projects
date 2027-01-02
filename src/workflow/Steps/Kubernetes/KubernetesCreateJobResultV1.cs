// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The job of <c>Kubernetes/CreateJob</c>.</summary>
public sealed record KubernetesCreateJobResultV1 : BaseResult
{
	/// <summary>Gets the name of the job.</summary>
	public required string Name { get; init; }

	/// <summary>Gets a value indicating whether this call created it.</summary>
	public required bool Created { get; init; }
}
