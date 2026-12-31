// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A name, or <c>$</c>, that stands for another value.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="name">The name.</param>
internal sealed class ReferenceNode(TextPosition at, string name) : LodeDeferred(at, 1)
{
	/// <summary>Gets the name.</summary>
	/// <value><c>$</c> for the root.</value>
	public string Name { get; } = name;
}
