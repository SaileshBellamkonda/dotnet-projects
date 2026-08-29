// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents an OpsRotaPlus automation rule update request for robust automation management and cross-system operations.
/// Enables precise and partial updates to automation rules using system-assigned GUIDs and flexible property sets.
/// </summary>
/// <remarks>
/// This record encapsulates the data required to update an existing automation rule in the OpsRotaPlus system.
/// All properties are optional except <see cref="Id"/>, enabling partial updates of description, conditions, tool selection,
/// configuration, activation status, and metadata. Properties use strict validation and support cross-layer communication.
/// <para>
/// A property left <see langword="null"/> is not changed: the update keeps the stored value. To set an optional field back to
/// no value, set its clear flag (<see cref="ClearDescription"/>).
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var updateRequest = new AutomationRuleUpdateRequest
/// {
///     Id = ruleId,
///     Description = &quot;Update rule description&quot;,
///     Order = 2,
///     Conditions = JsonNode.Parse(&quot;&quot;&quot;{ &quot;type&quot;: &quot;event&quot; }&quot;&quot;&quot;),
///     Tool = AutomationTool.Workflow,
///     ToolConfig = JsonNode.Parse(&quot;&quot;&quot;{ &quot;script&quot;: &quot;run.ps1&quot; }&quot;&quot;&quot;),
///     IsActive = true,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{ &quot;updatedBy&quot;: &quot;admin&quot; }&quot;&quot;&quot;)
/// };
/// </code>
/// </example>
/// <seealso cref="AutomationTool"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record AutomationRuleUpdateRequest
{
	/// <summary>
	/// Gets the unique identifier for the automation rule to update.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the automation rule identifier.
	/// </value>
	/// <remarks>
	/// Required. Used for precise update targeting.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the description of the automation rule.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for rule identification and reporting.
	/// </remarks>
	public string? Description { get; init; }

	/// <summary>
	/// Gets a value indicating whether the update removes the description.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to set the stored description to no value; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The flag wins over a <see langword="null"/> <see cref="Description"/>, which on its own keeps the stored value. An update
	/// with both the flag and a value in <see cref="Description"/> throws an <see cref="ArgumentException"/>.
	/// </remarks>
	public bool ClearDescription { get; init; }

	/// <summary>
	/// Gets the order of the automation rule for evaluation priority.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the evaluation order, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for deterministic rule execution.
	/// </remarks>
	public int? Order { get; init; }

	/// <summary>
	/// Gets the conditions under which the automation rule is triggered.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing the rule conditions, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Enables JSON-based querying and flexible rule logic.
	/// </remarks>
	public JsonNode? Conditions { get; init; }

	/// <summary>
	/// Gets the automation tool to be used for rule execution.
	/// </summary>
	/// <value>
	/// An <see cref="AutomationTool"/> value, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Enables plug-in selection and automation integration.
	/// </remarks>
	public AutomationTool? Tool { get; init; }

	/// <summary>
	/// Gets the configuration for the selected automation tool.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing tool configuration, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for tool setup and parameterization.
	/// </remarks>
	public JsonNode? ToolConfig { get; init; }

	/// <summary>
	/// Gets a value indicating whether the automation rule is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if active; <see langword="false"/> if inactive; or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Enables rule lifecycle management.
	/// </remarks>
	public bool? IsActive { get; init; }

	/// <summary>
	/// Gets arbitrary metadata associated with the automation rule.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Enables extensibility and auditing.
	/// </remarks>
	public JsonNode? Metadata { get; init; }
}
