// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to create a new automation rule in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// This record encapsulates all data required to define an automation rule, including its conditions, evaluation order, automation tool, configuration, activation status, and metadata.
/// </remarks>
/// <example>
/// <code>
/// var request = new AutomationRuleCreateRequest
/// {
///     Description = "Auto-assign high severity alerts",
///     Order = 1,
///     Conditions = JsonNode.Parse(&quot;&quot;&quot;{&quot;type&quot;: &quot;alert&quot;, &quot;severity&quot;: &quot;high&quot;}&quot;&quot;&quot;),
///     Tool = AutomationTool.Ansible,
///     ToolConfig = JsonNode.Parse(&quot;&quot;&quot;{&quot;playbook&quot;: &quot;deploy.yml&quot;, &quot;inventory&quot;: &quot;hosts.ini&quot;}&quot;&quot;&quot;),
///     IsActive = true,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{&quot;createdBy&quot;: &quot;admin&quot;}&quot;&quot;&quot;)
/// };
/// // Use request to create a new automation rule
/// </code>
/// </example>
/// <seealso cref="AutomationTool"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.text.json.nodes.jsonnode">JsonNode Documentation</seealso>
public sealed record AutomationRuleCreateRequest
{
	/// <summary>
	/// Gets or sets the description of the automation rule for identification and documentation.
	/// </summary>
	/// <value>A <see cref="string"/> containing the human-readable description of the rule, or <see langword="null"/> if not specified.</value>
	public string? Description { get; init; }

	/// <summary>
	/// Gets or sets the evaluation order of the automation rule for prioritizing rule execution.
	/// </summary>
	/// <value>An <see cref="int"/> representing the rule's priority; lower values are evaluated first.</value>
	public int Order { get; init; }

	/// <summary>
	/// Gets or sets the conditions under which the automation rule is triggered, expressed as a JSON object.
	/// </summary>
	/// <value>A <see cref="JsonNode"/> containing the rule's trigger conditions.</value>
	public JsonNode Conditions { get; init; } = JsonNode.Parse("""{"true": []}""")!;

	/// <summary>
	/// Gets the automation tool to be used for executing the rule's actions.
	/// </summary>
	/// <value>A <see cref="AutomationTool"/> specifying the tool or engine.</value>
	public required AutomationTool Tool { get; init; }

	/// <summary>
	/// Gets or sets the configuration for the selected automation tool, expressed as a JSON object.
	/// </summary>
	/// <value>A <see cref="JsonNode"/> containing tool-specific configuration.</value>
	public JsonNode ToolConfig { get; init; } = new JsonObject();

	/// <summary>
	/// Gets or sets a value indicating whether the automation rule is active and eligible for evaluation.
	/// </summary>
	/// <value>A <see cref="bool"/> that is <see langword="true"/> if the rule is active; otherwise, <see langword="false"/>.</value>
	public bool IsActive { get; init; } = true;

	/// <summary>
	/// Gets or sets arbitrary metadata associated with the automation rule, expressed as a JSON object.
	/// </summary>
	/// <value>A <see cref="JsonNode"/> containing additional metadata.</value>
	public JsonNode Metadata { get; init; } = new JsonObject();
}
