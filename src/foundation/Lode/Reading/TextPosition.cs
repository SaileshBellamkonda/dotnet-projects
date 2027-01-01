// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// A place in a document.
/// </summary>
/// <param name="Line">The 1-based line.</param>
/// <param name="Column">The 1-based column in UTF-16 code units.</param>
/// <param name="Offset">The offset in bytes.</param>
internal readonly record struct TextPosition(int Line, int Column, int Offset);
