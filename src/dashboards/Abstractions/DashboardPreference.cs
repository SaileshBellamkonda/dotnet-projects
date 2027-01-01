// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>What a user has marked on a dashboard. A user has at most one default dashboard.</summary>
/// <param name="IsFavorite">Whether it is a favourite.</param>
/// <param name="IsDefault">Whether it is the default.</param>
public sealed record DashboardPreference(bool IsFavorite, bool IsDefault);
