// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// What became of one notification of an alert to one person on one channel.
/// </summary>
public enum AlertNotificationOutcome
{
	/// <summary>The provider accepted the notification.</summary>
	Sent,

	/// <summary>The notification was already recorded as sent, so nothing was sent.</summary>
	Duplicate,

	/// <summary>The send failed and was given up.</summary>
	Failed,

	/// <summary>The person has no address for the channel.</summary>
	NoAddress,

	/// <summary>No notification service is registered for the channel.</summary>
	ChannelNotConfigured,

	/// <summary>The status of the alert takes no such notification any more.</summary>
	AlertClosed,

	/// <summary>The alert holds another run number than the caller's.</summary>
	Superseded
}
