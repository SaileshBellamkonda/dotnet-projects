// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>Which job <c>Ansible/GetJob</c> and <c>Ansible/CancelJob</c> act on.</summary>
public sealed record AnsibleJobRequestV1 : BaseInput
{
	/// <summary>Gets the name of the connection of the controller, of type <c>ansible</c>.</summary>
	[ConnectionName("ansible")]
	public required string Connection { get; init; }

	/// <summary>Gets the id of the job.</summary>
	public required int JobId { get; init; }

	/// <summary>Gets a value indicating whether the id is one of a workflow job.</summary>
	public bool IsWorkflowJob { get; init; }
}
