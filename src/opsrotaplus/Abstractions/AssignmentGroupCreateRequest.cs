// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to create a new assignment group in the OpsRotaPlus system, enabling robust onboarding, contract enforcement, and cross-system compatibility with strict validation of required fields and extensible metadata.
/// </summary>
/// <remarks>
/// <para>
/// This record encapsulates all data required for assignment group creation, including identity, description, status, and metadata. Properties are validated for contract enforcement, cross-system compatibility, and extensibility.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Onboarding new assignment groups for shift management, escalation, or automation</item>
/// <item>Integrating with external identity providers (e.g., Azure AD) for group resolution</item>
/// <item>Applying custom metadata or configuration for operational workflows</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used in API endpoints, service methods, and automation pipelines for group creation. Supports extensibility via <see cref="Metadata"/> and lifecycle management via <see cref="IsActive"/>.
/// </para>
/// <para>
/// <b>Extensibility &amp; Security:</b> The <see cref="Metadata"/> property allows for custom attributes and configuration. Always validate and sanitize metadata to prevent injection or data integrity issues. Use <see cref="IsActive"/> for soft deletion and lifecycle management.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var request = new AssignmentGroupCreateRequest
/// {
///     GroupId = &quot;aad-group-id&quot;,
///     GroupName = &quot;OpsAssignmentGroup&quot;,
///     Description = &quot;Operations assignment group&quot;,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{&quot;owner&quot;: &quot;ops&quot;}&quot;&quot;&quot;),
///     IsActive = true,
///     LastRrIndex = 0
/// };
/// </code>
/// </example>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.text.json.nodes.jsonnode">JsonNode Documentation</seealso>
public sealed record AssignmentGroupCreateRequest
{
	/// <summary>
	/// Gets the external identifier for the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the external identifier (e.g., Azure AD object ID).
	/// </value>
	/// <remarks>
	/// Required. Must be unique within the system. Used for synchronization and integration.
	/// </remarks>
	public required string GroupId { get; init; }

	/// <summary>
	/// Gets the human-readable name of the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the group name.
	/// </value>
	/// <remarks>
	/// Required. Expected to be unique. Used in UI, reporting, and API operations.
	/// </remarks>
	public required string GroupName { get; init; }

	/// <summary>
	/// Gets the description of the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Optional. Used for UI display, reporting, and documentation.
	/// </remarks>
	public string? Description { get; init; }

	/// <summary>
	/// Gets or sets arbitrary metadata associated with the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata. Defaults to an empty <see cref="JsonObject"/>.
	/// </value>
	/// <remarks>
	/// Can contain custom attributes, configuration, or integration data. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public JsonNode Metadata { get; init; } = new JsonObject();

	/// <summary>
	/// Gets or sets a value indicating whether the assignment group is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if active; otherwise, <see langword="false"/>. Defaults to <see langword="true"/>.
	/// </value>
	/// <remarks>
	/// Active groups are available for scheduling and automation; inactive groups are retained for auditing.
	/// </remarks>
	public bool IsActive { get; init; } = true;

	/// <summary>
	/// Gets or sets the last round robin index used for assignments.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the last round robin index. Defaults to 0.
	/// </value>
	/// <remarks>
	/// Used for round-robin or load-balancing algorithms.
	/// </remarks>
	public int LastRrIndex { get; init; }
}
