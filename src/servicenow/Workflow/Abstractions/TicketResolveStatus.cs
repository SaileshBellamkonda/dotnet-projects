// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Identifies what became of one duplicate ticket when it was resolved.
/// </summary>
/// <remarks>
/// A failure to resolve one ticket is reported as <see cref="Failed"/> with an error code and never stops the other tickets of the batch.
/// </remarks>
public enum TicketResolveStatus
{
	/// <summary>The ticket was updated with the resolution fields.</summary>
	Resolved = 0,

	/// <summary>The ticket no longer exists in the ITSM product, so nothing was changed.</summary>
	NotFound = 1,

	/// <summary>The ticket could not be updated; the outcome carries the error code and a short message.</summary>
	Failed = 2,

	/// <summary>The ticket was deliberately left as it was, for example because it was already resolved.</summary>
	Skipped = 3,
}
