// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// An override to add.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateOverrideRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the user who is replaced, or nothing to take the whole group.</summary>
	/// <value>The user who is replaced, or nothing to take the whole group.</value>
	public Guid? ReplacedUserId { get; init; }

	/// <summary>Gets the user who takes over.</summary>
	/// <value>The user who takes over.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the start.</summary>
	/// <value>The start.</value>
	public required DateTimeOffset StartTime { get; init; }

	/// <summary>Gets the end, which is not part of the range.</summary>
	/// <value>The end, which is not part of the range.</value>
	public required DateTimeOffset EndTime { get; init; }

	/// <summary>Gets why the override is added, at most 1000 characters.</summary>
	/// <value>Why the override is added, at most 1000 characters.</value>
	public string? Reason { get; init; }
}
