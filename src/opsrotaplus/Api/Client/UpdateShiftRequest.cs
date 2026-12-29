// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// Changes of a shift. A member that is <see langword="null"/> keeps its value.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateShiftRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public Guid? AssignmentGroupId { get; init; }

	/// <summary>Gets the user on call.</summary>
	/// <value>The user on call.</value>
	public Guid? UserId { get; init; }

	/// <summary>Gets the priority.</summary>
	/// <value>The priority.</value>
	public int? Priority { get; init; }

	/// <summary>Gets the start.</summary>
	/// <value>The start.</value>
	public DateTimeOffset? StartTime { get; init; }

	/// <summary>Gets the end.</summary>
	/// <value>The end.</value>
	public DateTimeOffset? EndTime { get; init; }

	/// <summary>Gets whether the shift is virtual.</summary>
	/// <value>Whether the shift is virtual.</value>
	public bool? IsVirtual { get; init; }

	/// <summary>Gets the free data to keep with it.</summary>
	/// <value>The free data to keep with it.</value>
	public JsonNode? Metadata { get; init; }
}
