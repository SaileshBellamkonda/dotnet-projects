// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Which object a result speaks of.</summary>
public sealed record KubernetesObjectReferenceV1 : BaseResult
{
	/// <summary>Gets the API version.</summary>
	public required string ApiVersion { get; init; }

	/// <summary>Gets the kind.</summary>
	public required string Kind { get; init; }

	/// <summary>Gets the namespace, or <see langword="null"/>.</summary>
	public string? Namespace { get; init; }

	/// <summary>Gets the name.</summary>
	public required string Name { get; init; }
}
