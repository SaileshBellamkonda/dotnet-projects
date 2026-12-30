// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>The input of the workflow <c>Ansible/RunJob</c>.</summary>
public sealed record AnsibleRunJobInput : BaseInput
{
	/// <summary>Gets the name of the connection of the controller, of type <c>ansible</c>.</summary>
	[ConnectionName("ansible")]
	public required string Connection { get; init; }

	/// <summary>Gets the id of the template.</summary>
	public required int TemplateId { get; init; }

	/// <summary>Gets a value indicating whether the template is a workflow job template.</summary>
	public bool IsWorkflowTemplate { get; init; }

	/// <summary>Gets the host limit, which has to be in <c>AllowedLimits</c>. Needed unless the template is in <c>TemplatesWithoutLimit</c>.</summary>
	public string? Limit { get; init; }

	/// <summary>Gets the extra variables, each named in <c>AllowedExtraVariables</c>. They are kept in the history, so put no secret in them.</summary>
	public IReadOnlyDictionary<string, JsonElement>? ExtraVariables { get; init; }

	/// <summary>Gets a value indicating whether the output of a job that succeeded is returned and so kept in the history; <see langword="false"/> by default.</summary>
	public bool IncludeOutput { get; init; }

	/// <summary>Gets how long to wait; 1 hour without a value.</summary>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the first wait between two reads; 10 seconds without a value, and at least 1 second.</summary>
	public TimeSpan? Interval { get; init; }
}
