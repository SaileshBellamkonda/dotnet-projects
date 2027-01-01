// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>What one refresh of a dashboard reads.</summary>
/// <param name="Queries">The distinct queries, in the order of their first widget.</param>
/// <param name="Rejected">The widgets that cannot be queried, by id, with the reasons.</param>
public sealed record QueryPlan(IReadOnlyList<PlannedQuery> Queries, IReadOnlyDictionary<string, IReadOnlyList<string>> Rejected);
