// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// A user of the on-call rota.
/// </summary>
public sealed record UserResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the identifier of the user in the identity provider.</summary>
	/// <value>The identifier of the user in the identity provider.</value>
	public required string UserId { get; init; }

	/// <summary>Gets the full name.</summary>
	/// <value>The full name.</value>
	public string? FullName { get; init; }

	/// <summary>Gets the e-mail address.</summary>
	/// <value>The e-mail address.</value>
	public required string Email { get; init; }

	/// <summary>Gets the phone number.</summary>
	/// <value>The phone number.</value>
	public string? Phone { get; init; }

	/// <summary>Gets the free data kept with it.</summary>
	/// <value>The free data kept with it.</value>
	public required JsonNode Metadata { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public required bool IsActive { get; init; }

	/// <summary>Gets when it was created, in UTC.</summary>
	/// <value>When it was created, in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when it was last changed, in UTC.</summary>
	/// <value>When it was last changed, in UTC.</value>
	public required DateTime UpdatedAt { get; init; }
}
