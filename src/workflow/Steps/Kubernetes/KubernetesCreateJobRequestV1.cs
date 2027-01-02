// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The job that <c>Kubernetes/CreateJob</c> creates.</summary>
public sealed record KubernetesCreateJobRequestV1 : BaseInput
{
	/// <summary>Gets the name of the connection of the cluster. It has to be in <c>AllowedClusters</c>.</summary>
	[ConnectionName("kubernetes")]
	public required string Cluster { get; init; }

	/// <summary>Gets the namespace, which has to be in <c>AllowedNamespaces</c>.</summary>
	public required string Namespace { get; init; }

	/// <summary>Gets one <c>batch/v1</c> Job in YAML or JSON. The text is kept in the history, so put no secret value in it.</summary>
	public required string Manifest { get; init; }

	/// <summary>Gets the key that names the job: a repeat with the same key and job returns the existing one.</summary>
	public required string Key { get; init; }
}
