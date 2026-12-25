// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The options of one run of <see cref="LifecycleReportBuilder"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class LifecycleReportOptions
{
	/// <summary>The default value of <see cref="WarningMonths"/>.</summary>
	public const int DEFAULT_WARNING_MONTHS = 12;

	/// <summary>Gets how long before its effective date a device counts as expiring soon.</summary>
	/// <value>In months, not negative; <see cref="DEFAULT_WARNING_MONTHS"/> by default.</value>
	public int WarningMonths { get; init; } = DEFAULT_WARNING_MONTHS;
}
