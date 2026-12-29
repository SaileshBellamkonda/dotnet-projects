// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// A group that alerts are assigned to.
/// </summary>
public sealed record AssignmentGroupResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the identifier of the group in the source system.</summary>
	/// <value>The identifier of the group in the source system.</value>
	public required string GroupId { get; init; }

	/// <summary>Gets the name.</summary>
	/// <value>The name.</value>
	public required string GroupName { get; init; }

	/// <summary>Gets the description.</summary>
	/// <value>The description.</value>
	public string? Description { get; init; }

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
