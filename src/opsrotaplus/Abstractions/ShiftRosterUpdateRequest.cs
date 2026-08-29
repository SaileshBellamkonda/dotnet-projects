// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to update a shift roster entry.
/// </summary>
/// <remarks>
/// <para>
/// This record enables partial updates to shift roster entries, allowing clients to modify only the fields that require changes. All properties are optional except <see cref="Id"/>, which is required to identify the target roster entry. The design supports extensibility, lifecycle management, and robust operational workflows for shift scheduling, assignment management, and reporting.
/// </para>
/// <para>
/// <b>Key Capabilities:</b>
/// <list type="bullet">
/// <item>Partial updates to assignment group, user, timings, priority, and metadata</item>
/// <item>Lifecycle management for shift scheduling and assignment</item>
/// <item>Extensibility via metadata for custom attributes and operational notes</item>
/// <item>Support for virtual/remote shifts and flexible scheduling</item>
/// <item>Compliance and reporting through auditable changes</item>
/// </list>
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Updating shift assignments, timings, or priority for operational efficiency</item>
/// <item>Managing shift lifecycle events and auditing modifications</item>
/// <item>Associating custom metadata and notes for operational workflows</item>
/// <item>Tracking assignment changes and reporting for compliance</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration Notes:</b> Used in API endpoints, service methods, and scheduling pipelines for shift roster updates. Supports extensibility via <see cref="Metadata"/> and lifecycle management via <see cref="StartTime"/> and <see cref="EndTime"/>. The <see cref="IsVirtual"/> property enables support for remote or on-call assignments.
/// </para>
/// <para>
/// <b>Security Considerations:</b> Always validate and sanitize <see cref="Metadata"/> to prevent injection or data integrity issues. Use UUIDs for all identifiers to prevent enumeration attacks.
/// </para>
/// <para>
/// A property left <see langword="null"/> is not changed: the update keeps the stored value, so an update cannot set a field
/// back to no value.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var updateRequest = new ShiftRosterUpdateRequest
/// {
///     Id = rosterId,
///     StartTime = DateTime.UtcNow,
///     EndTime = DateTime.UtcNow.AddHours(8),
///     Priority = 1
/// };
/// // Use with IOpsRotaPlusDataOperations.UpdateShiftRosterAsync(updateRequest)
/// </code>
/// </example>
/// <seealso cref="Guid"/>
/// <seealso cref="DateTime"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record ShiftRosterUpdateRequest
{
	/// <summary>
	/// Gets the unique identifier for the shift roster entry to update.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the shift roster entry identifier.
	/// </value>
	/// <remarks>
	/// Required. Used as the primary key for update operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the unique identifier of the assignment group associated with this shift.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the assignment group identifier, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for associating shift assignments with specific groups.
	/// </remarks>
	public Guid? AssignmentGroupId { get; init; }

	/// <summary>
	/// Gets the unique identifier of the user assigned to this shift.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the user identifier, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for tracking operational responsibilities.
	/// </remarks>
	public Guid? UserId { get; init; }

	/// <summary>
	/// Gets the priority of the assignment.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing priority (higher values indicate more preferred assignments), or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for prioritizing assignments in scheduling workflows.
	/// </remarks>
	public int? Priority { get; init; }

	/// <summary>
	/// Gets the start time of the shift.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the shift start time, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for defining the beginning of shift assignments.
	/// </remarks>
	public DateTime? StartTime { get; init; }

	/// <summary>
	/// Gets the end time of the shift.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the shift end time, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for calculating shift durations.
	/// </remarks>
	public DateTime? EndTime { get; init; }

	/// <summary>
	/// Gets a value indicating whether the shift is virtual.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the shift is virtual (e.g., on-call, remote); <see langword="false"/> if physical; or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for distinguishing between physical and virtual shifts.
	/// </remarks>
	public bool? IsVirtual { get; init; }

	/// <summary>
	/// Gets arbitrary metadata associated with the shift.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Can include notes, tags, or custom properties. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public JsonNode? Metadata { get; init; }
}
