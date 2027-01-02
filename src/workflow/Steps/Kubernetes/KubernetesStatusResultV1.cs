// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>The state of an object.</summary>
public sealed record KubernetesStatusResultV1 : BaseResult
{
	/// <summary>Gets a value indicating whether the object exists.</summary>
	public required bool Found { get; init; }

	/// <summary>Gets <c>InProgress</c>, <c>Complete</c> or <c>Failed</c>.</summary>
	public required string State { get; init; }

	/// <summary>Gets the reason of a failure, as the cluster names it.</summary>
	public string? Reason { get; init; }
}
