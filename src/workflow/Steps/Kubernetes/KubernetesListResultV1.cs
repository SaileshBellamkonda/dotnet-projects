// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/List</c> found.</summary>
public sealed record KubernetesListResultV1 : BaseResult
{
	/// <summary>Gets the objects.</summary>
	public required IReadOnlyList<KubernetesObjectV1> Items { get; init; }

	/// <summary>Gets a value indicating whether there are more, or an object was left out for its size.</summary>
	public bool Truncated { get; init; }
}
