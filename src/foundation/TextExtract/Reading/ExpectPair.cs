// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One cell of an <c>expect</c> line: a field name and a value.
/// </summary>
/// <param name="Name">The name as written.</param>
/// <param name="NameColumn">The 1-based column of the name.</param>
/// <param name="Text">The text of the value: the decoded string, or the word of a bare integer or Boolean.</param>
/// <param name="TextColumn">The 1-based column of the value.</param>
internal readonly record struct ExpectPair(string Name, int NameColumn, string Text, int TextColumn);
