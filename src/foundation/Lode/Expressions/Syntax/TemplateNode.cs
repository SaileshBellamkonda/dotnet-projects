// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// An interpolated string.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="parts">The texts and the interpolated values.</param>
internal sealed class TemplateNode(TextPosition at, IReadOnlyList<LodeNode> parts) : LodeDeferred(at, Heights.Above(parts))
{
	/// <summary>Gets the texts and the interpolated values.</summary>
	/// <value>In order.</value>
	public IReadOnlyList<LodeNode> Parts { get; } = parts;
}
