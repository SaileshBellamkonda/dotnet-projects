// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// A user who is on call at the asked time.
/// </summary>
public sealed record OnCallResponse
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the shift that covers the time.</summary>
	/// <value>The shift that covers the time.</value>
	public required Guid ShiftId { get; init; }

	/// <summary>Gets the user on call.</summary>
	/// <value>The user on call.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the priority of the shift.</summary>
	/// <value>The priority of the shift.</value>
	public required int Priority { get; init; }

	/// <summary>Gets the start of the shift, in UTC.</summary>
	/// <value>The start of the shift, in UTC.</value>
	public required DateTime StartTime { get; init; }

	/// <summary>Gets the end of the shift, in UTC.</summary>
	/// <value>The end of the shift, in UTC.</value>
	public required DateTime EndTime { get; init; }

	/// <summary>Gets whether the shift is virtual.</summary>
	/// <value>Whether the shift is virtual.</value>
	public required bool IsVirtual { get; init; }
}
