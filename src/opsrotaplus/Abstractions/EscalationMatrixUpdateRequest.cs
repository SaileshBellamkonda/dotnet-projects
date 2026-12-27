// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to update an escalation matrix entry.
/// </summary>
/// <remarks>
/// <para>
/// This record encapsulates all data required for updating an escalation matrix entry, including assignment group, escalation level, delay, action, targets, notification type, conditions, and status for dynamic incident management and operational control. All properties are optional except <see cref="Id"/>, supporting partial updates for flexible escalation workflows and contract enforcement.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Updating escalation steps for incident management and operational workflows</item>
/// <item>Configuring multi-level escalation, time-based actions, and targeted notifications</item>
/// <item>Applying conditional logic for dynamic escalation rule evaluation</item>
/// <item>Tracking escalation lifecycle and operational status</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used in API endpoints, service methods, and incident management pipelines for escalation matrix updates. Supports extensibility via <see cref="Conditions"/> and lifecycle management via <see cref="IsActive"/>.
/// </para>
/// <para>
/// <b>Extensibility &amp; Security:</b> The <see cref="Conditions"/> property allows for custom rule logic and configuration. Always validate and audit escalation matrix entries to ensure proper incident handling and prevent unauthorized escalation actions.
/// </para>
/// <para>
/// A property left <see langword="null"/> is not changed: the update keeps the stored value. To set an optional field back to
/// no value, set its clear flag (<see cref="ClearTargetUserId"/> or <see cref="ClearTargetGroupId"/> or <see cref="ClearNotificationType"/>).
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var updateRequest = new EscalationMatrixUpdateRequest
/// {
///     Id = matrixId,
///     Level = 2,
///     DelaySeconds = 300,
///     Action = EscalationAction.Notify,
///     TargetUserId = userId,
///     IsActive = true
/// };
/// // Use this request to update an escalation matrix entry
/// </code>
/// </example>
/// <seealso cref="EscalationMatrix"/>
/// <seealso cref="EscalationMatrixCreateRequest"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record EscalationMatrixUpdateRequest
{
	/// <summary>
	/// Gets the unique identifier for the escalation matrix entry to update.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the escalation matrix entry identifier.
	/// </value>
	/// <remarks>
	/// Required. Used as the primary key for update operations.
	/// </remarks>
	public required Guid Id { get; init; }

	/// <summary>
	/// Gets the identifier of the assignment group associated with this escalation.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the assignment group identifier, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for associating escalation steps with specific groups.
	/// </remarks>
	public Guid? AssignmentGroupId { get; init; }

	/// <summary>
	/// Gets the escalation level.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the escalation level, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for defining the order and hierarchy of escalation steps.
	/// </remarks>
	public int? Level { get; init; }

	/// <summary>
	/// Gets the delay in seconds before the escalation action is triggered.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the delay in seconds, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for configuring timeouts and delays.
	/// </remarks>
	public int? DelaySeconds { get; init; }

	/// <summary>
	/// Gets the action to be taken during the escalation.
	/// </summary>
	/// <value>
	/// An <see cref="EscalationAction"/> value, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for specifying the type of action to be performed.
	/// </remarks>
	public EscalationAction? Action { get; init; }

	/// <summary>
	/// Gets the identifier of the target user for notification.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the target user identifier, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for directing notifications to specific users.
	/// A value here makes the level no longer on call, see <see cref="TargetOnCall"/>.
	/// </remarks>
	public Guid? TargetUserId { get; init; }

	/// <summary>
	/// Gets a value indicating whether the update removes the target user.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to set the stored target user to no value; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The flag wins over a <see langword="null"/> <see cref="TargetUserId"/>, which on its own keeps the stored value. An update
	/// with both the flag and a value in <see cref="TargetUserId"/> throws an <see cref="ArgumentException"/>.
	/// A row has exactly one target, so clear the one in the same update that sets the other.
	/// </remarks>
	public bool ClearTargetUserId { get; init; }

	/// <summary>
	/// Gets the identifier of the target group for reassignment.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the target group identifier, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for reassigning tasks to specific groups.
	/// A value here makes the level no longer on call, see <see cref="TargetOnCall"/>.
	/// </remarks>
	public Guid? TargetGroupId { get; init; }

	/// <summary>
	/// Gets a value indicating whether the update removes the target group.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to set the stored target group to no value; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The flag wins over a <see langword="null"/> <see cref="TargetGroupId"/>, which on its own keeps the stored value. An update
	/// with both the flag and a value in <see cref="TargetGroupId"/> throws an <see cref="ArgumentException"/>.
	/// </remarks>
	public bool ClearTargetGroupId { get; init; }

	/// <summary>
	/// Gets whether the level is to page the person on call of its assignment group.
	/// </summary>
	/// <value>
	/// <see langword="true"/> or <see langword="false"/> to set the flag, or <see langword="null"/> to leave it. The default is <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// Setting <see cref="TargetUserId"/> or <see cref="TargetGroupId"/> while this is <see langword="null"/> clears the flag.
	/// <see langword="true"/> together with either target id throws an <see cref="ArgumentException"/>. To put a level that has a
	/// target on call, set <see cref="ClearTargetUserId"/> or <see cref="ClearTargetGroupId"/> in the same update.
	/// </remarks>
	public bool? TargetOnCall { get; init; }

	/// <summary>
	/// Gets the notification type to be sent during escalation.
	/// </summary>
	/// <value>
	/// A <see cref="NotificationType"/> value, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Used for specifying the notification channel.
	/// </remarks>
	public NotificationType? NotificationType { get; init; }

	/// <summary>
	/// Gets a value indicating whether the update removes the notification type.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to set the stored notification type to no value; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// The flag wins over a <see langword="null"/> <see cref="NotificationType"/>, which on its own keeps the stored value. An update
	/// with both the flag and a value in <see cref="NotificationType"/> throws an <see cref="ArgumentException"/>.
	/// </remarks>
	public bool ClearNotificationType { get; init; }

	/// <summary>
	/// Gets the conditions under which the escalation is triggered.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing conditional logic, or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Contains structured data for escalation rule activation. Always validate and audit conditions.
	/// </remarks>
	public JsonNode? Conditions { get; init; }

	/// <summary>
	/// Gets a value indicating whether the escalation matrix entry is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if active; <see langword="false"/> if inactive; or <see langword="null"/> if not being updated.
	/// </value>
	/// <remarks>
	/// Optional. Active entries are available for escalation workflows; inactive entries are retained for auditing.
	/// </remarks>
	public bool? IsActive { get; init; }
}
