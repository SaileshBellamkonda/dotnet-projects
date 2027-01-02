// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>The job that was launched.</summary>
public sealed record AnsibleLaunchResultV1 : BaseResult
{
	/// <summary>Gets the id of the job.</summary>
	public required int JobId { get; init; }

	/// <summary>Gets the status, such as <c>pending</c>.</summary>
	public required string Status { get; init; }
}
