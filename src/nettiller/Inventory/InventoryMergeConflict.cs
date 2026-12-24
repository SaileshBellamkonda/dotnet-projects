// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Two entries with different hosts that were merged into one device because they match by key or by name.
/// </summary>
/// <param name="Name">The name of the merged device.</param>
/// <param name="KeptSource">The source whose entry was kept.</param>
/// <param name="KeptHost">The host of the merged device.</param>
/// <param name="OtherSource">The source of the entry that was merged into it.</param>
/// <param name="OtherHost">The host that the other entry names.</param>
public sealed record InventoryMergeConflict(string Name, string KeptSource, string KeptHost, string OtherSource, string OtherHost);
