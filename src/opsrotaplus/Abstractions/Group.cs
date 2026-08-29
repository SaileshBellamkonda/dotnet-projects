// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a group entity.
/// </summary>
/// <remarks>
/// <para>
/// Defines a logical group of users or resources for access control, scheduling, and reporting.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var group = new Group
/// {
///     Id = Guid.NewGuid(),
///     Name = &quot;Operations Team&quot;,
///     Description = &quot;Primary operations support group&quot;,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{&quot;region&quot;: &quot;US-West&quot;}&quot;&quot;&quot;),
///     IsActive = true,
///     CreatedAt = DateTime.UtcNow,
///     UpdatedAt = DateTime.UtcNow
/// };
/// </code>
/// </example>
/// <seealso cref="Guid"/>
/// <seealso cref="JsonNode"/>
public sealed record Group
{
	/// <summary>
	/// Gets the unique identifier for the group.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the group's unique identifier.
	/// </value>
	/// <remarks>
	/// System-assigned and immutable. Used as the primary key for database and API operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the unique group name.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the group name.
	/// </value>
	/// <remarks>
	/// Group names are expected to be unique within the system. Used for display, reporting, and API operations.
	/// </remarks>
	public required string Name { get; init; }

	/// <summary>
	/// Gets the group description.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the description, or <see langword="null"/> if not provided.
	/// </value>
	/// <remarks>
	/// Optional field for documentation and reporting purposes.
	/// </remarks>
	public string? Description { get; init; }

	/// <summary>
	/// Gets arbitrary group metadata for extensible data association.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata.
	/// </value>
	/// <remarks>
	/// Can include region, priority, tags, or other custom properties. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public required JsonNode Metadata { get; init; }

	/// <summary>
	/// Gets a value indicating whether the group is currently active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the group is active; otherwise, <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Active groups are available for membership and operations; inactive groups are retained for auditing.
	/// </remarks>
	public required bool IsActive { get; init; }

	/// <summary>
	/// Gets the timestamp when the group was created.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the creation timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Set when the group is first created. Used for compliance and reporting.
	/// </remarks>
	public required DateTime CreatedAt { get; init; }

	/// <summary>
	/// Gets the timestamp when the group was last updated.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the last update timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Updated whenever group metadata or status changes. Used for compliance and reporting.
	/// </remarks>
	public required DateTime UpdatedAt { get; init; }
}
