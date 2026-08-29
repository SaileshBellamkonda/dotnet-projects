// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to create a group.
/// </summary>
/// <remarks>
/// <para>
/// This record encapsulates all data required for group creation, including name, description, metadata, and active status for dynamic user categorization, operational control, and extensibility.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Onboarding new groups for user categorization, access control, and reporting</item>
/// <item>Associating metadata for operational workflows and extensibility</item>
/// <item>Tracking group lifecycle and operational status</item>
/// <item>Integrating with external systems for group resolution and synchronization</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used in API endpoints, service methods, and onboarding pipelines for group creation. Supports extensibility via <see cref="Metadata"/> and lifecycle management via <see cref="IsActive"/>.
/// </para>
/// <para>
/// <b>Extensibility &amp; Security:</b> The <see cref="Metadata"/> property allows for custom attributes and configuration. Always validate and sanitize metadata to prevent injection or data integrity issues. Use <see cref="IsActive"/> for lifecycle management and access control.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var request = new GroupCreateRequest
/// {
///     Name = &quot;OpsTeam&quot;,
///     Description = &quot;Operations team group&quot;,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{ &quot;region&quot;: &quot;EMEA&quot; }&quot;&quot;&quot;),
///     IsActive = true
/// };
/// </code>
/// </example>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.text.json.nodes.jsonnode">JsonNode Documentation</seealso>
public sealed record GroupCreateRequest
{
	/// <summary>
	/// Gets the unique name of the group.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the group name.
	/// </value>
	/// <remarks>
	/// Required. Group names are expected to be unique within the system.
	/// </remarks>
	public required string Name { get; init; }

	/// <summary>
	/// Gets the description of the group.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Optional. Used for UI display, reporting, and documentation.
	/// </remarks>
	public string? Description { get; init; }

	/// <summary>
	/// Gets or sets arbitrary metadata associated with the group.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata. Defaults to an empty <see cref="JsonObject"/>.
	/// </value>
	/// <remarks>
	/// Can include region, priority, tags, or custom properties. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public JsonNode Metadata { get; init; } = new JsonObject();

	/// <summary>
	/// Gets or sets a value indicating whether the group is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the group is active; otherwise, <see langword="false"/>. Defaults to <see langword="true"/>.
	/// </value>
	/// <remarks>
	/// Active groups are available for membership; inactive groups are retained for auditing.
	/// </remarks>
	public bool IsActive { get; init; } = true;
}
