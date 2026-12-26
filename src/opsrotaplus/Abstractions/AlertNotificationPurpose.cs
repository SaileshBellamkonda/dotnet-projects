// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Why a person is notified about an alert.
/// </summary>
public enum AlertNotificationPurpose
{
	/// <summary>An escalation level asks the person to take the alert.</summary>
	Page,

	/// <summary>The person who acknowledged the alert is reminded of its deadline.</summary>
	Reminder,

	/// <summary>The fallback group is told that nobody acknowledged the alert.</summary>
	Fallback,

	/// <summary>The person is told something about the alert that needs no acknowledgement, such as an unreadable deadline.</summary>
	Notice
}
