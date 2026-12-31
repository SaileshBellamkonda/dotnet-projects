// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// An operator with one operand.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="symbol">The operator.</param>
/// <param name="operand">The operand.</param>
internal sealed class UnaryNode(TextPosition at, string symbol, LodeNode operand) : LodeDeferred(at, Heights.Above(operand))
{
	/// <summary>Gets the operator.</summary>
	/// <value><c>!</c> or <c>-</c>.</value>
	public string Symbol { get; } = symbol;

	/// <summary>Gets the operand.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Operand { get; } = operand;
}
