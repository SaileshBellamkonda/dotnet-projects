// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The trace entry of one examined input line.
/// </summary>
/// <param name="LineNumber">The 1-based number of the input line.</param>
/// <param name="State">The name of the state that was current when the line was examined.</param>
/// <param name="Rules">The rules that fired for the line, in order; empty when no rule matched it.</param>
/// <param name="Source">The name of the template of a set; <see langword="null"/> for a single template or an unnamed set.</param>
/// <remarks>
/// <para>
/// Equality is the equality of the record, which compares <see cref="Rules"/> by reference.
/// </para>
/// </remarks>
/// <seealso cref="ExtractTrace"/>
public sealed record ExtractTraceLine(int LineNumber, string State, IReadOnlyList<ExtractTraceRule> Rules, string? Source);
