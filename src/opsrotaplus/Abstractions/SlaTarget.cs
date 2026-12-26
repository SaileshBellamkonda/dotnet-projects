// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// The time to resolve an alert of one assignment group and severity.
/// </summary>
public sealed record SlaTarget
{
	/// <summary>Gets the identifier of the target.</summary>
	/// <value>The identifier.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the assignment group.</summary>
	/// <value>The <see cref="AssignmentGroup.Id"/>.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the severity.</summary>
	/// <value>The severity.</value>
	public required AlertSeverity Severity { get; init; }

	/// <summary>Gets the minutes from the opening of an alert to its deadline.</summary>
	/// <value>Above zero. Time on hold comes on top.</value>
	public required int ResolveMinutes { get; init; }

	/// <summary>Gets the point at which the deadline warning is due.</summary>
	/// <value>Percent of the time to the deadline, 1 to 99, or <see langword="null"/> to use the configured default.</value>
	public int? WarnPercent { get; init; }

	/// <summary>Gets a value indicating whether the target is in use.</summary>
	/// <value><see langword="true"/> for a target in use.</value>
	public required bool IsActive { get; init; }

	/// <summary>Gets when the target was created.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime CreatedAt { get; init; }

	/// <summary>Gets when the target was last changed.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime UpdatedAt { get; init; }
}
