// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/Restart</c> restarted.</summary>
public sealed record KubernetesRestartResultV1 : BaseResult
{
	/// <summary>Gets the workload.</summary>
	public required KubernetesObjectReferenceV1 Reference { get; init; }
}
