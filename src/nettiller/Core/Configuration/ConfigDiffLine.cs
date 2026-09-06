// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// One line of a <see cref="ConfigDiffHunk"/>.
/// </summary>
/// <param name="Kind">Whether the line is context, added, or removed.</param>
/// <param name="Text">The line text without its terminator.</param>
/// <param name="OldLineNumber">The 1-based line number in the old text, or <see langword="null"/> for an added line.</param>
/// <param name="NewLineNumber">The 1-based line number in the new text, or <see langword="null"/> for a removed line.</param>
/// <remarks>
/// <para>
/// Line numbers refer to the original texts, including any lines excluded by
/// <see cref="ConfigDiffOptions.IgnorePatterns"/>.
/// </para>
/// </remarks>
public sealed record ConfigDiffLine(ConfigDiffLineKind Kind, string Text, int? OldLineNumber, int? NewLineNumber);
