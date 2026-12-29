// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// The state of an alert.
/// </summary>
/// <remarks>
/// An alert that is not <see cref="Resolved"/> is unresolved, and there is at most one unresolved alert for a dedup key.
/// </remarks>
public enum AlertStatus
{
	/// <summary>Nobody has acknowledged the alert yet.</summary>
	Open,

	/// <summary>Somebody has taken the alert.</summary>
	Acknowledged,

	/// <summary>The escalation ended and nobody had acknowledged the alert.</summary>
	Unacknowledged,

	/// <summary>The problem is over. A resolved alert does not change again.</summary>
	Resolved
}
