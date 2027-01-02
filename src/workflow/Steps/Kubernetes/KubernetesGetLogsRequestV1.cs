// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Whose logs <c>Kubernetes/GetLogs</c> reads.</summary>
public sealed record KubernetesGetLogsRequestV1 : BaseInput
{
	/// <summary>Gets the name of the connection of the cluster. It has to be in <c>AllowedClusters</c>.</summary>
	[ConnectionName("kubernetes")]
	public required string Cluster { get; init; }

	/// <summary>Gets <c>Job</c> or <c>Pod</c>.</summary>
	public required string Kind { get; init; }

	/// <summary>Gets the namespace, which has to be in <c>AllowedNamespaces</c>.</summary>
	public required string Namespace { get; init; }

	/// <summary>Gets the name of the object.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the container, needed where the pod has several.</summary>
	public string? Container { get; init; }

	/// <summary>Gets how many lines from the end are read; all without a value.</summary>
	public int? TailLines { get; init; }

	/// <summary>Gets a value indicating whether the logs are left out of the result, and so out of the history.</summary>
	public bool OmitOutput { get; init; }
}
