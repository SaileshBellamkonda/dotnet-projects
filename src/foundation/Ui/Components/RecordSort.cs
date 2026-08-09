// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// How the records of a <c>RecordTable</c> are ordered.
/// </summary>
/// <param name="Key">The sort key of the column the records are ordered by.</param>
/// <param name="Descending">Whether the largest value comes first.</param>
public sealed record RecordSort(string Key, bool Descending);
