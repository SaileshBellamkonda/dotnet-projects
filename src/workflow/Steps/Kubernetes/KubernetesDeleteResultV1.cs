// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/Delete</c> did.</summary>
public sealed record KubernetesDeleteResultV1 : BaseResult
{
	/// <summary>Gets a value indicating whether there was an object to delete.</summary>
	public required bool Deleted { get; init; }
}
