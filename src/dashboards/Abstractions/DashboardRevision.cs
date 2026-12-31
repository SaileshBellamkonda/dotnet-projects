// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>One earlier saved state of a dashboard.</summary>
/// <param name="Version">The version that was saved.</param>
/// <param name="CreatedAt">When it was saved.</param>
/// <param name="CreatedBy">Who saved it. The history is only given to users who can edit the dashboard.</param>
public sealed record DashboardRevision(long Version, DateTimeOffset CreatedAt, string CreatedBy);
