// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/Apply</c> did.</summary>
public sealed record KubernetesApplyResultV1 : BaseResult
{
	/// <summary>Gets the objects, in the order of the manifest.</summary>
	public required IReadOnlyList<KubernetesObjectReferenceV1> Objects { get; init; }

	/// <summary>Gets a value indicating whether nothing was changed.</summary>
	public bool DryRun { get; init; }
}
