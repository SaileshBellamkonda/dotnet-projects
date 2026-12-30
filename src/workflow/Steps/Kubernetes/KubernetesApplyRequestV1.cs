// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>What <c>Kubernetes/Apply</c> applies.</summary>
public sealed record KubernetesApplyRequestV1 : BaseInput
{
	/// <summary>Gets the name of the connection of the cluster. It has to be in <c>AllowedClusters</c>.</summary>
	[ConnectionName("kubernetes")]
	public required string Cluster { get; init; }

	/// <summary>Gets one or more objects in YAML or JSON. The text is kept in the history, so put no secret value in it.</summary>
	public required string Manifest { get; init; }

	/// <summary>Gets the namespace of objects that name none; there is no default namespace.</summary>
	public string? Namespace { get; init; }

	/// <summary>Gets a value indicating whether the objects are only judged by the server and by the guards, and nothing is changed.</summary>
	public bool DryRun { get; init; }
}
