// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The hardware model that a notice of an inventory server is about, as the server names it.
/// </summary>
/// <param name="Manufacturer">The name of the manufacturer, or <see langword="null"/> when the server names none.</param>
/// <param name="Model">The model, or <see langword="null"/> when the server names none.</param>
/// <param name="PartNumber">The part number, or <see langword="null"/> when the server names none.</param>
public sealed record InventoryHardwareModel(string? Manufacturer, string? Model, string? PartNumber);
