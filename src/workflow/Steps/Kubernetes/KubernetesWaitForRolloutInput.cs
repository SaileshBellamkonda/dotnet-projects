// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The input of the workflow <c>Kubernetes/WaitForRollout</c>.</summary>
public sealed record KubernetesWaitForRolloutInput : BaseInput
{
	/// <summary>Gets the name of the connection of the cluster. It has to be in <c>AllowedClusters</c>.</summary>
	[ConnectionName("kubernetes")]
	public required string Cluster { get; init; }

	/// <summary>Gets <c>Deployment</c>, <c>StatefulSet</c> or <c>DaemonSet</c>.</summary>
	public string Kind { get; init; } = "Deployment";

	/// <summary>Gets the namespace, which has to be in <c>AllowedNamespaces</c>.</summary>
	public required string Namespace { get; init; }

	/// <summary>Gets the name of the object.</summary>
	public required string Name { get; init; }

	/// <summary>Gets how long to wait; 10 minutes without a value.</summary>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the first wait between two reads; 5 seconds without a value, and at least 1 second.</summary>
	public TimeSpan? Interval { get; init; }
}
