// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// An operator with two operands.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="symbol">The operator.</param>
/// <param name="left">The left operand.</param>
/// <param name="right">The right operand.</param>
internal sealed class BinaryNode(TextPosition at, string symbol, LodeNode left, LodeNode right) : LodeDeferred(at, Heights.Above(left, right))
{
	/// <summary>Gets or sets where the right operand begins.</summary>
	/// <value>Its first character.</value>
	public TextPosition RightBegin { get; set; }

	/// <summary>Gets the operator.</summary>
	/// <value>As written.</value>
	public string Symbol { get; } = symbol;

	/// <summary>Gets the left operand.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Left { get; } = left;

	/// <summary>Gets the right operand.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Right { get; } = right;
}
