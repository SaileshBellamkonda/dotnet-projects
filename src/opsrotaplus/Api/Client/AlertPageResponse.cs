// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// One page of alerts, newest first.
/// </summary>
public sealed record AlertPageResponse
{
	/// <summary>Gets the alerts of the page.</summary>
	/// <value>The alerts of the page.</value>
	public required IReadOnlyList<AlertResponse> Alerts { get; init; }

	/// <summary>Gets the token of the next page, or <see langword="null"/> after the last one.</summary>
	/// <value>The token of the next page, or <see langword="null"/> after the last one.</value>
	public string? ContinuationToken { get; init; }
}
