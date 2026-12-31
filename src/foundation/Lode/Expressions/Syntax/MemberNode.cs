// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A step to a key of a map.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="target">The value that has the key.</param>
/// <param name="name">The key.</param>
internal sealed class MemberNode(TextPosition at, LodeNode target, string name) : LodeDeferred(at, Heights.Above(target))
{
	/// <summary>Gets the value that has the key.</summary>
	/// <value>A value or a part.</value>
	public LodeNode Target { get; } = target;

	/// <summary>Gets the key.</summary>
	/// <value>The name after the dot.</value>
	public string Name { get; } = name;
}
