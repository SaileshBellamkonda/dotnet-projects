// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// The content of a string literal in the input, from which <see cref="Lexer.GetText"/> makes its text.
/// </summary>
/// <param name="Start">The offset of the first byte of the content.</param>
/// <param name="End">The offset after the content.</param>
/// <param name="Margin">The number of bytes of the margin of a multi-line string.</param>
internal readonly record struct TextRange(int Start, int End, int Margin = 0);
