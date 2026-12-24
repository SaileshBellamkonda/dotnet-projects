// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The settings of a <see cref="CompositeDeviceInventorySource"/>.
/// </summary>
public sealed class CompositeInventoryOptions
{
	/// <summary>Gets or sets what happens when one of the sources cannot list.</summary>
	/// <value><see cref="InventorySourceFailureMode.Fail"/> by default.</value>
	public InventorySourceFailureMode OnSourceFailure { get; set; } = InventorySourceFailureMode.Fail;
}
