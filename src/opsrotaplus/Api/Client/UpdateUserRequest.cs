// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Changes of a user. A member that is <see langword="null"/> keeps its value.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateUserRequest
{
	/// <summary>Gets the identifier of the user in the identity provider.</summary>
	/// <value>The identifier of the user in the identity provider.</value>
	public string? UserId { get; init; }

	/// <summary>Gets the full name.</summary>
	/// <value>The full name.</value>
	public string? FullName { get; init; }

	/// <summary>Gets whether the full name is removed.</summary>
	/// <value>Whether the full name is removed.</value>
	public bool ClearFullName { get; init; }

	/// <summary>Gets the e-mail address.</summary>
	/// <value>The e-mail address.</value>
	public string? Email { get; init; }

	/// <summary>Gets the phone number.</summary>
	/// <value>The phone number.</value>
	public string? Phone { get; init; }

	/// <summary>Gets whether the phone number is removed.</summary>
	/// <value>Whether the phone number is removed.</value>
	public bool ClearPhone { get; init; }

	/// <summary>Gets the free data to keep with it.</summary>
	/// <value>The free data to keep with it.</value>
	public JsonNode? Metadata { get; init; }

	/// <summary>Gets whether it is in use, or <see langword="null"/> to keep the value.</summary>
	/// <value>Whether it is in use, or <see langword="null"/> to keep the value.</value>
	public bool? IsActive { get; init; }
}
