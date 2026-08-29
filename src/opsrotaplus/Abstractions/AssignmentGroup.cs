// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents an assignment group in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// Organizes users for operational scheduling, escalation workflows, and automation rule application. Supports external identity mapping and extensible metadata.
/// </remarks>
/// <example>
/// <code>
/// var group = new AssignmentGroup
/// {
///     Id = Guid.NewGuid(),
///     GroupId = &quot;aad-group-id&quot;,
///     GroupName = &quot;OpsAssignmentGroup&quot;,
///     Description = &quot;Operations team assignment group&quot;,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{&quot;priority&quot;: &quot;high&quot;}&quot;&quot;&quot;),
///     IsActive = true,
///     LastRrIndex = 0,
///     CreatedAt = DateTime.UtcNow,
///     UpdatedAt = DateTime.UtcNow
/// };
/// // Use group for scheduling or escalation
/// </code>
/// </example>
/// <seealso cref="Guid"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/azure/active-directory/">Azure AD Documentation</seealso>
public sealed record AssignmentGroup
{
	/// <summary>
	/// Gets the unique identifier for the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the assignment group's unique identifier.
	/// </value>
	/// <remarks>
	/// System-assigned and immutable. Used as the primary key for database and API operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the external group identifier for cross-system group resolution.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the external identifier (e.g., Azure AD object ID).
	/// </value>
	/// <remarks>
	/// Used for synchronization and integration with external identity providers.
	/// </remarks>
	public required string GroupId { get; init; }

	/// <summary>
	/// Gets the human-readable name of the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the group name.
	/// </value>
	/// <remarks>
	/// Assignment group names are expected to be unique within the system. Used in UI and reporting.
	/// </remarks>
	public required string GroupName { get; init; }

	/// <summary>
	/// Gets the description of the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Optional field for documentation purposes.
	/// </remarks>
	public string? Description { get; init; }

	/// <summary>
	/// Gets arbitrary metadata associated with the assignment group.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata.
	/// </value>
	/// <remarks>
	/// Can contain custom attributes, configuration, or integration data. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public required JsonNode Metadata { get; init; }

	/// <summary>
	/// Gets a value indicating whether the assignment group is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the group is active; otherwise, <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Active groups are available for scheduling and escalation. Inactive groups are retained for auditing.
	/// </remarks>
	public required bool IsActive { get; init; }

	/// <summary>
	/// Gets the last round robin index used for assignments.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the last round robin index.
	/// </value>
	/// <remarks>
	/// Updated as assignments are made to users in the group. Used for round-robin or load-balancing algorithms.
	/// </remarks>
	public required int LastRrIndex { get; init; }

	/// <summary>
	/// Gets the timestamp when the assignment group was created.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the creation timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Set when the group is first created. Used for compliance and reporting.
	/// </remarks>
	public required DateTime CreatedAt { get; init; }

	/// <summary>
	/// Gets the timestamp when the assignment group was last updated.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the last update timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Updated whenever the group changes. Used for compliance and reporting.
	/// </remarks>
	public required DateTime UpdatedAt { get; init; }
}
