// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a shift roster entry in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// Defines the assignment of a user to a specific shift within an assignment group, including shift timings, priority, and extensible metadata.
/// </remarks>
/// <example>
/// <code>
/// var roster = new ShiftRoster
/// {
///     Id = Guid.NewGuid(),
///     AssignmentGroupId = groupId,
///     UserId = userId,
///     Priority = 1,
///     StartTime = DateTime.UtcNow,
///     EndTime = DateTime.UtcNow.AddHours(8),
///     IsVirtual = false,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{ &quot;notes&quot;: &quot;Night shift&quot; }&quot;&quot;&quot;),
///     CreatedAt = DateTime.UtcNow,
///     UpdatedAt = DateTime.UtcNow
/// };
/// // roster represents a scheduled shift assignment
/// </code>
/// </example>
/// <seealso cref="Guid"/>
/// <seealso cref="JsonNode"/>
/// <seealso cref="DateTime"/>
public sealed record ShiftRoster
{
	/// <summary>
	/// Gets the unique identifier for the shift roster entry.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the shift roster entry's unique identifier.
	/// </value>
	/// <remarks>
	/// System-assigned and immutable. Used as the primary key for database and API operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// The assignment group’s unique <see cref="Guid"/> identifier associated with this shift, enabling grouping, cross-system assignment management, and operational control.
	/// </summary>
	/// <remarks>
	/// Used for associating shift assignments with specific assignment groups for targeted scheduling and reporting.
	/// </remarks>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>
	/// The user’s unique <see cref="Guid"/> identifier assigned to this shift, enabling robust user assignment, cross-system identity resolution, and operational control.
	/// </summary>
	/// <remarks>
	/// Used for assigning users to specific shifts and tracking operational responsibilities.
	/// </remarks>
	public required Guid UserId { get; init; }

	/// <summary>
	/// Gets the priority level of the shift assignment.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the priority level. Lower values indicate higher priority.
	/// </value>
	/// <remarks>
	/// Used for conflict resolution and assignment ordering when multiple users are available for the same shift.
	/// </remarks>
	public required int Priority { get; init; }

	/// <summary>
	/// Gets the start time of the shift.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the shift start time in UTC.
	/// </value>
	/// <remarks>
	/// Must be before <see cref="EndTime"/>. Used for scheduling and availability calculations.
	/// </remarks>
	public required DateTime StartTime { get; init; }

	/// <summary>
	/// Gets the end time of the shift.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the shift end time in UTC.
	/// </value>
	/// <remarks>
	/// Must be after <see cref="StartTime"/>. Used for scheduling and availability calculations.
	/// </remarks>
	public required DateTime EndTime { get; init; }

	/// <summary>
	/// Gets a value indicating whether the shift is virtual.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the shift is virtual (e.g., on-call, remote support); otherwise, <see langword="false"/> for physical presence.
	/// </value>
	/// <remarks>
	/// Virtual shifts may have different notification and escalation rules compared to physical shifts.
	/// </remarks>
	public required bool IsVirtual { get; init; }

	/// <summary>
	/// Gets arbitrary metadata associated with the shift roster entry.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata such as shift notes, location details, or custom attributes.
	/// </value>
	/// <remarks>
	/// Can include shift-specific information like break times, special instructions, or integration data. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public required JsonNode Metadata { get; init; }

	/// <summary>
	/// Gets the timestamp when the shift roster entry was created.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the creation timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Set when the shift is first scheduled. Used for compliance and reporting.
	/// </remarks>
	public required DateTime CreatedAt { get; init; }

	/// <summary>
	/// Gets the timestamp when the shift roster entry was last updated.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the last update timestamp in UTC.
	/// </value>
	/// <remarks>
	/// Updated whenever shift details or metadata changes. Used for compliance and reporting.
	/// </remarks>
	public required DateTime UpdatedAt { get; init; }
}
