// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>What <c>Ansible/CancelJob</c> did.</summary>
public sealed record AnsibleCancelResultV1 : BaseResult
{
	/// <summary>Gets a value indicating whether the controller was asked to cancel; a job that has ended needs none.</summary>
	public required bool Requested { get; init; }

	/// <summary>Gets the status that was read before.</summary>
	public required string Status { get; init; }
}
