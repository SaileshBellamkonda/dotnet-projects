// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// A new SLA target.
/// </summary>
public sealed record SlaTargetCreateRequest
{
	/// <summary>Gets the assignment group.</summary>
	/// <value>The <see cref="AssignmentGroup.Id"/>.</value>
	public required Guid AssignmentGroupId { get; init; }

	/// <summary>Gets the severity.</summary>
	/// <value>The severity.</value>
	public required AlertSeverity Severity { get; init; }

	/// <summary>Gets the minutes from the opening of an alert to its deadline.</summary>
	/// <value>Above zero.</value>
	public required int ResolveMinutes { get; init; }

	/// <summary>Gets the warning point.</summary>
	/// <value>1 to 99 percent, or <see langword="null"/> to use the configured default.</value>
	public int? WarnPercent { get; init; }

	/// <summary>Gets a value indicating whether the target is in use.</summary>
	/// <value>The default is <see langword="true"/>.</value>
	public bool IsActive { get; init; } = true;
}
