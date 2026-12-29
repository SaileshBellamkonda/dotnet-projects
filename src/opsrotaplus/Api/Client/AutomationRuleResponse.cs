// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// A rule that runs a tool for matching alerts.
/// </summary>
public sealed record AutomationRuleResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the description.</summary>
	/// <value>The description.</value>
	public string? Description { get; init; }

	/// <summary>Gets the position of the rule.</summary>
	/// <value>The position of the rule.</value>
	public required int Order { get; init; }

	/// <summary>Gets the JSON Logic condition.</summary>
	/// <value>The JSON Logic condition.</value>
	public required JsonNode Conditions { get; init; }

	/// <summary>Gets the tool that runs, <c>Workflow</c> or <c>Ansible</c>.</summary>
	/// <value>The tool that runs, <c>Workflow</c> or <c>Ansible</c>.</value>
	public required string Tool { get; init; }

	/// <summary>Gets the settings of the tool.</summary>
	/// <value>The settings of the tool.</value>
	public required JsonNode ToolConfig { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public required bool IsActive { get; init; }

	/// <summary>Gets the free data kept with it.</summary>
	/// <value>The free data kept with it.</value>
	public required JsonNode Metadata { get; init; }

	/// <summary>Gets when it was created, in UTC.</summary>
	/// <value>When it was created, in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when it was last changed, in UTC.</summary>
	/// <value>When it was last changed, in UTC.</value>
	public required DateTime UpdatedAt { get; init; }
}
