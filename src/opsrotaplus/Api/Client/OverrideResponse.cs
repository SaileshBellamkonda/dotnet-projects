// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// An override.
/// </summary>
public sealed record OverrideResponse
{
	/// <summary>Gets the identifier.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group.</summary>
	/// <value>The assignment group.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the user who is replaced, or nothing for the whole group.</summary>
	/// <value>The user who is replaced, or nothing for the whole group.</value>
	public Guid? ReplacedUserId { get; init; }

	/// <summary>Gets the user who takes over.</summary>
	/// <value>The user who takes over.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the start in UTC.</summary>
	/// <value>The start in UTC.</value>
	public required DateTime StartTime { get; init; }

	/// <summary>Gets the end in UTC, which is not part of the range.</summary>
	/// <value>The end in UTC, which is not part of the range.</value>
	public required DateTime EndTime { get; init; }

	/// <summary>Gets why it was added.</summary>
	/// <value>Why it was added.</value>
	public string? Reason { get; init; }

	/// <summary>Gets when a notice to the new user was confirmed, or nothing while none is.</summary>
	/// <value>When a notice to the new user was confirmed, or nothing while none is.</value>
	public DateTime? NotifiedAt { get; init; }

	/// <summary>Gets when it was cancelled.</summary>
	/// <value>When it was cancelled.</value>
	public DateTime? CancelledAt { get; init; }

	/// <summary>Gets who cancelled it.</summary>
	/// <value>Who cancelled it.</value>
	public string? CancelledBy { get; init; }

	/// <summary>Gets when it was added.</summary>
	/// <value>When it was added.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets who added it.</summary>
	/// <value>Who added it.</value>
	public required string CreatedBy { get; init; }
}
