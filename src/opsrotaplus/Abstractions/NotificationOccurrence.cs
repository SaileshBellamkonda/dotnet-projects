// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// The occasion of a notification within an alert.
/// </summary>
/// <remarks>
/// Two notifications of one alert to one person on one channel are the same one only when their occurrences are equal,
/// so a new run, a new plan, a later repeat or another level notifies the person again.
/// </remarks>
public sealed record NotificationOccurrence
{
	/// <summary>Gets the escalation run.</summary>
	/// <value>The <see cref="Alert.RunNumber"/> of the run.</value>
	public required int RunNumber { get; init; }

	/// <summary>Gets the plan of levels within the run.</summary>
	/// <value>A number that rises each time the run plans levels again.</value>
	public required int PlanNumber { get; init; }

	/// <summary>Gets the repeat of the levels.</summary>
	/// <value>The repeat within the plan.</value>
	public required int Repeat { get; init; }

	/// <summary>Gets the escalation level.</summary>
	/// <value>The level, or 0 for a notification that belongs to no level.</value>
	public required int Level { get; init; }

	/// <summary>Gets why the person is notified.</summary>
	/// <value>The purpose.</value>
	public required AlertNotificationPurpose Purpose { get; init; }

	/// <summary>Gets the deadline that a reminder or notice is about.</summary>
	/// <value>The deadline in UTC, or <see langword="null"/>.</value>
	public DateTime? Deadline { get; init; }
}
