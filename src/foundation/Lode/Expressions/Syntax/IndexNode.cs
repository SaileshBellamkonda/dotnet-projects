// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A step to an element of a list or a key of a map.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="target">The value that is stepped into.</param>
/// <param name="index">The index.</param>
internal sealed class IndexNode(TextPosition at, LodeNode target, LodeNode index) : LodeDeferred(at, Heights.Above(target, index))
{
	/// <summary>Gets the value that is stepped into.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Target { get; } = target;

	/// <summary>Gets the index.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Index { get; } = index;
}
