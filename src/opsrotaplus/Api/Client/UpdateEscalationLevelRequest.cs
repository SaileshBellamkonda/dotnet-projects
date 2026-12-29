// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Changes of an escalation level. A member that is <see langword="null"/> keeps its value.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateEscalationLevelRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public Guid? AssignmentGroupId { get; init; }

	/// <summary>Gets the number of the level.</summary>
	/// <value>The number of the level.</value>
	public int? Level { get; init; }

	/// <summary>Gets the delay, in seconds.</summary>
	/// <value>The delay, in seconds.</value>
	public int? DelaySeconds { get; init; }

	/// <summary>Gets the action of the level, <c>Notify</c> or <c>Reassign</c>.</summary>
	/// <value>The action of the level, <c>Notify</c> or <c>Reassign</c>.</value>
	public string? Action { get; init; }

	/// <summary>Gets the user the level targets.</summary>
	/// <value>The user the level targets.</value>
	public Guid? TargetUserId { get; init; }

	/// <summary>Gets whether the target user is removed.</summary>
	/// <value>Whether the target user is removed.</value>
	public bool ClearTargetUserId { get; init; }

	/// <summary>Gets the group the level targets.</summary>
	/// <value>The group the level targets.</value>
	public Guid? TargetGroupId { get; init; }

	/// <summary>Gets whether the target group is removed.</summary>
	/// <value>Whether the target group is removed.</value>
	public bool ClearTargetGroupId { get; init; }

	/// <summary>Gets whether the level targets who is on call.</summary>
	/// <value>Whether the level targets who is on call.</value>
	public bool? TargetOnCall { get; init; }

	/// <summary>Gets the channel, a name such as <c>Email</c>, <c>Sms</c> or <c>PhoneCall</c>.</summary>
	/// <value>The channel, a name such as <c>Email</c>, <c>Sms</c> or <c>PhoneCall</c>.</value>
	public string? NotificationType { get; init; }

	/// <summary>Gets whether the channel is removed.</summary>
	/// <value>Whether the channel is removed.</value>
	public bool ClearNotificationType { get; init; }

	/// <summary>Gets the JSON Logic condition.</summary>
	/// <value>The JSON Logic condition.</value>
	public JsonNode? Conditions { get; init; }

	/// <summary>Gets whether it is in use, or <see langword="null"/> to keep the value.</summary>
	/// <value>Whether it is in use, or <see langword="null"/> to keep the value.</value>
	public bool? IsActive { get; init; }
}
