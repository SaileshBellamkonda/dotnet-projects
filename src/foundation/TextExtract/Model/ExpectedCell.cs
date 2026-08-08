// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Model;

/// <summary>
/// The expected content of one field in one expected record of an example.
/// </summary>
/// <param name="Text">The expected text of a scalar field; the empty text when the field is not named or is a list.</param>
/// <param name="Canonical">
/// The canonical text of the expected value when the field has a type and the value is not empty; otherwise
/// <see langword="null"/>, and the cell is compared by its text.
/// </param>
/// <param name="Items">The expected items of a <c>collect</c> field in the order written; <see langword="null"/> for a scalar field.</param>
internal readonly record struct ExpectedCell(string Text, string? Canonical, string[]? Items);
