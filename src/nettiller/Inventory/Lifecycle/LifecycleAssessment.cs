// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The status of one device and the dates it comes from.
/// </summary>
public sealed record LifecycleAssessment
{
	/// <summary>Gets the status.</summary>
	/// <value>The status on the date of the report.</value>
	public required LifecycleStatus Status { get; init; }

	/// <summary>Gets the date that decides the status.</summary>
	/// <value>The earlier of <see cref="EndOfSecurityUpdates"/> and <see cref="EndOfSupport"/>, or <see langword="null"/> when there is neither.</value>
	public DateOnly? EffectiveDate { get; init; }

	/// <summary>Gets the last day the model is sold.</summary>
	/// <value>A date, or <see langword="null"/>. It is shown and never decides the status.</value>
	public DateOnly? EndOfSale { get; init; }

	/// <summary>Gets the last day software maintenance releases are made.</summary>
	/// <value>A date, or <see langword="null"/>.</value>
	public DateOnly? EndOfSoftwareMaintenance { get; init; }

	/// <summary>Gets the last day security fixes are made.</summary>
	/// <value>A date, or <see langword="null"/>.</value>
	public DateOnly? EndOfSecurityUpdates { get; init; }

	/// <summary>Gets the last day of support.</summary>
	/// <value>A date, or <see langword="null"/>.</value>
	public DateOnly? EndOfSupport { get; init; }

	/// <summary>Gets where the date that decides the status comes from.</summary>
	/// <value>The <see cref="DeviceLifecycleRecord.Source"/> of the record with <see cref="EffectiveDate"/>, or of the first record that matched when there is no such date; <see langword="null"/> when none matched. The other dates may come from other sources.</value>
	public string? Source { get; init; }

	/// <summary>Gets the notice of the manufacturer.</summary>
	/// <value>The <see cref="DeviceLifecycleRecord.Reference"/> of the record that <see cref="Source"/> comes from, or <see langword="null"/>.</value>
	public string? Reference { get; init; }
}
