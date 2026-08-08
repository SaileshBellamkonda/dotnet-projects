// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One action of the action list of a rule.
/// </summary>
/// <param name="Keyword">The action word.</param>
/// <param name="Target">The state name token of a <c>goto</c>; the default token for any other action.</param>
/// <param name="Text">The string of an <c>abort</c>, or <see langword="null"/>.</param>
internal readonly record struct ActionItem(Token Keyword, Token Target, string? Text);
