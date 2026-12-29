// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Changes of an assignment group. A member that is <see langword="null"/> keeps its value.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateAssignmentGroupRequest
{
	/// <summary>Gets the identifier of the group in the source system.</summary>
	/// <value>The identifier of the group in the source system.</value>
	public string? GroupId { get; init; }

	/// <summary>Gets the name.</summary>
	/// <value>The name.</value>
	public string? GroupName { get; init; }

	/// <summary>Gets the description.</summary>
	/// <value>The description.</value>
	public string? Description { get; init; }

	/// <summary>Gets whether the description is removed.</summary>
	/// <value>Whether the description is removed.</value>
	public bool ClearDescription { get; init; }

	/// <summary>Gets the free data to keep with it.</summary>
	/// <value>The free data to keep with it.</value>
	public JsonNode? Metadata { get; init; }

	/// <summary>Gets whether it is in use, or <see langword="null"/> to keep the value.</summary>
	/// <value>Whether it is in use, or <see langword="null"/> to keep the value.</value>
	public bool? IsActive { get; init; }
}
