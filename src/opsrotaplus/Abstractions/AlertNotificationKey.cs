// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Identifies one notification of an alert to one recipient, a person or a group, on one channel.
/// </summary>
/// <remarks>
/// Exactly one of <see cref="UserId"/> and <see cref="GroupId"/> is set. A group key stands for one post to the channel of
/// a group, not for a notification of each member.
/// </remarks>
public sealed record AlertNotificationKey
{
	/// <summary>Gets the alert.</summary>
	/// <value>The <see cref="Alert.Id"/>.</value>
	public required Guid AlertId { get; init; }

	/// <summary>Gets the occasion.</summary>
	/// <value>The occurrence.</value>
	public required NotificationOccurrence Occurrence { get; init; }

	/// <summary>Gets the person.</summary>
	/// <value>The <see cref="User.Id"/>, or <see langword="null"/> when the recipient is a group.</value>
	public Guid? UserId { get; init; }

	/// <summary>Gets the group.</summary>
	/// <value>The <see cref="Group.Id"/>, or <see langword="null"/> when the recipient is a person.</value>
	public Guid? GroupId { get; init; }

	/// <summary>Gets the channel.</summary>
	/// <value>The channel.</value>
	public required NotificationType Channel { get; init; }
}
