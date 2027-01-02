// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Which objects <c>Kubernetes/List</c> reads.</summary>
public sealed record KubernetesListRequestV1 : BaseInput
{
	/// <summary>Gets the name of the connection of the cluster. It has to be in <c>AllowedClusters</c>.</summary>
	[ConnectionName("kubernetes")]
	public required string Cluster { get; init; }

	/// <summary>Gets the API version, such as <c>v1</c> or <c>apps/v1</c>.</summary>
	public required string ApiVersion { get; init; }

	/// <summary>Gets the kind, such as <c>Deployment</c>. Its group and kind have to be in <c>AllowedKinds</c>.</summary>
	public required string Kind { get; init; }

	/// <summary>Gets the namespace, which has to be in <c>AllowedNamespaces</c>; <see langword="null"/> for a cluster scoped kind.</summary>
	public string? Namespace { get; init; }

	/// <summary>Gets the label selector, such as <c>app=web</c>.</summary>
	public string? LabelSelector { get; init; }

	/// <summary>Gets a value indicating whether the objects are returned and so kept in the history; <see langword="false"/> by default.</summary>
	public bool IncludeObjects { get; init; }
}
