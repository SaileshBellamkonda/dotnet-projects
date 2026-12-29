// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// A group to create.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateGroupRequest
{
	/// <summary>Gets the name.</summary>
	/// <value>The name.</value>
	public required string Name { get; init; }

	/// <summary>Gets the description.</summary>
	/// <value>The description.</value>
	public string? Description { get; init; }

	/// <summary>Gets the free data to keep with it.</summary>
	/// <value>The free data to keep with it.</value>
	public JsonNode? Metadata { get; init; }

	/// <summary>Gets whether it is in use.</summary>
	/// <value>Whether it is in use.</value>
	public bool IsActive { get; init; } = true;
}
