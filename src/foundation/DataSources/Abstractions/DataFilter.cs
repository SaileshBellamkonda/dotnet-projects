// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>One condition of a query: a field, an operator and text values.</summary>
/// <param name="Field">The name of the field.</param>
/// <param name="Operator">The comparison.</param>
/// <param name="Values">The values to compare with.</param>
public sealed record DataFilter(string Field, DataFilterOperator Operator, IReadOnlyList<string> Values);
