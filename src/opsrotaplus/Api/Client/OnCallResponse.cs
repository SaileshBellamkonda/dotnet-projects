// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// One person on call, with the shift or the override that puts them there.
/// </summary>
public sealed record OnCallResponse
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the user on call.</summary>
	/// <value>The user on call.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the shift.</summary>
	/// <value>The shift, or nothing when an override puts the user on call.</value>
	public Guid? ShiftId { get; init; }

	/// <summary>Gets the override.</summary>
	/// <value>The override, or nothing when the user is on call by their own shift.</value>
	public Guid? OverrideId { get; init; }

	/// <summary>Gets the user the override replaces.</summary>
	/// <value>The replaced user, or nothing without an override of one user.</value>
	public Guid? ReplacedUserId { get; init; }

	/// <summary>Gets the priority of the shift.</summary>
	/// <value>The priority, or nothing for an override.</value>
	public int? Priority { get; init; }

	/// <summary>Gets the start of the shift or override.</summary>
	/// <value>The start in UTC.</value>
	public required DateTime StartTime { get; init; }

	/// <summary>Gets the end of the shift or override.</summary>
	/// <value>The end in UTC.</value>
	public required DateTime EndTime { get; init; }

	/// <summary>Gets whether the shift is virtual.</summary>
	/// <value>Whether the shift is virtual; <see langword="false"/> for an override.</value>
	public required bool IsVirtual { get; init; }
}
