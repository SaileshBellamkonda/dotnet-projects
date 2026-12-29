// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// A level of the escalation of an assignment group.
/// </summary>
public sealed record EscalationLevelResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the number of the level.</summary>
	/// <value>The number of the level.</value>
	public required int Level { get; init; }

	/// <summary>Gets the delay before the level, in seconds.</summary>
	/// <value>The delay before the level, in seconds.</value>
	public required int DelaySeconds { get; init; }

	/// <summary>Gets the action of the level, <c>Notify</c> or <c>Reassign</c>.</summary>
	/// <value>The action of the level, <c>Notify</c> or <c>Reassign</c>.</value>
	public required string Action { get; init; }

	/// <summary>Gets the user the level targets.</summary>
	/// <value>The user the level targets.</value>
	public Guid? TargetUserId { get; init; }

	/// <summary>Gets the group the level targets.</summary>
	/// <value>The group the level targets.</value>
	public Guid? TargetGroupId { get; init; }

	/// <summary>Gets whether the level targets who is on call.</summary>
	/// <value>Whether the level targets who is on call.</value>
	public required bool TargetOnCall { get; init; }

	/// <summary>Gets the channel, a name such as <c>Email</c>, <c>Sms</c> or <c>PhoneCall</c>.</summary>
	/// <value>The channel, a name such as <c>Email</c>, <c>Sms</c> or <c>PhoneCall</c>.</value>
	public string? NotificationType { get; init; }

	/// <summary>Gets the JSON Logic condition of the level.</summary>
	/// <value>The JSON Logic condition of the level.</value>
	public required JsonNode Conditions { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public required bool IsActive { get; init; }

	/// <summary>Gets when it was created, in UTC.</summary>
	/// <value>When it was created, in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when it was last changed, in UTC.</summary>
	/// <value>When it was last changed, in UTC.</value>
	public required DateTime UpdatedAt { get; init; }
}
