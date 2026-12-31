// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>A time range in which another person takes over the on-call duty in one assignment group.</summary>
/// <remarks>The range includes <see cref="StartTime"/> and excludes <see cref="EndTime"/>. The shift roster is not changed.</remarks>
public sealed record OnCallOverride
{
	/// <summary>Gets the identifier of the override.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group.</summary>
	/// <value>The <see cref="AssignmentGroup.Id"/>.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the person who is replaced.</summary>
	/// <value>The user identifier, or <see langword="null"/> when the override takes the whole group.</value>
	public Guid? ReplacedUserId { get; init; }

	/// <summary>Gets the person who takes over.</summary>
	/// <value>The user identifier.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the first instant of the range.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime StartTime { get; init; }

	/// <summary>Gets the first instant after the range.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime EndTime { get; init; }

	/// <summary>Gets why the override was added.</summary>
	/// <value>The reason, or <see langword="null"/>.</value>
	public string? Reason { get; init; }

	/// <summary>Gets when a notice to the new person was first confirmed as sent.</summary>
	/// <value>The time in UTC, or <see langword="null"/> while no notice is confirmed.</value>
	public DateTime? NotifiedAt { get; init; }

	/// <summary>Gets when the override was cancelled.</summary>
	/// <value>The time in UTC, or <see langword="null"/> while it is not.</value>
	public DateTime? CancelledAt { get; init; }

	/// <summary>Gets who cancelled the override.</summary>
	/// <value>The audit actor, or <see langword="null"/> while it is not cancelled.</value>
	public string? CancelledBy { get; init; }

	/// <summary>Gets when the override was added.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets who added the override.</summary>
	/// <value>The audit actor.</value>
	public required string CreatedBy { get; init; }
}
