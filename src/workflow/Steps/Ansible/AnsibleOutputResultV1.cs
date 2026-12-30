// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>The end of the output of a job.</summary>
public sealed record AnsibleOutputResultV1 : BaseResult
{
	/// <summary>Gets the text, or <see langword="null"/> when it was omitted or there is none.</summary>
	public string? Output { get; init; }

	/// <summary>Gets a value indicating whether the start was cut off.</summary>
	public bool Truncated { get; init; }
}
