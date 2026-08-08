// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// An input line for which no rule fired.
/// </summary>
/// <param name="Source">The name of the template of a set that examined the line; <see langword="null"/> for a single template or an unnamed set.</param>
/// <param name="LineNumber">The 1-based number of the input line.</param>
/// <remarks>
/// <para>
/// Equality is the structural equality of the record. The text of the line is not kept.
/// </para>
/// </remarks>
/// <seealso cref="ExtractDrift"/>
public readonly record struct UnmatchedLine(string? Source, int LineNumber);
