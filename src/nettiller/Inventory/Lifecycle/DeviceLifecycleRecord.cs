// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The end-of-sale and end-of-support dates of one hardware model, as a lifecycle source states them.
/// </summary>
/// <param name="Manufacturer">The manufacturer of the hardware.</param>
/// <param name="Model">The hardware model.</param>
/// <param name="PartNumber">The part number, or <see langword="null"/> when the source has none.</param>
/// <param name="EndOfSale">The last day the model is sold, or <see langword="null"/> when the source has none.</param>
/// <param name="EndOfSoftwareMaintenance">The last day software maintenance releases are made, or <see langword="null"/> when the source has none.</param>
/// <param name="EndOfSecurityUpdates">The last day security fixes are made, or <see langword="null"/> when the source has none.</param>
/// <param name="EndOfSupport">The last day of support, or <see langword="null"/> when the source has none.</param>
/// <param name="Source">Where the dates come from, normally the <see cref="IDeviceLifecycleSource.Name"/> of the source.</param>
/// <param name="Reference">A link to or a number of the notice of the manufacturer, or <see langword="null"/>.</param>
public sealed record DeviceLifecycleRecord(
	string Manufacturer,
	string Model,
	string? PartNumber,
	DateOnly? EndOfSale,
	DateOnly? EndOfSoftwareMaintenance,
	DateOnly? EndOfSecurityUpdates,
	DateOnly? EndOfSupport,
	string Source,
	string? Reference);
