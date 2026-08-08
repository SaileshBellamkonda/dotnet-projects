// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// A record of a later template of a set that no output row takes: no base row has its key, or an earlier record of the same template
/// had the key.
/// </summary>
/// <param name="Source">The name of the template that produced the record; <see langword="null"/> in an unnamed set.</param>
/// <param name="RecordNumber">The 1-based position of the record among the records of its template.</param>
/// <remarks>
/// <para>
/// Equality is the structural equality of the record. No cell of the record is kept.
/// </para>
/// </remarks>
/// <seealso cref="ExtractDrift"/>
public readonly record struct DroppedJoinRecord(string? Source, int RecordNumber);
