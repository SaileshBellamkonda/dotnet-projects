// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>The state of a job.</summary>
public sealed record AnsibleJobResultV1 : BaseResult
{
	/// <summary>Gets the id of the job.</summary>
	public required int JobId { get; init; }

	/// <summary>Gets the id of its template.</summary>
	public required int TemplateId { get; init; }

	/// <summary>Gets the status, as the controller names it.</summary>
	public required string Status { get; init; }

	/// <summary>Gets a value indicating whether the job has ended.</summary>
	public required bool Finished { get; init; }
}
