// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// A filter that a server applied to a listing, so that devices outside it are not known to the listing at all.
/// </summary>
/// <param name="Source">The name of the source that asked for the filter.</param>
/// <param name="Name">What was filtered, for example <c>site</c>.</param>
/// <param name="Value">The value that was asked for. A filter with several values is listed once for each.</param>
public sealed record InventoryServerFilter(string Source, string Name, string Value);
