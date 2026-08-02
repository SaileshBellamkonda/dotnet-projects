// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// One token of a JMESPath expression.
/// </summary>
/// <param name="Kind">What the token is.</param>
/// <param name="Position">The zero-based index of the first character of the token.</param>
/// <param name="Text">
/// The decoded name of an identifier or variable, the value of a raw string, the JSON text of a literal or the digits of a
/// number; empty for every other kind.
/// </param>
internal readonly record struct Token(TokenKind Kind, int Position, string Text);
