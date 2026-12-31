// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A choice between two values.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="condition">The condition.</param>
/// <param name="whenTrue">The value when the condition is true.</param>
/// <param name="whenFalse">The value when the condition is false.</param>
internal sealed class ConditionalNode(TextPosition at, LodeNode condition, LodeNode whenTrue, LodeNode whenFalse) : LodeDeferred(at, Heights.Above(condition, whenTrue, whenFalse))
{
	/// <summary>Gets the condition.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Condition { get; } = condition;

	/// <summary>Gets the value when the condition is true.</summary>
	/// <value>A value or a part.</value>
	public LodeNode WhenTrue { get; } = whenTrue;

	/// <summary>Gets the value when the condition is false.</summary>
	/// <value>A value or a part.</value>
	public LodeNode WhenFalse { get; } = whenFalse;
}
