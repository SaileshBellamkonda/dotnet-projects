// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>A new override.</summary>
public sealed record OnCallOverrideCreateRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The <see cref="AssignmentGroup.Id"/>.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the person who is replaced.</summary>
	/// <value>The user identifier, or <see langword="null"/> to take the whole group.</value>
	public Guid? ReplacedUserId { get; init; }

	/// <summary>Gets the person who takes over.</summary>
	/// <value>The user identifier; not the replaced one.</value>
	public required Guid UserId { get; init; }

	/// <summary>Gets the first instant of the range.</summary>
	/// <value>The time; a value without a kind is meant as UTC.</value>
	public required DateTime StartTime { get; init; }

	/// <summary>Gets the first instant after the range.</summary>
	/// <value>The time, after <see cref="StartTime"/>.</value>
	public required DateTime EndTime { get; init; }

	/// <summary>Gets why the override is added.</summary>
	/// <value>At most 1000 characters, or <see langword="null"/>.</value>
	public string? Reason { get; init; }
}
