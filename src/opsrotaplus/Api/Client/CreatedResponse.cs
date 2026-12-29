// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// The identifier of something that was just created.
/// </summary>
public sealed record CreatedResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }
}
