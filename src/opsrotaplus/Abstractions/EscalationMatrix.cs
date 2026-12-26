// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents an escalation matrix entry for incident management.
/// </summary>
/// <remarks>
/// <para>
/// Defines escalation rules including level, delay, target user/group, actions, and conditions.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var escalation = new EscalationMatrix
/// {
///     Id = Guid.NewGuid(),
///     AssignmentGroupId = Guid.NewGuid(),
///     Level = 1,
///     DelaySeconds = 300,
///     Action = EscalationAction.Notify,
///     TargetUserId = Guid.NewGuid(),
///     NotificationType = NotificationType.Email,
///     Conditions = JsonNode.Parse(&quot;&quot;&quot;{&quot;severity&quot;: &quot;high&quot;}&quot;&quot;&quot;),
///     IsActive = true,
///     CreatedAt = DateTime.UtcNow,
///     UpdatedAt = DateTime.UtcNow
/// };
/// </code>
/// </example>
/// <seealso cref="EscalationAction"/>
/// <seealso cref="NotificationType"/>
/// <seealso cref="JsonNode"/>
public sealed record EscalationMatrix
{
	/// <summary>Gets the unique identifier for the escalation matrix entry.</summary>
	/// <value>A <see cref="Guid"/> uniquely identifying this escalation matrix entry.</value>
	public required Guid Id { get; init; }

	/// <summary>
	/// The assignment group’s unique <see cref="Guid"/> identifier associated with this escalation, enabling cross-system group resolution, targeted escalation management, and operational control.
	/// </summary>
	/// <remarks>
	/// Used for associating escalation rules with specific assignment groups for targeted incident management and workflow configuration.
	/// </remarks>
	/// <value>
	/// A <see cref="Guid"/> referencing the assignment group for this escalation. Must be a valid, non-empty GUID.
	/// </value>
	/// <example>
	/// <code>
	/// var groupId = matrix.AssignmentGroupId;
	/// </code>
	/// </example>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>
	/// Gets the escalation level.
	/// </summary>
	/// <remarks>
	/// Used for defining the order and hierarchy of escalation steps in incident management workflows.
	/// </remarks>
	/// <value>
	/// The escalation level as an <see langword="int"/>. Must be greater than or equal to 1.
	/// </value>
	/// <example>
	/// <code>
	/// int level = matrix.Level; // e.g., 1 for first-level escalation
	/// </code>
	/// </example>
	public required int Level { get; init; }

	/// <summary>
	/// Gets the delay in seconds before the escalation action is triggered.
	/// </summary>
	/// <remarks>
	/// Used for configuring timeouts and delays in escalation workflows for incident management and response.
	/// </remarks>
	/// <value>
	/// The delay in seconds as an <see langword="int"/> before escalation action is triggered. Must be non-negative.
	/// </value>
	/// <example>
	/// <code>
	/// int delay = matrix.DelaySeconds; // e.g., 300 for 5 minutes
	/// </code>
	/// </example>
	public required int DelaySeconds { get; init; }

	/// <summary>
	/// Gets the action to be taken during the escalation.
	/// </summary>
	/// <remarks>
	/// Used for specifying the type of action (e.g., notify, reassign) to be performed during escalation events.
	/// </remarks>
	/// <value>
	/// The <see cref="EscalationAction"/> to execute. See <see cref="EscalationAction"/> for possible values.
	/// </value>
	/// <example>
	/// <code>
	/// var action = matrix.Action; // e.g., EscalationAction.Notify
	/// </code>
	/// </example>
	public required EscalationAction Action { get; init; }

	/// <summary>
	/// The target user’s unique <see cref="Guid"/> identifier for notification (if applicable), enabling precise user targeting, alerting, and operational response during escalation events.
	/// </summary>
	/// <remarks>
	/// Used for directing notifications to specific users as part of escalation workflows.
	/// A level has exactly one target: a user, a group or <see cref="TargetOnCall"/>.
	/// </remarks>
	/// <value>
	/// The <see cref="Guid"/> of the user to notify, or <see langword="null"/> if not applicable.
	/// </value>
	/// <example>
	/// <code>
	/// Guid? userId = matrix.TargetUserId;
	/// </code>
	/// </example>
	public Guid? TargetUserId { get; init; }

	/// <summary>
	/// The target group’s unique <see cref="Guid"/> identifier for reassignment (if applicable), enabling robust group targeting, dynamic routing, and operational control during escalation events.
	/// </summary>
	/// <remarks>
	/// Used for reassigning tasks or responsibilities to specific groups as part of escalation workflows.
	/// A level has exactly one target: a user, a group or <see cref="TargetOnCall"/>.
	/// </remarks>
	/// <value>
	/// The <see cref="Guid"/> of the group to reassign to, or <see langword="null"/> if not applicable.
	/// </value>
	/// <example>
	/// <code>
	/// Guid? groupId = matrix.TargetGroupId;
	/// </code>
	/// </example>
	public Guid? TargetGroupId { get; init; }

	/// <summary>
	/// Gets a value indicating whether the level pages the person on call of its assignment group.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when the level has no user or group target and pages whoever is on call when it is due;
	/// otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// Only a level with <see cref="EscalationAction.Notify"/> can be on call.
	/// </remarks>
	public bool TargetOnCall { get; init; }

	/// <summary>
	/// Gets the type of notification to be sent.
	/// </summary>
	/// <remarks>
	/// Used for specifying the type of notification (e.g., email, SMS) to be sent during escalation events.
	/// </remarks>
	/// <value>
	/// The <see cref="NotificationType"/> to use for notification, or <see langword="null"/> if not applicable.
	/// </value>
	/// <example>
	/// <code>
	/// NotificationType? type = matrix.NotificationType;
	/// </code>
	/// </example>
	public NotificationType? NotificationType { get; init; }

	/// <summary>
	/// Gets the conditions under which the escalation is triggered.
	/// </summary>
	/// <remarks>
	/// This field contains structured data representing the conditions for escalation rule activation. Always validate and audit conditions to ensure proper incident handling and prevent unauthorized escalation actions.
	/// </remarks>
	/// <value>
	/// A <see cref="JsonNode"/> containing structured conditions for escalation. Must not be <see langword="null"/>.
	/// </value>
	/// <example>
	/// <code>
	/// var conditions = matrix.Conditions; // e.g., { "severity": "high" }
	/// </code>
	/// </example>
	public required JsonNode Conditions { get; init; }

	/// <summary>
	/// Gets a value indicating whether the escalation matrix entry is active.
	/// </summary>
	/// <remarks>
	/// Active entries are available for incident management and escalation workflows. Inactive entries are retained for auditing but excluded from operational workflows.
	/// </remarks>
	/// <value>
	/// <see langword="true"/> if the entry is active; otherwise, <see langword="false"/>.
	/// </value>
	/// <example>
	/// <code>
	/// bool active = matrix.IsActive;
	/// </code>
	/// </example>
	public required bool IsActive { get; init; }

	/// <summary>
	/// Gets the timestamp when the escalation matrix entry was created.
	/// </summary>
	/// <remarks>
	/// This value is set when the entry is first created in the system. Used for compliance, reporting, and operational analytics.
	/// </remarks>
	/// <value>
	/// The <see cref="DateTime"/> when the entry was created. Set by the system.
	/// </value>
	/// <example>
	/// <code>
	/// DateTime created = matrix.CreatedAt;
	/// </code>
	/// </example>
	public required DateTime CreatedAt { get; init; }

	/// <summary>
	/// Gets the timestamp when the escalation matrix entry was last updated.
	/// </summary>
	/// <remarks>
	/// This value is updated whenever the entry metadata or status changes. Used for compliance, reporting, and operational analytics.
	/// </remarks>
	/// <value>
	/// The <see cref="DateTime"/> when the entry was last updated. Set by the system.
	/// </value>
	/// <example>
	/// <code>
	/// DateTime updated = matrix.UpdatedAt;
	/// </code>
	/// </example>
	public required DateTime UpdatedAt { get; init; }
}
