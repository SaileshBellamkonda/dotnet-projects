// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The status an alert had before it was acknowledged or resolved.
/// </summary>
public sealed record AlertStatusChangeResponse
{
	/// <summary>Gets the status, <c>Open</c>, <c>Acknowledged</c>, <c>Unacknowledged</c> or <c>Resolved</c>.</summary>
	/// <value>The status, <c>Open</c>, <c>Acknowledged</c>, <c>Unacknowledged</c> or <c>Resolved</c>.</value>
	public required string PreviousStatus { get; init; }
}
