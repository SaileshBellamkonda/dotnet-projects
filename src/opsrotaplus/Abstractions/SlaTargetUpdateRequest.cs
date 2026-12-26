// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// A change of an SLA target. A property left <see langword="null"/> stays as it is.
/// </summary>
/// <remarks>
/// The assignment group and severity of a target do not change.
/// </remarks>
public sealed record SlaTargetUpdateRequest
{
	/// <summary>Gets the target to change.</summary>
	/// <value>The <see cref="SlaTarget.Id"/>.</value>
	public required Guid Id { get; init; }

	/// <summary>Gets the new minutes to the deadline.</summary>
	/// <value>Above zero, or <see langword="null"/>.</value>
	public int? ResolveMinutes { get; init; }

	/// <summary>Gets the new warning point.</summary>
	/// <value>1 to 99 percent, or <see langword="null"/>.</value>
	public int? WarnPercent { get; init; }

	/// <summary>Gets a value indicating whether to remove the warning point, so that the configured default applies.</summary>
	/// <value><see langword="true"/> to remove it. It cannot be combined with <see cref="WarnPercent"/>.</value>
	public bool ClearWarnPercent { get; init; }

	/// <summary>Gets whether the target is in use.</summary>
	/// <value>The new value, or <see langword="null"/>.</value>
	public bool? IsActive { get; init; }
}
