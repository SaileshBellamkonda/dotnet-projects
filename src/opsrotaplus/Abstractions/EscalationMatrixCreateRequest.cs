// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Represents a request to create a new escalation matrix entry in the OpsRotaPlus system, enabling robust escalation onboarding, strict validation of required fields, extensibility, and operational efficiency for incident management and multi-level escalation workflows.
/// </summary>
/// <remarks>
/// <para>
/// This record defines the schema for creating an escalation matrix, including assignment group, escalation level, delay, action, targets, notification type, conditions, and active status for dynamic incident management and operational control.
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
/// <item>Onboarding new escalation steps for incident management and operational workflows</item>
/// <item>Configuring multi-level escalation, time-based actions, and targeted notifications</item>
/// <item>Applying conditional logic for dynamic escalation rule evaluation</item>
/// <item>Tracking escalation lifecycle and operational status</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration:</b> Used in API endpoints, service methods, and incident management pipelines for escalation matrix creation. Supports extensibility via <see cref="Conditions"/> and lifecycle management via <see cref="IsActive"/>.
/// </para>
/// <para>
/// <b>Extensibility &amp; Security:</b> The <see cref="Conditions"/> property allows for custom rule logic and configuration. Always validate and audit escalation matrix entries to ensure proper incident handling and prevent unauthorized escalation actions.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var request = new EscalationMatrixCreateRequest
/// {
///     AssignmentGroupId = groupId,
///     Level = 1,
///     DelaySeconds = 60,
///     Action = EscalationAction.Notify,
///     TargetUserId = userId,
///     NotificationType = NotificationType.Email,
///     Conditions = JsonNode.Parse(&quot;&quot;&quot;{ &quot;severity&quot;: &quot;high&quot; }&quot;&quot;&quot;),
///     IsActive = true
/// };
/// </code>
/// </example>
/// <seealso cref="EscalationAction"/>
/// <seealso cref="NotificationType"/>
/// <seealso cref="JsonNode"/>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.guid">System.Guid Documentation</seealso>
public sealed record EscalationMatrixCreateRequest
{
	/// <summary>
	/// Gets the unique identifier of the assignment group associated with this escalation.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the assignment group identifier.
	/// </value>
	/// <remarks>
	/// Required. Used for associating escalation steps with specific assignment groups.
	/// </remarks>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>
	/// Gets or sets the escalation level.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the escalation level (1 = first level, 2 = second level, etc.). Defaults to 1.
	/// </value>
	/// <remarks>
	/// Used for defining the order and hierarchy of escalation steps.
	/// </remarks>
	public int Level { get; init; } = 1;

	/// <summary>
	/// Gets or sets the delay in seconds before the escalation action is triggered.
	/// </summary>
	/// <value>
	/// An <see cref="int"/> representing the delay in seconds. Defaults to 30.
	/// </value>
	/// <remarks>
	/// Used for configuring timeouts and delays in escalation workflows.
	/// </remarks>
	public int DelaySeconds { get; init; } = 30;

	/// <summary>
	/// Gets or sets the action to be taken during the escalation.
	/// </summary>
	/// <value>
	/// An <see cref="EscalationAction"/> value (e.g., Notify, Reassign). Defaults to <see cref="EscalationAction.Notify"/>.
	/// </value>
	/// <remarks>
	/// Used for specifying the type of action to be performed during escalation events.
	/// </remarks>
	public EscalationAction Action { get; init; } = EscalationAction.Notify;

	/// <summary>
	/// Gets the unique identifier of the target user for notification.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the target user identifier, or <see langword="null"/> if not applicable.
	/// </value>
	/// <remarks>
	/// Optional. Used for directing notifications to specific users.
	/// Leave it <see langword="null"/> when <see cref="TargetOnCall"/> is set: a level has exactly one target.
	/// </remarks>
	public Guid? TargetUserId { get; init; }

	/// <summary>
	/// Gets the unique identifier of the target group for reassignment.
	/// </summary>
	/// <value>
	/// A <see cref="Guid"/> representing the target group identifier, or <see langword="null"/> if not applicable.
	/// </value>
	/// <remarks>
	/// Optional. Used for reassigning tasks to specific groups.
	/// Leave it <see langword="null"/> when <see cref="TargetOnCall"/> is set: a level has exactly one target.
	/// </remarks>
	public Guid? TargetGroupId { get; init; }

	/// <summary>
	/// Gets a value indicating whether the level pages the person on call of its assignment group.
	/// </summary>
	/// <value>
	/// <see langword="true"/> for an on-call level; otherwise, <see langword="false"/>. The default is <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// An on-call level names no <see cref="TargetUserId"/> or <see cref="TargetGroupId"/>; creating one with either throws an
	/// <see cref="ArgumentException"/>. Only <see cref="EscalationAction.Notify"/> can be on call.
	/// </remarks>
	public bool TargetOnCall { get; init; }

	/// <summary>
	/// Gets the notification type to be sent during escalation.
	/// </summary>
	/// <value>
	/// A <see cref="NotificationType"/> value (e.g., Email, SMS), or <see langword="null"/> if not applicable.
	/// </value>
	/// <remarks>
	/// Optional. Used for specifying the notification channel.
	/// </remarks>
	public NotificationType? NotificationType { get; init; }

	/// <summary>
	/// Gets or sets the conditions under which the escalation is triggered.
	/// </summary>
	/// <value>
	/// A <see cref="JsonNode"/> containing conditional logic. Defaults to a true condition.
	/// </value>
	/// <remarks>
	/// Contains structured data for escalation rule activation. Always validate and audit conditions.
	/// </remarks>
	public JsonNode Conditions { get; init; } = JsonNode.Parse("""{"true": []}""")!;

	/// <summary>
	/// Gets or sets a value indicating whether the escalation matrix entry is active.
	/// </summary>
	/// <value>
	/// <see langword="true"/> if active; otherwise, <see langword="false"/>. Defaults to <see langword="true"/>.
	/// </value>
	/// <remarks>
	/// Active entries are available for escalation workflows; inactive entries are retained for auditing.
	/// </remarks>
	public bool IsActive { get; init; } = true;
}
