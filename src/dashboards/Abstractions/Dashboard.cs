// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>One dashboard as the screens use it.</summary>
/// <param name="Summary">The list entry.</param>
/// <param name="Definition">The definition, upgraded to the current format.</param>
/// <param name="IsReadOnly">Whether it cannot be saved, as when a later format wrote it.</param>
/// <param name="CanShareWithEveryone">Whether the user may share it with everyone.</param>
public sealed record Dashboard(DashboardSummary Summary, DashboardDefinition Definition, bool IsReadOnly, bool CanShareWithEveryone);
