// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>The body of a request to copy a dashboard.</summary>
/// <param name="Title">The title of the copy.</param>
public sealed record DashboardCopyRequest(string Title);
