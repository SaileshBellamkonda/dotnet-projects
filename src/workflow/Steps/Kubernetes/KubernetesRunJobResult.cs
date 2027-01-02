// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>How a job ended.</summary>
public sealed record KubernetesRunJobResult : BaseResult
{
	/// <summary>Gets the name of the job.</summary>
	public required string Name { get; init; }

	/// <summary>Gets <c>Complete</c> or <c>Failed</c>.</summary>
	public required string State { get; init; }

	/// <summary>Gets the reason of a failure.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets the logs when they were asked for.</summary>
	public string? Logs { get; init; }

	/// <summary>Gets a value indicating whether the logs were cut.</summary>
	public bool Truncated { get; init; }
}
