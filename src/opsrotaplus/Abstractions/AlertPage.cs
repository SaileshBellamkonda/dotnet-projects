// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// One page of a list of alerts.
/// </summary>
public sealed record AlertPage
{
	/// <summary>Gets the alerts of the page.</summary>
	/// <value>The alerts, the newest first.</value>
	public required IReadOnlyList<Alert> Alerts { get; init; }

	/// <summary>Gets where the next page starts.</summary>
	/// <value>The value for <see cref="AlertQuery.ContinuationToken"/>, or <see langword="null"/> after the last page.</value>
	public string? ContinuationToken { get; init; }
}
