// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Model;

/// <summary>
/// A part of a full-profile document that has no value until it is evaluated.
/// </summary>
/// <remarks>
/// <para>
/// Such a part stands in the tree where its value will stand. It never leaves the evaluator, and it equals only itself.
/// </para>
/// </remarks>
internal abstract class LodeDeferred : LodeNode
{
	/// <summary>Initializes a part.</summary>
	/// <param name="at">Where its diagnostics point.</param>
	/// <param name="height">The nesting of the evaluations that it needs, itself included.</param>
	protected LodeDeferred(TextPosition at, int height)
		: base((LodeKind)(-1), height)
	{
		At = at;
		Begin = at;
		Height = height;
	}

	/// <summary>Gets or sets where the part begins.</summary>
	/// <value>The first character of what stands in the parentheses around it, otherwise <see cref="At"/>.</value>
	public TextPosition Begin { get; set; }

	/// <summary>Gets or sets where the expression starts that the part is the outermost part of.</summary>
	/// <value><see langword="null"/> for a part inside an expression.</value>
	public TextPosition? ExpressionStart { get; set; }

	/// <summary>Gets or sets the parentheses around the part, each of which is a level of evaluation.</summary>
	/// <value>0 without any.</value>
	public int Groups { get; set; }

	/// <summary>Gets where the diagnostics of the part point.</summary>
	/// <value>The position of its operator, name or opening token.</value>
	public TextPosition At { get; }

	/// <summary>Gets the nesting of the evaluations that the part needs.</summary>
	/// <value>One more than the highest of its operands.</value>
	public int Height { get; }

	/// <summary>Gets a value indicating whether the part is an entry without a key.</summary>
	/// <value>Set for a <c>let</c>, <c>import</c>, <c>type</c> or spread entry of a map.</value>
	public virtual bool IsEntry => false;

	private protected sealed override bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending)
		=> false;
}
