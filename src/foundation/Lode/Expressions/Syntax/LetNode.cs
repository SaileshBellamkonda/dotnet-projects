// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A <c>let</c> entry.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="name">The declared name.</param>
/// <param name="value">The value.</param>
internal sealed class LetNode(TextPosition at, string name, LodeNode value) : LodeDeferred(at, Heights.Above(value))
{
	/// <summary>Gets the declared name.</summary>
	/// <value>The name after <c>let</c>.</value>
	public string Name { get; } = name;

	/// <summary>Gets the value.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Value { get; } = value;

	/// <inheritdoc/>
	public override bool IsEntry => true;
}
