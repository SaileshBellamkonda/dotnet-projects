// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>One share of a dashboard. It gives the definition only, never access to data.</summary>
/// <param name="Kind">Who is named.</param>
/// <param name="Principal">The role or user; <see langword="null"/> for everyone.</param>
/// <param name="Permission">What they may do.</param>
public sealed record DashboardShare(DashboardPrincipalKind Kind, string? Principal, DashboardPermission Permission);
