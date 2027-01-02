// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>Why an endpoint refused a request.</summary>
/// <param name="Errors">The reasons, in words a user can read.</param>
public sealed record DashboardProblem(IReadOnlyList<string> Errors);
