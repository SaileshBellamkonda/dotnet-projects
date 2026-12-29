// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// A shift of the roster.
/// </summary>
public sealed record ShiftResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the user on call.</summary>
	/// <value>The user on call.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the priority among shifts of the same time.</summary>
	/// <value>The priority among shifts of the same time.</value>
	public required int Priority { get; init; }

	/// <summary>Gets the start, in UTC.</summary>
	/// <value>The start, in UTC.</value>
	public required DateTime StartTime { get; init; }

	/// <summary>Gets the end, in UTC.</summary>
	/// <value>The end, in UTC.</value>
	public required DateTime EndTime { get; init; }

	/// <summary>Gets whether the shift is virtual.</summary>
	/// <value>Whether the shift is virtual.</value>
	public required bool IsVirtual { get; init; }

	/// <summary>Gets the free data kept with it.</summary>
	/// <value>The free data kept with it.</value>
	public required JsonNode Metadata { get; init; }

	/// <summary>Gets when it was created, in UTC.</summary>
	/// <value>When it was created, in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when it was last changed, in UTC.</summary>
	/// <value>When it was last changed, in UTC.</value>
	public required DateTime UpdatedAt { get; init; }
}
