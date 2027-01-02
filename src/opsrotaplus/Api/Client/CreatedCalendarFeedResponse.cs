// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>A calendar feed that was just created.</summary>
public sealed record CreatedCalendarFeedResponse
{
	/// <summary>Gets the identifier of the feed.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the address a calendar program subscribes to.</summary>
	/// <value>An https address that needs no sign in.</value>
	/// <remarks>It is a secret and it is answered only here: a lost address is replaced by a new feed.</remarks>
	public required Uri Address { get; init; }
}
