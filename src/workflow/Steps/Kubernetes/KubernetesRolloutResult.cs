// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>How a rollout ended.</summary>
public sealed record KubernetesRolloutResult : BaseResult
{
	/// <summary>Gets <c>Complete</c> or <c>Failed</c>.</summary>
	public required string State { get; init; }

	/// <summary>Gets the reason of a failure.</summary>
	public string? Reason { get; init; }
}
