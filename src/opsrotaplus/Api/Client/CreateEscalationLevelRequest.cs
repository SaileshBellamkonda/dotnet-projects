// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// An escalation level to create. Exactly one target is given.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateEscalationLevelRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the number of the level.</summary>
	/// <value>The number of the level.</value>
	public int Level { get; init; } = 1;

	/// <summary>Gets the delay before the level, in seconds.</summary>
	/// <value>The delay before the level, in seconds.</value>
	public int DelaySeconds { get; init; } = 30;

	/// <summary>Gets the action of the level, <c>Notify</c> or <c>Reassign</c>.</summary>
	/// <value>The action of the level, <c>Notify</c> or <c>Reassign</c>.</value>
	public string Action { get; init; } = "Notify";

	/// <summary>Gets the user the level targets.</summary>
	/// <value>The user the level targets.</value>
	public Guid? TargetUserId { get; init; }

	/// <summary>Gets the group the level targets.</summary>
	/// <value>The group the level targets.</value>
	public Guid? TargetGroupId { get; init; }

	/// <summary>Gets whether the level targets who is on call.</summary>
	/// <value>Whether the level targets who is on call.</value>
	public bool TargetOnCall { get; init; }

	/// <summary>Gets the channel, a name such as <c>Email</c>, <c>Sms</c> or <c>PhoneCall</c>.</summary>
	/// <value>The channel, a name such as <c>Email</c>, <c>Sms</c> or <c>PhoneCall</c>.</value>
	public string? NotificationType { get; init; }

	/// <summary>Gets the JSON Logic condition, or <see langword="null"/> for a level that always applies.</summary>
	/// <value>The JSON Logic condition, or <see langword="null"/> for a level that always applies.</value>
	public JsonNode? Conditions { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public bool IsActive { get; init; } = true;
}
