// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// What opening an alert did.
/// </summary>
public sealed record OpenAlertResponse
{
	/// <summary>Gets the alert.</summary>
	/// <value>The alert.</value>
	public required AlertResponse Alert { get; init; }

	/// <summary>Gets whether a new alert was opened.</summary>
	/// <value>Whether a new alert was opened.</value>
	public required bool Created { get; init; }

	/// <summary>Gets whether the severity of an open alert was raised.</summary>
	/// <value>Whether the severity of an open alert was raised.</value>
	public required bool SeverityRaised { get; init; }
}
