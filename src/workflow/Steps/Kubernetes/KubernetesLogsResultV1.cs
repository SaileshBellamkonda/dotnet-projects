// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Logs that were read.</summary>
public sealed record KubernetesLogsResultV1 : BaseResult
{
	/// <summary>Gets the text, or <see langword="null"/> when it was omitted or there is none.</summary>
	public string? Logs { get; init; }

	/// <summary>Gets a value indicating whether the text was cut.</summary>
	public bool Truncated { get; init; }
}
