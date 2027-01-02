// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/Scale</c> set.</summary>
public sealed record KubernetesScaleResultV1 : BaseResult
{
	/// <summary>Gets the number of replicas.</summary>
	public required int Replicas { get; init; }
}
