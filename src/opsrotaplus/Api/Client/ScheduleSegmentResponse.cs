// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>A stretch of time in which one person is on call in an assignment group for one reason.</summary>
public sealed record ScheduleSegmentResponse
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>Its identifier.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the person on call.</summary>
	/// <value>The user identifier.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets when the stretch starts.</summary>
	/// <value>A UTC instant, which may lie before the period asked for.</value>
	public required DateTime StartTime { get; init; }

	/// <summary>Gets when the stretch ends.</summary>
	/// <value>A UTC instant, which may lie after the period asked for.</value>
	public required DateTime EndTime { get; init; }

	/// <summary>Gets the shift that puts somebody on call here.</summary>
	/// <value>The shift of the person, or of the one they replace; <see langword="null"/> for an override of the whole group.</value>
	public Guid? ShiftId { get; init; }

	/// <summary>Gets the override in force.</summary>
	/// <value>The override identifier, or <see langword="null"/> when the person is on their own shift.</value>
	public Guid? OverrideId { get; init; }

	/// <summary>Gets the person whose place is taken.</summary>
	/// <value>The user identifier, or <see langword="null"/> without an override of one person.</value>
	public Guid? ReplacedUserId { get; init; }

	/// <summary>Gets the priority of the shift.</summary>
	/// <value>Higher wins, or <see langword="null"/> for an override of the whole group.</value>
	public int? Priority { get; init; }
}
