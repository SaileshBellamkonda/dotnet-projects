// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// An <c>expect</c> line that the reader accepted: one expected record, as the pairs of field name and value that the line names.
/// </summary>
/// <param name="Line">The 1-based line of the template.</param>
/// <param name="Pairs">The pairs in the order written.</param>
internal readonly record struct ExpectLine(int Line, IReadOnlyList<ExpectPair> Pairs);
