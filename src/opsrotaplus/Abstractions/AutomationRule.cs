// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents an automation rule in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// Defines automated actions and conditions, including rule evaluation order, automation tool configuration, and extensible metadata.
/// </remarks>
/// <example>
/// <code>
/// var rule = new AutomationRule
/// {
///     Id = Guid.NewGuid(),
///     Description = &quot;Auto-assign tickets based on priority&quot;,
///     Order = 1,
///     Conditions = JsonNode.Parse(&quot;{ &quot;priority&quot;: &quot;high&quot; }&quot;&quot;&quot;),
///     Tool = AutomationTool.Workflow,
///     ToolConfig = JsonNode.Parse(&quot;{ &quot;assignTo&quot;: &quot;OpsTeam&quot; }&quot;&quot;&quot;),
///     IsActive = true,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{ &quot;createdBy&quot;: &quot;system&quot; }&quot;&quot;&quot;),
///     CreatedAt = DateTime.UtcNow,
///     UpdatedAt = DateTime.UtcNow
/// };
/// </code>
/// </example>
/// <seealso cref="AutomationTool"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record AutomationRule
{
	/// <summary>
	/// Gets the unique identifier for the automation rule.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the automation rule's unique identifier.
	/// </value>
	/// <remarks>
	/// Enables precise rule lookup and management.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the description of the automation rule.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Used for documentation and reporting purposes.
	/// </remarks>
	public string? Description { get; init; }

	/// <summary>
	/// Gets the order of the automation rule for evaluation priority.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the evaluation order.
	/// </value>
	/// <remarks>
	/// Enables deterministic rule execution sequence.
	/// </remarks>
	public int Order { get; init; }

	/// <summary>
	/// Gets the conditions under which the automation rule is triggered.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing the trigger conditions.
	/// </value>
	/// <remarks>
	/// Enables flexible rule activation based on dynamic criteria.
	/// </remarks>
	public required JsonNode Conditions { get; init; }

	/// <summary>
	/// Gets the automation tool to be used for executing the rule.
	/// </summary>
	/// <value>
	/// An <see cref="AutomationTool"/> enum value.
	/// </value>
	/// <remarks>
	/// Enables integration with various automation platforms.
	/// </remarks>
	public required AutomationTool Tool { get; init; }

	/// <summary>
	/// Gets the configuration for the automation tool.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing tool configuration.
	/// </value>
	/// <remarks>
	/// Enables custom tool setup and parameterization.
	/// </remarks>
	public JsonNode ToolConfig { get; init; } = new JsonObject();

	/// <summary>
	/// Gets a value indicating whether the automation rule is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the rule is active; otherwise, <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Enables lifecycle management and rule toggling.
	/// </remarks>
	public required bool IsActive { get; init; }

	/// <summary>
	/// Gets arbitrary metadata associated with the automation rule.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata.
	/// </value>
	/// <remarks>
	/// Enables extensibility for audit, tags, or custom attributes.
	/// </remarks>
	public required JsonNode Metadata { get; init; }

	/// <summary>
	/// Gets the timestamp when the automation rule was created.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the creation timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Used for auditing and historical tracking.
	/// </remarks>
	public required DateTime CreatedAt { get; init; }

	/// <summary>
	/// Gets the timestamp when the automation rule was last updated.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the last update timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Used for change tracking and reporting.
	/// </remarks>
	public required DateTime UpdatedAt { get; init; }
}
