// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>The sort order of a query.</summary>
/// <param name="Field">The name of the field to sort by.</param>
/// <param name="Descending">Whether the largest value comes first.</param>
public sealed record DataSort(string Field, bool Descending);
