// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>What <c>Ansible/LaunchJob</c> and <c>Ansible/LaunchWorkflowJob</c> launch.</summary>
public sealed record AnsibleLaunchRequestV1 : BaseInput
{
	/// <summary>Gets the name of the connection of the controller, of type <c>ansible</c>.</summary>
	[ConnectionName("ansible")]
	public required string Connection { get; init; }

	/// <summary>Gets the id of the template, which has to be allowed.</summary>
	public required int TemplateId { get; init; }

	/// <summary>Gets the host limit, which has to be in <c>AllowedLimits</c>. Needed unless the template is in <c>TemplatesWithoutLimit</c>.</summary>
	public string? Limit { get; init; }

	/// <summary>Gets the extra variables, each named in <c>AllowedExtraVariables</c>. They are kept in the history, so put no secret in them.</summary>
	public IReadOnlyDictionary<string, JsonElement>? ExtraVariables { get; init; }
}
