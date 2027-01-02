// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>A dashboard as a store returns it.</summary>
/// <param name="Summary">The list entry.</param>
/// <param name="Content">The stored content.</param>
public sealed record StoredDashboard(DashboardSummary Summary, DashboardContent Content);
