// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Identifies one notification of an alert to one person on one channel.
/// </summary>
public sealed record AlertNotificationKey
{
	/// <summary>Gets the alert.</summary>
	/// <value>The <see cref="Alert.Id"/>.</value>
	public required Guid AlertId { get; init; }

	/// <summary>Gets the occasion.</summary>
	/// <value>The occurrence.</value>
	public required NotificationOccurrence Occurrence { get; init; }

	/// <summary>Gets the person.</summary>
	/// <value>The <see cref="User.Id"/>.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the channel.</summary>
	/// <value>The channel.</value>
	public required NotificationType Channel { get; init; }
}
