// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards;

/// <summary>One query of a refresh and the widgets that show its result.</summary>
/// <param name="Key">Two queries with one key return the same data.</param>
/// <param name="Source">The identifier of the data source.</param>
/// <param name="Query">The query.</param>
/// <param name="RefreshInterval">The shortest time after which it may be read again.</param>
/// <param name="WidgetIds">The widgets that show the result.</param>
public sealed record PlannedQuery(string Key, string Source, DataQuery Query, TimeSpan RefreshInterval, IReadOnlyList<string> WidgetIds);
