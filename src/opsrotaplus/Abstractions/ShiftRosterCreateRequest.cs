// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to create a shift roster entry.
/// </summary>
/// <remarks>
/// <para>
/// This record encapsulates all required data to create a shift roster entry in the OpsRotaPlus system, including assignment group, user, shift timings, assignment priority, and optional metadata for dynamic scheduling, reporting, and operational control.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Onboarding new shift assignments for scheduling and operational workflows</item>
/// <item>Tracking assignment priority and optimizing shift allocation</item>
/// <item>Auditing shift assignments and lifecycle events</item>
/// <item>Associating custom metadata and notes for operational workflows</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used in API endpoints, service methods, and scheduling pipelines for shift roster creation. Supports extensibility via <see cref="Metadata"/> and lifecycle management via <see cref="StartTime"/> and <see cref="EndTime"/>.
/// </para>
/// <para>
/// <b>Extensibility &amp; Security:</b>
/// <list type="bullet">
/// <item>The <see cref="Metadata"/> property allows for custom attributes and configuration.</item>
/// <item>Always validate and sanitize metadata to prevent injection or data integrity issues.</item>
/// <item>Use <see cref="IsVirtual"/> for flexible scheduling and remote assignment scenarios.</item>
/// </list>
/// </para>
/// <para>
/// <b>Validation:</b> All required properties must be provided. Use data annotations or FluentValidation for runtime checks.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var request = new ShiftRosterCreateRequest
/// {
///     AssignmentGroupId = groupId,
///     UserId = userId,
///     StartTime = DateTime.UtcNow,
///     EndTime = DateTime.UtcNow.AddHours(8),
///     Priority = 1,
///     IsVirtual = false,
///     Metadata = JsonNode.Parse(&quot;&quot;&quot;{ &quot;note&quot;: &quot;Night shift&quot; }&quot;&quot;&quot;)
/// };
/// </code>
/// </example>
/// <seealso cref="AssignmentGroupId"/>
/// <seealso cref="UserId"/>
/// <seealso cref="StartTime"/>
/// <seealso cref="EndTime"/>
/// <seealso cref="JsonNode"/>
public sealed record ShiftRosterCreateRequest
{
	/// <summary>
	/// Gets the unique identifier of the assignment group associated with this shift.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the assignment group identifier.
	/// </value>
	/// <remarks>
	/// Required. Used for associating shift assignments with specific groups.
	/// </remarks>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>
	/// Gets the unique identifier of the user assigned to this shift.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the user identifier.
	/// </value>
	/// <remarks>
	/// Required. Used for tracking operational responsibilities.
	/// </remarks>
	public required Guid UserId { get; init; }

	/// <summary>
	/// Gets or sets the priority of the assignment.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing priority; higher values indicate more preferred assignments.
	/// </value>
	/// <remarks>
	/// Used for prioritizing assignments in scheduling workflows.
	/// </remarks>
	public int Priority { get; init; }

	/// <summary>
	/// Gets the start time of the shift.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the shift start time.
	/// </value>
	/// <remarks>
	/// Required. Used for defining the beginning of shift assignments.
	/// </remarks>
	public required DateTime StartTime { get; init; }

	/// <summary>
	/// Gets the end time of the shift.
	/// </summary>
	/// <value>
	/// A <see cref="DateTime"/> representing the shift end time.
	/// </value>
	/// <remarks>
	/// Required. Used for calculating shift durations.
	/// </remarks>
	public required DateTime EndTime { get; init; }

	/// <summary>
	/// Gets or sets a value indicating whether the shift is virtual.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if the shift is virtual (e.g., on-call, remote); otherwise, <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Used for distinguishing between physical and virtual shifts.
	/// </remarks>
	public bool IsVirtual { get; init; }

	/// <summary>
	/// Gets or sets arbitrary metadata associated with the shift.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing metadata. Defaults to an empty <see cref="JsonObject"/>.
	/// </value>
	/// <remarks>
	/// Can include notes, tags, or custom properties. Always validate and sanitize to prevent injection issues.
	/// </remarks>
	public JsonNode Metadata { get; init; } = new JsonObject();
}
