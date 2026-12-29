// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The ticket an alert belongs to.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LinkTicketRequest
{
	/// <summary>Gets the reference of the ticket, at most 255 characters.</summary>
	/// <value>The reference of the ticket, at most 255 characters.</value>
	public required string TicketReference { get; init; }
}
