// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/Get</c> found.</summary>
public sealed record KubernetesGetResultV1 : BaseResult
{
	/// <summary>Gets a value indicating whether the object exists.</summary>
	public required bool Found { get; init; }

	/// <summary>Gets the object, or <see langword="null"/> when there is none.</summary>
	public KubernetesObjectV1? Item { get; init; }

	/// <summary>Gets a value indicating whether the object was too large to return.</summary>
	public bool Truncated { get; init; }
}
