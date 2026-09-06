// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// A run of changed lines with surrounding context, as in a unified diff.
/// </summary>
/// <param name="OldStart">The 1-based line number in the old text of the first old-side line, or <c>0</c> when the hunk has none.</param>
/// <param name="OldCount">The number of old-side lines (context plus removed).</param>
/// <param name="NewStart">The 1-based line number in the new text of the first new-side line, or <c>0</c> when the hunk has none.</param>
/// <param name="NewCount">The number of new-side lines (context plus added).</param>
/// <param name="Lines">The hunk lines in order.</param>
/// <remarks>
/// <para>
/// The header numbers follow the unified diff convention; when ignored lines fall inside the hunk they are simply not
/// listed, so the counts describe the listed lines.
/// </para>
/// </remarks>
public sealed record ConfigDiffHunk(int OldStart, int OldCount, int NewStart, int NewCount, IReadOnlyList<ConfigDiffLine> Lines);
