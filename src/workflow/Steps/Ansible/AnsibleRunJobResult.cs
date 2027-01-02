// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>A job that succeeded.</summary>
public sealed record AnsibleRunJobResult : BaseResult
{
	/// <summary>Gets the id of the job.</summary>
	public required int JobId { get; init; }

	/// <summary>Gets <c>successful</c>.</summary>
	public required string Status { get; init; }

	/// <summary>Gets the output when it was asked for.</summary>
	public string? Output { get; init; }

	/// <summary>Gets a value indicating whether the start of the output was cut off.</summary>
	public bool Truncated { get; init; }

	/// <summary>Gets a value indicating whether the output was left out because it is larger than the connection reads.</summary>
	public bool OutputTooLarge { get; init; }
}
