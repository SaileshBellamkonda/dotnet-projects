// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// A source that could not be read and whose devices are therefore missing from a listing.
/// </summary>
/// <param name="Source">The name of the source. The failure itself is not kept, because its text may reach a report.</param>
public sealed record FailedInventorySource(string Source);
