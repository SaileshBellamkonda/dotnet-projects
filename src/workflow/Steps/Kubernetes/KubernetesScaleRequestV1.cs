// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/Scale</c> scales.</summary>
public sealed record KubernetesScaleRequestV1 : BaseInput
{
	/// <summary>Gets the name of the connection of the cluster. It has to be in <c>AllowedClusters</c>.</summary>
	[ConnectionName("kubernetes")]
	public required string Cluster { get; init; }

	/// <summary>Gets the kind, such as <c>Deployment</c>. Its group and kind have to be in <c>AllowedKinds</c>.</summary>
	public required string Kind { get; init; }

	/// <summary>Gets the namespace, which has to be in <c>AllowedNamespaces</c>.</summary>
	public required string Namespace { get; init; }

	/// <summary>Gets the name of the object.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the wanted number of replicas, zero or more.</summary>
	public required int Replicas { get; init; }
}
