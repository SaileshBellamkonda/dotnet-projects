// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// The entries or elements of another value, in place.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="value">The value that is spread.</param>
internal sealed class SpreadNode(TextPosition at, LodeNode value) : LodeDeferred(at, Heights.Above(value))
{
	/// <summary>Gets the value that is spread.</summary>
	/// <value>A reference or an expression.</value>
	public LodeNode Value { get; } = value;

	/// <inheritdoc/>
	public override bool IsEntry => true;
}
