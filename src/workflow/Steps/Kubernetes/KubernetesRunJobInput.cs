// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The input of the workflow <c>Kubernetes/RunJob</c>.</summary>
public sealed record KubernetesRunJobInput : BaseInput
{
	/// <summary>Gets the name of the connection of the cluster. It has to be in <c>AllowedClusters</c>.</summary>
	[ConnectionName("kubernetes")]
	public required string Cluster { get; init; }

	/// <summary>Gets the namespace, which has to be in <c>AllowedNamespaces</c>.</summary>
	public required string Namespace { get; init; }

	/// <summary>Gets one <c>batch/v1</c> Job in YAML or JSON.</summary>
	public required string Manifest { get; init; }

	/// <summary>Gets the key that names the job; a new one for each run without a value.</summary>
	public string? Key { get; init; }

	/// <summary>Gets a value indicating whether the logs are returned and so kept in the history; <see langword="false"/> by default.</summary>
	public bool IncludeLogs { get; init; }

	/// <summary>Gets how long to wait for the job; 1 hour without a value.</summary>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the first wait between two reads; 5 seconds without a value, and at least 1 second.</summary>
	public TimeSpan? Interval { get; init; }
}
