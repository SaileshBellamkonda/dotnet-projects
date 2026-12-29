// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// What a report of a problem did.
/// </summary>
public sealed record AlertOpenResult
{
	/// <summary>Gets the unresolved alert of the dedup key.</summary>
	/// <value>The alert as it is after the report.</value>
	public required Alert Alert { get; init; }

	/// <summary>Gets a value indicating whether this report opened the alert.</summary>
	/// <value><see langword="true"/> for a new alert.</value>
	public required bool Created { get; init; }

	/// <summary>Gets a value indicating whether this report raised the severity of an existing alert.</summary>
	/// <value><see langword="true"/> when the severity rose.</value>
	public bool SeverityRaised { get; init; }
}
